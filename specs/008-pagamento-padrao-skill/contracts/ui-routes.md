# UI Contract: Telas de pagamento (delta sobre a 005/006)

**Feature**: `008-pagamento-padrao-skill` · Base: [005 ui-routes.md](../../005-pagamento-asaas/contracts/ui-routes.md),
[006 ui-routes.md](../../006-cadastro-plano-pago/contracts/ui-routes.md) · API: [api.md](./api.md)

Legenda: 👤 membro · 👑 responsável. **Nenhum texto, nome de arquivo, tipo, comentário ou chave de i18n
cita a instituição de pagamento.** Nada abre página externa. Telas novas passam pelo `ux-designer`
antes do `react-developer` (Princípio VIII) e seguem o Princípio IX.

## Rotas

| Rota | Mudança |
|---|---|
| `/pagamento/retorno` | **removida**; redireciona para `/empresa/plano` (links antigos) |
| `/empresa/plano`, `/cadastro/pagamento`, `/contratar` | usam o fluxo de pagamento abaixo |

## Fluxo de pagamento (`PaymentSteps` — usado no `PlanChangeModal` e no `StepPayment`)

1. **Resumo** — `ProrationSummary`: plano, periodicidade, preço cheio, crédito pelos dias não usados
   ("Crédito de 20 dias do plano Equipe: − R$ 26,60"), total agora, próxima cobrança (valor cheio e
   data). Mínimo aplicado: "Valor mínimo por cobrança: R$ 5,00.". Dados da prévia (`GET plan/preview`).
2. **Dados de cobrança** — `BillingProfileForm` (005), só se faltarem.
3. **Forma** — `PaymentMethodPicker`: PIX, Boleto, Cartão de crédito. `paymentMode = disabled`: opções
   desabilitadas com "Pagamento temporariamente indisponível. Tente de novo mais tarde.".
4. **Pagamento**:
   - **Cartão salvo** (`SavedCardOption`, se houver e `savedCardEnabled`): vem selecionado, "Visa ••••
     4242", botão "Pagar R$ 53,30 com Visa •••• 4242" (sem CVV) e link "Usar outro cartão".
   - **Cartão** (`CreditCardForm`): número, nome impresso, validade (MM/AA), código de segurança;
     titular (nome, e-mail, CPF/CNPJ pré-preenchidos dos dados de cobrança; CEP, número, telefone);
     caixa "Salvar este cartão para as próximas compras" **desmarcada**, oculta sem
     `savedCardEnabled`; com cartão já salvo: "Este cartão vai substituir o Visa •••• 4242 salvo.".
     Botão "Pagar R$ X" desabilitado durante o envio. Texto: "Pagamentos processados por instituição de
     pagamento parceira, com certificação PCI-DSS. Guardamos só uma referência segura do cartão, a
     bandeira e o final, e só se você pedir."
   - **PIX** (`PixPanel`): QR (alt "QR code PIX para pagar {valor}"), "Copiar código PIX", valor,
     validade.
   - **Boleto** (`BoletoPanel`): linha digitável + "Copiar", vencimento, "Baixar boleto (PDF)" (download
     pela API com o token; nunca link externo).
5. **Espera e confirmação** — `usePaymentStatus` consulta a cada 3 s por até 30 min enquanto o passo está
   aberto e a cobrança `pending`; anúncio em `aria-live="polite"`: "Aguardando pagamento…" →
   "Pagamento confirmado. Plano alterado para {nome}.". Depois de 30 min: "Ainda não recebemos a
   confirmação. Quando o pagamento for compensado, o plano muda sozinho." + "Verificar de novo".

### Erros e mensagens (em linha, `role="alert"`; toast só para sucesso)

| Código | Comportamento |
|---|---|
| `payment_refused` (cartão digitado) | mensagem; limpa número, validade e CVV; mantém titular |
| `payment_refused` (cartão salvo) | mensagem; abre o `CreditCardForm` |
| `saved_card_unavailable` | recarrega o plano (sem cartão salvo) e abre o `CreditCardForm` |
| `card_invalid` | mensagem; campos mantidos para correção (exceto CVV) |
| `payment_pending` | mostra a cobrança pendente devolvida (PIX/boleto) |
| `payment_unavailable` | mensagem + "Tentar de novo" |
| erros de campo (400) | ligados ao campo (`aria-describedby`) |
| `cardSaved = false` | aviso neutro "Não foi possível salvar o cartão. A compra foi concluída normalmente." |

### Regras do formulário do cartão

- Valores só em `useState` do `CreditCardForm`; limpos após envio (sucesso ou recusa) e ao desmontar.
  Nunca em Context, `localStorage`, `sessionStorage`, IndexedDB, URL, `console`.
- `autocomplete`: `cc-number`, `cc-name`, `cc-exp-month`/`cc-exp-year` (ou `cc-exp`), `cc-csc`,
  `postal-code`, `tel`, `email`; `inputMode="numeric"` nos numéricos; rótulos visíveis.
- Validação local espelha a API (Luhn, validade, CVV, CPF/CNPJ, CEP, telefone) só como ajuda.
- Bandeira detectada pelo prefixo apenas para exibição (ícone + texto, nunca só cor).

## `/empresa/plano` — `PlanPage` *(alterada)*

| Bloco | Mudança |
|---|---|
| Aviso de ambiente (`PaymentModeNotice`) | + `disabled`: "Pagamento temporariamente indisponível. Tente de novo mais tarde." |
| Plano atual (👑) | forma das renovações com o cartão ("Cartão Visa •••• 4242"); "Alterar" abre `PaymentMethodPicker` + `CreditCardForm`/`SavedCardOption` quando cartão |
| Cobrança pendente/vencida (👑) | "Pagar" abre o passo 4 (PIX/boleto da própria cobrança; cartão via `POST payments/{id}/pay`) |
| **Cartão salvo** (`SavedCardPanel`, 👑) *(novo)* | "Visa •••• 4242, salvo em 10/12/2026" + "Remover cartão" com confirmação em linha: "Remover o cartão salvo? As assinaturas já ativas continuam cobrando no cartão delas." · sem cartão: "Nenhum cartão salvo. Você pode salvar um cartão ao pagar com cartão de crédito." |
| Cobranças (`PaymentsList`, 👑) | sem link de fatura; colunas: data, plano, valor (com crédito quando houver), forma ("PIX", "Boleto", "Cartão •••• 4242"), situação (`Aguardando pagamento`, `Paga`, `Recusada`, `Expirada`/`Vencida`, `Cancelada`, `Estornada`, `Em revisão`); pendentes: "Ver PIX"/"Ver boleto", "Pagar" (renovação) ou "Cancelar" (tentativa) |

👤 continua vendo só a situação do plano, sem valores nem botões.

## Componentes

| Componente | Situação |
|---|---|
| `CreditCardForm`, `SavedCardOption`, `SavedCardPanel`, `ProrationSummary`, `PixPanel`, `BoletoPanel` | novos |
| `PaymentSteps`, `PlanChangeModal`, `StepPayment`, `PaymentMethodPicker`, `PaymentModeNotice`, `PaymentsList`, `PaymentStatusBadge`, `PlanBillingBlocks` | alterados |
| `PaymentInstructions` | substituído por `PixPanel`/`BoletoPanel` |
| `CardRedirectModal`, `PaymentReturnPage`, `usePaymentReturnCheck`, `utils/paymentReturn.ts` | removidos |

i18n: `pagamento.pt-BR.json` reescrito com os textos acima; nenhuma chave nem valor com o nome da
instituição. O chunk de pagamento continua fora do precache do PWA.
