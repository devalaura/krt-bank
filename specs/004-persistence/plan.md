# Implementation Plan: PostgreSQL com EF Core e migrations

**Branch**: `feature/persistence` | **Date**: 2026-12-16 | **Spec**: [spec.md](spec.md)

## Summary

Implementar `IAccountRepository` com EF Core 8 e Npgsql na KRT.Infrastructure, gravando a conta e o Outbox num único `SaveChanges`, com filtro global de exclusão lógica e índice único parcial de CPF. Gerar a migration inicial, aplicá-la ao subir a Api em Development e testar com testes unitários de modelo (sem banco) e testes de integração com Testcontainers.

## Technical Context

**Language/Version**: C# 12 / .NET 8
**Primary Dependencies**:
- KRT.Infrastructure: `Npgsql.EntityFrameworkCore.PostgreSQL` 8.x, `Microsoft.EntityFrameworkCore.Design` 8.x (`PrivateAssets=all`)
- KRT.Api: `Microsoft.EntityFrameworkCore.Design` 8.x (startup project das migrations), `UserSecretsId`
- Ferramenta local: `dotnet-ef` 8.x em `.config/dotnet-tools.json`
- KRT.IntegrationTests (novo): xUnit, `Testcontainers.PostgreSql`
**Storage**: PostgreSQL 16 (imagem `postgres:16-alpine` nos testes)
**Testing**: `dotnet test KRT.Tests` (unitário, sem Docker); `dotnet test KRT.IntegrationTests` (Docker)
**Constraints**: Domain sem atributos do EF (mapeamento só por Fluent API); sem senha no Git

## Constitution Check

| Regra | Como é atendida | Status |
|---|---|---|
| 1. Domain sem banco | Mapeamento em `IEntityTypeConfiguration` na Infrastructure; nenhum atributo no Domain | ✅ |
| 1. Infrastructure implementa interfaces | `AccountRepository : IAccountRepository` | ✅ |
| 3. Biblioteca só se resolve problema da spec | EF/Npgsql e Testcontainers estão no `docs/plan.md` ou foram decididos no clarify | ✅ |
| 4. Testes unitários sem banco | Testes de modelo constroem o `DbContext` com `UseNpgsql` sem abrir conexão; os de banco ficam em KRT.IntegrationTests | ✅ |
| 4. `dotnet test` não falha | Exige Docker rodando para o projeto de integração (ver analysis A1) | ⚠️ |
| 5. CPF fora de logs | `EnableSensitiveDataLogging` desligado; `DuplicateCpfException` sem CPF | ✅ |
| 5. Exclusão lógica | Repositório não tem `Remove`; filtro global | ✅ |
| 5. Senhas fora do Git | user-secrets + variável de ambiente | ✅ |

## Design

### Estrutura

```text
KRT.Infrastructure/
├── Persistence/
│   ├── KrtDbContext.cs
│   ├── AccountConfiguration.cs
│   ├── OutboxMessage.cs
│   ├── OutboxMessageConfiguration.cs
│   ├── OutboxMessageFactory.cs
│   ├── AccountRepository.cs
│   └── Migrations/            (gerado: InitialCreate)
└── DependencyInjection.cs     (AddInfrastructure)

KRT.Api/
├── Program.cs                 (AddInfrastructure + MigrateAsync em Development)
├── appsettings.json           (ConnectionStrings:Accounts sem senha)
└── KRT.Api.csproj             (UserSecretsId, EF Design)

KRT.Tests/Infrastructure/
├── AccountModelTests.cs
├── OutboxMessageFactoryTests.cs
└── DuplicateCpfTranslationTests.cs

KRT.IntegrationTests/          (novo, na solução)
├── PostgresFixture.cs
└── AccountRepositoryTests.cs
```

### Mapeamento

