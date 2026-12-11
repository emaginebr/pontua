# API Contract: Pagamento real pelo Asaas (delta sobre a 004)

**Feature**: `005-pagamento-asaas` · Base: [004 contracts/api.md](../../004-planos-assinatura/contracts/api.md)

Valem as regras gerais (JSON camelCase, envelope de erro com `codigo` opcional, 404 para empresa
sem vínculo). Legenda: 👤 membro ativo · 👑 só o responsável · 🌐 anônimo com token do Asaas.

> **Substituído em parte pela feature 008** ([contracts/api.md](../../008-pagamento-padrao-skill/contracts/api.md)):
> `invoiceUrl`/`bankSlipUrl` removidos das respostas (boleto via `GET payments/{id}/boleto.pdf`);
> `pix.payload` → `copyPaste`, `boleto.identificationField` → `digitableLine`; `payment_gateway_unavailable`
> → `payment_unavailable` (503) e `payment_declined` → `payment_refused` (402); webhook em
> `/api/webhooks/payments` (a rota `/api/webhooks/asaas` deixou de existir); cartão enviado no corpo de
> `plan/change` (`payment`); 400 do provedor sobre o pagador → `payer_invalid` com mensagem fixa.

## Envelope de erro — códigos novos

| `codigo` | Status | Quando | Mensagem |
|---|---|---|---|
| `company_blocked` | 422 | qualquer ação bloqueada com a empresa inadimplente (R-06) | responsável: "A empresa está bloqueada por falta de pagamento. Pague a cobrança pendente ou mude para o plano Grátis." · demais: "A empresa está bloqueada por falta de pagamento. Fale com o responsável pela empresa." |
| `billing_profile_required` | 422 | contratar/trocar para plano pago sem dados de cobrança | "Informe os dados de cobrança antes de contratar." |
| `payment_gateway_unavailable` | 503 | Asaas fora do ar, timeout ou 5xx/429 | "Não foi possível falar com o serviço de pagamento. Tente de novo em instantes." |
| `payment_declined` | 422 | (004) cartão recusado ou simulado recusando | "Pagamento não aprovado. Tente novamente." |

Erro 400 do Asaas sobre dados do cliente (ex.: CPF recusado) vira 400 com o campo correspondente
(`cpfCnpj`, `email`) e a descrição do Asaas.

## Dados de cobrança *(novo)*

| Método | Rota | Descrição | Perm. |
|---|---|---|---|
| `GET` | `/api/companies/{companyId}/billing-profile` | `BillingProfileInfo` ou 404 se ainda não existe | 👑 |
| `PUT` | `/api/companies/{companyId}/billing-profile` | `BillingProfileInsertInfo` → `BillingProfileInfo`; cria ou atualiza (e atualiza o cliente no Asaas se já existir) | 👑 (permitido no bloqueio) |

```json
// BillingProfileInsertInfo
{ "name": "Padaria Seis Ltda", "cpfCnpj": "12.345.678/0001-95", "email": "financeiro@padaria.com" }
// BillingProfileInfo
{ "name": "Padaria Seis Ltda", "cpfCnpjMasked": "12.***.***/0001-**", "personType": "company",
  "email": "financeiro@padaria.com", "updatedAt": "2026-12-03" }
```

Validação: `name` 2–120; `cpfCnpj` aceita com ou sem máscara, 11 ou 14 dígitos com dígitos
verificadores válidos ("CPF ou CNPJ inválido."); `email` válido, até 260.
`cpfCnpj` é **opcional quando o perfil já existe**: vazio/ausente mantém o documento atual (a API só
devolve o mascarado, então a edição não obriga a redigitar). Na criação é obrigatório.

## Plano *(alterado)*

**`GET plan`** (👤) — `PlanOverview` ganha:

```json
{ "paymentMode": "sandbox",                 // simulated | sandbox | production
  "subscription": { "...": "(004)",
                    "paymentMethod": "pix",  // pix | boleto | creditCard | null (Grátis)
                    "blocked": { "since": "2026-12-04", "paymentId": 41 } | null },
  "pendingPayment": PaymentInfo | null,      // tentativa de troca ou renovação pendente/vencida; só p/ 👑
  "billingProfileComplete": true }           // só p/ 👑; false para os demais
```

