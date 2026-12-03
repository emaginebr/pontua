# Tasks: Pagamento real dos planos pelo Asaas

**Input**: Design documents from `/specs/005-pagamento-asaas/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/api.md, contracts/ui-routes.md, quickstart.md

**Tests**: incluídos. O plano exige xUnit no backend (gateway com `HttpMessageHandler` falso,
idempotência e concorrência do webhook contra PostgreSQL, filtro de bloqueio) e Vitest +
vitest-axe no frontend (Princípio IX).

**Agentes (Princípio VIII)** — cada tarefa indica o executor:
- 🎨 `ux-designer`: só `docs/design/` (nunca `.tsx`).
- 🟣 `dotnet-developer`: todo `backend/` (skills **`dotnet-asaas`**, `dotnet-architecture`, `dotnet-fluent-validation`, `dotnet-test`).
- ⚛️ `react-developer`: todo `frontend/` (skills `react-architecture`, `react-modal`, `react-alert`).
- 🚢 `devops-engineer`: `deploy/k8s/` e pipeline.
- 📄 sessão principal: `specs/`, `.specify/`, `CLAUDE.md`, `.env.example`, `docker-compose.yml`.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: pode rodar em paralelo (arquivos diferentes, sem dependência pendente)
- **[Story]**: história da spec (US1…US5)

## Path Conventions

- Backend: `backend/Pontua.{DTO,Infra.Interfaces,Domain,Infra,Application,API,Tests}/…`
- Frontend: `frontend/src/{types,Services,Contexts,hooks,components,pages,i18n}/…`; testes em
  `__tests__/`; textos só no i18n.
- Fonte da verdade de DTOs, rotas, códigos e mensagens: `specs/005-pagamento-asaas/contracts/api.md`;
  telas: `contracts/ui-routes.md`; tabelas e transições: `data-model.md`; decisões: `research.md`.

---

## Phase 1: Setup

- [X] T001 📄 Atualizar a tabela de variáveis em `.specify/memory/constitution.md` (versão 1.2.2, Sync Impact Report) com `Payment__Provider` (`asaas`|`simulated`), `Asaas__Environment` (`Sandbox` padrão|`Production`), `Asaas__ApiKey` (secret), `Asaas__WebhookToken` (secret), `Asaas__UserAgent`; marcar `Payment__SimulatedResult` como só dev/testes
- [X] T002 [P] 📄 Acrescentar a `.env.example` (`PAYMENT_PROVIDER=simulated`, `ASAAS_ENVIRONMENT=Sandbox`, `PONTUA_ASAAS_API_KEY=`, `PONTUA_ASAAS_WEBHOOK_TOKEN=` — nomes padronizados depois com os secrets do GitHub) e mapear em `docker-compose.yml` no serviço `api` (`Payment__Provider: ${PAYMENT_PROVIDER:-simulated}`, `Asaas__Environment`, `Asaas__ApiKey`, `Asaas__WebhookToken`)
- [X] T003 [P] 🚢 Em `deploy/k8s/pontua/`: `Payment__Provider: "asaas"` e `Asaas__Environment: "Sandbox"` no `api-configmap.yaml`; chaves `Asaas__ApiKey` e `Asaas__WebhookToken` no secret da API (manifesto/README sem valores) e instruções em `deploy/k8s/README.md` (criar o secret com `kubectl create secret … --dry-run=client -o yaml | kubectl apply -f -`)

---

## Phase 2: Foundational (bloqueia todas as histórias)

### 2a. Design 🎨 `ux-designer` (paralelo ao backend)

- [X] T004 🎨 Especificar em `docs/design/components.md` (§15 "Pagamento — feature 005") `BillingProfileForm`, `PaymentMethodPicker`, `PaymentInstructions` (PIX com QR + copiar, boleto com linha + PDF, cartão com abertura da fatura), espera "Aguardando pagamento…"/confirmado, `PaymentsList`, `CompanyBlockedBanner` (responsável e demais), aviso "Ambiente de testes", conforme `contracts/ui-routes.md`, com estados padrão/foco/desabilitado/carregando/erro
- [X] T005 🎨 Criar `docs/design/screens/payment.html` (360 px e 1280 px): passos do `PlanChangeModal` (resumo → dados de cobrança → meio → PIX / boleto / cartão → confirmado; erro de pagamento; aviso de cancelar a pendente), `PlanPage` com dados de cobrança, cobrança pendente, meio das renovações, aviso de renovação e seção "Cobranças"; bloqueio: banner do responsável e do membro, tela de ponto bloqueada, ação de criação desabilitada com motivo, modal só com o Grátis; registrar em `docs/design/screens/index.html` e contraste em `docs/design/REVIEW.md` (depende de T004)

### 2b. Backend 🟣 `dotnet-developer`

- [X] T006 🟣 Seguindo a skill `dotnet-asaas`: `backend/Pontua.DTO/Settings/AsaasSettings.cs` (com `Validate()`), `backend/Pontua.DTO/Asaas/AsaasDtos.cs` (customer, subscription create/update, payment, pixQrCode, identificationField, refund, webhook event, error list), `backend/Pontua.Infra.Interfaces/AppServices/IAsaasAppService.cs` e `backend/Pontua.Infra/AppServices/AsaasAppService.cs` (`IHttpClientFactory` nomeado, `access_token`, `User-Agent`, timeout, tradução de 400/401/403/404/429/5xx para exceções, sem logar chave nem CPF/CNPJ); métodos: customers (get by cpfCnpj, create, update), subscriptions (create, update, delete, list payments), payments (get, delete, refund, pixQrCode, identificationField)
- [X] T007 🟣 Reescrever a porta `backend/Pontua.Infra.Interfaces/AppServices/IPaymentGatewayAppService.cs` conforme research R-02 (`Mode`, `EnsureCustomerAsync`, `CreateSubscriptionAsync`, `UpdateSubscriptionAsync`, `CancelSubscriptionAsync`, `GetPaymentAsync`, `CancelPaymentAsync`, `RefundPaymentAsync`, `GetPaymentInstructionsAsync`) com DTOs em `backend/Pontua.DTO/Payments/`; implementar `backend/Pontua.Infra/AppServices/AsaasPaymentGatewayAppService.cs` (mapeia status do Asaas para `PaymentStatus`; `externalReference` `company:{id}`; cartão sem dados de cartão — R-04) e adaptar `SimulatedPaymentGatewayAppService.cs` (confirma na hora ou recusa por `Payment__SimulatedResult`; ids `sim-…`) (depende de T006)
- [X] T008 🟣 Enums `PaymentMethod`, `PaymentKind`, `PaymentStatus` e `PlanChangeKind.Blocked/Unblocked` em `backend/Pontua.Domain/Enums/`; modelos `CompanyBillingProfile`, `Payment`, `PaymentWebhookEvent` em `backend/Pontua.Domain/Models/`; `CompanySubscription` + `PaymentMethod`, `ProviderSubscriptionId`, `BlockedAt`, `BlockedPaymentId` (+ `IsBlocked`); `PlanChange.PaymentId`; Fluent API em `backend/Pontua.Infra/Context/PontuaContext.cs` (índices únicos `company_id` do perfil, `provider_payment_id`, `provider_event_id`, parcial `ix_payments_company_pending_change`); migration `AddAsaasPayments` em `backend/Pontua.Infra/Migrations/` aplicada no `pontua_dev` (data-model.md)
- [X] T009 🟣 `IBillingRepository`/`BillingRepository` em `backend/Pontua.Infra.Interfaces/Repository/` e `backend/Pontua.Infra/Repository/`: perfil por empresa, cobranças (por id, por `provider_payment_id`, pendente de troca, renovação aberta, lista), eventos (insert com conflito no id único → "já recebido"), e `IsCompanyBlockedAsync(companyId)` com uma consulta indexada (depende de T008)
- [X] T010 🟣 DI e configuração em `backend/Pontua.Application/Startup.cs`: `AsaasSettings` via IOptions validado na subida; `Payment:Provider` escolhe a implementação da porta; Production recusa `simulated`, falta de chave/token e chave de ambiente trocado (mensagem sem valor — FR-020, FR-022); `HttpClient` nomeado do Asaas; `appsettings.json`/`appsettings.Development.json`/`appsettings.Production.json` sem segredos (Production: `Provider = asaas`, `Environment = Sandbox`) (depende de T006, T007)
- [X] T011 🟣 Exceções `CompanyBlockedException` (`company_blocked`, mensagem por papel), `PaymentGatewayException` (→ 503 `payment_gateway_unavailable`) e `BillingProfileRequiredException` (`billing_profile_required`) em `backend/Pontua.Domain/Exceptions/DomainExceptions.cs`; mapeamento em `backend/Pontua.API/Extensions/ControllerErrorExtensions.cs` (503 incluído); 400 do Asaas sobre cliente → `ValidationException` com campo
- [X] T012 🟣 `PaymentEventService` em `backend/Pontua.Domain/Services/PaymentEventService.cs` (+ `IPaymentEventService`): `ApplyAsync(providerPaymentId, providerStatus, payload)` com a assinatura travada (`LockCurrentAsync`), idempotente (status final não muda), esqueleto das transições de `data-model.md` › Transições a ser completado por história; `ReconcileAsync(payment)` quando `last_synced_at` > 30 s (R-05) (depende de T008, T009)
- [X] T013 🟣 `AsaasWebhookController` em `backend/Pontua.API/Controllers/AsaasWebhookController.cs` (`POST api/webhooks/asaas`, `[AllowAnonymous]`, token em tempo constante → 401; grava evento com id único; repetido → 200 sem efeito; chama `PaymentEventService`; sempre 200 para autenticados, erro de negócio em `payment_webhook_events.error`; não grava o corpo) (depende de T012)
- [X] T014 [P] 🟣 Testes de fundação: `backend/Pontua.Tests/Infra/AsaasAppServiceTests.cs` (headers `access_token`/`User-Agent`, URL por ambiente, camelCase, 400/401/429/5xx → exceções, nada sensível em log), `backend/Pontua.Tests/Application/AsaasSettingsTests.cs` (chave trocada, Production com simulated, sem token), `backend/Pontua.Tests/API/AsaasWebhookControllerTests.cs` (401 sem/errado, 200 repetido sem efeito, evento desconhecido ignorado) (depende de T006, T010, T013)

### 2c. Frontend ⚛️ `react-developer` (depende do contrato)

- [X] T015 ⚛️ Tipos `frontend/src/types/billing.ts` e `frontend/src/types/payment.ts` (`BillingProfileInfo`, `BillingProfileInsertInfo`, `PaymentInfo`, `PaymentDetailInfo`, `PaymentMethod`); `PlanOverview` (+`paymentMode` `simulated|sandbox|production`, `subscription.paymentMethod`, `subscription.blocked`, `pendingPayment`, `billingProfileComplete`) e `CompanyPlanSummary.blocked` em `frontend/src/types/plan.ts`; `frontend/src/Services/billingService.ts` e `paymentService.ts`; `BillingContext`/`useBilling` registrados em `main.tsx` (skill `react-architecture`); `codigo` novos em `apiClient` (`company_blocked`, `billing_profile_required`, `payment_gateway_unavailable`)

**Checkpoint**: gateway Asaas e simulado atrás da mesma porta; webhook autenticado e idempotente;
migration aplicada; app conhece os tipos novos.

---

## Phase 3: User Story 1 - Contratar um plano pago com pagamento real (Priority: P1) 🎯 MVP

**Goal**: contratar ou subir de plano gera cobrança real; o plano muda só na confirmação.

**Independent Test**: quickstart 1–8 — Grátis → Equipe mensal com PIX no sandbox, confirmação pelo
painel ativa o plano em ≤ 1 min; troca com pendente cancela a anterior; pago após cancelado é estornado.

### Tests for User Story 1 🟣

- [X] T016 [P] [US1] 🟣 `backend/Pontua.Tests/Domain/BillingServiceTests.cs`: perfil cria/atualiza, CPF e CNPJ válidos/ inválidos (dígitos verificadores), máscara na resposta, cliente no Asaas criado uma vez e reaproveitado, atualização propaga ao Asaas, só responsável
- [X] T017 [P] [US1] 🟣 `backend/Pontua.Tests/Domain/SubscriptionServiceTests.cs` (provedor real com porta mockada): sem perfil → `billing_profile_required`; contratação cria assinatura e `payments` `Pending` e responde `pending` sem mudar o plano; Asaas falha → 503 e nada gravado; falha ao gravar depois de criar → assinatura cancelada (compensação); nova escolha cancela a pendente; cartão recusado → `payment_declined`; simulado aprovando → `applied`
- [X] T018 [P] [US1] 🟣 `backend/Pontua.Tests/Domain/PaymentEventServiceTests.cs`: confirmação de `Contract` ativa o plano (vigência a partir da confirmação, `Upgrade` no histórico com `payment_id`); confirmação de `Change` cancela a assinatura antiga; mesmo evento duas vezes = uma troca; vencida/cancelada de troca → cancela a assinatura nova sem mudar o plano; pago após cancelado → estorno (FR-016); reconciliação aplica o mesmo efeito e respeita 30 s
- [X] T019 [P] [US1] 🟣 `backend/Pontua.Tests/Integration/PaymentWebhookConcurrencyTests.cs` (PostgreSQL, `PONTUA_TEST_DB`): 5 entregas simultâneas do mesmo evento → 1 troca de plano e 1 linha no histórico; webhook e reconciliação simultâneos → 1 efeito

### Implementation for User Story 1

- [X] T020 [US1] 🟣 `BillingProfileInsertInfoValidator` (CPF/CNPJ com dígitos verificadores, normaliza dígitos) em `backend/Pontua.Domain/Validators/`; `BillingService` (`GetProfileAsync`, `SaveProfileAsync` com `EnsureCustomerAsync`) em `backend/Pontua.Domain/Services/BillingService.cs` + `IBillingService` (depende de T009)
- [X] T021 [US1] 🟣 `SubscriptionService.ChangeAsync` imediato conforme plan.md › Fluxos-chave (perfil → trava/`EnsureCurrent`/cancelar pendente → `CreateSubscriptionAsync` fora da trava → grava `payments` → aplica se já confirmado; compensação) e `PlanChangeInsertInfo.paymentMethod` obrigatório nos casos imediatos (validador) em `backend/Pontua.Domain/Services/SubscriptionService.cs` (depende de T007, T012, T020)
- [X] T022 [US1] 🟣 Completar em `PaymentEventService` as transições de `Contract`/`Change` (confirmação, vencida, cancelada, recusada, pago após cancelado → `RefundPaymentAsync`) (depende de T021)
- [X] T023 [US1] 🟣 `BillingController` em `backend/Pontua.API/Controllers/BillingController.cs`: `GET/PUT billing-profile`, `GET payments/{paymentId}` (detalhe com instruções PIX/boleto, reconcilia), `POST payments/{paymentId}/cancel`; `PlanController` responde `202 pending` com `payment`; `PlanOverview` ganha `paymentMode`, `pendingPayment`, `billingProfileComplete`, `subscription.paymentMethod`; exemplos em `backend/Pontua.API/Pontua.API.http` (depende de T021, T022)
- [X] T024 [US1] ⚛️ `BillingProfileForm`, `PaymentMethodPicker` e `PaymentInstructions` em `frontend/src/components/` conforme `docs/design/screens/payment.html` (depende de T005, T015)
- [X] T025 [US1] ⚛️ `PlanChangeModal` em passos (resumo → dados se faltarem → meio → instruções → espera com consulta a cada 5 s e `aria-live` → confirmado recarrega a empresa; aviso de cancelar a pendente; erros `payment_declined`/`payment_gateway_unavailable` em linha com "Tentar de novo"); `PlanPage` com bloco "Cobrança pendente" ("Pagar" reabre as instruções) e "Dados de cobrança" (editar em modal) em `frontend/src/components/PlanChangeModal.tsx` e `frontend/src/pages/PlanPage.tsx` (depende de T024)
- [X] T026 [P] [US1] ⚛️ Textos no namespace `pagamento` de `frontend/src/i18n/pt-BR.json` e testes Vitest + vitest-axe em `frontend/src/components/__tests__/PlanChangeModal.test.tsx`, `BillingProfileForm.test.tsx`, `PaymentInstructions.test.tsx`: passos, CPF inválido, PIX copiar, cartão abre fatura, espera → confirmado, erro 503 (depende de T025)

**Checkpoint**: contratação real ponta a ponta no sandbox (MVP).

---

## Phase 4: User Story 2 - Renovação cobrada ao fim da vigência (Priority: P1)

**Goal**: a assinatura recorrente renova; downgrades agendados ajustam a assinatura no Asaas.

**Independent Test**: quickstart 9, 10, 12 e 18 — renovação gerada e paga avança a vigência a partir
do fim anterior; agendar/cancelar downgrade altera valor/ciclo ou `endDate` no Asaas.

### Tests for User Story 2 🟣

- [X] T027 [P] [US2] 🟣 Em `backend/Pontua.Tests/Domain/PaymentEventServiceTests.cs` e `SubscriptionServiceTests.cs`: `PAYMENT_CREATED` de renovação cria `payments` `Renewal`; confirmação avança a vigência do fim anterior (pagamento atrasado não estende); downgrade agendado para pago chama `UpdateSubscriptionAsync` com valor/ciclo e o cancelamento restaura; para o Grátis define `endDate`, cancela pendente com vencimento ≥ fim e na virada cancela a assinatura e aplica o Grátis; `EnsureCurrentAsync` com provedor real não cobra na virada; assinatura paga herdada do simulado (R-10) sem assinatura no provedor; `PUT plan/payment-method` atualiza a assinatura

### Implementation for User Story 2

- [X] T028 [US2] 🟣 `SubscriptionService`: agendamento e cancelamento sincronizam a assinatura no Asaas (R-03); `EnsureCurrentAsync` sem cobrança na virada no provedor real (simulado mantém a renovação instantânea da 004), aplicação do Grátis agendado cancelando a assinatura; remover o `FallBackAfterDeclineAsync` da 004 no provedor real (R-06) em `backend/Pontua.Domain/Services/SubscriptionService.cs` (depende de T021)
- [X] T029 [US2] 🟣 Transições de renovação em `PaymentEventService` (`PAYMENT_CREATED`, confirmação com `StartPeriod` do fim anterior, aplicação do downgrade agendado para pago com `DowngradeApplied`, `PAYMENT_UPDATED`) e R-10 (pagas herdadas: "Pagar" cria assinatura com `nextDueDate` hoje) (depende de T028)
- [X] T030 [US2] 🟣 `PUT plan/payment-method` (`BillingService.ChangeMethodAsync` → `UpdateSubscriptionAsync` com `billingType`) em `BillingController`/`PlanController` (depende de T023)
- [X] T031 [US2] ⚛️ `PlanPage`: meio das renovações com "Alterar" (`PaymentMethodPicker` em modal), aviso "Sua renovação de {valor} vence em DD/MM." + "Pagar" em `/empresa/plano` e `/empresa` (`frontend/src/pages/PlanPage.tsx`, `frontend/src/pages/CompanyPage.tsx`) e testes em `frontend/src/pages/__tests__/PlanPage.test.tsx` (depende de T025)

**Checkpoint**: receita recorrente; downgrades refletidos no Asaas.

---

## Phase 5: User Story 5 - Ambiente de testes e troca para produção (Priority: P2)

**Goal**: sandbox por padrão, aviso no app, subida recusada com configuração perigosa.

**Independent Test**: quickstart 17 e aviso "Ambiente de testes" com `paymentMode = sandbox`.

- [X] T032 [P] [US5] 🟣 Testes de `Mode` (`simulated`/`sandbox`/`production`) e de subida em `backend/Pontua.Tests/Application/StartupPaymentProviderTests.cs` (Production + simulated falha; Production sem chave falha; Development sem nada usa simulado) (depende de T010)
- [X] T033 [US5] ⚛️ `SimulatedPaymentNotice` vira aviso por `paymentMode` ("Ambiente de testes: nenhuma cobrança real é feita." no sandbox; aviso da 004 no simulado; nada em produção) em `frontend/src/components/` + teste (depende de T015)

---

## Phase 6: User Story 3 - Bloqueio por falta de pagamento (Priority: P2)

**Goal**: renovação vencida bloqueia a empresa; só pagar, reduzir e ir ao Grátis são permitidos.

**Independent Test**: quickstart 11–15 — bloqueio impede ponto e criações; ações de redução funcionam;
pagar ou ir ao Grátis desbloqueia em ≤ 1 min; offline anterior aceito, posterior recusado.

### Tests for User Story 3 🟣

- [X] T034 [P] [US3] 🟣 `backend/Pontua.Tests/API/CompanyBlockFilterTests.cs`: todo POST/PUT/PATCH/DELETE em `api/companies/{id}/…` sem `[AllowWhenCompanyBlocked]` → 422 `company_blocked` (teste por reflexão sobre todas as ações dos controllers, garantindo que a lista de permitidas é exatamente a de `contracts/api.md`); GET passa; empresa não bloqueada passa; outra empresa do mesmo usuário passa
- [X] T035 [P] [US3] 🟣 `PaymentEventServiceTests`/`SubscriptionServiceTests`: renovação `OVERDUE`/estornada/contestada bloqueia (`Blocked` no histórico); `period_end + 1 dia` sem confirmação bloqueia na leitura; pagamento da vencida desbloqueia (`Unblocked`); bloqueada + Grátis dentro dos limites → imediato, cancela assinatura e cobrança vencida, desbloqueia; fora dos limites → gap; bloqueada + plano pago → `company_blocked`; Grátis nunca bloqueia; `PunchServiceTests`: lote offline aceita anteriores a `blocked_at` e recusa posteriores; `InvitationServiceTests`: aceite recusado

### Implementation for User Story 3

- [X] T036 [US3] 🟣 `AllowWhenCompanyBlockedAttribute` e `CompanyBlockFilter` (global, `IAsyncActionFilter`, lê `companyId` da rota, consulta `IsCompanyBlockedAsync`, mensagem por papel) em `backend/Pontua.API/Filters/`; marcar as ações permitidas de `contracts/api.md` › "Ações permitidas" nos controllers; registrar em `Program.cs`/`Startup.cs` (depende de T009, T011)
- [X] T037 [US3] 🟣 Bloqueio/desbloqueio em `PaymentEventService` e `EnsureCurrentAsync` (R-06); `ChangeAsync` com empresa bloqueada (Grátis imediato com cancelamentos no Asaas, pago → `company_blocked`); `InvitationService.AcceptAsync` recusa; `PunchService.SyncOfflineAsync` filtra por horário com `reason: "company_blocked"`; `CompanyPlanSummary.blocked` e `subscription.blocked` no overview (depende de T029, T036)
- [X] T038 [US3] ⚛️ `CompanyBlockedBanner` no layout da empresa (responsável com valor/vencimento, "Pagar agora", "Mudar para o Grátis"; demais com "Fale com o responsável"); ponto desabilitado com motivo na tela de marcar; ações de criação desabilitadas com motivo quando `company.plan.blocked`; `PlanChangeModal` só com o Grátis no bloqueio (gap com links); fila offline mostra "Não enviado: empresa bloqueada"; tratamento de `company_blocked` em linha (`frontend/src/components/CompanyBlockedBanner.tsx`, páginas de ponto, equipes, cargos, convites, membros, aprovações, fila offline) (depende de T005, T015)
- [X] T039 [P] [US3] ⚛️ Testes Vitest + vitest-axe: banner por papel, ponto desabilitado, criação desabilitada, modal só Grátis, item offline recusado (`frontend/src/components/__tests__/CompanyBlockedBanner.test.tsx` e testes das páginas afetadas) (depende de T038)

**Checkpoint**: inadimplência tem consequência sem perda de dados.

---

## Phase 7: User Story 4 - Acompanhar cobranças (Priority: P3)

**Goal**: o responsável vê a lista de cobranças.

**Independent Test**: depois de contratar e renovar, a lista mostra as duas cobranças com a
situação correta; membro comum não vê.

- [X] T040 [P] [US4] 🟣 `GET payments` (máx. 50, mais recentes primeiro, só responsável) em `BillingController` + testes em `BillingServiceTests` (depende de T023)
- [X] T041 [US4] ⚛️ `PaymentsList` na seção recolhível "Cobranças" da `PlanPage` (situação em texto, link da fatura) + teste (depende de T040, T025)

---

## Phase 8: Polish & Cross-Cutting Concerns

- [X] T042 🟣 `dotnet build` e `dotnet test` em `backend/` com `PONTUA_TEST_DB` (integração incluída), sem falhas; varredura dos logs dos testes por CPF/CNPJ, chave e token (SC-005)
- [X] T043 ⚛️ `npm run lint`, `npm run test`, `npm run build`, `npm run check:pwa` (teto de 900 KiB inalterado; nada de pagamento no precache)
- [X] T044 🎨 Revisar as telas implementadas contra `docs/design/screens/payment.html` e registrar ajustes em `docs/design/REVIEW.md`
- [X] T045 📄 Reconstruir a homologação (`MSYS_NO_PATHCONV=1 wsl --cd /mnt/c/repos/pontua -e docker compose up -d --build api frontend`) com a chave sandbox no `.env` e executar o quickstart (passos 1–17, confirmação pela reconciliação), registrando o resultado em `specs/005-pagamento-asaas/quickstart.md`
- [ ] T046 📄 Validar no sandbox os pontos abertos de R-03 (`PUT subscriptions` trocando ciclo, `endDate`) e R-04 (renovação automática no cartão pago pela fatura — quickstart 18); se R-04 falhar, registrar e abrir decisão antes do deploy — R-03 validado em 2026-12-03; R-04 aguarda a 1ª renovação (2027-01-03)
- [ ] T047 🚢 Depois do merge: cadastrar `PONTUA_ASAAS_API_KEY` e `PONTUA_ASAAS_WEBHOOK_TOKEN` no GitHub (environment `production`), publicar e conferir o webhook em `https://pontua.site/api/webhooks/asaas` com um evento de teste do painel sandbox (401 sem token, 200 com token)

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**: sem dependências; T003 pode esperar o merge.
- **Foundational (Phase 2)**: depois do contrato; bloqueia todas as histórias. Design (T004–T005) em
  paralelo ao backend (T006–T014).
