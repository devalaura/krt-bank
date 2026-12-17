# Specification Analysis: 005-api

**Date**: 2026-12-16 | Artefatos: spec.md, plan.md, tasks.md, docs/constitution.md, docs/plan.md, código das etapas 2–4

## Findings

| ID | Category | Severity | Location | Summary | Recommendation |
|---|---|---|---|---|---|
| A1 | Inconsistency | MEDIUM | `docs/plan.md` tabela "Endpoints" × FR-001 | A tabela não lista 409 em PATCH e DELETE, mas a etapa 4 criou `ConcurrencyConflictException` (→ 409). | Resolvido: FR-009 e task T017a acrescentam o 409 no `docs/plan.md`, sem tocar a linha da etapa 8. |
| A2 | Inconsistency | MEDIUM | `docs/plan.md` "Api → Infrastructure só para registrar as dependências" × detecção do 503 | Na primeira versão, o handler da Api chamava `DatabaseFailure` da Infrastructure. | Resolvido por decisão da usuária: o repositório lança `DatabaseUnavailableException` (Application); a Api usa a Infrastructure só no registro (FR-005, T005–T005b, T017). |
| A3 | Coverage | LOW | `docs/spec.md` §6 (cache diário) | Com `NullCacheService`, toda consulta vai ao banco até a etapa 6. | Esperado (clarify); a etapa 6 cumpre o requisito. |
| A4 | Underspecification | LOW | `docs/spec.md` §5 (avisos) | Eventos acumulam no Outbox sem publicação até a etapa 7. | Esperado (clarify). |
| A5 | Risk | LOW | plan.md 503 | `DatabaseFailure` reconhece só `NpgsqlException` não-servidor; uma falha de conexão embrulhada de outro jeito cairia em 500. | Teste de integração com porta fechada (T013) valida o caminho real. Após o code review: `PostgresException` das classes 08, 53 e 57P (banco subindo, desligando, sem conexões livres) também vira 503. |

Nenhum problema CRITICAL ou HIGH. A5 da etapa 4 (503 com banco fora) fica resolvido aqui.

## Coverage

| Requisito | Tasks |
|---|---|
| FR-001 | T011, T012 |
| FR-002 | T012 |
| FR-003 | T006, T007, T008, T011 |
| FR-004 | T006, T007, T017 |
| FR-005 | T005, T005a, T005b, T013, T017 |
| FR-006 | T004 |
| FR-007 | T012, T015 |
| FR-008 | T016 |
| FR-009 | T017a |
| SC-001 | T008 |
| SC-002 | T014 |
| SC-003 | T018 |

Cobertura: 9/9 FR e 3/3 SC. Sem tasks órfãs.

## Constitution Alignment

Controllers sem regra; erros sem detalhes internos; CPF fora de respostas de erro e logs; testes unitários sem I/O. Sem violações.
