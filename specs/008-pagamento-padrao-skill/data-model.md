# Data Model: Pagamento no padrão da skill pagamento-asaas

**Feature**: `008-pagamento-padrao-skill` · Base: [005 data-model.md](../005-pagamento-asaas/data-model.md)

Convenções da constituição (Princípio V) e da 005: snake_case, PK `{entidade}_id` bigint identity,
`fk_{pai}_{filho}`, `ClientSetNull`, `timestamp without time zone` em UTC, enums `smallint`, **valores
em centavos (`int`)** — o padrão da skill (`numeric(12,2)`) não é adotado para manter a 004/005; a
regra "dinheiro exato, sem `double`" é atendida pelo inteiro em centavos.

Migration única: **`AlignPaymentsWithStandard`**. Nenhum dado é perdido (FR-032).

## Enums

| Enum | Mudança |
|---|---|
| `PaymentStatus` | + `Review = 7` (valor pago diferente do cobrado; nada liberado). Valores existentes mantidos: `Pending 1`, `Confirmed 2`, `Overdue 3`, `Canceled 4`, `Refunded 5`, `Declined 6` |
| `PaymentWebhookOutcome` *(novo)* | `Received 1`, `Applied 2`, `Ignored 3`, `Duplicate 4`, `UnknownPayment 5`, `AmountMismatch 6`, `Error 7` |

Na API, os status saem como `pending`, `confirmed`, `overdue`, `canceled`, `refunded`, `declined`,
`review`; o app traduz `overdue` de tentativa de troca como "Expirada" e de renovação como "Vencida".

## `company_billing_profiles` (alterada)

| Coluna | Mudança |
|---|---|
| `asaas_customer_id` | **renomeada** → `provider_customer_id` varchar(60) null |
| `provider_notifications_disabled_at` | **nova**, timestamp null — quando o cadastro na instituição teve as notificações desligadas (R-06); `null` = pendente para a rotina diária |

Regra nova: alterar `cpf_cnpj` → limpa `provider_customer_id` (novo cliente na próxima cobrança) e
**apaga o cartão salvo** da empresa.

## `payments` (alterada)

| Coluna | Tipo | Regra |
|---|---|---|
| `invoice_url` | — | **removida** (nunca mais exposta; cobranças antigas não precisam dela) |
| `bank_slip_url` | — | **removida**; o PDF é relido no provedor a cada download (proxy) |
| `list_amount_cents` | int not null | **nova**; preço cheio do catálogo no momento da cobrança (migração: = `amount_cents`) |
| `proration_credit_cents` | int not null default 0 | **nova**; crédito proporcional aplicado (R-03) |
| `amount_cents` | int not null | (existente) valor cobrado = `max(list − credit, mínimo)`; gravado e nunca recalculado |
| `card_brand` | varchar(20) null | **nova**; bandeira (maiúsculas) devolvida pelo provedor |
| `card_last4` | char(4) null | **nova** |
| `paid_with_saved_card` | boolean not null default false | **nova** |
| `saved_card_on_payment` | boolean not null default false | **nova**; esta cobrança salvou o cartão (para apagar se terminar sem pagamento) |
| `applied_at` | timestamp null | **nova**; quando o plano foi aplicado — `UPDATE … WHERE applied_at IS NULL` garante aplicação única (R-04). Migração: = `confirmed_at` para as `Confirmed` |
| `status` | smallint | + `Review` |

Índices: os existentes (`(company_id, created_at desc)`, único em `provider_payment_id`, único parcial
`ix_payments_company_pending_change`) continuam.

## `company_subscriptions` (alterada)

| Coluna | Tipo | Regra |
|---|---|---|
| `full_amount_cents` | int null | **nova**; preço cheio das renovações quando a 1ª cobrança teve crédito — a rotina diária garante que o valor da assinatura no provedor seja este (FR-027). `null` no Grátis |
| `card_brand` / `card_last4` | varchar(20) / char(4) null | **novas**; cartão da assinatura (exibido "Visa •••• 4242") |
| `provider_cancel_pending_at` | timestamp null | **nova**; cancelamento no provedor pendente porque o pagamento estava desligado (R-07) |

## `payment_webhook_events` (alterada)

