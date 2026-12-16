# Tasks: Controllers, tratamento de erros e Swagger

**Input**: `specs/005-api/spec.md`, `specs/005-api/plan.md`
**Pré-requisito**: Docker rodando para os testes de integração.
**Tests**: obrigatórios. `[P]` = pode rodar em paralelo.

## Phase 1: Setup

- [ ] T001 Adicionar `Microsoft.AspNetCore.Mvc.Testing` 8.x e `ProjectReference` ao KRT.Api no `KRT.IntegrationTests.csproj`
- [ ] T002 Adicionar `ProjectReference` ao KRT.Api no `KRT.Tests.csproj`
- [ ] T003 Adicionar `public partial class Program;` ao `KRT.Api/Program.cs`

## Phase 2: Foundational

- [ ] T004 [P] Criar `KRT.Infrastructure/Caching/NullCacheService.cs` e registrá-lo em `AddInfrastructure` (FR-006)
- [ ] T005 [P] Criar `KRT.Application/Exceptions/DatabaseUnavailableException.cs` (FR-005)
- [ ] T005a Escrever `KRT.Tests/Infrastructure/DatabaseFailureTests.cs` e implementar `KRT.Infrastructure/Persistence/DatabaseFailure.cs` (`internal`) (FR-005)
- [ ] T005b Fazer o `AccountRepository` traduzir falha de conexão em `DatabaseUnavailableException` nos quatro métodos (FR-005) — depende de T005 e T005a

## Phase 3: US2 - Erros padronizados (P1)

- [ ] T006 [US2] Escrever `KRT.Tests/Api/ApiExceptionHandlerTests.cs` (devem falhar)
- [ ] T007 [US2] Implementar `KRT.Api/ErrorHandling/ApiExceptionHandler.cs` (FR-003, FR-004)
- [ ] T008 [US2] `Program.cs`: `AddProblemDetails`, `AddExceptionHandler`, `UseExceptionHandler`, `UseStatusCodePages`; `dotnet test KRT.Tests` verde

## Phase 4: US1 - CRUD pela API (P1)

- [ ] T009 [US1] Registrar `CreateAccount`, `GetAccount`, `UpdateAccount`, `DeleteAccount` como scoped no `Program.cs`
- [ ] T010 [US1] Criar `KRT.IntegrationTests/Api/KrtApiFactory.cs` (ambiente `Testing`, connection string do container)
- [ ] T011 [US1] Escrever `KRT.IntegrationTests/Api/AccountsEndpointsTests.cs` (sucesso, 400, 404, 409) — devem falhar
- [ ] T012 [US1] Implementar `KRT.Api/Controllers/AccountsController.cs` com `[ProducesResponseType]` (FR-001, FR-002, FR-007)
- [ ] T013 [US2] Escrever `KRT.IntegrationTests/Api/DatabaseUnavailableTests.cs` (503)
- [ ] T014 `dotnet test KRT.IntegrationTests` verde (SC-002)

## Phase 5: US3 - Documentação (P2)

- [ ] T015 [P] [US3] Configurar `SwaggerDoc` (título e versão) e conferir `/swagger` com os 4 endpoints
- [ ] T016 [P] [US3] Reescrever `KRT.Api/KRT.Api.http` sem `/weatherforecast/`, com os 4 endpoints e dados fictícios (FR-008)

## Phase 6: Polish

- [ ] T017 Conferir que nenhuma resposta de erro traz stack trace, SQL, nome de exceção ou CPF, e que logs não têm CPF; e que a Api só usa `AddInfrastructure` da Infrastructure (FR-005)
- [ ] T017a No `docs/plan.md`, acrescentar "409 (alteração concorrente)" nas linhas de `PATCH` e `DELETE` da tabela "Endpoints", sem tocar na linha da etapa 8 (FR-009)
- [ ] T018 `dotnet test` da solução verde com Docker (SC-003)
- [ ] T019 Marcar só a etapa 5 como concluída em `docs/plan.md`, sem alterar a linha da etapa 8

## Dependências

Setup → Foundational → US2 (handler) → US1 (endpoints) → US3 → Polish. T015 e T016 podem rodar em paralelo com US1.
