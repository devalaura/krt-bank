# Implementation Plan: Controllers, tratamento de erros e Swagger

**Branch**: `feature/api` | **Date**: 2026-12-16 | **Spec**: [spec.md](spec.md)

## Summary

Expor os quatro casos de uso por um `AccountsController` MVC, traduzir todas as exceções para `ProblemDetails` num único `IExceptionHandler`, registrar as dependências (com um `NullCacheService` provisório), documentar no Swagger e trocar o `KRT.Api.http` do template. Testar o mapeamento com testes unitários e os endpoints com `WebApplicationFactory` sobre o PostgreSQL do Testcontainers.

## Technical Context

**Language/Version**: C# 12 / ASP.NET Core 8
**Primary Dependencies**: Swashbuckle (já presente); `Microsoft.AspNetCore.Mvc.Testing` 8.x no KRT.IntegrationTests
**Testing**: KRT.Tests (unitário, sem Docker); KRT.IntegrationTests (Docker)
**Constraints**: controllers sem regra; Api não trata tipos do Npgsql; nenhum detalhe interno nas respostas

## Constitution Check

| Regra | Como é atendida | Status |
|---|---|---|
| 1. Controllers MVC sem regra de negócio | Controller só chama `ExecuteAsync` e devolve 201/200/204 | ✅ |
| 1. Api → Infrastructure só para DI | Api usa só `AddInfrastructure`; o 503 vem de `DatabaseUnavailableException` (Application) | ✅ |
| 3. Mais simples / biblioteca só se necessária | `IExceptionHandler` + `AddProblemDetails` nativos; sem FluentValidation | ✅ |
| 4. Testes unitários sem I/O | Handler testado com `DefaultHttpContext` | ✅ |
| 5. Erros sem detalhes internos | 500/503 genéricos; `IncludeExceptionDetails` nunca ligado; nada do `exception.Message` de exceções não previstas | ✅ |
| 5. CPF fora de logs | Log só com tipo de erro, rota e `traceId` | ✅ |

## Design

### Estrutura

```text
KRT.Api/
├── Controllers/AccountsController.cs
├── ErrorHandling/ApiExceptionHandler.cs
├── Program.cs
└── KRT.Api.http

KRT.Application/Exceptions/DatabaseUnavailableException.cs

KRT.Infrastructure/
├── Caching/NullCacheService.cs
├── Persistence/DatabaseFailure.cs        (internal: reconhece falha de conexão do Npgsql)
├── Persistence/AccountRepository.cs      (traduz para DatabaseUnavailableException)
└── DependencyInjection.cs                (+ NullCacheService)

KRT.Tests/Api/ApiExceptionHandlerTests.cs
KRT.Tests/Infrastructure/DatabaseFailureTests.cs
KRT.IntegrationTests/Api/
├── KrtApiFactory.cs
├── AccountsEndpointsTests.cs
└── DatabaseUnavailableTests.cs
```

### AccountsController

`[ApiController] [Route("accounts")]`. Casos de uso injetados por `[FromServices]` em cada ação. Sem `[Produces("application/json")]`: ele trocaria o `application/problem+json` dos 400 automáticos do `[ApiController]` por `application/json`.

| Ação | Rota | Retorno |
|---|---|---|
| `Create(CreateAccountRequest)` | `POST` | `CreatedAtAction(nameof(Get), new { id }, response)` → 201 |
| `Get(Guid id)` | `GET {id:guid}` | `Ok(response)` → 200 |
| `Update(Guid id, UpdateAccountRequest)` | `PATCH {id:guid}` | `Ok(response)` → 200 |
| `Delete(Guid id)` | `DELETE {id:guid}` | `NoContent()` → 204 |

`[ProducesResponseType]` para cada código da tabela (`AccountResponse` e `ProblemDetails`). Todas recebem `CancellationToken`.

### Registro (Program.cs)

```csharp
builder.Services.AddControllers();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddInfrastructure(builder.Configuration);   // + NullCacheService
builder.Services.AddScoped<CreateAccount>(); // Get, Update, Delete idem
...
app.UseExceptionHandler();
app.UseStatusCodePages();   // 404 de rota/GUID inválido também em ProblemDetails
```

- Casos de uso registrados no `Program.cs` (são da Application; não cabem no `AddInfrastructure`).
- `NullCacheService` registrado como `Singleton` dentro de `AddInfrastructure`, com comentário "replaced by Redis in stage 6".
- `MigrateAsync` continua só em `Development`. Os testes de integração usam o ambiente `Testing`, e a fixture aplica a migration.
- `public partial class Program;` no fim do arquivo, para o `WebApplicationFactory`.

### ApiExceptionHandler (`IExceptionHandler`)

| Exceção | Status | Title | Detail |
|---|---|---|---|
| `DomainException`, `ValidationException` | 400 | "Invalid request" | `exception.Message` |
| `AccountNotFoundException` | 404 | "Account not found" | `exception.Message` |
| `DuplicateCpfException`, `ConcurrencyConflictException` | 409 | "Conflict" | `exception.Message` |
| `DatabaseUnavailableException` | 503 | "Service unavailable" | "The service is temporarily unavailable. Try again later." |
| `BadHttpRequestException` (Kestrel, ao ler o corpo) | o `StatusCode` dela (413, 400…) | "Invalid request" | "The request could not be read." |
| demais | 500 | "Internal server error" | "An unexpected error occurred." |