| Coluna | Mudança |
|---|---|
| `outcome` | **nova**, smallint not null default `Received` (`PaymentWebhookOutcome`) |
| `error` | mantida (varchar(500), só mensagens internas sem dados pessoais) |

O corpo do aviso continua **não** gravado e **não** logado.

## `company_saved_cards` (nova — R-10)

| Coluna | Tipo | Regra |
|---|---|---|
| `company_saved_card_id` | bigint identity PK | |
| `company_id` | bigint not null | FK `fk_company_company_saved_card`; **índice único** (um por empresa) |
| `provider_customer_id` | varchar(60) not null | cliente que gerou o token; o token só vale com ele |
| `token_encrypted` | varchar(512) not null | `creditCardToken` cifrado (AES-256-GCM, `base64(nonce|tag|cifra)`); nunca devolvido nem logado |
| `brand` | varchar(20) not null | maiúsculas |
| `last4` | char(4) not null | |
| `saved_by_user_id` | bigint null | FK `fk_user_company_saved_card` |
| `source_payment_id` | bigint null | FK `fk_payment_company_saved_card`: cobrança que salvou |
| `created_at` / `updated_at` | timestamp not null | `updated_at` muda na substituição |

Salvar outro = upsert por `company_id`; remover = `DELETE` (o token não fica). Validade não é guardada.

## `payment_reconciliation_runs` (nova — R-05)

| Coluna | Tipo | Regra |
|---|---|---|
| `payment_reconciliation_run_id` | bigint identity PK | |
| `kind` | smallint not null | `Frequent = 1`, `Daily = 2` |
| `run_date` | date null | dia (UTC) da rotina diária; **índice único parcial** `(run_date) WHERE kind = 2` — a diária roda uma vez por dia mesmo após reinício |
| `started_at` / `finished_at` | timestamp | |
| `items_checked` / `items_changed` / `items_failed` | int not null default 0 | |

Só guarda contadores (sem ids do provedor nem dados pessoais). Retenção: as frequentes com mais de 30
dias são apagadas pela própria diária.

## Transições novas

### Cobrança

```text
Pending ──confirmada, valor igual──▶ Confirmed (applied_at = agora; ou aplicada depois pela conciliação)
Pending ──confirmada, valor diferente──▶ Review (nada liberado; tratada manualmente)
Pending ──captura recusada / reprovada na análise──▶ Declined (se saved_card_on_payment e o cartão ainda é o mesmo → apaga o cartão salvo)
Pending ──vencida (tentativa de troca)──▶ Overdue ("Expirada"; idem cartão salvo)
Pending ──cancelada (pelo responsável ou nova tentativa diferente)──▶ Canceled (idem cartão salvo)
```

Demais transições (renovação, bloqueio, estorno) seguem a 005.

### Assinatura da empresa — efeitos novos

| Evento | Efeito |
|---|---|
| Confirmação de troca com `proration_credit_cents > 0` | `full_amount_cents = list_amount_cents`; após o commit, `UpdateSubscriptionAsync(value = cheio, updatePendingPayments = true)` |
| Confirmação de renovação | `applied_at`; e-mail `payment-confirmed` |
| `PAYMENT_CREATED` de renovação (ou diária) | `payments` `Renewal` `Pending` + e-mail `payment-created` (PIX/boleto) |
| Renovação vencida (bloqueio da 005) | + e-mail `payment-overdue` (uma vez por cobrança) |
| Downgrade/cancelamento com pagamento desligado | aplica no Pontua; `provider_cancel_pending_at = agora`; a conciliação cancela no provedor e limpa |

## Regras de checagem novas

| Ação | Recusa quando | Resposta |
|---|---|---|
| Ação que cobra | pagamento desligado ou provedor indisponível | `503 payment_unavailable` |
| `useSavedCard` | sem cartão salvo, cliente divergente ou token ilegível | `400 saved_card_unavailable` (apaga nos dois últimos) |
| `saveCard` | cartão salvo desligado (sem chave de cifragem) | ignorado; `cardSaved = null` |
| Mesma tentativa de troca PIX/boleto pendente | sempre | `409 payment_pending` com a pendente |
| Pagar cobrança | não é `Pending`/`Overdue`, ou é tentativa de troca (essa se paga pela própria tentativa) | `422` "Só é possível pagar uma cobrança pendente." |
