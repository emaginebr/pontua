# Implementation Plan: Pagamento no padrão da skill pagamento-asaas

**Branch**: `008-pagamento-padrao-skill` | **Date**: 2026-12-10 | **Spec**: [spec.md](./spec.md)
**Input**: Feature specification from `/specs/008-pagamento-padrao-skill/spec.md`

## Summary

Leva o pagamento da 005/006 ao padrão da skill `pagamento-asaas`, evoluindo o código existente:

1. **Sem redirecionamento**: cartão digitado no Pontua e enviado na criação da assinatura recorrente
   (1ª cobrança capturada na hora); boleto em PDF por proxy da API; fim da tela de retorno (R-01, R-12).
2. **Liberação conferida e única**: `ApplyAsync` como ponto único, com conferência de valor (`Review`)
   e `applied_at` atômico (R-04).
3. **Conciliação** em `BackgroundService` com advisory lock (R-05).
4. **Instituição invisível**: rota `/api/webhooks/payments`, respostas sem ids/URLs, mensagens fixas,
   coluna neutra, e-mails do Pontua com notificações da instituição desligadas (R-02, R-06).
5. **Pagamento desligável** e **secrets padronizados** (R-07, R-08).
6. **Cartão salvo por empresa** (token AES-GCM) e **crédito proporcional** no upgrade (R-10, R-03).

Decisões em [research.md](./research.md) (R-01 a R-12).

## Technical Context

**Language/Version**: C# 12 / .NET 8 (SDK 9.0.309); TypeScript 5 / React 18
**Primary Dependencies**: os da 005 — ASP.NET Core 8, EF Core 9 + Npgsql, FluentValidation 11, `IHttpClientFactory` para a API REST v3 (skill `dotnet-asaas`: + `tokenizeCreditCard`, `payWithCreditCard`, `subscriptions/{id}/creditCard`, `creditCard` na criação da assinatura); `System.Security.Cryptography.AesGcm` (BCL); frontend sem dependências novas — **nenhum pacote novo**
**Storage**: PostgreSQL — migration `AlignPaymentsWithStandard`: tabelas novas `company_saved_cards`, `payment_reconciliation_runs`; colunas novas em `payments`, `company_subscriptions`, `payment_webhook_events`, `company_billing_profiles`; rename `asaas_customer_id` → `provider_customer_id`; remoção de `invoice_url`/`bank_slip_url` ([data-model.md](./data-model.md))
**Testing**: xUnit + Moq + FluentAssertions + EF InMemory; `AsaasAppService` com `HttpMessageHandler` falso; testes de vazamento e neutralidade; concorrência de `applied_at` e advisory lock contra PostgreSQL real (`PONTUA_TEST_DB`); Vitest + vitest-axe; roteiro no Sandbox ([quickstart.md](./quickstart.md))
**Target Platform**: API Linux/container no k8s atrás de ingress + túnel (forwarded headers ligados); PWA mobile-first
**Project Type**: web-service + PWA + integração externa (feature transversal)
**Performance Goals**: cartão aprovado aplicado na mesma requisição (< 2 min do início ao plano ativo — SC-002); polling 3 s; conciliação ≤ 15 min (SC-003); chamadas ao provedor com timeout 30 s fora de transação longa
**Constraints**: nenhum dado de cartão persistido ou logado (SC-006); nome da instituição fora de toda superfície pública (SC-005); ponto funciona sem chave (SC-007); regras 004–006 intactas salvo pró-rata (SC-008); WCAG 2.1 AA
**Scale/Scope**: poucas empresas pagantes; 5 endpoints novos (preview, boleto.pdf, pay, saved-card GET/DELETE), 4 alterados, 1 rota de aviso trocada; 6 componentes novos, 8 alterados, 4 removidos

Nenhum NEEDS CLARIFICATION pendente (Q1 e Q2 da spec resolvidas).

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

Avaliado contra a constituição **v1.3.0**.

