# API Contract: Pagamento no padrão da skill (delta sobre a 005/006)

**Feature**: `008-pagamento-padrao-skill` · Base: [005 contracts/api.md](../../005-pagamento-asaas/contracts/api.md),
[006 contracts/api.md](../../006-cadastro-plano-pago/contracts/api.md)

Regras gerais da 005 mantidas (JSON camelCase, envelope com `codigo`, 404 fora do vínculo). Legenda:
👤 membro ativo · 👑 só o responsável · 🌐 anônimo autenticado por token de aviso.

**Neutralidade (vale para todo o contrato)**: nenhuma rota, campo, código, mensagem ou valor cita a
instituição de pagamento; nenhuma resposta traz ids (`pay_`, `cus_`, `sub_`, `evt_`), URLs ou o token
do cartão. Rotas marcadas 🔒 levam `[SensitivePayload]`: erro de leitura do corpo → `400` "Dados
inválidos. Confira os campos e tente de novo." sem detalhes por campo que ecoem valores.

## Códigos de erro

| `codigo` | Status | Mensagem fixa |
|---|---|---|
| `payment_unavailable` *(renomeia `payment_gateway_unavailable`)* | 503 | "Pagamento temporariamente indisponível. Tente de novo mais tarde." |
| `payment_refused` *(substitui `payment_declined`)* | 402 | cartão digitado: "O cartão foi recusado. Use outro cartão." · cartão salvo: "O cartão salvo foi recusado. Use outro cartão." |
| `card_invalid` | 400 | "Não foi possível processar o cartão. Confira os dados." (400 do provedor que não é recusa; nunca reenviado) |
| `payer_invalid` | 400 | "Não foi possível gerar a cobrança. Confira o CPF ou CNPJ e os dados de cobrança." (substitui o repasse da descrição do provedor) |
| `saved_card_unavailable` | 400 | "Não há cartão salvo. Use outro cartão." · cartão de outro cadastro: "O cartão salvo não vale mais para estes dados de cobrança. Use outro cartão." |
| `payment_pending` | 409 | "Já existe um pagamento aguardando para esta contratação." — `dados`: `PaymentDetailInfo` da pendente |
| `payment_not_payable` | 422 | "Só é possível pagar uma cobrança pendente." |
| — (inesperado) | 500 | "Não foi possível concluir o pagamento agora. Tente de novo em instantes." |

Códigos da 005 sem mudança: `company_blocked`, `billing_profile_required`, `plan_downgrade_blocked`.

## Bloco de pagamento — `PaymentInsertInfo` 🔒

Usado em `POST plan/change`, `POST payments/{id}/pay` e `PUT plan/payment-method`.

```json
{ "method": "pix" }
{ "method": "boleto" }
{ "method": "creditCard", "saveCard": true,
  "creditCard": { "holderName": "MARIA S SOUZA", "number": "5162306219378829",
                  "expiryMonth": "05", "expiryYear": "2030", "ccv": "318" },
  "creditCardHolder": { "name": "Maria Souza", "email": "maria@padaria.com", "cpfCnpj": "12345678909",
                        "postalCode": "01310100", "addressNumber": "100", "phone": "11987654321" } }
{ "method": "creditCard", "useSavedCard": true }
```

| Campo | Regra | Mensagem (400, campo) |
|---|---|---|
| `method` | `pix` \| `boleto` \| `creditCard` | "Forma de pagamento inválida." |
| `creditCard.number` | 13–19 dígitos, Luhn | "Número do cartão inválido." |
| `creditCard.holderName` | 2–100 | "Informe o nome impresso no cartão." |
| `expiryMonth` / `expiryYear` | 1–12; ano com 2 ou 4 dígitos; mês corrente vale | "Validade do cartão vencida." |
| `ccv` | 3–4 dígitos | "Código de segurança inválido." |
| `creditCardHolder.cpfCnpj` | DV válido | "CPF ou CNPJ inválido." |
| `creditCardHolder.email` | e-mail | "E-mail inválido." |
| `postalCode` / `phone` | 8 dígitos / 10–11 dígitos | "CEP inválido." / "Telefone inválido." |
| `addressNumber` | 1–10 | "Informe o número do endereço." |
| `saveCard` | só com `creditCard` e cartão digitado | "O cartão salvo só vale no pagamento com cartão de crédito." |
| `useSavedCard` | só com `creditCard`, sem `creditCard`/`creditCardHolder`/`saveCard` | "Para usar o cartão salvo, não envie os dados de outro cartão." |

