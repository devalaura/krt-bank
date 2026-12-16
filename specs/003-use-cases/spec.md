# Feature Specification: Casos de uso e seus testes

**Feature Branch**: `feature/use-cases`
**Created**: 2026-12-16
**Status**: Draft
**Input**: Etapa 3 de `docs/plan.md`: "Casos de uso e seus testes"
**Fontes**: `docs/constitution.md` (prevalece), `docs/spec.md`, `docs/plan.md`, Domain da etapa 2 (`specs/002-domain/`)

## Escopo

Dentro: os casos de uso `CreateAccount`, `GetAccount`, `UpdateAccount` e `DeleteAccount` na KRT.Application, os DTOs, as interfaces `ICacheService` e `IEventPublisher`, as exceções da Application e os testes unitários com NSubstitute no KRT.Tests.

Fora: EF Core, Redis, RabbitMQ, Outbox/worker, controllers, mapeamento HTTP (feito na etapa 5).

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Criar conta (Priority: P1)

**Independent Test**: `CreateAccount` com repositório substituto (NSubstitute).

**Acceptance Scenarios**:

1. **Given** nome e CPF válidos e nenhum CPF ativo igual, **When** executa, **Then** chama `AddAsync` uma vez com a conta `Active` contendo um `AccountCreated`, e retorna `AccountResponse` com CPF mascarado.
2. **Given** nome sem sobrenome ou CPF inválido, **When** executa, **Then** lança `DomainException` e não chama `ExistsByCpfAsync` nem `AddAsync`.
3. **Given** um CPF já usado por conta não excluída, **When** executa, **Then** lança `DuplicateCpfException` e não chama `AddAsync` (sem evento).

### User Story 2 - Consultar conta (Priority: P1)

1. **Given** a conta está no cache, **When** executa, **Then** retorna do cache e não chama o repositório; se o cache marca a conta como excluída, lança `AccountNotFoundException`.
2. **Given** a conta não está no cache, **When** executa, **Then** busca no repositório e grava `AccountResponse` no cache com chave `account:{id}` e validade até a próxima meia-noite de Brasília, só se a chave ainda estiver vazia.
3. **Given** o cache lança erro (leitura ou gravação), **When** executa, **Then** retorna pelo repositório, sem falhar.
4. **Given** um ID inexistente, **When** executa, **Then** lança `AccountNotFoundException` e não grava no cache.

### User Story 3 - Atualizar conta (Priority: P1)

1. **Given** só o nome, **When** executa, **Then** altera só o nome, chama `UpdateAsync`, grava a resposta nova em `account:{id}` e a conta tem um `AccountUpdated`.
2. **Given** só o status (`"inactive"`, sem diferenciar maiúsculas e ignorando espaços nas pontas), **When** executa, **Then** altera só o status.
3. **Given** nenhum campo, **When** executa, **Then** lança `ValidationException` sem acessar o repositório.
4. **Given** status diferente de `Active`/`Inactive` (inclusive números como `"1"`), **When** executa, **Then** lança `ValidationException`.
5. **Given** valores iguais aos atuais, **When** executa, **Then** retorna a conta como está, não chama `UpdateAsync`, não mexe no cache e não há evento.
6. **Given** um ID inexistente, **When** executa, **Then** lança `AccountNotFoundException` e não altera nada.

### User Story 4 - Excluir conta (Priority: P1)

1. **Given** uma conta existente, **When** executa, **Then** chama `UpdateAsync` (nunca apaga), a conta fica com `DeletedAt` e `Inactive`, tem um `AccountDeleted` e `account:{id}` passa a marcar a conta como excluída.
2. **Given** um ID inexistente, **When** executa, **Then** lança `AccountNotFoundException` e não altera nada.

### Edge Cases

