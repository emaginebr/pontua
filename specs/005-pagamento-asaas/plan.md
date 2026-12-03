# Implementation Plan: Pagamento real dos planos pelo Asaas

**Branch**: `005-pagamento-asaas` | **Date**: 2026-12-03 | **Spec**: [spec.md](./spec.md)
**Input**: Feature specification from `/specs/005-pagamento-asaas/spec.md`

## Summary

Troca o pagamento simulado da 004 por cobrança real no **Asaas** (sandbox primeiro), mantendo as
regras de plano e limite:

1. **Integração REST v3** pela skill `dotnet-asaas` (`AsaasSettings`, `IAsaasAppService`, webhook
   com token), atrás de uma porta de pagamento nova e assíncrona; o simulado continua para dev e
   testes (R-01, R-02, R-09).
2. **Assinatura recorrente** por plano pago: contratar/upgrade cria assinatura no Asaas e o plano
   muda só quando a 1ª cobrança é confirmada; downgrade agendado ajusta a assinatura; cartão é pago
   na fatura segura do Asaas (o Pontua nunca vê cartão) (R-03, R-04).
3. **Webhook idempotente + reconciliação** por consulta ao Asaas nas leituras (R-05).
4. **Bloqueio da empresa** quando a renovação vence sem pagamento: filtro global com allowlist
   (`[AllowWhenCompanyBlocked]`), marcações offline filtradas pelo horário, desbloqueio ao pagar ou
   ao ir para o Grátis na hora (R-06).
5. **Dados de cobrança** da empresa (nome, CPF/CNPJ, e-mail) e histórico de cobranças (R-07, R-08).
6. **App**: fluxo de pagamento em passos no `PlanChangeModal` (dados → meio → PIX/boleto/cartão com
   espera ao vivo), cobranças na página do plano, aviso de bloqueio em todas as telas e ponto
   desabilitado (R-11).

Decisões em [research.md](./research.md) (R-01 a R-11).

## Technical Context

**Language/Version**: C# 12 / .NET 8 (SDK 9.0.309); TypeScript 5 / React 18
**Primary Dependencies**: ASP.NET Core 8, EF Core 9 + Npgsql, FluentValidation 11, `IHttpClientFactory` (nativo) para a API REST v3 do Asaas; frontend sem dependências novas (QR vem pronto do Asaas como imagem) — **nenhum pacote novo**
**Storage**: PostgreSQL — 3 tabelas novas (`company_billing_profiles`, `payments`, `payment_webhook_events`), colunas novas em `company_subscriptions` (`payment_method`, `provider_subscription_id`, `blocked_at`, `blocked_payment_id`) e `plan_changes.payment_id`; migration `AddAsaasPayments`
**Testing**: xUnit + Moq + FluentAssertions + EF InMemory; `AsaasAppService` com `HttpMessageHandler` falso; webhook concorrente/idempotência contra PostgreSQL real (`PONTUA_TEST_DB`); Vitest + vitest-axe; roteiro no sandbox (quickstart)
**Target Platform**: API Linux/container no k8s (hoje 1 réplica; nada depende de job em memória), Asaas sandbox; PWA mobile-first
**Project Type**: web-service + PWA (feature transversal) + integração externa
**Performance Goals**: plano ativo ≤ 1 min após a confirmação (SC-002); filtro de bloqueio = 1 consulta indexada por requisição mutável; chamadas ao Asaas com timeout 30 s, nunca dentro de transação longa com a trava retida mais que o necessário
**Constraints**: nenhum dado de cartão no Pontua; CPF/CNPJ, chave e token fora de logs (SC-005); troca sandbox → produção só por configuração (SC-006); regras de limite da 004 intactas (SC-007); WCAG 2.1 AA
**Scale/Scope**: poucas empresas pagantes no início; 8 endpoints novos (2 perfil, 1 meio, 3 cobranças, 1 webhook + alteração do `plan/change`), 4 componentes de tela novos, 6 telas alteradas