**`Accounts`** (`AccountConfiguration`):
- `Id` PK, `ValueGeneratedNever`.
- `HolderName`: conversão `FullName ↔ string` (`v => v.Value`, `v => FullName.Create(v)`), `varchar(FullName.MaxLength)` (200, o mesmo limite validado no Domain), obrigatório.
- `Cpf`: conversão `Cpf ↔ string` (`v => v.Value`, `v => Cpf.Create(v)`), `varchar(11)`, obrigatório.
- `Status`: `HasConversion<string>()`, `varchar(8)`.
- `CreatedAt`, `UpdatedAt`, `DeletedAt`: `timestamptz`.
- `Version` (propriedade sombra `uint`, `IsRowVersion()`): token de concorrência otimista na coluna de sistema `xmin` do PostgreSQL; a migration não cria coluna.
- `Ignore(a => a.DomainEvents)`, `Ignore(a => a.IsDeleted)`.
- `HasQueryFilter(a => a.DeletedAt == null)`.
- Índice `IX_Accounts_Cpf`: `HasIndex(a => a.Cpf).IsUnique().HasFilter("\"DeletedAt\" IS NULL")`.

**`OutboxMessages`** (`OutboxMessageConfiguration`):
- `OutboxMessage(Guid Id, string Type, string Content, DateTimeOffset CreatedAt, DateTimeOffset? ProcessedAt)` — classe simples da Infrastructure.
- `Type varchar(50)`, `Content jsonb`, `CreatedAt`/`ProcessedAt timestamptz`.
- Índice `IX_OutboxMessages_ProcessedAt` filtrado `"ProcessedAt" IS NULL` (para o worker da etapa 7).

**Datas**: `KrtDbContext.ConfigureConventions` aplica `UtcDateTimeOffsetConverter` a todo `DateTimeOffset`/`DateTimeOffset?`, que converte para UTC antes de gravar (o Npgsql só grava offset 0 em `timestamptz`).

**`OutboxMessageFactory.From(IDomainEvent)`**: `Id = EventId`, `Type = evento.GetType().Name`, `CreatedAt = OccurredAt`, `Content` = `JsonSerializer` em camelCase com `{ eventId, type, accountId, status ("Active"/"Inactive"), occurredAt }`.

### AccountRepository

- `GetByIdAsync`: `FirstOrDefaultAsync(a => a.Id == id)` (filtro global aplica). A entidade fica rastreada no `DbContext` com escopo da requisição.
- `ExistsByCpfAsync`: `AnyAsync(a => a.Cpf == cpf)`.
- `AddAsync`: `Accounts.Add`; `SaveWithEventsAsync(account)`.
- `UpdateAsync`: exige a conta rastreada (lida por `GetByIdAsync` no mesmo `DbContext`), senão `InvalidOperationException`: só assim há a versão lida para comparar; `SaveWithEventsAsync(account)`.
- `SaveWithEventsAsync`: adiciona um `OutboxMessage` por evento, chama `SaveChangesAsync` (uma transação implícita), e só depois `account.ClearDomainEvents()`.
  - Qualquer falha: remove do rastreamento os outbox adicionados (os eventos continuam na conta, então uma nova tentativa os recria em vez de inseri-los duas vezes).
  - `DbUpdateConcurrencyException` (a linha mudou depois de lida) → remove a conta do rastreamento e lança `ConcurrencyConflictException` (Application; 409 na etapa 5).
  - `DbUpdateException` com `PostgresException { SqlState: "23505", ConstraintName: "IX_Accounts_Cpf" }` → remove a conta do rastreamento e lança `DuplicateCpfException`. O tradutor é um método `internal static bool IsDuplicateCpf(DbUpdateException)` testável.
- Sem `Remove` em lugar nenhum.

### Configuração e DI

- `appsettings.json`: `"ConnectionStrings": { "Accounts": "Host=localhost;Port=5432;Database=krt;Username=krt" }`.
- Senha: `dotnet user-secrets set "ConnectionStrings:Accounts" "...;Password=..."` no KRT.Api (dev); no container, `ConnectionStrings__Accounts`.
- `AddInfrastructure(IConfiguration)`: `AddDbContext<KrtDbContext>(UseNpgsql(connectionString))`, `AddScoped<IAccountRepository, AccountRepository>()`, `AddSingleton(TimeProvider.System)`. Falha com mensagem clara se a connection string faltar.
- `Program.cs`: `builder.Services.AddInfrastructure(builder.Configuration)`; em Development, `using var scope…; await db.Database.MigrateAsync()`.
- Casos de uso e `ICacheService` não são registrados aqui (etapas 5 e 6).

### Rodar localmente

