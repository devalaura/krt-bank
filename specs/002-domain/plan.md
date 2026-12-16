# Implementation Plan: Domain da conta e seus testes

**Branch**: `feature/domain` | **Date**: 2026-12-16 | **Spec**: [spec.md](spec.md)
**Input**: `specs/002-domain/spec.md`, etapa 2 de `docs/plan.md`

## Summary

Criar no KRT.Domain a entidade `Account`, os value objects `Cpf` e `FullName`, o enum `AccountStatus`, os eventos de domínio, a `DomainException` e a interface `IAccountRepository`, sem nenhuma dependência externa. Cobrir as regras com testes unitários xUnit no KRT.Tests.

## Technical Context

**Language/Version**: C# 12 / .NET 8 (`global.json`)
**Primary Dependencies**: nenhuma no Domain; xUnit no KRT.Tests (já referenciado)
**Storage**: N/A nesta etapa (só a interface do repositório)
**Testing**: xUnit, `dotnet test`
**Target Platform**: biblioteca de classes
**Project Type**: Clean Architecture (Domain / Application / Infrastructure / Api / Tests)
**Constraints**: Domain sem `PackageReference`/`ProjectReference`; código em inglês; testes sem I/O
**Scale/Scope**: ~10 arquivos no Domain, 3 arquivos de teste

## Constitution Check

| Regra | Como é atendida | Status |
|---|---|---|
| 1. Domain sem dependências | Só BCL; `IAccountRepository` usa apenas tipos do Domain e `CancellationToken` | ✅ |
| 2. Regras em `Account`, `Cpf`, `FullName`; objeto inválido não existe; estado muda só por métodos | Construtores privados, fábricas `Create` que validam, setters privados | ✅ |
| 3. Inglês, UpperCamelCase, solução mais simples | Sem bibliotecas, sem classe base genérica de entidade | ✅ |
| 4. Toda regra com teste unitário; sem I/O | Testes de `Cpf`, `FullName`, `Account` | ✅ |
| 5. CPF completo fora de eventos e logs | Eventos sem CPF; `Cpf.ToString()` devolve a forma mascarada | ✅ |
| 6. Commit pequeno compilando | Etapa termina com `dotnet test` verde | ✅ |

## Design

### Estrutura

```text
KRT.Domain/
├── Accounts/
│   ├── Account.cs
│   ├── AccountStatus.cs
│   ├── Cpf.cs
│   ├── FullName.cs
│   └── IAccountRepository.cs
├── Events/
│   ├── IDomainEvent.cs
│   ├── AccountCreated.cs
│   ├── AccountUpdated.cs
│   └── AccountDeleted.cs
└── Exceptions/
    └── DomainException.cs

KRT.Tests/
└── Domain/
    ├── CpfTests.cs
    ├── FullNameTests.cs
    └── AccountTests.cs
```

Remover `KRT.Domain/Class1.cs` e `KRT.Tests/UnitTest1.cs`.

### Tipos

- **`DomainException : Exception`** — construtor com `string message`.
- **`AccountStatus`** — `enum { Active, Inactive }`.
- **`Cpf`** (`sealed record` com construtor privado)
  - `string Value` — 11 dígitos, sem máscara.
  - `static Cpf Create(string? value)` — remove `.` e `-`, exige 11 dígitos numéricos, rejeita todos iguais, valida os dois dígitos verificadores; senão `DomainException`.
  - `string Masked` — `***.` + dígitos 4–6 + `.` + dígitos 7–9 + `-**`.
  - `ToString()` → `Masked` (evita vazar o CPF por interpolação em log).
- **`FullName`** (`sealed record` com construtor privado)
  - `string Value` — normalizado (trim e espaços múltiplos colapsados).
  - `static FullName Create(string? value)` — exige ≥ 2 palavras só com letras (incl. acentuadas, `char.IsLetter`), `-` e `'`; a primeira e a última palavra têm ≥ 2 letras; uma palavra do meio pode ter uma letra só; senão `DomainException`.
  - Conectivos como "da", "de" e "e" passam ("Maria e Silva"); nome ou sobrenome de uma letra ("M Silva", "Maria S") é recusado.
