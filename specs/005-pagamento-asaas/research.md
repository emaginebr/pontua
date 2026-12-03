# Research: Pagamento real dos planos pelo Asaas

**Feature**: `005-pagamento-asaas` · Base: [004 research.md](../004-planos-assinatura/research.md)

Referência técnica do Asaas: skill `.claude/skills/dotnet-asaas/SKILL.md` (API REST v3, sem SDK).

## R-01 — Integração direta na API REST v3 (skill `dotnet-asaas`)

- **Decision**: `AsaasSettings` (IOptions, validado na subida), DTOs camelCase em `Pontua.DTO/Asaas`,
  `IAsaasAppService`/`AsaasAppService` com `IHttpClientFactory` (header `access_token`, `User-Agent`
  obrigatório, timeout), webhook em `AsaasWebhookController`. Tudo como a skill descreve.
- **Rationale**: padrão já usado em outros projetos da casa; sem SDK de terceiros; testável com
  `HttpMessageHandler` falso.
- **Alternatives**: SDK comunitário (sem manutenção oficial, rejeitado).

## R-02 — Porta de pagamento evolui de "cobrança síncrona" para "assinatura + cobrança assíncrona"

- **Decision**: o `IPaymentGatewayAppService` da 004 (só `ChargeAsync`, síncrono) é substituído por
  uma porta com as operações que o domínio precisa:
  `EnsureCustomerAsync`, `CreateSubscriptionAsync` (devolve a assinatura e a 1ª cobrança),
  `UpdateSubscriptionAsync` (valor, ciclo, meio, `endDate`), `CancelSubscriptionAsync`,
  `GetPaymentAsync`, `CancelPaymentAsync`, `RefundPaymentAsync`, `GetPaymentInstructionsAsync`
  (PIX: payload + imagem; boleto: linha digitável + PDF; sempre `invoiceUrl`) e `Mode`
  (`simulated` | `sandbox` | `production`).
  Duas implementações: `AsaasPaymentGatewayAppService` (usa o `IAsaasAppService`) e
  `SimulatedPaymentGatewayAppService` (mantida para desenvolvimento e testes; confirma na hora ou
  recusa conforme `Payment__SimulatedResult`).
- **Rationale**: pagamento real é assíncrono (PIX/boleto) e recorrente; o domínio
  (`SubscriptionService`) continua sem conhecer o Asaas (SC-006 da 004).
- **Alternatives**: manter `ChargeAsync` e esconder a assíncrona atrás de espera — impossível com
  boleto (até 3 dias úteis).

## R-03 — Renovação pela assinatura recorrente do Asaas (clarificação Q2)

- **Decision**: cada plano pago corresponde a **uma assinatura no Asaas** (`POST subscriptions`,
  `cycle` `MONTHLY`/`YEARLY`, `value` do catálogo, `billingType` escolhido, `nextDueDate` = hoje,
  `externalReference` = `company:{companyId}`). A 1ª cobrança da assinatura é a cobrança da
  contratação. O Asaas gera as cobranças seguintes; o Pontua só reage aos avisos.
  - **Contratação a partir do Grátis**: cria a assinatura; o plano muda quando a 1ª cobrança é
    confirmada.
  - **Upgrade ou troca de periodicidade entre planos pagos**: cria uma **nova** assinatura para o
    destino; quando a 1ª cobrança dela é confirmada, cancela a antiga (`DELETE subscriptions/{id}`,
    que remove as cobranças pendentes dela) e começa a vigência nova (regra da 004, sem pró-rata).
    Se a nova não for paga (vencida/cancelada), ela é cancelada e a antiga segue intacta.
  - **Downgrade agendado para plano pago**: no agendamento, `UpdateSubscription` com novo `value` e
    `cycle` sem `updatePendingPayments` — as cobranças a partir do próximo vencimento já saem no
    destino; cancelar o agendamento restaura valor e ciclo.
  - **Downgrade agendado para o Grátis**: no agendamento, `endDate` = fim da vigência (não gera
    mais cobranças) e cancela cobrança pendente com vencimento ≥ fim da vigência; cancelar o
    agendamento limpa o `endDate`. Na virada, a assinatura é cancelada.
- **Rationale**: o usuário escolheu recorrência; cartão é cobrado sozinho e PIX/boleto chegam por
  e-mail pelo Asaas sem job no Pontua (a API roda com réplica única hoje, mas não deve depender de
  job em memória).