- Falha ao gravar no cache após Update/Delete não falha a operação: tenta de novo uma vez e, se falhar, é registrada no log (o worker da etapa 7 atualiza o cache de novo).
- Um GET que leu o banco antes de um Update/Delete não sobrescreve no cache o que o Update/Delete gravou.
- O cache nunca guarda o CPF completo.
- A data usada nas operações vem de `TimeProvider`, mas nunca é anterior à última alteração da conta (relógios de instâncias diferentes).
- Sem dados de fuso no host, Brasília é UTC-3 fixo.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: A Application MUST depender só do KRT.Domain (e de abstrações do .NET necessárias para log).
- **FR-002**: Cada caso de uso MUST ser uma classe com uma única responsabilidade e um método `ExecuteAsync`.
- **FR-003**: Conta e evento MUST ser gravados juntos pelo repositório: o caso de uso chama `AddAsync`/`UpdateAsync` uma vez, e a Infrastructure grava `Account.DomainEvents` na mesma transação.
- **FR-004**: Recusa por dado inválido MUST lançar `DomainException` (Domain) ou `ValidationException` (Application); conta não encontrada, `AccountNotFoundException`; CPF duplicado, `DuplicateCpfException`.
- **FR-005**: `AccountResponse` MUST ter `Id`, `HolderName`, `Cpf` mascarado, `Status` como `"Active"`/`"Inactive"`, `CreatedAt`, `UpdatedAt`.
- **FR-006**: `GetAccount` MUST usar cache com chave `account:{id}`, valor `AccountResponse` e validade até a próxima meia-noite de Brasília, calculada no caso de uso com `TimeProvider`.
- **FR-007**: Falha do cache MUST NOT falhar nenhum caso de uso.
- **FR-008**: `UpdateAccount` e `DeleteAccount` MUST sobrescrever `account:{id}` depois de salvar (resposta nova ou marca de excluída), e `GetAccount` MUST gravar só em chave vazia, para que um GET concorrente não devolva ao cache a versão antiga.
- **FR-009**: Operação recusada ou sem mudança MUST NOT chamar `AddAsync`/`UpdateAsync`.
- **FR-010**: `IEventPublisher` MUST ser declarada na Application para uso futuro do worker; nenhum caso de uso a chama.
- **FR-011**: Testes MUST usar NSubstitute e não acessar banco, cache real, mensageria nem rede.

### Key Entities

- **DTOs**: `CreateAccountRequest`, `UpdateAccountRequest`, `AccountResponse`.
- **Interfaces**: `ICacheService`, `IEventPublisher` (e `IAccountRepository`, do Domain).
- **Exceções**: `ValidationException`, `AccountNotFoundException`, `DuplicateCpfException`.

## Success Criteria *(mandatory)*

- **SC-001**: Todos os cenários cobertos por testes; `dotnet test` verde.
- **SC-002**: KRT.Application referencia só KRT.Domain e `Microsoft.Extensions.Logging.Abstractions`.
- **SC-003**: Nenhum teste acessa I/O.

## Assumptions

- A violação do índice único de CPF numa corrida (etapa 4) será traduzida pela Infrastructure em `DuplicateCpfException`.
- Brasília = fuso `America/Sao_Paulo`.

## Clarifications

### Session 2026-12-16

- Q: Como gravar conta e evento na mesma transação sem Infrastructure? → A: O repositório grava ambos: o caso de uso só chama `AddAsync`/`UpdateAsync`, e a implementação (etapas 4/7) persiste `Account.DomainEvents` no Outbox no mesmo `SaveChanges`. Sem `IUnitOfWork`.
- Q: Como o caso de uso informa recusa, não encontrado e CPF duplicado? → A: Exceções (400 / 404 / 409), mapeadas num único ponto da Api na etapa 5.
- Q: Onde fica o cálculo da validade do cache? → A: No `GetAccount`, com `TimeProvider`; o `ICacheService` só armazena.
- Q: O que vai para o cache? → A: `AccountResponse`, já com CPF mascarado.
