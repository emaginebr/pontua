# Contrato: Justificativa parcial (013)

Extensão aditiva das rotas da 012 (`specs/012-justificativa-falta/contracts/api.md`); nada muda para
quem não envia os campos novos.

## Request — `POST .../justifications/me` e `POST .../members/{memberId}/justifications`
```json
{ "date": "2026-12-15", "type": "medical", "note": "consulta", "startTime": "08:00", "endTime": "12:00" }
```
- `startTime`/`endTime`: opcionais, `"HH:mm"`. Ambos ausentes/nulos = dia inteiro.
- 400 (`ErrorResult`, campo `startTime`/`endTime`): só um informado; `endTime <= startTime`.

## Response — `DayJustificationInfo` (em `DayRecord.justification`, `PendingPanelMember.justification` e nas respostas das rotas)
Campos novos:
```json
{ "startTime": "08:00", "endTime": "12:00", "partialMinutes": 240 }
```
- Dia inteiro: `startTime` e `endTime` nulos, `partialMinutes` nulo.

## Efeito em `DayRecord` (aprovada)
- Parcial: `expectedMinutes` reduzido pelo abono (mín. 0); `issue` continua `missing`/`incomplete`
  quando for o caso.
- Dia inteiro: igual à 012.
