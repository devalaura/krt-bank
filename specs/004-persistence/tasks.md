# Tasks: PostgreSQL com EF Core e migrations

**Input**: `specs/004-persistence/spec.md`, `specs/004-persistence/plan.md`
**Pré-requisito**: Docker Desktop instalado e rodando (decisão do clarify).
**Tests**: obrigatórios. `[P]` = pode rodar em paralelo.

## Phase 1: Setup

- [x] T001 Conferir `docker version` e que `KRT.Infrastructure` não tem arquivos de template
- [x] T002 Adicionar `Npgsql.EntityFrameworkCore.PostgreSQL` 8.x e `Microsoft.EntityFrameworkCore.Design` 8.x (`PrivateAssets=all`) ao `KRT.Infrastructure.csproj`
- [x] T003 Adicionar `Microsoft.EntityFrameworkCore.Design` 8.x e `UserSecretsId` ao `KRT.Api.csproj`
- [x] T004 Criar o manifesto de ferramentas locais e instalar `dotnet-ef` 8.x (`.config/dotnet-tools.json`)
- [x] T005 Adicionar `ProjectReference` à Infrastructure no `KRT.Tests.csproj`
- [x] T006 Criar `KRT.IntegrationTests` (xUnit, `Testcontainers.PostgreSql`, refs à Infrastructure) e incluir no `KRT.sln` (FR-010)

## Phase 2: Foundational

- [x] T007 [P] Criar `OutboxMessage` e `OutboxMessageConfiguration` em `KRT.Infrastructure/Persistence/` (FR-002)
- [x] T008 [P] Escrever `KRT.Tests/Infrastructure/OutboxMessageFactoryTests.cs` e implementar `OutboxMessageFactory`
- [x] T009 Escrever `KRT.Tests/Infrastructure/AccountModelTests.cs` (devem falhar)
- [x] T010 Criar `AccountConfiguration` e `KrtDbContext` (FR-001, FR-003, FR-004); `AccountModelTests` verdes

## Phase 3: US1 + US3 - Repositório (P1)

- [x] T011 [US3] Escrever `KRT.Tests/Infrastructure/DuplicateCpfTranslationTests.cs` e implementar `IsDuplicateCpf` (FR-005)
- [x] T012 [US1] Implementar `AccountRepository` com `SaveWithEventsAsync` (FR-006, FR-007) e tradução para `DuplicateCpfException`
- [x] T013 Criar `DependencyInjection.AddInfrastructure` em `KRT.Infrastructure/DependencyInjection.cs`

## Phase 4: US4 - Rodar localmente (P2)

- [x] T014 [US4] `appsettings.json` com `ConnectionStrings:Accounts` sem senha; documentar o comando de user-secrets no plan/README (FR-008)
- [x] T015 [US4] `Program.cs`: `AddInfrastructure` e `MigrateAsync` só em Development (FR-009)
- [x] T016 [US4] Gerar a migration `InitialCreate` em `KRT.Infrastructure/Persistence/Migrations/` e revisar o SQL com `dotnet ef migrations script` (aspas, índices filtrados, `jsonb`)

## Phase 5: Integração (US1, US2, US3)

- [x] T017 Criar `KRT.IntegrationTests/PostgresFixture.cs` (container `postgres:16-alpine` + `MigrateAsync`)
- [x] T018 [US1] Testes: Add grava conta + outbox e limpa eventos; Update grava alteração + outbox
- [x] T019 [US2] Testes: exclusão mantém a linha com `DeletedAt`/`Inactive`, some do `GetByIdAsync` e do `ExistsByCpfAsync`, e libera o CPF
- [x] T020 [US3] Teste: CPF duplicado → `DuplicateCpfException`, só 1 conta e 1 outbox
- [x] T021 `dotnet test KRT.IntegrationTests` verde (SC-003)

## Phase 6: Polish

- [x] T022 Subir a Api em Development contra um PostgreSQL em container e conferir que a migration é aplicada (US4.1)
- [x] T023 `git grep -i password` sem senha real; `EnableSensitiveDataLogging` desligado (SC-004)
- [x] T024 `dotnet test KRT.Tests` (sem Docker) e `dotnet test` da solução (com Docker) verdes (SC-001, SC-002)
- [x] T025 Marcar a etapa 4 como concluída em `docs/plan.md` e registrar ali o projeto KRT.IntegrationTests na estrutura

## Dependências

Setup → Foundational → Repositório → US4 (migration precisa do modelo pronto) → Integração → Polish.
