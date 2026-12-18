# Data Model: Justificativa de falta (012)

## Tabela `day_justifications` (nova, migration `AddDayJustifications`)

| Coluna | Tipo | Regras |
|---|---|---|
| `day_justification_id` | bigint PK identity | |
| `company_id` | bigint FK `companies` | |
| `member_id` | bigint FK `members` | colaborador justificado |
| `work_date` | date | dia local da empresa |
| `type` | integer | enum `JustificationType` (`dayOff` \| `holiday` \| `medical` na API) |
| `note` | varchar(500) null | observação opcional (trim; vazio → null) |
| `status` | integer | enum `JustificationStatus` (`pending` \| `approved` \| `rejected` \| `cancelled` na API) |
| `created_by_member_id` | bigint FK `members` | quem registrou |
| `created_at` | timestamp (UTC sem tz) | |
| `reviewed_by_member_id` | bigint FK `members` null | quem aprovou/recusou/removeu |
| `reviewed_at` | timestamp null | |
| `review_note` | varchar(500) null | observação da decisão |

Índices: único parcial `(member_id, work_date) WHERE status IN (1, 2)` (pending, approved — enums
gravados como inteiro, padrão do projeto);
`(company_id, work_date)`.

## Estados

```text
(responsável registra) ─────────────► approved ──(responsável remove)──► cancelled
(colaborador pede) ─► pending ─approve─► approved
                        │  └─reject──► rejected
                        └─(colaborador cancela)─► cancelled
```

## Validações

- Data dentro do vínculo ativo do membro (`MemberActivity`) e dia de trabalho da jornada resolvida
  (`IsWorkDay` com `RecordsPunches`); senão 400.
- Já existe justificativa `pending`/`approved` no dia → 409.
- Cancelar: só o autor, só `pending`. Remover: só quem supervisiona o membro, `approved` (ou `pending`).
- Aprovar/recusar: só `pending`, só quem supervisiona (regra de `ApprovalService.ReviewAsync`).

## Efeito em `DayEvaluation` (R-01)

- `Justification` (nova, ativa do dia ou null).
- Aprovada: `ExpectedMinutes = 0`, `Missing = false`, `Incomplete = false`.
- Aguardando: `HasPending = true`.
