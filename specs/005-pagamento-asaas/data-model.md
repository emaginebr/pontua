# Data Model: Pagamento real dos planos pelo Asaas

**Feature**: `005-pagamento-asaas` · Base: [004 data-model.md](../004-planos-assinatura/data-model.md)

Convenções da constituição (Princípio V): snake_case plural, PK `{entidade}_id` bigint identity,
`fk_{pai}_{filho}`, `ClientSetNull`, `timestamp without time zone` em UTC, enums como `smallint`,
valores em centavos (`int`).

Migration única: **`AddAsaasPayments`**.

## Enums novos (Domain)

| Enum | Valores |
|---|---|
| `PaymentMethod` | `Pix = 1`, `Boleto = 2`, `CreditCard = 3` |
| `PaymentKind` | `Contract = 1` (Grátis → pago), `Change = 2` (upgrade/periodicidade entre pagos), `Renewal = 3` |
| `PaymentStatus` | `Pending = 1`, `Confirmed = 2`, `Overdue = 3`, `Canceled = 4`, `Refunded = 5`, `Declined = 6` |

`PaymentResult` (004) continua no histórico `plan_changes`.

## Tabela nova: `company_billing_profiles` (FR-001, FR-002)

| Coluna | Tipo | Regra |
|---|---|---|
| `company_billing_profile_id` | bigint identity PK | |
| `company_id` | bigint not null | FK `fk_company_company_billing_profile`; **índice único** |
| `name` | varchar(120) not null | nome ou razão social |
| `cpf_cnpj` | varchar(14) not null | só dígitos; CPF (11) ou CNPJ (14) com dígitos verificadores válidos |
| `email` | varchar(260) not null | e-mail de cobrança (o Asaas envia as cobranças para ele) |
| `asaas_customer_id` | varchar(60) null | `cus_…`; preenchido na 1ª cobrança |
| `updated_by_user_id` | bigint null | FK `fk_user_company_billing_profile` |
| `created_at` / `updated_at` | timestamp not null | |

## Tabela nova: `payments` (cobranças — FR-017)

| Coluna | Tipo | Regra |
|---|---|---|
| `payment_id` | bigint identity PK | |
| `company_id` | bigint not null | FK `fk_company_payment`; índice `(company_id, created_at desc)` |
| `kind` | smallint not null | `PaymentKind` |
| `plan` / `billing_period` | smallint not null | plano e periodicidade cobrados |
| `amount_cents` | int not null | |
| `method` | smallint not null | `PaymentMethod` |
| `status` | smallint not null | `PaymentStatus` |
| `due_date` | date not null | vencimento informado pelo Asaas |
| `provider_payment_id` | varchar(60) null | `pay_…`; **índice único** (quando não nulo) |
| `provider_subscription_id` | varchar(60) null | `sub_…` a que a cobrança pertence |
| `invoice_url` | varchar(500) null | fatura do Asaas (PIX, boleto e cartão) |
| `bank_slip_url` | varchar(500) null | PDF do boleto |
| `period_start` / `period_end` | timestamp null | vigência que esta cobrança paga (renovação: fim anterior → +1 ciclo) |
| `failure_reason` | varchar(260) null | motivo legível da recusa/cancelamento |
| `last_synced_at` | timestamp null | última consulta ao Asaas (reconciliação a cada ≥ 30 s — R-05) |
| `created_by_user_id` | bigint null | FK `fk_user_payment`; `null` nas renovações geradas pelo Asaas |
| `confirmed_at` / `canceled_at` / `refunded_at` | timestamp null | |
| `created_at` / `updated_at` | timestamp not null | |

Índice único parcial **`ix_payments_company_pending_change`** em `(company_id) WHERE kind IN (1, 2)
AND status = 1` — no máximo uma tentativa de troca pendente por empresa (FR-007).

Instruções de PIX (payload e imagem) e linha digitável do boleto **não são gravadas**: são buscadas
no Asaas quando a tela pede (o QR do PIX expira).

## Tabela nova: `payment_webhook_events` (FR-014, FR-015)

| Coluna | Tipo | Regra |
|---|---|---|
| `payment_webhook_event_id` | bigint identity PK | |
| `provider_event_id` | varchar(80) not null | `id` do evento do Asaas; **índice único** (idempotência) |
| `event` | varchar(60) not null | ex.: `PAYMENT_CONFIRMED` |
| `provider_payment_id` | varchar(60) null | |
| `received_at` | timestamp not null | |
| `processed_at` | timestamp null | |
| `error` | varchar(500) null | falha de negócio registrada (o webhook responde 200 mesmo assim) |

