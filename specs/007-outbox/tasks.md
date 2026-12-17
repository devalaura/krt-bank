# Tasks: Outbox, worker e RabbitMQ

**Input**: `specs/007-outbox/spec.md`, `specs/007-outbox/plan.md`
**Pré-requisito**: Docker rodando para os testes de integração.
**Tests**: obrigatórios. `[P]` = pode rodar em paralelo.

## Phase 1: Setup

- [ ] T001 Adicionar `RabbitMQ.Client` 7.x ao `KRT.Infrastructure.csproj` e `Testcontainers.RabbitMq` (mesma versão dos outros Testcontainers) ao `KRT.IntegrationTests.csproj`
- [ ] T002 `appsettings.json`: `ConnectionStrings:Messaging` sem senha e seção `Outbox` (FR-001, FR-007)

## Phase 2: Foundational

- [ ] T003 [P] Criar `EventMessage` e mudar `IEventPublisher.PublishAsync` para recebê-lo (KRT.Application/Abstractions)
- [ ] T004 [P] Criar `AccountCacheKey` público e fazer `AccountCache.Key` delegar a ele; teste em `KRT.Tests/Application/AccountCacheKeyTests.cs`
- [ ] T005 Escrever `KRT.Tests/Infrastructure/OutboxMessageTests.cs` e acrescentar `AccountId`, `AttemptCount`, `LastError`, `FailedAt` e `RecordFailure` ao `OutboxMessage` (FR-006)
- [ ] T006 Atualizar `OutboxMessageConfiguration` (colunas e índice parcial) e `OutboxMessageFactory` (`AccountId`); ajustar `OutboxMessageFactoryTests` e `AccountModelTests`
- [ ] T007 Gerar a migration `OutboxRetries` com o preenchimento de `AccountId` das linhas existentes; revisar o SQL

## Phase 3: US1 - Publicar no RabbitMQ (P1)

- [ ] T008 [P] [US1] Escrever `KRT.Tests/Infrastructure/RoutingKeyTests.cs` e implementar `RoutingKey`
- [ ] T009 [US1] Criar `RabbitMqFixture` e `RabbitMqEventPublisherTests` (devem falhar)
- [ ] T010 [US1] Implementar `MessagingUnavailableException`, `RabbitMqConnection` e `RabbitMqEventPublisher` (FR-004, FR-005, FR-009)

## Phase 4: US1–US5 - Processor e worker

- [ ] T011 Escrever `KRT.IntegrationTests/OutboxProcessorTests.cs`: sucesso com remoção do cache (US1, US2), RabbitMQ fora (US3), falha repetida até `FailedAt` (US4), dois processors (US5), Redis fora (US2.2) — devem falhar
- [ ] T012 Implementar `KRT.Infrastructure/Outbox/OutboxProcessor.cs` com `FOR UPDATE SKIP LOCKED` (FR-001, FR-002, FR-003, FR-005, FR-006)
- [ ] T013 Implementar `KRT.Infrastructure/Outbox/OutboxWorker.cs` (laço, lote cheio relê, nunca morre)
- [ ] T014 `AddInfrastructure`: registro condicional a `ConnectionStrings:Messaging`; `WarnIfMessagingIsDisabled` chamado no `Program.cs` (FR-008)
- [ ] T015 `KrtApiFactory`: `Messaging` configurável, `""` nos testes existentes; escrever `Api/OutboxEndToEndTests.cs` (POST → mensagem na fila)
- [ ] T016 `dotnet test KRT.IntegrationTests` verde (SC-002)

## Phase 5: Polish

- [ ] T017 Conferir que `LastError`, logs e corpo das mensagens não têm nome nem CPF
- [ ] T018 Subir a Api em dev com o RabbitMQ em container, criar uma conta e ver a mensagem no painel numa fila ligada a `krt.accounts` (SC-003); parar o RabbitMQ e conferir que a Api segue respondendo
- [ ] T019 Atualizar `docs/plan.md` "Eventos" (exchange topic `krt.accounts`, routing keys, `SKIP LOCKED`, 3 tentativas e `FailedAt`) e o parágrafo do worker na seção "Cache"; não tocar na linha da etapa 8
- [ ] T020 `dotnet test KRT.Tests` (sem Docker) e `dotnet test` da solução (com Docker) verdes (SC-001)
- [ ] T021 Marcar só a etapa 7 como concluída em `docs/plan.md`

## Dependências

Setup → Foundational (T003–T007) → Publisher (T008–T010) → Processor/worker (T011–T016) → Polish. T003, T004 e T008 podem rodar em paralelo.
