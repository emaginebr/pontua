# Data Model: Feriados da empresa (014) — migration `AddCompanyHolidays`

## `regions` (nova)
| Coluna | Tipo | Regras |
|---|---|---|
| `region_id` | bigint PK | |
| `company_id` | bigint FK `companies` | |
| `name` | varchar(80) | obrigatório; único por empresa (case-insensitive) |
| `created_at` / `updated_at` | timestamp | |

## `teams` (existente)
| Coluna nova | Tipo | Regras |
|---|---|---|
| `region_id` | bigint FK `regions` null | região da equipe (mesma empresa) |

## `holidays` (nova)
| Coluna | Tipo | Regras |
|---|---|---|
| `holiday_id` | bigint PK | |
| `company_id` | bigint FK | |
| `date` | date | dia local da empresa |
| `name` | varchar(80) | obrigatório |
| `scope` | integer (enum `HolidayScope`: company, region, team) | |
| `region_id` | bigint FK null | obrigatório se scope=region |
| `team_id` | bigint FK null | obrigatório se scope=team |
| `national_key` | varchar(40) null | ex.: `christmas`, `carnival-monday` (importação) |
| `created_by_member_id`, `created_at` | | |

- Check: scope=company ⇒ region_id e team_id nulos; region ⇒ só region_id; team ⇒ só team_id.
- Únicos parciais: `(company_id, date) WHERE scope=company`; `(company_id, date, region_id) WHERE
  scope=region`; `(company_id, date, team_id) WHERE scope=team`.

## Domínio
- `ResolvedSchedule.Holiday` (`HolidayRef`: id, name, scope) — preenchido pelo resolver (R-01).
- `DayEvaluation`/`DayRecord.holiday` (nome e escopo) para exibição.
