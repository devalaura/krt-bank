# Implementation Plan: Outbox, worker e RabbitMQ

**Branch**: `feature/outbox` | **Date**: 2026-12-17 | **Spec**: [spec.md](spec.md)

## Summary

Um `OutboxWorker` (`BackgroundService` hospedado na Api) lê em lotes os eventos pendentes com `FOR UPDATE SKIP LOCKED`, um por conta e em ordem, publica no exchange topic `krt.accounts` do RabbitMQ com publisher confirms, remove a conta do cache e marca o evento como processado. RabbitMQ fora do ar pausa o lote sem gastar tentativas; falha do próprio evento soma tentativas e, na 3ª, marca o evento como falho.

## Technical Context

**Language/Version**: C# 12 / .NET 8
**Primary Dependencies**: `RabbitMQ.Client` 7.x (API assíncrona, publisher confirms integrados) na Infrastructure; `Testcontainers.RabbitMq` no KRT.IntegrationTests
**Storage**: PostgreSQL (tabela `OutboxMessages` ganha colunas)
**Testing**: KRT.Tests (sem I/O); KRT.IntegrationTests (Docker)
**Constraints**: evento sem nome/CPF; Api funciona sem RabbitMQ; sem senha no Git

## Constitution Check

| Regra | Como é atendida | Status |
|---|---|---|
| 1. Application define interfaces, Infrastructure implementa | `IEventPublisher` (Application) ← `RabbitMqEventPublisher` (Infrastructure) | ✅ |
| 1. Controllers sem regra | Worker é serviço da Infrastructure; controllers não mudam | ✅ |
| 3. Biblioteca só se resolve problema da spec | RabbitMQ.Client: spec §5 (`docs/plan.md`); sem MassTransit (mais pesado que o necessário) | ✅ |
| 4. Testes unitários sem I/O | Regras de tentativa e routing key testadas sem banco nem broker | ✅ |
| 5. CPF fora de eventos e logs | Conteúdo do evento já sem nome/CPF (etapa 4); `LastError` só com tipo e mensagem da exceção do broker | ✅ |
| 5. Senhas fora do Git | user-secrets + variável de ambiente | ✅ |

## Design

### Estrutura

```text
KRT.Application/
├── Abstractions/IEventPublisher.cs        (assinatura muda: recebe EventMessage)
├── Abstractions/EventMessage.cs           (novo)
└── Accounts/AccountCacheKey.cs            (novo, público: account:v1:{id})

KRT.Infrastructure/
├── Messaging/
│   ├── MessagingOptions.cs / OutboxOptions.cs
│   ├── RabbitMqConnection.cs              (singleton, conexão preguiçosa e recuperável)
│   ├── RabbitMqEventPublisher.cs
│   ├── RoutingKey.cs                      (AccountCreated → account.created)
│   └── MessagingUnavailableException.cs   (internal)
├── Outbox/
│   ├── OutboxProcessor.cs                 (scoped: um lote)
│   └── OutboxWorker.cs                    (BackgroundService: laço)
├── Persistence/OutboxMessage.cs           (+ AccountId, AttemptCount, LastError, NextAttemptAt, FailedAt, RecordFailure)
├── Persistence/Migrations/…_OutboxRetries  (nova)
└── DependencyInjection.cs                 (registro condicional)
```

### Contratos

```csharp
public sealed record EventMessage(Guid EventId, string Type, string Content, DateTimeOffset OccurredAt);

public interface IEventPublisher
{
    Task PublishAsync(EventMessage message, CancellationToken ct);
}

public static class AccountCacheKey { public static string For(Guid id) => $"account:v1:{id}"; }
// AccountCache.Key passa a delegar para AccountCacheKey.For.
```

`IEventPublisher` hoje recebe `IDomainEvent`, mas o worker só tem a linha do Outbox (o `EventId` dos records é gerado na construção e não pode ser reconstruído). Nenhum código usa a interface ainda, então a assinatura muda sem impacto.

### OutboxMessage (colunas novas)

| Coluna | Tipo | Uso |
|---|---|---|
| `AccountId` | `uuid` | chave do cache sem ler o JSON; preenchida pelo `OutboxMessageFactory` |
| `AttemptCount` | `int`, default 0 | tentativas com falha do próprio evento |
| `LastError` | `varchar(500)` null | `"{ExceptionType}: {Message}"` truncado |
| `FailedAt` | `timestamptz` null | preenchido na tentativa `MaxAttempts` |

