# Tasks: Aviso de dias com pendência e pendências visíveis ao responsável

**Input**: `specs/011-pendencias-colaborador/` (plan.md, spec.md, research.md, data-model.md, contracts/api.md)
**Tests**: incluídos (constituição exige testes de backend e frontend; quickstart.md define os cenários).
**Agentes**: tarefas `backend/` → `dotnet-developer`; tarefas `frontend/` → `react-developer` (Princípio VIII).

## Phase 1: Setup

Nada a configurar: sem pacotes, migrations ou variáveis novas.

## Phase 2: Foundational (regra única — bloqueia todas as histórias)

- [X] T001 Criar `backend/Pontua.DTO/Punches/DayIssues.cs` com as constantes `PENDING = "pending"`, `INCOMPLETE = "incomplete"`, `MISSING = "missing"` e `VALUES` (contracts/api.md §1)
- [X] T002 Criar `backend/Pontua.Domain/Services/DayIssueClassifier.cs` com `public static string? Classify(DayEvaluation day, DateOnly today)`: `pending` se `day.HasPending`; senão `incomplete` se `day.Date < today && day.CountsExpected && day.Incomplete`; senão `missing` se `day.Date < today && day.Missing`; senão `null` (research R-02). Incluir `public static DateRange Window(DateOnly today)` = `[today-30, today-1]` (R-04)
- [X] T003 [P] Testes de `Classify` e `Window` em `backend/Pontua.Tests/Domain/Services/DayIssueClassifierTests.cs`: prioridade pending > incomplete > missing; hoje nunca incompleto/sem marcação; hoje pendente = pending; dia sem vínculo ativo (`CountsExpected=false`) não é incompleto; dia não útil não é missing
- [X] T004 [P] Frontend: em `frontend/src/types/punch.ts` adicionar `DayIssue = "pending" | "incomplete" | "missing"`, `issue?: DayIssue | null` em `DayRecord` e `"issues"` em `PunchDayFilter`
- [X] T005 [P] Frontend: utilitário da janela `pendingWindow(today)` → `{ start: today-30, end: today-1 }` (datas `YYYY-MM-DD` locais, mesmo utilitário de datas do histórico) em `frontend/src/utils/pendingWindow.ts` + teste em `frontend/src/utils/__tests__/pendingWindow.test.ts`

**Checkpoint**: regra e tipos prontos.

## Phase 3: User Story 1 — Aviso ao colaborador (P1) 🎯 MVP

**Goal**: primeira tela mostra "N dias com pendência"; toque abre o histórico filtrado.
**Independent Test**: quickstart.md passos 1, 2 e 5.

### Backend
- [X] T006 [US1] Em `backend/Pontua.DTO/Punches/DayRecord.cs` adicionar `[JsonPropertyName("issue")] public string? Issue`; em `backend/Pontua.DTO/Punches/DayFilters.cs` adicionar `ISSUES = "issues"` a `VALUES` e atualizar o XML doc
- [X] T007 [US1] Em `backend/Pontua.Domain/Services/PunchService.cs` `BuildDaysAsync`: filtro `DayFilters.ISSUES => days.Where(d => DayIssueClassifier.Classify(d, today) != null)` e preencher `Issue` no mapeamento para `DayRecord` (onde o `DayRecord` é montado, ex. `PunchMapper`) com `Classify(d, today)`
- [X] T008 [P] [US1] Testes em `backend/Pontua.Tests` (testes existentes de `PunchService`): `filter=issues` devolve só dias com pendência; `issue` preenchido por dia; `filter=pending` inalterado; valor inválido continua 400

### Frontend
- [X] T009 [US1] `frontend/src/Services/punchService.ts`: aceitar `filter: "issues"` em `listMine`/`listMember` (sem mudar a assinatura além do tipo)
- [X] T010 [US1] Criar `frontend/src/components/PendingDaysNotice.tsx`: busca `punches/me?filter=issues` na janela de T005 (pelo contexto/serviço existente, respeitando o cache offline: sem dado → não renderiza), mostra `Notice` de aviso "{{count}} dia(s) com pendência" com link (alvo ≥ 44 px) para `paths.history({ filter: "issues", start, end })`; não renderiza com 0
- [X] T011 [US1] Inserir `PendingDaysNotice` no topo da primeira tela do colaborador em `frontend/src/components/ClockTabContent.tsx` (coluna "registrar", junto aos avisos existentes); recarregar após registrar/sincronizar marcações quando o contexto já fizer refresh
- [X] T012 [US1] Histórico (`frontend/src/pages/HistoryPage.tsx` ou componente de filtros dele): opção "Com pendência" = `issues`; opção antiga `pending` rotulada "Aguardando aprovação"; ler `filter/start/end` da URL vindos do aviso
- [X] T013 [US1] `frontend/src/components/DayCard.tsx` + `frontend/src/utils/dayRows.ts`: etiquetas "Sem marcação"/"Incompleto"/"Aguardando aprovação" a partir de `day.issue` (remover recálculo `isMissingDay`/`incomplete` local onde só servia para isso; manter fallback se `issue` ausente em cache antigo)
- [X] T014 [US1] i18n em `frontend/src/i18n/pt-BR.json`: `pendingDays_one`/`_other` ("{{count}} dia com pendência"/"{{count}} dias com pendência"), rótulos de filtro e de motivo
- [X] T015 [P] [US1] Testes: `frontend/src/components/__tests__/PendingDaysNotice.test.tsx` (0 → nada; 1 → singular; 3 → plural; link com filtro e janela; axe) e ajuste dos testes de `DayCard`/histórico

