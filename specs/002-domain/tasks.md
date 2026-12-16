# Tasks: Domain da conta e seus testes

**Input**: `specs/002-domain/spec.md`, `specs/002-domain/plan.md`
**Tests**: obrigatórios (constituição §4). `[P]` = pode rodar em paralelo (arquivos diferentes).

## Phase 1: Setup

- [ ] T001 Remover `KRT.Domain/Class1.cs` e `KRT.Tests/UnitTest1.cs`
- [ ] T002 Conferir que `KRT.Domain/KRT.Domain.csproj` não tem `PackageReference` nem `ProjectReference` (SC-002)

## Phase 2: Foundational

- [ ] T003 [P] Criar `DomainException` em `KRT.Domain/Exceptions/DomainException.cs` (FR-014)
- [ ] T004 [P] Criar `AccountStatus` em `KRT.Domain/Accounts/AccountStatus.cs` (FR-005)
- [ ] T005 Criar `IDomainEvent` e os records `AccountCreated`, `AccountUpdated`, `AccountDeleted` em `KRT.Domain/Events/` (FR-010) — depende de T004

## Phase 3: User Story 1 - Validar CPF (P1)

- [ ] T006 [P] [US1] Escrever `KRT.Tests/Domain/CpfTests.cs` com os cenários do plan (devem falhar)
- [ ] T007 [US1] Implementar `Cpf` em `KRT.Domain/Accounts/Cpf.cs`: `Create`, `Value`, `Masked`, `ToString()` (FR-001, FR-002, FR-004)
- [ ] T008 [US1] Rodar `dotnet test` — CpfTests verdes

## Phase 4: User Story 2 - Validar nome (P1)

- [ ] T009 [P] [US2] Escrever `KRT.Tests/Domain/FullNameTests.cs` (devem falhar)
- [ ] T010 [US2] Implementar `FullName` em `KRT.Domain/Accounts/FullName.cs` (FR-003, FR-004)
- [ ] T011 [US2] Rodar `dotnet test` — FullNameTests verdes

## Phase 5: User Story 3 - Ciclo de vida da conta (P1)

Depende de US1, US2 e Phase 2.

- [ ] T012 [US3] Escrever `KRT.Tests/Domain/AccountTests.cs` (devem falhar)
- [ ] T013 [US3] Implementar `Account` em `KRT.Domain/Accounts/Account.cs`: `Create`, `Update`, `Delete`, `DomainEvents`, `ClearDomainEvents`, construtor privado (FR-006–FR-009, FR-015)
- [ ] T014 [P] [US3] Criar `IAccountRepository` em `KRT.Domain/Accounts/IAccountRepository.cs` (FR-011)
- [ ] T015 [US3] Rodar `dotnet test` — AccountTests verdes

## Phase 6: Polish

- [ ] T016 Revisar que nomes, mensagens e testes estão em inglês (FR-013) e que eventos e `ToString()` não expõem CPF completo
- [ ] T017 `dotnet build` sem warnings novos e `dotnet test` verde na solução inteira (SC-001, SC-003)
- [ ] T018 Marcar a etapa 2 como concluída em `docs/plan.md`

## Dependências

T001–T002 → T003–T005 → US1 e US2 (em paralelo) → US3 → Polish.
