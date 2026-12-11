# Research: Pagamento no padrão da skill pagamento-asaas

**Feature**: `008-pagamento-padrao-skill` · Base: [005 research](../005-pagamento-asaas/research.md),
[006 spec](../006-cadastro-plano-pago/spec.md) · Referência: skill `pagamento-asaas` (+ `dotnet-asaas`)

A feature **evolui** a integração da 005/006; não reescreve. Cada decisão abaixo diz o que muda em
relação ao código atual e, quando o Pontua diverge da skill, por quê (constituição e regras de negócio
já aprovadas prevalecem sobre a skill — Governança da constituição).

## R-01 — Cartão no próprio site, direto na assinatura recorrente

- **Decision**: o `POST plan/change` com `paymentMethod = creditCard` passa a receber o bloco
  `payment` (`creditCard`, `creditCardHolder`, `saveCard` ou `useSavedCard`). O backend cria a
  assinatura no Asaas com `billingType = CREDIT_CARD` e **`creditCard` + `creditCardHolderInfo` +
  `remoteIp`** (ou `creditCardToken`), de modo que a 1ª cobrança é capturada na mesma chamada. Recusa
  (`invalid_creditCard`) → a assinatura não é criada, tentativa `Declined`, `402 payment_refused`.
  Aprovada → aplica na mesma requisição pelo ponto único de aplicação (R-04). Em análise de risco →
  `202 pending` e polling.
  - Remove: `callback.successUrl`, `Asaas:RedirectAfterPayment`, `invoiceUrl` nas respostas, tela
    `/pagamento/retorno`, `CardRedirectModal`, `usePaymentReturnCheck`, `utils/paymentReturn.ts`.
    A rota antiga vira redirecionamento para `/plano` (FR-004), para links já enviados.
- **Renovação vencida em cartão** (bloqueio): paga pelo `POST payments/{id}/pay` com cartão novo ou
  salvo, usando `POST payments/{id}/payWithCreditCard` do Asaas — a assinatura continua a mesma.
- **Troca do cartão das renovações**: `PUT plan/payment-method` com `creditCard` usa
  `PUT subscriptions/{id}/creditCard` (skill `dotnet-asaas`); com PIX/boleto continua como hoje.
- **`remoteIp`**: `HttpContext.Connection.RemoteIpAddress` depois do `UseForwardedHeaders` (já ligado
  por `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true` no cluster, atrás do ingress e do túnel).
- **Rationale**: FR-001/FR-002; a criação da assinatura com cartão já captura a 1ª cobrança, então não
  é preciso cobrança avulsa + assinatura separadas.
- **Alternatives**: cobrança avulsa com cartão + assinatura com `nextDueDate` no próximo ciclo —
  rejeitada: duas chamadas, duas origens de verdade e compensação mais difícil.
- **Implicação de compliance**: dados do cartão trafegam pela API do Pontua (sem persistência). Isso
  substitui o FR-023 da 005 e amplia o escopo PCI do Pontua (SAQ D em vez de SAQ A). Mitigações em R-09.

## R-02 — Instituição invisível

- **Decision**:
  - Rota do webhook `POST /api/webhooks/payments` (controller `PaymentWebhookController`); a rota
    `/api/webhooks/asaas` é removida. O webhook é recadastrado no painel em cada ambiente no deploy; a
    conciliação (R-05) cobre avisos perdidos na janela da troca.
  - Respostas da API sem `invoiceUrl`, `bankSlipUrl`, ids `pay_/cus_/sub_/evt_`. Boleto em PDF por
    proxy: `GET companies/{id}/payments/{paymentId}/boleto.pdf` (backend relê o `bankSlipUrl` no Asaas
    e devolve os bytes com `Content-Type: application/pdf`, sem cache público).
  - Mensagens fixas por código (tabela em [contracts/api.md](./contracts/api.md)); a descrição do
    Asaas nunca é devolvida (hoje o 400 de CPF devolve a descrição — muda para mensagem fixa).
  - Coluna `company_billing_profiles.asaas_customer_id` → **`provider_customer_id`**. As demais já
    usam `provider_*`, que é neutro; não são renomeadas para `gateway_*` (rename sem ganho e com risco).
  - Frontend: nenhum "Asaas" em textos, tipos, nomes de arquivos, comentários ou mapas de fonte
    (`grep -ri asaas frontend/src` = 0). `paymentMode` continua `simulated | sandbox | production`,
    mais `disabled` (R-07) — são palavras genéricas.
  - E-mails: `plan-upgraded` perde a menção; novos templates neutros (R-06).
  - Secrets neutros (R-08). Configuração e camada `Asaas*` no servidor continuam com o nome (a skill
    permite).