| # | Princípio | Avaliação | Status |
|---|---|---|---|
| I | Skills obrigatórias | Backend: `CompanySavedCard`, `PaymentReconciliationRun` pela `dotnet-architecture`; adaptador pela `dotnet-asaas`; desenho pela `pagamento-asaas`; validadores `dotnet-fluent-validation`; testes `dotnet-test`. Frontend: entidade `savedCard` e serviços pela `react-architecture`; `react-modal`, `react-alert`. | ✅ |
| II | Stack fixa | Nenhum pacote novo; `BackgroundService` nativo (sem Hangfire); AES-GCM da BCL; Fetch API; Context API (dados do cartão **não** vão para Context). | ✅ |
| III | Case de diretórios | Arquivos novos em `Services/`, `hooks/`, `types/`, `Contexts/`. | ✅ |
| IV | Convenções | DTOs com `[JsonPropertyName]` camelCase; `interface` no TS; arrow functions. | ✅ |
| V | Banco | snake_case, PK bigint identity, `fk_*`, `ClientSetNull`, timestamps sem timezone, centavos em `int`, índices únicos. | ✅ |
| VI | Autenticação e segurança | Endpoints novos `[Authorize]` + responsável; único anônimo continua sendo o aviso de pagamento (rota neutra, token em tempo constante) — mesma exceção da 005. Secrets fora do Git. | ✅ (exceção já justificada) |
| VII | Erros no backend | `DomainException → DomainError` com `codigo`; `PaymentUnavailableException` → 503; mensagens fixas em vez da mensagem do provedor. O padrão `StatusCode(500, ex.Message)` **não** é usado nas rotas de pagamento: a mensagem de exceção pode carregar texto do provedor (FR-016) — ver Complexity Tracking. | ⚠️ justificado |
| VIII | Agentes | Contratos antes; `dotnet-developer` (backend), `ux-designer` (passos de pagamento, cartão, cartão salvo, prévia) **antes** do `react-developer`; `devops-engineer` para pipeline/k8s; sessão principal: constituição e specs. | ✅ |
| IX | Acessibilidade | Formulário com rótulos e `autocomplete`, erros ligados ao campo, `aria-live` na espera, confirmação de remoção em linha, alvos de 44 px, bandeira com texto. | ✅ |
| — | Variáveis | + `Security__SecretEncryptionKey`; − `Asaas__RedirectAfterPayment`; `Payment__Provider=asaas` sem `Asaas__ApiKey` passa a significar "desligado" (não derruba a subida). Constituição → **1.4.0** (MINOR). | ✅ (atualização de doc/infra) |

**Resultado do gate (pré-pesquisa)**: aprovado com uma justificativa (VII).
**Re-check pós-design (Fase 1)**: [data-model.md](./data-model.md), [contracts/api.md](./contracts/api.md)
e [contracts/ui-routes.md](./contracts/ui-routes.md) revisados — sem novas violações. Mudanças
incompatíveis com o PWA publicado: `invoiceUrl` some, códigos `payment_declined`/`payment_gateway_unavailable`
renomeados, rota de retorno removida, rota de aviso trocada → **backend e frontend publicados juntos** e
webhook recadastrado no mesmo deploy (a conciliação cobre a janela).

## Project Structure

### Documentation (this feature)

```text
specs/008-pagamento-padrao-skill/
├── plan.md              # Este arquivo
├── research.md          # Fase 0 — R-01 a R-12
├── data-model.md        # Fase 1 — migration AlignPaymentsWithStandard
├── quickstart.md        # Fase 1 — configuração, testes, roteiro no Sandbox
├── contracts/
│   ├── api.md           # Fase 1 — delta da API e do aviso de pagamento
│   └── ui-routes.md     # Fase 1 — delta de telas e componentes
├── checklists/requirements.md
└── tasks.md             # Fase 2 (/speckit.tasks)
```

### Source Code (repository root)

