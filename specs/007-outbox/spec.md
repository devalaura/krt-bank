# Feature Specification: Outbox, worker e RabbitMQ

**Feature Branch**: `feature/outbox`
**Created**: 2026-12-17
**Status**: Draft
**Input**: Etapa 7 de `docs/plan.md`: "Outbox, worker e RabbitMQ"
**Fontes**: `docs/constitution.md` (prevalece), `docs/spec.md` §5 e §6, `docs/plan.md` "Eventos" e "Cache", etapas 4–6

## Escopo

Dentro: `OutboxWorker` (serviço em segundo plano na Api), implementação de `IEventPublisher` com RabbitMQ (exchange, confirmação de publicação), remoção da chave de cache pelo worker, marcação de processado, limite de tentativas, comportamento com o RabbitMQ fora do ar, configuração, registro, migration das colunas novas e testes.

Fora: `docker-compose.yml` e `Dockerfile` (etapa 8), README (etapa 9), os consumidores das outras áreas.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Avisar as outras áreas (Priority: P1)

**Independent Test**: integração com PostgreSQL, Redis e RabbitMQ em Testcontainers e uma fila de teste ligada ao exchange.

1. **Given** uma conta criada, atualizada ou excluída, **When** o worker roda, **Then** o evento é publicado no exchange `krt.accounts` com routing key `account.created`/`account.updated`/`account.deleted`, corpo no formato do `docs/plan.md`, `MessageId = eventId` e mensagem persistente.
2. **Given** a publicação confirmada pelo RabbitMQ (publisher confirm), **Then** o evento recebe `ProcessedAt`; sem confirmação, continua pendente.
3. **Given** duas áreas com filas próprias ligadas ao exchange, **Then** cada uma recebe o aviso de forma independente; uma área nova se liga sem mudança na Api.
4. **Given** um PATCH sem mudança ou uma operação recusada, **Then** nada é publicado (não há linha no Outbox).

### User Story 2 - Remover a conta do cache (Priority: P1)

1. **Given** um evento pendente de uma conta em cache, **When** o worker o processa, **Then** remove `account:v1:{accountId}` do Redis depois de publicar (com o RabbitMQ fora, nada é removido).
2. **Given** o Redis fora do ar, **Then** a falha é logada e a publicação segue.

### User Story 3 - RabbitMQ fora do ar (Priority: P1)

1. **Given** o RabbitMQ fora do ar, **When** o worker roda, **Then** nenhum evento é marcado nem perde tentativa, a Api segue respondendo normalmente, e os eventos são publicados quando o RabbitMQ voltar.
2. **Given** a Api sobe com o RabbitMQ fora, **Then** ela sobe mesmo assim.

### User Story 4 - Evento que falha sempre (Priority: P2)

1. **Given** um evento cuja publicação falha por causa dele (ex. recusado pelo broker), **Then** cada falha soma uma tentativa e grava o motivo; na 3ª, o evento é marcado como falho, sai da fila de leitura, fica no banco para análise e gera log de erro.

### User Story 5 - Várias instâncias (Priority: P2)

1. **Given** dois workers lendo o mesmo Outbox ao mesmo tempo, **Then** cada evento é publicado por apenas um deles.

### Edge Cases

- Um evento pode ser publicado mais de uma vez (ex. a Api cai entre a confirmação e o `ProcessedAt`); o consumidor ignora repetições pelo `eventId` (`docs/plan.md`).
- Sem fila ligada ao exchange, o RabbitMQ descarta a mensagem confirmada: o aviso só existe para áreas já ligadas.
- Eventos de uma mesma conta são publicados um de cada vez, na ordem de `CreatedAt`, mesmo com várias instâncias: um evento ainda não publicado (pendente, esperando nova tentativa ou falho) segura os seguintes da conta. Um evento falho segura a conta até ser reenviado à mão.
- O motivo da falha (`LastError`) e os logs não contêm nome nem CPF.

## Requirements *(mandatory)*