- **Rationale**: FR-014 a FR-017; SC-005 verificado por teste de neutralidade (backend) e busca no
  bundle (frontend).
- **Alternatives**: manter `/api/webhooks/asaas` em paralelo — rejeitada: mantém a superfície que a
  feature quer eliminar.

## R-03 — Crédito proporcional no upgrade (substitui "sem pró-rata" da 004/005)

- **Decision**: função pura `ProrationCalculator.Compute(paidCents, periodStart, periodEnd, changeAt,
  listCents, minimumCents, blocked)` no Domain:
  - dias em **data de Brasília** (`America/Sao_Paulo`, já usado pela 005 nas datas de cobrança);
  - `totalDays` = dias do período vigente **real** (`CurrentPeriodStart`→`CurrentPeriodEnd`, meses de
    calendário da 004: 28–31 no mensal, 365/366 no anual) — o Pontua não adota o período fixo de 30
    dias da skill (Assumption da spec);
  - dia do início e dia da troca contam como usados: `remaining = max(0, totalDays − used)`;
  - `credit = floor(paidCents × remaining ÷ totalDays)` (truncado no centavo);
  - `total = max(listCents − credit, minimumCents)`; excedente se perde;
  - crédito **zero** se: empresa bloqueada; não há cobrança `Confirmed` que tenha aberto o período
    vigente (ex.: assinatura herdada do simulado, R-10 da 005); período não iniciado.
  - `paidCents` = `amount_cents` da cobrança confirmada que abriu o período vigente (se ela própria teve
    crédito, vale o que foi efetivamente pago).
- **Aplicação**: a assinatura nova no Asaas é criada com `value = total`; após a confirmação, o
  mesmo `UpdateSubscriptionAsync` que hoje acerta a assinatura envia `value = preço cheio` e
  `updatePendingPayments: true` (FR-027). A rotina diária (R-05) confere e reaplica se ficar com o
  desconto.
- **Prévia**: `GET plan/preview?plan=&billingPeriod=` (👑) devolve a cotação; `POST plan/change`
  **recalcula** no servidor (nunca confia no valor da prévia) e grava `list_amount_cents`,
  `proration_credit_cents` e `amount_cents` na cobrança.
- **Rationale**: Clarificação Q2; FR-025 a FR-027.
- **Alternatives**: período de 30 dias da skill — rejeitado: mudaria vigência, renovação e bloqueio da
  004/005 (fora do escopo). Crédito em saldo — rejeitado pela skill (excedente se perde).

## R-04 — Ponto único de aplicação: conferência de valor e `applied_at` atômico

- **Decision**: o `PaymentEventService.ApplyAsync` (já usado pelo webhook e pela leitura) vira o único
  caminho para mudar plano por pagamento, chamado também pelo cartão aprovado na hora e pela
  conciliação:
  1. sempre relê `GET payments/{id}` no Asaas (já faz);
  2. `CONFIRMED`/`RECEIVED`/`RECEIVED_IN_CASH` **e** `value` × 100 == `amount_cents` → aplica;
     valor diferente → `status = Review`, evento `amount_mismatch`, nada liberado, log de alerta;
  3. aplicação com `UPDATE payments SET applied_at = now(), status = Confirmed WHERE payment_id = @id
     AND applied_at IS NULL` (EF `ExecuteUpdateAsync`) dentro da transação que já trava a assinatura;
     zero linhas → já aplicado, sai;
  4. efeitos após o commit (e-mail, `UpdateSubscriptionAsync` de valor/vencimento) não desfazem a
     aplicação; falhas ficam para a rotina diária.
