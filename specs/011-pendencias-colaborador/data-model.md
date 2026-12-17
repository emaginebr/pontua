# Data Model: 011-pendencias-colaborador

Sem tabelas, colunas ou migrations novas. Tudo é derivado da avaliação de dia existente.

## DayIssue (valor derivado, domínio)

| Campo | Tipo | Regra |
|---|---|---|
| motivo | `"pending" \| "incomplete" \| "missing" \| null` | `DayIssues.Classify(day, today)` (research R-02), prioridade pending > incomplete > missing |

Entradas: `DayEvaluation` (`Date`, `HasPending`, `Incomplete`, `Missing`, `CountsExpected`) e `today` no
fuso da empresa.

Transições (recalculadas a cada leitura, nada persistido):
- marcação pendente aprovada → dia pode passar de `pending` para `null` (par) ou `incomplete` (ímpar);
- marcação pendente rejeitada → `pending` vira `incomplete`, `missing` ou `null`;
- dia vira passado (meia-noite no fuso da empresa) → pode ganhar `incomplete`/`missing`.

## Janela de pendências

`[hoje − 30, hoje − 1]` no fuso da empresa (R-04). Usada pelo aviso do colaborador e por
`CollaboratorStatus.pendingDays`.

## DTOs alterados

- `DayRecord` + `issue: string | null`.
- `DayFilters` + `ISSUES = "issues"`.
- `PanelQuery` + `TYPE_INCOMPLETE = "incomplete"`; `PendingPanelMember.situation` aceita `incomplete`.
- `CollaboratorStatus` + `pendingDays: int`.