- **Alternatives**: cobrança avulsa por período gerada pelo Pontua (rejeitada na clarificação).
- **Validar no sandbox** (quickstart): `PUT subscriptions/{id}` trocando `cycle`; `endDate`.

## R-04 — Cartão de crédito pela fatura segura do Asaas (Pontua nunca vê dados de cartão)

- **Decision**: com `billingType = CREDIT_CARD`, a assinatura é criada **sem** dados de cartão; o
  app abre a `invoiceUrl` da 1ª cobrança (página do Asaas) para o responsável digitar o cartão. O
  Asaas guarda o cartão e cobra as renovações automaticamente nele.
- **Rationale**: FR-023 com risco zero (nenhum dado de cartão trafega pelo Pontua — fora do escopo
  PCI); dispensa pedir CEP, número e telefone do titular que `creditCardHolderInfo` exige.
- **Alternatives**: formulário de cartão no app + `tokenizeCreditCard` (mais campos, dado de cartão
  passando pela API; rejeitado). Se o sandbox mostrar que a recorrência não reaproveita o cartão
  pago pela fatura, a alternativa volta à mesa antes da implementação do frontend.

## R-05 — Avisos do Asaas (webhook) idempotentes + reconciliação ativa

- **Decision**:
  - `POST /api/webhooks/asaas` (`[AllowAnonymous]`), aceita só com `asaas-access-token` igual a
    `Asaas:WebhookToken` (comparação em tempo constante); senão 401 sem processar.
  - Cada evento é gravado em `payment_webhook_events` com o `id` do evento **único**; repetido →
    200 sem efeito (FR-015). Processamento na mesma transação, com a assinatura travada
    (`FOR UPDATE`, mesmo padrão do `PlanLimitGuard`).
  - Responde 200 a todo evento autenticado, mesmo os ignorados ou com erro de negócio (erro fica no
    evento, `error` preenchido) — 4xx/5xx repetidos pausam a fila do Asaas.
  - **Reconciliação**: ao ler o plano ou uma cobrança pendente, se a última consulta ao Asaas
    passou de 30 s, o Pontua consulta `GET payments/{id}` e aplica o mesmo tratamento do webhook.
    Cobre aviso perdido, atraso, e ambiente local onde o Asaas não alcança o webhook.
- Eventos tratados: `PAYMENT_CREATED` (renovação gerada pelo Asaas → linha em `payments` e aviso
  "Pagamento pendente"), `PAYMENT_CONFIRMED` / `PAYMENT_RECEIVED` (confirmação),
  `PAYMENT_OVERDUE` (vencida), `PAYMENT_DELETED` (cancelada), `PAYMENT_REFUNDED`,
  `PAYMENT_CHARGEBACK_REQUESTED` (estorno/contestação → tratado como vencida, bloqueia),
  `PAYMENT_UPDATED` (atualiza vencimento/valor). Demais: registrados e ignorados.
- **Rationale**: SC-002 (≤ 1 min) pelo webhook; robustez pela reconciliação.

## R-06 — Bloqueio da empresa por falta de pagamento (clarificação Q3)

- **Decision**:
  - `company_subscriptions.blocked_at` (+ `blocked_payment_id`). A empresa fica bloqueada quando a
    cobrança de **renovação** fica vencida (`PAYMENT_OVERDUE`, estorno ou contestação) **ou**,
    preguiçosamente, quando `current_period_end` + 1 dia (fim do dia do vencimento no fuso da
    empresa) já passou sem confirmação da renovação (cobre aviso perdido).
  - Desbloqueio: confirmação da cobrança vencida (vigência nova a partir do fim da anterior) ou
    downgrade imediato para o Grátis (FR-013b).
  - **Onde se aplica**: um filtro global de ação MVC (`CompanyBlockFilter`) recusa toda requisição
    **mutável** (POST/PUT/PATCH/DELETE) em rotas `api/companies/{companyId}/…` de empresa bloqueada,
    com 422 `codigo: company_blocked`, exceto ações marcadas `[AllowWhenCompanyBlocked]`:
    desativar membro, excluir equipe, excluir/arquivar cargo, revogar convite, trocar plano
    (só para o Grátis — o service recusa outros destinos com `company_blocked`), dados de cobrança,
    trocar meio de pagamento, cancelar cobrança pendente, envio offline de marcações (filtrado
    marcação a marcação no service). Rotas fora de `companies/{id}` que mudam a empresa
    (`POST invitations/{token}/accept`) checam no service.
  - Marcações offline: aceitas se o horário da marcação for anterior a `blocked_at`; as demais
    voltam como recusadas no resultado do lote, com o motivo.
