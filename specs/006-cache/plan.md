# Implementation Plan: Cache com Redis

**Branch**: `feature/cache` | **Date**: 2026-12-17 | **Spec**: [spec.md](spec.md)

## Summary

Implementar `ICacheService` com StackExchange.Redis na KRT.Infrastructure e registrá-lo no lugar do `NullCacheService` quando `ConnectionStrings:Cache` existir. A lógica de cache dos casos de uso não muda. Testar a tradução de TTL e a serialização com testes unitários (Redis substituído) e o comportamento real com Testcontainers.Redis, inclusive com o Redis fora do ar.

## Technical Context

**Language/Version**: C# 12 / .NET 8
**Primary Dependencies**: `StackExchange.Redis` 2.x (Infrastructure); `Testcontainers.Redis` (IntegrationTests)
**Testing**: KRT.Tests (NSubstitute, sem Redis); KRT.IntegrationTests (Docker)
**Constraints**: CPF completo fora do cache; Api funciona sem Redis; Application não muda

## Constitution Check

| Regra | Como é atendida | Status |
|---|---|---|
| 1. Application define, Infrastructure implementa | `RedisCacheService : ICacheService` na Infrastructure | ✅ |
| 3. Biblioteca só se resolve problema da spec | StackExchange.Redis: cache compartilhado (spec §6). `IDistributedCache` foi descartado: não tem `SET NX`, exigido por `SetIfAbsentAsync` | ✅ |
| 4. Testes unitários sem Redis | `IConnectionMultiplexer`/`IDatabase` substituídos por NSubstitute | ✅ |
| 5. CPF fora de chaves de cache | Chave `account:v1:{id}`; valor `CachedAccount` com CPF mascarado | ✅ |
| 5. Senhas fora do Git | Redis local sem senha; config por variável no container | ✅ |

## Design

### Estrutura

```text
KRT.Infrastructure/
├── Caching/
│   ├── NullCacheService.cs        (mantido como alternativa)
│   └── RedisCacheService.cs
└── DependencyInjection.cs         (escolhe Redis ou Null)

KRT.Api/
├── appsettings.json               (+ ConnectionStrings:Cache)
└── Program.cs                     (aviso se cache nulo)

KRT.Tests/Infrastructure/RedisCacheServiceTests.cs
KRT.IntegrationTests/
├── RedisFixture.cs
├── RedisCacheServiceTests.cs
└── Api/AccountsCacheTests.cs
```

### RedisCacheService

`public sealed class RedisCacheService(IConnectionMultiplexer redis, TimeProvider timeProvider) : ICacheService`

- `GetAsync<T>`: `StringGetAsync(key)`; vazio → `default`; senão `JsonSerializer.Deserialize<T>`; JSON ilegível → apaga a chave e devolve `default`.
- `SetAsync<T>`: TTL = `expiresAt - timeProvider.GetUtcNow()`; se ≤ 0, não grava; senão `StringSetAsync(key, json, ttl)`.
- `SetIfAbsentAsync<T>`: igual, com `When.NotExists`; retorna o `bool` do Redis (TTL ≤ 0 → `false`).
- `RemoveAsync`: `KeyDeleteAsync(key)`.
- JSON com `JsonSerializerDefaults.Web` (camelCase), o mesmo formato da resposta da Api.
- `CancellationToken`: o StackExchange.Redis não o aceita; cada chamada usa `.WaitAsync(ct)`.
- Exceções do Redis (`RedisConnectionException`, `RedisTimeoutException`) sobem sem tratamento: os casos de uso já capturam, logam e seguem pelo banco (etapa 3). Um único lugar trata a falha.

### Registro

```csharp
var cacheConnection = configuration.GetConnectionString("Cache");
if (string.IsNullOrWhiteSpace(cacheConnection))
{
    services.AddSingleton<ICacheService, NullCacheService>();
}
else
{
    var options = ConfigurationOptions.Parse(cacheConnection);
    options.AbortOnConnectFail = false;   // sobe sem Redis e reconecta sozinho (FR-005)
    services.AddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(options));
    services.AddSingleton<ICacheService, RedisCacheService>();
}
```