```text
backend/
├── Pontua.DTO/
│   ├── Settings/AsaasSettings.cs              # − RedirectAfterPayment; ApiKey vazio = desligado
│   ├── Settings/PaymentsSettings.cs           # NOVO: mínimo, PIX 24 h, boleto +3, intervalos da conciliação, polling 30 s
│   ├── Settings/SecuritySettings.cs           # NOVO: SecretEncryptionKey (32 bytes base64, opcional)
│   ├── Asaas/AsaasDtos.cs                     # + creditCard/holderInfo/token/remoteIp, tokenize, payWithCreditCard;
│   │                                          #   − callback; ToString() = "***" nos de cartão
│   ├── Billing/                               # PaymentInfo/PaymentDetailInfo sem URLs (+card, list/credit, canPay);
│   │                                          #   NOVOS PaymentInsertInfo, CreditCardInfo, CreditCardHolderInfo,
│   │                                          #   SavedCardInfo, PaymentCheckoutResult
│   ├── Payments/                              # porta: + cartão/token, PayWithCard, UpdateCard, Tokenize, GetBankSlipPdf
│   └── Plans/                                 # PlanOverview (+payments, savedCard, card), PlanPreviewInfo (NOVO),
│                                              #   PlanChangeInsertInfo (+payment)
├── Pontua.Infra.Interfaces/
│   ├── AppServices/IAsaasAppService.cs        # + TokenizeCreditCard, PayWithCreditCard, UpdateSubscriptionCreditCard, DownloadBankSlip
│   ├── AppServices/IPaymentGatewayAppService.cs  # + métodos de cartão; Mode inclui "disabled"
│   ├── AppServices/ISecretProtector.cs        # NOVO
│   └── Repository/IBillingRepository.cs       # + saved card, applied_at atômico, pendentes p/ conciliação, runs
├── Pontua.Domain/
│   ├── Enums/                                 # PaymentStatus.Review; PaymentWebhookOutcome (NOVO)
│   ├── Models/                                # CompanySavedCard, PaymentReconciliationRun (NOVOS); Payment, CompanySubscription,
│   │                                          #   CompanyBillingProfile (ProviderCustomerId), PaymentWebhookEvent (+Outcome)
│   ├── Exceptions/PaymentUnavailableException.cs, PaymentRefusedException.cs  # NOVOS (substituem PaymentGatewayException/declined)
│   ├── Services/
│   │   ├── ProrationCalculator.cs             # NOVO (puro)
│   │   ├── PaymentCardRules.cs                # NOVO (puro): Luhn, validade, CVV, CEP, telefone
│   │   ├── SavedCardService.cs                # NOVO
│   │   ├── PaymentReconciliationRunner.cs     # NOVO: lógica das rodadas (o worker só agenda)
│   │   ├── PaymentEventService.cs             # ApplyAsync único: valor, applied_at, outcome; efeitos de cartão salvo
│   │   ├── SubscriptionService*.cs            # ChangeAsync com cartão/token + pró-rata; preview; troca de cartão
│   │   ├── BillingService.cs                  # pay renewal, boleto pdf, cancel; perfil apaga cartão salvo
│   │   └── PaymentMapper.cs                   # sem URLs/ids do provedor; mensagens fixas
│   ├── Templates de e-mail (chaves)           # payment-created, payment-confirmed, payment-overdue, payment-refused
│   └── Validators/PaymentInsertInfoValidator.cs  # NOVO, mensagens fixas
├── Pontua.Infra/
│   ├── AppServices/AsaasAppService.cs         # métodos novos (skill dotnet-asaas); notificationDisabled
│   ├── AppServices/AsaasPaymentGatewayAppService.cs, SimulatedPaymentGatewayAppService.cs  # cartão
│   ├── AppServices/DisabledPaymentGatewayAppService.cs  # NOVO
│   ├── AppServices/AesGcmSecretProtector.cs   # NOVO
│   ├── Workers/PaymentReconciliationService.cs  # NOVO BackgroundService + pg_try_advisory_lock
│   ├── EmailTemplates/                        # 4 novos (html+txt); plan-upgraded sem o nome
│   ├── Repository/BillingRepository.cs, Context/PontuaContext.cs, Migrations/AlignPaymentsWithStandard
├── Pontua.Application/Startup.cs              # gateway desligado, protector, worker, PaymentsSettings
├── Pontua.API/
│   ├── Controllers/PaymentWebhookController.cs   # substitui AsaasWebhookController (rota neutra)
│   ├── Controllers/BillingController.cs       # + boleto.pdf, pay, saved-card
│   ├── Controllers/PlanController.cs          # + preview; change/payment-method com PaymentInsertInfo; 402/409/503
│   ├── Filters/SensitivePayloadAttribute.cs   # NOVO
│   └── appsettings*.json                      # − RedirectAfterPayment; + Payments, Security
└── Pontua.Tests/                              # unitários, vazamento, neutralidade, conciliação, webhook

frontend/src/
├── types/payment.ts, plan.ts                  # PaymentInsertInfo, SavedCardInfo, PlanPreviewInfo; sem invoiceUrl
├── Services/paymentService.ts, planService.ts, billingService.ts  # preview, pay, boleto (blob), saved-card
├── hooks/usePaymentStatus.ts                  # NOVO (polling 3 s / 30 min)
├── hooks/useSavedCard.ts (+ Context se necessário pela react-architecture; nunca dados do cartão)
├── components/                                # CreditCardForm, SavedCardOption, SavedCardPanel, ProrationSummary,
│                                              #   PixPanel, BoletoPanel (NOVOS); PaymentSteps, PlanChangeModal,
│                                              #   PaymentMethodPicker, PaymentModeNotice, PaymentsList, PaymentStatusBadge,
│                                              #   PlanBillingBlocks (ALTERADOS); CardRedirectModal, PaymentInstructions (REMOVIDOS)
├── pages/PlanPage.tsx, signup/StepPayment.tsx, ContractPlanPage; PaymentReturnPage (REMOVIDA)
├── utils/cardRules.ts (NOVO), paymentReturn.ts (REMOVIDO), externalNavigation.ts (revisar)
├── routes.tsx                                 # /pagamento/retorno → redirect /empresa/plano
└── i18n/pagamento.pt-BR.json                  # neutro

docs/design/                                   # ux-designer: passos de pagamento, cartão, cartão salvo, prévia
.github/workflows/deploy-prod.yml, deploy/k8s/ # devops-engineer: secrets PONTUA_PAYMENT_*, PONTUA_SECRET_ENCRYPTION_KEY
.env.example, docker-compose.yml               # PONTUA_HOMOLOG_* mapeados
.specify/memory/constitution.md, CLAUDE.md     # sessão principal: variáveis (1.4.0) e tecnologias
```

