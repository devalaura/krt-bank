# Specification Analysis: 007-outbox

**Date**: 2026-12-17 | Artefatos: spec.md, plan.md, tasks.md, docs/constitution.md, docs/spec.md, docs/plan.md, código das etapas 4–6

## Findings

| ID | Category | Severity | Location | Summary | Recommendation |
|---|---|---|---|---|---|
| A1 | Risk | MEDIUM | `docs/spec.md` §5 × exchange topic sem fila padrão | Com `mandatory: false`, uma mensagem sem nenhuma fila ligada é confirmada e descartada. Eventos publicados antes de uma área se ligar não chegam a ela. Bate com "uma nova área pode passar a receber avisos", mas é perda silenciosa se nenhuma área estiver ligada. | Decidido pela usuária: aceitar e documentar (README na etapa 9), sem alternate exchange. O exchange é declarado na primeira publicação, então num ambiente novo o primeiro evento sai antes de qualquer fila poder ser ligada pelo painel. |
| A2 | Risk | LOW | FR-002 (`SKIP LOCKED`) com várias instâncias | Dois workers podem publicar eventos da mesma conta fora de ordem (cada um pega um lote diferente). | A spec não exige ordem; o consumidor compara `occurredAt` e `status`. Registrar no `docs/plan.md` (T019). |
| A3 | Risk | LOW | plan.md "Transação aberta durante a publicação" | Com o broker lento, cada confirmação pode esperar o `ContinuationTimeout` (20 s por padrão), segurando os locks do lote. | Aplicado: `ContinuationTimeout` de 5 s. No cliente 7.x ele não limita a espera pela confirmação, então `PublishAsync` também tem um prazo de 5 s (testado com o broker pausado). |
| A4 | Inconsistency | LOW | `IEventPublisher` (etapa 3) × plan | A assinatura muda de `IDomainEvent` para `EventMessage`. | Sem impacto: nada usa a interface ainda (conferido). |
| A5 | Coverage | LOW | `docs/plan.md` "O worker remove a chave depois" (A3 da etapa 6) | O worker apaga a chave mesmo após a sobrescrita bem-sucedida; o próximo GET relê o banco. Correto, só custa uma leitura. | Resolvido: FR-003 e T019 descrevem o motivo atual. |
| A6 | Constitution | LOW | §4 (`dotnet test` não falha) | Mais um container (RabbitMQ) nos testes de integração. | Mesmo pré-requisito de Docker das etapas 4–6. |

Nenhum problema CRITICAL ou HIGH.

## Coverage

| Requisito | Tasks |
|---|---|
| FR-001 | T002, T011, T012, T013 |
| FR-002 | T011, T012 |
| FR-003 | T004, T011, T012 |
| FR-004 | T008, T009, T010 |
| FR-005 | T009, T010, T011, T012 |
| FR-006 | T005, T011, T012 |
| FR-007 | T002, T014 |
| FR-008 | T014, T015 |
| FR-009 | T010, T018 |
| FR-010 | T005, T008, T009 |
| SC-001 | T020 |
| SC-002 | T016 |
| SC-003 | T018 |

Cobertura: 10/10 FR e 3/3 SC. Sem tasks órfãs.

## Constitution Alignment

Interface na Application e implementação na Infrastructure; controllers inalterados; eventos, logs e `LastError` sem nome nem CPF; sem senha no Git; testes unitários sem I/O. Sem violações.
