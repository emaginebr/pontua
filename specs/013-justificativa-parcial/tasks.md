# Tasks: Justificativa parcial do dia

**Input**: Design documents from `specs/013-justificativa-parcial/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/api.md

**Tests**: incluídos (padrão do projeto: xUnit no backend, Vitest + axe no frontend).

## Format: `[ID] [P?] [Story] Description`

---

## Phase 1: Setup

Nenhuma tarefa de setup: sem dependências novas.

---

## Phase 2: Foundational (bloqueia as histórias)

- [X] T001 Adicionar `StartTime`/`EndTime` (`TimeOnly?`), `IsPartial` e `PartialMinutes` em `backend/Pontua.Domain/Models/DayJustification.cs`; `Create(...)` recebe o intervalo opcional e valida (ambos ou nenhum; fim > início) com `ValidationException` nos campos `startTime`/`endTime`
- [X] T002 Mapear colunas `start_time`/`end_time` e a check constraint `ck_day_justifications_partial_range` em `backend/Pontua.Infra/Context/PontuaContext.cs` e gerar a migration `AddPartialJustification` em `backend/Pontua.Infra/Migrations/`
- [X] T003 Campos `startTime`/`endTime` em `backend/Pontua.DTO/Justifications/DayJustificationInsertInfo.cs` e `startTime`/`endTime`/`partialMinutes` em `DayJustificationInfo.cs`; regras no `backend/Pontua.Domain/Validators/DayJustificationInsertInfoValidator.cs`; mapeamento em `backend/Pontua.Domain/Services/JustificationMapper.cs`
- [X] T004 Regra do abono parcial (research R-02) em `backend/Pontua.Domain/Services/DayEvaluator.cs`: `ExpectedMinutes`, `JustifiedMinutes`; `Missing`/`Incomplete` só zerados para dia inteiro
- [X] T005 [P] Tipos `startTime`/`endTime`/`partialMinutes` em `frontend/src/types/justification.ts` e formatação "08:00–12:00 (4 h)" em `frontend/src/utils/justification.ts`

**Checkpoint**: API aceita e devolve o intervalo; cálculo do dia correto.

---

## Phase 3: User Story 1 — Responsável justifica parte do dia (P1) 🎯 MVP

**Goal**: responsável registra parcial já aprovada; saldo reflete o abono.
**Independent Test**: dia de 8 h, 4 h marcadas, parcial 08:00–12:00 aprovada → saldo 0, sem pendência.

- [X] T006 [US1] Repassar o intervalo de `DayJustificationInsertInfo` para `DayJustification.Create` em `backend/Pontua.Domain/Services/DayJustificationService.cs` (rotas da equipe e do próprio)
- [X] T007 [P] [US1] Testes xUnit em `backend/Pontua.Tests/Domain/DayEvaluatorJustificationTests.cs`: parcial reduz previsto (mín. 0), mantém `Missing`/`Incomplete`, desconto semanal via `JustifiedMinutes`, dia inteiro inalterado; e em `DayJustificationServiceTests.cs`: validação de intervalo (400), justificativa sem intervalo segue como dia inteiro
- [X] T008 [US1] Segmento "Dia inteiro | Parte do dia" e campos de horário (`type="time"`, rótulos, erros associados, alvos 44 px) em `frontend/src/components/JustifyDayModal.tsx`, enviando `startTime`/`endTime`; textos em `frontend/src/i18n/justificativa.pt-BR.json`
- [X] T009 [US1] Exibir horário e duração na etiqueta/bloco da justificativa em `frontend/src/components/DayCard.tsx`; textos curtos em `frontend/src/i18n/pt-BR.json`
- [X] T010 [P] [US1] Testes Vitest + axe: `frontend/src/components/__tests__/JustifyDayModal.test.tsx` (envio parcial, validação fim > início no cliente, dia inteiro padrão) e `DayCard.test.tsx` (horário exibido)

**Checkpoint**: MVP entregável.

---

## Phase 4: User Story 2 — Colaborador pede justificativa parcial (P1)

**Goal**: pedido parcial aguardando aprovação, com horário visível.
**Independent Test**: colaborador pede 14:00–16:00 → "Aguardando aprovação" com horário; dia conta como pendência.

- [X] T011 [US2] Garantir o modo `request` do `JustifyDayModal` com a opção parcial em `frontend/src/pages/HistoryPage.tsx` (sem mudança de fluxo além do envio dos campos)
- [X] T012 [P] [US2] Teste xUnit de pedido parcial do colaborador → pendente; aprovado reduz previsto; recusado não reduz, em `backend/Pontua.Tests/Domain/DayJustificationServiceTests.cs`

---

## Phase 5: User Story 3 — Painel mostra o horário (P2)

**Goal**: painel exibe tipo, horário e duração do pedido parcial.
**Independent Test**: pedido parcial aguardando aparece no painel como "Justificativa médica · 08:00–12:00 (4 h)".

- [X] T013 [US3] Exibir horário e duração no item de pedido em `frontend/src/pages/ApprovalsPage.tsx`
- [X] T014 [P] [US3] Teste em `frontend/src/pages/__tests__/ApprovalsPage.test.tsx`

---

## Phase 6: Polish

- [ ] T015 `dotnet build` + `dotnet test` em `backend/`; `npx tsc -b`, `npm run lint`, `npx vitest run`, `npm run build && npm run check:pwa` em `frontend/` (precache ≤ 900 KiB)
- [ ] T016 Conferir `quickstart.md`

---

## Dependencies & Execution Order

- Phase 2 bloqueia tudo; T001 → T002, T003, T004. T005 independente (frontend).
- US1 depende de Phase 2; US2 e US3 dependem de US1 (mesmo modal e mesma exibição).
- Backend (T001–T004, T006, T007, T012) e frontend (T005, T008–T011, T013, T014) podem correr em
  paralelo contra `contracts/api.md`.

## Parallel Example

```text
dotnet-developer: T001 → T002/T003/T004 → T006 → T007, T012
react-developer:  T005 → T008 → T009 → T010 → T011 → T013 → T014
```

## Implementation Strategy

MVP = Phase 2 + US1. Depois US2 e US3 (pequenas, reaproveitam o mesmo modal e exibição).
