# API Contract: Planos de assinatura (delta sobre a 003)

**Feature**: `004-planos-assinatura` · Base: [003 contracts/api.md](../../003-equipes-gerentes/contracts/api.md)

Valem as regras gerais da v1 (JSON camelCase, envelope de erro, 404 para empresa sem vínculo).
Legenda: 👤 membro ativo · 🧭 responsável ou gerente · 👑 só o responsável.

## Envelope de erro *(alterado, aditivo)*

```json
{ "sucesso": false, "mensagem": "Seu plano permite até 5 equipes.", "erros": [],
  "codigo": "plan_limit_teams" }   // novo, opcional; ausente nos erros que já existiam
```

| `codigo` | Status | Quando |
|---|---|---|
| `plan_limit_teams` | 422 | criar equipe acima do limite (no Grátis: "Seu plano não permite criar equipes.") |
| `plan_limit_members` | 422 | gerar convite, reativar membro ou aceitar convite sem vaga |
| `plan_limit_positions` | 422 | criar ou desarquivar cargo acima do limite ("Seu plano permite até {n} cargos.") |
| `position_archived` | 422 | ação sobre cargo arquivado (renomear, jornada, convite, troca de cargo, reativar membro cujo cargo está arquivado) |
| `plan_downgrade_blocked` | 422 | downgrade com a empresa acima dos limites do destino (corpo traz `gap`, abaixo) |
| `payment_declined` | 422 | pagamento simulado recusado ("Pagamento não aprovado. Tente novamente.") |

Mensagens:
- equipes: "Seu plano não permite criar equipes." (Grátis) · "Seu plano permite até {n} equipes."
- colaboradores: "Seu plano permite até {n} colaboradores." · com troca agendada:
  "A troca agendada para o plano {nome} permite até {n} colaboradores."
- aceite do convidado: "Esta empresa atingiu o limite de colaboradores do plano. Fale com o
  responsável da empresa."

## Plano *(novo)*

| Método | Rota | Descrição | Perm. |
|---|---|---|---|
| `GET` | `/api/companies/{companyId}/plan` | `PlanOverview`: catálogo + assinatura + uso | 👤 |
| `POST` | `/api/companies/{companyId}/plan/change` | `{ plan, billingPeriod }` → `PlanChangeResult` | 👑 |
| `POST` | `/api/companies/{companyId}/plan/scheduled-change/cancel` | 204; cancela a troca agendada (idempotente) | 👑 |
| `GET` | `/api/companies/{companyId}/plan/history` | `PlanChangeInfo[]` (mais recentes primeiro, máx. 50) | 👑 |

```json
// PlanOverview
{ "paymentMode": "simulated",
  "plans": [
    { "code": "free", "name": "Grátis", "order": 0, "maxTeams": 0, "maxMembers": 10,
      "maxPositions": 3,   // demais planos: 10, 25, null
      "monthlyCents": 0, "yearlyCents": 0, "yearlyDiscountPercent": 0 },
    { "code": "team", "name": "Equipe", "order": 1, "maxTeams": 5, "maxMembers": 30,
      "monthlyCents": 3990, "yearlyCents": 39900, "yearlyDiscountPercent": 16.7 },
    { "code": "business", "name": "Empresa", "order": 2, "maxTeams": 15, "maxMembers": 100,
      "monthlyCents": 9990, "yearlyCents": 95900, "yearlyDiscountPercent": 20 },
    { "code": "unlimited", "name": "Ilimitado", "order": 3, "maxTeams": null, "maxMembers": null,
      "monthlyCents": 24990, "yearlyCents": 224900, "yearlyDiscountPercent": 25 } ],
  "subscription": { "plan": "team", "billingPeriod": "yearly",            // monthly|yearly|null
                    "currentPeriodStart": "2026-12-02", "currentPeriodEnd": "2027-12-02",
                    "scheduledChange": { "plan": "free", "billingPeriod": null,
                                         "effectiveAt": "2027-12-02" } | null },
  "usage": { "members": 8, "reservedSeats": 2, "teams": 3, "positions": 4 },
  "limits": { "maxTeams": 5, "maxMembers": 30, "maxPositions": 10 },      // efetivos (mínimo com o agendado), null = ilimitado
  "overLimit": false,
  "canManage": true }                                  // true só para o responsável
```

Datas em `YYYY-MM-DD` no fuso da empresa.

**`POST plan/change`** — `{ "plan": "business", "billingPeriod": "monthly" }`
(`billingPeriod` obrigatório salvo para `free`). Classificação pelo par (ordem do plano,
periodicidade):

| Caso | Efeito | Resposta |
|---|---|---|
| mesmo plano e periodicidade | 400 (campo `plan`) "Este já é o seu plano." | |
| plano maior, ou mesmo plano mensal → anual | pagamento simulado; aprovado: vale já, nova vigência a partir de agora, cancela agendamento | `200 { "result": "applied", "overview": PlanOverview }` |
| idem, pagamento recusado | nada muda; histórico grava `Declined` | `422 payment_declined` |
| plano menor, ou mesmo plano anual → mensal, **dentro** dos limites do destino | agenda para `currentPeriodEnd` (substitui agendamento anterior) | `200 { "result": "scheduled", "overview": PlanOverview }` |
| idem, **fora** dos limites | nada muda | `422 plan_downgrade_blocked` com `gap` |
| empresa no Grátis escolhendo plano pago | é upgrade (linha 2) | |