Nenhum NEEDS CLARIFICATION pendente (os três da spec foram resolvidos em Clarifications).

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

Avaliado contra a constituição **v1.2.1**.

| # | Princípio | Avaliação | Status |
|---|---|---|---|
| I | Skills obrigatórias | Backend: entidades `CompanyBillingProfile`, `Payment`, `PaymentWebhookEvent` pela `dotnet-architecture`; integração pela skill **`dotnet-asaas`**; validadores pela `dotnet-fluent-validation`; testes `dotnet-test`. Frontend: entidades `billingProfile`/`payment` pela `react-architecture`; modais pela `react-modal`; toasts pela `react-alert`. | ✅ |
| II | Stack fixa | Nenhum pacote novo; `HttpClient` nativo; Fetch API no frontend. | ✅ |
| III | Case de diretórios | Arquivos novos em `Contexts/`, `Services/`, `hooks/`, `types/`. | ✅ |
| IV | Convenções de código | DTOs do Pontua com `[JsonPropertyName]` camelCase; DTOs do Asaas camelCase conforme a skill; enums como string camelCase na API. | ✅ |
| V | Banco de dados | snake_case, PK bigint identity, `fk_{pai}_{filho}`, `ClientSetNull`, timestamps sem timezone, centavos em `int`, índices únicos de idempotência. | ✅ |
| VI | Autenticação | Endpoints novos `[Authorize]` + `RequireOwnerAsync`; único anônimo é o webhook, protegido por token em tempo constante (exceção justificada abaixo). | ✅ |
| VII | Erros no backend | `DomainException → DomainError`, `Exception → 500`; nova `PaymentGatewayException` → 503 `payment_gateway_unavailable`; `CompanyBlockedException` (`codigo`). Webhook responde 200 a eventos autenticados mesmo com erro de negócio (registrado). | ✅ |
| VIII | Agentes especializados | Contrato antes; `dotnet-developer` (backend), `ux-designer` (fluxo de pagamento e bloqueio) **antes** do `react-developer`. | ✅ |
| IX | Acessibilidade | Meio de pagamento como `radiogroup`; QR com `alt` e código copiável (alternativa ao QR); espera anunciada em `aria-live`; bloqueio em `role="alert"`; botões desabilitados com motivo em texto. | ✅ |
| — | Variáveis de ambiente | **Novas**: `Payment__Provider`, `Asaas__Environment`, `Asaas__ApiKey` (secret), `Asaas__WebhookToken` (secret), `Asaas__UserAgent`. Atualizar a tabela da constituição, `.env.example`, compose e manifestos k8s (secret). | ✅ (atualização de doc/infra) |

**Resultado do gate (pré-pesquisa)**: aprovado.
**Re-check pós-design (Fase 1)**: [data-model.md](./data-model.md), [contracts/api.md](./contracts/api.md)
e [contracts/ui-routes.md](./contracts/ui-routes.md) revisados — sem violações. `paymentMethod`,
`pendingPayment`, `blocked` e os códigos novos são aditivos; o `POST plan/change` passa a responder
`202 pending` no provedor real, e o PWA antigo trataria isso como sucesso sem plano trocado — publicar
backend e frontend juntos.

## Project Structure

### Documentation (this feature)

```text
specs/005-pagamento-asaas/
├── plan.md              # Este arquivo
├── research.md          # Fase 0 — R-01 a R-11
├── data-model.md        # Fase 1 — tabelas, transições, regras de bloqueio
├── quickstart.md        # Fase 1 — sandbox, configuração, roteiro de validação
├── contracts/
│   ├── api.md           # Fase 1 — delta da API REST + webhook
│   └── ui-routes.md     # Fase 1 — delta de telas
├── checklists/requirements.md
└── tasks.md             # Fase 2 (/speckit.tasks)
```

### Source Code (repository root)

