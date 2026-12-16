# Specification Analysis: 004-persistence

**Date**: 2026-12-16 | Artefatos: spec.md, plan.md, tasks.md, docs/constitution.md, código das etapas 2 e 3

## Findings

| ID | Category | Severity | Location | Summary | Recommendation |
|---|---|---|---|---|---|
| A1 | Constitution | MEDIUM | constituição §4 ("nenhuma etapa termina com `dotnet test` falhando") × KRT.IntegrationTests | Sem Docker rodando, `dotnet test` da solução falha. | Docker é pré-requisito declarado (clarify). `dotnet test KRT.Tests` continua verde sem Docker (SC-001). Documentar no README (etapa 9). |
| A2 | Inconsistency | MEDIUM | `docs/plan.md` "Estrutura" lista só KRT.Tests com "testes unitários" | O projeto novo KRT.IntegrationTests não aparece no plano geral. | T025 atualiza `docs/plan.md`. |
| A3 | Risk | LOW | plan.md "Sem controle de concorrência otimista" | Dois PATCH simultâneos na mesma conta: a última gravação vence, cada um com seu evento; um PATCH concorrente com um DELETE podia deixar a conta excluída como `Active`. | Resolvido na revisão do PR #3: concorrência otimista com `xmin` e `ConcurrencyConflictException` (FR-011). |
| A4 | Risk | LOW | value converter `FullName.Create` / `Cpf.Create` na leitura | Se a regra de validação mudar no futuro, dados antigos podem falhar ao ser lidos. | Aceitar; hoje todo dado entra pelas mesmas fábricas. |
| A5 | Underspecification | LOW | spec §7 (503 com banco fora) | A tradução de falha de conexão do Npgsql para 503 não está nesta etapa. | Fica na etapa 5 (tratamento de erros da Api); citar `NpgsqlException` lá. |
| A6 | Coverage | LOW | US1.3 (falha não grava nada) | Coberto indiretamente pelo teste de CPF duplicado (T020: só 1 conta e 1 outbox). | Suficiente. |

Nenhum problema CRITICAL ou HIGH. A2 (`analysis` da etapa 3) fica resolvido: o plan define que o repositório grava os `DomainEvents` no Outbox e só depois chama `ClearDomainEvents()`.

## Coverage

| Requisito | Tasks |
|---|---|
| FR-001 | T009, T010, T016 |
| FR-002 | T007, T008, T016 |
| FR-003 | T009, T010, T019 |
| FR-004 | T009, T010, T016, T020 |
| FR-005 | T011, T012, T020 |
| FR-006 | T012, T018 |
| FR-007 | T012, T019 |
| FR-008 | T014, T023 |
| FR-009 | T015, T022 |
| FR-010 | T006, T009, T017 |
| SC-001, SC-002 | T024 |
| SC-003 | T016, T021 |
| SC-004 | T023 |

Cobertura: 10/10 FR e 4/4 SC. Sem tasks órfãs.

## Constitution Alignment

Domain continua sem dependências (mapeamento só por Fluent API). Exclusão sempre lógica. Sem senha no Git. Testes unitários sem banco; os de banco ficam em projeto separado. Ressalva única: A1.
