# Tasks: docker-compose com a Api, PostgreSQL, Redis e RabbitMQ

**Input**: `specs/008-docker-compose/spec.md`, `specs/008-docker-compose/plan.md`
**Decisão FR-006**: Api em Development (opção A).

## Phase 1: Setup

- [ ] T001 [P] Criar `.dockerignore` na raiz
- [ ] T002 [P] Criar `.env.example` e conferir que `.env` está no `.gitignore` (FR-003)

## Phase 2: US1 - Imagem da Api (P1)

- [ ] T003 Criar `KRT.Api/Dockerfile` multi-stage, não-root, porta 8080 (FR-001); `docker build -f KRT.Api/Dockerfile .` passa

## Phase 3: US2 - RabbitMQ pré-definido (P1)

- [ ] T004 [P] Criar `docker/rabbitmq/rabbitmq.conf` e `docker/rabbitmq/definitions.json` (exchange `krt.accounts`, filas `fraud-prevention` e `cards`, bindings `account.#`) (FR-005)
- [ ] T005 Conferir que o usuário `krt` do `.env` consegue entrar com as definições importadas; se não, incluir o usuário nas definições por um passo de inicialização (analysis A2)

## Phase 4: US1 + US3 - Compose (P1)

- [ ] T006 Criar `docker-compose.yml` com `postgres`, `redis`, `rabbitmq` e `api`, healthchecks, `depends_on: service_healthy`, volume `pgdata`, portas só `127.0.0.1:8080` e `127.0.0.1:15672`, sem `container_name`, e `ASPNETCORE_ENVIRONMENT=Development` na `api` para aplicar a migration na subida e ligar o Swagger (FR-002, FR-003, FR-004, FR-006, FR-007, FR-008)
- [ ] T007 `docker compose config` sem erros; sem `.env` → erro citando a variável (US1.4)

## Phase 5: Verificação

- [ ] T008 `docker compose up -d --build`: 4 serviços `healthy`, com os containers manuais rodando ao mesmo tempo (SC-001, US3)
- [ ] T009 `localhost:8080/swagger` abre; smoke test pela porta 8080: POST, GET, PATCH, DELETE, GET 404 (SC-002)
- [ ] T010 Painel em `localhost:15672`: avisos nas filas `fraud-prevention` e `cards` (US2)
- [ ] T011 `down` + `up` mantém a conta; `stop redis rabbitmq` não derruba GET/POST
- [ ] T012 `git ls-files` sem `.env`; `dotnet test` verde (SC-003)
- [ ] T013 Marcar só a etapa 8 como concluída em `docs/plan.md`

## Dependências

Setup → Dockerfile → RabbitMQ pré-definido → Compose → Verificação. T001, T002 e T004 podem rodar em paralelo.
