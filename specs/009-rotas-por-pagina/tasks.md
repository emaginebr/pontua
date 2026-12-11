# Tasks: Uma rota por página

**Input**: Design documents from `/specs/009-rotas-por-pagina/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/ui-routes.md, quickstart.md

**Tests**: incluídos — o projeto exige testes por mudança (Vitest/xUnit) e a pesquisa (R-11) define os
testes de rotas, legados, acesso e páginas de formulário.

**Agentes (Princípio VIII)**: `frontend/` → `react-developer`; `backend/` → `dotnet-developer`;
`docs/design/` → `ux-designer`; `docs/` → `analyst`. A sessão principal só coordena e revisa.

**Referências fixas**: rotas e parâmetros na seção 1 de `contracts/ui-routes.md`; equivalência na
seção 2; PWA na seção 3; links do servidor na seção 4. Decisões R-01…R-12 em `research.md`.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: pode rodar em paralelo (arquivos diferentes, sem dependência pendente)
- **[Story]**: US1–US4 da spec

---

## Phase 1: Setup

**Purpose**: medir o ponto de partida para não estourar o teto do precache.

- [X] T001 Rodar `npm run build` e `npm run check:pwa` em `frontend/` e registrar o tamanho atual do precache e do chunk `index-*.js` no topo de `specs/009-rotas-por-pagina/tasks.md` (seção "Medições"), como linha de base da R-08

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: fonte única dos caminhos novos, usada por todas as histórias.

**⚠️ CRITICAL**: nenhuma história começa antes desta fase.

- [X] T002 Criar `frontend/src/routes/paths.ts` com todas as rotas da seção 1 do contrato: `ROUTE_PATTERNS` (padrões para o React Router), construtores tipados (`paths.login()`, `paths.app()`, `paths.appTeams(query?)`, `paths.history(query?)`, `paths.punchDetail(id)`, `paths.manualPunch({date?})`, `paths.correctPunch(id)`, `paths.company()`, `paths.plan(query?)`, `paths.planChange({plan, period?, origin?})`, `paths.planPay()`, `paths.planPayment(id)`, `paths.planBilling()`, `paths.planPaymentMethod()`, `paths.members(query?)`, `paths.member(id)`, `paths.memberPosition(id)`, `paths.teams()`, `paths.teamNew()`, `paths.team(id)`, `paths.teamEdit(id)`, `paths.teamMembersAdd(id)`, `paths.teamManager(id)`, `paths.collaboratorPunches(teamId \| "no-team", memberId, query?)`, `paths.positions(query?)`, `paths.positionNew()`, `paths.position(id)`, `paths.invitations(query?)`, `paths.invitationNew({team?})`, `paths.settings()`, `paths.approvals(query?)`, `paths.account()`, `paths.welcome({invite?})`, `paths.companyNew()`, `paths.subscribe()`, `paths.signup(query?)` e os 5 passos, `paths.invite(code)`, `paths.forgotPassword()`, `paths.resetPassword()`) e `QUERY` com os nomes e valores de `data-model.md` (QueryParam); ids com `encodeURIComponent`, query vazia omitida; sem dependências de outros módulos do app
- [X] T003 [P] Criar `frontend/src/routes/__tests__/paths.test.ts`: cada construtor gera o endereço do contrato (com e sem query, ids com caracteres especiais, `no-team`), e todo padrão de `ROUTE_PATTERNS` tem construtor correspondente
- [X] T004 [P] Criar `frontend/src/routes/isInternalPath.ts` (+ teste em `frontend/src/routes/__tests__/isInternalPath.test.ts`): aceita só caminhos internos começando com `/` e não com `//` nem esquema (`http:`, `javascript:`), para validar `state.from` e `returnTo` (Princípio VI — sem open redirect)

**Checkpoint**: `paths.ts` pronto — histórias podem começar.

---

## Phase 3: User Story 1 - Endereços claros e estáveis para cada página (Priority: P1) 🎯 MVP

**Goal**: todas as páginas existentes respondem nos endereços novos em inglês, com `/login` e `/app`;
links internos, guardas, raiz, login e PWA usam os endereços novos.

