# Feature Specification: Controllers, tratamento de erros e Swagger

**Feature Branch**: `feature/api`
**Created**: 2026-12-16
**Status**: Draft
**Input**: Etapa 5 de `docs/plan.md`: "Controllers, tratamento de erros e Swagger"
**Fontes**: `docs/constitution.md` (prevalece), `docs/spec.md`, `docs/plan.md` (Endpoints), etapas 2–4

## Escopo

Dentro: `AccountsController` com `POST`, `GET`, `PATCH` e `DELETE /accounts`; registro dos casos de uso; um `ICacheService` nulo provisório; mapeamento das exceções para `ProblemDetails` num único ponto (400, 404, 409, 500, 503); Swagger; `KRT.Api.http` com os novos endpoints; testes unitários do mapeamento e testes de integração dos endpoints.

Fora: Redis (etapa 6), RabbitMQ, `OutboxWorker` e implementação de `IEventPublisher` (etapa 7), `docker-compose.yml` e `Dockerfile` (etapa 8).

## User Scenarios & Testing *(mandatory)*

### User Story 1 - CRUD pela API (Priority: P1)

**Independent Test**: integração com `WebApplicationFactory` e PostgreSQL do Testcontainers.

1. **Given** `holderName` e `cpf` válidos, **When** `POST /accounts`, **Then** 201, header `Location` para `/accounts/{id}` e corpo no formato do `docs/plan.md` com CPF `***.XXX.XXX-**` e status `"Active"`.
2. **Given** uma conta, **When** `GET /accounts/{id}`, **Then** 200 com o mesmo formato.
3. **Given** uma conta, **When** `PATCH /accounts/{id}` com `holderName` e/ou `status` (`"inactive"` aceito), **Then** 200 com a conta atualizada.
4. **Given** valores iguais aos atuais, **When** `PATCH`, **Then** 200 com a conta como está e `updatedAt` inalterado.
5. **Given** uma conta, **When** `DELETE /accounts/{id}`, **Then** 204; um `GET` seguinte retorna 404.

### User Story 2 - Erros padronizados (Priority: P1)

1. **Given** nome sem sobrenome, CPF inválido, status inválido, PATCH sem campos ou JSON malformado, **Then** 400 `ProblemDetails`.
2. **Given** ID inexistente (ou já excluído) em GET, PATCH ou DELETE, **Then** 404 `ProblemDetails`.
3. **Given** CPF já usado por conta não excluída, **When** POST, **Then** 409.
4. **Given** alteração concorrente (`ConcurrencyConflictException`), **Then** 409.
5. **Given** PostgreSQL fora do ar, **Then** 503 com mensagem genérica; detalhe só no log.
6. **Given** erro não previsto, **Then** 500 com mensagem genérica; detalhe só no log.
7. Nenhuma resposta de erro traz stack trace, SQL, nome de exceção ou CPF.

### User Story 3 - Documentação e teste manual (Priority: P2)

1. **Given** a Api em Development, **When** abre `/swagger`, **Then** os 4 endpoints aparecem com corpos e códigos de resposta.
2. **Given** `KRT.Api.http`, **Then** tem uma requisição para cada endpoint com dados fictícios, e nenhuma para `/weatherforecast/`.

### Edge Cases

- `{id}` que não é GUID → 404 (restrição de rota `:guid`).
- Cancelamento pelo cliente não é registrado como erro 500 (o middleware do .NET 8 responde 499).
- Corpo grande demais ou malformado no nível do HTTP → 413 ou 400, não 500.
- A Api sobe sem Redis e sem RabbitMQ: o cache nulo faz toda consulta ir ao banco.

## Requirements *(mandatory)*

- **FR-001**: Rotas e códigos MUST seguir a tabela "Endpoints" do `docs/plan.md`, mais 409 em PATCH/DELETE por concorrência.
- **FR-002**: Controllers MUST NOT ter regra de negócio: só chamam `ExecuteAsync` e escolhem o status de sucesso.
- **FR-003**: Exceções MUST ser traduzidas para `ProblemDetails` num único `IExceptionHandler`: `DomainException`/`ValidationException` → 400; `AccountNotFoundException` → 404; `DuplicateCpfException`/`ConcurrencyConflictException` → 409; `BadHttpRequestException` do Kestrel → o status dela (413, 400…); `DatabaseUnavailableException` → 503; demais → 500.
- **FR-004**: 400, 404 e 409 MUST trazer a mensagem da exceção (em inglês, sem dados pessoais); 500 e 503 MUST trazer só texto genérico, com o detalhe no log.
- **FR-005**: A detecção de "banco indisponível" MUST ficar na Infrastructure (quem conhece o Npgsql): o `AccountRepository` traduz a falha de conexão em `DatabaseUnavailableException`, definida na Application. A Api MUST NOT usar a Infrastructure além do registro de dependências.
- **FR-009**: A tabela "Endpoints" do `docs/plan.md` MUST listar 409 (alteração concorrente) em PATCH e DELETE.
- **FR-006**: `ICacheService` MUST ser registrado com uma implementação nula até a etapa 6; `IEventPublisher` não é registrado.
- **FR-007**: Swagger MUST documentar os 4 endpoints com tipos de resposta.
- **FR-008**: `KRT.Api.http` MUST cobrir os 4 endpoints.

## Success Criteria *(mandatory)*

- **SC-001**: Testes unitários do mapeamento de exceções verdes sem Docker.
- **SC-002**: Testes de integração dos endpoints e do 503 verdes com Docker.
- **SC-003**: `dotnet test` da solução verde (com Docker).

## Assumptions

- Único ambiente é Development (decisão da etapa 4); Swagger habilitado nele.
- JSON em camelCase, padrão do ASP.NET Core.

## Clarifications

### Session 2026-12-16

- Q: Como a Api sobe sem `ICacheService` até a etapa 6? → A: `NullCacheService` na Infrastructure: `Get` não acha nada e `Set`/`Remove` não fazem nada; a etapa 6 troca pelo Redis.
- Q: E o `IEventPublisher`? → A: Não registrar nesta etapa; os eventos ficam pendentes no Outbox até o worker da etapa 7.
- Q: Como testar? → A: Unitário no KRT.Tests para o mapeamento das exceções e integração no KRT.IntegrationTests (`WebApplicationFactory` + Testcontainers) para os 4 endpoints e o 503.
- Q: (analysis A2) Como a Api reconhece banco fora do ar sem depender da Infrastructure? → A: Exceção na Application: o repositório lança `DatabaseUnavailableException` (Application), e o handler da Api só conhece exceções da Application e do Domain.