- Cancelamento pelo cliente (`OperationCanceledException` com `RequestAborted` cancelado) não chega ao handler: o `ExceptionHandlerMiddleware` do .NET 8 já responde 499 sem corpo e loga em `Debug`.
- Escreve com `IProblemDetailsService` (inclui `traceId`). 4xx: sem log de erro (log `Information`); 500/503: `LogError(exception, ...)`. Se escrever a resposta falhar, o handler loga o erro e relança.
- Logs sem duplicação: o log do `ExceptionHandlerMiddleware` fica desligado (registraria 400/404/409 como erro), e as categorias `Microsoft.EntityFrameworkCore.Database.Connection`, `.Query` e `.Update` ficam em `Critical`, porque o handler já loga a exceção.
- 400 de model binding (JSON malformado, corpo nulo) já sai como `ValidationProblemDetails` pelo `[ApiController]`; o texto padrão do ASP.NET não expõe detalhes internos.

### Banco indisponível (Application + Infrastructure)

- **`DatabaseUnavailableException`** (Application/Exceptions): construtor `(Exception innerException)`, mensagem fixa `"The database is unavailable."`. O handler não expõe essa mensagem; usa o texto genérico do 503.
- **`DatabaseFailure.IsUnavailable(Exception ex)`** (Infrastructure, `internal static`, visível ao KRT.Tests): percorre `InnerException`; verdadeiro para `NpgsqlException` que **não** é `PostgresException` (falha de conexão, socket, timeout), ou `TimeoutException`/`SocketException` dentro dela. `PostgresException` (resposta do servidor) só é indisponibilidade nas classes `08` (conexão), `53` (recursos, como excesso de conexões) e `57P` (banco desligando ou subindo); as demais continuam 500. `OperationCanceledException` nunca é indisponibilidade.
- **`AccountRepository`**: os quatro métodos (`GetByIdAsync`, `ExistsByCpfAsync`, `AddAsync`, `UpdateAsync`) passam por um helper `ExecuteAsync(Func<Task<T>>)` com `catch (Exception ex) when (DatabaseFailure.IsUnavailable(ex)) → throw new DatabaseUnavailableException(ex)`. A tradução existente para `DuplicateCpfException`/`ConcurrencyConflictException` continua antes, no `SaveWithEventsAsync`.
- O `MigrateAsync` da subida em Development não passa pelo repositório: com o banco fora, a Api não sobe (comportamento esperado em dev).

### Swagger

Mantido só em Development (único ambiente). `SwaggerDoc("v1", new() { Title = "KRT Accounts API", Version = "v1" })`. Sem XML comments (mais simples; `ProducesResponseType` já documenta os códigos).

### KRT.Api.http

Remove `/weatherforecast/`. Variáveis `@baseUrl` e `@accountId`; requisições: POST (CPF de exemplo `529.982.247-25`, nome fictício), GET, PATCH nome, PATCH status `inactive`, PATCH sem campos (400), DELETE, GET após DELETE (404).

### Decisões

| Decisão | Origem |
|---|---|
| `NullCacheService` até a etapa 6 | Clarify |
| `IEventPublisher` não registrado | Clarify |
| Unitário do handler + integração com `WebApplicationFactory` | Clarify |
| `IExceptionHandler` + `AddProblemDetails` nativos | Plano (mais simples, .NET 8) |
| Repositório lança `DatabaseUnavailableException` (Application); Api só conhece exceções da Application/Domain | Usuária (analysis A2) |
| 409 em PATCH/DELETE registrado na tabela "Endpoints" do `docs/plan.md` | Usuária (analysis A1) |
| `ConcurrencyConflictException` → 409 em PATCH/DELETE | Plano: etapa 4 criou a exceção |
| Casos de uso registrados no `Program.cs` | Plano |
| `UseStatusCodePages` para 404 de rota em `ProblemDetails` | Plano: formato único de erro |

## Testes

**Unitários (KRT.Tests/Api, adicionar ref ao KRT.Api)** — `ApiExceptionHandler` com `DefaultHttpContext`, `IProblemDetailsService` real (via `ServiceCollection().AddProblemDetails()`) e `ILogger` substituto: um teste por linha da tabela; 500 e 503 sem a mensagem original no corpo.

**Unitários (KRT.Tests/Infrastructure/DatabaseFailureTests)** — `IsUnavailable` verdadeiro para `NpgsqlException`, para ela encadeada e para `PostgresException` das classes 08, 53 e 57P; falso para as demais `PostgresException`, cancelamento e exceções comuns.

**Integração (KRT.IntegrationTests/Api)** — `KrtApiFactory : WebApplicationFactory<Program>`, ambiente `Testing`, `ConnectionStrings:Accounts` do container (`PostgresFixture` existente):
- POST 201 com `Location` e CPF mascarado; GET 200; PATCH nome; PATCH status `inactive`; PATCH sem mudança mantém `updatedAt`; DELETE 204 e GET 404.
- 400: nome sem sobrenome, CPF inválido, status inválido, PATCH vazio, JSON malformado. 404: ID inexistente em GET/PATCH/DELETE e ID não-GUID. 409: CPF duplicado.
- `DatabaseUnavailableTests`: factory com connection string para uma porta fechada (`Host=localhost;Port=1;…`) → GET retorna 503 com texto genérico.

## Complexity Tracking

Nenhuma violação.