**Independent Test**: abrir direto e recarregar cada rota da seção 1 do contrato (exceto as de
formulário da US4) com cada perfil; a tela certa aparece e os acessos negados são os de hoje.

### Tests for User Story 1

- [X] T005 [P] [US1] Criar `frontend/src/__tests__/routes.access.test.tsx`: matriz perfil (visitante navegador, visitante PWA standalone, colaborador com ponto, gestor, responsável, sem empresa, cadastro pendente) × rotas da seção 1 do contrato (exceto formulários US4 e `/app/teams`), conferindo página renderizada ou destino (`/login` com `state.from`, `/welcome`, `/app` + toast de permissão, passo pendente) — SC-007
- [X] T006 [P] [US1] Criar `frontend/src/__tests__/noLegacyPaths.test.ts`: varre `frontend/src/**/*.{ts,tsx}` (exceto `routes/legacy.ts`, `routes/LegacyRedirect.tsx`, `routes/__tests__/legacy*.test.ts`, `utils/invite.ts` e o próprio teste) e falha se encontrar literais de rota antigos (`"/entrar"`, `"/cadastro`, `"/convite/`, `"/bem-vindo"`, `"/empresas/nova"`, `"/empresa`, `"/contratar"`, `"/conta"`, `"/historico`, `"/aprovacoes"`, `"/equipes/`, `"/esqueci-senha"`, `"/redefinir-senha"`, `"/pagamento/retorno"`, `aba=`, `acao=`) — FR-019

### Implementation for User Story 1

