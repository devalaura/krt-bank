# Feature Specification: Cache com Redis

**Feature Branch**: `feature/cache`
**Created**: 2026-12-17
**Status**: Draft
**Input**: Etapa 6 de `docs/plan.md`: "Cache com Redis"
**Fontes**: `docs/constitution.md` (prevalece), `docs/spec.md` §6, `docs/plan.md` "Cache", etapas 3 e 5

## Escopo

Dentro: `RedisCacheService : ICacheService` na KRT.Infrastructure, configuração e registro (com o `NullCacheService` como alternativa quando não há configuração), comportamento com Redis fora do ar, testes unitários e de integração.

Fora: RabbitMQ, `OutboxWorker` (incluindo a segunda remoção da chave), `docker-compose.yml`. A lógica de cache dos casos de uso (chave, validade, `SetIfAbsent`, sobrescrita após alteração) já existe desde a etapa 3 e não muda.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Consultas repetidas não vão ao banco (Priority: P1)

**Independent Test**: integração com Redis e PostgreSQL em Testcontainers.

1. **Given** uma conta não consultada hoje, **When** `GET /accounts/{id}`, **Then** busca no banco e grava `account:v1:{id}` no Redis com validade até a próxima meia-noite de Brasília.
2. **Given** a conta já está no Redis, **When** `GET` de novo, **Then** responde a partir do Redis (o banco não é consultado).
3. **Given** uma conta em cache, **When** `PATCH` ou `DELETE`, **Then** a entrada é sobrescrita (dados novos ou marcador de excluída), e o `GET` seguinte reflete a mudança (200 atualizado ou 404).

### User Story 2 - Redis fora do ar (Priority: P1)

1. **Given** o Redis fora do ar, **When** `GET`, `PATCH`, `DELETE` ou `POST`, **Then** a operação funciona pelo banco e a falha do cache só aparece no log.
2. **Given** o Redis fora do ar ao subir a Api, **Then** a Api sobe mesmo assim e passa a usar o Redis quando ele voltar.
3. **Given** a connection string do Redis ausente, **Then** a Api sobe com o cache nulo e registra um aviso no log.

### Edge Cases

- Validade já vencida (`expiresAt` ≤ agora) não grava nada.
- Valor ilegível (outro formato) é apagado e tratado como ausente.
- O valor em cache nunca contém o CPF completo (é o `AccountResponse` mascarado); a chave só tem o ID.
- Cancelamento da requisição não deixa a operação do Redis pendurada além do timeout.

## Requirements *(mandatory)*

- **FR-001**: `RedisCacheService` MUST implementar os quatro métodos de `ICacheService`, com `SetIfAbsentAsync` atômico (`SET NX`).
- **FR-002**: Valores MUST ser serializados em JSON (System.Text.Json) e a validade MUST ser absoluta (`expiresAt`), convertida em TTL a partir do `TimeProvider`.
- **FR-003**: A connection string MUST vir de `ConnectionStrings:Cache` (appsettings, sem senha; `ConnectionStrings__Cache` no container).
- **FR-004**: Sem `ConnectionStrings:Cache`, o `NullCacheService` MUST ser registrado e um aviso MUST ser logado na subida.
- **FR-005**: A Api MUST subir e funcionar com o Redis fora do ar, reconectando sozinha; os timeouts (conexão, síncrono e assíncrono) são de 1 s, menores que o padrão de 5 s, porque o cache é opcional e o banco sempre responde. Com a conexão caída, os comandos MUST falhar na hora (`BacklogPolicy.FailFast`), sem esperar o timeout.
- **FR-006**: Falhas do Redis MUST NOT falhar nenhuma operação (já garantido pelos casos de uso, que capturam e logam).
- **FR-007**: Testes unitários MUST NOT acessar o Redis; integração usa Testcontainers.Redis.

## Success Criteria *(mandatory)*

- **SC-001**: `dotnet test KRT.Tests` verde sem Docker.
- **SC-002**: `dotnet test KRT.IntegrationTests` verde com Docker, incluindo o cenário com Redis fora do ar.
- **SC-003**: Em dev, com `docker run -d -p 6379:6379 redis:7-alpine`, o segundo `GET` da mesma conta não consulta o banco.

## Assumptions

- Redis 7 sem senha em dev (local) e nos testes.

## Clarifications

### Session 2026-12-17

- Q: Como rodar o Redis em dev e nos testes? → A: Em dev, container `redis:7-alpine` subido à mão (substituído pelo compose da etapa 8); nos testes, Testcontainers.Redis.
- Q: Onde fica a connection string? → A: `ConnectionStrings:Cache = "localhost:6379"` no `appsettings.json`, sem senha; `ConnectionStrings__Cache` no container.
- Q: Timeouts? → A: Padrão do StackExchange.Redis (5 s).
- Q: Com o Redis parado, cada requisição levava cerca de 12 s; esperar ou falhar na hora? → A: Falhar na hora (`BacklogPolicy.FailFast`), sem mudar os timeouts.
- Q: Sem connection string? → A: Usa o `NullCacheService` e loga um aviso.

### Code review 2026-12-17

- Timeouts de 5 s deixavam cada requisição até ~10 s mais lenta com o Redis travado → passam a 1 s.
- Com FailFast, as duas tentativas de gravação após PATCH/DELETE falhavam juntas numa queda curta → a segunda espera 1 s (`AccountCache.RetryDelay`).
- Valor ilegível nunca era substituído (o GET só grava em chave vazia) → `RedisCacheService.GetAsync` apaga a chave e devolve vazio; a chave passa a `account:v1:{id}`.
- O aviso de cache nulo conectava ao Redis na subida → passa a ler a configuração.