O corpo do evento **não** é gravado (contém dados do cliente).

## Tabela alterada: `company_subscriptions`

| Coluna | Tipo | Regra |
|---|---|---|
| `payment_method` | smallint null | meio das renovações; `null` no Grátis |
| `provider_subscription_id` | varchar(60) null | assinatura vigente no Asaas; `null` no Grátis e nas pagas da 004 (R-10) |
| `blocked_at` | timestamp null | início do bloqueio por falta de pagamento (R-06) |
| `blocked_payment_id` | bigint null | FK `fk_payment_company_subscription_blocked`: cobrança que causou o bloqueio |

Índice parcial `ix_company_subscriptions_blocked` em `(company_id) WHERE blocked_at IS NOT NULL`
não é necessário (a consulta do filtro já usa o índice único de `company_id`).

Invariantes:

- `blocked_at` não nulo ⇒ `plan ≠ Free`.
- `plan ≠ Free` e `provider = asaas` ⇒ `provider_subscription_id` não nulo, exceto assinaturas
  pagas herdadas do simulado (R-10).

## Tabela alterada: `plan_changes`

| Coluna | Tipo | Regra |
|---|---|---|
| `payment_id` | bigint null | FK `fk_payment_plan_change`: cobrança que efetivou a mudança |
| `kind` | — | novo valor `PlanChangeKind.Blocked` e `Unblocked` (bloqueio e desbloqueio também vão ao histórico) |

## Transições

### Cobrança (`payments.status`)

```text
Pending ──confirmado/recebido──▶ Confirmed ──estorno/contestação──▶ Refunded (renovação: bloqueia)
   │ vencida (OVERDUE)           ▲
   ├──────────▶ Overdue ─────────┘ pago depois
   │ nova escolha / vencida (troca) / downgrade Grátis no bloqueio
   └──────────▶ Canceled ──pago mesmo assim──▶ Refunded (estorno automático, FR-016)
Pending ──cartão recusado──▶ Declined (troca: tentativa encerrada; renovação: o Asaas tenta de novo)
```

### Assinatura da empresa (efeitos)

| Evento | Efeito |
|---|---|
| Confirmação de `Contract`/`Change` pendente | cancela a assinatura anterior no Asaas (se houver), `StartPeriod(destino, confirmado_em)`, grava `plan_changes` (`Upgrade` ou `PeriodChange`) com `payment_id` |
| `Contract`/`Change` vencida ou cancelada | cancela a assinatura nova no Asaas; nada muda |
| `PAYMENT_CREATED` de renovação | insere `payments` (`Renewal`, `Pending`) |
| Confirmação de `Renewal` | `StartPeriod(mesmo plano, period_end anterior)`, `Renewal` no histórico; se bloqueada → desbloqueia (`Unblocked`) |
| Renovação vencida / estornada / contestada, ou `period_end + 1 dia` sem confirmação | `blocked_at = agora`, `blocked_payment_id`, `Blocked` no histórico |
| Virada com downgrade agendado para pago | assinatura já atualizada no agendamento (R-03); a confirmação da renovação aplica o destino (`DowngradeApplied`) |
| Virada com downgrade agendado para o Grátis | cancela a assinatura no Asaas, `StartPeriod(Free)`, `DowngradeApplied` |
| Downgrade para o Grátis com empresa bloqueada e dentro do Grátis | cancela a assinatura e a cobrança vencida no Asaas, `StartPeriod(Free, agora)`, limpa bloqueio, `DowngradeApplied` + `Unblocked` |

## Regras de checagem novas

| Ação | Recusa quando | Resposta |
|---|---|---|
| Qualquer POST/PUT/PATCH/DELETE em `api/companies/{id}/…` sem `[AllowWhenCompanyBlocked]` | `blocked_at` não nulo | 422 `company_blocked` |
| Aceitar convite | empresa bloqueada | 422 `company_blocked` |
| Trocar para plano pago com a empresa bloqueada | sempre | 422 `company_blocked` (pagar a vencida ou ir para o Grátis) |
| Contratar/trocar para plano pago | sem perfil de cobrança | 422 `billing_profile_required` |
| Marcação offline | horário ≥ `blocked_at` | item recusado no lote |