```text
backend/
├── Pontua.DTO/
│   ├── Settings/AsaasSettings.cs              # NOVO (skill dotnet-asaas) + PaymentSettings.Provider
│   ├── Asaas/AsaasDtos.cs                     # NOVO: customer, subscription, payment, pixQrCode,
│   │                                          #   identificationField, webhook event, erros
│   ├── Billing/                               # NOVO: BillingProfileInfo/InsertInfo, PaymentInfo,
│   │                                          #   PaymentDetailInfo, PaymentMethodInsertInfo
│   ├── Payments/                              # porta: requests/responses do gateway (evolui os da 004)
│   └── Plans/                                 # PlanOverview (+paymentMode, pendingPayment, blocked…),
│                                              #   PlanChangeInsertInfo (+paymentMethod), CompanyPlanSummary (+blocked)
├── Pontua.Infra.Interfaces/
│   ├── AppServices/IAsaasAppService.cs        # NOVO (skill)
│   ├── AppServices/IPaymentGatewayAppService.cs  # REESCRITO (R-02)
│   └── Repository/IBillingRepository.cs       # NOVO: perfis, cobranças, eventos
├── Pontua.Domain/
│   ├── Enums/                                 # NOVO PaymentMethod, PaymentKind, PaymentStatus; PlanChangeKind + Blocked/Unblocked
│   ├── Models/                                # NOVO CompanyBillingProfile, Payment, PaymentWebhookEvent;
│   │                                          #   CompanySubscription + PaymentMethod, ProviderSubscriptionId, BlockedAt…
│   ├── Exceptions/                            # NOVO CompanyBlockedException, PaymentGatewayException
│   ├── Interfaces/                            # NOVO IBillingService, IPaymentEventService
│   ├── Services/                              # NOVO BillingService (perfil, cobranças, meio),
│   │                                          #   PaymentEventService (webhook + reconciliação);
│   │                                          #   SubscriptionService: ChangeAsync assíncrono, agendamento
│   │                                          #   sincroniza Asaas, EnsureCurrentAsync com bloqueio (sem o
│   │                                          #   fallback da 004); PunchService.SyncOfflineAsync filtra;
│   │                                          #   InvitationService.AcceptAsync checa bloqueio
│   └── Validators/                            # NOVO BillingProfileInsertInfoValidator (CPF/CNPJ)
├── Pontua.Infra/
│   ├── AppServices/AsaasAppService.cs         # NOVO (skill)
│   ├── AppServices/AsaasPaymentGatewayAppService.cs  # NOVO
│   ├── AppServices/SimulatedPaymentGatewayAppService.cs  # adaptado à porta nova
│   ├── Repository/BillingRepository.cs        # NOVO
│   ├── Context/PontuaContext.cs               # Fluent API
│   └── Migrations/                            # AddAsaasPayments
├── Pontua.Application/Startup.cs              # DI, HttpClient nomeado, validação na subida, escolha do provedor
├── Pontua.API/
│   ├── Controllers/BillingController.cs       # NOVO: billing-profile, payments, payment-method
│   ├── Controllers/AsaasWebhookController.cs  # NOVO
│   ├── Controllers/PlanController.cs          # 202 pending
│   ├── Filters/CompanyBlockFilter.cs + AllowWhenCompanyBlockedAttribute.cs  # NOVO (R-06)
│   └── appsettings*.json                      # Asaas (sem segredos), Payment:Provider
└── Pontua.Tests/                              # Domain (Billing, PaymentEvent, Subscription), Infra (Asaas
                                               #   com handler falso), API (filtro, webhook), Integration

frontend/src/
├── types/billing.ts, payment.ts               # NOVOS
├── Services/billingService.ts, paymentService.ts
├── Contexts/BillingContext.tsx + hooks/useBilling.ts
├── components/                                # BillingProfileForm, PaymentMethodPicker, PaymentInstructions,
│                                              #   PaymentsList, CompanyBlockedBanner; PlanChangeModal em passos;
│                                              #   SimulatedPaymentNotice → aviso por paymentMode
├── pages/                                     # PlanPage, CompanyPage, ClockPage (ponto), telas de criação (bloqueio)
├── Services/offlineQueue (ou equivalente)     # item recusado company_blocked
└── i18n/pt-BR.json                            # namespace pagamento

docs/design/                                   # ux-designer: fluxo de pagamento, cobranças, bloqueio
deploy/k8s/pontua/                             # secret com Asaas__ApiKey/WebhookToken; configmap Payment__Provider
.env.example, docker-compose.yml, .specify/memory/constitution.md
```

