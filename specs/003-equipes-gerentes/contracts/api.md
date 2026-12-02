# API Contract: Equipes, gerentes e cargos sem ponto (delta sobre a v1)

**Feature**: `003-equipes-gerentes` · Base: [001 contracts/api.md](../../001-pontua-backend-core/contracts/api.md)

Valem as regras gerais da v1 (JSON camelCase, datas no fuso da empresa, `DateRange`, envelope
de erro, 404 para empresa sem vínculo). Este documento lista **apenas o que muda**.

**Permissões** (substitui a legenda da v1):
👤 membro ativo · 🧭 responsável **ou** gerente de uma equipe da qual o membro-alvo é
colaborador · 🛡 responsável ou gerente **da equipe da rota** · 👑 só o responsável.

Códigos novos de erro:

| Status | Quando |
|---|---|
| 403 | gerente agindo fora das equipes que gerencia; gerente revisando a própria marcação; gerente trocando o próprio cargo, o do responsável ou o de outro gerente da mesma equipe |
| 409 | nome de equipe já usado; membro já é colaborador/gerente ativo da equipe; marcação já decidida por outra pessoa |
| 422 | "Seu cargo não registra ponto nesta data."; incluir membro inativo na equipe |

---

## Removido

| Método | Rota | Motivo |
|---|---|---|
| `PUT` | `/api/companies/{companyId}/members/{memberId}/manager` | gestor por cargo substituído por equipes (FR-027) |

Campos removidos: `MemberInfo.isManager`, `MemberInfo.managedPositionIds`,
`CompanySummary.isManager`, `MyAccessInfo.isManager`, `MyAccessInfo.managedPositionIds`.
Query `positionId` de `GET approvals` continua, e ganha `teamId`.

---

## Companies *(alterado)*

| Método | Rota | Descrição | Perm. |
|---|---|---|---|
| `GET` | `/api/companies` | `CompanySummary[]` — troca `isManager` por `managesTeams: boolean` | autenticado |
| `GET` | `/api/companies/{companyId}` | `CompanyInfo` com `myAccess` novo (abaixo) | 👤 |
| `POST` | `/api/companies/{companyId}/teams-migration-notice/dismiss` | 204; zera o aviso de migração | 👑 |

```json
// MyAccessInfo (novo formato)
{ "memberId": 15, "isOwner": false,
  "managedTeams": [ { "teamId": 3, "name": "Suporte" } ],
  "teamIds": [ 7 ],                    // equipes de que é colaborador
  "recordsPunchesToday": true,         // cargo vigente hoje registra ponto
  "teamsMigrationNotice": false }      // só true para o responsável, quando houver aviso
```

---

## Positions *(alterado)*

`ScheduleInput` ganha `recordsPunches` (padrão `true`). Com `false`, os demais campos são
ignorados e podem ser omitidos, exceto `effectiveFrom`.

```json
// cargo "Diretoria" — não registra ponto a partir de hoje
{ "recordsPunches": false, "effectiveFrom": "2026-12-02" }
// ScheduleInfo e PositionInfo ganham:
{ "recordsPunches": false }
```

- `POST /positions` aceita `schedule.recordsPunches = false`.
- `PUT /positions/{id}/schedule` com `recordsPunches` diferente da versão atual = ativar/
  desativar com vigência (FR-004).
- `PUT /members/{id}/schedule` → **422** se o cargo vigente na `effectiveFrom` não registra ponto.

---

## Teams *(novo)*

