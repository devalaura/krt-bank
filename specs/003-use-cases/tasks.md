# Tasks: Casos de uso e seus testes

**Input**: `specs/003-use-cases/spec.md`, `specs/003-use-cases/plan.md`
**Tests**: obrigatórios (constituição §4). `[P]` = pode rodar em paralelo.

## Phase 1: Setup

- [ ] T001 Conferir que `KRT.Application` não tem arquivos de template (hoje já não tem `Class1.cs`)
- [ ] T002 Adicionar `Microsoft.Extensions.Logging.Abstractions` (8.x) ao `KRT.Application.csproj` (SC-002)
- [ ] T003 Adicionar `NSubstitute` ao `KRT.Tests.csproj` (FR-011)

## Phase 2: Foundational

- [ ] T004 [P] Criar `ICacheService` e `IEventPublisher` em `KRT.Application/Abstractions/` (FR-010)
- [ ] T005 [P] Criar `ValidationException`, `AccountNotFoundException`, `DuplicateCpfException` em `KRT.Application/Exceptions/` (FR-004)
- [ ] T006 [P] Criar `CreateAccountRequest`, `UpdateAccountRequest`, `AccountResponse` (com `From`) e `AccountCacheKey` em `KRT.Application/Accounts/` (FR-005)

## Phase 3: US1 - Criar conta (P1)

- [ ] T007 [US1] Escrever `KRT.Tests/Application/CreateAccountTests.cs` (devem falhar)
- [ ] T008 [US1] Implementar `KRT.Application/Accounts/CreateAccount.cs` (FR-002, FR-003, FR-009)
- [ ] T009 [US1] `dotnet test` verde

## Phase 4: US2 - Consultar conta (P1)

- [ ] T010 [US2] Escrever `KRT.Tests/Application/GetAccountTests.cs`, incluindo `NextMidnightInBrasilia`
- [ ] T011 [US2] Implementar `KRT.Application/Accounts/GetAccount.cs` (FR-006, FR-007); expor `internal` aos testes com `InternalsVisibleTo("KRT.Tests")`
- [ ] T012 [US2] `dotnet test` verde

## Phase 5: US3 - Atualizar conta (P1)

- [ ] T013 [US3] Escrever `KRT.Tests/Application/UpdateAccountTests.cs`
- [ ] T014 [US3] Implementar `KRT.Application/Accounts/UpdateAccount.cs` (FR-007, FR-008, FR-009)
- [ ] T015 [US3] `dotnet test` verde

## Phase 6: US4 - Excluir conta (P1)

- [ ] T016 [US4] Escrever `KRT.Tests/Application/DeleteAccountTests.cs`
- [ ] T017 [US4] Implementar `KRT.Application/Accounts/DeleteAccount.cs` (FR-007, FR-008)
- [ ] T018 [US4] `dotnet test` verde

## Phase 7: Polish

- [ ] T019 Conferir que nenhuma mensagem de exceção ou log contém CPF completo e que tudo está em inglês
- [ ] T020 Conferir referências: Application → só Domain + Logging.Abstractions (FR-001, SC-002)
- [ ] T021 `dotnet build` e `dotnet test` verdes na solução (SC-001, SC-003)
- [ ] T022 Marcar a etapa 3 como concluída em `docs/plan.md`

## Dependências

Setup → Foundational → US1–US4 (independentes entre si, cada uma depende só da Foundational) → Polish.