- **US1 (Phase 3)**: depois da Phase 2. MVP.
- **US2 (Phase 4)**: depende de T021 (US1).
- **US5 (Phase 5)**: depende só de T010/T015; pode correr junto com US1.
- **US3 (Phase 6)**: depende de US2 (renovação gera o bloqueio).
- **US4 (Phase 7)**: depende de T023/T025.
- **Polish (Phase 8)**: depois de todas.

### Story Order

US1 → US2 → US3 em sequência (mesmo `SubscriptionService`/`PaymentEventService`); US5 e US4 encaixam
em paralelo.

### Within Each Story

Testes primeiro (devem falhar) → domínio → endpoints → frontend → testes de frontend.

### Parallel Opportunities

- T002 e T003; T004/T005 com T006–T014; T014 com T015.
- Testes de cada história marcados [P] entre si.
- US5 (T032, T033) durante US1.

## Parallel Example: User Story 1

```text
Agent dotnet-developer: T016, T017, T018, T019 (testes) → T020 → T021 → T022 → T023
Agent react-developer (após T005 e T023): T024 → T025 → T026
```

## Implementation Strategy

### MVP First

Phase 1 → Phase 2 → US1: contratar com pagamento real no sandbox. Validar quickstart 1–8.

### Incremental Delivery

1. MVP (US1) + US5 (aviso de ambiente).
2. US2 (renovação e downgrades no Asaas).
3. US3 (bloqueio) — **não publicar US2 em produção sem US3**, senão renovação não paga fica sem
   consequência.
4. US4 (lista de cobranças).

### Execução pelos agentes

| Lote | Agente | Tarefas |
|---|---|---|
| A | 📄 sessão principal | T001, T002 |
| B (paralelo) | 🎨 `ux-designer` | T004, T005 |
| B (paralelo) | 🟣 `dotnet-developer` | T006–T014, T016–T023, T027–T030, T032, T034–T037, T040, T042 |
| C | ⚛️ `react-developer` | T015, T024–T026, T031, T033, T038, T039, T041, T043 |
| D | 🎨 / 📄 / 🚢 | T044, T045, T046, T003, T047 |

## Notes

- Nenhum dado de cartão passa pelo Pontua (R-04); CPF/CNPJ, chave e token nunca em logs.
- Webhook responde 200 a eventos autenticados mesmo com erro de negócio (4xx/5xx pausam a fila do Asaas).
- O ambiente local não recebe webhook: a confirmação chega pela reconciliação nas leituras.
- Commits com prefixo `fix:`; só quando o usuário pedir.