- [X] T007 [US1] Reescrever a árvore em `frontend/src/routes.tsx` com `ROUTE_PATTERNS` de `routes/paths.ts`, mantendo guardas, layouts, `lazyPage`/`lazySignupStep` e o `*`; `/app/:tab?` aponta para `HomePage` (nesta fase `tab` é ignorado e a tela abre em "Meu ponto"/visão única como hoje; a US3 liga as abas); `/company/plan/change` e `/company/plan/pay` já existem, renderizando a `PlanPage` com o modal aberto (ponte até a US4 trocar por páginas — T044), para que os destinos de legado e de `CompanyBlockedBanner` funcionem no MVP; remover a rota `/pagamento/retorno` daqui (vai para a US2); sem `PageHeader` novo (R-10). Não criar ainda as demais rotas de formulário (US4)
- [X] T008 [US1] Atualizar `frontend/src/components/RouteGuards.tsx`: `RequireAuth` manda para `paths.login()` com `state.from` (validado por `isInternalPath`); raiz `/` pública — com sessão `Navigate` para `paths.app()` (replace), PWA standalone sem sessão → `/login`, navegador sem sessão → landing; `RequireCompany` sem empresa → `paths.welcome()`; `RequireRole` sem papel → toast atual + `paths.app()`; `RequireSignupStep` e `LandingUnavailable` com caminhos novos
- [X] T009 [US1] Atualizar `frontend/src/Services/authSession.ts`: `SIGNUP_STEP_ROUTES`, `pendingSignupPath`, `signupRedirect` e `resolvePostLoginPath` com `paths` (destino final `paths.app()`; ignorar `from` em `/login` e `/signup*`; `from`/`returnTo` validados por `isInternalPath`); convites com `paths.invite(code)`
- [X] T010 [P] [US1] Migrar para `paths` as constantes espalhadas: `frontend/src/utils/plan.ts` (`PLAN_ROUTE`), `frontend/src/utils/planIntent.ts` (`signUpPathForPlan`, `CONTRACT_ROUTE`, `contractPathFor` → `paths.planChange({plan, period, origin})`, parâmetros `plan`/`period` com `monthly`/`yearly`), `frontend/src/components/landing/landingLinks.ts` (`SIGN_UP_ROUTE`, `SIGN_IN_ROUTE`, âncora `#plans`), `frontend/src/components/navItems.ts` (`NAV_ITEMS`; "Início" ativo em `/app`, `/app/teams`, `/teams/...`; Equipes ativo em `/company/teams...`) e `frontend/src/pages/CompanyPage.tsx` (`SHORTCUTS`)
- [X] T011 [P] [US1] Migrar os literais de rota e de parâmetros dos componentes para `paths`/`QUERY`: `AppShell.tsx`, `BareLayout.tsx`, `SideNav.tsx`, `BottomNav.tsx`, `CompanySwitcher.tsx` (`/welcome?invite=1`, `/companies/new`), `CompanyBlockedBanner.tsx` (pagar → `paths.planPay()`, grátis → `paths.planChange({plan:"free"})`), `PlanIntentNotice.tsx`, `UpgradeLink.tsx`, `NoPunchNotice.tsx`, `NoActivePositionsHelp.tsx`, `PositionArchiveModals.tsx`, `ClockTabContent.tsx` (`?action=punch`, `paths.history()`), `TeamsView.tsx` (`team`/`q`/`status`/`list`, `no-team`, `paths.team`, `paths.collaboratorPunches`), `PlanPageUnavailable.tsx`, `PricingSection.tsx` e `useChosenPlanFromUrl.ts` (landing `/?period=…#plans`), todos em `frontend/src/components/` ou `frontend/src/hooks/`
- [X] T012 [P] [US1] Migrar os literais de rota e de parâmetros das páginas para `paths`/`QUERY` em `frontend/src/pages/`: `LoginPage`, `ForgotPasswordPage`, `ResetPasswordPage`, `InvitePage`, `WelcomePage` (`?invite=1`), `NewCompanyPage`, `ContractPlanPage`, `AccountPage`, `HistoryPage`, `PunchDetailPage`, `ApprovalsPage` (`type`/`position`/`team`), `MembersPage` (`status=inactive`/`position`/`team`), `MemberDetailPage`, `TeamsPage`, `TeamDetailPage`, `CollaboratorPunchesPage` (`filter=all|pending|manual`; link para `/app/teams`), `PositionsPage` (`status=archived`), `PositionEditorPage`, `InvitationsPage` (`status`), `CompanySettingsPage`, `PlanPage` (`period`; em vez de `pagar`/`gratis`/`contratar`/`origem`, abre o modal a partir da rota: `/company/plan/pay` → pagamento pendente, `/company/plan/change?plan=free` → grátis, `/company/plan/change?plan&period[&origin=signup]` → contratação; fechar volta para `/company/plan` — ponte até T044), `NotFoundPage`, `signup/SignupLayout`, `signup/StepAccount` (`plan`/`period`/`invite`), `StepCompany`, `StepPlan`, `StepPayment`, `StepDone`; e `frontend/src/components/PlanChangeModal.tsx` (destinos `/app`, `/company/teams`, `/company/positions`, `/company/members`, `/company/invitations`)
- [X] T013 [P] [US1] Atualizar textos de i18n que citam endereços em `frontend/src/i18n/` (ex.: `cadastro.pt-BR.json` "pontua.app/convite/…" → `/invite/…`) e comentários JSDoc que citam rotas antigas nos arquivos tocados
- [X] T014 [US1] PWA: em `frontend/vite.config.ts` `start_url` → `/app?source=pwa`, atalho → `/app?action=punch`, `id` e `scope` inalterados; em `frontend/scripts/check-pwa-build.mjs` conferir os valores novos (teto de 900 KiB inalterado)
- [X] T015 [US1] Migrar os testes existentes (44 arquivos em `frontend/src/**/__tests__/` + `frontend/src/test/renderWithProviders.tsx`) para `paths`/`QUERY` e para os destinos novos, sem enfraquecer asserções; rodar `npx tsc -b` e `npm test` até ficar verde
- [X] T016 [US1] Rodar `npm run build` + `npm run check:pwa` e registrar o precache na seção "Medições" deste arquivo; se passar de 900 KiB, parar e reportar causa e tamanho (R-08)

**Checkpoint**: app inteiro nos endereços novos; testes verdes; ainda sem redirecionamento dos antigos
(US1 e US2 vão juntas para produção).

---

## Phase 4: User Story 2 - Links e favoritos antigos continuam funcionando (Priority: P1)

**Goal**: todo endereço antigo leva ao novo (replace, parâmetros traduzidos, fragmento preservado); o
servidor passa a gerar links novos.

**Independent Test**: abrir cada endereço da seção 2 do contrato e conferir o endereço final, os
parâmetros, o fragmento e que o "voltar" não retorna ao antigo; e-mails gerados usam endereços novos.

### Tests for User Story 2

