# Specification Analysis: 003-use-cases

**Date**: 2026-12-16 | Artefatos: spec.md, plan.md, tasks.md, docs/constitution.md, Domain implementado (etapa 2)

## Findings

| ID | Category | Severity | Location | Summary | Recommendation |
|---|---|---|---|---|---|
| A1 | Risk | MEDIUM | `Account.EnsureNotBeforeLastChange` (Domain) × `TimeProvider` em várias instâncias | Com relógios de instâncias levemente diferentes, um PATCH/DELETE logo após outra alteração pode receber `now` anterior ao `UpdatedAt` e virar `DomainException` → 400. | Aceitar por ora (janela de milissegundos, servidores com NTP). Se aparecer, reavaliar a regra no Domain. Não bloqueia a etapa 3. |
| A2 | Underspecification | LOW | `IAccountRepository` (Domain) | O contrato não diz que a implementação grava `DomainEvents` no Outbox e depois chama `ClearDomainEvents()`. | Registrar no plan da etapa 4/7 e, se quiser, num `<summary>` da interface. |
| A3 | Constitution | LOW | plan.md / constituição §1 | "Application depende só do Domain" — `Microsoft.Extensions.Logging.Abstractions` é pacote, não projeto, e resolve requisitos da spec (§6, §7). | Manter; justificado no Constitution Check. |
| A4 | Inconsistency | LOW | tasks.md T001 | `KRT.Application/Class1.cs` já não existe. | T001 vira verificação; sem efeito. |
| A5 | Coverage | LOW | docs/plan.md "UpdateAccount e DeleteAccount com ID inexistente" | Coberto em US3.6 e US4.2. | Nenhuma. |

Nenhum problema CRITICAL ou HIGH.

## Coverage

| Requisito | Tasks |
|---|---|
| FR-001 | T002, T020 |
| FR-002 | T008, T011, T014, T017 |
| FR-003 | T007, T008 |
| FR-004 | T005, T007, T010, T013, T016 |
| FR-005 | T006 |
| FR-006 | T010, T011 |
| FR-007 | T010, T011, T013, T014, T016, T017 |
| FR-008 | T013, T014, T016, T017 |
| FR-009 | T007, T008, T013, T014 |
| FR-010 | T004 |
| FR-011 | T003 + todos os testes |
| SC-001, SC-003 | T021 |
| SC-002 | T002, T020 |

Cobertura: 11/11 FR e 3/3 SC. Sem tasks órfãs.

## Constitution Alignment

Sem violações. Regras de negócio nos casos de uso e no Domain, nenhuma no controller; CPF completo fora de cache, logs e mensagens; testes sem I/O.