- **Rationale**: lista de permitidas (allowlist) é mais segura que lista de proibidas: endpoint
  novo nasce bloqueado. Uma consulta indexada por requisição mutável.
- **Alternatives**: checar em cada service (fácil esquecer um); middleware HTTP (sem acesso a
  metadados da ação).
- **Substitui** o fallback da 004 (`FallBackAfterDeclineAsync`: recusado → Grátis se couber): com
  pagamento real não há recusa síncrona na virada; a falta de pagamento bloqueia (spec 005 US3).

## R-07 — Dados de cobrança da empresa e cliente no Asaas

- **Decision**: tabela `company_billing_profiles` (1:1): nome/razão social, CPF/CNPJ (só dígitos,
  validação de dígitos verificadores no `FluentValidation`), e-mail, `asaas_customer_id`. O cliente
  no Asaas é criado (ou reaproveitado por `GET customers?cpfCnpj=` + `externalReference`
  `company:{id}`) na primeira cobrança e atualizado quando o perfil muda.
- CPF/CNPJ nunca em log; API devolve mascarado (`***.456.789-**` / `12.***.***/0001-**`).
- **Rationale**: FR-001, FR-002, FR-024.

## R-08 — Uma tentativa de troca pendente por empresa

- **Decision**: `payments` guarda cada cobrança; índice único parcial em `(company_id) WHERE
  kind IN (contract, change) AND status = pending`. Nova escolha de plano cancela a pendente
  (cancela a assinatura nova no Asaas) na mesma transação antes de criar outra (FR-007).
- Pagamento confirmado de tentativa já cancelada → `RefundPaymentAsync` e o plano não muda (FR-016).
- Tentativa de contratação vence: PIX/cartão no próprio dia, boleto em 3 dias úteis (`dueDate` da
  1ª cobrança); vencida → cancelada e a assinatura nova removida.

## R-09 — Escolha do provedor e do ambiente por configuração

- **Decision**:
  - `Payment__Provider`: `asaas` ou `simulated`. Padrão `simulated` em `Development` e nos testes;
    `asaas` no compose quando há chave; **Production exige `asaas`** (a subida falha com
    `simulated` ou sem configuração — FR-020/FR-022).
  - `Asaas__Environment` = `Sandbox` (padrão, inclusive em produção agora) ou `Production`;
    `Asaas__ApiKey` e `Asaas__WebhookToken` em secret (k8s `pontua-api-secrets`, `.env` local);
    `Asaas__UserAgent` = `Pontua`.
  - Chave incompatível com o ambiente → subida recusada, mensagem sem o valor (skill, `Validate()`).
  - `PlanOverview.paymentMode` = `simulated` | `sandbox` | `production` decide o aviso no app
    (FR-021).
- Webhook do sandbox apontado para `https://pontua.site/api/webhooks/asaas` (cadastro manual no
  painel do Asaas sandbox com o mesmo token).

## R-10 — Assinaturas pagas criadas pelo simulado da 004

- **Decision**: empresas em plano pago sem `asaas_subscription_id` seguem até o fim da vigência.
  Na virada, sem assinatura no provedor real, a renovação conta como **não paga**: o responsável vê
  "Pagamento pendente" desde 7 dias antes do fim e, sem ação, a empresa é bloqueada como na US3.
  "Pagar" cria a assinatura no Asaas com `nextDueDate` = hoje para o plano vigente.
- **Rationale**: só há dados de teste nessa situação (produção tem 1 empresa, no Grátis); evita
  migração de dados no Asaas.

## R-11 — Frontend

- **Decision**: o `PlanChangeModal` da 004 vira um fluxo em passos: (1) dados de cobrança, se
  faltarem; (2) meio de pagamento (PIX, boleto, cartão); (3) resultado: PIX com QR e "Copiar
  código", boleto com linha digitável e PDF, cartão com botão que abre a fatura do Asaas; estado
  "Aguardando pagamento" consultando a cobrança a cada 5 s enquanto o modal está aberto (a consulta
  dispara a reconciliação, R-05). Novos: `BillingProfileForm`, `PaymentInstructions`,
  `PaymentsList` (histórico de cobranças), `CompanyBlockedBanner` (todas as telas da empresa) e
  ponto desabilitado na tela de marcar. O aviso de ambiente usa `paymentMode`.
- PWA: nada de pagamento em cache offline (dados sensíveis e voláteis); o chunk da página de plano
  já é carregado sob demanda.
