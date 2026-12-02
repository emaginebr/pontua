# Data Model: Equipes, gerentes de equipe e cargos sem ponto

**Feature**: `003-equipes-gerentes` · Base: [001 data-model](../001-pontua-backend-core/data-model.md)

Convenções da constituição (Princípio V): snake_case plural, PK `{entidade}_id` bigint
identity, `{tabela}_pkey`, `fk_{pai}_{filho}`, `ClientSetNull`, `timestamp without time zone`
em UTC, `date` para datas locais da empresa. Uma migration: `AddTeamsAndNoPunchPositions`.

## Diagrama (somente o que muda)

```mermaid
erDiagram
    companies ||--o{ teams : "tem"
    teams ||--o{ team_members : "colaboradores"
    members ||--o{ team_members : "participa de"
    teams ||--o{ team_managers : "gerentes"
    members ||--o{ team_managers : "gerencia"
    teams |o--o{ invitations : "equipe do convite"
    positions ||--o{ schedules : "jornada (com records_punches)"
```

`manager_positions` é **removida** e `members.is_manager` é **removida** (R-05).

---

## schedules *(alterada)*

| Coluna | Tipo | Regras |
|---|---|---|
| records_punches | boolean | **nova**; `DEFAULT true`. Só pode ser `false` em jornada de cargo (`position_id` não nulo) |
| weekly_minutes | integer | passa a aceitar **0**, apenas quando `records_punches = false` (senão 1–10080) |

- Check `schedules_records_punches_ck`: `records_punches OR position_id IS NOT NULL`.
- Versão com `records_punches = false`: sem linhas em `schedule_days`/`schedule_periods`,
  `weekly_minutes = 0`, `mode = Weekly` (ignorado).
- Linhas existentes recebem `true` (default).

**Resolução por (membro, dia)** (`ScheduleResolver`):
1. cargo vigente no dia (`member_positions`);
2. versão do cargo vigente no dia → se `records_punches = false`, o dia é **sem ponto**
   (jornada própria do membro ignorada);
3. senão, jornada própria do membro (se houver e não `inherits_position`), senão a do cargo.

`ResolvedSchedule` ganha `RecordsPunches`. `DayEvaluator` com `RecordsPunches = false`:
`IsWorkDay = false`, `ExpectedMinutes = 0`, `Missing = false`, `RecordsPunches = false`.

## companies *(alterada)*

| Coluna | Tipo | Regras |
|---|---|---|
| teams_migration_notice | boolean | **nova**; `DEFAULT false`. A migration grava `true` nas empresas que tinham `manager_positions`; volta a `false` quando o responsável dispensa o aviso |

## members *(alterada)*

- `is_manager` **removida**. Ao desativar um membro: `removed_at = agora` em todos os seus
  `team_members` e `team_managers` ativos (FR-010).

## teams *(nova)*

| Coluna | Tipo | Regras |
|---|---|---|
| team_id | bigint identity | PK `teams_pkey` |
| company_id | bigint | FK `fk_company_team` |
| name | varchar(80) | obrigatório, sem espaços nas pontas |
| created_by_user_id | bigint | FK `fk_user_team` |
| created_at / updated_at | timestamp | UTC |
| deleted_at | timestamp | nulo enquanto ativa |
| deleted_by_user_id | bigint | FK `fk_user_team_deleted`; nulo enquanto ativa |

- Índice único parcial `ix_teams_company_name` em `(company_id, lower(name)) WHERE deleted_at IS NULL` (FR-005).
- Excluir (lógico) uma equipe, na mesma transação: `deleted_at`; `removed_at` em todos os
  `team_members` e `team_managers` ativos; `revoked_at` nos convites ativos da equipe (FR-009).

## team_members *(nova — colaboradores)*

| Coluna | Tipo | Regras |
|---|---|---|
| team_member_id | bigint identity | PK `team_members_pkey` |
| team_id | bigint | FK `fk_team_team_member` |
| member_id | bigint | FK `fk_member_team_member` |
| added_at | timestamp | UTC |
| added_by_user_id | bigint | FK `fk_user_team_member` (autor da inclusão ou do aceite do convite) |
| removed_at | timestamp | nulo enquanto ativo |
| removed_by_user_id | bigint | FK `fk_user_team_member_removed` |

