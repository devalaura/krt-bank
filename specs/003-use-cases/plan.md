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
│   └── AccountCacheKey.cs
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
└── DeleteAccountTests.cs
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
    Task RemoveAsync(string key, CancellationToken ct);
}

public interface IEventPublisher
{
    Task PublishAsync(IDomainEvent domainEvent, CancellationToken ct);
}

internal static class AccountCacheKey { public static string For(Guid id) => $"account:{id}"; }
```

Exceções: `ValidationException(string message)`, `AccountNotFoundException(Guid id)` com mensagem `"Account not found."`, `DuplicateCpfException()` com `"An account with this CPF already exists."` (sem o CPF na mensagem).

### Casos de uso

Todos recebem por construtor o que usam, entre `IAccountRepository`, `ICacheService`, `TimeProvider` e `ILogger<T>`.

- **CreateAccount.ExecuteAsync(CreateAccountRequest, ct) → AccountResponse**
  1. `FullName.Create`, `Cpf.Create` (lançam `DomainException`).
  2. `ExistsByCpfAsync` → `DuplicateCpfException`.
  3. `Account.Create(name, cpf, time.GetUtcNow())`; `AddAsync`; retorna `AccountResponse.From`.
- **GetAccount.ExecuteAsync(Guid id, ct) → AccountResponse**
  1. `cache.GetAsync<AccountResponse>(key)` dentro de try/catch; hit → retorna.
  2. `GetByIdAsync`; nulo → `AccountNotFoundException`.
  3. `cache.SetAsync(key, response, NextMidnightInBrasilia(now))` em try/catch; retorna.
  - `NextMidnightInBrasilia`: converte `now` para `America/Sao_Paulo` (`TimeZoneInfo.FindSystemTimeZoneById`), pega a data seguinte às 00:00 local e converte de volta para `DateTimeOffset`. Método `internal static` testável.
- **UpdateAccount.ExecuteAsync(Guid id, UpdateAccountRequest, ct) → AccountResponse**
  1. Ambos nulos → `ValidationException("At least one field must be provided.")`.
  2. Nome → `FullName.Create`; status → só `"Active"`/`"Inactive"` (case-insensitive, comparação de string explícita, sem `Enum.TryParse`, para recusar `"1"`) senão `ValidationException("Status must be Active or Inactive.")`. Validação antes de ir ao repositório.
  3. `GetByIdAsync` → `AccountNotFoundException`.
  4. `account.Update(name, status, now)`; se `false`, retorna sem salvar e sem mexer no cache.
  5. `UpdateAsync`; `RemoveAsync(key)` em try/catch; retorna.
- **DeleteAccount.ExecuteAsync(Guid id, ct)**
  1. `GetByIdAsync` → `AccountNotFoundException`.
  2. `account.Delete(now)`; `UpdateAsync`; `RemoveAsync(key)` em try/catch.

Falhas do cache: `catch (Exception ex)` exceto `OperationCanceledException`; `logger.LogWarning(ex, "Cache unavailable for account {AccountId}", id)`.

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
| Fuso `America/Sao_Paulo` em vez de offset fixo -03:00 | Plano: correto se o horário de verão voltar |

## Testes (KRT.Tests/Application)

Adicionar `NSubstitute` ao KRT.Tests. `TimeProvider` substituído com `Substitute.For<TimeProvider>()` e `GetUtcNow().Returns(...)`. CPFs de exemplo gerados por algoritmo.

- **CreateAccount**: grava a conta com `AccountCreated`; nome inválido e CPF inválido não consultam o repositório; CPF repetido lança `DuplicateCpfException` sem `AddAsync`; resposta com CPF mascarado.
- **GetAccount**: hit não chama o repositório; miss busca e grava com chave e validade certas; `GetAsync` e `SetAsync` lançando → retorna pelo banco; ID inexistente lança e não grava; `NextMidnightInBrasilia` (ex.: 2026-12-16T13:20Z → 2026-12-17T03:00Z; 2026-12-17T02:30Z → 2026-12-17T03:00Z; 2026-12-17T03:00Z → 2026-12-18T03:00Z).
- **UpdateAccount**: só nome; só status (case-insensitive); ambos → um evento; nenhum campo; status inválido e `"1"`; nome inválido; valores iguais não salvam, não removem do cache e não geram evento; ID inexistente; falha no `RemoveAsync` não falha.
- **DeleteAccount**: chama `UpdateAsync` com `DeletedAt` e `Inactive` e `AccountDeleted`; remove do cache; ID inexistente não altera nada; falha no `RemoveAsync` não falha.

## Complexity Tracking

Nenhuma violação.