A leitura reconcilia (R-05) a cobrança pendente se a última consulta ao Asaas passou de 30 s.

**`POST plan/change`** (👑) — corpo ganha `paymentMethod`:

```json
{ "plan": "team", "billingPeriod": "monthly", "paymentMethod": "pix" }
```

`paymentMethod` (`pix` | `boleto` | `creditCard`) obrigatório quando o efeito é imediato (contratação,
upgrade, mensal → anual); ignorado no agendamento e no Grátis.

| Caso | Efeito | Resposta |
|---|---|---|
| imediato, sem perfil de cobrança | nada muda | `422 billing_profile_required` |
| imediato | cancela tentativa pendente anterior; cria assinatura no Asaas; grava `payments` `Pending` | `202 { "result": "pending", "payment": PaymentInfo, "overview": PlanOverview }` |
| imediato com provedor simulado aprovando | (dev/testes) confirma na hora | `200 { "result": "applied", "overview" }` |
| imediato, cartão recusado na hora / simulado recusando | nada muda | `422 payment_declined` |
| agendamento (004) | agenda + atualiza a assinatura no Asaas (valor/ciclo ou `endDate`) | `200 { "result": "scheduled", "overview" }` |
| empresa bloqueada, destino `free`, dentro dos limites | downgrade **imediato**, desbloqueia | `200 { "result": "applied", "overview" }` |
| empresa bloqueada, destino `free`, fora dos limites | nada muda | `422 plan_downgrade_blocked` com `gap` (004) |
| empresa bloqueada, destino pago | nada muda | `422 company_blocked` |
| Asaas indisponível | nada muda, nada fica pendente | `503 payment_gateway_unavailable` |

**`POST plan/scheduled-change/cancel`** (004) — também desfaz a alteração feita na assinatura do
Asaas (valor/ciclo ou `endDate`).

**`PUT plan/payment-method`** (👑, permitido no bloqueio) — `{ "paymentMethod": "boleto" }` → 204.
Muda o meio das próximas renovações (e da cobrança pendente/vencida de renovação).

## Cobranças *(novo)*

| Método | Rota | Descrição | Perm. |
|---|---|---|---|
| `GET` | `/api/companies/{companyId}/payments` | `PaymentInfo[]` (mais recentes primeiro, máx. 50) | 👑 |
| `GET` | `/api/companies/{companyId}/payments/{paymentId}` | `PaymentDetailInfo` (com instruções); reconcilia (R-05) | 👑 |
| `POST` | `/api/companies/{companyId}/payments/{paymentId}/cancel` | 204; só tentativa de troca `pending` (idempotente) | 👑 (permitido no bloqueio) |

```json
// PaymentInfo
{ "paymentId": 41, "kind": "renewal",        // contract | change | renewal
  "plan": "team", "billingPeriod": "monthly", "amountCents": 3990,
  "method": "pix", "status": "overdue",       // pending | confirmed | overdue | canceled | refunded | declined
  "dueDate": "2026-12-03", "confirmedAt": null,
  "periodStart": "2026-12-03", "periodEnd": "2027-01-03",
  "invoiceUrl": "https://sandbox.asaas.com/i/abc123", "failureReason": null }

// PaymentDetailInfo = PaymentInfo +
{ "pix": { "payload": "00020126…", "qrCodeImage": "data:image/png;base64,…", "expiresAt": "2026-12-04T23:59:59" } | null,
  "boleto": { "identificationField": "23793.38128 …", "bankSlipUrl": "https://…pdf" } | null }
```

`pix`/`boleto` só vêm para cobranças `pending` ou `overdue` do meio correspondente; cartão usa
`invoiceUrl`.

## Webhook do Asaas *(novo)*

| Método | Rota | Descrição | Perm. |
|---|---|---|---|
| `POST` | `/api/webhooks/asaas` | recebe eventos de cobrança | 🌐 header `asaas-access-token` |