**Structure Decision**: mantém a Clean Architecture da 001 e o PWA da 002; nenhum projeto novo.

### Execução por agente (Princípio VIII)

| Ordem | Escopo | Agente | Depende de |
|---|---|---|---|
| 1 | Settings, porta e adaptador (skill `dotnet-asaas`), gateway desligado, protector, migration, `ApplyAsync` (valor + `applied_at`), cartão no `ChangeAsync`/pay/troca de cartão, pró-rata + preview, cartão salvo, webhook neutro, worker de conciliação, e-mails, filtros, mensagens fixas, testes (incl. vazamento e neutralidade) | `dotnet-developer` | [api.md](./contracts/api.md) |
| 1 (paralelo) | Mockups/specs: `CreditCardForm`, `SavedCardOption`, `SavedCardPanel`, `ProrationSummary`, `PixPanel`, `BoletoPanel`, estados de erro/espera, aviso de pagamento indisponível | `ux-designer` | [ui-routes.md](./contracts/ui-routes.md) |
| 2 | Tipos/serviços/hooks, componentes, remoção do redirecionamento, i18n neutro, testes (persistência zero, axe, grep) | `react-developer` | 1 (ambos) |
| 2 (paralelo) | Pipeline com `PONTUA_PAYMENT_*`/`PONTUA_SECRET_ENCRYPTION_KEY` e validação; Secret/ConfigMap k8s (− RedirectAfterPayment); compose e `.env.example` com `PONTUA_HOMOLOG_*` | `devops-engineer` | 1 (nomes das variáveis) |
| 3 | Constituição 1.4.0, `CLAUDE.md` | sessão principal | 1 |
| 4 | `docs/PAYMENTS.md` sem chaves nem dados reais | `analyst` | 2 |
| 5 | Roteiro do quickstart em homologação; deploy com recadastro do webhook (autorização do responsável) | sessão principal + `devops-engineer` | 2, 3 |

