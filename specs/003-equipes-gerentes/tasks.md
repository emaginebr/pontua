# Tasks: Equipes, gerentes de equipe e cargos sem ponto

**Input**: Design documents from `/specs/003-equipes-gerentes/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/api.md, contracts/ui-routes.md, quickstart.md

**Tests**: incluídos. O plano define testes xUnit no backend (escopo do gerente, SC-003; cargo
sem ponto, SC-004) e Vitest + vitest-axe no frontend (Princípio IX).

**Agentes (Princípio VIII)** — cada tarefa indica o executor:
- 🎨 `ux-designer`: só `docs/design/` (nunca `.tsx`).
- 🟣 `dotnet-developer`: todo `backend/` (skills `dotnet-architecture`, `dotnet-fluent-validation`, `dotnet-test`).
- ⚛️ `react-developer`: todo `frontend/` (skills `react-architecture`, `react-modal`, `react-alert`).

## Format: `[ID] [P?] [Story] Description`

- **[P]**: pode rodar em paralelo (arquivos diferentes, sem dependência pendente)
- **[Story]**: história da spec (US1…US6)

## Path Conventions

- Backend: `backend/Pontua.{DTO,Infra.Interfaces,Domain,Infra,Application,API,Tests}/…`
- Frontend: `frontend/src/{types,Services,Contexts,hooks,components,pages,i18n}/…`; testes em
  `__tests__/` ao lado do código; textos só em `frontend/src/i18n/pt-BR.json`.
- Design: `docs/design/` (mockups HTML em `docs/design/screens/` usando `mockup.css`/`tokens.css`).
- Contrato da API: `specs/003-equipes-gerentes/contracts/api.md` (fonte da verdade para DTOs e rotas).

---

## Phase 1: Setup — Design 🎨 `ux-designer` (bloqueia as telas; roda em paralelo com o backend)

- [X] T001 🎨 Especificar em `docs/design/components.md` (nova seção "Equipes — feature 003") os componentes de `contracts/ui-routes.md` › Componentes novos: `HomeTabs` (tablist, estado ativo, foco, teclado), `TeamCard` (nome + colaboradores, sem marcação hoje, pendências), `CollaboratorRow`, `DaySituationBadge` (working/missing/complete/dayOff/noPunch com rótulo + ícone lucide, contraste AA), `MemberPickerModal` (busca, seleção múltipla, equipes atuais do candidato), `NoPunchNotice`, aviso de migração dispensável e interruptor "Não registra ponto" — todos com estados padrão/foco/pressionado/desabilitado/carregando/vazio/erro
- [X] T002 [P] 🎨 Criar `docs/design/screens/home.html` com as 4 variantes da tela principal de `contracts/ui-routes.md` (só ponto; abas "Meu ponto"/"Equipes"; só equipes; aviso de cargo sem ponto) e a aba "Equipes" em 3 estados (lista de equipes com "Sem equipe" para o responsável; resumo direto de uma equipe; aviso de migração), em 360 px e 1280 px (depende de T001)
- [X] T003 [P] 🎨 Criar `docs/design/screens/collaborator-punches.html` (pontos do colaborador: cabeçalho com nome/cargo, totais, `PeriodFilter`, filtro Todas/Pendentes/Manuais, dias com aprovar/rejeitar inline, estado "Não registra ponto") em 360 px e 1280 px (depende de T001)
- [X] T004 [P] 🎨 Criar `docs/design/screens/teams.html` com `/empresa/equipes` (lista, criar/renomear/excluir) e `/empresa/equipes/:teamId` (colaboradores com incluir/remover/trocar cargo, gerentes com designar/remover, convites da equipe, `MemberPickerModal` aberto) em 360 px e 1280 px (depende de T001)
- [X] T005 [P] 🎨 Atualizar `docs/design/screens/position-editor.html` com o interruptor "Não registra ponto" (editor de jornada oculto quando ligado, campo de data de vigência) e `docs/design/screens/members.html` sem o modal de gestor e com as equipes do membro (depende de T001)
- [X] T006 🎨 Atualizar `docs/design/screens/index.html` com links para as telas novas e registrar a revisão de contraste das cores novas (selos de situação) em `docs/design/REVIEW.md` (depende de T002–T005)

---

## Phase 2: Foundational (bloqueia todas as histórias)

**Purpose**: schema, entidades, migration, troca do gestor por cargo pelo modelo de equipes na
política de acesso e no `myAccess`, e o mínimo do frontend para continuar compilando.

### 2a. Backend 🟣 `dotnet-developer`

- [X] T007 [P] 🟣 Criar as entidades `Team`, `TeamMember` e `TeamManager` em `backend/Pontua.Domain/Models/` com os campos de `data-model.md` (vínculos com `RemovedAt`/`RemovedByUserId`, equipe com `DeletedAt`/`DeletedByUserId`) e métodos `Remove(userId, now)`/`Delete(userId, now)`
- [X] T008 [P] 🟣 Alterar modelos existentes: `Schedule.RecordsPunches` (padrão `true`) em `backend/Pontua.Domain/Models/Schedule.cs`; `Company.TeamsMigrationNotice` em `Company.cs`; `Invitation.TeamId` (nullable) em `Invitation.cs`; remover `Member.IsManager` de `Member.cs`; apagar `backend/Pontua.Domain/Models/ManagerPosition.cs`
- [X] T009 🟣 Configurar em `backend/Pontua.Infra/Context/PontuaContext.cs` (Fluent API, `ClientSetNull`, nomes de `data-model.md`): DbSets `Teams`, `TeamMembers`, `TeamManagers`; índices únicos parciais `ix_teams_company_name` (`lower(name)`, `deleted_at IS NULL`), `ix_team_members_active`, `ix_team_managers_active` e índices por `member_id`; colunas `schedules.records_punches` (default true) + check `schedules_records_punches_ck`, `companies.teams_migration_notice` (default false), `invitations.team_id` (FK `fk_team_invitation`); remover a configuração de `ManagerPosition` e de `is_manager` (depende de T007, T008)
- [X] T010 🟣 Gerar a migration `AddTeamsAndNoPunchPositions` em `backend/Pontua.Infra/Migrations/` com `dotnet tool run dotnet-ef migrations add` e editar o `Up` para executar, **antes** de `DROP TABLE manager_positions` e `DROP COLUMN members.is_manager`, o `UPDATE companies SET teams_migration_notice = true WHERE company_id IN (SELECT DISTINCT m.company_id FROM manager_positions mp JOIN members m ON m.member_id = mp.member_id)`; ajustar o check de `weekly_minutes` para aceitar 0 quando `records_punches = false` (depende de T009)
- [X] T011 [P] 🟣 Criar `backend/Pontua.Infra.Interfaces/Repository/ITeamRepository.cs` e `backend/Pontua.Infra/Repository/TeamRepository.cs` com: CRUD de equipe (só não excluídas), `ListManagedTeamIdsAsync(memberId)`, `ListTeamIdsAsync(memberId)`, `ListActiveCollaboratorsAsync(teamIds)`, `ListUnassignedActiveMembersAsync(companyId)`, `IsCollaboratorOfAnyAsync(memberId, teamIds)`, `ListManagersAsync(teamId)`, `AddCollaboratorsAsync`, `AddManagerAsync`, `ListCandidatesAsync(teamId, search, limit 50)`, `RemoveAllLinksOfMemberAsync(memberId, userId, now)`; registrar no DI em `backend/Pontua.Application/Startup.cs` (depende de T009)
- [X] T012 🟣 Reescrever `backend/Pontua.Domain/Models/AccessContext.cs` (trocar `IsManager`/`ManagedPositionIds` por `ManagedTeamIds`, `TeamIds`, `RecordsPunchesToday`; `CanSuperviseAnyone = IsOwner || ManagedTeamIds.Any()`) e `backend/Pontua.Domain/Services/CompanyAccessPolicy.cs` + `Interfaces/ICompanyAccessPolicy.cs` conforme research R-06: `GetContextAsync` carrega equipes via `ITeamRepository`; `CanSuperviseAsync(ctx, targetMemberId)` = responsável ∨ alvo colaborador ativo de equipe gerenciada; novo `RequireManagesTeamAsync(ctx, teamId)`; novo `CanChangePositionAsync(ctx, targetMemberId)` (alvo supervisionável, ≠ chamador, ≠ responsável, não gerente de equipe que o chamador gerencia) (depende de T011)
- [X] T013 🟣 Remover o gestor por cargo do código: `backend/Pontua.DTO/Members/ManagerUpdateInfo.cs`, `backend/Pontua.Domain/Validators/ManagerUpdateInfoValidator.cs`, `MemberService.SetManagerAsync`, `PUT members/{memberId}/manager` em `backend/Pontua.API/Controllers/MembersController.cs`, `ListManagedPositionIdsAsync`/`ReplaceManagedPositionsAsync` em `IMemberRepository.cs`/`MemberRepository.cs` (e o tipo genérico `ManagerPosition` no registro do `Startup.cs`), checagem de gestores em `PositionRepository.HasHistoryAsync`, limpeza de gestor em `CompanyService` (transferência) e `InvitationService`; trocar os filtros por cargo de `MemberService` (lista) e `ApprovalService.GetPanelAsync` por escopo de equipe via `CanSuperviseAsync`/colaboradores das equipes gerenciadas (depende de T012)
- [X] T014 🟣 Atualizar DTOs e montagem de acesso: `backend/Pontua.DTO/Companies/MyAccessInfo.cs` (`isOwner`, `managedTeams[{teamId,name}]`, `teamIds`, `recordsPunchesToday`, `teamsMigrationNotice` só para o responsável), `CompanySummary.cs` (`isManager` → `managesTeams`), `backend/Pontua.DTO/Members/MemberInfo.cs` (− `isManager`/`managedPositionIds`, + `teams`, `managedTeams`) e o preenchimento em `CompanyService`/`MemberService.ToInfoAsync`; `recordsPunchesToday` vem do `ScheduleResolver` (depende de T013)
- [X] T015 🟣 Desativação de membro em `MemberService` (`DeactivateAsync`): chamar `ITeamRepository.RemoveAllLinksOfMemberAsync` na mesma transação (FR-010) (depende de T011, T013)
- [X] T016 🟣 Ajustar os testes existentes que usavam gestor por cargo em `backend/Pontua.Tests/Domain/` (`CompanyAccessPolicyTests.cs`, `ApprovalServiceTests.cs`, `MemberServiceTests.cs`, `CompanyServiceTests.cs`, `InvitationServiceTests.cs`, `PositionServiceTests.cs`) para o modelo de equipes e garantir `dotnet build` + `dotnet test --filter "Category!=Integration"` verdes (depende de T012–T015)

### 2b. Frontend ⚛️ `react-developer` (depende de T014 — contrato `myAccess`)

- [X] T017 [P] ⚛️ Criar `frontend/src/types/team.ts` (`TeamInfo`, `TeamDetail`, `TeamOverview`, `CollaboratorStatus`, `DaySituation`, `MemberPick`, inputs) conforme `contracts/api.md`; atualizar `frontend/src/types/company.ts` (`MyAccessInfo` novo, `CompanySummary.managesTeams`) e `frontend/src/types/member.ts` (− `isManager`/`managedPositionIds`, + `teams`/`managedTeams`)
- [X] T018 ⚛️ Criar pela skill `react-architecture`: `frontend/src/Services/teamService.ts` (Fetch via `apiFetch`; leituras `network-first`: list, detail, overview, collaborators, unassigned, candidates; escritas: create, rename, delete, addMembers, removeMember, addManager, removeManager), `frontend/src/Contexts/TeamContext.tsx`, `frontend/src/hooks/useTeam.ts` e registrar o provider em `frontend/src/main.tsx` (depende de T017)
- [X] T019 ⚛️ Reescrever `frontend/src/hooks/useRole.ts` (`isOwner`, `managedTeams`, `hasClock = recordsPunchesToday`, `hasTeamsView = isOwner || managedTeams.length > 0`, `canSupervise = hasTeamsView`; remover `managedPositionIds`) e ajustar `frontend/src/components/RouteGuards.tsx` (`role="supervisor"` = `canSupervise`), `frontend/src/components/navItems.ts` e `frontend/src/components/RoleBadge.tsx` (papel "Gerente") (depende de T017)
- [X] T020 ⚛️ Remover o modal e o botão de gestor de `frontend/src/pages/MemberDetailPage.tsx` (estado, `submitManager`, chamada `PUT .../manager` em `frontend/src/Services/memberService.ts` e o contexto correspondente) e mostrar as equipes do membro (`teams`, `managedTeams`); atualizar `frontend/src/pages/__tests__/MemberDetailPage.test.tsx` e `MembersPage.test.tsx` e os textos em `frontend/src/i18n/pt-BR.json` (depende de T019)

**Checkpoint**: backend compila sem gestor por cargo, migration aplicada, testes verdes; o PWA
compila e funciona com `myAccess` novo.

---

## Phase 3: User Story 1 - Cargo que não bate ponto (Priority: P1) 🎯 MVP

**Goal**: cargos com "Não registra ponto" (com vigência); seus membros não marcam ponto, não
aparecem como faltantes, não têm saldo e não veem a área de marcação.

**Independent Test**: quickstart §1 — cargo "Diretoria" sem ponto, membro nele: 422 ao marcar,
ausente do painel como "sem marcação", previsto 0 no resumo, tela principal sem relógio.

### Tests for User Story 1 🟣

- [X] T021 [P] [US1] 🟣 Testes em `backend/Pontua.Tests/Domain/ScheduleResolverTests.cs` e `DayEvaluatorPeriodTests.cs`: versão de cargo com `RecordsPunches=false` ignora jornada própria; dia sem ponto tem `IsWorkDay=false`, `ExpectedMinutes=0`, `Missing=false`; troca de cargo com vigência liga/desliga o ponto só a partir da data
- [X] T022 [P] [US1] 🟣 Testes em `backend/Pontua.Tests/Domain/PunchServiceTests.cs` e `ManualPunchTests.cs`: normal e manual → `BusinessRuleException` (422) sem ponto; offline → item `not_allowed` avaliado pela data do `punchedAt` (antes da vigência = aceito); aprovação de pendente antiga continua possível; painel em `ApprovalServiceTests.cs` sem `missing` para quem não registra ponto

### Implementation for User Story 1

- [X] T023 [P] [US1] 🟣 `RecordsPunches` em `backend/Pontua.DTO/Schedules/ScheduleInput.cs`/`ScheduleInfo.cs` e `backend/Pontua.DTO/Positions/PositionInfo.cs`; validador condicional em `backend/Pontua.Domain/Validators/` (com `recordsPunches=false` só `effectiveFrom` é validado; senão regras atuais)
- [X] T024 [US1] 🟣 `PositionService` (criar cargo e `PUT positions/{id}/schedule`): gravar versão com `records_punches=false`, `weekly_minutes=0`, sem dias/períodos; `PositionInfo.recordsPunches` = versão vigente hoje; `MemberService` `PUT members/{id}/schedule` → 422 se o cargo vigente em `effectiveFrom` não registra ponto (depende de T023)
- [X] T025 [US1] 🟣 `ResolvedSchedule.RecordsPunches` em `backend/Pontua.Domain/Models/ResolvedSchedule.cs`; regra de precedência em `backend/Pontua.Domain/Services/ScheduleResolver.cs` (cargo sem ponto ignora jornada própria); `DayEvaluator.cs` com `IsWorkDay=false`, `ExpectedMinutes=0`, `Missing=false`, `RecordsPunches=false`; propagar `recordsPunches` em `DayRecord` (`backend/Pontua.DTO/Punches/`) e `DaySummaryInfo` (`backend/Pontua.DTO/Summary/`) via `MemberDays`/`SummaryService` (depende de T024)
- [X] T026 [US1] 🟣 Rejeição em `backend/Pontua.Domain/Services/PunchService.cs`: `PunchAsync` e `CreateManualAsync` → `BusinessRuleException("Seu cargo não registra ponto nesta data.")`; `SyncItemAsync` → resultado `not_allowed` em `OfflineSyncResult` (`backend/Pontua.DTO/Punches/`) (depende de T025)
- [X] T027 [US1] ⚛️ `recordsPunches` em `frontend/src/types/schedule.ts`, `position.ts`, `punch.ts` (`DayRecord`, resultado offline `not_allowed`) e `summary.ts`; tratar `not_allowed` na sincronização em `frontend/src/Contexts/PunchQueueContext.tsx` (remove da fila e avisa com toast) (depende de T023, T026)
- [X] T028 [US1] ⚛️ Interruptor "Não registra ponto" em `frontend/src/pages/PositionEditorPage.tsx` conforme `docs/design/screens/position-editor.html` (oculta `ScheduleEditor`, pede data de vigência, envia `{ recordsPunches:false, effectiveFrom }`); selo "Não registra ponto" em `frontend/src/pages/PositionsPage.tsx` (depende de T005, T027)
- [X] T029 [US1] ⚛️ `frontend/src/components/NoPunchNotice.tsx` e regra mínima em `frontend/src/pages/ClockPage.tsx`: se `!hasClock`, não renderiza relógio/botão/jornada e mostra `NoPunchNotice`; `?acao=registrar` ignorado; em `frontend/src/pages/HistoryPage.tsx`/`frontend/src/components/DayCard.tsx`, dias com `recordsPunches=false` mostram "Não registra ponto" e escondem "Incluir marcação" (depende de T002, T027)
- [X] T030 [P] [US1] ⚛️ Testes Vitest + axe: `frontend/src/pages/__tests__/PositionEditorPage.test.tsx` (interruptor), `ClockPage.test.tsx` (sem relógio quando `recordsPunchesToday=false`), `frontend/src/components/__tests__/DayCard.test.tsx` (dia sem ponto) e `frontend/src/Contexts/__tests__/PunchQueueContext.test.tsx` (`not_allowed`) (depende de T028, T029)

**Checkpoint**: US1 validável sozinha (quickstart §1).

---

## Phase 4: User Story 2 - Criar equipes e designar gerentes (Priority: P1)

**Goal**: responsável cria/renomeia/exclui equipes, inclui colaboradores (N:N) e designa vários
gerentes por equipe.

**Independent Test**: quickstart §2 — "Suporte" e "Vendas", Caio nas duas, João gerente das
duas e Lia de "Vendas"; `GET /teams` por papel.

### Tests for User Story 2 🟣

- [X] T031 [P] [US2] 🟣 `backend/Pontua.Tests/Domain/TeamServiceTests.cs` (parte responsável): criar com nome duplicado → 409 (case-insensitive, ignora excluídas); não-responsável criando/excluindo → 403; membro em duas equipes; gerente não colaborador; gerente já designado → 409; excluir equipe remove vínculos, revoga convites ativos e libera o nome; desativação remove todos os vínculos; listagem por papel (responsável todas, gerente as suas, membro 403)

### Implementation for User Story 2

- [X] T032 [P] [US2] 🟣 DTOs em `backend/Pontua.DTO/Teams/` (`TeamInsertInfo`, `TeamUpdateInfo`, `TeamInfo`, `TeamDetail`, `TeamCollaboratorInfo`, `TeamManagerInfo`, `TeamMembersAddInfo` (1–50 ids), `TeamManagerAddInfo`) com `[JsonPropertyName]` e validadores em `backend/Pontua.Domain/Validators/` (nome 1–80, trim)
- [X] T033 [US2] 🟣 `backend/Pontua.Domain/Interfaces/ITeamService.cs` + `backend/Pontua.Domain/Services/TeamService.cs`: `ListAsync`, `GetAsync`, `CreateAsync`, `RenameAsync`, `DeleteAsync` (transação: `deleted_at`, remove vínculos, revoga convites da equipe), `AddManagerAsync`, `RemoveManagerAsync` (👑), `AddMembersAsync`/`RemoveMemberAsync` (por ora 👑; gerente em US3); registrar no DI em `Startup.cs` (depende de T032)
- [X] T034 [US2] 🟣 `backend/Pontua.API/Controllers/TeamsController.cs` com `[Authorize]`, rotas de `contracts/api.md` › Teams (CRUD, members, managers), `{teamId:long}` para não colidir com `overview`/`unassigned`, mapeamento de exceções e `catch → StatusCode(500, ex.Message)`; exemplos em `backend/Pontua.API/Pontua.API.http` (depende de T033)
- [X] T035 [US2] ⚛️ `frontend/src/pages/TeamsPage.tsx` (`/empresa/equipes`): lista (`TeamInfo`), criar/renomear via modal (`react-modal`), excluir com `ConfirmModal`, toasts (`react-alert`); estados vazio/erro/carregando conforme `docs/design/screens/teams.html` (depende de T004, T018, T034)
- [X] T036 [US2] ⚛️ `frontend/src/pages/TeamDetailPage.tsx` (`/empresa/equipes/:teamId`), parte do responsável: colaboradores (com outras equipes), incluir via `frontend/src/components/MemberPickerModal.tsx` (`GET candidates` com busca), remover, seção de gerentes com designar/remover; rotas em `frontend/src/routes.tsx`, item "Equipes" em `navItems.ts` e atalho em `frontend/src/pages/CompanyPage.tsx`; textos no namespace `equipes` de `pt-BR.json` (depende de T035)
- [X] T037 [P] [US2] ⚛️ Testes Vitest + axe em `frontend/src/pages/__tests__/TeamsPage.test.tsx` e `TeamDetailPage.test.tsx` (criar, nome duplicado 409 com erro no campo, incluir pelo picker, designar gerente, excluir) (depende de T036)

**Checkpoint**: US2 validável (quickstart §2).

---

## Phase 5: User Story 3 - Gerente administra a própria equipe (Priority: P1)

**Goal**: gerente inclui/remove colaboradores, convida para a equipe, aprova/rejeita marcações e
troca cargos — só nas equipes que gerencia.

**Independent Test**: quickstart §3 — convites de Lia, aprovação concorrente (409), autoaprovação
(403), troca de cargo de Duda (ok) e de Lia (403), remoção de Caio só de "Suporte".

### Tests for User Story 3 🟣

- [X] T038 [P] [US3] 🟣 `backend/Pontua.Tests/Domain/CompanyAccessPolicyTests.cs`: `CanSuperviseAsync` (colaborador de equipe gerenciada sim; de outra equipe não; colaborador de duas equipes visível aos gerentes de ambas), `CanChangePositionAsync` (próprio, responsável e outro gerente da mesma equipe → falso)
- [X] T039 [P] [US3] 🟣 Testes de gerente em `TeamServiceTests.cs`, `InvitationServiceTests.cs`, `ApprovalServiceTests.cs` e `MemberServiceTests.cs`: incluir/remover só na equipe gerenciada; incluir membro inativo → 422; convite sem `teamId` por gerente → 400/403; listar/revogar só convites das suas equipes; aceite inclui na equipe; convite continua válido após o autor perder a gerência; aprovar própria → 403; segunda decisão → 409; troca de cargo por gerente com vigência e autoria; gerente em `PUT positions`, `deactivate`, `managers`, `transfer-ownership` → 403

### Implementation for User Story 3

- [X] T040 [US3] 🟣 `TeamService.AddMembersAsync`/`RemoveMemberAsync` e `GET teams/{teamId}/candidates` com `RequireManagesTeamAsync` (gerente ou responsável), membro inativo → 422, já colaborador ignorado; `MemberPick` em `backend/Pontua.DTO/Teams/` (depende de T033, T012)
- [X] T041 [US3] 🟣 Convites com equipe: `teamId` em `backend/Pontua.DTO/Invitations/` (`InvitationInsertInfo`, `InvitationInfo.team`, público `teamName`); `InvitationService` — gerente exige `teamId` de equipe que gerencia, listagem/revogação por escopo, filtro `teamId`, aceite insere `team_members` (inclusive ao reativar inativo) se a equipe não estiver excluída; permissões do `InvitationsController` de 👑 para 🧭 (depende de T012)
- [X] T042 [US3] 🟣 `MemberService.ChangePositionAsync` (`PUT members/{id}/position`) liberado ao gerente via `CanChangePositionAsync` (403 nos casos de FR-014), gravando `created_by_user_id`; `GET members` com filtro `teamId` e escopo do gerente (depende de T012)
- [X] T043 [US3] 🟣 Aprovação em `backend/Pontua.Domain/Services/ApprovalService.cs` + repositório de punches: atualização de status condicionada a `status = Pending` (0 linhas → `ConflictException` 409 "Esta marcação já foi decidida."); painel `GET approvals` com filtro `teamId` e escopo de equipe; leituras `members/{id}/punches`, `members/{id}/summary`, `punches/{id}` com `RequireSelfOrSuperviseAsync` baseado em equipe (depende de T013)
- [X] T044 [US3] ⚛️ `frontend/src/pages/TeamDetailPage.tsx`, parte do gerente: acesso para gerente da equipe (sem seção de designar gerentes), incluir/remover colaboradores, trocar cargo do colaborador (modal com cargo + data de vigência, oculto para si, responsável e outros gerentes da equipe), seção "Convites da equipe" (gerar com cargo, copiar/compartilhar link, revogar) reaproveitando componentes de `frontend/src/pages/InvitationsPage.tsx` (depende de T036, T040–T042)
- [X] T045 [US3] ⚛️ Ajustes de convite e aprovações: `teamId` em `frontend/src/types/invitation.ts`/`frontend/src/Services/invitationService.ts`; seleção opcional de equipe em `InvitationsPage.tsx`; nome da equipe em `frontend/src/pages/InvitePage.tsx`; filtro "Equipe" e tratamento do 409 ("já decidida", recarrega) em `frontend/src/pages/ApprovalsPage.tsx`; acesso de gerente em `MembersPage.tsx`/`MemberDetailPage.tsx` com troca de cargo quando permitido (depende de T041–T043)
- [X] T046 [P] [US3] ⚛️ Testes Vitest + axe: gerente em `TeamDetailPage.test.tsx` (sem seção de gerentes, troca de cargo oculta para outro gerente, gerar convite), `InvitePage.test.tsx` (mostra equipe), `ApprovalsPage.test.tsx` (409 e filtro por equipe) (depende de T044, T045)

**Checkpoint**: US1–US3 entregam o backend completo de equipes e a gestão pelo gerente.

---

## Phase 6: User Story 4 - Tela principal do gerente com resumo das equipes (Priority: P2)

**Goal**: visão de equipes com cartões por equipe (e "Sem equipe" para o responsável) e resumo
de colaboradores; gerente de uma única equipe abre direto nos colaboradores.

**Independent Test**: quickstart §4 itens 1–3.

### Tests for User Story 4 🟣

- [X] T047 [P] [US4] 🟣 `backend/Pontua.Tests/Domain/TeamOverviewServiceTests.cs`: contadores por equipe (colaborador em duas equipes conta nas duas), `missingToday` ignora quem não registra ponto e dias não úteis, `pendingPunches` de qualquer data, grupo "Sem equipe" só para o responsável e só se houver alguém, `daySituation` para cada caso de research R-08, escopo do gerente (403 em equipe não gerenciada)

### Implementation for User Story 4

- [X] T048 [P] [US4] 🟣 DTOs `TeamOverview` e `CollaboratorStatus` (enum string `DaySituation`) em `backend/Pontua.DTO/Teams/`
- [X] T049 [US4] 🟣 `backend/Pontua.Domain/Interfaces/ITeamOverviewService.cs` + `backend/Pontua.Domain/Services/TeamOverviewService.cs` conforme plan.md › Fluxos-chave (consultas em lote: colaboradores, versões de jornada, `member_positions`, marcações de hoje, contagem de pendentes `GROUP BY member_id`; avaliação com `ScheduleResolver` + `DayEvaluator`); método de contagem de pendentes por membros no repositório de punches; DI em `Startup.cs` (depende de T048, T025)
- [X] T050 [US4] 🟣 Endpoints `GET teams/overview`, `GET teams/{teamId:long}/collaborators` e `GET teams/unassigned/collaborators` (👑) em `TeamsController.cs`, declarados antes das rotas com `{teamId}`; exemplos no `Pontua.API.http` (depende de T049)
- [X] T051 [US4] ⚛️ Componentes `frontend/src/components/TeamCard.tsx`, `CollaboratorRow.tsx` e `DaySituationBadge.tsx` conforme `docs/design/components.md` (texto + ícone, alvos ≥ 44 px) (depende de T001, T017)
- [X] T052 [US4] ⚛️ `frontend/src/components/TeamsView.tsx`: decide lista × resumo direto (1 equipe e não responsável), equipe aberta em `?equipe=:teamId|sem-equipe`, busca por nome, voltar à lista, `StaleDataNotice` offline, estados vazio/erro/carregando, aviso de migração dispensável para o responsável (`POST teams-migration-notice/dismiss` em `frontend/src/Services/companyService.ts`) — consumindo `teamService` (overview/collaborators/unassigned) (depende de T050, T051)
- [X] T053 [P] [US4] ⚛️ Testes Vitest + axe em `frontend/src/components/__tests__/TeamsView.test.tsx` (lista com "Sem equipe", abre direto com 1 equipe, busca, aviso de migração) e `DaySituationBadge.test.tsx` (depende de T052)

---

## Phase 7: User Story 5 - Lista de pontos do colaborador com filtro (Priority: P2)

**Goal**: tocar no colaborador abre seus pontos com filtro de período e situação, com aprovar/
rejeitar inline.

**Independent Test**: quickstart §5.

### Tests for User Story 5 🟣

- [X] T054 [P] [US5] 🟣 Testes em `backend/Pontua.Tests/Domain/PunchServiceTests.cs` para `filter=all|pending|manual` em `members/{id}/punches` e `punches/me` (dias retornados e 400 para valor inválido)

### Implementation for User Story 5

- [X] T055 [US5] 🟣 Query `filter` (`all` padrão, `pending`, `manual`) em `GET members/{memberId}/punches` e `GET punches/me` (`backend/Pontua.API/Controllers/PunchesController.cs` + `PunchService`/`MemberDays`), com validação (depende de T043)
- [X] T056 [US5] ⚛️ `frontend/src/pages/CollaboratorPunchesPage.tsx` (`/equipes/:teamId/colaboradores/:memberId`) conforme `docs/design/screens/collaborator-punches.html`: cabeçalho, `SummaryHeader`, `PeriodFilter` (mês/data/intervalo na URL), `SegmentedControl` Todas/Pendentes/Manuais (`?filtro=`), `DayCard` com aprovar/rejeitar (motivo opcional, 409 tratado), estado "Não registra ponto"; rota em `routes.tsx` protegida por `canSupervise`; `CollaboratorRow` navega para ela; `filter` em `frontend/src/Services/punchService.ts` (depende de T003, T052, T055)
- [X] T057 [P] [US5] ⚛️ Testes Vitest + axe em `frontend/src/pages/__tests__/CollaboratorPunchesPage.test.tsx` (filtros alteram a URL e a chamada, aprovar atualiza a lista, 409) (depende de T056)

---

## Phase 8: User Story 6 - Abas "Meu ponto" e "Equipes" (Priority: P2)

**Goal**: `/` decide entre só ponto, só equipes, abas ou aviso de cargo sem ponto, preservando o
estado das abas.

**Independent Test**: quickstart §4 itens 1, 4 e 5.

### Implementation for User Story 6

- [X] T058 [US6] ⚛️ Extrair o conteúdo de `frontend/src/pages/ClockPage.tsx` para `frontend/src/components/ClockTabContent.tsx` sem mudar comportamento (inclui `?acao=registrar`); manter `ClockPage.test.tsx` verde apontando para o novo componente (depende de T029)
- [X] T059 [US6] ⚛️ `frontend/src/components/HomeTabs.tsx` (`role="tablist"`/`tab`/`tabpanel`, setas ←/→, Home/End, foco visível, sincronizado com `?aba=ponto|equipes`) e `frontend/src/pages/HomePage.tsx` com as 4 variantes de `contracts/ui-routes.md` (ambos os painéis montados, inativo oculto com `hidden`); rota `/` em `frontend/src/routes.tsx` passa a usar `HomePage` (depende de T052, T058, T002)
- [X] T060 [P] [US6] ⚛️ Testes Vitest + axe em `frontend/src/pages/__tests__/HomePage.test.tsx`: 4 variantes por `myAccess`, teclado nas abas, troca de aba preserva equipe aberta e busca, `?acao=registrar` só com ponto (depende de T059)

**Checkpoint**: todas as histórias funcionais.

---

## Phase 9: Polish & Cross-Cutting Concerns

- [X] T061 [P] ⚛️ Revisar `frontend/src/i18n/pt-BR.json` (namespaces `inicio` e `equipes`; remover chaves do gestor por cargo) e garantir zero texto solto no JSX das telas novas
- [X] T062 [P] 🟣 Atualizar `backend/Pontua.API/Pontua.API.http` e anotações Swagger dos endpoints alterados; conferir que nenhum DTO ainda expõe `isManager`/`managedPositionIds`
- [X] T063 🟣 Rodar a migration contra um banco com dados da 001 (homologação via WSL, `docker compose up -d db`) e validar quickstart §6 (aviso de migração) e o roteiro de desempenho do overview com 100 colaboradores < 2 s (SC-006)
- [X] T064 ⚛️ `npm run lint`, `npm run test` e `npm run build` em `frontend/` sem erros; revisar acessibilidade das telas novas com zoom 200% e `prefers-reduced-motion`
- [X] T065 🎨 Revisar as telas implementadas contra os mockups (`docs/design/screens/home.html`, `collaborator-punches.html`, `teams.html`) e registrar ajustes em `docs/design/REVIEW.md`
- [X] T066 Executar o roteiro completo de `specs/003-equipes-gerentes/quickstart.md` (§1–§7) e marcar o checklist da constituição (sessão principal, revisão)

---

## Dependencies & Execution Order

### Phase Dependencies

- **Phase 1 (Design 🎨)**: sem dependências; roda em paralelo com a Phase 2a.
- **Phase 2a (Backend foundational 🟣)**: sem dependências; **bloqueia** todo o backend das histórias.
- **Phase 2b (Frontend foundational ⚛️)**: depende de T014 (formato do `myAccess`).
- **US1 (Phase 3)**: depende da Phase 2; frontend de US1 depende de T005/T002 (design).
- **US2 (Phase 4)**: depende da Phase 2; frontend depende de T004.
- **US3 (Phase 5)**: depende de US2 (TeamService/TeamDetailPage).
- **US4 (Phase 6)**: backend depende de T025 (US1, `RecordsPunches` no avaliador) e de T033; frontend depende de T001.
- **US5 (Phase 7)**: depende de T043 (US3, permissões de leitura) e de T052 (US4).
- **US6 (Phase 8)**: depende de T029 (US1) e T052 (US4).
- **Polish (Phase 9)**: depende de todas as histórias.

### Story Order

```text
Phase 1 (🎨) ─────────────────────────────┐
Phase 2a (🟣) → 2b (⚛️) → US1 → US2 → US3 ┼→ US4 → US5
                                          └→ US6 (após US4) → Polish
