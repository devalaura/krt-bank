# Feature Specification: Domain da conta e seus testes

**Feature Branch**: `feature/domain`
**Created**: 2026-12-16
**Status**: Draft
**Input**: Etapa 2 de `docs/plan.md`: "Domain e seus testes"
**Fontes**: `docs/constitution.md` (prevalece), `docs/spec.md`, `docs/plan.md`

## Escopo

Dentro: `Account`, os value objects `Cpf` e `FullName`, `AccountStatus`, os eventos de domínio (`AccountCreated`, `AccountUpdated`, `AccountDeleted`) e `IAccountRepository` no KRT.Domain, além dos testes unitários do Domain no KRT.Tests.

Fora: casos de uso, DTOs, EF Core, Redis, RabbitMQ, Outbox, controllers.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Validar CPF (Priority: P1)

O sistema só aceita um CPF válido. Sem isso não existe conta.

**Independent Test**: criar `Cpf` com entradas válidas e inválidas e conferir o resultado.

**Acceptance Scenarios**:

1. **Given** "529.982.247-25" ou "52998224725", **When** o `Cpf` é criado, **Then** ele existe e guarda só os 11 dígitos.
2. **Given** um CPF com dígito verificador errado, **When** é criado, **Then** é lançada `DomainException` com mensagem em inglês.
3. **Given** "111.111.111-11", vazio, nulo ou com quantidade de dígitos diferente de 11, **When** é criado, **Then** a criação é recusada.
4. **Given** um `Cpf` válido, **When** é pedido o formato de exibição, **Then** retorna `***.982.247-**` (só os seis dígitos do meio).

### User Story 2 - Validar nome do titular (Priority: P1)

**Independent Test**: criar `FullName` com entradas válidas e inválidas.

**Acceptance Scenarios**:

1. **Given** "Maria da Silva", **When** o `FullName` é criado, **Then** ele existe.
2. **Given** só "Maria", vazio ou nulo, **When** é criado, **Then** a criação é recusada.
3. **Given** "José D'Ávila" ou "Ana-Clara Souza", **When** é criado, **Then** é aceito (acento, apóstrofo e hífen).
4. **Given** "  Maria   da  Silva ", **When** é criado, **Then** o valor fica "Maria da Silva".

### User Story 3 - Ciclo de vida da conta (Priority: P1)

**Independent Test**: criar uma `Account` e chamar seus métodos, conferindo estado e eventos.

**Acceptance Scenarios**:

1. **Given** nome e CPF válidos, **When** a conta é criada, **Then** tem `Id` novo, status `Active`, `CreatedAt` preenchido, `UpdatedAt` e `DeletedAt` vazios, e um `AccountCreated`.
2. **Given** uma conta, **When** o nome é alterado para outro valor, **Then** o nome muda, `UpdatedAt` é preenchido e há um `AccountUpdated`.
3. **Given** uma conta Active, **When** é inativada, **Then** fica `Inactive`; e ao ser ativada volta a `Active`, com `AccountUpdated` em cada mudança.
4. **Given** valores iguais aos atuais, **When** a alteração é pedida, **Then** nada muda, `UpdatedAt` fica igual e não há evento.
5. **Given** uma conta, **When** é excluída, **Then** `DeletedAt` é preenchido, o status vira `Inactive` e há um `AccountDeleted` com status `Inactive`.

### Edge Cases

- Alterar ou excluir uma conta já excluída lança `DomainException`.
- Alterar nome e status na mesma chamada gera um único `AccountUpdated`.
- O CPF completo nunca aparece em eventos nem em `ToString()`.
- `Id` e `Cpf` não podem ser alterados depois da criação.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: `Cpf` MUST aceitar entrada com ou sem máscara, normalizar para 11 dígitos e recusar dígitos verificadores errados, todos os dígitos iguais, vazio/nulo e tamanho diferente de 11.
- **FR-002**: `Cpf` MUST expor um formato mascarado `***.XXX.XXX-**`.
- **FR-003**: `FullName` MUST exigir pelo menos duas palavras, com a primeira e a última tendo duas letras ou mais (palavras do meio, como "e", podem ter uma letra); aceitar acentos, hífen e apóstrofo; remover espaços extras; ter no máximo 200 caracteres depois de normalizado.
- **FR-004**: Um value object inválido MUST NOT chegar a existir: a validação acontece na criação.
- **FR-005**: `AccountStatus` MUST ter exatamente `Active` e `Inactive`.
- **FR-006**: `Account` MUST nascer `Active`, com `Id` GUID gerado e imutável, e `Cpf` imutável.
- **FR-007**: O estado de `Account` MUST mudar só por métodos dela: alterar nome, ativar, inativar e excluir.
- **FR-008**: Uma alteração com valores iguais aos atuais MUST NOT mudar `UpdatedAt` nem gerar evento, e o chamador MUST conseguir saber se houve mudança.
- **FR-009**: A exclusão MUST ser lógica: preenche `DeletedAt` e muda o status para `Inactive`.
- **FR-010**: Os eventos MUST ter `EventId`, `AccountId`, `Status` (após a operação) e `OccurredAt`, e MUST NOT ter nome nem CPF.
- **FR-011**: `IAccountRepository` MUST ser declarada no Domain, sem dependência de EF ou outra biblioteca.
- **FR-012**: KRT.Domain MUST NOT referenciar outros projetos nem pacotes NuGet.
- **FR-013**: Todo nome de código, mensagem de erro e teste MUST estar em inglês.
- **FR-014**: Dado inválido e operação em conta excluída MUST lançar `DomainException`.
- **FR-015**: Datas MUST vir por parâmetro `DateTimeOffset now`; os eventos ficam em `Account.DomainEvents` até `ClearDomainEvents()`.

### Key Entities

- **Account**: Id, HolderName (`FullName`), Cpf (`Cpf`), Status, CreatedAt, UpdatedAt, DeletedAt.
- **Cpf**: 11 dígitos; formato mascarado.
- **FullName**: nome normalizado.
- **AccountStatus**: Active, Inactive.
- **Eventos**: AccountCreated, AccountUpdated, AccountDeleted.

## Success Criteria *(mandatory)*

- **SC-001**: Todos os cenários acima cobertos por testes unitários, e `dotnet test` passa.
- **SC-002**: KRT.Domain.csproj sem `PackageReference` nem `ProjectReference`.
- **SC-003**: Nenhum teste acessa banco, cache, mensageria ou rede.
- **SC-004**: Os templates `Class1.cs` e `UnitTest1.cs` foram removidos.

## Assumptions

- Os CPFs de teste são números de exemplo gerados por algoritmo, sem ligação com pessoas.
- O CPF é guardado sem máscara; a máscara de exibição é responsabilidade do `Cpf`.

## Clarifications

### Session 2026-12-16

- Q: Quem cria os eventos de domínio? → A: A `Account` acumula os eventos numa lista `DomainEvents` (somente leitura) com `ClearDomainEvents()`; o caso de uso lê e limpa.
- Q: Como o Domain recusa dado inválido? → A: Lança `DomainException` (exceção própria do Domain), com mensagem em inglês.
- Q: Alterar ou excluir uma conta já excluída? → A: A entidade lança `DomainException`.
- Q: De onde vem a data/hora? → A: Os métodos recebem `DateTimeOffset now` por parâmetro; o Domain nunca lê o relógio.