- Único parcial `ix_team_members_active` em `(team_id, member_id) WHERE removed_at IS NULL`.
- Índice `ix_team_members_member` em `(member_id) WHERE removed_at IS NULL`.
- Só membros **ativos** da mesma empresa da equipe. Um membro pode ter vários vínculos ativos
  (um por equipe) — FR-006.

## team_managers *(nova — gerentes)*

| Coluna | Tipo | Regras |
|---|---|---|
| team_manager_id | bigint identity | PK `team_managers_pkey` |
| team_id | bigint | FK `fk_team_team_manager` |
| member_id | bigint | FK `fk_member_team_manager` |
| assigned_at | timestamp | UTC |
| assigned_by_user_id | bigint | FK `fk_user_team_manager` |
| removed_at | timestamp | nulo enquanto ativo |
| removed_by_user_id | bigint | FK `fk_user_team_manager_removed` |

- Único parcial `ix_team_managers_active` em `(team_id, member_id) WHERE removed_at IS NULL`.
- Índice `ix_team_managers_member` em `(member_id) WHERE removed_at IS NULL`.
- Ser gerente **não** exige ser colaborador da equipe; pode ser os dois (FR-006/FR-008).
- Somente o responsável cria ou remove linhas aqui.

## invitations *(alterada)*

| Coluna | Tipo | Regras |
|---|---|---|
| team_id | bigint | **nova**; FK `fk_team_invitation`; nula = convite sem equipe (só o responsável cria) |

- Gerente: `team_id` obrigatório e deve ser equipe ativa que ele gerencia (no momento da criação).
- Aceite: se `team_id` não nulo e a equipe ativa, insere `team_members` (`added_by_user_id` =
  quem aceitou). Membro inativo reativado entra no cargo **e** na equipe do convite.

## member_positions *(sem mudança de schema)*

- Passa a aceitar autoria de gerente (`created_by_user_id`) — trilha de FR-017.
- Para vários gerentes alterando o cargo do mesmo colaborador, vale a última versão por
  `effective_from` (e, no mesmo dia, a mais recente substitui — regra atual).

## punches / punch_status_changes *(sem mudança de schema)*

- Revisão (aprovar/rejeitar) por gerente gravada como hoje em `punch_status_changes`.
- Concorrência: atualização de status condicionada a `status = Pending`; 0 linhas afetadas →
  409 "Esta marcação já foi decidida." (R-06).

## manager_positions *(removida)* · members.is_manager *(removida)*

---

## Objetos calculados (não persistidos)

| Objeto | Campos |
|---|---|
| `AccessContext` *(alterado)* | `MemberId`, `IsOwner`, `ManagedTeamIds`, `TeamIds`, `RecordsPunchesToday`; `CanSuperviseAnyone = IsOwner || ManagedTeamIds.Any()` |
| `TeamOverview` | `teamId` (nulo = "Sem equipe"), `name`, `collaborators`, `missingToday`, `pendingPunches`, `managers[]` |
| `CollaboratorStatus` | `memberId`, `name`, `position`, `recordsPunches`, `daySituation`, `pendingPunches`, `isManager` (da equipe consultada), `punchesToday` |
| `DaySituation` (enum string) | `working`, `missing`, `complete`, `dayOff`, `noPunch` (regra em research R-08) |
| `DayRecord` / `DaySummaryInfo` *(alterados)* | + `recordsPunches` |

## Invariantes e transições

- Equipe: `ativa → excluída` (irreversível; o nome volta a ficar disponível).
- Vínculo de colaborador/gerente: `ativo → removido`; reincluir cria nova linha.
- Membro desativado não tem vínculos ativos; reativação **não** restaura vínculos antigos
  (só o do convite, se houver).
- Transferência de responsabilidade: vínculos de equipe do novo e do antigo responsável não
  mudam (o responsável já enxerga tudo; o antigo mantém suas gerências).
- `pendingPunches` conta marcações `Pending` de qualquer data do colaborador (não só de hoje).
