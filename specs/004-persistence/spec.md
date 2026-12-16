# Feature Specification: PostgreSQL com EF Core e migrations

**Feature Branch**: `feature/persistence`
**Created**: 2026-12-16
**Status**: Draft
**Input**: Etapa 4 de `docs/plan.md`: "PostgreSQL com EF Core e migrations"
**Fontes**: `docs/constitution.md` (prevalece), `docs/spec.md`, `docs/plan.md`, etapas 2 e 3 (`specs/002-domain/`, `specs/003-use-cases/`)

## Escopo

Dentro: na KRT.Infrastructure, o `DbContext`, os mapeamentos de `Account` e `OutboxMessage`, o `AccountRepository` (conta e Outbox na mesma transação), o filtro global de exclusão lógica, o índice único de CPF só para contas não excluídas (violação → `DuplicateCpfException`), a migration inicial, o registro na injeção de dependência, a connection string e a aplicação da migration ao subir a Api em Development. Testes unitários do modelo e testes de integração com Testcontainers.

Fora: Redis, RabbitMQ, `OutboxWorker`, controllers, tratamento de erros HTTP (incl. 503), `docker-compose.yml`.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Persistir conta e evento juntos (Priority: P1)

**Independent Test**: integração — `AddAsync`/`UpdateAsync` num PostgreSQL de container e leitura das tabelas.

1. **Given** uma conta nova com `AccountCreated`, **When** `AddAsync`, **Then** existe 1 linha em `Accounts` e 1 em `OutboxMessages` com `Type = "AccountCreated"`, `ProcessedAt` nulo, e `DomainEvents` da conta fica vazio.
2. **Given** uma conta alterada (`AccountUpdated`), **When** `UpdateAsync`, **Then** a linha é atualizada e um novo `OutboxMessage` é gravado na mesma transação.
3. **Given** a gravação falha, **When** `AddAsync`, **Then** nem a conta nem o evento ficam gravados.
4. **Given** um `OutboxMessage`, **Then** `Content` é o JSON do `docs/plan.md` (`eventId`, `type`, `accountId`, `status` como `"Active"`/`"Inactive"`, `occurredAt`), sem nome nem CPF.

### User Story 2 - Exclusão lógica (Priority: P1)

1. **Given** uma conta excluída e salva, **When** `GetByIdAsync`, **Then** retorna nulo; a linha continua na tabela com `DeletedAt` e `Status = 'Inactive'`.
2. **Given** a única conta de um CPF foi excluída, **When** `ExistsByCpfAsync`, **Then** retorna `false`, e uma nova conta com esse CPF é gravada.

### User Story 3 - CPF único (Priority: P1)

1. **Given** uma conta não excluída com um CPF, **When** `ExistsByCpfAsync`, **Then** retorna `true`.
2. **Given** duas gravações simultâneas do mesmo CPF (ou o `ExistsByCpfAsync` ultrapassado), **When** `AddAsync`, **Then** a segunda lança `DuplicateCpfException` e nenhum evento dela é gravado.

### User Story 4 - Rodar localmente (Priority: P2)

1. **Given** a Api em Development com a connection string configurada, **When** sobe, **Then** a migration é aplicada automaticamente.
2. **Given** o repositório Git, **Then** não há senha em nenhum arquivo versionado.

### Edge Cases

- CPF gravado sem máscara (11 dígitos); a coluna não é exposta em logs.
- Datas gravadas como `timestamptz` em UTC, mesmo que cheguem com outro offset.
- Ler uma conta do banco não gera eventos.
- Duas requisições alteram a mesma conta ao mesmo tempo: a segunda a gravar recebe `ConcurrencyConflictException` e nada dela é gravado (nem evento).
- Se a gravação falhar, os eventos continuam na conta e nada fica pendente no `DbContext`.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: `Accounts` MUST ter `Id` (PK), `HolderName`, `Cpf`, `Status` (texto), `CreatedAt`, `UpdatedAt`, `DeletedAt`.
- **FR-002**: `OutboxMessages` MUST ter `Id` (= `EventId`), `Type`, `Content`, `CreatedAt`, `ProcessedAt`.
- **FR-003**: Um filtro global MUST esconder contas com `DeletedAt` preenchido.
- **FR-004**: Índice único em `Cpf` MUST considerar só `DeletedAt IS NULL`.
- **FR-005**: Violação do índice MUST virar `DuplicateCpfException`.
- **FR-006**: `AddAsync` e `UpdateAsync` MUST gravar a conta e seus `DomainEvents` como `OutboxMessages` num único `SaveChanges` e depois limpar os eventos.
- **FR-007**: Nenhum registro de conta MUST ser apagado (sem `Remove`).
- **FR-008**: A connection string MUST vir de configuração; a senha vem de user-secrets (dev) ou variável de ambiente, nunca do Git.
- **FR-009**: A Api MUST aplicar migrations ao subir em Development.
- **FR-010**: Testes unitários MUST NOT abrir conexão; testes de integração ficam num projeto separado com Testcontainers.
- **FR-011**: `UpdateAsync` MUST recusar gravar por cima de uma alteração feita depois que a conta foi lida (concorrência otimista), lançando `ConcurrencyConflictException`.

## Success Criteria *(mandatory)*

- **SC-001**: `dotnet test KRT.Tests` verde sem Docker.
- **SC-002**: `dotnet test` da solução verde com Docker rodando.
- **SC-003**: Migration inicial gerada e aplicada num PostgreSQL de container.
- **SC-004**: `git grep -i password` não encontra senha real.

## Assumptions

- A usuária instala o Docker Desktop antes da implementação.
- O único ambiente é Development.

## Clarifications

### Session 2026-12-16

- Q: Como gerar e validar a migration, sem Docker/PostgreSQL/dotnet-ef na máquina? → A: A usuária vai instalar o Docker; a etapa 4 gera a migration com `dotnet-ef` (ferramenta local) e a aplica num PostgreSQL em container.
- Q: Haverá teste de integração? → A: Sim, com Testcontainers, num projeto separado.
- Q: Onde fica a connection string? → A: `appsettings.json` sem senha; senha por user-secrets em dev e por `ConnectionStrings__Accounts` no container.
- Q: A migration é aplicada automaticamente? → A: Não haverá produção, só dev: aplicação automática ao subir em Development.