| Método | Rota | Descrição | Perm. |
|---|---|---|---|
| `GET` | `/api/companies/{companyId}/teams` | `TeamInfo[]` — responsável: todas; gerente: as que gerencia; demais: 403 | 🧭 |
| `POST` | `/api/companies/{companyId}/teams` | `{ name }` → `201 TeamInfo` | 👑 |
| `GET` | `/api/companies/{companyId}/teams/{teamId}` | `TeamDetail` (colaboradores e gerentes) | 🛡 |
| `PUT` | `/api/companies/{companyId}/teams/{teamId}` | `{ name }` → `TeamInfo` | 👑 |
| `DELETE` | `/api/companies/{companyId}/teams/{teamId}` | 204; exclusão lógica + remove vínculos + revoga convites (FR-009) | 👑 |
| `POST` | `/api/companies/{companyId}/teams/{teamId}/members` | `{ memberIds: [] }` (1–50) → `TeamDetail`; 422 inativo; ignora quem já é colaborador | 🛡 |
| `DELETE` | `/api/companies/{companyId}/teams/{teamId}/members/{memberId}` | 204; remove só desta equipe | 🛡 |
| `POST` | `/api/companies/{companyId}/teams/{teamId}/managers` | `{ memberId }` → `TeamDetail`; 409 se já gerente | 👑 |
| `DELETE` | `/api/companies/{companyId}/teams/{teamId}/managers/{memberId}` | 204 | 👑 |
| `GET` | `/api/companies/{companyId}/teams/{teamId}/candidates?search=` | `MemberPick[]` — membros ativos da empresa que **não** são colaboradores desta equipe (máx. 50) | 🛡 |
| `GET` | `/api/companies/{companyId}/teams/overview` | `TeamOverview[]` (hoje) — visão de gerente (FR-021) | 🧭 |
| `GET` | `/api/companies/{companyId}/teams/{teamId}/collaborators` | `CollaboratorStatus[]` (hoje), por nome (FR-023) | 🛡 |
| `GET` | `/api/companies/{companyId}/teams/unassigned/collaborators` | `CollaboratorStatus[]` dos membros ativos sem equipe | 👑 |

```json
// TeamInfo
{ "teamId": 3, "name": "Suporte", "collaborators": 12,
  "managers": [ { "memberId": 15, "name": "João Lima" } ], "createdAt": "..." }
// TeamDetail
{ "teamId": 3, "name": "Suporte",
  "managers": [ { "memberId": 15, "name": "João Lima", "assignedAt": "...", "assignedBy": "Ana Silva" } ],
  "collaborators": [ { "memberId": 21, "name": "Bia Souza", "position": { "positionId": 4, "name": "Atendente" },
                       "isManager": false, "otherTeams": [ "Vendas" ], "addedAt": "...", "addedBy": "João Lima" } ] }
// MemberPick
{ "memberId": 30, "name": "Caio Reis", "position": "Atendente", "teams": [ "Vendas" ] }
// TeamOverview — teamId null = grupo "Sem equipe" (name "Sem equipe", managers []; só para o responsável, só se houver alguém)
{ "teamId": 3, "name": "Suporte", "collaborators": 12, "missingToday": 2, "pendingPunches": 5,
  "managers": [ { "memberId": 15, "name": "João Lima" } ] }
// CollaboratorStatus
{ "memberId": 21, "name": "Bia Souza", "position": "Atendente", "recordsPunches": true,
  "daySituation": "working" /* working|missing|complete|dayOff|noPunch */,
  "pendingPunches": 1, "isManager": false, "punchesToday": 2 }
```

Ordenação: equipes por nome (grupo "Sem equipe" por último); colaboradores por nome.

Notas de implementação (backend entregue):
- `position` é `{ positionId, name } | null` em `TeamDetail.collaborators[]` e só o nome (`string | null`) em `MemberPick` e `CollaboratorStatus`.
- `POST teams/{id}/members`: ids repetidos ignorados; 404 membro inexistente, 422 inativo (nada é gravado); 409 só em corrida.
- `DELETE .../members/{memberId}` e `.../managers/{memberId}` são idempotentes (204 mesmo sem vínculo).
- `punchesToday` conta válidas, aprovadas e pendentes de hoje; `daySituation` usa marcações efetivas (inclui pendentes) para `working` × `complete`.
- Convite: gerente sem `teamId` → 400 (campo `teamId`); equipe não gerenciada → 403; equipe inexistente/excluída → 404.
- Filtro `teamId` em `members`/`approvals`: 404 equipe inexistente, 403 não gerenciada.
- 409 de aprovar/rejeitar sempre "Esta marcação já foi decidida.".
- `filter` inválido → 400 (campo `filter`); `pending`/`manual` retornam só os dias filtrados, em ordem crescente; `manual` inclui manuais de qualquer status.
O gerente que também é colaborador aparece na lista da equipe (com `isManager: true`).

