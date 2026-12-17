# Specification Analysis: 008-docker-compose

**Date**: 2026-12-17 | Artefatos: spec.md, plan.md, tasks.md, docs/constitution.md, docs/plan.md, código das etapas 4–7

## Findings

| ID | Category | Severity | Location | Summary | Recommendation |
|---|---|---|---|---|---|
| C1 | Underspecification | HIGH | FR-006 / clarify | Faltava decidir como as tabelas são criadas no compose. | Resolvido: a usuária escolheu a Api em Development (T006). |
| A2 | Risk | MEDIUM | plan.md "RabbitMQ pré-definido" | Com definições importadas na subida, o RabbitMQ pode não criar o usuário de `RABBITMQ_DEFAULT_USER`, e a Api não consegue se conectar. | T005 verifica na primeira subida. Plano B: incluir o usuário no `definitions.json` a partir do `.env` por um passo de inicialização. |
| A3 | Inconsistency | LOW | `docs/plan.md` "Eventos" ("cada área tem a própria fila") × filas `fraud-prevention`/`cards` criadas pelo compose | No compose local, as filas de exemplo são criadas pela infraestrutura, não pelas áreas. | Aceitável: são exemplos locais (clarify). Registrar no README (etapa 9). Resolve A1 da etapa 7 para o ambiente do compose. |
| A4 | Risk | LOW | opção A × `UseHttpsRedirection` | Sem porta HTTPS no container, o ASP.NET loga um aviso por não saber para onde redirecionar; as requisições HTTP funcionam. | Aceitar. |
| A5 | Risk | LOW | `.env` × URIs | Senha com `@`, `:` ou `/` quebra a URI do RabbitMQ. | O `.env.example` orienta usar só letras e números. |
| A6 | Constitution | LOW | §6 ("README explica como rodar") | O passo `cp .env.example .env` e as URLs só serão documentados na etapa 9. | Escopo da etapa 9. |

Nenhum problema CRITICAL ou HIGH pendente (C1 resolvido).

## Coverage

| Requisito | Tasks |
|---|---|
| FR-001 | T003 |
| FR-002 | T006, T008 |
| FR-003 | T002, T006, T007 |
| FR-004 | T006, T008 |
| FR-005 | T004, T005, T010 |
| FR-006 | T006, T009 |
| FR-007 | T006, T011 |
| FR-008 | T006, T008 |
| SC-001 | T008 |
| SC-002 | T009 |
| SC-003 | T012 |

Cobertura: 8/8 FR e 3/3 SC.

## Constitution Alignment

Senhas fora do Git, dados fictícios e nenhuma mudança de regra. Sem violações.