- Método `RecordFailure(Exception ex, DateTimeOffset now, int maxAttempts, TimeSpan retryDelay)` na própria entidade: `NextAttemptAt = now + retryDelay × 4^(tentativa−1)` (30 s, 2 min…); na última, `FailedAt`.
- Migration `OutboxRetryBackoff`: coluna `NextAttemptAt` e índice `("AccountId", "CreatedAt")` filtrado por `"ProcessedAt" IS NULL`, para a checagem de evento anterior da conta.
- Migration: adiciona colunas; preenche `AccountId` das linhas existentes com `("Content"->>'accountId')::uuid`; troca o índice parcial para `"ProcessedAt" IS NULL AND "FailedAt" IS NULL` (incluindo `CreatedAt` para a ordenação).

### OutboxProcessor.ProcessBatchAsync(ct) → int (quantidade lida)

1. `BeginTransactionAsync`.
2. `FromSql`: pendentes (`ProcessedAt` e `FailedAt` nulos) com `NextAttemptAt` nulo ou vencido, sem evento anterior da mesma conta ainda não publicado (`NOT EXISTS`), `ORDER BY "CreatedAt", "Id" LIMIT {batchSize} FOR UPDATE OF m SKIP LOCKED`.
3. Para cada mensagem, em ordem:
   - `publisher.PublishAsync(new EventMessage(m.Id, m.Type, m.Content, m.CreatedAt))`; o `Timestamp` AMQP é o `CreatedAt`.
   - Sucesso → `cache.RemoveAsync(AccountCacheKey.For(m.AccountId))` em try/catch (log de aviso) e `ProcessedAt = now`.
   - `MessagingUnavailableException` → para o lote (as demais seguem pendentes, sem tentativa).
   - Outra exceção → `m.RecordFailure(...)`; se ficou falho, `LogError` com `EventId` e `Type`.
4. `SaveChangesAsync` e `CommitAsync` (mesmo quando o lote parou no meio: o que foi publicado fica marcado).

### OutboxWorker

Laço até o cancelamento: cria escopo, chama o processor; se publicou algo, repete na hora; senão espera `PollingInterval` (via `TimeProvider`). Exceção inesperada (ex. banco fora) → `LogError` e espera o intervalo; o worker nunca morre. `Task.Yield()` no início para não atrasar a subida da Api.

### RabbitMqEventPublisher

- `RabbitMqConnection`: `ConnectionFactory { Uri, AutomaticRecoveryEnabled = true, ClientProvidedName = "krt-api" }`; conexão e canal criados na primeira publicação (a Api sobe sem RabbitMQ); canal com `publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true`; `ExchangeDeclareAsync("krt.accounts", ExchangeType.Topic, durable: true)` a cada novo canal.
- `PublishAsync`: `BasicPublishAsync(exchange, RoutingKey.From(type), mandatory: false, props, body)`, com `Persistent = true`, `MessageId = eventId`, `Type`, `ContentType = "application/json"`, `Timestamp`. O `await` volta só após o ack.
- Tradução: `BrokerUnreachableException`, `AlreadyClosedException`, `OperationInterruptedException` de conexão, `TimeoutException` e falha de socket → `MessagingUnavailableException` (descarta o canal para recriar). `PublishException` (nack) e o resto sobem como estão → contam tentativa.

### Configuração e registro

- `appsettings.json`: `ConnectionStrings:Messaging = "amqp://krt@localhost:5672"`; `"Outbox": { "PollingInterval": "00:00:05", "BatchSize": 50, "MaxAttempts": 3 }`.
- Senha em dev: `dotnet user-secrets set "ConnectionStrings:Messaging" "amqp://krt:<senha>@localhost:5672"`; container de dev: `docker run -d --name krt-rabbitmq -p 5672:5672 -p 15672:15672 -e RABBITMQ_DEFAULT_USER=krt -e RABBITMQ_DEFAULT_PASS=<senha> rabbitmq:3-management`.
- `AddInfrastructure`: com `Messaging` configurado → `RabbitMqConnection` e `IEventPublisher` singletons, `OutboxProcessor` scoped, `AddHostedService<OutboxWorker>()`; sem → nada disso, e `WarnIfMessagingIsDisabled` loga aviso na subida (mesmo padrão do cache).
- `KrtApiFactory` existente: `ConnectionStrings:Messaging = ""` (worker desligado nos testes de endpoint).

### Decisões

