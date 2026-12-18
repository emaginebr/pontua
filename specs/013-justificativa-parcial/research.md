# Research: Justificativa parcial (013)

## R-01 Modelo: estender `DayJustification` (sem entidade nova)
- **Decision**: duas colunas novas `start_time`/`end_time` (`time`, nulas) em `day_justifications`.
  Ambas nulas = dia inteiro (todas as linhas existentes, FR-008); ambas preenchidas = parcial.
  Check constraint: `(start_time IS NULL) = (end_time IS NULL) AND (start_time IS NULL OR end_time > start_time)`.
- **Rationale**: aprovação, permissões, limite de uma ativa por dia (índice único parcial da 012) e
  painel valem sem mudança (FR-005). Migration aditiva, sem backfill.
- **Alternatives**: tabela de intervalos (vários por dia) — fora do escopo (Assumptions); coluna de
  minutos — perde o horário que a spec pede mostrar.

## R-02 Efeito no `DayEvaluator`
- **Decision**: `abated = parcial ? min(duração, previsto) : previsto`. Aprovada:
  `ExpectedMinutes = previsto − abated`, `JustifiedMinutes = abated`. `Missing`/`Incomplete` só são
  zerados para dia inteiro (FR-004). Pendente: `HasPending` como na 012.
- **Rationale**: `JustifiedMinutes` já alimenta o desconto da carga semanal
  (`WorkHoursCalculator`, linha ~82), então FR-007 sai de graça.

## R-03 Contrato e formato do horário
- **Decision**: `startTime`/`endTime` como `TimeOnly?` serializados `"HH:mm"` (mesmo tipo de
  `expectedTime` em `DayRecord`). Horário local da empresa, como `date`.
- **Validação**: ambos ou nenhum; `endTime > startTime` (sem cruzar meia-noite) → 400 com campo.

## R-04 UI
- **Decision**: segmento "Dia inteiro | Parte do dia" no `JustifyDayModal` existente (lazy, fora do
  precache), com dois campos `type="time"`. Exibição "08:00–12:00 (4 h)" via utilitário em
  `utils/justification.ts` (já no precache, 012). Sem passar pelo `ux-designer`: não há tela nova,
  só dois campos no modal e um texto na etiqueta, dentro dos padrões da §22.
- **Precache**: folga ~5 KiB; o grosso fica no modal lazy. Verificar `check:pwa`.
