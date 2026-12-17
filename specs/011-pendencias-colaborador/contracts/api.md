# API Contract: 011-pendencias-colaborador

Todas as rotas já existem; mudanças são aditivas (campos e valores novos). JSON camelCase.

## 1. Dias do colaborador

`GET /api/companies/{companyId}/punches/me` e `GET /api/companies/{companyId}/members/{memberId}/punches`

Query `filter`: `all` (padrão) | `pending` (dias com marcação aguardando aprovação, inalterado) | `manual` |
**`issues`** (novo: dias com `issue != null`). Valor inválido → 400 como hoje.

Cada item de `DayRecord` ganha:

```json
{ "date": "2026-12-10", "...": "...", "issue": "incomplete" }
```

`issue`: `"pending" | "incomplete" | "missing" | null` — regra única (research R-02):
1. `pending` se o dia tem marcação aguardando aprovação (inclusive hoje);
2. `incomplete` se o dia é anterior a hoje, o membro estava ativo e há número ímpar de marcações
   válidas/aprovadas;
3. `missing` se o dia é anterior a hoje, é dia de trabalho, o membro estava ativo e não há marcação
   válida, aprovada ou pendente.

Uso pelo aviso do colaborador: `GET punches/me?filter=issues&start={hoje-30}&end={hoje-1}` → quantidade
de itens = "N dias com pendência".

## 2. Painel de pendências

`GET /api/companies/{companyId}/approvals`

Query `type`: `all` (padrão) | `missing` | `pending` | **`incomplete`** (novo). Inválido → 400.

`PendingPanelMember.situation` = `DayIssues.Classify(...)` do dia: `"pending" | "incomplete" | "missing"`.
Cada membro aparece no máximo uma vez por dia. Hoje só aparece como `pending`. Acesso inalterado
(dono: todos; gerente: colaboradores atuais das equipes que gerencia, sem a si mesmo).

## 3. Visão de equipes

Respostas que trazem `CollaboratorStatus` (visão de equipes) ganham:

```json
{ "memberId": 12, "...": "...", "pendingPunches": 0, "pendingDays": 2 }
```

`pendingDays`: dias com `issue != null` em `[hoje-30, hoje-1]` (fuso da empresa). Demais campos inalterados
(`daySituation` continua sendo a situação de hoje; `pendingPunches` continua contando marcações pendentes).

## 4. Frontend (rotas e tipos)

- `PunchDayFilter` = `"all" | "pending" | "manual" | "issues"`; `DayRecord.issue?: DayIssue | null`;
  `DayIssue = "pending" | "incomplete" | "missing"`.
- `PanelType` ganha `"incomplete"`; `CollaboratorStatus.pendingDays: number`.
- Aviso: `paths.history({ filter: "issues", start, end })`.
- Indicação na visão de equipes: `paths.collaboratorPunches(teamId, memberId, { filter: "issues", start, end })`
  (ou a forma de query que a página já aceita).
- Rótulos pt-BR: "N dia(s) com pendência", "Com pendência", "Aguardando aprovação", "Incompleto",
  "Sem marcação".
