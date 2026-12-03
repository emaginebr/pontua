# UI Contract: Rotas e telas (delta sobre a 004)

**Feature**: `005-pagamento-asaas` · Base: [004 contracts/ui-routes.md](../../004-planos-assinatura/contracts/ui-routes.md)

API: [api.md](./api.md). Legenda: 👤 membro · 👑 responsável.

## `/empresa/plano` — `PlanPage` *(alterada)*

| Bloco | Mudança |
|---|---|
| Aviso de ambiente | `paymentMode = sandbox`: "Ambiente de testes: nenhuma cobrança real é feita." · `simulated`: aviso da 004 · `production`: nenhum aviso |
| Plano atual (👑) | + meio de pagamento das renovações e "Alterar" (seletor PIX / Boleto / Cartão) |
| Cobrança pendente (👑) | cartão com valor, vencimento, situação ("Aguardando pagamento", "Vencida") e botão "Pagar" que abre as instruções |
| Dados de cobrança (👑) | nome, CPF/CNPJ mascarado, e-mail + "Editar" (abre `BillingProfileForm` em modal) |
| Cobranças (👑) | seção recolhível "Cobranças" com `PaymentsList` (data, plano, valor, meio, situação, link da fatura) |

### `PlanChangeModal` *(alterado — fluxo em passos)*

1. **Resumo** (004) — plano, periodicidade, valor, quando vale.
2. **Dados de cobrança** — só se `billingProfileComplete = false`: `BillingProfileForm` (nome ou
   razão social, CPF ou CNPJ com máscara automática, e-mail de cobrança).
3. **Forma de pagamento** — `radiogroup`: PIX (confirmação em instantes), Boleto (até 3 dias úteis),
   Cartão de crédito (renovações cobradas automaticamente). Botão "Continuar para pagamento".
4. **Pagamento** — `PaymentInstructions`:
   - PIX: QR code, botão "Copiar código PIX" (toast "Código copiado."), validade.
   - Boleto: linha digitável com "Copiar", "Abrir boleto (PDF)".
   - Cartão: "Pagar com cartão" abre a fatura do Asaas em nova aba (aviso: "Você vai digitar o
     cartão no ambiente seguro do Asaas.").
   - Estado vivo (`aria-live="polite"`): "Aguardando pagamento…" → "Pagamento confirmado. Plano
     alterado para {nome}." (fecha e recarrega a empresa). Consulta a cobrança a cada 5 s com o
     modal aberto.
   - Fechar o modal mantém a cobrança pendente (aparece no bloco "Cobrança pendente").
5. Erros: `payment_declined` e `payment_gateway_unavailable` em linha (`role="alert"`) com
   "Tentar de novo".

Escolher outro plano com tentativa pendente: o modal avisa "A cobrança pendente de {plano} será
cancelada." antes de continuar.

## Bloqueio por falta de pagamento *(novo)*

| Onde | Comportamento |
|---|---|
| `CompanyBlockedBanner` (topo de todas as telas da empresa) | 👑: "A empresa está bloqueada por falta de pagamento." + valor e vencimento + "Pagar agora" (→ `/empresa/plano`) + "Mudar para o Grátis" · 👤: "A empresa está bloqueada por falta de pagamento. Fale com o responsável pela empresa." · `role="alert"` uma vez por sessão, depois `status` |
| Tela de marcar ponto | botão de ponto desabilitado (`aria-disabled`) com o motivo visível; nada vai para a fila offline |
| Ações de criação (equipes, cargos, convites, ajustes, aprovações, reativar) | botões desabilitados com o motivo; resposta `company_blocked` também tratada como erro em linha |
| Ações permitidas | desativar membro, excluir equipe, excluir/arquivar cargo, revogar convite seguem habilitadas para o 👑 |
| `PlanChangeModal` no bloqueio | só o Grátis fica selecionável; acima dos limites mostra o `gap` da 004 com os links |
| Fila offline | itens recusados com `company_blocked` aparecem como "Não enviado: empresa bloqueada" |

Renovação pendente (ainda não vencida): 👑 vê um aviso discreto em `/empresa` e em `/empresa/plano`:
"Sua renovação de {valor} vence em DD/MM." + "Pagar".

## Componentes novos

- **`BillingProfileForm`** — campos com `autocomplete` (`name`/`organization`, `email`), máscara de
  CPF/CNPJ pela quantidade de dígitos, erro por campo.
- **`PaymentMethodPicker`** — `radiogroup` com setas, ícones `lucide-react` (QrCode, Barcode, CreditCard).
- **`PaymentInstructions`** — PIX/boleto/cartão como acima; imagem do QR com `alt` "QR code PIX
  para pagar {valor}".
- **`PaymentsList`** — lista com situação em texto e cor (nunca só cor).
- **`CompanyBlockedBanner`**.

i18n: namespace novo `pagamento`; ajustes em `plano`, `ponto`, `empresa`. Nada de pagamento em
cache offline.
