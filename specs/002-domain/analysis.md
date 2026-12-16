# Specification Analysis: 002-domain

**Date**: 2026-12-16 | Artefatos: spec.md, plan.md, tasks.md, docs/constitution.md

## Findings

| ID | Category | Severity | Location | Summary | Recommendation |
|---|---|---|---|---|---|
| A1 | Ambiguity | LOW | docs/plan.md "Validações"; plan.md FullName | "Pelo menos duas palavras com duas letras ou mais" pode ser lido como "toda palavra" ou "pelo menos duas palavras". O plan adotou "primeira e última palavra ≥ 2 letras"; palavras do meio podem ter uma letra, para aceitar o conectivo "e" ("Maria e Silva"). | Manter; está testado e explícito no plan. |
| A2 | Inconsistency | LOW | docs/plan.md "Testes unitários" (Account: "ativa, inativa") vs plan.md (método único `Update`) | O plano geral sugere métodos separados; aqui ativar/inativar é `Update(null, status, now)`. Os casos de teste continuam cobertos. | Nenhuma ação; justificado no plan.md. |
| A3 | Underspecification | LOW | plan.md `IAccountRepository` | A persistência dos eventos no Outbox (etapa 7) não está no contrato. É intencional: a Infrastructure lê `DomainEvents` ao salvar. | Revisitar na etapa 4/7. |

Nenhum problema CRITICAL, HIGH ou MEDIUM.

## Coverage

| Requisito | Tasks |
|---|---|
| FR-001, FR-002 | T006, T007 |
| FR-003 | T009, T010 |
| FR-004 | T007, T010 |
| FR-005 | T004 |
| FR-006–FR-009 | T012, T013 |
| FR-010 | T005, T012 |
| FR-011 | T014 |
| FR-012 | T002 |
| FR-013 | T016 |
| FR-014 | T003, T007, T010, T013 |
| FR-015 | T013 |
| SC-001, SC-003 | T017 |
| SC-002 | T002 |
| SC-004 | T001 |

Cobertura: 15/15 FR e 4/4 SC com ao menos uma task. Nenhuma task órfã.

## Constitution Alignment

Sem violações: Domain sem dependências (T002), validação na criação, estado só por métodos, inglês, testes sem I/O, CPF completo fora de eventos e de `ToString()`.