**Structure Decision**: mantém a Clean Architecture da 001 e o PWA da 002; nenhum projeto novo.

### Execução por agente (Princípio VIII)

| Ordem | Escopo | Agente | Depende de |
|---|---|---|---|
| 1 | Skill `dotnet-asaas` (settings, DTOs, `AsaasAppService`, webhook), porta nova, gateway Asaas + simulado adaptado, migration, `BillingService`, `PaymentEventService`, mudanças no `SubscriptionService`, filtro de bloqueio, endpoints, testes | `dotnet-developer` | [api.md](./contracts/api.md) |
| 1 (paralelo) | Mockups: passos do `PlanChangeModal` (dados, meio, PIX/boleto/cartão, espera, confirmado, erros), cobranças e dados na `PlanPage`, `CompanyBlockedBanner`, ponto bloqueado, ações desabilitadas | `ux-designer` | [ui-routes.md](./contracts/ui-routes.md) |
| 2 | Entidades `billing`/`payment`, fluxo de pagamento, cobranças, bloqueio nas telas, fila offline, i18n, testes | `react-developer` | 1 (ambos) |
| 3 | Constituição, `.env.example`, compose, manifestos k8s (secret/configmap) | sessão principal + `devops-engineer` para o k8s | 1 |
| 4 | Roteiro do quickstart no sandbox (homologação com reconciliação; produção com webhook) | sessão principal | 2, 3 |

### Fluxos-chave de design

- **Contratar/upgrade** (`SubscriptionService.ChangeAsync`, imediato):
  1. fora da transação: valida perfil de cobrança (`billing_profile_required`) e garante o cliente
     no Asaas;
  2. transação curta com trava: `EnsureCurrent`, recusa se bloqueada (exceto Grátis), cancela a
     tentativa pendente anterior (marca `Canceled`; cancelamento no Asaas após o commit);
  3. fora da trava: `CreateSubscriptionAsync` no Asaas (falha → 503, nada gravado);
  4. transação curta: grava `payments` `Pending` (índice único garante uma só); se o Asaas
     respondeu já confirmado (simulado/cartão síncrono), aplica como no webhook.
  Se o passo 4 falhar após criar no Asaas, a assinatura órfã é cancelada (compensação) e o erro
  sobe.
- **Confirmação** (`PaymentEventService.ApplyAsync(providerPaymentId, status)`), usada pelo webhook
  e pela reconciliação: trava a assinatura, localiza `payments` (ou cria a de renovação pelo
  `provider_subscription_id`), aplica a transição de [data-model.md](./data-model.md) uma única vez
  (status já final → sem efeito).
- **Virada** (`EnsureCurrentAsync`): com provedor real não cobra mais na virada. Vencida sem
  confirmação: se há agendamento para o Grátis → aplica e cancela a assinatura; senão, após
  `period_end + 1 dia` → bloqueia. A renovação confirmada avança a vigência (webhook). Provedor
  simulado: mantém a renovação instantânea da 004 (aprovando) e bloqueia quando configurado para
  recusar.
- **Filtro de bloqueio**: `IAsyncActionFilter` global; lê `companyId` da rota; método mutável e
  ação sem `[AllowWhenCompanyBlocked]` → consulta `blocked_at` (índice único por empresa) → 422.

## Complexity Tracking

| Violação | Por que é necessária | Alternativa mais simples rejeitada porque |
|---|---|---|
| Endpoint anônimo (`/api/webhooks/asaas`) fora do JWT (Princípio VI) | o Asaas não envia JWT; autentica pelo header `asaas-access-token` | não há como o Asaas obter um JWT do Pontua; polling puro atrasaria a confirmação (SC-002) |
