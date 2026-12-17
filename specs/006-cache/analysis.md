# Specification Analysis: 006-cache

**Date**: 2026-12-17 | Artefatos: spec.md, plan.md, tasks.md, docs/constitution.md, docs/spec.md, docs/plan.md, código das etapas 3–5

## Findings

| ID | Category | Severity | Location | Summary | Recommendation |
|---|---|---|---|---|---|
| A1 | Risk | MEDIUM | Clarify "timeouts padrão (5 s)" × `docs/spec.md` §6 ("a consulta continua funcionando pelo banco") | Com o Redis travado (aceita conexão mas não responde), um GET pode esperar até ~10 s (leitura + gravação), e um PATCH/DELETE até ~10 s (duas tentativas de gravação após salvar). Com o Redis desligado (conexão recusada), a falha é imediata. Funciona, mas lento. | Manter a decisão da usuária. Se a lentidão incomodar, baixar `SyncTimeout`/`AsyncTimeout` para ~1 s só via connection string (`localhost:6379,syncTimeout=1000,asyncTimeout=1000`), sem mudar código. |
| A2 | Inconsistency | MEDIUM | `docs/plan.md` "Cache" ("alteração e exclusão: remove a chave") × código da etapa 3 (sobrescreve com dado novo ou marcador de excluída) | O plano geral ficou desatualizado desde a revisão da etapa 3. | Resolvido por T015, que atualiza a seção sem tocar na linha da etapa 8. |
| A3 | Underspecification | LOW | `docs/plan.md` "O worker remove a chave uma segunda vez" | Com a sobrescrita, remover de novo só força uma nova leitura do banco; não está errado, mas o motivo descrito mudou. | Revisitar na etapa 7. |
| A4 | Risk | LOW | FR-004 (sem config → cache nulo) | Um container sem `ConnectionStrings__Cache` funciona sem cache sem dar erro. | O aviso no log (T008) torna isso visível; o compose da etapa 8 deve definir a variável. |
| A5 | Coverage | LOW | US2.2 (Redis fora ao subir) | Coberto por T011: a factory sobe com o Redis em porta fechada. | Suficiente. |

Nenhum problema CRITICAL ou HIGH. A3 da etapa 5 (cache diário não atendido com `NullCacheService`) fica resolvido aqui.

## Coverage

| Requisito | Tasks |
|---|---|
| FR-001 | T004, T005, T006 |
| FR-002 | T004, T005, T010 |
| FR-003 | T003, T007 |
| FR-004 | T007, T008 |
| FR-005 | T007, T011 |
| FR-006 | T011 |
| FR-007 | T004, T006 |
| SC-001 | T016 |
| SC-002 | T012 |
| SC-003 | T014 |

Cobertura: 7/7 FR e 3/3 SC. Sem tasks órfãs.

## Constitution Alignment

Infrastructure implementa a interface da Application; CPF fora de chaves e valores de cache; testes unitários sem Redis; sem senha no Git. Sem violações.
