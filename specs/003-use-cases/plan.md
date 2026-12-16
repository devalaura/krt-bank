# Implementation Plan: Casos de uso e seus testes

**Branch**: `feature/use-cases` | **Date**: 2026-12-16 | **Spec**: [spec.md](spec.md)

## Summary

Criar na KRT.Application os quatro casos de uso como classes simples com `ExecuteAsync`, os DTOs, as interfaces `ICacheService` e `IEventPublisher` e três exceções. Testar tudo com xUnit e NSubstitute, substituindo `IAccountRepository`, `ICacheService`, `TimeProvider` e `ILogger`.

## Technical Context

**Language/Version**: C# 12 / .NET 8
**Primary Dependencies**: KRT.Domain; `Microsoft.Extensions.Logging.Abstractions` (Application); `NSubstitute` (Tests)
**Testing**: xUnit + NSubstitute, `dotnet test`
**Constraints**: Application → só Domain; sem MediatR, AutoMapper ou FluentValidation (constituição §3: nenhum resolve problema da spec)

## Constitution Check

| Regra | Como é atendida | Status |
|---|---|---|
| 1. Application depende só do Domain; define interfaces | `ICacheService`, `IEventPublisher` declaradas aqui; `IAccountRepository` vem do Domain | ✅ |
| 1. Controllers sem regra | Toda regra fica nos casos de uso; o controller (etapa 5) só chama `ExecuteAsync` | ✅ |
| 2. Estado só por métodos da entidade | Casos de uso chamam `Account.Create/Update/Delete` | ✅ |
| 3. Uma responsabilidade; mais simples | Uma classe por caso de uso, sem mediator | ✅ |
| 3. Biblioteca só se resolve problema da spec | Logging.Abstractions: spec §7 (detalhe no log) e §6 (cache fora do ar); NSubstitute: já no `docs/plan.md` | ✅ |
| 4. Testes sem I/O | Tudo substituído por NSubstitute | ✅ |
| 5. CPF fora de cache e logs | Cache guarda `AccountResponse` mascarado; logs só com `AccountId` | ✅ |

## Design

### Estrutura

```text
KRT.Application/
├── Accounts/
│   ├── CreateAccount.cs
│   ├── GetAccount.cs
│   ├── UpdateAccount.cs
│   ├── DeleteAccount.cs
│   ├── CreateAccountRequest.cs
│   ├── UpdateAccountRequest.cs
│   ├── AccountResponse.cs
│   ├── AccountCache.cs
│   ├── CachedAccount.cs
│   └── ChangeTime.cs
├── Abstractions/
│   ├── ICacheService.cs
│   └── IEventPublisher.cs
└── Exceptions/
    ├── ValidationException.cs
    ├── AccountNotFoundException.cs
    └── DuplicateCpfException.cs

KRT.Tests/Application/
├── CreateAccountTests.cs
├── GetAccountTests.cs
├── UpdateAccountTests.cs
├── DeleteAccountTests.cs
└── AccountCacheTests.cs
```

### Contratos

```csharp
public sealed record CreateAccountRequest(string? HolderName, string? Cpf);
public sealed record UpdateAccountRequest(string? HolderName, string? Status);
public sealed record AccountResponse(Guid Id, string HolderName, string Cpf, string Status,
                                     DateTimeOffset CreatedAt, DateTimeOffset? UpdatedAt)
{
    public static AccountResponse From(Account account); // Cpf = account.Cpf.Masked, Status = account.Status.ToString()
}

public interface ICacheService
{
    Task<T?> GetAsync<T>(string key, CancellationToken ct);
    Task SetAsync<T>(string key, T value, DateTimeOffset expiresAt, CancellationToken ct);
    Task<bool> SetIfAbsentAsync<T>(string key, T value, DateTimeOffset expiresAt, CancellationToken ct); // Redis SET NX
    Task RemoveAsync(string key, CancellationToken ct);
}

public interface IEventPublisher
{
    Task PublishAsync(IDomainEvent domainEvent, CancellationToken ct);
}

internal sealed record CachedAccount(AccountResponse? Account); // Account null = conta excluída

internal static class AccountCache
{
    public static string Key(Guid id) => $"account:{id}";
    public static DateTimeOffset NextMidnightInBrasilia(DateTimeOffset now);
    public static Task WriteAfterChangeAsync(this ICacheService cache, Guid id, CachedAccount entry,
                                             DateTimeOffset now, ILogger logger);
}

internal static class ChangeTime { public static DateTimeOffset For(Account account, TimeProvider time); }
```

Exceções: `ValidationException(string message)`, `AccountNotFoundException(Guid id)` com mensagem `"Account not found."`, `DuplicateCpfException()` com `"An account with this CPF already exists."` (sem o CPF na mensagem).

### Casos de uso

Todos recebem por construtor o que usam, entre `IAccountRepository`, `ICacheService`, `TimeProvider` e `ILogger<T>`.

- **CreateAccount.ExecuteAsync(CreateAccountRequest, ct) → AccountResponse**
  1. `FullName.Create`, `Cpf.Create` (lançam `DomainException`).
  2. `ExistsByCpfAsync` → `DuplicateCpfException`.
  3. `Account.Create(name, cpf, time.GetUtcNow())`; `AddAsync`; retorna `AccountResponse.From`.