- **`IDomainEvent`** — `Guid EventId`, `Guid AccountId`, `AccountStatus Status`, `DateTimeOffset OccurredAt`.
- **`AccountCreated` / `AccountUpdated` / `AccountDeleted`** — `sealed record` implementando `IDomainEvent`; `EventId = Guid.NewGuid()` na criação. Sem nome e sem CPF.
- **`Account`**
  - Propriedades com setter privado: `Guid Id`, `FullName HolderName`, `Cpf Cpf`, `AccountStatus Status`, `DateTimeOffset CreatedAt`, `DateTimeOffset? UpdatedAt`, `DateTimeOffset? DeletedAt`, `bool IsDeleted => DeletedAt is not null`.
  - `IReadOnlyCollection<IDomainEvent> DomainEvents` + `void ClearDomainEvents()`.
  - Construtor privado sem parâmetros (para o EF na etapa 4).
  - `static Account Create(FullName holderName, Cpf cpf, DateTimeOffset now)` — `Id = Guid.NewGuid()`, `Active`, `CreatedAt = now`, registra `AccountCreated`.
  - `bool Update(FullName? holderName, AccountStatus? status, DateTimeOffset now)` — lança se excluída; aplica só o que é diferente do atual; se algo mudou, `UpdatedAt = now`, registra **um** `AccountUpdated` e retorna `true`; senão retorna `false` sem efeito. Atende ao PATCH (nome, status ou ambos) num só evento. "Nenhum campo enviado" é validação do caso de uso (etapa 3), não do Domain.
  - `void Delete(DateTimeOffset now)` — lança se já excluída; `DeletedAt = now`, `UpdatedAt = now`, `Status = Inactive`, registra `AccountDeleted`.
  - Status inválido vindo como string é problema da Application/Api; o Domain só recebe o enum.
- **`IAccountRepository`**
  - `Task<Account?> GetByIdAsync(Guid id, CancellationToken ct)` — só contas não excluídas.
  - `Task<bool> ExistsByCpfAsync(Cpf cpf, CancellationToken ct)` — só contas não excluídas.
  - `Task AddAsync(Account account, CancellationToken ct)`
  - `Task UpdateAsync(Account account, CancellationToken ct)`

### Decisões (clarify e plano)

| Decisão | Origem |
|---|---|
| Eventos acumulados em `Account.DomainEvents` | Clarify |
| `DomainException` para dado inválido | Clarify |
| Operar em conta excluída lança `DomainException` | Clarify |
| `DateTimeOffset now` por parâmetro | Clarify |
| Método único `Update` (em vez de `Rename`/`Activate`/`Deactivate`), retorna `bool` | Plano: um PATCH gera um só evento, e a regra "sem mudança, sem evento" fica no Domain |
| `Delete` também preenche `UpdatedAt` | Plano: a conta mudou de estado |
| `Cpf.ToString()` devolve a forma mascarada | Constituição §5 |

## Testes (KRT.Tests/Domain)

CPFs de exemplo gerados por algoritmo (ex.: `529.982.247-25`), sem ligação com pessoas.

- **CpfTests**: válido sem máscara; válido com máscara (normaliza); dígito errado; todos iguais; vazio/nulo/espaços; tamanho errado; letras; `Masked` = `***.982.247-**`; `ToString()` mascarado.
- **FullNameTests**: nome e sobrenome; só primeiro nome; vazio/nulo; acento, hífen e apóstrofo; espaços extras normalizados; conectivo de uma letra no meio aceito; nome ou sobrenome de uma letra recusado; dígitos recusados.
- **AccountTests**: nasce Active com Id, CreatedAt e `AccountCreated`; altera nome (UpdatedAt + `AccountUpdated`); inativa; ativa; nome e status juntos geram um evento; valores iguais → `false`, sem UpdatedAt e sem evento; exclusão marca DeletedAt, Inactive e `AccountDeleted` com status Inactive; Update e Delete em conta excluída lançam; eventos não carregam CPF; `ClearDomainEvents` esvazia a lista.

## Complexity Tracking

Nenhuma violação da constituição.
