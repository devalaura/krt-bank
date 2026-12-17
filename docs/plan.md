# Plano técnico: API de Contas KRT

## Tecnologias

| Necessidade | Escolha | Motivo |
|---|---|---|
| API | ASP.NET Core 8 com controllers | Pedido no teste |
| Banco | PostgreSQL com EF Core | Relacional, com transação e índice único |
| Cache | Redis | Compartilhado entre várias instâncias da API |
| Mensageria | RabbitMQ | Roda localmente no Docker |
| Documentação | Swagger | Permite testar pelo navegador |
| Testes | xUnit e NSubstitute | Simples e conhecidos em .NET |

Na AWS, o equivalente seria RDS, ElastiCache e SNS com uma fila SQS por área.

## Estrutura

```text
KRT.sln
├── KRT.Domain          Account, Cpf, FullName, AccountStatus, eventos, IAccountRepository
├── KRT.Application     casos de uso, DTOs, ICacheService, IEventPublisher
├── KRT.Infrastructure  EF Core, Redis, RabbitMQ, OutboxWorker
├── KRT.Api             controllers, Swagger, tratamento de erros
├── KRT.Tests           testes unitários
└── KRT.IntegrationTests testes com PostgreSQL real (Testcontainers, exige Docker)
```

Dependências: Application → Domain. Infrastructure → Application e Domain. Api → Application e Infrastructure (esta última só para registrar as dependências).

Casos de uso: `CreateAccount`, `GetAccount`, `UpdateAccount` e `DeleteAccount`.

## Endpoints

| Método e rota | Entrada | Sucesso | Erros |
|---|---|---|---|
| `POST /accounts` | holderName, cpf | 201 | 400, 409 (CPF já cadastrado), 500, 503 |
| `GET /accounts/{id}` | - | 200 | 404, 500, 503 |
| `PATCH /accounts/{id}` | holderName e/ou status | 200 | 400, 404, 409 (alteração concorrente), 500, 503 |
| `DELETE /accounts/{id}` | - | 204 | 404, 409 (alteração concorrente), 500, 503 |

O `{id}` é o GUID da conta.

No PATCH, um campo ausente ou nulo não é alterado. Sem nenhum campo, retorna 400. Se os valores enviados forem iguais aos atuais, retorna 200 com a conta como está, sem mudar `UpdatedAt` e sem gerar evento.

O `status` é uma string, `"Active"` ou `"Inactive"`, sem diferenciar maiúsculas na entrada. Qualquer outro valor retorna 400. Nas respostas, sai sempre como `"Active"` ou `"Inactive"`.

O 201 do POST, o 200 do GET e o 200 do PATCH devolvem a conta no mesmo formato:

```json
{
  "id": "guid",
  "holderName": "Maria da Silva",
  "cpf": "***.456.789-**",
  "status": "Active",
  "createdAt": "2026-12-16T13:20:00Z",
  "updatedAt": null
}
```

O CPF sai sempre mascarado, mostrando só os seis dígitos do meio.

Os erros usam o formato `ProblemDetails`, gerado em um único ponto da Api. Os erros 500 e 503 trazem só uma mensagem genérica, e o detalhe vai para o log.

- **500:** erro não previsto no código.
- **503:** o PostgreSQL está fora do ar. Falhas no Redis ou no RabbitMQ não geram 503, porque a API continua funcionando sem eles.

## Validações

- **FullName:** pelo menos duas palavras com duas letras ou mais. Aceita acentos, hífen e apóstrofo. Espaços extras são removidos.
- **Cpf:** 11 dígitos, dígitos verificadores corretos e nem todos iguais. Aceita com ou sem máscara.

## Banco de dados

- **Accounts:** Id (chave primária), HolderName, Cpf, Status, CreatedAt, UpdatedAt, DeletedAt.
- **OutboxMessages:** Id, Type, Content, CreatedAt, ProcessedAt.

O PostgreSQL exige aspas em nomes com maiúsculas, como em `SELECT "HolderName" FROM "Accounts"`. O EF Core já faz isso. O cuidado vale só para SQL escrito à mão.

**Exclusão lógica:** `DELETE` preenche `DeletedAt` e muda o `Status` para `Inactive`. Um filtro global do EF Core esconde as contas excluídas de todas as consultas.

**CPF único:** o índice considera só as contas com `DeletedAt` vazio. Ele garante a regra mesmo com duas requisições simultâneas. A violação do índice também retorna 409.

## Eventos

São três: `AccountCreated`, `AccountUpdated` e `AccountDeleted`.

```json
{
  "eventId": "guid",
  "type": "AccountCreated",
  "accountId": "guid",
  "status": "Active",
  "occurredAt": "2026-12-16T13:20:00Z"
}
```

O evento não leva nome nem CPF. A área que precisar de mais dados consulta a API pelo ID.