---

## Members *(alterado)*

| Método | Rota | Mudança | Perm. |
|---|---|---|---|
| `GET` | `/members?status=&positionId=&teamId=` | gerente vê só colaboradores das equipes que gerencia; novo filtro `teamId` | 🧭 |
| `GET` | `/members/{memberId}` | 🧭 ou o próprio; `MemberInfo` ganha `teams: [{teamId,name}]` e `managedTeams: [{teamId,name}]` | 🧭 |
| `PUT` | `/members/{memberId}/position` | agora também gerente (FR-014): 403 se alvo = chamador, responsável ou gerente de uma equipe que o chamador gerencia | 🧭 |
| `PUT/DELETE` | `/members/{memberId}/schedule` | sem mudança | 👑 |
| `POST` | `/members/{memberId}/deactivate` | também encerra vínculos de equipe e gerência (FR-010) | 👑 |

---

## Invitations *(alterado)*

| Método | Rota | Mudança | Perm. |
|---|---|---|---|
| `GET` | `/invitations?{DateRange}&status=&teamId=` | gerente vê só convites das equipes que gerencia | 🧭 |
| `POST` | `/invitations` | `{ positionId, teamId?, expiresInDays? }` — `teamId` obrigatório para gerente (deve gerenciar) | 🧭 |
| `POST` | `/invitations/{invitationId}/revoke` | gerente só revoga convites das suas equipes | 🧭 |
| 🔓 `GET` | `/api/invitations/{token}` | resposta ganha `teamName` (nulo se sem equipe) | público |
| `POST` | `/api/invitations/{token}/accept` | inclui o membro na equipe do convite | autenticado |

`InvitationInfo` ganha `team: { teamId, name } | null`.

---

## Punches *(alterado)*

| Método | Rota | Mudança |
|---|---|---|
| `POST` | `/punches` | 422 "Seu cargo não registra ponto nesta data." (FR-002) |
| `POST` | `/punches/manual` | 422 idem, avaliado na `workDate` informada |
| `POST` | `/punches/offline` | novo `result` por item: `not_allowed` (avaliado na data do `punchedAt`) |
| `GET` | `/members/{memberId}/punches?{DateRange}&filter=all\|pending\|manual` | novo `filter` (padrão `all`): `pending` = dias com marcação pendente; `manual` = dias com marcação manual; permissão 🧭 ou o próprio |
| `GET` | `/punches/me?{DateRange}&filter=` | mesmo filtro |

`DayRecord` ganha `recordsPunches: boolean`.

## Approvals *(alterado)*

| Método | Rota | Mudança |
|---|---|---|
| `GET` | `/approvals?{DateRange}&type=&positionId=&teamId=` | escopo = colaboradores das equipes gerenciadas; membros de cargo sem ponto nunca aparecem como `missing`; novo filtro `teamId` |
| `POST` | `/punches/{punchId}/approve` e `/reject` | 🧭; 403 na própria marcação (não-responsável); 409 se já decidida |

`PendingPanelMember` (item de `members[]` em cada dia do painel) ganha `teams` com as equipes
**atuais** de que o membro é colaborador (vínculo ativo, equipe não excluída), em ordem de nome.
O campo vem `[]` quando o membro não está em nenhuma equipe. Para o gerente, a lista mostra todas
as equipes do membro, e não só as que ele gerencia, como em `TeamDetail.collaborators[].otherTeams`.
O campo existe para a legenda "Atendente · Suporte" do cartão (revisão T065, A-10).

```json
{ "memberId": 21, "name": "Bia Souza", "position": "Atendente",
  "teams": [ { "teamId": 3, "name": "Suporte" } ],
  "situation": "pending", "isWorkDay": true, "punches": [ ... ] }
```

## Summary *(alterado)*

`GET members/{memberId}/summary` — permissão 🧭 ou o próprio. `DaySummaryInfo` ganha
`recordsPunches`; dias sem ponto têm `expectedMinutes = 0` e `balanceMinutes` só com o
trabalhado efetivo (normalmente 0).