- Mapeamento de situação conforme a skill (`OVERDUE` → `Overdue` na tentativa de troca, bloqueio na
  renovação — regra da 005; `REFUNDED`/`CHARGEBACK_*` → `Refunded`; evento
  `PAYMENT_CREDIT_CARD_CAPTURE_REFUSED`/`PAYMENT_REPROVED_BY_RISK_ANALYSIS` → `Declined`).
- **Rationale**: FR-006, FR-007; o lock atual da assinatura já serializa dentro do banco, então funciona
  entre réplicas; `applied_at` torna a idempotência explícita e testável.
- **Alternatives**: confiar só no status final da cobrança — rejeitada: não distingue "confirmada" de
  "aplicada" quando o efeito pós-commit falha.

## R-05 — Conciliação em segundo plano

- **Decision**: `PaymentReconciliationService : BackgroundService` em `Pontua.Infra/Workers` (ao lado do
  `EmailDispatcherService`), registrado só quando `Payment:Provider = asaas`:
  - 1ª rodada 1 min após subir; depois a cada 10 min (`PaymentsSettings`);
  - **por rodada**: cobranças `Pending`/`Overdue` com `provider_payment_id` e `last_synced_at` > 5 min
    (até 200) → `ApplyAsync`; cobranças de troca `Pending` sem `provider_payment_id` com assinatura no
    Asaas → lista as cobranças da assinatura e associa;
  - **diária** (1ª rodada a partir de 06:00 UTC, marca persistida em `payment_reconciliation_runs`
    para não repetir após reinício): cobranças de assinatura sem registro no Pontua (renovação sem
    `PAYMENT_CREATED`) → cria `Renewal` e enfileira o e-mail; assinaturas com valor ou vencimento
    divergentes → `UpdateSubscriptionAsync`; clientes sem `notificationDisabled` → atualiza (R-06);
    viradas com downgrade agendado vencido → `EnsureCurrentAsync`;
  - **várias réplicas**: cada rodada roda dentro de `pg_try_advisory_lock` (uma réplica por vez); se não
    obtiver a trava, pula. Cada item em escopo de DI próprio e `try/catch` próprio;
  - pagamento desligado (sem chave) → só as partes locais (viradas).
- O polling da tela continua reconciliando no `GET payments/{id}` com intervalo mínimo de 30 s.
- **Rationale**: FR-012, FR-013, SC-003 (≤ 15 min com avisos desligados: 10 min de intervalo + 5 min de
  carência).
- **Alternatives**: Hangfire/Quartz — rejeitados (pacote novo; constituição II). Trava em memória —
  insuficiente com réplicas.

## R-06 — E-mails do Pontua no lugar dos do Asaas

- **Decision**: clientes criados com `notificationDisabled: true`; os existentes são atualizados (`POST
  customers/{id}` com `notificationDisabled: true`) na próxima cobrança e pela rotina diária. Novos
  templates no outbox da 007 (`EmailDispatcherService`), neutros, com link para `/plano`:
  `payment-created` (renovação gerada, PIX/boleto), `payment-confirmed`, `payment-overdue` (bloqueio,
  uma vez por cobrança) e `payment-refused` (cartão de renovação recusado). Destinatário: e-mail de
  cobrança da empresa + responsável (sem duplicar).
- **Rationale**: FR-017.
- **Alternatives**: deixar o Asaas enviar — rejeitado (expõe a instituição e leva para a fatura dela).

## R-07 — Pagamento desligável