- [X] T017 [P] [US2] Criar `frontend/src/routes/__tests__/legacy.test.ts`: uma asserção por linha da seção 2 do contrato (ids, query traduzida, valores traduzidos, valores desconhecidos descartados, `#token=` preservado, `sem-equipe` → `no-team`, `/?aba=equipes&…` → `/app/teams?…`, `/?acao=registrar` → `/app?action=punch`, `/empresa/plano?pagar=1` → `/company/plan/pay`, `?gratis=1`, `?contratar&periodo&origem=cadastro`); e que todo destino existe em `ROUTE_PATTERNS`
- [X] T018 [P] [US2] Criar `frontend/src/routes/__tests__/LegacyRedirect.test.tsx`: em `MemoryRouter`, abrir endereços antigos (com e sem sessão) e conferir `location` final, `replace` (histórico sem o antigo), `state` preservado, e antigo protegido sem sessão → novo → `/login` com `state.from` novo

### Implementation for User Story 2

- [X] T019 [US2] Criar `frontend/src/routes/legacy.ts`: tabela `LegacyRule[]` da seção 2 do contrato (padrão antigo → construtor de `paths`), mapas de parâmetros/valores e `translateLegacyPath(pathWithQueryAndHash): string | null` pura
- [X] T020 [US2] Criar `frontend/src/routes/LegacyRedirect.tsx`: casa `location` com a tabela, navega com `replace` para `translateLegacyPath(...)` preservando `hash` e `state`; sem regra → `NotFoundPage`
- [X] T021 [US2] Registrar em `frontend/src/routes.tsx` os padrões antigos (fora das guardas, antes do `*`) apontando para um único `lazy(() => import("./routes/LegacyRedirect"))`; tratar `/?aba=…` e `/?acao=…` na rota `/` (com sessão) com o mesmo tradutor
- [X] T022 [US2] Manter `LegacyRedirect`/`legacy.ts` fora do precache em `frontend/vite.config.ts` (`ONLINE_ONLY_PAGES`/`globIgnores` por nome de chunk) e conferir no `dist/sw.js`
- [X] T023 [US2] Traduzir valores gravados antes do deploy: `pontua:returnTo` (lido em `frontend/src/Services/authSession.ts`/`frontend/src/pages/LoginPage.tsx`) e `pontua:planIntent` (`frontend/src/utils/planIntent.ts`) passam por `translateLegacyPath` (import sob demanda) antes de usar, com teste em `frontend/src/utils/__tests__/planIntent.test.ts` e `frontend/src/Services/__tests__/authSession.test.ts`
- [X] T024 [P] [US2] Fazer `frontend/src/utils/invite.ts` aceitar links colados nos dois formatos (`/convite/<token>` e `/invite/<token>`), com teste em `frontend/src/utils/__tests__/invite.test.ts`
- [X] T025 [P] [US2] Backend: `INVITE_PATH` → `"/invite/"` em `backend/Pontua.Domain/Services/InvitationService.cs`, `RESET_PATH` → `"/reset-password#token="` em `backend/Pontua.Domain/Services/PasswordResetService.cs`, e comentários de `backend/Pontua.DTO/Invitations/InvitationInfo.cs` e `backend/Pontua.DTO/Settings/AppSettings.cs`
- [X] T026 [P] [US2] Backend: templates em `backend/Pontua.Infra/EmailTemplates/` — `{{appUrl}}/empresa/plano` → `{{appUrl}}/company/plan` (payment-confirmed, payment-created, payment-overdue, payment-refused, plan-downgrade-canceled, plan-downgrade-scheduled, plan-upgraded; html e txt), `{{appUrl}}/entrar` → `{{appUrl}}/login` e `{{appUrl}}/esqueci-senha` → `{{appUrl}}/forgot-password` (password-changed, password-reset-google; html e txt)
- [X] T027 [US2] Backend: atualizar asserções de URL em `backend/Pontua.Tests` (EmailTemplateRendererTests, InvitationServiceTests, InvitationEmailTests, EmailOutboxTests, PasswordResetServiceTests) e rodar `dotnet test backend/Pontua.Tests` até ficar verde
- [X] T028 [US2] Rodar `npm test`, `npm run build` e `npm run check:pwa`; registrar o precache em "Medições"

