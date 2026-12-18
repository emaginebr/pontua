# Tasks: Justificativa de falta (012)

**Input**: `specs/012-justificativa-falta/` (plan.md, spec.md, research.md, data-model.md, contracts/api.md)
**Tests**: incluídos (constituição exige testes de backend e frontend).
**Agentes**: backend → `dotnet-developer`; design → `ux-designer`; frontend → `react-developer`.

## Phase 1: Setup

- [X] T001 [P] Especificação visual: modal "Justificar dia" (tipo em 3 opções com rótulo e descrição, observação opcional até 500, salvar/cancelar), etiquetas do dia (tipo + Aprovada/Aguardando aprovação/Recusado), ações cancelar/remover, cartão de pedido no painel (aprovar/recusar) — em `docs/design/components.md` (§ nova) e mockup `docs/design/screens/justify-012.html` (ux-designer)

## Phase 2: Foundational (bloqueia todas as histórias)

- [X] T002 Enums `JustificationType` (`DayOff`, `Holiday`, `Medical`) e `JustificationStatus` (`Pending`, `Approved`, `Rejected`, `Cancelled`) em `backend/Pontua.Domain/Enums/`
- [X] T003 Entidade `DayJustification` com fábricas e transições (`Approve`, `Reject`, `Cancel`) validando estado em `backend/Pontua.Domain/Models/DayJustification.cs`
- [X] T004 Mapeamento EF (snake_case, índice único parcial `(member_id, work_date) WHERE status IN ('pending','approved')`, índice `(company_id, work_date)`) em `backend/Pontua.Infra/Context/PontuaContext.cs` e migration `AddDayJustifications` em `backend/Pontua.Infra/Migrations/`
- [X] T005 `IDayJustificationRepository` (`ListActiveAsync(companyId, start, end, memberIds)`, `ListLatestRejectedAsync(...)`, `GetByIdAsync`, `Add`, salvar) em `backend/Pontua.Infra.Interfaces/Repository/` e `backend/Pontua.Infra/Repository/DayJustificationRepository.cs`; registrar na DI em `backend/Pontua.Application/`
- [X] T006 DTOs `DayJustificationInfo`, `DayJustificationInsertInfo`, `MemberRef` (se não existir equivalente) em `backend/Pontua.DTO/Justifications/` e validator `DayJustificationInsertInfoValidator` em `backend/Pontua.Domain/Validators/`
- [X] T007 `DayEvaluation.Justification` + efeito no `DayEvaluator.Evaluate` (aprovada: previsto 0, sem missing/incomplete; aguardando: `HasPending`) em `backend/Pontua.Domain/Models/DayEvaluation.cs` e `backend/Pontua.Domain/Services/DayEvaluator.cs`
- [X] T008 Carregar justificativas em lote em todos os chamadores do `DayEvaluator` (`MemberDays`, `PunchService`, `ApprovalService`, `TeamOverviewService`, `SummaryService`) em `backend/Pontua.Domain/Services/`
- [X] T009 [P] Testes do efeito no dia (aprovada zera previsto e tira missing/incomplete; aguardando vira pending; `DayIssueClassifier` coerente; resumo com saldo sem desconto) em `backend/Pontua.Tests/Domain/DayEvaluatorJustificationTests.cs`
- [X] T010 `DayRecord.justification` (ativa ou última recusada) em `backend/Pontua.DTO/Punches/DayRecord.cs` e `backend/Pontua.Domain/Services/PunchMapper.cs`
- [X] T011 [P] Tipos e serviço do frontend (`DayJustification`, `JustificationType`, `JustificationStatus`, `DayRecord.justification`, `PendingPanelMember.justification`; `justificationService` com criar/aprovar/recusar/remover) em `frontend/src/types/justification.ts`, `frontend/src/types/punch.ts`, `frontend/src/types/approval.ts`, `frontend/src/Services/justificationService.ts`

## Phase 3: User Story 1 — Responsável justifica (P1) 🎯 MVP

**Independent Test**: responsável justifica um dia sem marcação de um colaborador; o dia fica aprovado, previsto 0 e some das pendências.