- Token ausente ou diferente → `401`, nada processado.
- Autenticado → sempre `200 { "received": true }` (evento repetido, ignorado ou com erro de negócio
  registrado em `payment_webhook_events.error`).
- Corpo (Asaas): `{ "id": "evt_…", "event": "PAYMENT_CONFIRMED", "dateCreated": "…",
  "payment": { "id": "pay_…", "subscription": "sub_…", "status": "CONFIRMED", "value": 39.9,
  "dueDate": "2026-12-03", "billingType": "PIX", "invoiceUrl": "…", "bankSlipUrl": "…",
  "externalReference": "company:14" } }`.
- Eventos tratados e efeitos: [data-model.md › Transições](../data-model.md#transições).

## Empresa *(alterado)*

`GET /api/companies/{id}` e `GET /api/companies` — `plan` (`CompanyPlanSummary`) ganha
`"blocked": true|false` para **todos** os membros (o app mostra o aviso e desabilita o ponto).

A feature 006 acrescenta em `GET /api/companies/{id}` o campo `pendingPayment` (`{ plan, billingPeriod, status }` | `null`), só para o
responsável: cobrança de contratação/troca pendente ou vencida — ver
[006 contracts/api.md](../../006-cadastro-plano-pago/contracts/api.md).

## Marcações *(alterado)*

`POST punches/offline` (permitido no bloqueio): itens com horário ≥ início do bloqueio voltam no
resultado como recusados, `reason: "company_blocked"`; os anteriores são aceitos normalmente.

## Ações permitidas com a empresa bloqueada

`[AllowWhenCompanyBlocked]`: `POST members/{id}/deactivate`, `DELETE teams/{id}`,
`DELETE positions/{id}`, `POST positions/{id}/archive`, `POST invitations/{id}/revoke`
(e equivalentes de revogação existentes), `POST plan/change` (só `free`, regra acima),
`POST plan/scheduled-change/cancel`, `PUT plan/payment-method`, `PUT billing-profile`,
`POST payments/{id}/cancel`, `POST punches/offline`. Todo `GET` é permitido. Todo o resto mutável
em `api/companies/{companyId}/…` → `422 company_blocked`.

## Ajustes da implementação (2026-12-03)

O backend implementado é a referência; diferenças em relação ao texto acima:

- `PaymentInfo.confirmedAt` é data-hora UTC; `dueDate`, `periodStart`, `periodEnd` são `YYYY-MM-DD`
  no fuso da empresa.
- `POST plan/change` pode responder `409` ("O plano da empresa mudou enquanto a cobrança era criada.
  Tente de novo.") numa corrida rara; `payment` só vem no corpo com `result = "pending"`.
- `paymentMethod` ausente/inválido → `400` no campo `paymentMethod`.
- `GET billing-profile` sem perfil → `404` "Os dados de cobrança ainda não foram informados.".
- `POST payments/{id}/cancel` → `422` para renovação ou cobrança já paga.
- **Assinatura paga herdada do simulado (R-10)**: `subscription.renewalPaymentRequired` (bool) indica
  que o responsável precisa pagar a renovação; nesse caso `POST plan/change` no **mesmo** plano e
  periodicidade responde `202 pending` com `payment.kind = "renewal"` (exige `paymentMethod`). O
  primeiro vencimento é o fim da vigência ou hoje, o que for mais tarde.
- Com o provedor simulado e a empresa bloqueada, `plan/change` no mesmo plano cobra a renovação na
  hora e desbloqueia (para dev).
- Lote offline: item recusado traz `result: "company_blocked"` (campo `result` existente).
- `PUT plan/payment-method`: `422` "O plano Grátis não tem cobrança." no Grátis; `400` no campo
  `paymentMethod`.
- `company_blocked` no aceite de convite usa a mensagem dos demais membros.
- Bloqueio preguiçoso: `blocked_at` = fim do dia seguinte ao vencimento (fuso da empresa); aviso
  `PAYMENT_OVERDUE` bloqueia na hora do aviso. Cartão recusado na renovação mantém a cobrança
  pendente (o Asaas tenta de novo).
