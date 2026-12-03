# Quickstart: Planos de assinatura

**Feature**: `004-planos-assinatura`

## Subir o ambiente

```bash
# Homolog (compose via WSL; a API aplica a migration AddSubscriptionPlans no start)
MSYS_NO_PATHCONV=1 wsl --cd /mnt/c/repos/pontua -e docker compose up -d --build

# Dev
cd backend && dotnet ef database update -p Pontua.Infra -s Pontua.API
dotnet run --project Pontua.API            # http://localhost:5157
cd frontend && npm run dev                 # http://localhost:5173
```

Para testar a recusa do pagamento: `Payment__SimulatedResult=decline` na API.

## Testes

```bash
cd backend && dotnet test
cd frontend && npm test
```

## Roteiro de validação (API + app)

Use uma empresa nova (começa no Grátis) com o responsável **Ana**.

| # | Passo | Esperado |
|---|---|---|
| 1 | Migration numa base com empresas antigas | toda empresa tem `company_subscriptions.plan = 0` e um `plan_changes` `Initial` (SC-004) |
| 2 | `GET companies/{id}` | `plan.code = free`, `limits { 0, 10 }`, `usage.members = 1` |
| 3 | Ana tenta criar equipe | 422 `plan_limit_teams`; no app, estado "Seu plano não permite criar equipes" + "Fazer upgrade" |
| 4 | Ana gera convite com `maxUses = 9` | 201; `usage.reservedSeats = 9` |
| 5 | Ana tenta outro convite (`maxUses = 1`) | 422 `plan_limit_members` |
| 6 | 9 pessoas aceitam o convite | 9 aceites; o convite fica `used`; `members = 10`, `reservedSeats = 0` |
| 7 | 10 aceites simultâneos de um convite com 1 vaga livre (script) | exatamente 1 aceite, 9 recusas 422 (SC-001) |
| 8 | `/empresa/plano` → Equipe anual → Confirmar | 200 `applied`; vigência até +12 meses; `plan_changes` `Upgrade` R$ 399,00 `Approved`; criar equipe passa a funcionar |
| 9 | Com `decline`, tentar Empresa mensal | 422 `payment_declined`; plano continua Equipe; histórico grava `Declined` |
| 10 | Com 3 equipes e 12 membros, escolher Grátis | 422 `plan_downgrade_blocked`, `gap { teamsToRemove: 3, membersToDeactivate: 2 }` |
| 11 | Excluir 3 equipes, desativar 2 membros, escolher Grátis | 200 `scheduled`, "Muda para Grátis em …"; `limits` passam a `{ 0, 10 }` já |
| 12 | Com o agendamento ativo, tentar reativar um membro | 422 com a mensagem da troca agendada |
| 13 | Cancelar a mudança | 204; `scheduledChange = null`; limites voltam a `{ 5, 30 }` |
| 14 | Agendar de novo e avançar o relógio (teste unitário com `IClock` falso) além do fim | primeira chamada aplica `DowngradeApplied`; plano Grátis sem vigência |
| 15 | Plano pago com fim no passado e sem agendamento (teste unitário) | `Renewal` aprovada, nova vigência a partir do fim anterior |
| 16 | Gerente (Lia) abre `/empresa/plano` | vê os planos, sem ações, com "Só o responsável…" |
| 17 | Gerente tenta convite sem vaga | mensagem "Fale com o responsável…", sem link de upgrade |
| 18 | Base com empresa acima do limite (inserida à mão) | ponto, aprovações e equipes existentes funcionam; Ana vê `OverLimitBanner` |
| 19 | `vitest-axe` em `PlanPage`, `InvitationsPage`, `TeamsPage` | sem violações; seletor de periodicidade operável por teclado |

## Resultado da validação (T051 · 2026-12-02)

Executado contra a homologação (compose via WSL, imagens reconstruídas, migration aplicada no
start) com o script de roteiro da sessão.