`creditCardHolder.name`, `email` e `cpfCnpj` são **opcionais**: vazios/ausentes, o servidor usa os
dados de cobrança da empresa (o app não conhece o documento completo, só o mascarado). Preenchidos,
valem as regras da tabela. `postalCode`, `addressNumber` e `phone` continuam obrigatórios com cartão
digitado. Nenhum validador repete o valor recebido.

## Plano *(alterado)*

**`GET plan`** (👤) — `PlanOverview`:

```json
{ "paymentMode": "production",          // simulated | sandbox | production | disabled
  "payments": { "enabled": true, "methods": ["pix", "boleto", "creditCard"],
                "savedCardEnabled": true, "minimumChargeCents": 500 },
  "subscription": { "...": "(005)", "card": { "brand": "VISA", "last4": "4242" } | null },
  "pendingPayment": PaymentInfo | null,  // 👑
  "savedCard": SavedCardInfo | null,     // 👑
  "billingProfileComplete": true }
```

**`GET plan/preview?plan=company&billingPeriod=monthly`** *(novo, 👑)* — cotação (R-03):

```json
{ "changeKind": "upgrade",               // contract | upgrade | periodChange | downgrade | free
  "listAmountCents": 7990, "prorationCreditCents": 2660, "prorationDays": 20,
  "totalAmountCents": 5330, "minimumApplied": false,
  "effectiveAt": "on_payment",           // on_payment | scheduled
  "effectiveDate": null,                 // YYYY-MM-DD quando scheduled
  "nextChargeAmountCents": 7990, "nextChargeDate": "2027-01-10" }
```

`400` para plano/periodicidade inválidos ou iguais aos atuais.

**`POST plan/change`** (👑) 🔒 — corpo:

```json
{ "plan": "company", "billingPeriod": "monthly", "payment": PaymentInsertInfo }
```

`paymentMethod` (005) continua aceito como atalho de `payment.method` para PIX/boleto durante a
transição do app; `payment` é obrigatório para cartão.

| Caso | Resposta |
|---|---|
| PIX/boleto | `202 { "result": "pending", "payment": PaymentDetailInfo, "overview" }` (com PIX/boleto prontos) |
| mesma tentativa PIX/boleto já pendente | `409 payment_pending` |
| cartão aprovado na hora | `200 { "result": "applied", "payment": PaymentDetailInfo, "overview", "cardSaved": true \| false \| null, "cardSavedMessage": "…" \| null }` |
| cartão em análise | `202 { "result": "pending", … }` |
| cartão recusado | `402 payment_refused`, `dados`: `PaymentDetailInfo` (status `declined`) |
| dados do cartão rejeitados pelo provedor | `400 card_invalid` |
| pagamento desligado / provedor fora | `503 payment_unavailable` (nada gravado como pendente) |
| demais (agendamento, Grátis, bloqueio, perfil ausente) | como na 005 |

`cardSavedMessage`: "Cartão salvo para as próximas compras." · "Não foi possível salvar o cartão. A
compra foi concluída normalmente.".

**`PUT plan/payment-method`** (👑, permitido no bloqueio) 🔒 — corpo `PaymentInsertInfo`. Com
`creditCard`, troca o cartão das renovações (cartão digitado, salvo, ou salvar este). `204`; `503`
desligado; `402`/`400` como acima. Sem assinatura no provedor → `422` "O plano Grátis não tem cobrança.".

## Cobranças *(alterado)*

