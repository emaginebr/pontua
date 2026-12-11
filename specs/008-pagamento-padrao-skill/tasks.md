# Tasks: Pagamento no padrão da skill pagamento-asaas

**Input**: Design documents from `/specs/008-pagamento-padrao-skill/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/api.md, contracts/ui-routes.md, quickstart.md

**Tests**: incluídos. A spec exige teste automatizado de vazamento (SC-006) e de neutralidade (SC-005),
e a skill `pagamento-asaas` (`references/testes.md`) lista os unitários obrigatórios. Backend: xUnit +
Moq + FluentAssertions + EF InMemory (concorrência e advisory lock contra PostgreSQL real com
`PONTUA_TEST_DB`). Frontend: Vitest + vitest-axe (Princípio IX).

**Agentes (Princípio VIII)** — cada tarefa indica o executor:
- 🎨 `ux-designer`: só `docs/design/` (nunca `.tsx`).
- 🟣 `dotnet-developer`: todo `backend/` (skills **`pagamento-asaas`**, **`dotnet-asaas`**, `dotnet-architecture`, `dotnet-fluent-validation`, `dotnet-test`).
- ⚛️ `react-developer`: todo `frontend/` (skills `react-architecture`, `react-modal`, `react-alert`; referência `pagamento-asaas/references/frontend.md`).
- 🚢 `devops-engineer`: `.github/workflows/`, `deploy/k8s/`.
- 📄 sessão principal: `specs/`, `.specify/`, `CLAUDE.md`, `.env.example`, `docker-compose.yml`.
- 📚 `analyst`: `docs/` (exceto `docs/design/`).

## Format: `[ID] [P?] [Story] Description`

- **[P]**: pode rodar em paralelo (arquivos diferentes, sem dependência pendente)
- **[Story]**: história da spec (US1…US7)

## Path Conventions

- Backend: `backend/Pontua.{DTO,Infra.Interfaces,Domain,Infra,Application,API,Tests}/…`
- Frontend: `frontend/src/{types,Services,Contexts,hooks,components,pages,utils,i18n}/…`; testes em `__tests__/`.
- Fonte da verdade: rotas, campos, códigos e mensagens fixas em `specs/008-pagamento-padrao-skill/contracts/api.md`;
  telas e textos em `contracts/ui-routes.md`; tabelas e transições em `data-model.md`; decisões R-01…R-12 em `research.md`.
- **Regra transversal**: nenhum arquivo novo ou alterado fora de `backend/Pontua.DTO/Asaas`,
  `AsaasSettings`, `*Asaas*AppService*` e seus testes pode conter o nome da instituição de pagamento.

---

## Phase 1: Setup

- [X] T001 📄 Atualizar `.specify/memory/constitution.md` para **1.4.0** (Sync Impact Report): tabela de variáveis com `Security__SecretEncryptionKey` (opcional; 32 bytes base64; habilita cartão salvo), remover `Asaas__RedirectAfterPayment`, `Payment__Provider=asaas` sem `Asaas__ApiKey` = pagamento desligado (não derruba a subida), nota de que códigos e rotas públicas de pagamento são neutros
- [X] T002 [P] 📄 Em `.env.example` e `docker-compose.yml` (serviço `api`): substituir `PONTUA_ASAAS_API_KEY`/`PONTUA_ASAAS_WEBHOOK_TOKEN` por `PONTUA_HOMOLOG_PAYMENT_API_KEY`, `PONTUA_HOMOLOG_PAYMENT_WEBHOOK_TOKEN`, `PONTUA_HOMOLOG_SECRET_ENCRYPTION_KEY` (vazios no exemplo) mapeados para `Asaas__ApiKey`, `Asaas__WebhookToken`, `Security__SecretEncryptionKey`; remover `Asaas__RedirectAfterPayment`
- [X] T003 [P] 🚢 Em `.github/workflows/deploy-prod.yml`: trocar `PONTUA_ASAAS_API_KEY`/`PONTUA_ASAAS_WEBHOOK_TOKEN` por `PONTUA_PAYMENT_API_KEY`, `PONTUA_PAYMENT_WEBHOOK_TOKEN` e adicionar `PONTUA_SECRET_ENCRYPTION_KEY` (todos opcionais; cada chave entra no Secret `pontua-api-secrets` só se existir: `Asaas__ApiKey`, `Asaas__WebhookToken`, `Security__SecretEncryptionKey`); manter a checagem de prefixo × `Asaas__Environment`; falhar se houver chave sem token; mensagens citam só nomes (`set +x`). Atualizar `deploy/k8s/README.md` e o comentário de `deploy/k8s/pontua/api-configmap.yaml` (remover `Asaas__RedirectAfterPayment` se presente) — research R-08

---

## Phase 2: Foundational (bloqueia todas as histórias)

### 2a. Design 🎨 `ux-designer` (paralelo ao backend)

- [X] T004 🎨 Especificar em `docs/design/components.md` (nova seção "Pagamento — feature 008") `CreditCardForm`, `SavedCardOption`, `SavedCardPanel`, `ProrationSummary`, `PixPanel`, `BoletoPanel`, `PaymentMethodPicker` desabilitado e `PaymentModeNotice` `disabled`, com estados padrão/foco/erro/enviando/recusado/em análise/confirmado, textos de `contracts/ui-routes.md`, bandeira com ícone + texto, alvos de 44 px e contraste AA
- [X] T005 🎨 Criar `docs/design/screens/payment-008.html` (360 px e 1280 px): passos resumo (com crédito) → forma → cartão / cartão salvo / PIX / boleto → espera → confirmado; erros (`payment_refused`, `card_invalid`, `saved_card_unavailable`, `payment_unavailable`); `PlanPage` com cartão salvo, forma das renovações com cartão e lista de cobranças sem link externo; registrar em `docs/design/screens/index.html` e contraste em `docs/design/REVIEW.md` (depende de T004)

### 2b. Backend 🟣 `dotnet-developer`

- [X] T006 🟣 Settings: remover `RedirectAfterPayment` de `backend/Pontua.DTO/Settings/AsaasSettings.cs` e tornar `ApiKey` opcional (`IsEnabled = !string.IsNullOrWhiteSpace(ApiKey)`; com chave, manter validação de prefixo × ambiente e exigir `WebhookToken`); criar `backend/Pontua.DTO/Settings/PaymentsSettings.cs` (`MinimumChargeCents=500`, `PixExpirationHours=24`, `BoletoDueDays=3`, `ReconciliationFirstDelaySeconds=60`, `ReconciliationIntervalMinutes=10`, `ReconciliationPendingAgeMinutes=5`, `ReconciliationBatchSize=200`, `DailyRunHourUtc=6`, `PollingMinIntervalSeconds=30`) e `backend/Pontua.DTO/Settings/SecuritySettings.cs` (`SecretEncryptionKey`, valida 32 bytes base64 quando presente); atualizar `backend/Pontua.API/appsettings*.json` (sem segredos)
- [X] T007 🟣 Migration `AlignPaymentsWithStandard` conforme `data-model.md`: modelos `CompanySavedCard` e `PaymentReconciliationRun` (novos) em `backend/Pontua.Domain/Models/`; `Payment` (+`ListAmountCents`, `ProrationCreditCents`, `CardBrand`, `CardLast4`, `PaidWithSavedCard`, `SavedCardOnPayment`, `AppliedAt`; − `InvoiceUrl`, `BankSlipUrl`), `CompanySubscription` (+`FullAmountCents`, `CardBrand`, `CardLast4`, `ProviderCancelPendingAt`), `CompanyBillingProfile` (`AsaasCustomerId` → `ProviderCustomerId`, +`ProviderNotificationsDisabledAt`), `PaymentWebhookEvent` (+`Outcome`); enums `PaymentStatus.Review = 7` e `PaymentWebhookOutcome` em `backend/Pontua.Domain/Enums/`; Fluent API em `backend/Pontua.Infra/Context/PontuaContext.cs` (índices únicos de `company_saved_cards.company_id` e parcial `payment_reconciliation_runs(run_date) WHERE kind = 2`); migração de dados: `list_amount_cents = amount_cents`, `applied_at = confirmed_at` nas confirmadas; aplicar no `pontua_dev` e corrigir todas as referências de compilação
- [X] T008 🟣 Estender `IBillingRepository`/`BillingRepository` (`backend/Pontua.Infra.Interfaces/Repository/`, `backend/Pontua.Infra/Repository/`): `TryMarkAppliedAsync(paymentId)` com `ExecuteUpdateAsync … WHERE applied_at IS NULL` (retorna bool), saved card (get/upsert/delete por empresa), pendentes para conciliação (status `Pending`/`Overdue`, `last_synced_at` antigo, limite), `TryStartDailyRunAsync(date)` (insert com conflito no índice único → false), gravação de `outcome` de evento (depende de T007)
- [X] T009 🟣 DTOs neutros em `backend/Pontua.DTO/Billing/`: `PaymentInsertInfo`, `CreditCardInfo`, `CreditCardHolderInfo` (todos com `ToString() => "***"`), `SavedCardInfo`, `CardInfo`, `PaymentCheckoutResult` (`result`, `payment`, `overview`, `cardSaved`, `cardSavedMessage`); `PaymentInfo`/`PaymentDetailInfo` conforme `contracts/api.md` (sem `invoiceUrl`/`bankSlipUrl`; `copyPaste`, `digitableLine`, `pdfUrl`, `card`, `listAmountCents`, `prorationCreditCents`, `paidWithSavedCard`, `canPay`, `canCancel`); `PlanPreviewInfo` e `PlanOverview` (+`payments`, `savedCard`, `subscription.card`, `paymentMode` com `disabled`) e `PlanChangeInsertInfo.payment` em `backend/Pontua.DTO/Plans/`; atualizar `PaymentMapper.cs` (nunca expor `provider_*`)
- [X] T010 🟣 Exceções em `backend/Pontua.Domain/Exceptions/`: `PaymentUnavailableException` (503 `payment_unavailable`, substitui `PaymentGatewayException`), `PaymentRefusedException` (402 `payment_refused`, com `PaymentDetailInfo` e flag de cartão salvo), `CardInvalidException` (400 `card_invalid`), `PayerInvalidException` (400 `payer_invalid`), `SavedCardUnavailableException` (400), `PaymentPendingException` (409 com `PaymentDetailInfo`), `PaymentNotPayableException` (422); mapear em `backend/Pontua.API/Extensions/ControllerErrorExtensions.cs` com as mensagens fixas de `contracts/api.md`; nas rotas de pagamento o 500 usa a mensagem fixa (Complexity Tracking) e loga sem dados sensíveis
- [X] T011 🟣 `SensitivePayloadAttribute` em `backend/Pontua.API/Filters/SensitivePayloadAttribute.cs`: `ModelState` inválido → `400` "Dados inválidos. Confira os campos e tente de novo." sem detalhes; confirmar que nenhum middleware/log registra corpo de requisição
- [X] T012 🟣 `PaymentCardRules` (puro) em `backend/Pontua.Domain/Services/PaymentCardRules.cs` (Luhn 13–19, validade com mês corrente válido e ano 2/4 dígitos, CVV 3–4, CEP 8, telefone 10–11, detecção de bandeira só para log mascarado) e `PaymentInsertInfoValidator` em `backend/Pontua.Domain/Validators/` com as regras e mensagens fixas da tabela de `contracts/api.md` (nunca repete o valor); registrar no DI
- [X] T013 🟣 Porta e adaptador (skill `dotnet-asaas`): em `backend/Pontua.DTO/Asaas/AsaasDtos.cs` adicionar `creditCard`, `creditCardHolderInfo`, `creditCardToken`, `remoteIp` na criação de assinatura, `TokenizeCreditCard` request/response, `PayWithCreditCard`, `UpdateSubscriptionCreditCard`, `notificationDisabled` no cliente, retorno `creditCard { creditCardBrand, creditCardNumber }`, remover `callback`; `ToString() => "***"` nos DTOs de cartão/token; em `IAsaasAppService`/`AsaasAppService` implementar `TokenizeCreditCardAsync`, `PayWithCreditCardAsync`, `UpdateSubscriptionCreditCardAsync`, `DownloadBankSlipAsync(bankSlipUrl)` (bytes via HttpClient nomeado) e `UpdateCustomerAsync(notificationDisabled)`; distinguir `invalid_creditCard` (recusa) de outros 400 sem propagar a descrição
- [X] T014 🟣 Estender `IPaymentGatewayAppService` (`backend/Pontua.Infra.Interfaces/AppServices/`) e DTOs de `backend/Pontua.DTO/Payments/` com cartão/token/`remoteIp` na assinatura, `TokenizeCardAsync`, `PayWithCardAsync`, `UpdateSubscriptionCardAsync`, `GetBankSlipPdfAsync`, `DisableCustomerNotificationsAsync`, resultado com `CardBrand`/`CardLast4` e `Outcome` (`Approved`/`Pending`/`Refused`/`Invalid`); implementar em `AsaasPaymentGatewayAppService.cs` e `SimulatedPaymentGatewayAppService.cs` (cartão terminado em `0002` recusa, para testes) e criar `DisabledPaymentGatewayAppService.cs` (`Mode = "disabled"`, lança `PaymentUnavailableException`) em `backend/Pontua.Infra/AppServices/` (depende de T013)
- [X] T015 🟣 DI em `backend/Pontua.Application/Startup.cs`: `PaymentsSettings`/`SecuritySettings` via IOptions validados na subida; `Payment:Provider = asaas` sem chave → `DisabledPaymentGatewayAppService` (sem derrubar em Production); chave inválida/ambiente trocado continua derrubando; remover o uso de `RedirectAfterPayment`/`callback.successUrl`; `remoteIp` lido de `HttpContext.Connection.RemoteIpAddress` (forwarded headers) por um `IClientIpAccessor` (depende de T006, T014)
- [X] T016 [P] 🟣 Testes de fundação: `backend/Pontua.Tests/Domain/PaymentCardRulesTests.cs` (tabela), `backend/Pontua.Tests/Domain/PaymentInsertInfoValidatorTests.cs` (mensagens fixas, sem eco), `backend/Pontua.Tests/Infra/AsaasAppServiceTests.cs` (+tokenize, payWithCreditCard, creditCard da assinatura, `notificationDisabled`, PDF, `invalid_creditCard` × outro 400), `backend/Pontua.Tests/Application/StartupPaymentProviderTests.cs` e `AsaasSettingsTests.cs` (sem chave = desligado em Production; chave trocada ainda derruba; chave de cifragem inválida derruba), `backend/Pontua.Tests/API/PaymentErrorEnvelopeTests.cs` (códigos e mensagens novos, 500 fixo) (depende de T010–T015)

### 2c. Frontend ⚛️ `react-developer` (depende do contrato)

- [X] T017 ⚛️ Tipos em `frontend/src/types/payment.ts` e `frontend/src/types/plan.ts` conforme `contracts/api.md` (`PaymentInsertInfo`, `CreditCardInfo`, `CreditCardHolderInfo`, `SavedCardInfo`, `CardInfo`, `PlanPreviewInfo`, `PaymentCheckoutResult`; `PaymentInfo` sem `invoiceUrl`, com `review`; `paymentMode` + `disabled`; `PlanOverview.payments/savedCard`); serviços em `frontend/src/Services/planService.ts`, `paymentService.ts`, `billingService.ts` (preview, change com `payment`, pay, cancel, saved-card GET/DELETE, `downloadBoleto` via `fetch` + token → `Blob`); tratar `402/409/503` pelos `codigo` novos; ajustar `frontend/src/test/fixtures.ts`
- [X] T018 ⚛️ `frontend/src/utils/cardRules.ts` (Luhn, validade, CVV, CEP, telefone, bandeira por prefixo — espelho de `PaymentCardRules`) + `frontend/src/utils/__tests__/cardRules.test.ts`

**Checkpoint**: fundação pronta — histórias podem começar.

---

## Phase 3: User Story 1 — Pagar com cartão sem sair do Pontua (P1) 🎯 MVP

**Goal**: contratação/upgrade com cartão digitado no Pontua, resultado na mesma tela; sem página externa.
**Independent Test**: no Sandbox, Grátis → Equipe mensal com cartão aprovado sem sair do Pontua; criar a 1ª equipe (quickstart #1–#3).

### Tests

- [X] T019 [P] [US1] 🟣 `backend/Pontua.Tests/Domain/SubscriptionServicePaymentTests.cs`: cartão aprovado aplica na mesma requisição via `ApplyAsync`; recusado → `Declined` + 402 e plano intacto; 400 não-recusa → `Canceled` + `card_invalid` sem reenvio; indisponível → `Canceled` + 503; em análise → 202; compensação cancela assinatura órfã; `remoteIp` enviado; renovação vencida paga com cartão desbloqueia; troca do cartão das renovações
- [X] T020 [P] [US1] ⚛️ `frontend/src/components/__tests__/CreditCardForm.test.tsx`: validação local, botão desabilitado no envio, campos limpos após sucesso/recusa e ao desmontar, nada em `localStorage`/`sessionStorage`, `autocomplete` corretos, axe sem violações

### Implementation

- [X] T021 [US1] 🟣 `SubscriptionService.ChangeAsync` (`backend/Pontua.Domain/Services/SubscriptionService*.cs`) conforme plan.md › Fluxos-chave: valida `PaymentInsertInfo`, cria a assinatura com `creditCard` + `creditCardHolderInfo` + `remoteIp` (`value` = `amount_cents` da tentativa), trata `Approved/Pending/Refused/Invalid`, grava `card_brand/last4` na cobrança e na assinatura, aplica pelo `ApplyAsync`; mantém PIX/boleto; aceita `paymentMethod` legado
- [X] T022 [US1] 🟣 `BillingService.PayAsync(companyId, userId, paymentId, PaymentInsertInfo)` em `backend/Pontua.Domain/Services/BillingService.cs`: só renovação `Pending`/`Overdue` (senão `PaymentNotPayableException`); cartão → `PayWithCardAsync` → `ApplyAsync`; PIX/boleto → devolve `PaymentDetailInfo` da própria cobrança. E `SubscriptionService.ChangePaymentMethodAsync` com cartão → `UpdateSubscriptionCardAsync` e grava bandeira/final
- [X] T023 [US1] 🟣 Endpoints: `POST plan/change` e `PUT plan/payment-method` com `PaymentInsertInfo` e `[SensitivePayload]` em `backend/Pontua.API/Controllers/PlanController.cs`; `POST payments/{paymentId}/pay` (`[SensitivePayload]`, `[AllowWhenCompanyBlocked]`) em `backend/Pontua.API/Controllers/BillingController.cs`; respostas `PaymentCheckoutResult`, 402/400/409/503 conforme contrato
- [X] T024 [US1] ⚛️ `frontend/src/components/CreditCardForm.tsx` conforme `docs/design/` e `contracts/ui-routes.md` (estado só local, titular pré-preenchido dos dados de cobrança, texto de segurança neutro, erros ligados ao campo)
- [X] T025 [US1] ⚛️ Integrar o cartão em `frontend/src/components/PaymentSteps.tsx`, `PlanChangeModal.tsx`, `frontend/src/pages/signup/StepPayment.tsx` e no "Alterar" forma das renovações/"Pagar" renovação de `frontend/src/components/PlanBillingBlocks.tsx`: envio com `payment`, tratamento de `payment_refused` (limpa cartão), `card_invalid`, `payment_unavailable`, em análise → espera (US2/T033)
- [X] T026 [US1] ⚛️ Remover o redirecionamento: apagar `frontend/src/components/CardRedirectModal.tsx`, `frontend/src/pages/PaymentReturnPage.tsx`, `frontend/src/hooks/usePaymentReturnCheck.ts`, `frontend/src/utils/paymentReturn.ts` e seus testes; enxugar `frontend/src/utils/externalNavigation.ts` (remover se só servia a isso); `frontend/src/routes.tsx`: `/pagamento/retorno` → `<Navigate to="/empresa/plano" replace />`; limpar usos em `RouteGuards.tsx`, `authSession.ts`, `apiClient.ts`
- [X] T027 [US1] 🟣 Remover do backend `callback`/`successUrl` e qualquer uso de `invoiceUrl` como caminho de pagamento (`SubscriptionService*.cs`, `BillingService.cs`, `PaymentEventService.cs`, `AsaasMapping.cs`)

**Checkpoint**: US1 funcional e testável sozinha.

---

## Phase 4: User Story 2 — PIX e boleto inteiramente no Pontua (P1)

**Goal**: QR/copia e cola, linha digitável e PDF pelo Pontua; polling de 3 s mostra a confirmação.
**Independent Test**: boleto no Sandbox, PDF baixado de `/api/.../boleto.pdf`, pagamento simulado, tela muda sem recarregar (quickstart #4–#5).

### Tests

- [X] T028 [P] [US2] 🟣 `backend/Pontua.Tests/Domain/BillingServiceTests.cs`: `GetBoletoPdfAsync` só para boleto aberto do responsável (404 nos demais), PIX com validade de 24 h e boleto +3 dias em data de Brasília, tentativa igual pendente → `PaymentPendingException`, diferente cancela a anterior, `cancel` da tentativa
- [X] T029 [P] [US2] ⚛️ `frontend/src/hooks/__tests__/usePaymentStatus.test.ts` (3 s, para em estado final, 30 min, ao desmontar) e `frontend/src/components/__tests__/PixPanel.test.tsx`/`BoletoPanel.test.tsx` (copiar, download por blob sem link externo, axe)

### Implementation

- [X] T030 [US2] 🟣 `BillingService.GetBoletoPdfAsync` + `GET payments/{paymentId}/boleto.pdf` em `BillingController.cs` (`application/pdf`, `Cache-Control: no-store`, `Content-Disposition` com `boleto-{paymentId}.pdf`); `PaymentDetailInfo` com `copyPaste`/`digitableLine`/`pdfUrl`; prazos de `PaymentsSettings` na criação da assinatura (`nextDueDate` hoje no PIX, hoje + 3 no boleto)
- [X] T031 [US2] 🟣 Trava de duplicidade (research R-11) em `SubscriptionService.ChangeAsync`: mesma tentativa PIX/boleto pendente → `PaymentPendingException` com a pendente; diferente → cancela (regra da 005)
- [X] T032 [US2] ⚛️ `frontend/src/components/PixPanel.tsx` e `BoletoPanel.tsx` (substituem `PaymentInstructions.tsx`, removido com seu teste); download do PDF via `billingService.downloadBoleto`
- [X] T033 [US2] ⚛️ `frontend/src/hooks/usePaymentStatus.ts` (polling 3 s/30 min com `aria-live`, mensagem após 30 min + "Verificar de novo") usado em `PaymentSteps.tsx` e no bloco de cobrança pendente; `payment_pending` mostra a pendente; ao confirmar, recarrega plano/empresa sem recarregar a página

**Checkpoint**: US1 + US2 cobrem todos os meios sem sair do Pontua.

---

## Phase 5: User Story 3 — Plano liberado uma única vez, mesmo com avisos perdidos (P1)

**Goal**: conferência de valor, `applied_at` atômico, webhook neutro e idempotente, conciliação em segundo plano.
**Independent Test**: avisos desligados no Sandbox, pagar PIX, plano aplicado em ≤ 15 min (quickstart #6–#7, #17).

### Tests

- [X] T034 [P] [US3] 🟣 `backend/Pontua.Tests/Domain/PaymentEventServiceTests.cs`: aplica uma vez (`TryMarkAppliedAsync` falso → sem efeito), valor divergente → `Review` + `AmountMismatch` sem liberar, aviso "pago" com cobrança pendente no provedor não libera, estado final não muda, `CAPTURE_REFUSED`/`REPROVED_BY_RISK_ANALYSIS` → `Declined`, renovação criada sem aviso
- [X] T035 [P] [US3] 🟣 `backend/Pontua.Tests/API/PaymentWebhookControllerTests.cs` (renomeia `AsaasWebhookControllerTests.cs`): 401 sem/errado/sem token configurado **sem ler o corpo**, corpo > 256 KB, corpo inválido → 200 `ignored`, duplicado → 200 `duplicate`, não-`PAYMENT_*` → `ignored`, cobrança desconhecida → `unknown_payment`, sempre 200 autenticado; `/api/webhooks/asaas` → 404
- [X] T036 [P] [US3] 🟣 `backend/Pontua.Tests/Domain/PaymentReconciliationRunnerTests.cs`: pendente recuperada, erro num item não para os outros, desligado roda só o local, diária uma vez por dia (`TryStartDailyRunAsync`), renovação sem registro criada + e-mail, valor/vencimento divergentes reaplicados; `backend/Pontua.Tests/Integration/PaymentApplyConcurrencyTests.cs` (PostgreSQL real): três aplicações simultâneas → um efeito; advisory lock: duas instâncias → uma roda

### Implementation

- [X] T037 [US3] 🟣 `PaymentEventService.ApplyAsync` em `backend/Pontua.Domain/Services/PaymentEventService.cs` como ponto único (research R-04): relê no provedor, mapeamento de situação da skill, conferência `value × 100 == amount_cents`, `TryMarkAppliedAsync` dentro da transação com a assinatura travada, efeitos pós-commit (e-mail, `UpdateSubscriptionAsync`) que não desfazem; `outcome` do evento; usado por cartão aprovado, webhook, leitura (`GET payments/{id}`, intervalo `PollingMinIntervalSeconds`) e conciliação
- [X] T038 [US3] 🟣 `PaymentWebhookController` em `backend/Pontua.API/Controllers/PaymentWebhookController.cs` (rota `api/webhooks/payments`, `[AllowAnonymous]`, `[RequestSizeLimit(262144)]`, token em tempo constante antes de ler o corpo, sem logar o corpo, sempre 200 autenticado); apagar `AsaasWebhookController.cs`
- [X] T039 [US3] 🟣 `PaymentReconciliationRunner` em `backend/Pontua.Domain/Services/PaymentReconciliationRunner.cs` (`RunFrequentAsync`, `RunDailyAsync` conforme research R-05, cada item em escopo próprio com `try/catch`, contadores em `payment_reconciliation_runs`, limpeza de runs > 30 dias) e worker `backend/Pontua.Infra/Workers/PaymentReconciliationService.cs` (`BackgroundService`, 1ª rodada após 60 s, intervalo 10 min, diária a partir de 06:00 UTC, `pg_try_advisory_lock` por rodada); registrar em `Startup.cs`
- [X] T040 [US3] 🟣 Assinaturas com `provider_cancel_pending_at` (research R-07): a rodada frequente cancela no provedor quando o pagamento estiver ligado e limpa a marca

**Checkpoint**: P1 completo — MVP de produção (US1–US3).

---

## Phase 6: User Story 4 — Instituição de pagamento invisível (P2)

**Goal**: nenhum nome, id, URL ou mensagem da instituição em telas, e-mails, respostas, rotas ou bundle.
**Independent Test**: buscas no site publicado, respostas e e-mails sem o nome (quickstart #13, #15).

### Tests

- [X] T041 [P] [US4] 🟣 `backend/Pontua.Tests/API/PaymentNeutralityTests.cs`: serializar `PlanOverview`, `PaymentInfo`, `PaymentDetailInfo`, `PaymentCheckoutResult`, `PlanPreviewInfo`, `SavedCardInfo` e os envelopes de erro com dados reais de teste e verificar ausência de "asaas" (case-insensitive), `pay_`, `cus_`, `sub_`, `evt_`, domínios da instituição; renderizar todos os templates de e-mail e verificar o mesmo
- [X] T042 [P] [US4] ⚛️ `frontend/src/__tests__/neutrality.test.ts`: varre `frontend/src` (texto, i18n, nomes de arquivo) por "asaas" (case-insensitive) e falha se encontrar

### Implementation

- [X] T043 [US4] 🟣 Cliente com `notificationDisabled: true` na criação e atualização dos existentes (`DisableCustomerNotificationsAsync` na próxima cobrança e na diária; `provider_notifications_disabled_at`); 400 de documento → `PayerInvalidException` (sem a descrição do provedor) em `BillingService`/`SubscriptionService`
- [X] T044 [US4] 🟣 E-mails em `backend/Pontua.Infra/EmailTemplates/`: `payment-created`, `payment-confirmed`, `payment-overdue` (uma vez por cobrança), `payment-refused` (html + txt, neutros, link para `{App:FrontendBaseUrl}/empresa/plano`), enfileirados pelo outbox da 007 a partir de `PaymentEventService`/`PaymentReconciliationRunner`; destinatários: e-mail de cobrança + responsável sem duplicar; remover o nome de `plan-upgraded.html/.txt`; testes de renderização em `backend/Pontua.Tests/Infra/EmailTemplateRendererTests.cs`
- [X] T045 [US4] 🟣 Varredura do backend fora da camada de integração: comentários XML, mensagens, nomes de log e `failureReason` sem o nome da instituição (`grep -ri asaas backend --include=*.cs` só em `Asaas*`, `AsaasSettings`, `Pontua.DTO/Asaas`, `Startup` de registro e testes do adaptador)
- [X] T046 [US4] ⚛️ Reescrever `frontend/src/i18n/pagamento.pt-BR.json` com os textos de `contracts/ui-routes.md` e remover o nome de `BillingProfileForm.tsx`, `PlanChangeModal.tsx`, `PlanPage.tsx`, `StepPayment.tsx`, `routes.tsx`, `Services/*`, `types/*`, `utils/cpfCnpj.ts`, fixtures e testes (comentários incluídos)

---

## Phase 7: User Story 5 — Pagamento desligável e secrets padronizados (P2)

**Goal**: sem chave a API sobe e só o que cobra fica indisponível; secrets neutros validados.
**Independent Test**: homologação sem chave — ponto funciona, contratar responde "Pagamento temporariamente indisponível…" (quickstart #14).

### Tests

- [X] T047 [P] [US5] 🟣 `backend/Pontua.Tests/Domain/PaymentDisabledTests.cs`: com `DisabledPaymentGatewayAppService`, `plan/change` imediato pago, `pay` e troca de cartão → `PaymentUnavailableException`; downgrade agendado, cancelamento de agendamento, Grátis no bloqueio (marca `provider_cancel_pending_at`), leitura e marcação de ponto funcionam
- [X] T048 [P] [US5] ⚛️ `frontend/src/components/__tests__/PaymentMethodPicker.test.tsx` e `PaymentModeNotice.test.tsx`: `disabled` desabilita as opções com a dica e mostra o aviso

### Implementation

- [X] T049 [US5] 🟣 `SubscriptionService`/`BillingService`: com o gateway desligado, aplicar downgrade/cancelamento localmente com `provider_cancel_pending_at`; `PlanOverview.payments.enabled = false` e `paymentMode = "disabled"`
- [X] T050 [US5] ⚛️ `PaymentMethodPicker.tsx` e `PaymentModeNotice.tsx` com `disabled` ("Pagamento temporariamente indisponível. Tente de novo mais tarde."); botões de pagar desabilitados com o motivo em texto
- [ ] T051 [US5] 🚢 Validar a pipeline (T003) num dry-run: chave de Sandbox com `Asaas__Environment=Production` falha citando `PONTUA_PAYMENT_API_KEY`; chave sem token falha; sem secrets o deploy passa

---

## Phase 8: User Story 6 — Cartão salvo para as próximas cobranças (P3)

**Goal**: salvar com consentimento, usar sem CVV, remover; um por empresa, token cifrado.
**Independent Test**: salvar, usar sem digitar, remover (quickstart #9–#11).

### Tests

- [X] T052 [P] [US6] 🟣 `backend/Pontua.Tests/Infra/AesGcmSecretProtectorTests.cs` (ida e volta, nonce diferente a cada cifra, adulteração falha, chave errada falha) e `backend/Pontua.Tests/Domain/SavedCardServiceTests.cs`: salva só aceita (aprovada/pendente), recusa imediata não salva, tokenização falha → compra segue com `cardSaved=false`, sem chave de cifragem → ignorado, uso com cliente divergente ou token ilegível apaga + `saved_card_unavailable`, recusa com salvo mantém o cartão, cobrança que salvou termina sem pagamento apaga só se ainda for o mesmo, troca de CPF/CNPJ apaga, remover não altera a assinatura
- [X] T053 [P] [US6] ⚛️ `frontend/src/components/__tests__/SavedCardOption.test.tsx` e `SavedCardPanel.test.tsx`: selecionado por padrão, botão "Pagar R$ X com Bandeira •••• final", recusa abre o formulário, `saved_card_unavailable` recarrega, remoção com confirmação em linha, axe

### Implementation

- [X] T054 [US6] 🟣 `ISecretProtector` em `backend/Pontua.Infra.Interfaces/AppServices/ISecretProtector.cs` e `AesGcmSecretProtector` em `backend/Pontua.Infra/AppServices/AesGcmSecretProtector.cs` (AES-256-GCM, nonce 12 bytes, `base64(nonce|tag|cifra)`, chave de `SecuritySettings`); registrar só com a chave presente
- [X] T055 [US6] 🟣 `SavedCardService` em `backend/Pontua.Domain/Services/SavedCardService.cs` (+ interface) conforme research R-10, integrado a `ChangeAsync`, `PayAsync`, `ChangePaymentMethodAsync` (`saveCard` tokeniza antes; `useSavedCard` decifra só na requisição e zera a referência), ao `ApplyAsync` (apagar quando a cobrança que salvou termina sem pagamento) e ao `PUT billing-profile` (troca de CPF/CNPJ limpa `provider_customer_id` e apaga o cartão; `savedCardRemoved`)
- [X] T056 [US6] 🟣 Endpoints `GET`/`DELETE companies/{companyId}/saved-card` (👑; `DELETE` com `[AllowWhenCompanyBlocked]`) em `BillingController.cs`; `PlanOverview.savedCard` e `payments.savedCardEnabled`
- [X] T057 [US6] ⚛️ `frontend/src/components/SavedCardOption.tsx`, `SavedCardPanel.tsx` (na `PlanPage`), caixa "Salvar este cartão…" no `CreditCardForm` (desmarcada; oculta sem `savedCardEnabled`; aviso de substituição), aviso de `cardSaved`; hook `frontend/src/hooks/useSavedCard.ts` (só bandeira/final/data — nunca dados do cartão em Context)

---

## Phase 9: User Story 7 — Upgrade com crédito proporcional (P3)

**Goal**: prévia e primeira cobrança com crédito dos dias não usados; renovações pelo preço cheio.
**Independent Test**: 10º dia de Equipe mensal → upgrade para Empresa com total = cheio − crédito (quickstart #8).

### Tests

- [X] T058 [P] [US7] 🟣 `backend/Pontua.Tests/Domain/ProrationCalculatorTests.cs` (tabela, datas de Brasília): dia da contratação, 10º dia, último dia, mês de 28/31 dias, anual bissexto, bloqueada = 0, sem cobrança confirmada = 0, período não iniciado, mínimo aplicado, truncamento no centavo; `SubscriptionServicePaymentTests.cs`: `ChangeAsync` recalcula (ignora valor da prévia), grava list/credit/amount, `full_amount_cents` e `UpdateSubscriptionAsync(value = cheio, updatePendingPayments = true)` após a confirmação
- [X] T059 [P] [US7] ⚛️ `frontend/src/components/__tests__/ProrationSummary.test.tsx` (com e sem crédito, mínimo aplicado, valores com sinal "−" além da cor, axe)

### Implementation

- [X] T060 [US7] 🟣 `ProrationCalculator` (puro) em `backend/Pontua.Domain/Services/ProrationCalculator.cs` conforme research R-03; uso em `SubscriptionService.ChangeAsync` (assinatura criada com `value = total`) e no `ApplyAsync` (grava `full_amount_cents`; pós-commit volta o valor cheio); a diária reaplica o valor divergente (T039)
- [X] T061 [US7] 🟣 `SubscriptionService.PreviewAsync` + `GET plan/preview?plan=&billingPeriod=` (👑) em `PlanController.cs` com `PlanPreviewInfo` (`changeKind`, `effectiveAt`, próxima cobrança); `400` para combinação inválida ou igual à atual
- [X] T062 [US7] ⚛️ `frontend/src/components/ProrationSummary.tsx` no passo de resumo de `PaymentSteps.tsx` (carrega `GET plan/preview`), `PaymentsList.tsx` mostrando o crédito quando houver

---

## Phase 10: Polish & Cross-Cutting

- [X] T063 [P] 🟣 Teste de vazamento `backend/Pontua.Tests/Integration/CardLeakTests.cs` (skill › testes): checkout com cartão de teste e `saveCard`, logger de captura + EF InMemory + serialização das respostas → número, CVV e token em claro ausentes de logs (inclusive exceções), entidades (exceto `token_encrypted`), respostas e `ToString()` dos DTOs
- [X] T064 [P] ⚛️ Atualizar `PaymentsList.tsx` e `PaymentStatusBadge.tsx` (situações `review`, "Expirada"/"Vencida", forma "Cartão •••• 4242", "Ver PIX"/"Ver boleto"/"Pagar"/"Cancelar" por `canPay`/`canCancel`, sem link externo) e seus testes; confirmar que o chunk de pagamento continua fora do precache em `frontend/vite.config.ts`
- [X] T065 [P] ⚛️ `npm run build` e `grep -ri asaas frontend/dist` = 0 (incluindo source maps); corrigir o que aparecer
- [X] T066 [P] 📚 `docs/PAYMENTS.md` (agente `analyst`): fluxos, estados, conciliação, cartão salvo, pró-rata, secrets por ambiente e cadastro do aviso, sem chaves nem dados reais
- [X] T067 📄 Atualizar `specs/005-pagamento-asaas/spec.md` e `specs/005-pagamento-asaas/contracts/api.md` com nota "substituído pela 008" nos itens alterados (FR-023, US5 cenário 3, R-04, webhook, `invoiceUrl`, sem pró-rata)
- [X] T068 🟣 `dotnet test backend/Pontua.Tests` completo verde (inclui regras 004–007 — SC-008) e ⚛️ `npm test` verde
- [ ] T069 🚢 Deploy de homologação e produção com autorização do responsável pela conta: criar os secrets `PONTUA_PAYMENT_*`/`PONTUA_SECRET_ENCRYPTION_KEY`, publicar backend + frontend juntos, recadastrar o aviso em `/api/webhooks/payments` em cada ambiente, testar `401` sem header, pedir liberação da tokenização em produção, remover `PONTUA_ASAAS_*` após o primeiro deploy verde (quickstart §1)
- [ ] T070 📄 Executar o roteiro do quickstart (§3, cenários 1–19) em homologação e registrar o resultado em `specs/008-pagamento-padrao-skill/quickstart.md`

---

## Dependencies & Execution Order

### Phase dependencies

- **Setup (T001–T003)**: sem dependências; T003 pode ir junto com o backend.
- **Foundational (T004–T018)**: bloqueia todas as histórias. Backend: T006 → T007 → T008; T009–T012 depois de T007; T013 → T014 → T015 (T015 também depende de T006); T016 por último. Frontend T017–T018 só dependem do contrato. Design T004 → T005 em paralelo ao backend.
- **US1 (P1)**: depende da fundação; UI depende de T005.
- **US2 (P1)**: depende da fundação; T033 é usado pelo estado "em análise" da US1.
- **US3 (P1)**: depende da fundação; T037 é o ponto único chamado por US1/US2 — implementar T037 cedo (pode começar junto com US1).
- **US4 (P2)**: depende de US1–US3 para a varredura completa (T045, T046); T043–T044 podem começar após T037.
- **US5 (P2)**: depende da fundação (T014/T015); independente de US4.
- **US6 (P3)**: depende de US1 (fluxo de cartão).
- **US7 (P3)**: depende de US1/US3 (`ChangeAsync` e `ApplyAsync`).
- **Polish**: depois das histórias desejadas; T069–T070 por último.

### Ordem por agente

| Agente | Sequência |
|---|---|
| 🎨 `ux-designer` | T004 → T005 |
| 🟣 `dotnet-developer` | T006 → T007 → T008 → T009–T015 → T016 → T037 → T019–T023, T027 → T028, T030, T031 → T034–T036, T038–T040 → T041, T043–T045 → T047, T049 → T052, T054–T056 → T058, T060, T061 → T063 → T068 |
| ⚛️ `react-developer` | T017–T018 → (após T005) T020, T024–T026 → T029, T032, T033 → T042, T046 → T048, T050 → T053, T057 → T059, T062 → T064, T065 → T068 |
| 🚢 `devops-engineer` | T003 → T051 → T069 |
| 📄 sessão principal / 📚 `analyst` | T001, T002 → T066, T067 → T070 |

### Parallel opportunities

- T002, T003 e o design (T004–T005) em paralelo ao backend da fundação.
- Frontend T017–T018 em paralelo ao backend da fundação.
- Dentro de cada história, os testes marcados [P] rodam juntos (backend × frontend).
- US5 em paralelo a US4; US6 e US7 em paralelo entre si (arquivos de serviço diferentes, coordenar `SubscriptionService`).

## Parallel Example: User Story 1

```text
🟣 T019 SubscriptionServicePaymentTests (cartão)      ⚛️ T020 CreditCardForm.test.tsx
🟣 T021 ChangeAsync com cartão                        ⚛️ T024 CreditCardForm.tsx
🟣 T022 PayAsync / troca de cartão                    ⚛️ T026 remoção do redirecionamento
```

## Implementation Strategy

### MVP (P1: US1 + US2 + US3)

1. Setup + Foundational.
2. T037 (ponto único) → US1 → US2 → US3.
3. **Parar e validar** os cenários 1–7 e 17 do quickstart em homologação. Esse conjunto já remove o
   redirecionamento e garante liberação única; não publicar em produção sem US4 (a rota de aviso e as
   mensagens ainda citariam a instituição) — ver abaixo.

### Entrega incremental

1. MVP (US1–US3) em homologação.
2. US4 + US5 → **primeiro deploy em produção** (backend e frontend juntos, aviso recadastrado).
3. US6 (cartão salvo) → deploy (exige `PONTUA_SECRET_ENCRYPTION_KEY` e tokenização liberada).
4. US7 (pró-rata) → deploy.

## Notes

- [P] = arquivos diferentes, sem dependência pendente.
- Commits com prefixo `fix:` (CLAUDE.md), um por tarefa ou grupo lógico.
- Nenhuma tarefa grava, loga ou devolve dados de cartão; na dúvida, rode T063.
- Testes automatizados nunca usam a conta real da instituição.