**Checkpoint**: US1 + US2 = MVP publicável (endereços novos e antigos funcionando, e-mails novos).

---

## Phase 5: User Story 3 - Abas da tela inicial com endereço próprio (Priority: P2)

**Goal**: "Meu ponto" em `/app` e "Equipes" em `/app/teams`, com recarga e "voltar" funcionando.

**Independent Test**: gestor troca para Equipes, recarrega (continua) e volta (Meu ponto); perfis com
uma só visão abrindo `/app/teams` vão para `/app`.

### Tests for User Story 3

- [ ] T029 [P] [US3] Atualizar `frontend/src/pages/__tests__/HomePage.test.tsx` e `frontend/src/components/__tests__/TeamsView.test.tsx`: aba pelo caminho, troca de aba com histórico (voltar), recarga em `/app/teams`, redirecionamento de `/app/teams` para `/app` nos perfis de visão única e `tab` desconhecido, filtros da aba Equipes em `/app/teams?...`, painéis sem remontar (estado preservado), foco na aba (sem pular para o `h1`) e vitest-axe

### Implementation for User Story 3

- [ ] T030 [US3] Em `frontend/src/pages/HomePage.tsx` ler a aba de `useParams().tab` (rota `/app/:tab?` de T007), aplicar as regras de perfil da R-04 (redirect com `replace` para `/app` quando a aba não existe para o perfil) e manter os dois painéis montados
- [ ] T031 [US3] Em `frontend/src/components/HomeTabs.tsx` trocar de aba com `navigate(paths.app()|paths.appTeams(query))` **com** histórico, preservando os parâmetros da aba Equipes e o comportamento de teclado/foco atual
- [ ] T032 [US3] Ajustar `frontend/src/components/TeamsView.tsx` e `frontend/src/pages/CollaboratorPunchesPage.tsx` para gravar/ler os parâmetros da aba no caminho certo (`/app/teams` para quem tem as duas abas, `/app` para quem só tem Equipes) e o "voltar para equipes" de CollaboratorPunches

**Checkpoint**: abas com endereço próprio.

---

## Phase 6: User Story 4 - Formulários e fluxos em página própria (Priority: P2)

**Goal**: os formulários da tabela da R-06 viram páginas com endereço, recarga, "voltar" e link direto;
confirmações simples continuam modais.

**Independent Test**: para cada página de formulário — abrir pela origem (endereço muda), recarregar,
voltar, concluir (mesmo toast/resultado), abrir por link direto e cancelar (origem natural), abrir sem
permissão.

### Design (bloqueia a implementação desta fase)

- [X] T033 [US4] `ux-designer`: especificar o `FormPageLayout` (página de formulário mobile-first: cabeçalho com "Voltar" e título, corpo, rodapé de ações fixo no mobile, largura máxima no desktop, estados de carregando/não encontrado/sem permissão/sem conexão) e as páginas de plano/pagamento em página cheia (troca de plano com passos, pagamento da cobrança, dados de cobrança, forma de pagamento) em `docs/design/components.md` + mockup em `docs/design/screens/form-pages-009.html` (atualizando `docs/design/index.html`), seguindo os tokens atuais e o Princípio IX

### Foundation da fase

- [ ] T034 [US4] Criar `frontend/src/components/FormPageLayout.tsx` conforme T033 (usa `PageHeader` para título/foco) e `frontend/src/hooks/useFormPageOrigin.ts` (lê `state.from` validado por `isInternalPath`; `close()` = `navigate(-1)` quando a entrada anterior é a origem, senão `navigate(origem ?? origemNatural, {replace:true})`), com testes em `frontend/src/components/__tests__/FormPageLayout.test.tsx` e `frontend/src/hooks/__tests__/useFormPageOrigin.test.tsx`

### Páginas de formulário (fora de pagamento)

