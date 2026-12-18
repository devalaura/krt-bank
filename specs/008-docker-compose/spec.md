# Feature Specification: docker-compose com a Api, PostgreSQL, Redis e RabbitMQ

**Feature Branch**: `feature/docker-compose`
**Created**: 2026-12-17
**Status**: Draft
**Input**: Etapa 8 de `docs/plan.md`: "`docker-compose.yml` com a Api (e seu `Dockerfile`), PostgreSQL, Redis e RabbitMQ"
**Fontes**: `docs/constitution.md` (prevalece), `docs/spec.md`, `docs/plan.md`, etapas 4–7

## Escopo

Dentro: `Dockerfile` da Api, `.dockerignore`, `docker-compose.yml` com Api, PostgreSQL, Redis e RabbitMQ, `.env.example`, definições do RabbitMQ (exchange e filas de exemplo), criação das tabelas na subida.

Fora: README (etapa 9), mudanças de regra de negócio, ambiente de produção.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Subir tudo com um comando (Priority: P1)

**Independent Test**: `cp .env.example .env` (ajustando as senhas) e `docker compose up -d --build` numa máquina só com Docker.

1. **Given** um `.env` preenchido, **When** `docker compose up -d --build`, **Then** os quatro serviços ficam saudáveis e a Api responde em `http://localhost:8080`.
2. **Given** a Api no ar, **When** `POST /accounts` e `GET /accounts/{id}`, **Then** 201 e 200, com as tabelas já criadas.
3. **Given** o compose parado e subido de novo, **Then** as contas continuam lá (volume do PostgreSQL).
4. **Given** o `.env` ausente ou sem uma senha, **When** `docker compose up`, **Then** o compose falha com mensagem dizendo qual variável falta.

### User Story 2 - Avisos guardados desde o primeiro evento (Priority: P1)

1. **Given** o RabbitMQ recém-criado, **Then** o exchange `krt.accounts` e as filas duráveis `fraud-prevention` e `cards` já existem, ligadas com `account.#`.
2. **Given** uma conta criada, **Then** o aviso aparece nas duas filas em até ~5 s (painel em `http://localhost:15672`).

### User Story 3 - Convivência com os containers manuais (Priority: P2)

1. **Given** os containers manuais `krt-postgres`, `krt-redis` ou `krt-rabbitmq` rodando, **When** `docker compose up`, **Then** não há conflito de porta nem de nome; o compose usa os próprios volumes.

### Edge Cases

- A Api só inicia depois que PostgreSQL, Redis e RabbitMQ estão saudáveis.
- Redis ou RabbitMQ parados com o compose no ar: a Api segue respondendo (comportamento das etapas 6 e 7).
- Senha com caracteres especiais quebraria a connection string do PostgreSQL ou a URI do RabbitMQ: o `.env.example` orienta usar só letras e números.
- O PostgreSQL só usa a senha do `.env` ao criar o volume; para trocá-la depois, `docker compose down -v` (apaga os dados) ou `ALTER USER`.

## Requirements *(mandatory)*

- **FR-001**: `KRT.Api/Dockerfile` MUST ser multi-stage (SDK 8 para build, ASP.NET 8 para execução), rodar como usuário não-root e escutar HTTP na porta 8080.
- **FR-002**: `docker-compose.yml` MUST ter os serviços `api`, `postgres` (16-alpine), `redis` (7-alpine) e `rabbitmq` (3-management), com healthchecks e `depends_on: condition: service_healthy`.
- **FR-003**: Senhas MUST vir de um `.env` (ignorado pelo Git); `.env.example` com nomes e valores de exemplo é versionado; variável ausente faz o compose falhar (`${VAR:?mensagem}`).
- **FR-004**: Só MUST ser publicados na máquina, em `127.0.0.1`: a Api (8080) e o painel do RabbitMQ (15672). PostgreSQL, Redis e AMQP ficam só na rede interna.
- **FR-005**: O RabbitMQ MUST carregar na subida o exchange topic `krt.accounts` e as filas duráveis `fraud-prevention` e `cards`, ligadas com `account.#`.
- **FR-006**: As tabelas MUST existir antes da primeira requisição. A Api do compose roda com `ASPNETCORE_ENVIRONMENT=Development`, que aplica a migration na subida e mostra o Swagger em `localhost:8080/swagger`.
- **FR-007**: O PostgreSQL MUST usar volume nomeado; Redis e RabbitMQ podem perder dados ao recriar (cache e filas de exemplo).
- **FR-008**: Nenhum nome de container ou porta MUST conflitar com os containers manuais das etapas 4–7.

## Success Criteria *(mandatory)*

- **SC-001**: `docker compose config` válido e `docker compose up -d --build` com os 4 serviços `healthy`.
- **SC-002**: Smoke test manual: POST, GET, PATCH, DELETE pela porta 8080 e aviso nas duas filas.
- **SC-003**: `git ls-files` não contém `.env`; `dotnet test` continua verde.

## Assumptions

- Docker Desktop com Compose v2.
- Único ambiente é o de desenvolvimento local (decisão da etapa 4).

## Clarifications

### Session 2026-12-17

- Q: Quais portas publicar? → A: Só a Api (8080) e o painel do RabbitMQ (15672), em `127.0.0.1`; o resto na rede interna, sem conflito com os containers manuais.
- Q: De onde vêm as senhas? → A: `.env` (já no `.gitignore`) + `.env.example` versionado.
- Q: Pré-definir exchange e filas? → A: Sim: `definitions.json` com o exchange `krt.accounts` e as filas de exemplo `fraud-prevention` e `cards` ligadas com `account.#`.
- Q: Como a Api do compose cria as tabelas (migration só roda em Development)? → A: Api em Development (aplica a migration na subida e mostra o Swagger), sem mudança de código.