| # | Resultado | Observação |
|---|---|---|
| 1 | ✅ | homologação: 9 empresas, 9 assinaturas, 9 `Initial`; `pontua_dev` validado na T039 |
| 2–6 | ✅ | Grátis 0/10; equipe recusada ("Seu plano não permite criar equipes."); convite de 9 vagas reserva 9; segundo convite recusado; `maxUses` 501 → 400; 9 aceites, convite `used`, 10º aceite recusado |
| 7 | ✅ | coberto por `PlanLimitConcurrencyTests` contra PostgreSQL (10 aceites → 1 sucesso) |
| 8 | ✅ | upgrade Equipe anual `applied`, vigência +12 meses, histórico `upgrade` 39900 `approved`; mesmo plano → 400 |
| 9 | ✅ | com `PAYMENT_SIMULATED_RESULT=decline`: 422 `payment_declined`, plano mantido, histórico `declined` |
| 10 | ✅ | gap 3 equipes / 2 colaboradores: "Exclua 3 equipes e desative 2 colaboradores para mudar para o plano Grátis." |
| 11–13 | ✅ | agendado para o fim da vigência, limites efetivos 0/10, reativação recusada com a mensagem da troca agendada, cancelamento 204 (idempotente), limites voltam a 5/30 |
| 14–15 | ✅ | cobertos por `SubscriptionServiceTests` com relógio falso |
| 16 | ✅ | gerente: `canManage = false`, troca e histórico → 403 |
| 17 | ✅ | coberto pelos testes de frontend (`UpgradeLink` variante "Fale com o responsável") |
| 18 | ✅ | empresa forçada ao Grátis com 2 equipes: `overLimit`, incluir colaborador e marcar ponto funcionam, criar equipe recusado |
| 19 | ✅ | `vitest-axe` nas telas novas (288 testes verdes) |

## Adendo — limite de cargos (roteiro)

| # | Passo | Esperado |
|---|---|---|
| 20 | Empresa nova no Grátis (1 cargo) cria mais 2 cargos | ok; `usage.positions = 3` |
| 21 | Cria o 4º | 422 `plan_limit_positions` "Seu plano permite até 3 cargos." |
| 22 | Edita nome e jornada de cargo existente | ok |
| 23 | Exclui cargo sem colaboradores e com 1 convite pendente | 204; convite removido; `positions = 2` |
| 24 | Convida alguém para o cargo B, aceita, troca o cargo da pessoa para A e tenta excluir B | 409 com sugestão de arquivar |
| 25 | Arquiva B | 204; some de `GET positions`; aparece em `?status=archived`; histórico da pessoa mostra B |
| 26 | Convite ou troca de cargo para B arquivado | 422 "Este cargo está arquivado." |
| 27 | Arquivar cargo com membro ativo | 422 |
| 28 | Com 3 cargos ativos, desarquivar B | 422 `plan_limit_positions` |
| 29 | Plano Equipe com 6 cargos escolhe Grátis | 422 `plan_downgrade_blocked`, `gap.positionsToRemove = 3` |
| 30 | `vitest-axe` em `PositionsPage` e `PositionEditorPage` | sem violações |

### Resultado do adendo de cargos (T068 · 2026-12-02)

Homologação reconstruída; 21 verificações, 0 falhas.

| # | Resultado | Observação |
|---|---|---|
| 20–22 | ✅ | empresa nasce com 1 cargo; 3/3 no Grátis; 4º recusado ("Seu plano permite até 3 cargos."); renomear no limite ok |
| 23 | ✅ | cargo sem colaborador (`hasMemberHistory = false`) excluído com convite pendente; convite removido (404); uso volta a 2 |
| 24 | ✅ | cargo com ex-membro (membro desativado) → 409 sugerindo arquivar |
| 25 | ✅ | arquivado some dos ativos, aparece em `?status=archived` e continua no histórico do membro |
| 26 | ✅ | convite, troca de cargo e reativação de membro para cargo arquivado → 422 `position_archived` |
| 27 | ✅ | arquivar com membro ativo → 422 |
| 28 | ✅ | desarquivar no limite → 422 `plan_limit_positions`; no plano Equipe → 204 |
| 29 | ✅ | Equipe com 6 cargos → Grátis: 422 `plan_downgrade_blocked`, `positionsToRemove = 3`, "Exclua ou arquive 3 cargos para mudar para o plano Grátis." |
| 30 | ✅ | `vitest-axe` em `PositionsPage` e `PositionEditorPage` (309 testes verdes) |

Observação: trocar o cargo de um membro com vigência no mesmo dia em que ele entrou substitui o
vínculo do dia (comportamento da 001); nesse caso o cargo anterior não fica com histórico e pode ser
excluído.