- [ ] T035 [P] [US4] Marcação manual: extrair o corpo de `frontend/src/components/ManualPunchModal.tsx` para `ManualPunchForm.tsx` (exportando `JUSTIFICATION_MAX_LENGTH` de onde a `ApprovalsPage` importa), criar `frontend/src/pages/ManualPunchPage.tsx` para `/history/manual-punch?date=` (incluir) e `/history/punches/:punchId/correct` (corrigir), calculando intervalo permitido, hora do servidor e alvo como a `HistoryPage` faz hoje (mover a lógica para hook compartilhado em `frontend/src/hooks/`), toast antes de navegar; `HistoryPage` passa a navegar com `state.from`; remover o modal; testes em `frontend/src/pages/__tests__/ManualPunchPage.test.tsx` e atualizar `HistoryPage.test.tsx`
- [ ] T036 [P] [US4] Equipe (criar/editar): extrair `TeamFormModal.tsx` para `TeamForm.tsx`, criar `frontend/src/pages/TeamFormPage.tsx` para `/company/teams/new` e `/company/teams/:teamId/edit` (carrega pelo id via `useTeam`; criar mantém `reloadActiveCompany` e a regra atual de quem cria), atualizar `TeamsPage.tsx` e `TeamDetailPage.tsx`; remover o modal; testes em `frontend/src/pages/__tests__/TeamFormPage.test.tsx`
- [ ] T037 [P] [US4] Membros da equipe: extrair `MemberPickerModal.tsx` para `MemberPicker.tsx`, criar `frontend/src/pages/TeamMembersPickerPage.tsx` para `/company/teams/:teamId/members/add` (colaboradores) e `/company/teams/:teamId/manager` (gerente), com `excludeIds` e `source` derivados da equipe carregada e os toasts de `TeamDetailPage` (handleAddMembers/handleAddManager) movidos para a página; atualizar `TeamDetailPage.tsx`; remover o modal; testes em `frontend/src/pages/__tests__/TeamMembersPickerPage.test.tsx`
- [ ] T038 [P] [US4] Novo convite: extrair `NewInvitationModal.tsx` para `NewInvitationForm.tsx` (fases formulário e "criado" com compartilhar/copiar), criar `frontend/src/pages/NewInvitationPage.tsx` para `/company/invitations/new[?team=]` (equipe fixa carregada pelo id; opções de equipe como hoje), atualizar `InvitationsPage.tsx` e `TeamDetailPage.tsx`; remover o modal; testes em `frontend/src/pages/__tests__/NewInvitationPage.test.tsx`
- [ ] T039 [P] [US4] Trocar cargo: extrair `ChangePositionModal.tsx` para `ChangePositionForm.tsx`, criar `frontend/src/pages/ChangePositionPage.tsx` para `/company/members/:memberId/position` (membro carregado pelo id; ao concluir a origem recarrega como hoje — `refreshDetail`/`get(teamId)`), atualizar `MemberDetailPage.tsx` e `TeamDetailPage.tsx` (com `state.from`); remover o modal; testes em `frontend/src/pages/__tests__/ChangePositionPage.test.tsx`
- [ ] T040 [US4] Registrar em `frontend/src/routes.tsx` as rotas de T035–T039 sob as mesmas guardas das origens (seção 1 do contrato) com `lazyPage`; incluir as rotas na matriz de `frontend/src/__tests__/routes.access.test.tsx` (sem permissão = tratamento da origem); confirmar que confirmações simples continuam modais (FR-014)

### Plano e pagamento em páginas (por último — R-07)

