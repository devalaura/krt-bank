# KRT Accounts API

API de gestão de contas de clientes do time de Onboarding do banco KRT. Ela cria, consulta, atualiza e exclui contas. Outras áreas, como Prevenção a Fraude e Cartões, dependem de saber o que acontece com elas, então a API também publica um aviso a cada conta criada, atualizada ou excluída.

As regras completas estão em [docs/spec.md](docs/spec.md), as decisões técnicas em [docs/plan.md](docs/plan.md) e as regras que valem para todo o projeto em [docs/constitution.md](docs/constitution.md).

## Sumário

- [Arquitetura](#arquitetura)
- [Tecnologias e decisões](#tecnologias-e-decisões)
- [Como rodar](#como-rodar)
- [Testes](#testes)
- [Endpoints](#endpoints)
- [Configuração](#configuração)
- [O que quem consome os avisos precisa saber](#o-que-quem-consome-os-avisos-precisa-saber)
- [Como foi desenvolvido](#como-foi-desenvolvido)

## Arquitetura

```text
KRT.sln
├── Domain            Account, Cpf, FullName, AccountStatus, eventos, IAccountRepository
├── Application       casos de uso, DTOs, interfaces (cache, publicação de eventos)
├── Infrastructure    EF Core, Redis, RabbitMQ, Outbox e OutboxWorker
├── Api               controllers, Swagger, tratamento de erros
├── Tests             testes unitários (sem Docker)
└── IntegrationTests  testes com PostgreSQL, Redis e RabbitMQ reais (Testcontainers)
```

O Domain não depende de ninguém. A Application depende só do Domain e define as interfaces que a Infrastructure implementa. A Api usa os casos de uso e referencia a Infrastructure apenas para registrar as dependências.

```mermaid
flowchart LR
    Api[Api] --> Application[Application]
    Api -.registra.-> Infrastructure[Infrastructure]
    Infrastructure --> Application
    Infrastructure --> Domain[Domain]
    Application --> Domain
    Tests[Tests e IntegrationTests] --> Api
```

### Fluxo de um evento (Outbox)

A conta e o evento são gravados na **mesma transação** do PostgreSQL. Um `OutboxWorker` publica depois, de forma assíncrona. Assim, não existe conta salva sem aviso, nem aviso de uma conta que não foi salva, mesmo que o RabbitMQ esteja fora do ar.

```mermaid
sequenceDiagram
    participant C as Cliente
    participant A as Api
    participant P as PostgreSQL
    participant W as OutboxWorker
    participant R as Redis
    participant Q as RabbitMQ (krt.accounts)
    participant F as Filas das áreas

    C->>A: POST/PATCH/DELETE /accounts
    A->>P: grava a conta e o evento (1 transação)
    A->>R: sobrescreve a chave da conta
    A-->>C: 201 / 200 / 204
    loop a cada 5 s
        W->>P: lê eventos pendentes (FOR UPDATE SKIP LOCKED)
        W->>R: remove a chave da conta
        W->>Q: publica e espera a confirmação
        W->>P: marca ProcessedAt
    end
    Q->>F: entrega a cada fila ligada
```

Os eventos são `AccountCreated`, `AccountUpdated` e `AccountDeleted`, publicados com as routing keys `account.created`, `account.updated` e `account.deleted`. O evento não leva nome nem CPF:

```json
{
  "eventId": "3f1c9a52-7d0e-4b8a-9c11-5a6e2f7d8b40",
  "type": "AccountCreated",
  "accountId": "0b6d2f4e-18a7-4c33-9e5d-2c1f6a9b7e10",
  "status": "Active",
  "occurredAt": "2026-12-16T13:20:00Z"
}
```

### Cache

Chave `account:v1:{id}`, válida até a próxima meia-noite de Brasília. A consulta procura no Redis e, se não achar, busca no banco e grava. Alterações e exclusões sobrescrevem a chave logo depois de salvar, e o worker a remove de novo antes de publicar o evento, o que corrige uma sobrescrita que tenha falhado.

## Tecnologias e decisões

| Necessidade | Escolha | Motivo |
|---|---|---|
| API | ASP.NET Core 8 com controllers | Pedido no teste |
| Banco | PostgreSQL com EF Core | Relacional, com transação e índice único |
| Cache | Redis | Compartilhado entre várias instâncias da API |
| Mensageria | RabbitMQ | Roda localmente no Docker |
| Documentação | Swagger | Permite testar pelo navegador |
| Testes | xUnit e NSubstitute (Testcontainers nos de integração) | Simples e conhecidos em .NET |

Na AWS, o equivalente seria **RDS** (PostgreSQL), **ElastiCache** (Redis) e **SNS com uma fila SQS por área** (no lugar do exchange `krt.accounts` com uma fila por área).

Principais decisões:

- **Exclusão lógica.** `DELETE` preenche `DeletedAt` e muda o status para `Inactive`; nenhuma conta é apagada do banco. Um filtro global do EF Core esconde as excluídas, então para quem usa a API a conta deixa de existir. O CPF de uma conta excluída pode ser cadastrado de novo.
- **CPF único e mascarado.** Um índice único, considerando só as contas não excluídas, garante a regra mesmo com requisições simultâneas. O CPF sai sempre mascarado (`***.982.247-**`) e o CPF completo não aparece em logs, eventos nem chaves de cache.
- **Outbox.** Garante que todo aviso seja entregue pelo menos uma vez, sem transação distribuída entre o banco e o RabbitMQ. Vários processos podem rodar o worker ao mesmo tempo (`FOR UPDATE SKIP LOCKED`), e os eventos de uma mesma conta saem em ordem.
- **Cache até meia-noite de Brasília.** Atende ao requisito "a primeira consulta do dia vai ao banco, as seguintes não". O horário vem de um `TimeProvider`, o que permite testar.
- **Redis e RabbitMQ não derrubam a API.** Se o Redis cair, a consulta segue pelo banco. Se o RabbitMQ cair, os eventos ficam pendentes no banco e são enviados quando ele voltar. Só a falta do PostgreSQL gera erro (503).
- **Erros sem detalhes internos.** Os erros 500 e 503 trazem uma mensagem genérica; o detalhe vai só para o log.

## Como rodar

### Com Docker Compose (recomendado)

Precisa apenas do Docker com Compose v2.

1. Copie o arquivo de exemplo e troque as senhas. Use **só letras e números**: as senhas entram em uma connection string e em uma URI, e caracteres como `;`, `@`, `:` e `/` as quebram.

```powershell
Copy-Item .env.example .env
```

No Linux ou macOS: `cp .env.example .env`.

2. Suba tudo:

```powershell
docker compose up -d --build
```

3. Confira que tudo subiu. A `api` só abre depois que PostgreSQL, Redis e RabbitMQ estiverem `healthy`, então pode levar alguns segundos:

```powershell
docker compose ps
```

Se a `api` ficar reiniciando, veja o motivo com `docker compose logs api`.

4. Use:

| O quê | Endereço |
|---|---|
| Swagger | http://localhost:8080/swagger |
| API | http://localhost:8080 |
| Painel do RabbitMQ | http://localhost:15672 (usuário `krt`, senha `RABBITMQ_PASSWORD` do `.env`) |

Só a API (8080) e o painel (15672) são publicados na máquina, em `127.0.0.1`. PostgreSQL, Redis e RabbitMQ ficam na rede interna do Compose, então não conflitam com containers que você já tenha rodando.

O compose cria o exchange `krt.accounts` e as filas de exemplo `fraud-prevention` e `cards`, ligadas com `account.#`. A API do compose roda em `Development`, o que aplica a migration na subida e liga o Swagger. Os dados do PostgreSQL ficam no volume `pgdata`.

Para parar, `docker compose down`. Para apagar também os dados, `docker compose down -v`.

> O PostgreSQL só lê `POSTGRES_PASSWORD` quando o volume `pgdata` é criado. Se trocar a senha no `.env` depois, rode `docker compose down -v` (apaga os dados). Quando isso não é feito, a API não sobe e o log mostra `password authentication failed for user "krt"`. Para manter os dados, troque a senha dentro do banco (use a mesma senha do `.env`) e reinicie a API:
>
> ```powershell
> docker compose exec postgres psql -U krt -d krt -c "ALTER USER krt PASSWORD 'SUA_SENHA';"
> docker compose restart api
> ```

### Verificando os dados no banco

O PostgreSQL não é publicado na máquina, então a consulta é feita por dentro do container, com o `psql`. As tabelas são `Accounts` (as contas) e `OutboxMessages` (os eventos a publicar). Os nomes têm letra maiúscula e por isso **precisam de aspas duplas** no SQL.

No PowerShell, passe o SQL pela entrada do `psql`, com aspas simples por fora. Assim o PowerShell não mexe nas aspas duplas:

```powershell
'SELECT * FROM "Accounts";' | docker compose exec -T postgres psql -U krt -d krt
```

```powershell
'SELECT * FROM "OutboxMessages";' | docker compose exec -T postgres psql -U krt -d krt
```

```powershell
'SELECT COUNT(*) FROM "Accounts";' | docker compose exec -T postgres psql -U krt -d krt
```

Para explorar de forma interativa, abra o `psql`:

```powershell
docker compose exec postgres psql -U krt -d krt
```

| Comando | O que faz |
|---|---|
| `\dt` | Lista as tabelas |
| `\d "Accounts"` | Mostra as colunas de uma tabela |
| `\x` | Alterna a exibição de cada linha na vertical, útil para tabelas largas |
| `\q` | Sai |

O que esperar dos dados:

- **CPF sem máscara.** A coluna `Cpf` guarda os 11 dígitos, porque o índice único `IX_Accounts_Cpf` precisa do valor completo. A máscara (`***.456.789-**`) só existe nas respostas da API; logs, eventos e chaves de cache também não levam o CPF. Quem tem acesso ao banco vê os CPFs.
- **Exclusão lógica.** Uma conta excluída continua na tabela, com `DeletedAt` preenchido e `Status` `Inactive`. Ela aparece nas consultas ao banco, mas não na API.
- **Outbox.** Cada criação, atualização ou exclusão grava uma linha em `OutboxMessages`. O `OutboxWorker` publica a linha no RabbitMQ em até 5 segundos e preenche `ProcessedAt`. Linhas sem `ProcessedAt` ainda estão pendentes.

Se preferir uma ferramenta gráfica (DBeaver, pgAdmin), publique a porta no serviço `postgres` do `docker-compose.yml` com `ports: ["127.0.0.1:5432:5432"]` e conecte em `localhost:5432`, banco `krt`, usuário `krt` e a senha do `.env`. Se a 5432 já estiver ocupada, troque o lado esquerdo, por exemplo `127.0.0.1:5433:5432`.

No modo local (`dotnet run`), o container se chama `krt-postgres`: use `docker exec -i krt-postgres psql -U krt -d krt` no lugar de `docker compose exec -T postgres psql -U krt -d krt`.

### Localmente com `dotnet run`

Precisa do [.NET SDK 8](https://dotnet.microsoft.com/download) (a versão está fixada em `global.json`) e do Docker para os três serviços. Troque `<senha>` por uma senha sua, só com letras e números.

```powershell
docker run -d --name krt-postgres -p 127.0.0.1:5432:5432 -e POSTGRES_DB=krt -e POSTGRES_USER=krt -e POSTGRES_PASSWORD=<senha> postgres:16-alpine
docker run -d --name krt-redis -p 127.0.0.1:6379:6379 redis:7-alpine
docker run -d --name krt-rabbitmq -p 127.0.0.1:5672:5672 -p 127.0.0.1:15672:15672 -e RABBITMQ_DEFAULT_USER=krt -e RABBITMQ_DEFAULT_PASS=<senha> rabbitmq:3-management
```

O `appsettings.json` traz as connection strings sem senha. Guarde as senhas no user-secrets, fora do Git:

```powershell
dotnet user-secrets set "ConnectionStrings:Accounts" "Host=localhost;Port=5432;Database=krt;Username=krt;Password=<senha>" --project Api
dotnet user-secrets set "ConnectionStrings:Messaging" "amqp://krt:<senha>@localhost:5672" --project Api
```

Depois:

```powershell
dotnet run --project Api --launch-profile http
```

A API sobe em http://localhost:5207, com o Swagger em http://localhost:5207/swagger. Em `Development` ela aplica a migration sozinha.

Sem Redis, a API roda sem cache (cada consulta vai ao banco). Sem `ConnectionStrings:Messaging`, os eventos ficam pendentes no banco. Nos dois casos ela registra um aviso na subida.

Esse modo local não pré-cria as filas das áreas. Veja [o que quem consome os avisos precisa saber](#o-que-quem-consome-os-avisos-precisa-saber).

## Testes

```powershell
dotnet test Tests
```

Testes unitários: regras do domínio e dos casos de uso, sem banco, Redis, RabbitMQ nem rede. **Não precisam de Docker.**

```powershell
dotnet test IntegrationTests
```

Testes de integração: sobem PostgreSQL, Redis e RabbitMQ reais com Testcontainers e chamam a API de ponta a ponta. **Precisam do Docker rodando** e levam cerca de um minuto.

```powershell
dotnet test
```

Roda a solução inteira, com Docker.

## Endpoints

O `{id}` é o GUID da conta. Todos os exemplos usam dados fictícios. O arquivo [Api/Api.http](Api/Api.http) tem as mesmas chamadas prontas para o editor.

| Método e rota | Entrada | Sucesso | Erros |
|---|---|---|---|
| `POST /accounts` | `holderName`, `cpf` | 201 | 400, 409, 500, 503 |
| `GET /accounts/{id}` | - | 200 | 404, 500, 503 |
| `PATCH /accounts/{id}` | `holderName` e/ou `status` | 200 | 400, 404, 409, 500, 503 |
| `DELETE /accounts/{id}` | - | 204 | 404, 409, 500, 503 |

### `POST /accounts`

O nome precisa ter pelo menos duas palavras com duas letras ou mais (aceita acentos, hífen e apóstrofo). O CPF precisa ter 11 dígitos válidos, com ou sem máscara.

```json
{
  "holderName": "Maria da Silva",
  "cpf": "529.982.247-25"
}
```

**201 Created**, com o cabeçalho `Location` apontando para o `GET` da conta:

```json
{
  "id": "0b6d2f4e-18a7-4c33-9e5d-2c1f6a9b7e10",
  "holderName": "Maria da Silva",
  "cpf": "***.982.247-**",
  "status": "Active",
  "createdAt": "2026-12-16T13:20:00Z",
  "updatedAt": null
}
```

- **400:** nome ou CPF inválido.
- **409:** já existe conta não excluída com esse CPF.

### `GET /accounts/{id}`

**200 OK**, com a conta no mesmo formato acima. **404** se o id não existe ou a conta foi excluída.

### `PATCH /accounts/{id}`

Os campos ausentes ou nulos não são alterados. O `status` é `"Active"` ou `"Inactive"`, sem diferenciar maiúsculas na entrada.

```json
{
  "holderName": "Maria Souza",
  "status": "inactive"
}
```

**200 OK**, com a conta atualizada (`updatedAt` preenchido).

- **400:** nenhum campo enviado, nome inválido ou status diferente de `Active`/`Inactive`.
- **404:** conta não encontrada.
- **409:** outra requisição alterou a conta ao mesmo tempo; basta tentar de novo.
- Se os valores enviados forem iguais aos atuais, retorna 200 com a conta como está, sem mudar `updatedAt` e sem gerar evento.

### `DELETE /accounts/{id}`

**204 No Content**, sem corpo. **404** se a conta não existe ou já foi excluída; **409** em alteração concorrente.

### Formato dos erros

Todos os erros seguem o `ProblemDetails` (`application/problem+json`), gerado em um único ponto da API (`ApiExceptionHandler`):

```json
{
  "title": "Invalid request",
  "status": 400,
  "detail": "At least one field must be provided.",
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-00"
}
```

| Status | `title` | Quando |
|---|---|---|
| 400 | `Invalid request` | Dados inválidos ou corpo que não pôde ser lido |
| 404 | `Account not found` | Id inexistente ou conta excluída |
| 409 | `Conflict` | CPF já cadastrado ou alteração concorrente |
| 500 | `Internal server error` | Erro não previsto; `detail` genérico |
| 503 | `Service unavailable` | PostgreSQL fora do ar; `detail` genérico |

Falhas do Redis ou do RabbitMQ não geram 503: a API continua funcionando sem eles.

## Configuração

A configuração vem do `appsettings.json`, do user-secrets (em Development) ou de variáveis de ambiente. No ambiente, `:` vira `__` (por exemplo `ConnectionStrings__Accounts`).

| Variável | Valor padrão (`appsettings.json`) | Função |
|---|---|---|
| `ConnectionStrings__Accounts` | `Host=localhost;Port=5432;Database=krt;Username=krt` (sem senha) | Conexão com o PostgreSQL |
| `ConnectionStrings__Cache` | `localhost:6379` | Redis. Se ausente, a API roda sem cache |
| `ConnectionStrings__Messaging` | `amqp://krt@localhost:5672` (sem senha) | RabbitMQ. Se ausente, os eventos ficam pendentes |
| `ASPNETCORE_ENVIRONMENT` | - | Só em `Development` a API aplica a migration e mostra o Swagger |
| `Outbox__PollingInterval` | `00:00:05` | Intervalo entre leituras do worker |
| `Outbox__BatchSize` | `50` | Eventos lidos por vez |
| `Outbox__MaxAttempts` | `3` | Recusas do RabbitMQ antes de marcar `FailedAt` |
| `Outbox__RetryDelay` | `00:00:30` | Espera antes da 1ª nova tentativa (as seguintes esperam 4 vezes mais) |

Arquivo `.env` do Docker Compose (copiado de `.env.example`, não versionado):

| Variável | Uso |
|---|---|
| `POSTGRES_PASSWORD` | Senha do usuário `krt` do PostgreSQL, também usada na connection string da API |
| `RABBITMQ_PASSWORD` | Senha do usuário `krt` do RabbitMQ, também usada na URI da API |

O `docker-compose.yml` monta as connection strings da API a partir dessas duas senhas (`postgres`, `redis` e `rabbitmq` são os nomes dos serviços na rede do Compose) e fixa `ASPNETCORE_ENVIRONMENT=Development`. Se alguma senha faltar, o compose falha dizendo qual.

## O que quem consome os avisos precisa saber

- **Mensagem sem fila é descartada.** O exchange `krt.accounts` é do tipo topic: se nenhuma fila estiver ligada a ele quando o aviso é publicado, o RabbitMQ o descarta, e a API considera o aviso entregue. Cada área só recebe os eventos posteriores à ligação da sua fila. Por isso o Compose já cria as filas `fraud-prevention` e `cards`.
- **Como uma área liga a própria fila.** Ela declara uma fila durável sua e a liga ao exchange `krt.accounts` com `account.#` (todos os eventos) ou com uma routing key específica, como `account.deleted`. Não é preciso mudar a API. As filas `fraud-prevention` e `cards` do Compose são só exemplos locais, criados pela infraestrutura.
- **O exchange nasce na primeira publicação.** Fora do Compose (por exemplo, no modo `dotnet run` com um RabbitMQ vazio), o exchange só existe depois que a API publica o primeiro evento, e esse primeiro evento é descartado. Uma área que declare o exchange antes (idempotente, topic e durável) evita isso.
- **Um evento pode chegar mais de uma vez.** O consumidor deve ignorar repetições pelo `eventId`.
- **Ordem.** Os eventos de uma conta saem um de cada vez e em ordem, mas o consumidor não deve depender disso: use `occurredAt` para decidir qual é o mais recente.
- **Evento recusado.** Se o RabbitMQ recusar um evento, ele é tentado de novo depois de 30 s e de 2 min. Na 3ª recusa recebe `FailedAt` e fica no banco para análise; os eventos seguintes da mesma conta esperam.
- **O evento não leva dados pessoais.** Quem precisar do nome consulta `GET /accounts/{id}` (o CPF vem sempre mascarado).
- **A migration só é aplicada em `Development`.** Em qualquer outro ambiente, as tabelas precisam existir antes (por exemplo, com `dotnet ef database update`). O projeto só prevê o ambiente local, então o compose usa `Development`.

## Como foi desenvolvido

O projeto seguiu o fluxo do Spec Kit: especificação, esclarecimento de dúvidas (clarify), plano, tarefas e análise de consistência (analyze). A ferramenta em si não foi instalada; os artefatos seguem o formato dela e foram escritos etapa a etapa, à mão. O objetivo era acelerar o desenvolvimento e entregar com mais qualidade, deixando as decisões registradas antes do código.

- [docs/constitution.md](docs/constitution.md): regras do projeto, que prevalecem sobre qualquer outro documento.
- [docs/spec.md](docs/spec.md) e [docs/plan.md](docs/plan.md): o que a API faz e como, com a lista das nove etapas, com a etapa 9 sendo este README.
- `specs/NNN-nome/`: para cada etapa a partir da 2, `spec.md`, `plan.md`, `tasks.md` e `analysis.md`.

Cada etapa teve a própria branch e o próprio pull request, e terminou com `dotnet test` passando.