```json
// PaymentInfo (sem invoiceUrl)
{ "paymentId": 41, "kind": "renewal", "plan": "team", "billingPeriod": "monthly",
  "listAmountCents": 3990, "prorationCreditCents": 0, "amountCents": 3990,
  "method": "creditCard", "card": { "brand": "VISA", "last4": "4242" } | null,
  "paidWithSavedCard": false,
  "status": "pending",   // pending | confirmed | overdue | canceled | refunded | declined | review
  "dueDate": "2026-12-03", "confirmedAt": null, "periodStart": "…", "periodEnd": "…",
  "failureReason": null, "canPay": true, "canCancel": false }

// PaymentDetailInfo = PaymentInfo +
{ "pix": { "copyPaste": "00020126…", "qrCodeImage": "data:image/png;base64,…", "expiresAt": "…" } | null,
  "boleto": { "digitableLine": "23793.38128 …", "pdfUrl": "/api/companies/14/payments/41/boleto.pdf" } | null }
```

`pix.payload` → `copyPaste`; `boleto.identificationField` → `digitableLine`; `boleto.bankSlipUrl` →
`pdfUrl` (rota da própria API). `failureReason` é sempre um texto fixo do Pontua.

| Método | Rota | Descrição | Perm. |
|---|---|---|---|
| `GET` | `/api/companies/{companyId}/payments` | (005) | 👑 |
| `GET` | `/api/companies/{companyId}/payments/{paymentId}` | (005) usado no polling a cada 3 s; consulta o provedor se pendente e última consulta > 30 s | 👑 |
| `GET` | `/api/companies/{companyId}/payments/{paymentId}/boleto.pdf` *(novo)* | `application/pdf`, `Cache-Control: no-store`, `Content-Disposition: attachment; filename="boleto-{paymentId}.pdf"`; `404` se não for boleto aberto | 👑 |
| `POST` | `/api/companies/{companyId}/payments/{paymentId}/pay` *(novo)* 🔒 | paga renovação pendente/vencida com cartão (digitado ou salvo); PIX/boleto devolvem as instruções da própria cobrança. Respostas como `plan/change` com cartão | 👑 (permitido no bloqueio) |
| `POST` | `/api/companies/{companyId}/payments/{paymentId}/cancel` | (005) | 👑 (permitido no bloqueio) |

## Cartão salvo *(novo)*

| Método | Rota | Descrição | Perm. |
|---|---|---|---|
| `GET` | `/api/companies/{companyId}/saved-card` | `SavedCardInfo` ou `204` sem cartão | 👑 |
| `DELETE` | `/api/companies/{companyId}/saved-card` | `200 { "mensagem": "Cartão removido." }` mesmo sem cartão | 👑 (permitido no bloqueio) |

```json
// SavedCardInfo
{ "brand": "VISA", "last4": "4242", "savedAt": "2026-12-10" }
```

## Dados de cobrança *(alterado)*

`PUT billing-profile` 🔒: trocar o CPF/CNPJ apaga o cartão salvo e passa a usar outro cadastro de
pagador; a resposta ganha `"savedCardRemoved": true|false`. Erro de documento recusado pelo provedor →
`400 payer_invalid`.

## Avisos de pagamento *(rota nova, substitui `/api/webhooks/asaas`)*

| Método | Rota | Perm. |
|---|---|---|
| `POST` | `/api/webhooks/payments` | 🌐 header de token do provedor |

1. Token comparado em tempo constante **antes** de ler o corpo; ausente/errado/não configurado → `401`
   sem corpo.
2. Corpo até 256 KB; inválido → `200` e evento `ignored`.
3. `gateway_event_id` único → repetido = `duplicate`, `200`.
4. Só `PAYMENT_*` com id de cobrança; outros → `ignored`.
5. Cobrança não encontrada → `unknown_payment`, `200`.
6. `ApplyAsync` (relê no provedor; confere valor) → `applied` / `amount_mismatch` / `error`.
7. Resposta **sempre** `200 { "received": true }` após autenticado.

`/api/webhooks/asaas` deixa de existir (404).

## Empresa *(sem mudança)*

`CompanyPlanSummary.blocked` e `pendingPayment` (006) continuam; `pendingPayment` não traz URL.

## Rotas removidas

- `/api/webhooks/asaas`.
- Campos `invoiceUrl`, `bankSlipUrl` em qualquer resposta.
