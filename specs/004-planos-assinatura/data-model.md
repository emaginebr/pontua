# Data Model: Planos de assinatura

**Feature**: `004-planos-assinatura` · Base: [003 data-model.md](../003-equipes-gerentes/data-model.md)

Convenções da constituição (Princípio V): snake_case plural, PK `{entidade}_id` bigint identity,
`fk_{pai}_{filho}`, `ClientSetNull`, `timestamp without time zone` em UTC.

Migration única: **`AddSubscriptionPlans`**.

## Catálogo (código, não tabela — R-01)

`PlanCode` (enum, gravado como `smallint`): `Free = 0`, `Team = 1`, `Business = 2`, `Unlimited = 3`
(a ordem do enum é a ordem dos planos).

| Código | Nome | `maxTeams` | `maxMembers` | Mensal (centavos) | Anual (centavos) |
|---|---|---|---|---|---|
| `Free` | Grátis | 0 | 10 | 0 | 0 |
| `Team` | Equipe | 5 | 30 | 3990 | 39900 |
| `Business` | Empresa | 15 | 100 | 9990 | 95900 |
| `Unlimited` | Ilimitado | `null` (ilimitado) | `null` | 24990 | 224900 |

`BillingPeriod` (enum `smallint`): `Monthly = 1`, `Yearly = 12`. O Grátis não tem periodicidade
(`null`).

Valores em centavos (`int`) para evitar ponto flutuante; desconto anual calculado na exibição.

## Tabela nova: `company_subscriptions`

Uma linha por empresa (1:1). É também a linha travada (`FOR UPDATE`) nas checagens de limite (R-04).

| Coluna | Tipo | Regra |
|---|---|---|
| `company_subscription_id` | bigint identity PK | |
| `company_id` | bigint not null | FK `fk_company_company_subscription`; **índice único** |
| `plan` | smallint not null | `PlanCode` |
| `billing_period` | smallint null | `null` só no Grátis |
| `current_period_start` | timestamp not null | início da vigência atual |
| `current_period_end` | timestamp null | `null` no Grátis; senão início + 1 ou 12 meses (R-09) |
| `scheduled_plan` | smallint null | troca para baixo agendada (FR-017) |
| `scheduled_billing_period` | smallint null | `null` quando o destino é o Grátis |
| `scheduled_by_user_id` | bigint null | FK `fk_user_company_subscription_scheduled` |
| `scheduled_at` | timestamp null | quando foi agendada |
| `created_at` / `updated_at` | timestamp not null | |

Invariantes:

- `plan = Free` ⇔ `billing_period is null` ⇔ `current_period_end is null`.
- `scheduled_plan` não nulo ⇒ `scheduled_plan < plan` **ou** (`scheduled_plan = plan` e
  `scheduled_billing_period = Monthly` e `billing_period = Yearly`) — só reduções são agendadas.
- No máximo uma troca agendada (colunas únicas; agendar de novo substitui — FR-017b).

## Tabela nova: `plan_changes` (histórico — FR-004)

| Coluna | Tipo | Regra |
|---|---|---|
| `plan_change_id` | bigint identity PK | |
| `company_id` | bigint not null | FK `fk_company_plan_change`; índice `(company_id, created_at desc)` |
| `kind` | smallint not null | `PlanChangeKind`: `Initial`, `Upgrade`, `PeriodChange`, `DowngradeScheduled`, `DowngradeCanceled`, `DowngradeApplied`, `Renewal` |
| `from_plan` / `from_billing_period` | smallint null | estado anterior (`null` no `Initial`) |
| `to_plan` / `to_billing_period` | smallint not null / null | estado novo ou agendado |
| `amount_cents` | int not null | valor cobrado (0 quando não há cobrança) |
| `payment_result` | smallint not null | `PaymentResult`: `NotApplicable`, `Approved`, `Declined` |
| `payment_reference` | varchar(100) null | referência devolvida pelo gateway (simulado: `sim-{guid}`) |
| `changed_by_user_id` | bigint null | FK `fk_user_plan_change`; `null` em mudanças automáticas (renovação, aplicação de agendamento) |
| `created_at` | timestamp not null | |

Tentativas recusadas também são gravadas (`payment_result = Declined`, estado não muda).

## Tabela alterada: `invitations` (R-05)

| Coluna | Tipo | Regra |
|---|---|---|
| `max_uses` | int not null | 1–500; padrão 1. Status `used` quando `accepted_count >= max_uses` |

