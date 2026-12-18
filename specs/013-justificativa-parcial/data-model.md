# Data Model: Justificativa parcial (013)

## `day_justifications` (existente, 012) — migration `AddPartialJustification`

| Coluna nova | Tipo | Regras |
|---|---|---|
| `start_time` | time null | início do intervalo justificado (horário local da empresa) |
| `end_time` | time null | fim; `> start_time` |

- Ambas nulas = dia inteiro (linhas existentes). Ambas preenchidas = parte do dia.
- Check `ck_day_justifications_partial_range`:
  `(start_time IS NULL) = (end_time IS NULL) AND (start_time IS NULL OR end_time > start_time)`.
- `DayJustification`: `StartTime`, `EndTime` (`TimeOnly?`), `IsPartial`, `PartialMinutes`;
  `Create(...)` recebe o intervalo opcional e valida.

## `DayEvaluation`
- `ExpectedMinutes` e `JustifiedMinutes` passam a considerar o abono parcial (R-02).