```json
// 422 plan_downgrade_blocked
{ "sucesso": false, "codigo": "plan_downgrade_blocked",
  "mensagem": "Exclua 2 equipes e desative 10 colaboradores para mudar para o plano Equipe.",
  "erros": [],
  "gap": { "teamsToRemove": 2, "membersToDeactivate": 10, "seatsInInvitations": 3,
           "positionsToRemove": 1 } }
// PlanChangeInfo
{ "kind": "upgrade", /* initial|upgrade|periodChange|downgradeScheduled|downgradeCanceled|downgradeApplied|renewal */
  "fromPlan": "free", "fromBillingPeriod": null, "toPlan": "team", "toBillingPeriod": "yearly",
  "amountCents": 39900, "paymentResult": "approved", /* approved|declined|notApplicable */
  "changedBy": "Ana Silva" /* null em automáticas */, "createdAt": "...",
  "effectiveAt": "2027-12-02" /* YYYY-MM-DD no fuso da empresa; só em downgradeScheduled (data em que a troca vale), null nos demais */ }
```

`membersToDeactivate` considera as vagas reservadas em convites (`seatsInInvitations`): revogar
convites também reduz a diferença; a mensagem cita convites quando `seatsInInvitations > 0`
("…ou revogue convites…").

## Companies *(alterado)*

`CompanyInfo` (`GET /api/companies/{companyId}`) ganha `plan` — resumo para todos os membros:

```json
"plan": { "code": "free", "name": "Grátis", "billingPeriod": null,   // monthly|yearly|null (null no Grátis)
          "limits": { "maxTeams": 0, "maxMembers": 10, "maxPositions": 3 },
          "usage": { "members": 2, "reservedSeats": 0, "teams": 0, "positions": 1 },
          "overLimit": false, "scheduledChange": null }
```

`POST /api/companies` cria a empresa já com a assinatura Grátis.

## Teams / Invitations / Members *(alterado — checagem de limite)*

| Método | Rota | Mudança |
|---|---|---|
| `POST` | `/teams` | 422 `plan_limit_teams` |
| `POST` | `/invitations` | corpo ganha `maxUses` (1–500, padrão 1); 400 fora do intervalo; 422 `plan_limit_members` |
| `POST` | `/api/invitations/{token}/accept` | 422 `plan_limit_members` (mensagem do convidado); 422 "Este convite já foi usado por todas as pessoas previstas." quando esgotado |
| `GET` | `/api/invitations/{token}` | status pode ser `used` |
| `POST` | `/members/{memberId}/reactivate` | 422 `plan_limit_members` |

`InvitationInfo` ganha `maxUses` e o status `used` (filtro `status=used` aceito).

Ações que **não** checam limite (FR-011): marcações, aprovações, incluir na equipe quem já é
membro, remover, gerentes, cargos, desativar, excluir equipe, revogar convite.

## Configuração

| Chave | Valores | Padrão |
|---|---|---|
| `Payment__SimulatedResult` | `approve` \| `decline` | `approve` |

## Positions *(alterado — adendo de cargos)*

| Método | Rota | Mudança | Perm. |
|---|---|---|---|
| `GET` | `/positions?status=active\|archived\|all` | padrão `active`; `PositionInfo` ganha `archivedAt` (`null` = ativo) | 👤 |
| `POST` | `/positions` | 422 `plan_limit_positions` | 👑 |
| `PUT` | `/positions/{id}` e `/positions/{id}/schedule` | 422 "Este cargo está arquivado." | 👑 |
| `DELETE` | `/positions/{id}` | 204 se o cargo **nunca teve colaborador** (remove convites e jornadas do cargo); 422 com membros ativos; 409 "Este cargo já teve colaboradores e não pode ser excluído. Arquive-o para tirá-lo do limite." | 👑 |
| `POST` | `/positions/{id}/archive` | 204; 422 "Este cargo tem colaboradores. Troque o cargo deles antes de arquivar." se há membro vigente hoje ou agendado; revoga convites ativos do cargo; idempotente | 👑 |
| `POST` | `/positions/{id}/unarchive` | 204; 422 `plan_limit_positions`; idempotente | 👑 |

Cargo arquivado também é recusado (422 "Este cargo está arquivado.") em `POST /invitations` e
`PUT /members/{id}/position`. `PositionInfo.archivedAt` vem como `YYYY-MM-DD` no fuso da empresa.
`PositionInfo` também ganha `hasMemberHistory` (boolean, sempre presente): `true` se algum membro
já esteve no cargo em qualquer data (é o que impede a exclusão; o app só mostra "Excluir" quando `false`).

A mensagem do downgrade bloqueado inclui cargos: "… exclua ou arquive {n} cargo(s) …".