Migração dos dados: ativos → `accepted_count + 1`; revogados/expirados → `accepted_count`
(mínimo 1).

Status do convite (calculado): `revoked` > `expired` > `used` > `active`.

## Migração de dados (FR-003)

Na mesma migration, para cada empresa existente:

```sql
INSERT INTO company_subscriptions (company_id, plan, billing_period, current_period_start,
  current_period_end, created_at, updated_at)
SELECT company_id, 0, NULL, now() at time zone 'utc', NULL, now() at time zone 'utc', now() at time zone 'utc'
FROM companies;
INSERT INTO plan_changes (company_id, kind, to_plan, amount_cents, payment_result, created_at)
SELECT company_id, 0 /* Initial */, 0, 0, 0 /* NotApplicable */, now() at time zone 'utc' FROM companies;
```

`CompanyService.CreateAsync` passa a criar a assinatura Grátis (e o `Initial`) na mesma transação
da empresa.

## Objetos calculados (não persistidos)

- **`PlanUsage`**: `members`, `reservedSeats` (vagas em convites ativos), `teams` (R-06).
- **`EffectiveLimits`**: `maxTeams`, `maxMembers` = mínimo entre o plano atual e o destino
  agendado (FR-017); `null` = ilimitado.
- **`OverLimit`**: `members > maxMembers` ou `teams > maxTeams` do plano **atual** (FR-013).
- **`DowngradeGap`** (FR-018): `teamsToRemove = max(0, teams − destino.maxTeams)`,
  `membersToDeactivate = max(0, members + reservedSeats − destino.maxMembers)`,
  `seatsInInvitations = reservedSeats` (o app sugere revogar convites antes de desativar pessoas).

## Regras de checagem (Domain `PlanLimitGuard`)

Dentro da transação, após travar a assinatura e `EnsureCurrentAsync` (R-03):

| Ação | Recusa (422) quando | `codigo` |
|---|---|---|
| Criar equipe | `teams >= maxTeams` | `plan_limit_teams` |
| Gerar convite (`max_uses = n`) | `members + reservedSeats + n > maxMembers` | `plan_limit_members` |
| Reativar membro | `members + reservedSeats + 1 > maxMembers` | `plan_limit_members` |
| Aceitar convite | `members + (reservedSeats − vagas restantes deste convite) + 1 > maxMembers` | `plan_limit_members` |

O aceite desconta as vagas do próprio convite (que já estavam reservadas), então só falha quando
a empresa perdeu vaga por outro motivo (ex.: troca para baixo agendada).

---

## Adendo 2026-12-02 — limite de cargos (R-11 a R-13)

Migration nova: **`AddPositionArchiving`** (`AddSubscriptionPlans` e `AddPlanChangeEffectiveAt` já
foram aplicadas em dev e homologação).

### Catálogo — coluna nova

| Código | `maxPositions` |
|---|---|
| `Free` | 3 |
| `Team` | 10 |
| `Business` | 25 |
| `Unlimited` | `null` |

### Tabela alterada: `positions`

| Coluna | Tipo | Regra |
|---|---|---|
| `archived_at` | timestamp null | `null` = ativo |
| `archived_by_user_id` | bigint null | FK `fk_user_position_archived` (`ClientSetNull`) |

Índice parcial `ix_positions_company_active` em `(company_id) WHERE archived_at IS NULL` para a
contagem. A unicidade de nome (se existir) continua valendo também para arquivados: criar
"Atendente" com um "Atendente" arquivado é recusado com orientação para desarquivar.

Estados do cargo: **ativo** ⇄ **arquivado** (arquivar: sem membros vigentes hoje ou no futuro;
desarquivar: há vaga no limite); **excluído** (físico; só se nunca teve `member_positions`).

### Objetos calculados — alterações

- `PlanUsage.positions` = cargos com `archived_at is null`.
- `EffectiveLimits.maxPositions` = mínimo entre plano atual e destino agendado.
- `OverLimit` inclui `positions > maxPositions` do plano atual.
- `DowngradeGap.positionsToRemove = max(0, positions − destino.maxPositions)`.

### Regras de checagem — linhas novas

| Ação | Recusa (422) quando | `codigo` |
|---|---|---|
| Criar cargo | `positions >= maxPositions` | `plan_limit_positions` |
| Desarquivar cargo | `positions >= maxPositions` | `plan_limit_positions` |

Ações sobre cargo arquivado (renomear, jornada, convite, atribuir a membro): 422 "Este cargo está
arquivado." (sem `codigo`).
