# Tasks: Planos de assinatura

**Input**: Design documents from `/specs/004-planos-assinatura/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/api.md, contracts/ui-routes.md, quickstart.md

**Tests**: incluídos. O plano exige xUnit no backend (limites, troca de plano, virada de
período e concorrência contra PostgreSQL, SC-001) e Vitest + vitest-axe no frontend (Princípio IX).

**Agentes (Princípio VIII)** — cada tarefa indica o executor:
- 🎨 `ux-designer`: só `docs/design/` (nunca `.tsx`).
- 🟣 `dotnet-developer`: todo `backend/` (skills `dotnet-architecture`, `dotnet-fluent-validation`, `dotnet-test`).
- ⚛️ `react-developer`: todo `frontend/` (skills `react-architecture`, `react-modal`, `react-alert`).
- 📄 sessão principal: `specs/`, `.specify/`, `CLAUDE.md`, `.env.example`, `docker-compose.yml`.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: pode rodar em paralelo (arquivos diferentes, sem dependência pendente)
- **[Story]**: história da spec (US1…US4)

## Path Conventions

- Backend: `backend/Pontua.{DTO,Infra.Interfaces,Domain,Infra,Application,API,Tests}/…`
- Frontend: `frontend/src/{types,Services,Contexts,hooks,components,pages,i18n}/…`; testes em
  `__tests__/` ao lado do código; textos só em `frontend/src/i18n/pt-BR.json`.
- Design: `docs/design/` (mockups em `docs/design/screens/` com `mockup.css`/`tokens.css`).
- Fonte da verdade de DTOs, rotas, códigos de erro e mensagens: `specs/004-planos-assinatura/contracts/api.md`.

---

## Phase 1: Setup — Design 🎨 `ux-designer` (bloqueia as telas; roda em paralelo com o backend)

- [X] T001 🎨 Especificar em `docs/design/components.md` (nova seção "Planos — feature 004") os componentes de `contracts/ui-routes.md`: `PlanCard` (limites, preço mensal/anual, "equivale a R$ X/mês", selo "Plano atual", ações Fazer upgrade/Mudar para este plano/Mudar para anual|mensal), `BillingPeriodToggle` (radiogroup com setas, "economize X%"), `PlanUsage` (texto + barra opcional, "· N vagas em convites", "ilimitado"), `UpgradeLink` (variante responsável e variante "Fale com o responsável"), `PlanLimitError` (mensagem em linha com `role="alert"`), `OverLimitBanner`, faixa "Pagamento simulado" e `PlanChangeModal` (resumo, quando vale, downgrade bloqueado com links) — com estados padrão/foco/desabilitado/carregando/erro/offline
- [X] T002 [P] 🎨 Criar `docs/design/screens/plan.html` com `/empresa/plano` em 360 px e 1280 px: responsável no Grátis; responsável no Equipe anual com troca agendada ("Muda para Grátis em …" + Cancelar); não responsável (sem ações); modal de upgrade; modal de downgrade bloqueado; histórico recolhível (depende de T001)
- [X] T003 [P] 🎨 Criar `docs/design/screens/plan-limits.html` com os estados de limite em 360 px: `/empresa/equipes` no Grátis (estado vazio + upgrade) e no limite (botão desabilitado com motivo); `/empresa/convites` com o campo "Quantas pessoas podem usar este convite", uso, sem vagas e status "Esgotado" na lista; reativar membro recusado; aceite de convite recusado (visão do convidado); `OverLimitBanner` em `/empresa` (depende de T001)
- [X] T004 🎨 Atualizar `docs/design/screens/index.html` com links para `plan.html` e `plan-limits.html` e registrar a revisão de contraste/foco das peças novas em `docs/design/REVIEW.md` (depende de T002, T003)

---

## Phase 2: Foundational (bloqueia todas as histórias)

**Purpose**: schema, catálogo, assinatura, carga do Grátis, trava, envelope de erro com
`codigo`, gateway simulado e tipos do frontend.

### 2a. Backend 🟣 `dotnet-developer`

- [X] T005 [P] 🟣 Criar os enums `PlanCode` (Free=0, Team=1, Business=2, Unlimited=3), `BillingPeriod` (Monthly=1, Yearly=12), `PlanChangeKind` (Initial, Upgrade, PeriodChange, DowngradeScheduled, DowngradeCanceled, DowngradeApplied, Renewal) e `PaymentResult` (NotApplicable, Approved, Declined) em `backend/Pontua.Domain/Enums/`
- [X] T006 [P] 🟣 Criar `PlanDefinition` (record: Code, Name, Order, MaxTeams `int?`, MaxMembers `int?`, MonthlyCents, YearlyCents, YearlyDiscountPercent calculado) em `backend/Pontua.Domain/Models/PlanDefinition.cs` e `PlanCatalog` estático com os 4 planos e valores de `data-model.md` (`Get(code)`, `All`, `PriceCents(code, period)`) em `backend/Pontua.Domain/Services/PlanCatalog.cs` (depende de T005)
- [X] T007 [P] 🟣 Criar as entidades `CompanySubscription` (campos de `data-model.md` › `company_subscriptions`, com `HasScheduledChange`) e `PlanChange` (campos de `plan_changes`) em `backend/Pontua.Domain/Models/`; adicionar `MaxUses` (int, padrão 1) em `backend/Pontua.Domain/Models/Invitation.cs` (depende de T005)
- [X] T008 🟣 Configurar em `backend/Pontua.Infra/Context/PontuaContext.cs` os DbSets `CompanySubscriptions` e `PlanChanges` (snake_case, `ClientSetNull`, índice único `company_id` em `company_subscriptions`, índice `(company_id, created_at desc)` em `plan_changes`, FKs `fk_company_company_subscription`, `fk_user_company_subscription_scheduled`, `fk_company_plan_change`, `fk_user_plan_change`, `payment_reference` varchar(100)) e `invitations.max_uses` int not null default 1 com check `max_uses between 1 and 500` (depende de T007)
- [X] T009 🟣 Gerar a migration `AddSubscriptionPlans` em `backend/Pontua.Infra/Migrations/` com `dotnet tool run dotnet-ef migrations add` e editar o `Up` para: (1) inserir uma assinatura Grátis e um `plan_changes` `Initial` por empresa existente (SQL de `data-model.md` › Migração de dados); (2) atualizar `invitations.max_uses` = `accepted_count + 1` para convites ativos (`revoked_at is null and expires_at > now`) e `greatest(accepted_count, 1)` para os demais (depende de T008)
- [X] T010 [P] 🟣 Criar `ISubscriptionRepository` em `backend/Pontua.Infra.Interfaces/Repository/` (`GetForUpdateAsync(companyId)` — exige transação aberta, `GetAsync`, `InsertAsync`, `UpdateAsync`, `InsertChangeAsync`, `ListChangesAsync(companyId, take)`, `CountActiveMembersAsync`, `SumReservedSeatsAsync(companyId, utcNow, excludeInvitationId?)`, `CountActiveTeamsAsync`) e implementar em `backend/Pontua.Infra/Repository/SubscriptionRepository.cs`, com `GetForUpdateAsync` via `FromSqlInterpolated("SELECT * FROM company_subscriptions WHERE company_id = {id} FOR UPDATE")` e erro `InvalidOperationException` fora de transação, como em `NsrAllocator.cs` (depende de T008)
- [X] T011 [P] 🟣 Criar `IPaymentGatewayAppService` (`ChargeAsync(PaymentRequest{CompanyId, Plan, BillingPeriod, AmountCents}) → PaymentResponse{Approved, Reference, Message}`, `Mode` = "simulated") em `backend/Pontua.Infra.Interfaces/AppServices/` e `SimulatedPaymentGatewayAppService` em `backend/Pontua.Infra/AppServices/` lendo `IOptions<PaymentSettings>` (`SimulatedResult`: `approve` padrão | `decline`; referência `sim-{guid}`); `PaymentSettings` em `backend/Pontua.Domain/Models/PaymentSettings.cs` ou local equivalente seguindo o padrão de settings existente
- [X] T012 [P] 🟣 Envelope de erro: adicionar `Codigo` (`codigo`, string opcional, omitido quando nulo) e `Gap` (`gap`, `DowngradeGapInfo?`, omitido quando nulo) em `backend/Pontua.DTO/ErrorResult.cs`; criar `PlanLimitException : BusinessRuleException` com `Code` e `Gap` em `backend/Pontua.Domain/Exceptions/DomainExceptions.cs`; preencher os campos em `ToErrorResult` de `backend/Pontua.API/Extensions/ControllerErrorExtensions.cs`
- [X] T013 [P] 🟣 Criar os DTOs de `contracts/api.md` em `backend/Pontua.DTO/Plans/` (`PlanOverview`, `PlanCatalogItem`, `SubscriptionInfo`, `ScheduledChangeInfo`, `PlanUsageInfo`, `PlanLimitsInfo`, `PlanChangeInsertInfo`, `PlanChangeResult`, `PlanChangeInfo`, `DowngradeGapInfo`, `CompanyPlanSummary`) com `[JsonPropertyName]` camelCase e enums como string camelCase (`free`, `team`, `business`, `unlimited`; `monthly`, `yearly`)
- [X] T014 🟣 Criar `ISubscriptionService` em `backend/Pontua.Domain/Interfaces/` e `SubscriptionService` em `backend/Pontua.Domain/Services/` com, nesta fase: `CreateFreeAsync(companyId, now)` (assinatura Grátis + `Initial`), `EnsureCurrentAsync(subscription, now)` só com renovação simples (laço enquanto `current_period_end <= now`: cobra pelo gateway, grava `Renewal`, avança o período por `AddMonths(1|12)`), `GetUsageAsync(companyId)` e `EffectiveLimits(subscription)` (mínimo entre plano atual e agendado; `null` = ilimitado); registrar `ISubscriptionRepository`, `ISubscriptionService`, `IPaymentGatewayAppService` e `PaymentSettings` (`Payment` section) em `backend/Pontua.Application/Startup.cs`; adicionar `"Payment": { "SimulatedResult": "approve" }` em `backend/Pontua.API/appsettings.json` (depende de T006, T010, T011)
- [X] T015 [P] 🟣 Testes em `backend/Pontua.Tests/Domain/PlanCatalogTests.cs`: 4 planos na ordem, limites e preços de `data-model.md`, desconto anual 16,7/20/25, preço por colaborador decrescente (depende de T006)

### 2b. Frontend ⚛️ `react-developer` (depende de T012/T013 — contrato)

- [X] T016 ⚛️ Tipos e erro: criar `frontend/src/types/plan.ts` (`PlanCode`, `BillingPeriod`, `PlanCatalogItem`, `PlanOverview`, `CompanyPlanSummary`, `PlanChangeResult`, `PlanChangeInfo`, `DowngradeGap`); adicionar `plan: CompanyPlanSummary` ao tipo da empresa e `maxUses`/status `used` ao tipo de convite em `frontend/src/types/`; expor `codigo` e `gap` do envelope de erro no erro lançado por `frontend/src/Services/apiClient.ts` (sem quebrar os consumidores atuais) e criar o helper `isPlanLimitError(err)` 

**Checkpoint**: migration aplica, toda empresa tem assinatura Grátis, `dotnet test` e `npm test` verdes.

---

## Phase 3: User Story 1 - Limites do plano são respeitados (Priority: P1) 🎯 MVP

**Goal**: criar equipe, gerar/aceitar convite e reativar membro respeitam o limite do plano;
a recusa explica o limite e oferece upgrade (responsável) ou orienta a falar com o responsável.

**Independent Test**: empresa no Grátis com 10 membros (ou 8 + convite de 2 vagas): criar
equipe e gerar convite são recusados com a mensagem do limite e o link de upgrade (quickstart 2–7).

### Tests for User Story 1 🟣

- [X] T017 [P] [US1] 🟣 Testes em `backend/Pontua.Tests/Domain/PlanLimitGuardTests.cs` cobrindo a tabela de `data-model.md` › Regras de checagem: Grátis recusa equipe (`plan_limit_teams`, "Seu plano não permite criar equipes."); Equipe com 5 equipes recusa a 6ª ("Seu plano permite até 5 equipes."); limite exato 29/30 permite e 30/30 recusa; convite com `maxUses` maior que as vagas livres recusa; vagas reservadas contam; aceite desconta as vagas do próprio convite; Ilimitado nunca recusa; membro desativado e equipe excluída não contam
- [X] T018 [P] [US1] 🟣 Testes de integração dos serviços em `backend/Pontua.Tests/Domain/TeamServiceTests.cs`, `InvitationServiceTests.cs` e `MemberServiceTests.cs`: criação de equipe, geração de convite (com `maxUses` 0/501 → 400), aceite (convite esgotado → 422 "Este convite já foi usado por todas as pessoas previstas.", status `used`) e reativação recusados por limite com `PlanLimitException` e código correto; ações de FR-011 (incluir colaborador existente, remover, desativar, excluir equipe, revogar) continuam permitidas acima do limite
- [X] T019 [P] [US1] 🟣 Teste de concorrência contra PostgreSQL real em `backend/Pontua.Tests/Integration/PlanLimitConcurrencyTests.cs` (mesmo mecanismo de banco dos testes de integração existentes em `backend/Pontua.Tests/Integration/`; pular com `Skip` quando o banco não estiver disponível): 10 aceites simultâneos de usuários diferentes com 1 vaga livre → exatamente 1 sucesso e 9 `PlanLimitException` (SC-001)

### Implementation for User Story 1

- [X] T020 [US1] 🟣 Criar `PlanLimitGuard` em `backend/Pontua.Domain/Services/PlanLimitGuard.cs` com `EnsureCanAddTeamAsync(companyId)`, `EnsureCanAddMembersAsync(companyId, seats)` e `EnsureCanAcceptAsync(companyId, invitation)`: exige transação aberta, trava com `GetForUpdateAsync`, chama `EnsureCurrentAsync`, calcula uso e limites efetivos e lança `PlanLimitException` com códigos e mensagens de `contracts/api.md` (variante "A troca agendada para o plano {nome} permite até {n} colaboradores." quando o limite vem do agendamento; mensagem do convidado no aceite); registrar em `backend/Pontua.Application/Startup.cs` (depende de T014)
- [X] T021 [US1] 🟣 Integrar o guard: `TeamService.CreateAsync` em `backend/Pontua.Domain/Services/TeamService.cs` e `MemberService.ReactivateAsync` em `MemberService.cs` passam a abrir transação (`IUnitOfWork`) e chamar o guard antes de gravar; `InvitationService.AcceptAsync` chama `EnsureCanAcceptAsync` logo após `BeginTransactionAsync` e recusa convite esgotado; `InvitationService.CreateAsync` valida `maxUses` e chama `EnsureCanAddMembersAsync(maxUses)` em transação (depende de T020)
- [X] T022 [US1] 🟣 Convite com vagas: `MaxUses` em `backend/Pontua.DTO/Invitations/InvitationInsertInfo.cs` (padrão 1) e `InvitationInfo`; validador FluentValidation 1–500 em `backend/Pontua.Domain/Validators/`; status `used` (prioridade revoked > expired > used > active) no cálculo de status e no filtro `status=used` em `InvitationService.cs`/`InvitationRepository.cs`; `GET /api/invitations/{token}` devolve `used` (depende de T021)
- [X] T023 [US1] 🟣 `CompanyInfo.Plan` (`CompanyPlanSummary`: código, nome, limites efetivos, uso, `overLimit`, `scheduledChange`) em `backend/Pontua.DTO/Companies/CompanyInfo.cs`, montado em `CompanyService.BuildInfoAsync` (`backend/Pontua.Domain/Services/CompanyService.cs`) com `EnsureCurrentAsync` numa transação curta (depende de T014)
- [X] T024 [P] [US1] ⚛️ Criar `frontend/src/components/UpgradeLink.tsx` (responsável → link "Fazer upgrade" para `/empresa/plano`; demais → "Fale com o responsável pela empresa para aumentar o limite."), `frontend/src/components/PlanUsage.tsx` (texto acessível + barra opcional) e `frontend/src/components/PlanLimitError.tsx` (mensagem do 422 em linha com `role="alert"` + `UpgradeLink`) conforme `docs/design/components.md` (depende de T001, T016)
- [X] T025 [US1] ⚛️ `frontend/src/pages/TeamsPage.tsx`: `PlanUsage` de equipes (responsável); no Grátis, estado vazio "Seu plano não permite criar equipes" + `UpgradeLink` no lugar de "Nova equipe"; no limite, botão desabilitado com motivo visível; 422 `plan_limit_teams` → `PlanLimitError`; e em `frontend/src/components/TeamsView.tsx` o link "Criar equipes" vira `UpgradeLink` quando `company.plan.limits.maxTeams === 0` (depende de T024, T003)
- [X] T026 [US1] ⚛️ `frontend/src/pages/InvitationsPage.tsx`: `PlanUsage` (gerente e responsável); campo "Quantas pessoas podem usar este convite" (1 até vagas livres, padrão 1) enviado como `maxUses` por `frontend/src/Services/invitationService.ts`; sem vagas → formulário desabilitado + `UpgradeLink`; lista com "N de M usos" e status "Esgotado"; 422 → `PlanLimitError` (depende de T024, T003)
- [X] T027 [US1] ⚛️ `frontend/src/pages/MembersPage.tsx` com `PlanUsage` de colaboradores (responsável) e `frontend/src/pages/MemberDetailPage.tsx` tratando 422 `plan_limit_members` na reativação com `PlanLimitError`; página de aceite de convite (`frontend/src/pages/InvitationPage.tsx` ou equivalente da rota do convite) mostrando a mensagem do convidado (sem link de upgrade) e o status "Esgotado" (depende de T024, T003)
- [X] T028 [P] [US1] ⚛️ Textos novos em `frontend/src/i18n/pt-BR.json` (namespace `plano`: limites, uso, upgrade; ajustes em `equipes`, `convites`, `membros`) e testes Vitest + vitest-axe em `frontend/src/components/__tests__/` e `frontend/src/pages/__tests__/` para `UpgradeLink` (as duas variantes), `PlanUsage`, `TeamsPage` no Grátis, `InvitationsPage` sem vagas e com `maxUses`, reativação recusada (depende de T025–T027)

**Checkpoint**: quickstart 2–7 passam; recusas mostram motivo e caminho de upgrade (SC-002).

---

## Phase 4: User Story 2 - Fazer upgrade (Priority: P1)

**Goal**: o responsável vê os planos, escolhe plano maior (ou mensal → anual), confirma o
pagamento simulado e ganha os novos limites na hora.

**Independent Test**: no Grátis, escolher Equipe anual, confirmar e criar uma equipe em
seguida (quickstart 8, 9, 16).

### Tests for User Story 2 🟣

- [X] T029 [P] [US2] 🟣 Testes em `backend/Pontua.Tests/Domain/SubscriptionServiceTests.cs` (upgrade): Grátis → Equipe anual aprovado vale já, vigência +12 meses, `plan_changes` `Upgrade` 39900 `Approved`; mensal → anual do mesmo plano é `PeriodChange` imediato; gateway recusando → 422 `payment_declined`, assinatura intacta, histórico `Declined`; mesmo plano e periodicidade → 400 campo `plan`; `billingPeriod` ausente para plano pago → 400; não responsável → 403; upgrade cancela troca agendada; `GET plan` retorna catálogo, assinatura, uso, limites, `overLimit`, `canManage` e `paymentMode = simulated`

### Implementation for User Story 2

- [X] T030 [US2] 🟣 Em `SubscriptionService`: `GetOverviewAsync(companyId, userId)` (membro ativo; `EnsureCurrentAsync` em transação curta; datas `YYYY-MM-DD` no fuso da empresa via `ICompanyClock`) e `ChangeAsync(companyId, userId, PlanChangeInsertInfo)` com a classificação de `contracts/api.md` para os casos de upgrade e mensal → anual (trava, cobra via `IPaymentGatewayAppService`, grava `plan_changes`, atualiza assinatura, limpa agendamento; recusa grava só histórico e lança `PlanLimitException` com `payment_declined`); `ListHistoryAsync` (responsável, máx. 50, nome de quem trocou); validador `PlanChangeInsertInfoValidator` em `backend/Pontua.Domain/Validators/` (depende de T014, T013)
- [X] T031 [US2] 🟣 Criar `backend/Pontua.API/Controllers/PlanController.cs` (`[Authorize]`, rotas `GET /api/companies/{companyId}/plan`, `POST …/plan/change`, `GET …/plan/history`; `catch (DomainException) → DomainError`, `catch (Exception) → 500`) e exemplos em `backend/Pontua.API/Pontua.API.http` (depende de T030)
- [X] T032 [P] [US2] ⚛️ Entidade `plan` pela skill `react-architecture`: `frontend/src/Services/planService.ts` (getOverview, change, cancelScheduled, getHistory), `frontend/src/Contexts/PlanContext.tsx` (registrado em `frontend/src/main.tsx`), `frontend/src/hooks/usePlan.ts`; após troca aplicada, recarregar a empresa ativa (`company.plan`) (depende de T016, T031)
- [X] T033 [US2] ⚛️ Criar `frontend/src/pages/PlanPage.tsx` (rota `/empresa/plano` em `frontend/src/routes.tsx`) com `frontend/src/components/PlanCard.tsx`, `frontend/src/components/BillingPeriodToggle.tsx` e `frontend/src/components/PlanChangeModal.tsx` (skill `react-modal`) conforme `docs/design/screens/plan.html`: faixa "Pagamento simulado: nenhuma cobrança é feita.", plano atual com "Renova em", uso, cartões com preços formatados em BRL (`Intl.NumberFormat`), confirmação com valor e "vale agora"; toasts de `contracts/ui-routes.md` (skill `react-alert`); não responsável sem ações e com "Só o responsável pela empresa pode trocar o plano."; offline com "Conecte-se para ver e trocar o plano"; histórico recolhível (responsável) (depende de T032, T002)
- [X] T034 [US2] ⚛️ Item "Plano" (com o nome do plano atual) em `frontend/src/pages/CompanyPage.tsx` para todos os membros (depende de T033)
- [X] T035 [P] [US2] ⚛️ Textos de `plano` em `frontend/src/i18n/pt-BR.json` e testes Vitest + vitest-axe em `frontend/src/pages/__tests__/PlanPage.test.tsx`: responsável faz upgrade (mock do service), pagamento recusado mostra erro, não responsável sem ações, `BillingPeriodToggle` operável por teclado, preços anual/mensal corretos (depende de T033)

**Checkpoint**: quickstart 8, 9 e 16 passam; upgrade em ≤ 3 toques a partir do `UpgradeLink` (SC-003).

---

## Phase 5: User Story 4 - Empresas existentes e novas começam no Grátis (Priority: P1)

**Goal**: migração e criação de empresa colocam todas no Grátis; empresas acima do limite
continuam operando e o responsável vê o aviso de limite excedido.

**Independent Test**: empresa com 2 equipes e 15 membros no Grátis continua marcando ponto e
aprovando, não cria equipe nem convite, e o responsável vê `OverLimitBanner` (quickstart 1, 18).

### Tests for User Story 4 🟣

- [X] T036 [P] [US4] 🟣 Testes em `backend/Pontua.Tests/Domain/CompanyServiceTests.cs`: `CreateAsync` cria assinatura Grátis e `plan_changes` `Initial` na mesma transação; `GET companies/{id}` traz `plan.overLimit = true` com 2 equipes/15 membros no Grátis; nessa empresa, marcar ponto, aprovar marcação e incluir colaborador existente na equipe continuam funcionando (FR-011)

### Implementation for User Story 4

- [X] T037 [US4] 🟣 `CompanyService.CreateAsync` em `backend/Pontua.Domain/Services/CompanyService.cs` chama `SubscriptionService.CreateFreeAsync` dentro da transação de criação da empresa; `overLimit` calculado contra o plano **atual** (não o efetivo) em `CompanyPlanSummary` e `PlanOverview` (depende de T023)
- [X] T038 [US4] ⚛️ Criar `frontend/src/components/OverLimitBanner.tsx` (responsável; "Sua empresa está acima do limite do plano {nome}." + uso + `UpgradeLink`) e exibir no topo de `frontend/src/pages/CompanyPage.tsx` quando `company.plan.overLimit`; teste Vitest + vitest-axe em `frontend/src/components/__tests__/OverLimitBanner.test.tsx` (depende de T024, T003)
- [X] T039 [US4] 🟣 Validar a migration `AddSubscriptionPlans` num banco com dados das features 001–003 (homologação via WSL: `MSYS_NO_PATHCONV=1 wsl --cd /mnt/c/repos/pontua -e docker compose up -d db`, `dotnet ef database update`): toda empresa com assinatura Grátis e `Initial`, convites ativos com `max_uses = accepted_count + 1` (quickstart 1) (depende de T009)

**Checkpoint**: quickstart 1 e 18 passam (SC-004).

---

## Phase 6: User Story 3 - Baixar de plano (Priority: P2)

**Goal**: downgrade (e anual → mensal) só com a empresa dentro do destino; fica agendado para o
fim do período, pode ser cancelado, limita cadastros até lá e é aplicado na virada.

**Independent Test**: no Empresa com 7 equipes e 40 colaboradores, escolher Equipe → recusa com
"Exclua 2 equipes e desative 10 colaboradores…"; reduzir → agendado; cancelar → volta (quickstart 10–15).

### Tests for User Story 3 🟣

- [X] T040 [P] [US3] 🟣 Testes em `backend/Pontua.Tests/Domain/SubscriptionServiceTests.cs` (downgrade): fora dos limites → 422 `plan_downgrade_blocked` com `gap` correto (equipes, colaboradores considerando vagas em convites, `seatsInInvitations`) e mensagem citando convites quando houver; dentro → `scheduled` em `current_period_end`, `DowngradeScheduled`, limites efetivos = mínimo; agendar outro plano menor substitui; cancelar → `DowngradeCanceled`, idempotente (204 sem agendamento); anual → mensal agendado; nada é desativado automaticamente
- [X] T041 [P] [US3] 🟣 Testes de virada de período com `IClock` falso em `backend/Pontua.Tests/Domain/SubscriptionServiceTests.cs`: agendamento para Grátis aplicado na primeira chamada após o fim (`DowngradeApplied`, sem cobrança, sem vigência); agendamento para plano pago cobra o novo plano; destino pago recusado → Grátis se couber, senão renova o atual; sem agendamento → `Renewal` a partir do fim anterior; vários períodos vencidos → um registro por período; guard com agendamento usa a mensagem da troca agendada

### Implementation for User Story 3

- [X] T042 [US3] 🟣 Em `SubscriptionService.ChangeAsync`: casos de plano menor e anual → mensal (calcula `DowngradeGapInfo` de `data-model.md`; fora → `PlanLimitException` `plan_downgrade_blocked` com `Gap` e mensagem "Exclua N equipes e desative M colaboradores para mudar para o plano {nome}." com variação para convites; dentro → grava agendamento e `DowngradeScheduled`, substituindo o anterior); `CancelScheduledAsync(companyId, userId)` (responsável, idempotente, `DowngradeCanceled`); completar `EnsureCurrentAsync` com a aplicação do agendamento conforme T041 (depende de T030)
- [X] T043 [US3] 🟣 Rota `POST /api/companies/{companyId}/plan/scheduled-change/cancel` (204) em `backend/Pontua.API/Controllers/PlanController.cs` e exemplo em `Pontua.API.http` (depende de T042)
- [X] T044 [US3] ⚛️ Em `frontend/src/pages/PlanPage.tsx` e `PlanChangeModal.tsx`: ação "Mudar para este plano"/"Mudar para mensal" com "vale em DD/MM/AAAA"; 422 `plan_downgrade_blocked` mostra o `gap` com links para `/empresa/equipes`, `/empresa/membros` e `/empresa/convites` (quando `seatsInInvitations > 0`); bloco "Muda para {plano} em DD/MM/AAAA" + "Cancelar mudança"; toasts "Mudança agendada…"/"Mudança cancelada." (depende de T033, T043, T002)
- [X] T045 [P] [US3] ⚛️ Testes Vitest + vitest-axe em `frontend/src/pages/__tests__/PlanPage.test.tsx` para downgrade bloqueado (gap e links), downgrade agendado e cancelamento (depende de T044)

**Checkpoint**: quickstart 10–15 passam (SC-005).

---

## Phase 7: Polish & Cross-Cutting Concerns

- [X] T046 [P] 📄 Registrar `Payment__SimulatedResult` (opcional, `approve`|`decline`, padrão `approve`) na tabela "Variáveis de Ambiente" de `.specify/memory/constitution.md` (com bump de versão PATCH e Sync Impact Report), em `.env.example` (`PAYMENT_SIMULATED_RESULT=approve`) e no serviço `api` de `docker-compose.yml` (`Payment__SimulatedResult: ${PAYMENT_SIMULATED_RESULT:-approve}`)
- [X] T047 [P] 🟣 Conferir `backend/Pontua.API/appsettings.Development.json`, `appsettings.Docker.json` e `appsettings.Production.json` (sem sobrescrever `Payment:SimulatedResult`), anotações Swagger dos endpoints novos e `Pontua.API.http` completo
- [X] T048 [P] ⚛️ Revisar `frontend/src/i18n/pt-BR.json` (zero texto solto no JSX das telas novas) e rodar `npm run lint`, `npm run test` e `npm run build` em `frontend/` sem erros; conferir zoom 200% na `PlanPage`
- [X] T049 🟣 `dotnet build` e `dotnet test` em `backend/` sem erros, incluindo `PlanLimitConcurrencyTests` contra o PostgreSQL de homologação
- [X] T050 🎨 Revisar as telas implementadas contra `docs/design/screens/plan.html` e `plan-limits.html` e registrar ajustes em `docs/design/REVIEW.md`
- [X] T051 📄 Executar o roteiro completo de `specs/004-planos-assinatura/quickstart.md` (1–19) e registrar o resultado no próprio arquivo

---

## Phase 8: Adendo — limite de cargos (US1 e US3)

**Goal**: limite de cargos por plano (Grátis 3, Equipe 10, Empresa 25, Ilimitado sem limite),
cargos arquivados fora do limite, exclusão de cargo que nunca teve colaborador e cargos no gap do
downgrade (spec FR-006a/b/c, FR-007a, FR-018; research R-11 a R-13; contracts › Positions).

**Independent Test**: quickstart 20–30 — empresa no Grátis cria até 3 cargos, o 4º é recusado com
upgrade; excluir cargo sem colaboradores funciona com convite pendente; cargo com ex-membro só
arquiva; arquivado some das escolhas e não conta; desarquivar no limite é recusado; downgrade
Equipe → Grátis com 6 cargos informa `positionsToRemove = 3`.

### Design 🎨 `ux-designer`

- [X] T052 [P] 🎨 Acrescentar a `docs/design/screens/plan-limits.html` (360 px e 1280 px) os estados de cargos de `contracts/ui-routes.md` › Adendo: `/empresa/cargos` com "X de Y cargos", "Novo cargo" bloqueado com motivo + upgrade, alternância Ativos | Arquivados, linha de cargo arquivado (selo "Arquivado", Desarquivar, Excluir); editor de cargo com "Arquivar"/"Excluir", 409 com sugestão de arquivar e modo só leitura de cargo arquivado; modais de confirmação de arquivar e excluir. Em `docs/design/screens/plan.html`, a linha de cargos nos cartões, em "Seu plano" e o passo "Exclua ou arquive N cargos" no downgrade bloqueado; registrar em `docs/design/components.md` §13 e na revisão de contraste de `docs/design/REVIEW.md`

### Tests 🟣

- [X] T053 [P] [US1] 🟣 Testes em `backend/Pontua.Tests/Domain/PlanLimitGuardTests.cs` e `PlanCatalogTests.cs`: `maxPositions` 3/10/25/null; criar cargo recusa com `plan_limit_positions` e "Seu plano permite até 3 cargos." no 4º; arquivado não conta; desarquivar no limite recusa; mensagem da troca agendada para cargos; Ilimitado nunca recusa
- [X] T054 [P] [US1] 🟣 Testes em `backend/Pontua.Tests/Domain/PositionServiceTests.cs`: excluir cargo sem `member_positions` com convites pendentes → 204 e convites/jornadas removidos; excluir cargo com ex-membro → 409 com a mensagem de arquivar; com membro ativo → 422; arquivar com membro vigente hoje ou agendado no futuro → 422; arquivar revoga convites ativos e é idempotente; cargo arquivado recusa renomear, salvar jornada, `POST /invitations` e `PUT /members/{id}/position` com "Este cargo está arquivado."; `ListAsync` filtra `status` active (padrão)/archived/all e expõe `archivedAt`; histórico do membro continua mostrando o nome do cargo arquivado
- [X] T055 [P] [US3] 🟣 Testes em `backend/Pontua.Tests/Domain/SubscriptionServiceTests.cs` e `CompanyServiceTests.cs`: `usage.positions`, `limits.maxPositions` (efetivo com agendamento), `overLimit` por cargos e `gap.positionsToRemove` (Equipe com 6 cargos → Grátis = 3) com a mensagem "… exclua ou arquive 3 cargos …"

### Implementation 🟣 `dotnet-developer`

- [X] T056 [US1] 🟣 `Position.ArchivedAt`/`ArchivedByUserId` em `backend/Pontua.Domain/Models/Position.cs`; Fluent API em `backend/Pontua.Infra/Context/PontuaContext.cs` (FK `fk_user_position_archived` `ClientSetNull`, índice parcial `ix_positions_company_active` em `(company_id) WHERE archived_at IS NULL`); migration `AddPositionArchiving` em `backend/Pontua.Infra/Migrations/` aplicada no `pontua_dev`
- [X] T057 [US1] 🟣 Catálogo e uso: `MaxPositions` em `PlanDefinition`/`PlanCatalog`; `CountActivePositionsAsync` em `ISubscriptionRepository`/`SubscriptionRepository`; `positions`/`maxPositions` em `PlanUsageInfo`, `PlanLimitsInfo`, `PlanCatalogItem`, `CompanyPlanSummary` (`backend/Pontua.DTO/Plans/`); `EffectiveLimits` e `overLimit` com cargos em `SubscriptionService` (depende de T056)
- [X] T058 [US1] 🟣 `PlanLimitGuard.EnsureCanAddPositionAsync` (`plan_limit_positions`, mensagens normal e de troca agendada) e uso em `PositionService.CreateAsync` dentro de transação (depende de T057)
- [X] T059 [US1] 🟣 Em `backend/Pontua.Domain/Services/PositionService.cs`: `ArchiveAsync` (responsável; 422 se há membro com o cargo vigente hoje ou com `effective_from` futuro; revoga convites ativos; idempotente), `UnarchiveAsync` (guard de T058; idempotente), nova regra do `DeleteAsync` (R-12: sem `member_positions` → remove convites e jornadas do cargo e o cargo na mesma transação; com histórico de membro → 409 com a mensagem de arquivar), recusa de cargo arquivado em `UpdateAsync`/`SaveScheduleAsync`, e `ListAsync` com `status`; recusa de cargo arquivado em `InvitationService.CreateAsync` e `MemberService.ChangePositionAsync`; `PositionInfo.ArchivedAt` (`YYYY-MM-DD` no fuso da empresa) (depende de T058)
- [X] T060 [US1] 🟣 Rotas em `backend/Pontua.API/Controllers/PositionsController.cs`: `GET positions?status=`, `POST positions/{id}/archive`, `POST positions/{id}/unarchive` (`[Authorize]`, `DomainError`/500) e exemplos em `backend/Pontua.API/Pontua.API.http` (depende de T059)
- [X] T061 [US3] 🟣 `positionsToRemove` em `DowngradeGapInfo` e no cálculo/mensagem do downgrade bloqueado em `SubscriptionService.ChangeAsync` (singular/plural, "exclua ou arquive") (depende de T057)

### Implementation ⚛️ `react-developer` (depois de T052 e T060/T061)

- [X] T062 [P] [US1] ⚛️ Tipos e serviço: `archivedAt` em `frontend/src/types/position.ts`, `positions`/`maxPositions`/`positionsToRemove` em `frontend/src/types/plan.ts`; `list(status)`, `archive`, `unarchive` em `frontend/src/Services/positionService.ts` (e no context/hook de cargos existente)
- [X] T063 [US1] ⚛️ `frontend/src/pages/PositionsPage.tsx`: `PlanUsage` de cargos (responsável), "Novo cargo" bloqueado no limite com motivo + `UpgradeLink`, 422 `plan_limit_positions` → `PlanLimitError`, alternância Ativos | Arquivados, linha de arquivado com selo e ações Desarquivar/Excluir conforme `docs/design/screens/plan-limits.html` (depende de T062, T052)
- [X] T064 [US1] ⚛️ `frontend/src/pages/PositionEditorPage.tsx`: ações "Arquivar" e "Excluir" com modais de confirmação (`react-modal`), 409 da exclusão mostrando a sugestão de arquivar com o botão, modo só leitura de cargo arquivado com aviso e "Desarquivar"; seletores de cargo do convite (`NewInvitationModal`) e da troca de cargo (`MemberDetailPage`) listando só cargos ativos (depende de T062, T052)
- [X] T065 [US3] ⚛️ Cargos em `PlanCard`, "Seu plano" da `PlanPage`, `PlanUsage`, `OverLimitBanner` e o passo "Exclua ou arquive N cargos" com link para `/empresa/cargos` no `PlanChangeModal` (cálculo no cliente incluído) (depende de T062)
- [X] T066 [P] ⚛️ Textos em `frontend/src/i18n/pt-BR.json` (`cargos`, `plano`) e testes Vitest + vitest-axe em `frontend/src/pages/__tests__/PositionsPage.test.tsx`, `PositionEditorPage.test.tsx`, `PlanPage.test.tsx` e `OverLimitBanner.test.tsx` cobrindo limite, arquivar, desarquivar recusado, excluir 409 e downgrade com cargos; rodar `npm run lint`, `npm run test`, `npm run build` e `npm run check:pwa` (teto de 900 KiB inalterado) (depende de T063–T065)

### Validation

- [X] T067 🟣 `dotnet build` e `dotnet test` em `backend/` com `PONTUA_TEST_DB` (integração incluída), sem falhas
- [X] T068 📄 Reconstruir a homologação (`MSYS_NO_PATHCONV=1 wsl --cd /mnt/c/repos/pontua -e docker compose up -d --build api frontend`) e executar quickstart 20–30, registrando o resultado em `specs/004-planos-assinatura/quickstart.md`
- [X] T069 🎨 Revisar as telas de cargos implementadas contra `plan-limits.html` e registrar ajustes em `docs/design/REVIEW.md`

**Checkpoint**: quickstart 20–30 passam; limites de cargos aplicados sem afetar o histórico.

---

## Dependencies & Execution Order

### Phase Dependencies

- **Phase 1 (Design 🎨)**: sem dependências; em paralelo com a Phase 2a.
- **Phase 2a (Backend foundational 🟣)**: sem dependências; **bloqueia** o backend das histórias.
- **Phase 2b (Frontend foundational ⚛️)**: depende de T012/T013 (contrato).
- **US1 (Phase 3)**: depende da Phase 2; frontend depende de T001/T003.
- **US2 (Phase 4)**: backend depende da Phase 2 (independe de US1); frontend depende de T002 e de T024 (`UpgradeLink` leva à página).
- **US4 (Phase 5)**: depende de T023 (US1) para `company.plan`; T039 só de T009.
- **US3 (Phase 6)**: depende de US2 (T030, T033).
- **Polish (Phase 7)**: depende de todas as histórias.
- **Adendo de cargos (Phase 8)**: depende das Phases 2–6 (já concluídas); dentro dela, design (T052) e backend (T053–T061) em paralelo, frontend (T062–T066) depois, validação (T067–T069) por último.

### Story Order

```text
Phase 1 (🎨) ───────────────────────────────┐
Phase 2a (🟣) → 2b (⚛️) → US1 ─┬→ US4 ───────┼→ Polish
                       └→ US2 ─┴→ US3 ───────┘