```powershell
docker run -d --name krt-postgres -e POSTGRES_USER=krt -e POSTGRES_DB=krt -e POSTGRES_PASSWORD=<sua-senha> -p 127.0.0.1:5432:5432 postgres:16-alpine
```

```powershell
dotnet user-secrets set "ConnectionStrings:Accounts" "Host=localhost;Port=5432;Database=krt;Username=krt;Password=<sua-senha>" --project KRT.Api
```

```powershell
dotnet run --project KRT.Api --launch-profile http
```

### Migration

`dotnet tool install dotnet-ef --version 8.*` como ferramenta local; `dotnet ef migrations add InitialCreate -p KRT.Infrastructure -s KRT.Api -o Persistence/Migrations`. Revisar o SQL (`dotnet ef migrations script`) quanto às aspas, ao índice filtrado e ao `jsonb`.

### Decisões

| Decisão | Origem |
|---|---|
| Docker instalado pela usuária; migration aplicada em container | Clarify |
| Testes de integração com Testcontainers em KRT.IntegrationTests | Clarify |
| user-secrets + `ConnectionStrings__Accounts` | Clarify |
| `MigrateAsync` ao subir em Development (único ambiente) | Clarify |
| Mapeamento só por Fluent API com value converters | Plano: Domain sem dependência |
| `Content` como `jsonb`; `Type` = nome da classe do evento | Plano: formato do `docs/plan.md` |
| Concorrência otimista com `xmin`; conflito → `ConcurrencyConflictException` | Revisão do PR #3: sem isso, um PATCH concorrente com um DELETE deixava a conta excluída como `Active` (analysis A3) |
| Datas convertidas para UTC no mapeamento | Revisão do PR #3: o Npgsql recusa offset diferente de 0 |
| Migration `AccountRowVersion` (só registra o `xmin` no modelo, sem DDL) | Revisão do PR #3 |
| `ClearDomainEvents` só após `SaveChanges` com sucesso | Plano: falha não perde eventos |

## Testes

**Unitários (KRT.Tests, adicionar referência à Infrastructure)**
- `AccountModelTests`: a partir de `new KrtDbContext(options UseNpgsql("Host=unused"))`.Model — tabela e colunas, `Status` como string, índice `IX_Accounts_Cpf` único com o filtro, filtro global presente, `DomainEvents` ignorado, `HolderName` com `FullName.MaxLength`, `Version` em `xmin` como token de concorrência, datas convertidas para UTC.
- `OutboxMessageFactoryTests`: `Id = EventId`, `Type`, JSON camelCase com status em texto e sem `holderName`/`cpf`.
- `DuplicateCpfTranslationTests`: `IsDuplicateCpf` verdadeiro para 23505 + `IX_Accounts_Cpf`, falso para outra constraint ou outro SqlState.

**Integração (KRT.IntegrationTests, Docker)**
- `PostgresFixture`: sobe `postgres:16-alpine`, aplica `MigrateAsync`, um `DbContext` novo por teste.
- Add grava conta + 1 outbox; eventos limpos.
- Update grava alteração + novo outbox; `UpdateAsync` com conta não rastreada lança sem gravar.
- PATCH que leu a conta antes de um DELETE → `ConcurrencyConflictException`; a linha fica `Inactive` com `DeletedAt` e o outbox só tem `AccountCreated`, `AccountUpdated`, `AccountDeleted`.
- Data com offset -03:00 é gravada e lida como o mesmo instante em UTC.
- Falha no `SaveChanges` (token cancelado) tira os outbox do rastreamento e mantém os eventos; a nova tentativa grava 1 outbox.
- Delete (via `UpdateAsync`): linha continua com `DeletedAt` e `Inactive`; `GetByIdAsync` nulo; `ExistsByCpfAsync` falso; nova conta com o mesmo CPF é aceita.
- Dois `AddAsync` com o mesmo CPF (sem checar antes) → `DuplicateCpfException`; só 1 conta e 1 outbox.

## Complexity Tracking

| Item | Por quê | Alternativa mais simples rejeitada |
|---|---|---|
| Projeto KRT.IntegrationTests | O índice parcial, o filtro e a transação só se provam no PostgreSQL real (pedido no clarify) | Provider InMemory/SQLite: não suportam o índice filtrado nem o 23505 do PostgreSQL |