- **FR-001**: O worker MUST ler pendentes (`ProcessedAt` e `FailedAt` nulos) em ordem de `CreatedAt`, em lotes de `Outbox:BatchSize` (50), a cada `Outbox:PollingInterval` (5 s); se algo foi publicado, lê de novo sem esperar.
- **FR-002**: A leitura MUST usar `FOR UPDATE SKIP LOCKED` numa transação, para várias instâncias não publicarem o mesmo evento.
- **FR-003**: Para cada evento, o worker MUST publicar, remover a chave de cache da conta e marcar `ProcessedAt`.
- **FR-004**: `IEventPublisher` MUST publicar no exchange durável `krt.accounts` (topic), com publisher confirms, mensagem persistente, `MessageId = eventId`, `ContentType = application/json`; a Api declara só o exchange.
- **FR-005**: RabbitMQ indisponível MUST interromper o lote sem contar tentativa nem marcar nada.
- **FR-006**: Outra falha de publicação MUST somar `AttemptCount`, gravar `LastError` (sem dados pessoais, até 500 caracteres) e esperar antes da próxima tentativa (`NextAttemptAt`: `Outbox:RetryDelay`, 30 s, vezes 4 a cada nova falha); ao chegar em `Outbox:MaxAttempts` (3), gravar `FailedAt` e logar erro.
- **FR-007**: A conexão MUST vir de `ConnectionStrings:Messaging` (sem senha no appsettings; senha por user-secrets em dev e `ConnectionStrings__Messaging` no container).
- **FR-008**: Sem `ConnectionStrings:Messaging`, o worker MUST NOT ser registrado e um aviso MUST ser logado; os eventos ficam pendentes.
- **FR-009**: A Api MUST subir e responder com o RabbitMQ fora do ar.
- **FR-010**: Testes unitários sem I/O; integração com Testcontainers.RabbitMq.

## Success Criteria *(mandatory)*

- **SC-001**: `dotnet test KRT.Tests` verde sem Docker.
- **SC-002**: `dotnet test KRT.IntegrationTests` verde com Docker, incluindo RabbitMQ fora do ar, falha repetida e dois workers.
- **SC-003**: Em dev, após um `POST /accounts`, a mensagem aparece no painel do RabbitMQ numa fila ligada a `krt.accounts` em até ~5 s.

## Assumptions

- Em dev, o container do RabbitMQ é criado com `RABBITMQ_DEFAULT_USER=krt` e uma senha local guardada em user-secrets.

## Clarifications

### Session 2026-12-17

- Q: Como rodar o RabbitMQ em dev e nos testes? → A: Em dev, container `rabbitmq:3-management` subido à mão (substituído pelo compose da etapa 8); nos testes, Testcontainers.RabbitMq.
- Q: Credenciais? → A: `ConnectionStrings:Messaging = "amqp://krt@localhost:5672"` no appsettings, sem senha; senha por user-secrets em dev e `ConnectionStrings__Messaging` no container.
- Q: Intervalo e lote? → A: 5 s e 50, configuráveis; lote cheio relê na hora (o code review mudou para: relê na hora se algo foi publicado).
- Q: Várias instâncias? → A: `FOR UPDATE SKIP LOCKED`.
- Q: Evento que falha sempre? → A: Para após **3** tentativas (resposta da usuária); fica no banco para análise. Falha por RabbitMQ fora não conta.
- Q: Exchange e filas? → A: Exchange topic `krt.accounts`, routing key pelo tipo do evento; cada área cria e liga a própria fila.
- Q: Mensagem sem nenhuma fila ligada é descartada; guardar num alternate exchange? → A: Não. Aceitar e documentar (README na etapa 9).
- Q: Quanto esperar pelo broker? → A: 5 s (recomendação A3 da análise).

### Code review 2026-12-17

- As 3 tentativas eram gastas em ~10 s → cada nova tentativa espera `NextAttemptAt` (30 s, depois 2 min).
- Com o RabbitMQ fora, a chave do cache era apagada a cada leitura → removida só depois de publicar.
- Um evento recusado não segurava os seguintes da mesma conta → a leitura pula eventos com um evento anterior da conta ainda não publicado; o worker relê na hora sempre que algo foi publicado.
- O `Timestamp` AMQP era a hora do envio → passa a ser o `CreatedAt` do evento (`EventMessage.OccurredAt`).
