# Implementation Plan: docker-compose com a Api, PostgreSQL, Redis e RabbitMQ

**Branch**: `feature/docker-compose` | **Date**: 2026-12-17 | **Spec**: [spec.md](spec.md)

## Summary

Empacotar a Api num `Dockerfile` multi-stage e subir Api, PostgreSQL, Redis e RabbitMQ com um `docker-compose.yml` na raiz. As senhas vêm de um `.env` não versionado, o RabbitMQ já nasce com o exchange e duas filas de exemplo, e só a Api e o painel do RabbitMQ ficam acessíveis na máquina. A Api sobe em Development, que aplica a migration na subida (FR-006).

## Technical Context

**Platform**: Docker Compose v2; imagens `mcr.microsoft.com/dotnet/sdk:8.0`, `mcr.microsoft.com/dotnet/aspnet:8.0`, `postgres:16-alpine`, `redis:7-alpine`, `rabbitmq:3-management`
**Code changes**: nenhuma
**Testing**: `docker compose config` + smoke test manual; `dotnet test` inalterado

## Constitution Check

| Regra | Como é atendida | Status |
|---|---|---|
| 5. Senhas fora do Git | `.env` ignorado; `.env.example` só com valores de exemplo | ✅ |
| 5. Dados fictícios | Smoke test com o CPF de exemplo já usado no `KRT.Api.http` | ✅ |
| 3. Mais simples | Sem orquestrador, sem proxy, sem HTTPS no container | ✅ |
| 4. `dotnet test` verde | Nenhum código de produção muda | ✅ |
| 6. README explica como rodar | Fica para a etapa 9 (escopo) | — |

## Design

### Arquivos

```text
.dockerignore
.env.example
docker-compose.yml
KRT.Api/Dockerfile
docker/rabbitmq/rabbitmq.conf
docker/rabbitmq/definitions.json
```

### Dockerfile (`KRT.Api/Dockerfile`, contexto = raiz)

1. `FROM sdk:8.0 AS build`: copia `global.json`, `KRT.sln` e os `.csproj` de Domain, Application, Infrastructure e Api; `dotnet restore KRT.Api/KRT.Api.csproj`; copia o código; `dotnet publish -c Release -o /app --no-restore`.
2. `FROM aspnet:8.0`: copia `/app`; `USER $APP_UID` (usuário não-root da imagem); `ENV ASPNETCORE_HTTP_PORTS=8080`; `EXPOSE 8080`; `ENTRYPOINT ["dotnet", "KRT.Api.dll"]`.

`.dockerignore`: `**/bin`, `**/obj`, `.git`, `.vs`, `specs`, `docs`, `.env`, `KRT.Tests`, `KRT.IntegrationTests`.

### docker-compose.yml

| Serviço | Imagem | Ambiente | Portas | Healthcheck | Volume |
|---|---|---|---|---|---|
| `postgres` | `postgres:16-alpine` | `POSTGRES_DB=krt`, `POSTGRES_USER=krt`, `POSTGRES_PASSWORD=${POSTGRES_PASSWORD:?…}` | — | `pg_isready -U krt -d krt` | `pgdata` |
| `redis` | `redis:7-alpine` | — | — | `redis-cli ping` | — |
| `rabbitmq` | `rabbitmq:3-management` | `RABBITMQ_DEFAULT_USER=krt`, `RABBITMQ_DEFAULT_PASS=${RABBITMQ_PASSWORD:?…}` | `127.0.0.1:15672:15672` | `rabbitmq-diagnostics -q ping` | monta `docker/rabbitmq/*` (somente leitura) |
| `api` | `build: { context: ., dockerfile: KRT.Api/Dockerfile }` | ver abaixo | `127.0.0.1:8080:8080` | — | — |

Ambiente da `api`:

```yaml
ConnectionStrings__Accounts: Host=postgres;Port=5432;Database=krt;Username=krt;Password=${POSTGRES_PASSWORD:?…}
ConnectionStrings__Cache: redis:6379
ConnectionStrings__Messaging: amqp://krt:${RABBITMQ_PASSWORD:?…}@rabbitmq:5672
ASPNETCORE_ENVIRONMENT: Development   # aplica a migration e liga o Swagger (FR-006)
```

`depends_on` com `condition: service_healthy` nos três. Todos os serviços com `restart: unless-stopped`. Sem `container_name` (o Compose gera `krt-postgres-1` etc.), então não há conflito com os containers manuais `krt-postgres`/`krt-redis`/`krt-rabbitmq`; o nome do projeto fica `krt` (pasta).