### Fluxos-chave de design

- **Cartão na contratação/upgrade** (`SubscriptionService.ChangeAsync`):
  1. valida perfil, `PaymentInsertInfo`, cotação (`ProrationCalculator`) e garante o cliente (com
     `notificationDisabled`);
  2. transação curta com trava: grava a tentativa `Pending` (índice único; tentativa igual → 409;
     diferente → cancela a anterior) com `list/credit/amount`;
  3. fora da trava: se `saveCard`, tokeniza (falha → segue com o cartão digitado); se `useSavedCard`,
     decifra; `CreateSubscriptionAsync` com `creditCard`/`creditCardToken`, `remoteIp`, `value = total`;
  4. recusa → tentativa `Declined`, `402`; erro 400 → `Canceled`, `400 card_invalid`; indisponível →
     `Canceled`, `503`;
  5. aprovada → grava `provider_*`, cartão (`card_brand/last4`), cartão salvo (upsert) e chama
     `ApplyAsync` (relê, confere valor, `applied_at`); após o commit, `UpdateSubscriptionAsync(value =
     cheio)` quando houve crédito. Falha ao gravar depois da criação no provedor → cancela a assinatura
     órfã (compensação da 005).
- **Renovação vencida com cartão** (`BillingService.PayAsync`): `payWithCreditCard` na cobrança existente →
  `ApplyAsync` → desbloqueio (regra da 005).
- **Conciliação**: `PaymentReconciliationService` (worker) → `pg_try_advisory_lock(<constante>)` →
  `PaymentReconciliationRunner.RunFrequentAsync` / `RunDailyAsync` (marca em
  `payment_reconciliation_runs`) → cada item em escopo e `try/catch` próprios.
- **Pagamento desligado**: `DisabledPaymentGatewayAppService` lança `PaymentUnavailableException`; o
  `SubscriptionService` aplica downgrade/cancelamento localmente e marca `provider_cancel_pending_at`.

## Complexity Tracking

| Violação | Por que é necessária | Alternativa mais simples rejeitada porque |
|---|---|---|
| Endpoint anônimo `/api/webhooks/payments` (Princípio VI) | a instituição não envia JWT; autentica por token em tempo constante | mesma exceção já aceita na 005; polling puro não cumpre SC-002/SC-003 sozinho |
| Rotas de pagamento não devolvem `ex.Message` no 500 (Princípio VII) | mensagens de exceção podem conter texto da instituição ou trechos de dados de cartão (FR-016, FR-018) | `StatusCode(500, ex.Message)` vazaria o nome da instituição e possivelmente dados sensíveis; usa-se a mensagem fixa "Não foi possível concluir o pagamento agora…" e o erro vai ao log interno sem dados sensíveis |
| Dados do cartão passam pela API (amplia o escopo PCI para SAQ D) | exigência da skill (sem redirecionamento) e da clarificação da spec | manter a fatura hospedada viola FR-001; tokenização no navegador exigiria o SDK JS da instituição, proibido pela skill (provedor invisível) |