| Decisão | Origem |
|---|---|
| RabbitMQ em container em dev; Testcontainers.RabbitMq nos testes | Clarify |
| `ConnectionStrings:Messaging` sem senha; user-secrets / env | Clarify |
| 5 s / lote 50, configuráveis | Clarify |
| `FOR UPDATE SKIP LOCKED` | Clarify |
| 3 tentativas, depois `FailedAt` | Clarify (usuária escolheu 3) |
| Exchange topic `krt.accounts`; filas criadas pelas áreas | Clarify |
| Worker hospedado na própria Api | `docs/plan.md` ("OutboxWorker" na Infrastructure) |
| `IEventPublisher` recebe `EventMessage` | Plano: o worker só tem a linha do Outbox |
| Coluna `AccountId` no Outbox | Plano: não depender do formato do JSON para a chave do cache |
| `AccountCacheKey` público na Application | Plano: worker e casos de uso usam a mesma chave |
| Sem `Messaging` → worker não registrado + aviso | Plano: mesmo padrão do cache nulo |
| Transação aberta durante a publicação do lote | Plano: é o que mantém o `SKIP LOCKED`; lote de 50 com confirms é curto |

## Testes

**Unitários (KRT.Tests)**
- `OutboxMessageTests`: `RecordFailure` soma tentativas, trunca `LastError` em 500, grava `FailedAt` só na 3ª.
- `RoutingKeyTests`: três tipos → `account.created`/`account.updated`/`account.deleted`.
- `OutboxMessageFactoryTests` (existente): + `AccountId`.
- `AccountCacheKeyTests`: formato `account:v1:{id}` igual ao `AccountCache.Key`.

**Integração (KRT.IntegrationTests)**
- `RabbitMqFixture` (Testcontainers.RabbitMq) e fila de teste ligada a `krt.accounts` com `account.#`.
- `RabbitMqEventPublisherTests`: mensagem chega com routing key, `MessageId`, corpo e persistência; broker em porta fechada → `MessagingUnavailableException`.
- `OutboxProcessorTests` (PostgreSQL + Redis + RabbitMQ):
  - conta criada → processa → mensagem na fila, `ProcessedAt` preenchido, chave do cache removida;
  - publisher em porta fechada → nada marcado, `AttemptCount` 0;
  - publisher substituto que sempre lança → `AttemptCount` 1, 2, 3 e `FailedAt` na 3ª; depois não é mais lido;
  - dois processors em paralelo sobre 100 eventos → cada `eventId` publicado uma vez;
  - Redis fora → publica mesmo assim.
- `Api/OutboxEndToEndTests`: factory com `Messaging` do container → `POST /accounts` → mensagem `account.created` na fila em até 10 s.

## Complexity Tracking

| Item | Por quê | Alternativa mais simples rejeitada |
|---|---|---|
| Colunas `AttemptCount`, `LastError`, `FailedAt` | Pedido no clarify (parar após 3) | Tentar para sempre: log infinito |
| Transação com `SKIP LOCKED` | Pedido no clarify (várias instâncias) | Assumir instância única |

## Ajustes na implementação

- Além do `ContinuationTimeout`, `PublishAsync` tem um prazo de 5 s que cobre conectar e esperar a confirmação.
- Falha ao conectar ou declarar o exchange, canal fechado por qualquer código diferente de 406 (precondição) e 311 (mensagem grande demais), e timeout contam como RabbitMQ indisponível: não gastam tentativa.
- O worker só relê na hora quando o lote cheio foi todo publicado; `ProcessBatchAsync` devolve a quantidade publicada. Assim, um evento recusado não gasta as 3 tentativas em sequência.
- Pacotes a mais na Infrastructure: `Microsoft.Extensions.Hosting.Abstractions` e `Microsoft.Extensions.Configuration.Binder`.

## Code review 2026-12-17

| Achado | Mudança |
|---|---|
| 3 tentativas gastas em ~10 s | `NextAttemptAt` com espera crescente (`Outbox:RetryDelay` 30 s, ×4); a leitura ignora eventos antes da hora |
| Chave do cache apagada a cada leitura com o RabbitMQ fora | Remoção depois da publicação |
| Evento recusado não segurava os seguintes da conta | `NOT EXISTS` de evento anterior não publicado; worker relê na hora se publicou algo |
| `Timestamp` AMQP com a hora do envio | `EventMessage.OccurredAt` (= `CreatedAt` do Outbox) |