```

### Within Each Story

Testes de backend junto/antes da implementação → serviços → controllers → frontend (sempre
depois do mockup) → testes de frontend.

### Parallel Opportunities

- T002/T003 em paralelo entre si e com toda a Phase 2a.
- T005–T007 e T010–T013 em paralelo (arquivos diferentes); T015 assim que T006 existir.
- Backend de US2 (T029–T031) em paralelo com o frontend de US1 (T024–T028).
- Em cada história, os testes `[P]` em paralelo entre si.

---

## Parallel Example: User Story 1

```text
🟣 dotnet-developer:
  T017 PlanLimitGuardTests ║ T018 testes dos serviços ║ T019 concorrência
  T020 PlanLimitGuard → T021 integração → T022 convite com vagas → T023 CompanyInfo.plan
⚛️ react-developer (após T016 e mockups T001/T003):
  T024 componentes → T025 equipes ║ T026 convites ║ T027 membros/aceite → T028 i18n + testes
```

---

## Implementation Strategy

### MVP First

1. Phase 1 em paralelo com a Phase 2.
2. Phase 3 (US1): limites valendo com todas as empresas no Grátis.
3. **Parar e validar** quickstart 1–7. Sem a US2, o "Fazer upgrade" leva a uma rota inexistente:
   não publicar a US1 sozinha em produção.

### Incremental Delivery

1. Setup + Foundational + US1 + US2 + US4 → entrega 1 (limites, upgrade, migração) — a primeira
   publicável.
2. US3 → entrega 2 (downgrade agendado).
3. Polish.

### Execução pelos agentes

- Sessão principal: orquestra, revisa diffs, mantém `specs/`, `.specify/`, `.env.example`,
  `docker-compose.yml` e marca as tarefas `[X]`.
- Um `dotnet-developer` por vez no backend (migration única; `PontuaContext.cs`/`Startup.cs`
  compartilhados); um `react-developer` por vez no frontend (`routes.tsx`, `pt-BR.json`,
  `main.tsx`); `ux-designer` em paralelo desde o início.

## Notes

- Commits com prefixo `fix:` (CLAUDE.md), ex.: `fix: adiciona planos de assinatura`.
- `[P]` = arquivos diferentes e sem dependência pendente.
- Cada história tem checkpoint validável pelo `quickstart.md`.