- **GetAccount.ExecuteAsync(Guid id, ct) → AccountResponse**
  1. `cache.GetAsync<CachedAccount>(key)` dentro de try/catch; hit com conta → retorna; hit com marca de excluída → `AccountNotFoundException`.
  2. `GetByIdAsync`; nulo → `AccountNotFoundException`.
  3. `cache.SetIfAbsentAsync(key, new CachedAccount(response), NextMidnightInBrasilia(now))` em try/catch; retorna. Só preenche chave vazia: se um PATCH/DELETE gravou a chave depois que este GET leu o banco, a gravação dele prevalece.
  - `NextMidnightInBrasilia` (em `AccountCache`): converte `now` para `America/Sao_Paulo`, pega a data seguinte às 00:00 local e converte de volta para `DateTimeOffset`. O fuso é resolvido na primeira chamada; sem dados de fuso no host (ex.: imagem Alpine sem `tzdata`), usa UTC-3 fixo, que é o horário de Brasília desde 2019.
- **UpdateAccount.ExecuteAsync(Guid id, UpdateAccountRequest, ct) → AccountResponse**
  1. Ambos nulos → `ValidationException("At least one field must be provided.")`.
  2. Nome → `FullName.Create`; status → só `"Active"`/`"Inactive"` (case-insensitive, ignorando espaços nas pontas, comparação de string explícita, sem `Enum.TryParse`, para recusar `"1"`) senão `ValidationException("Status must be Active or Inactive.")`. Validação antes de ir ao repositório.
  3. `GetByIdAsync` → `AccountNotFoundException`.
  4. `now = ChangeTime.For(account, time)`; `account.Update(name, status, now)`; se `false`, retorna sem salvar e sem mexer no cache.
  5. `UpdateAsync`; `WriteAfterChangeAsync(id, new CachedAccount(response), now)`; retorna.
- **DeleteAccount.ExecuteAsync(Guid id, ct)**
  1. `GetByIdAsync` → `AccountNotFoundException`.
  2. `now = ChangeTime.For(account, time)`; `account.Delete(now)`; `UpdateAsync`; `WriteAfterChangeAsync(id, new CachedAccount(null), now)`.

`ChangeTime.For`: o maior entre `time.GetUtcNow()` e `UpdatedAt ?? CreatedAt`, para que um relógio de instância alguns milissegundos atrasado não recuse um pedido válido.

`WriteAfterChangeAsync`: sobrescreve a chave (`SetAsync`) até a próxima meia-noite com `CancellationToken.None` (roda depois de salvar); tenta duas vezes; se as duas falharem, registra `LogError` e não falha o caso de uso.

Falhas de leitura/gravação no `GetAccount`: `catch (Exception ex)` exceto quando o pedido foi cancelado; `logger.LogWarning(ex, "Cache unavailable for account {AccountId}", id)`.

### Decisões

| Decisão | Origem |
|---|---|
| Repositório grava conta + `DomainEvents` (Outbox) numa transação | Clarify |
| Exceções para 400/404/409 | Clarify |
| TTL calculado no `GetAccount` com `TimeProvider` | Clarify |
| Cache guarda `AccountResponse` mascarado | Clarify |
| Classes concretas com `ExecuteAsync`, sem interface por caso de uso | Plano (mais simples; NSubstitute substitui as dependências, não o caso de uso) |
| Validação da entrada antes do repositório | Plano: recusa não toca no banco |
| Status aceito só como texto `Active`/`Inactive` | `docs/plan.md` |
| Fuso `America/Sao_Paulo` em vez de offset fixo -03:00 | Plano: correto se o horário de verão voltar; UTC-3 fixo só se o host não tiver o fuso |
| PATCH/DELETE sobrescrevem o cache (resposta nova ou marca de excluída) e o GET só grava em chave vazia | Revisão do PR #2: remover a chave deixava um GET concorrente gravar a versão antiga até a meia-noite |
| Data da alteração nunca anterior à última alteração | Revisão do PR #2: relógios de instâncias diferentes |

## Testes (KRT.Tests/Application)

Adicionar `NSubstitute` ao KRT.Tests. `TimeProvider` substituído com `Substitute.For<TimeProvider>()` e `GetUtcNow().Returns(...)`. CPFs de exemplo gerados por algoritmo.

- **CreateAccount**: grava a conta com `AccountCreated`; nome inválido e CPF inválido não consultam o repositório; CPF repetido lança `DuplicateCpfException` sem `AddAsync`; resposta com CPF mascarado.
- **GetAccount**: hit não chama o repositório; marca de excluída → `AccountNotFoundException` sem repositório; miss busca e grava com `SetIfAbsentAsync`, chave e validade certas; `GetAsync` e `SetIfAbsentAsync` lançando → retorna pelo banco; ID inexistente lança e não grava.
- **AccountCache**: `NextMidnightInBrasilia` (2026-12-16T13:20Z → 2026-12-17T03:00Z; 2026-12-17T02:30Z → 2026-12-17T03:00Z; 2026-12-17T03:00Z → 2026-12-18T03:00Z; 2018-11-03T15:00Z → 2018-11-04T03:00Z, meia-noite pulada pelo horário de verão); fallback UTC-3; `WriteAfterChangeAsync` tenta de novo uma vez e nunca lança.
- **UpdateAccount**: só nome (grava a resposta nova no cache depois de salvar); só status (case-insensitive, com espaços); ambos → um evento; nenhum campo; status inválido, vazio e `"1"`; nome inválido; valores iguais não salvam, não mexem no cache e não geram evento; relógio atrasado usa a data da última alteração; ID inexistente; falha no cache não falha.
- **DeleteAccount**: chama `UpdateAsync` com `DeletedAt` e `Inactive` e `AccountDeleted`; grava a marca de excluída no cache; relógio atrasado usa a data da última alteração; ID inexistente não altera nada; falha no cache não falha.

## Complexity Tracking

Nenhuma violação.