O `status` é o da conta depois da operação. No `AccountDeleted`, é sempre `Inactive`.

Fluxo com Outbox:

1. O caso de uso grava a conta e o evento na mesma transação.
2. O `OutboxWorker` lê os eventos pendentes com `FOR UPDATE SKIP LOCKED`, para que várias instâncias da Api não publiquem o mesmo evento.
3. O worker remove a conta do cache e publica o evento no exchange topic `krt.accounts`, com a routing key `account.created`, `account.updated` ou `account.deleted`.
4. O worker marca o evento como processado só depois da confirmação do RabbitMQ.

Cada área tem a própria fila ligada ao exchange. Um evento pode chegar mais de uma vez, então o consumidor usa o `eventId` para ignorar repetições.

Com o RabbitMQ fora do ar, os eventos ficam pendentes. Um evento recusado pelo RabbitMQ é tentado de novo depois de 30 s e depois de 2 min; na 3ª recusa recebe `FailedAt`, sai da fila de leitura e fica no banco para análise. Para reenviá-lo, limpar `FailedAt`, `AttemptCount` e `NextAttemptAt`.

Uma mensagem publicada sem nenhuma fila ligada é descartada: cada área só recebe os eventos posteriores à sua ligação. Os eventos de uma conta saem um de cada vez e em ordem, mesmo com várias instâncias: enquanto um evento da conta não for publicado (pendente, esperando nova tentativa ou falho), os seguintes esperam. O `Timestamp` da mensagem é o momento da alteração.

## Cache

- **Chave:** `account:v1:{id}`. A versão muda quando o formato gravado muda, para que um valor de uma versão anterior nunca seja lido no formato novo.
- **Validade:** até a próxima meia-noite de Brasília, calculada com `TimeProvider` para poder ser testada.
- **Consulta:** procura no Redis. Se não achar, busca no banco e grava no Redis, somente se a chave ainda estiver vazia.
- **Alteração e exclusão:** logo depois de salvar no banco, sobrescrevem a chave com os dados novos ou com um marcador de conta excluída. Se a gravação falhar, tenta de novo depois de 1 s, tempo para o Redis reconectar após uma queda curta.
- **Falha no Redis:** registra no log e segue pelo banco. Com a conexão caída, o comando falha na hora (`BacklogPolicy.FailFast`), sem esperar o timeout. Os timeouts são de 1 s (o padrão é 5 s), porque o banco sempre responde.
- **Valor ilegível no Redis:** é apagado e tratado como ausente; a consulta busca no banco e grava de novo.
- **Sem `ConnectionStrings:Cache`:** a Api usa um cache nulo, registra um aviso na subida e toda consulta vai ao banco.

O worker também remove a chave depois de publicar cada evento. Isso corrige os casos em que a sobrescrita falhou. Até o worker rodar, uma leitura desatualizada ainda é possível; nesse caso, um consumidor que consulte a Api logo ao receber o evento pode ainda ler o valor antigo por alguns milissegundos. A remoção vem depois da publicação, e não antes, para que uma queda do RabbitMQ não apague a chave a cada leitura.

## Testes unitários

- **Cpf:** válido, com máscara, dígito errado, dígitos repetidos, vazio, formato mascarado para exibição.
- **FullName:** nome e sobrenome, só o primeiro nome, vazio, com acento, com espaços extras.
- **Account:** nasce Active, altera nome, ativa, inativa, marca a exclusão e passa para Inactive ao ser excluída.
- **CreateAccount:** grava a conta e o evento. CPF repetido é recusado sem gerar evento.
- **GetAccount:** com cache não chama o repositório. Sem cache, busca no banco e grava no cache. Com o cache fora do ar, retorna pelo banco.
- **UpdateAccount:** altera só os campos enviados, remove do cache e gera o evento. Sem nenhum campo, é recusado. Com valores iguais aos atuais, não altera nada e não gera evento.
- **DeleteAccount:** marca a exclusão sem apagar o registro, remove do cache e gera o evento.
- **UpdateAccount e DeleteAccount com ID inexistente:** não alteram nada e não geram evento.

Os CPFs dos testes são números de exemplo, sem ligação com o nome ou os dados de uma pessoa.

## Etapas

Cada etapa termina com `dotnet test` passando e um commit.

- [x] 1. Criar a solução, os projetos e o `.gitignore`
- [x] 2. Domain e seus testes
- [x] 3. Casos de uso e seus testes
- [x] 4. PostgreSQL com EF Core e migrations
- [x] 5. Controllers, tratamento de erros e Swagger
- [x] 6. Cache com Redis
- [x] 7. Outbox, worker e RabbitMQ
- [ ] 8. `docker-compose.yml` com a Api (e seu `Dockerfile`), PostgreSQL, Redis e RabbitMQ
- [ ] 9. README