- [ ] T041 [US4] Extrair o corpo de `frontend/src/components/PlanChangeModal.tsx` para `frontend/src/components/PlanChangeFlow.tsx` (passos internos em estado local, sem dados de cartão no endereço nem em `state`), criar `frontend/src/pages/PlanChangePage.tsx` para `/company/plan/change?plan&period[&origin=signup]` dentro do `BillingProvider`; cobrança PIX/boleto criada → `navigate(paths.planPayment(id), {replace:true})`; modo boas-vindas ao concluir → `paths.app()` com `focusPlanNotice`; remover o modal; migrar `frontend/src/components/__tests__/PlanChangeModal.test.tsx` para `frontend/src/pages/__tests__/PlanChangePage.test.tsx`
- [ ] T042 [US4] Criar `frontend/src/pages/PlanPaymentPage.tsx` (`/company/plan/payments/:paymentId`: mostra a cobrança existente — PIX, boleto/PDF ou cartão para pagar — sem criar outra; não encontrada/paga → `/company/plan`) e `frontend/src/pages/PlanPayShortcut.tsx` (`/company/plan/pay`: resolve a cobrança pendente e faz `replace`), ambos no `BillingProvider`; o "Pagar" de `frontend/src/components/PlanBillingBlocks.tsx` (`PendingPaymentCard`) e de `frontend/src/components/PaymentsList.tsx` navegam para `paths.planPayment(id)`; testes em `frontend/src/pages/__tests__/PlanPaymentPage.test.tsx` (recarregar não chama criação de cobrança)
- [ ] T043 [US4] Criar `frontend/src/pages/BillingProfilePage.tsx` (`/company/plan/billing`, `BillingProfileForm`) e `frontend/src/pages/PaymentMethodPage.tsx` (`/company/plan/payment-method`, `CardCheckout`), ambos no `BillingProvider`, tirando os modais de `BillingProfileCard` e `RenewalMethod` em `frontend/src/components/PlanBillingBlocks.tsx`; toasts e `loadOverview` como hoje; testes em `frontend/src/pages/__tests__/BillingProfilePage.test.tsx` e `PaymentMethodPage.test.tsx`
- [ ] T044 [US4] Atualizar `frontend/src/pages/PlanPage.tsx`: remover o estado de modal (`openPay`/`openRenewal`/`openFree` e a ponte de T007/T012 que abria o modal pelas rotas `/company/plan/change` e `/company/plan/pay`) — os botões navegam para as rotas de T041–T043 com `state.from`; registrar as rotas em `frontend/src/routes.tsx` (`/company/plan/*`, acesso da seção 1 do contrato, `PlanPageUnavailable` na falha de download)
- [ ] T045 [US4] Em `frontend/vite.config.ts` incluir `PlanChangePage`, `PlanPaymentPage`, `PlanPayShortcut`, `BillingProfilePage`, `PaymentMethodPage` em `ONLINE_ONLY_PAGES` e `PlanChangeFlow` (e demais extraídos de pagamento) em `PAYMENT_MODULES`; incluir os arquivos novos em `frontend/src/__tests__/neutrality.test.ts`; adicionar teste de que nenhum dado de cartão aparece em `location` (path, search, hash, state) durante o fluxo
- [ ] T046 [US4] Rodar `npx tsc -b`, `npm test`, `npm run build`, `npm run check:pwa` e `npm run lint`; registrar o precache em "Medições"; se passar de 900 KiB, parar e reportar

**Checkpoint**: todas as histórias entregues.

---

## Phase 7: Polish & Cross-Cutting Concerns

- [ ] T047 [P] `analyst`: criar `docs/ROUTES.md` com o mapa de rotas (seção 1 do contrato), a equivalência dos antigos (seção 2), parâmetros, PWA e links do servidor; referenciar no `README.md` se houver índice de docs
- [ ] T048 [P] `ux-designer`: atualizar os `href` de `docs/design/screens/*.html`, `docs/design/emails/*` e as citações de rotas em `docs/design/components.md`/`docs/design/REVIEW.md` para os endereços novos (specs antigas `specs/001`–`008` não mudam)
- [ ] T049 Rodar as buscas de regressão de `specs/009-rotas-por-pagina/quickstart.md` (frontend e backend) e confirmar zero ocorrências fora dos arquivos de legado
- [ ] T050 Rodar `dotnet test backend/Pontua.Tests` e, no frontend, `npx tsc -b`, `npm test`, `npm run build`, `npm run check:pwa`, `npm run lint`; registrar resultados finais em "Medições"
- [ ] T051 Executar o roteiro manual de `specs/009-rotas-por-pagina/quickstart.md` (seção 2) em homologação (`docker compose` via WSL), incluindo links reais de e-mail antigos e o PWA instalado antes da mudança

---

## Medições