- **Decision**: `Payment:Provider = asaas` com `Asaas:ApiKey` vazio → API sobe; `IPaymentGatewayAppService`
  resolvido como `DisabledPaymentGatewayAppService`, que lança `PaymentUnavailableException` em tudo que
  fala com o provedor. `paymentMode = "disabled"`; ações que cobram (`plan/change` com efeito imediato
  pago, `payments/{id}/pay`, troca de cartão) → `503 payment_unavailable` "Pagamento temporariamente
  indisponível. Tente de novo mais tarde."; downgrade agendado, cancelamento de agendamento, Grátis no
  bloqueio (sem chamada externa pendente fica para a conciliação), leitura e ponto seguem.
  Chave **presente** e incompatível com `Asaas:Environment`, ou chave sem `WebhookToken`, continua
  derrubando a subida (validação atual da `AsaasSettings`). O código `payment_gateway_unavailable`
  da 005 passa a se chamar `payment_unavailable` (mesma semântica, mensagem fixa).
- Downgrade/cancelamento que precisariam cancelar a assinatura no Asaas com o pagamento desligado:
  aplica no Pontua e marca a assinatura para cancelamento pendente (`provider_cancel_pending_at`),
  que a conciliação executa quando a chave voltar.
- **Rationale**: FR-028 (substitui o cenário 3 da US5 da 005); SC-007.

## R-08 — Secrets padronizados

- **Decision**: GitHub Actions (`deploy-prod.yml`): `PONTUA_PAYMENT_API_KEY`, `PONTUA_PAYMENT_WEBHOOK_TOKEN`,
  `PONTUA_SECRET_ENCRYPTION_KEY` (environment `production`), opcionais, mapeados para `Asaas__ApiKey`,
  `Asaas__WebhookToken`, `Security__SecretEncryptionKey` no Secret `pontua-api-secrets`. Validação da
  pipeline: prefixo conforme `Asaas__Environment` do ConfigMap (lógica atual), chave sem token falha,
  nomes dos secrets nas mensagens, nunca valores. Homologação local (compose via WSL): `.env` com
  `PONTUA_HOMOLOG_PAYMENT_API_KEY`, `PONTUA_HOMOLOG_PAYMENT_WEBHOOK_TOKEN`,
  `PONTUA_HOMOLOG_SECRET_ENCRYPTION_KEY` (mapeados no `docker-compose.yml`; `.env.example` vazio). Os
  secrets antigos `PONTUA_ASAAS_*` são removidos da pipeline após o primeiro deploy verde.
- Remove `Asaas__RedirectAfterPayment` da constituição, appsettings e ConfigMap; adiciona
  `Security__SecretEncryptionKey` à tabela de variáveis (constituição → **1.4.0**, MINOR).
- **Rationale**: FR-029, FR-030; criar secrets e recadastrar o webhook exigem a autorização do
  responsável pela conta — passo manual do quickstart.

## R-09 — Dados de cartão: nada persiste, nada vaza

- **Decision**:
  - DTOs `CreditCardInfo`, `CreditCardHolderInfo`, `PaymentInsertInfo` e os DTOs Asaas de cartão/token
    sobrescrevem `ToString()` → `"***"`; DTOs de saída não têm campo de token.
  - `[SensitivePayload]` (filtro de ação) nas rotas com cartão ou CPF/CNPJ: erro de binding → `400`
    "Dados inválidos. Confira os campos e tente de novo." sem `ModelState`.
  - Validadores FluentValidation (`PaymentInsertInfoValidator`) com mensagens fixas, sem eco do valor
    (`PaymentCardRules`: Luhn, validade com mês corrente válido, CVV 3–4, CEP 8, telefone 10–11; CPF/CNPJ
    pelo validador existente).
  - Nenhum log de corpo de requisição (confirmar que não há middleware de request logging); logs de
    pagamento só com ids internos, situação e valor.
  - Teste de vazamento automatizado (logger de captura + EF InMemory + serialização) — SC-006.
  - Frontend: campos em `useState` local do `CreditCardForm`, limpos após envio e ao desmontar; nada em
    Context, `localStorage`, `sessionStorage`, IndexedDB, URL ou console; chunk de pagamento continua
    **fora do precache** do PWA (já é assim desde a 005).