**Checkpoint**: MVP — colaborador vê e navega pelas pendências.

## Phase 4: User Story 2 — Responsável vê dias incompletos no painel (P1)

**Goal**: painel lista `incomplete`; contagem igual à do colaborador.
**Independent Test**: quickstart.md passo 3.

- [X] T016 [US2] `backend/Pontua.DTO/Approvals/PanelQuery.cs`: `TYPE_INCOMPLETE = "incomplete"` (doc atualizada); validação de `type` em `ApprovalService.ParseType` aceita o novo valor; doc de `PendingPanelMember.Situation` e `PendingPanelDay`
- [X] T017 [US2] `backend/Pontua.Domain/Services/ApprovalService.cs` `GetPanelAsync`: `situation = DayIssueClassifier.Classify(evaluation, today)` (substitui o ternário pending/missing); manter filtros de acesso, equipe e cargo
- [X] T018 [P] [US2] Testes do painel em `backend/Pontua.Tests` (testes existentes de `ApprovalService`): dia ímpar sem pendente aparece como `incomplete`; `type=incomplete` filtra; dia pendente e ímpar aparece uma vez como `pending`; hoje sem marcação não aparece; hoje com pendente aparece; gerente continua restrito
- [X] T019 [US2] Frontend: tipos do painel (`frontend/src/types/` do approval) com `"incomplete"`; `frontend/src/pages/ApprovalsPage.tsx` mostra o filtro "Incompleto" e a etiqueta "Incompleto" com as marcações do dia; i18n
- [X] T020 [P] [US2] Testes em `frontend/src/pages/__tests__/ApprovalsPage.test.tsx`: filtro e etiqueta de incompleto; axe

## Phase 5: User Story 3 — Indicação na visão de equipes (P2)

**Goal**: `pendingDays` por colaborador e filtro "Com pendência".
**Independent Test**: quickstart.md passo 4.

- [X] T021 [US3] `backend/Pontua.DTO/Teams/CollaboratorStatus.cs`: `[JsonPropertyName("pendingDays")] public int PendingDays`
- [X] T022 [US3] `backend/Pontua.Domain/Services/TeamOverviewService.cs`: carregar marcações e jornadas da janela `DayIssueClassifier.Window(today)` em lote para os membros (como `ApprovalService`), avaliar cada dia ativo (`MemberActivity.IsActiveOn`) com `DayEvaluator.Evaluate` e contar `Classify != null`; preencher `PendingDays` em `ToStatuses`
- [X] T023 [P] [US3] Testes em `backend/Pontua.Tests` (testes de `TeamOverviewService`): `pendingDays` igual à quantidade do `filter=issues` para o mesmo membro e janela
- [X] T024 [US3] Frontend: `CollaboratorStatus.pendingDays` no tipo; `frontend/src/components/TeamsView.tsx` filtro "Com pendência" = `pendingDays > 0 || pendingPunches > 0`; linha do colaborador (`CollaboratorRow`) mostra "N dias com pendência" com link para `paths.collaboratorPunches(teamId, memberId)` + `?filter=issues&start&end`; `CollaboratorPunchesPage` lê esses parâmetros
- [X] T025 [P] [US3] Testes em `frontend/src/components/__tests__/TeamsView.test.tsx` (e da página do colaborador): indicação, filtro, link; axe

## Phase 6: Polish

- [X] T026 Rodar `dotnet build` e `dotnet test` em `backend/`; `npm run lint`, `npx tsc -b`, `npx vitest run` em `frontend/`
- [X] T027 Conferir quickstart.md e atualizar docs de API se existirem para `punches`, `approvals` e equipes (`docs/` via `analyst` somente se já houver documentação desses endpoints)

## Dependencies & Execution Order

- Phase 2 bloqueia tudo. T001 → T002 → T003. T004/T005 paralelos ao backend.
- US1 backend (T006–T008) antes do frontend que consome `issue`/`issues` (T009–T015).
- US2 e US3 dependem só da Phase 2; podem rodar depois de US1 ou em paralelo no backend (arquivos distintos).
- Por agente: `dotnet-developer` faz T001–T003, T006–T008, T016–T018, T021–T023; `react-developer` faz T004–T005, T009–T015, T019–T020, T024–T025 depois do backend (contrato fixo em contracts/api.md).

## Parallel Example

```text
dotnet-developer: T001→T002→T003, T006→T007→T008, T016→T017→T018, T021→T022→T023
react-developer (com o contrato): T004, T005, T009→T015, T019→T020, T024→T025
```

## Implementation Strategy

MVP = Phase 2 + US1. Em seguida US2 (corrige o defeito do responsável) e US3. Validar com quickstart.md.