```

### Within Each Story

Testes de backend junto/antes da implementação → DTOs → services → controllers → frontend
(sempre depois do mockup correspondente) → testes de frontend.

### Parallel Opportunities

- T002–T005 (mockups) em paralelo entre si e com toda a Phase 2a.
- T007/T008 em paralelo; T011 em paralelo com T010.
- T017 em paralelo com o fim da Phase 2a, assim que T014 estiver definido.
- Em cada história, os testes de backend `[P]` em paralelo com os DTOs `[P]`.
- Backend de US4 (T047–T050) em paralelo com o frontend de US2/US3.

---

## Parallel Example: User Story 3

```text
🟣 dotnet-developer (um agente, em sequência rápida):
  T038 CompanyAccessPolicyTests  ║  T039 testes de gerente
  T040 TeamService (gerente) → T041 convites → T042 troca de cargo → T043 aprovação 409
⚛️ react-developer (após T040–T043):
  T044 TeamDetailPage (gerente)  ║  T045 convites/aprovações  → T046 testes
```

---

## Implementation Strategy

### MVP First

1. Phase 1 (design) em paralelo com Phase 2 (foundational).
2. Phase 3 (US1 — cargo sem ponto): já resolve "diretores aparecendo como faltantes".
3. **Parar e validar** quickstart §1. Atenção: backend e frontend da Phase 2 precisam ir juntos
   para produção (remoção de `PUT members/{id}/manager`).

### Incremental Delivery

1. Setup + Foundational + US1 → entrega 1 (cargo sem ponto; gestor por cargo substituído).
2. US2 + US3 → entrega 2 (equipes e gerentes operando pelas telas de empresa).
3. US4 + US5 + US6 → entrega 3 (nova tela principal com abas e visão de equipes).
4. Polish.

Como o gestor por cargo é removido já na Phase 2, a entrega 1 só deve ir para produção junto
com a entrega 2 se houver empresas usando gestores (sem equipes, elas ficariam sem
supervisão delegada até a entrega 2).

### Execução pelos agentes

- Sessão principal: orquestra, revisa diffs, mantém `specs/` e marca as tarefas `[X]`.
- Um `dotnet-developer` por vez no backend (migration única e arquivos compartilhados como
  `PontuaContext.cs`/`Startup.cs`); um `react-developer` por vez no frontend (`routes.tsx`,
  `pt-BR.json`, `main.tsx` compartilhados); `ux-designer` em paralelo desde o início.

## Notes

- Commits com prefixo `fix:` (CLAUDE.md), ex.: `fix(backend): adiciona equipes e gerentes`.
- `[P]` = arquivos diferentes e sem dependência pendente.
- Cada história tem checkpoint validável pelo `quickstart.md`.