- **Rationale**: FR-018 a FR-021.

## R-10 — Cartão salvo por empresa

- **Decision**: tabela `company_saved_cards` (1:1 com empresa), token cifrado com
  `ISecretProtector`/`AesGcmSecretProtector` (Infra; AES-256-GCM, nonce aleatório de 12 bytes,
  `base64(nonce|tag|cifra)`; chave `Security:SecretEncryptionKey` de 32 bytes em base64). Sem a chave →
  cartão salvo desligado (`savedCardEnabled = false`, caixa não aparece); a chave inválida derruba a
  subida.
  - Salvar (`saveCard: true`): `POST creditCard/tokenizeCreditCard` antes de cobrar; cobra com o token;
    grava (upsert por empresa) quando a cobrança é aceita (aprovada ou pendente de análise); recusa
    imediata não salva. Falha de tokenização não bloqueia: cobra com o cartão digitado e devolve
    `cardSaved = false` + mensagem fixa.
  - Usar (`useSavedCard: true`): confere `provider_customer_id` do cartão == do perfil; decifra só na
    requisição; cobra sem CVV. Divergente/ilegível → apaga e `400 saved_card_unavailable`. Recusa →
    `402 payment_refused` com a mensagem do cartão salvo; cartão continua salvo.
  - Apagar: `DELETE companies/{id}/saved-card` (👑, permitido no bloqueio); troca do CPF/CNPJ no perfil
    (troca o cliente no Asaas: o token é do cliente); cobrança que salvou e termina sem pagamento (se o
    cartão ainda for o mesmo: `updated_at ≤ created_at` da cobrança, mesma bandeira e final).
  - Remover não altera a assinatura (ela segue no cartão dela).
- **Divergência da skill**: dono = empresa, não usuário (pagador da 005 é a empresa; FR-022).
- **Rationale**: Clarificação Q1; FR-022 a FR-024.

## R-11 — Trava contra cobrança duplicada

- **Decision**: mantém o índice único parcial `ix_payments_company_pending_change` (1 tentativa de troca
  pendente por empresa — vale entre réplicas). Muda o comportamento: nova tentativa **igual** (mesmo
  plano, periodicidade e meio PIX/boleto) devolve `409 payment_pending` com a pendente; tentativa
  **diferente** continua cancelando a anterior (regra da 005, FR-007 da 005). Cartão: a tentativa é
  síncrona e o botão fica desabilitado; o índice evita a segunda.
- **Rationale**: FR-008 (US1 cenário 6), sem quebrar a regra da 005.

## R-12 — Frontend

- **Decision**: os passos atuais (`PaymentSteps`, `PlanChangeModal`, `StepPayment` da 006,
  `ContractPlanPage`) passam a usar componentes novos/alterados, desenhados primeiro pelo
  `ux-designer`:
  - `CreditCardForm` (novo), `SavedCardOption` (novo), `SavedCardPanel` (novo, na página do plano),
    `PixPanel`/`BoletoPanel` (extraídos de `PaymentInstructions`; boleto baixa o PDF pela API com o
    token via `fetch` → `Blob` → `URL.createObjectURL`), `ProrationSummary` (novo, resumo com preço
    cheio, crédito, total e próxima cobrança), `PaymentMethodPicker` (desabilita com a dica quando
    `paymentMode = disabled`), `PaymentModeNotice` (aviso de pagamento indisponível).
  - Polling `usePaymentStatus`: `GET payments/{id}` a cada 3 s por até 30 min enquanto aberto e pendente.
  - Remove `CardRedirectModal`, `PaymentReturnPage`, `usePaymentReturnCheck`, `utils/paymentReturn.ts`
    e o que de `utils/externalNavigation.ts` só servia ao redirecionamento.
  - i18n `pagamento.pt-BR.json` reescrito sem o nome da instituição.
- **Rationale**: FR-001 a FR-005, US1/US2/US6/US7; Princípio VIII (UX antes do React).