- [X] T012 [US1] `DayJustificationService.CreateForMemberAsync` (permissão de supervisão, validações de vínculo e dia de trabalho, 409 em duplicidade, nasce `approved`) e `RemoveAsync` em `backend/Pontua.Domain/Services/DayJustificationService.cs`
- [X] T013 [US1] `POST members/{memberId}/justifications` e `DELETE justifications/{id}` em `backend/Pontua.API/Controllers/JustificationsController.cs`
- [X] T014 [P] [US1] Testes: aprovado na criação, 403 gerente de outra equipe e gerente para si, 400 dia não útil/fora do vínculo, 409 duplicado, remoção volta a falta, `pendingDays` cai — em `backend/Pontua.Tests/Domain/DayJustificationServiceTests.cs`
- [X] T015 [US1] Modal `JustifyDayModal` (fora do precache, via `lazyModals`) conforme T001 em `frontend/src/components/JustifyDayModal.tsx` e `frontend/src/components/lazyModals.ts`
- [X] T016 [US1] `DayCard`: ação "Justificar" em dia de trabalho sem justificativa ativa, etiqueta de tipo/situação, ação "Remover" para o responsável; uso em `CollaboratorPunchesPage` em `frontend/src/components/DayCard.tsx`, `frontend/src/utils/dayRows.ts`, `frontend/src/pages/CollaboratorPunchesPage.tsx`
- [X] T017 [P] [US1] Testes vitest + axe do modal e do fluxo do responsável em `frontend/src/components/__tests__/JustifyDayModal.test.tsx` e `frontend/src/pages/__tests__/CollaboratorPunchesPage.test.tsx`

## Phase 4: User Story 2 — Colaborador pede (P1)

**Independent Test**: colaborador pede justificativa; fica "Aguardando aprovação"; pode cancelar.

- [X] T018 [US2] `CreateForSelfAsync` (nasce `pending`, ou `approved` para o dono) e cancelamento pelo autor em `backend/Pontua.Domain/Services/DayJustificationService.cs`
- [X] T019 [US2] `POST justifications/me` em `backend/Pontua.API/Controllers/JustificationsController.cs`
- [X] T020 [P] [US2] Testes: pending na criação, dono aprovado, cancelar só o próprio pendente, recusado permite novo pedido em `backend/Pontua.Tests/Domain/DayJustificationServiceTests.cs`
- [X] T021 [US2] Histórico do colaborador: ação "Justificar"/"Cancelar pedido" e situação no `DayCard` em `frontend/src/pages/HistoryPage.tsx`; recarregar aviso de pendências (`PunchContext`) após ação
- [X] T022 [P] [US2] Testes vitest do fluxo do colaborador em `frontend/src/pages/__tests__/HistoryPage.test.tsx`

## Phase 5: User Story 3 — Responsável decide (P1)

**Independent Test**: pedido aparece no painel com tipo e observação; aprovar justifica o dia; recusar volta a falta e o colaborador vê "Recusado".

- [X] T023 [US3] `ApproveAsync`/`RejectAsync` de justificativa (mesma permissão de `ApprovalService.ReviewAsync`, 409 se já decidida) em `backend/Pontua.Domain/Services/DayJustificationService.cs`
- [X] T024 [US3] `POST justifications/{id}/approve|reject` em `backend/Pontua.API/Controllers/JustificationsController.cs`
- [X] T025 [US3] `PendingPanelMember.justification` preenchido no painel em `backend/Pontua.DTO/Approvals/PendingPanelMember.cs` e `backend/Pontua.Domain/Services/ApprovalService.cs`
- [X] T026 [P] [US3] Testes: painel com pedido, aprovar/recusar, 409 decidida, 403 sem permissão em `backend/Pontua.Tests/Domain/DayJustificationServiceTests.cs` e `backend/Pontua.Tests/Domain/ApprovalServiceTests.cs`
- [X] T027 [US3] Painel: cartão do pedido com aprovar/recusar e contador do menu somando pedidos em `frontend/src/pages/ApprovalsPage.tsx` e `frontend/src/Contexts/ApprovalContext.tsx`
- [X] T028 [P] [US3] Testes vitest + axe do painel em `frontend/src/pages/__tests__/ApprovalsPage.test.tsx`

## Phase 6: Polish

- [X] T029 i18n pt-BR (tipos, situações, ações, erros 400/403/409) em `frontend/src/i18n/pt-BR.json`
- [X] T030 `dotnet build` + `dotnet test` em `backend/`; `npx tsc -b`, `npm run lint`, `npx vitest run`, `npm run build && npm run check:pwa` em `frontend/`
- [X] T031 Conferir `quickstart.md`

## Dependencies

- Phase 2 bloqueia tudo. T001 bloqueia T015, T016, T021, T027 (frontend depois do design).
- US1, US2 e US3 compartilham `DayJustificationService`/controller (sequenciais no backend); no frontend, US2 e US3 dependem do modal de US1 (T015).
- Paralelo: design (T001) ‖ backend (T002–T010, T012–T014, T018–T020, T023–T026); T011 ‖ backend.

## Implementation Strategy

MVP = Phase 2 + US1 (responsável justifica). Depois US2 + US3 juntas (pedido só faz sentido com decisão).
