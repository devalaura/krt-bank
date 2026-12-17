# Tasks: Cache com Redis

**Input**: `specs/006-cache/spec.md`, `specs/006-cache/plan.md`
**Pré-requisito**: Docker rodando para os testes de integração.
**Tests**: obrigatórios. `[P]` = pode rodar em paralelo.

## Phase 1: Setup

- [ ] T001 Adicionar `StackExchange.Redis` 2.x ao `KRT.Infrastructure.csproj`
- [ ] T002 Adicionar `Testcontainers.Redis` (mesma versão do `Testcontainers.PostgreSql`) ao `KRT.IntegrationTests.csproj`
- [ ] T003 Acrescentar `"Cache": "localhost:6379"` em `ConnectionStrings` no `KRT.Api/appsettings.json` (FR-003)

## Phase 2: US1 - RedisCacheService (P1)

- [ ] T004 [US1] Escrever `KRT.Tests/Infrastructure/RedisCacheServiceTests.cs` (devem falhar) (FR-007)
- [ ] T005 [US1] Implementar `KRT.Infrastructure/Caching/RedisCacheService.cs` (FR-001, FR-002); `dotnet test KRT.Tests` verde
- [ ] T006 [US1] Criar `KRT.IntegrationTests/RedisFixture.cs` e `KRT.IntegrationTests/RedisCacheServiceTests.cs`

## Phase 3: US2 - Registro e Redis fora do ar (P1)

- [ ] T007 [US2] `AddInfrastructure`: Redis com `AbortOnConnectFail = false` quando há `ConnectionStrings:Cache`; senão `NullCacheService` (FR-004, FR-005)
- [ ] T008 [US2] `Program.cs`: aviso no log quando o cache for o nulo (FR-004)
- [ ] T009 [US2] `KrtApiFactory`: parâmetro para `ConnectionStrings:Cache`; testes existentes passam `""`

## Phase 4: Integração da Api (US1, US2)

- [ ] T010 [US1] `KRT.IntegrationTests/Api/AccountsCacheTests.cs`: GET grava com TTL; 2º GET vem do cache (alteração por SQL); PATCH/DELETE sobrescrevem
- [ ] T011 [US2] No mesmo arquivo: Redis em porta fechada → POST/GET/PATCH/DELETE funcionam e há aviso no log (FR-006)
- [ ] T012 `dotnet test KRT.IntegrationTests` verde (SC-002)

## Phase 5: Polish

- [ ] T013 Conferir que chaves e valores no Redis não têm CPF completo (`redis-cli` ou teste)
- [ ] T014 Subir a Api em dev com `redis:7-alpine` e conferir o 2º GET sem consulta ao banco (SC-003)
- [ ] T015 Atualizar a seção "Cache" do `docs/plan.md`: alteração e exclusão **sobrescrevem** a chave (não removem), e sem `ConnectionStrings:Cache` a Api usa o cache nulo; não tocar na linha da etapa 8
- [ ] T016 `dotnet test KRT.Tests` (sem Docker) e `dotnet test` da solução (com Docker) verdes (SC-001)
- [ ] T017 Marcar só a etapa 6 como concluída em `docs/plan.md`

## Dependências

Setup → US1 (serviço) → US2 (registro) → Integração da Api → Polish.