- Timeouts: 1 s para conexão, comandos síncronos e assíncronos (o clarify tinha mantido os 5 s padrão; o code review reduziu, pois com o Redis travado cada requisição esperava até ~10 s). `AbortOnConnectFail = false` não é timeout: só impede que a Api deixe de subir com o Redis fora.
- `BacklogPolicy = BacklogPolicy.FailFast`: com a conexão caída, o comando falha na hora em vez de ficar na fila até o timeout. Numa queda muito curta, uma gravação que esperaria a reconexão é descartada.
- `Program.cs`: depois do `Build`, se `ConnectionStrings:Cache` estiver vazia (lida da configuração, sem resolver o cache, para não conectar ao Redis na subida), `LogWarning("Cache is not configured; every read goes to the database.")`.
- `appsettings.json`: `"Cache": "localhost:6379"` em `ConnectionStrings`.
- Dev: `docker run -d --name krt-redis -p 6379:6379 redis:7-alpine` (registrar no README da etapa 9; substituído pelo compose da etapa 8).

### Decisões

| Decisão | Origem |
|---|---|
| Redis em container em dev; Testcontainers.Redis nos testes | Clarify |
| `ConnectionStrings:Cache` no appsettings, sem senha | Clarify |
| Timeouts de 1 s | Code review (antes: padrão de 5 s, do clarify) |
| Chave versionada `account:v1:{id}`; valor ilegível é apagado | Code review |
| Segunda gravação após PATCH/DELETE espera 1 s | Code review: com FailFast, as duas tentativas falhavam juntas numa queda curta |
| Sem configuração → `NullCacheService` + aviso | Clarify |
| StackExchange.Redis direto, sem `IDistributedCache` | Plano: `SET NX` |
| `AbortOnConnectFail = false` | Plano: spec §6 (Redis fora não derruba a Api) |
| `BacklogPolicy.FailFast` | Usuária, após medir cerca de 12 s por requisição com o Redis parado |
| Falhas do Redis tratadas só nos casos de uso | Plano: um único ponto, já testado |
| Lógica de cache da Application inalterada | Plano |

## Testes

**Unitários (KRT.Tests/Infrastructure/RedisCacheServiceTests)** — `IDatabase` substituído:
- `SetAsync` grava JSON com TTL = `expiresAt - now`; não grava se vencido.
- `SetIfAbsentAsync` usa `When.NotExists` e devolve o resultado; vencido → `false` sem chamar o Redis.
- `GetAsync` desserializa `CachedAccount` (com e sem conta) e retorna `default` para chave vazia.
- `RemoveAsync` chama `KeyDeleteAsync`.
- O JSON gravado não contém o CPF completo.

**Integração**
- `RedisFixture`: container `redis:7-alpine` (Testcontainers.Redis).
- `RedisCacheServiceTests`: ida e volta; `SetIfAbsent` não sobrescreve; TTL aplicado (`KeyTimeToLiveAsync`); `Remove`.
- `Api/AccountsCacheTests` (PostgreSQL + Redis):
  - GET grava `account:v1:{id}` com TTL até a meia-noite de Brasília.
  - Prova de que o 2º GET vem do cache: alterar o nome direto no banco por SQL entre os dois GETs; o 2º GET devolve o nome antigo.
  - PATCH sobrescreve a entrada; DELETE grava o marcador; GET seguinte 200 atualizado / 404.
  - Redis fora: factory com `ConnectionStrings:Cache` apontando para porta fechada → POST, GET, PATCH e DELETE respondem normalmente e há aviso no log.
- `KrtApiFactory`: novo parâmetro opcional para `ConnectionStrings:Cache`; os testes existentes passam `""` (cache nulo) para não depender de Redis local.

## Complexity Tracking

Nenhuma violação.
