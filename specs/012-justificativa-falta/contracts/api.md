# API Contract: Justificativa de falta (012)

Base: `/api/companies/{companyId}`. JSON camelCase. Erros no formato existente (`ErrorResult`).

## 1. `DayJustificationInfo` (resposta)

```json
{
  "justificationId": 42,
  "memberId": 7,
  "date": "2026-12-15",
  "type": "medical",            // dayOff | holiday | medical
  "status": "pending",          // pending | approved | rejected | cancelled
  "note": "Consulta",           // ou null
  "createdBy": { "memberId": 7, "name": "Ana" },
  "createdAt": "2026-12-16T12:00:00Z",
  "reviewedBy": null,           // { memberId, name } quando decidida/removida
  "reviewedAt": null,
  "reviewNote": null
}
```

## 2. Registrar

- `POST justifications/me` — o próprio membro. Body `{ "date": "2026-12-15", "type": "medical", "note": "..." }`.
  Nasce `pending` (ou `approved` se for o dono — R-04). 201 + `DayJustificationInfo`.
- `POST members/{memberId}/justifications` — responsável. Mesmo body. Nasce `approved`. 403 se não
  supervisiona o membro (ou se é ele mesmo sem ser dono).
- 400: tipo inválido, nota > 500, data fora do vínculo, dia que não é de trabalho.
- 409: já existe justificativa `pending`/`approved` para o membro no dia.

## 3. Decidir, cancelar, remover

- `POST justifications/{id}/approve` e `POST justifications/{id}/reject` — body opcional
  `ReviewInsertInfo` (o mesmo das marcações, `{ "note": "..." }`). Só `pending`; 409 se já decidida;
  403 sem permissão. 200 + `DayJustificationInfo`.
- `DELETE justifications/{id}` — autor cancela o próprio `pending`; responsável remove `pending` ou
  `approved` de quem supervisiona. Vira `cancelled`. 200 + `DayJustificationInfo`.

## 4. Leituras existentes (campos novos)

- `DayRecord.justification: DayJustificationInfo | null` em `GET punches/me` e
  `GET members/{memberId}/punches`: a ativa (`pending`/`approved`) ou, sem ativa, a última `rejected`.
- Dia com justificativa aprovada: `expectedMinutes = 0`, `issue` não é `missing`/`incomplete` (pode ser
  `pending` se houver marcação pendente). Dia com pedido aguardando: `hasPending = true`,
  `issue = "pending"`; `filter=pending` e `filter=issues` o incluem.
- `GET approvals` (painel): `PendingPanelMember.justification: DayJustificationInfo | null`, preenchido
  quando há pedido aguardando no dia (situação `pending`).
- `GET summary/me` e resumos: totais já refletem o previsto zerado.