### RabbitMQ pré-definido

- `rabbitmq.conf`: `definitions.import_backend = local_filesystem`, `definitions.local.path = /etc/rabbitmq/definitions.json`. Sem `definitions.skip_if_unchanged`: o arquivo é regravado a cada subida (salt novo), então seria importado de qualquer jeito.
- `definitions.json` (sem usuários nem senhas): vhost `/`; exchange `krt.accounts` (topic, durável); filas `fraud-prevention` e `cards` (duráveis); bindings `krt.accounts → fila` com `account.#`.
- O `ExchangeDeclareAsync` da Api (etapa 7) é idempotente com os mesmos parâmetros.
- Risco a verificar na implementação: com definições importadas na subida, o RabbitMQ pode não criar o usuário padrão (`RABBITMQ_DEFAULT_USER`). Se acontecer, o usuário `krt` entra no `definitions.json` com `password_hash` gerado a partir do `.env` por um passo de inicialização. Ver analysis A2.

### .env.example

```dotenv
# Copie para .env e troque os valores. Use só letras e números (as duas senhas entram em connection strings).
# Trocar a senha do PostgreSQL depois exige "docker compose down -v" (apaga os dados) ou ALTER USER.
POSTGRES_PASSWORD=changeMePostgres1
RABBITMQ_PASSWORD=changeMeRabbitmq1
```

### FR-006 — criação das tabelas (decidido: opção A)

| Opção | Como | Prós | Contras |
|---|---|---|---|
| A. Api em Development | `ASPNETCORE_ENVIRONMENT=Development` no serviço `api` | Zero código; Swagger disponível em `localhost:8080/swagger`; coerente com "só existe dev" (etapa 4) | Liga `UseHttpsRedirection` sem porta HTTPS (só um aviso no log) |
| B. Serviço migrador | Estágio `migrator` no Dockerfile gera `dotnet ef migrations bundle`; serviço `migrate` roda uma vez; `api` depende de `service_completed_successfully` e sobe em outro ambiente | Separa migração da Api | Mais um estágio e um serviço; sem Swagger fora de Development, a menos que se mude o `Program.cs` |

Escolhida a opção A. A opção B fica registrada só como alternativa descartada.

### Decisões

| Decisão | Origem |
|---|---|
| Publicar só Api (8080) e painel (15672) em `127.0.0.1` | Clarify |
| `.env` + `.env.example` | Clarify |
| `definitions.json` com exchange e filas `fraud-prevention`/`cards` | Clarify |
| Api em Development (migration na subida, Swagger) | Clarify |
| HTTP só (sem HTTPS no container) | Plano: ambiente local |
| Volume só para o PostgreSQL | Plano: cache e filas de exemplo podem ser recriados |
| Sem `container_name` | Plano: evita conflito com os containers manuais |

## Testes

Sem testes automatizados novos (a etapa não muda regra de negócio). Verificação:
- `docker compose config` sem erros; sem `.env` → erro citando a variável.
- `docker compose up -d --build` → 4 serviços `healthy`.
- `localhost:8080/swagger` abre; tabelas criadas na primeira subida.
- Smoke test em `localhost:8080`: POST 201, GET 200, PATCH 200, DELETE 204, GET 404.
- Painel: mensagens em `fraud-prevention` e `cards`.
- `docker compose down` + `up` → conta criada antes continua lá.
- `docker compose stop redis rabbitmq` → GET e POST continuam respondendo.
- `dotnet test` verde.

## Resultado da implementação

- A2 confirmado: com as definições importadas, o RabbitMQ não cria usuário (login 401). O `docker-compose.yml` acrescenta o usuário `krt` às definições na inicialização do container, com o hash da senha do `.env`; `RABBITMQ_DEFAULT_USER` não é usado.
- A `api` ganhou um healthcheck de porta, para os quatro serviços ficarem `healthy` (US1.1).
- `.gitattributes` mantém LF nos arquivos de `docker/rabbitmq/`.

## Code review 2026-12-18

- `restart: unless-stopped` em todos os serviços: a Api não fica parada depois de uma falha.
- `definitions.skip_if_unchanged` removido: o salt aleatório muda o arquivo a cada subida.
- `.env.example`: exemplos só com letras e números; aviso de que as duas senhas entram em connection strings e de como trocar a senha do PostgreSQL depois da primeira subida.