| Etapa | Precache (KiB) | `index-*.js` (kB) | Observação |
|---|---|---|---|
| Linha de base (T001) | 898,2 (check:pwa; vite: 78 entradas, 897,34) | 531,21 (gzip 168,17) | `check:pwa` ok |
| Após US1 (T016) | 887,9 (check:pwa; vite: 77 entradas, 887,01) | 526,97 (gzip 167,32) | 1ª medição estourou (900,6 KiB; `index` 534,13 kB). Medido por módulo (sourcemap): `pt-BR.json` inteiro no `index` (61 KiB, `plano` 10,4). Economia de 12,7 KiB: textos só da tela/troca de plano (`card`, `page`, `history`, `modal`, `toasts`, `toggle`, `simulated`) para `i18n/plano.pt-BR.json`, carregado só pelas telas online (~7 KiB no `index`), e `InvitePage` fora do precache (5,6 KiB; aceite de convite exige conexão). Teto inalterado |
| Após US2 (T028) | 889,4 (check:pwa; vite: 77 entradas, 888,49) | 528,48 (gzip 167,98) | `LegacyRedirect` (0,3 KiB) e `legacy` (3,4 KiB) fora do `sw.js`; na casca só `routes/legacyEntry.ts` (padrões + raiz `?aba`/`?acao`, +1,5 kB). Folga ~10,6 KiB |
| Após US4 (T046) | | | |
| Final (T050) | | | |

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**: sem dependências.
- **Foundational (Phase 2)**: depois do Setup; bloqueia todas as histórias.
- **US1 (Phase 3)**: depois da Fase 2.
- **US2 (Phase 4)**: frontend depois da US1 (usa a árvore nova e `paths`); **backend (T025–T027) pode
  começar logo após a Fase 2**, em paralelo à US1.
- **US3 (Phase 5)**: depois da US1 (rota `/app/:tab?` de T007).
- **US4 (Phase 6)**: depois da US1; T033 (design) pode começar já na Fase 2; plano/pagamento (T041–T045)
  por último.
- **Polish (Phase 7)**: depois das histórias desejadas; T047/T048 podem começar após o contrato.

### Within Each User Story

- Testes da história escritos junto e verdes ao final da história.
- `routes.tsx` é arquivo compartilhado: T007, T021, T040 e T044 são sequenciais.
- `TeamDetailPage.tsx` é tocado por T036–T039: aplicar as alterações dessas tarefas nesse arquivo em
  sequência (o resto de cada tarefa é paralelo).
- `vite.config.ts`: T014 → T022 → T045 em sequência.

### Parallel Opportunities

- Fase 2: T003 e T004.
- US1: T005, T006, T010, T011, T012, T013 (arquivos distintos) após T007–T009.
- US2: T017, T018, T024, T025, T026 em paralelo; backend inteiro em paralelo com o frontend.
- US4: T035–T039 em paralelo (exceto o trecho em `TeamDetailPage.tsx`); T033 em paralelo com US1–US3.
- Polish: T047 e T048.

---

## Parallel Example: User Story 2

```text
react-developer:  T017 legacy.test.ts  |  T018 LegacyRedirect.test.tsx  |  T024 invite.ts
dotnet-developer: T025 INVITE_PATH/RESET_PATH  |  T026 templates de e-mail  →  T027 testes
```

## Parallel Example: User Story 4

```text
ux-designer (antes): T033 FormPageLayout + páginas de plano/pagamento
react-developer:     T034 → { T035 marcação manual | T036 equipe | T037 membros da equipe | T038 convite | T039 cargo } → T040 → T041 → T042 → T043 → T044 → T045 → T046
```

---

## Implementation Strategy

### MVP First (US1 + US2)

1. Fases 1 e 2.
2. US1 (endereços novos) + US2 (antigos e e-mails) — **publicar só as duas juntas**: US1 sozinha
   quebraria links antigos.
3. Validar com a matriz de acesso, os testes de legado e o roteiro manual (itens 1–5 e 8–9).

### Incremental Delivery

1. MVP (US1 + US2) → deploy.
2. US3 (abas) → deploy.
3. US4 em partes: formulários comuns (T034–T040) → deploy; plano/pagamento (T041–T046) → deploy.
4. Polish.

### Agent Strategy

- `react-developer`: Fases 2, 3, 4 (frontend), 5, 6 (exceto T033).
- `dotnet-developer`: T025–T027.
- `ux-designer`: T033, T048.
- `analyst`: T047.
- Sessão principal: coordenação, revisão, T001/T049–T051 (medições, buscas e roteiro, via agentes
  quando exigirem rodar comandos no frontend/backend), atualização deste arquivo.
