# Pagamento dos planos

> Documento interno de operação: como o Pontua cobra os planos (features 004, 005, 006 e 008), estados da cobrança, conciliação, cartão salvo, crédito proporcional, configuração por ambiente e diagnóstico.

**Created:** 2026-12-10
**Last Updated:** 2026-12-10

---

## Sumário

1. [Visão geral](#visão-geral)
2. [Conceitos e tabelas](#conceitos-e-tabelas)
3. [Fluxos](#fluxos)
4. [Estados da cobrança e efeitos na assinatura](#estados-da-cobrança-e-efeitos-na-assinatura)
5. [Aplicação única, conferência de valor, aviso e conciliação](#aplicação-única-conferência-de-valor-aviso-e-conciliação)
6. [Cartão salvo por empresa](#cartão-salvo-por-empresa)
7. [Crédito proporcional no upgrade](#crédito-proporcional-no-upgrade)
8. [Pagamento desligado](#pagamento-desligado)
9. [Configuração e secrets por ambiente](#configuração-e-secrets-por-ambiente)
10. [Operação e diagnóstico](#operação-e-diagnóstico)
11. [Referências](#referências)

> Este documento não contém chaves, tokens, CPFs/CNPJs nem dados reais. Valores de exemplo são
> fictícios. O nome da instituição de pagamento (Asaas) aparece só onde é necessário para operar
> (configuração, painel, cadastro do aviso); para o usuário final ele **nunca** aparece.

---

## Visão geral

| Feature | O que trouxe |
|---|---|
| 004 — planos e assinatura | Catálogo fixo no código (Grátis, Equipe, Empresa, Ilimitado; mensal/anual), limites, upgrade imediato, downgrade agendado para o fim da vigência, pagamento simulado |
| 005 — pagamento real | Cobrança real pela instituição de pagamento (API REST v3), assinatura recorrente por plano pago, dados de cobrança da empresa, webhook idempotente, bloqueio por falta de pagamento |
| 006 — cadastro com plano pago | Intenção de compra vinda da landing (`/contratar`), `CompanyPlanSummary.pendingPayment` |
| 008 — padrão de pagamentos | Cartão digitado no próprio Pontua, boleto em PDF servido pela API, instituição invisível, aplicação única com conferência de valor, conciliação em segundo plano, cartão salvo, crédito proporcional, pagamento desligável, secrets neutros, e-mails de cobrança do Pontua |

Princípios vigentes (008):

- **Sem redirecionamento**: PIX, boleto e cartão são pagos dentro do Pontua. A antiga tela
  `/pagamento/retorno` redireciona para a página do plano.
- **Quem paga é a empresa**: dados de cobrança, cartão salvo e assinatura pertencem à empresa; só o
  **responsável** vê valores, paga, vê boleto e cartão salvo.
- **O plano só muda depois que a cobrança é relida na instituição** com situação confirmada **e**
  valor igual ao gravado; cada pagamento é aplicado **uma única vez**.
- **Instituição invisível**: nenhuma tela, resposta da API, rota pública, e-mail, nome de secret ou
  coluna cita a instituição; ids externos (`pay_`, `cus_`, `sub_`, `evt_`) e URLs da instituição não
  saem do servidor. O nome só existe na camada de integração (`Asaas*`), na configuração e em logs
  internos.
- **Valores em centavos (`int`)**, calculados no servidor e gravados na cobrança; mudança de preço
  posterior não altera cobranças criadas.
- **Datas de negócio em horário de Brasília**; colunas `timestamp` em UTC.

Prazos e regras (seção `Payments` do `appsettings.json`):

| Item | Padrão | Chave |
|---|---|---|
| Validade do PIX | 24 horas | `Payments:PixExpirationHours` |
| Vencimento do boleto | hoje + 3 dias **corridos** (data de Brasília) | `Payments:BoletoDueDays` |
| Valor mínimo por cobrança | R$ 5,00 | `Payments:MinimumChargeCents` |
| Intervalo mínimo de consulta ao provedor ao ler uma cobrança aberta | 30 s | `Payments:PollingMinIntervalSeconds` |
| Conciliação (agenda) | ver [Conciliação](#conciliação-em-segundo-plano) | `Payments:Reconciliation*`, `Payments:DailyRunHourUtc` |

---

## Conceitos e tabelas

| Tabela | Papel |
|---|---|
| `company_subscriptions` | Assinatura da empresa (1:1), travada com `FOR UPDATE` em toda transição. Plano, periodicidade, vigência (`current_period_start`/`current_period_end`), downgrade agendado, `provider_subscription_id`, meio e cartão das renovações (`card_brand`, `card_last4`), `full_amount_cents` (preço cheio das renovações), bloqueio (`blocked_at`, `blocked_payment_id`) e `provider_cancel_pending_at` |
| `company_billing_profiles` | Dados de cobrança da empresa (nome, CPF/CNPJ, e-mail), `provider_customer_id` (só servidor), `provider_notifications_disabled_at` |
| `payments` | Cada cobrança: `kind` (contratação, troca, renovação), plano, periodicidade, `list_amount_cents`, `proration_credit_cents`, `amount_cents`, meio, bandeira/final, `status`, `due_date`, `applied_at`, `last_synced_at`, `failure_reason`, ids no provedor (só servidor), `saved_card_on_payment`, `paid_with_saved_card` |
| `payment_webhook_events` | Um registro por aviso recebido (`provider_event_id` único), com `event`, cobrança, `outcome`, `error` e datas. **O corpo do aviso não é gravado nem logado** |
| `company_saved_cards` | Cartão salvo (1 por empresa): `token_encrypted`, `brand`, `last4`, `provider_customer_id`, `saved_by_user_id`, `source_payment_id` |
| `payment_reconciliation_runs` | Contadores de cada rodada da conciliação (`kind`, `run_date`, `items_checked`/`changed`/`failed`) |
| `plan_changes` | Histórico de trocas da 004, ligado à cobrança |

Enums (`smallint` no banco; texto em minúsculas na API):

| Enum | Valores |
|---|---|
| `PaymentKind` | `Contract = 1` (Grátis → pago), `Change = 2` (upgrade ou mensal → anual), `Renewal = 3` |
| `PaymentMethod` | `Pix = 1`, `Boleto = 2`, `CreditCard = 3` |
| `PaymentStatus` | `Pending = 1`, `Confirmed = 2`, `Overdue = 3`, `Canceled = 4`, `Refunded = 5`, `Declined = 6`, `Review = 7` |
| `PaymentWebhookOutcome` | `Received = 1`, `Applied = 2`, `Ignored = 3`, `Duplicate = 4`, `UnknownPayment = 5`, `AmountMismatch = 6`, `Error = 7` |

"Tentativa de troca" = cobrança `Contract` ou `Change`. Existe no máximo **uma tentativa pendente
por empresa** (índice único parcial `ix_payments_company_pending_change`, vale entre réplicas).

---

## Fluxos

### Visão das rotas

| Método | Rota | Uso | Permissão |
|---|---|---|---|
| `GET` | `/api/companies/{companyId}/plan` | Situação do plano, `paymentMode`, meios disponíveis, cobrança pendente, cartão salvo | membro (valores só para o responsável) |
| `GET` | `/api/companies/{companyId}/plan/preview?plan=&billingPeriod=` | Prévia com crédito proporcional | responsável |
| `POST` | `/api/companies/{companyId}/plan/change` | Contratar, upgrade, troca de periodicidade, downgrade | responsável |
| `PUT` | `/api/companies/{companyId}/plan/payment-method` | Trocar o meio ou o cartão das renovações | responsável (permitido no bloqueio) |
| `GET` | `/api/companies/{companyId}/payments[/{paymentId}]` | Lista e detalhe (o detalhe é o polling da tela) | responsável |
| `GET` | `/api/companies/{companyId}/payments/{paymentId}/boleto.pdf` | PDF do boleto aberto | responsável |
| `POST` | `/api/companies/{companyId}/payments/{paymentId}/pay` | Pagar renovação pendente/vencida | responsável (permitido no bloqueio) |
| `POST` | `/api/companies/{companyId}/payments/{paymentId}/cancel` | Cancelar cobrança pendente | responsável (permitido no bloqueio) |
| `GET`/`DELETE` | `/api/companies/{companyId}/saved-card` | Ver/remover o cartão salvo | responsável (remoção permitida no bloqueio) |
| `POST` | `/api/webhooks/payments` | Aviso de pagamento da instituição | anônimo, autenticado pelo token do header |

Rotas com cartão ou CPF/CNPJ levam `[SensitivePayload]`: erro de leitura do corpo responde `400`
"Dados inválidos. Confira os campos e tente de novo." sem ecoar valores. Contrato completo em
`specs/008-pagamento-padrao-skill/contracts/api.md`.

### Contratação e upgrade com cartão digitado no Pontua

O formulário do cartão (número, nome impresso, validade, CVV e dados do titular: CEP, número do
endereço, telefone; nome/e-mail/CPF-CNPJ do titular são opcionais e, vazios, vêm dos dados de
cobrança da empresa) é validado no cliente e no servidor (Luhn, validade não vencida, CVV 3–4, CEP 8,
telefone 10–11, DV do CPF/CNPJ) **antes** de qualquer cobrança. À vista, sem parcelamento; débito não
é oferecido.

Passos no servidor (`SubscriptionService.ChangeWithCardAsync`):

1. Prepara o cartão fora da trava: cartão digitado, cartão salvo (token decifrado só nesta
   requisição) ou "salvar este cartão" (tokeniza antes de cobrar).
2. Transação curta com a assinatura travada: grava a tentativa `Pending` com o valor já com o
   crédito proporcional. Uma tentativa igual (ou cartão ainda em processamento) → `409
   payment_pending`. **Uma tentativa PIX/boleto pendente da mesma empresa é cancelada e substituída
   pelo cartão** (motivo fixo de substituição; a assinatura dela é cancelada no provedor depois).
3. Fora da trava: cria a assinatura recorrente no provedor com o cartão (ou token) e o `remoteIp`; a
   1ª cobrança é capturada na mesma chamada.
4. Resultado:
   - **recusado** → tentativa `Declined`, `402 payment_refused` (o formulário volta com os campos do
     cartão limpos);
   - **dados rejeitados pelo provedor** → tentativa `Canceled`, `400 card_invalid` (nunca reenviado);
   - **provedor fora** → tentativa `Canceled`, `503 payment_unavailable`;
   - **aprovado ou em análise** → grava ids, bandeira e final; se falhar a gravação, cancela a
     assinatura órfã e estorna a captura.
5. Se pediu para salvar e a cobrança foi aceita, grava o cartão salvo (falha não desfaz a compra:
   `cardSaved = false`).
6. **Aprovado** → aplica pelo ponto único (`PaymentEventService.ApplyAsync`): relê no provedor,
   confere o valor, marca `applied_at` → `200 { result: "applied" }`. **Em análise** →
   `202 { result: "pending" }`; a tela consulta a cada 3 s por até 30 min e o aviso ou a conciliação
   aplicam depois.

```mermaid
sequenceDiagram
    autonumber
    actor Resp as Responsável
    participant App as PWA Pontua
    participant API as API Pontua
    participant DB as PostgreSQL
    participant Prov as Instituição de pagamento

    Resp->>App: Escolhe plano e cartão, digita os dados
    App->>App: Valida campos (Luhn, validade, CVV, CEP, telefone)
    App->>API: POST plan/change com payment.creditCard
    opt saveCard marcado
        API->>Prov: Tokeniza o cartão
        Prov-->>API: Token, bandeira e final
    end
    API->>DB: Trava assinatura, grava tentativa Pending com valor e crédito
    Note over API,DB: Tentativa PIX ou boleto pendente é cancelada e substituída
    API->>Prov: Cria assinatura com cartão e remoteIp
    alt Recusado
        Prov-->>API: Recusa
        API->>DB: Tentativa Declined
        API-->>App: 402 payment_refused
    else Aprovado
        Prov-->>API: Assinatura e 1a cobrança confirmada
        API->>DB: Grava ids, bandeira e final, cartão salvo cifrado se pedido
        API->>Prov: Relê a cobrança
        Prov-->>API: Confirmada com valor
        API->>DB: applied_at atômico, plano ativado
        API-->>App: 200 result applied
    else Em análise
        Prov-->>API: Pendente
        API-->>App: 202 result pending
        loop A cada 3 s por até 30 min
            App->>API: GET payments/id
        end
    end
```

Os dados do cartão e do titular passam pela API do Pontua na mesma requisição e são descartados:
nunca vão para banco, log, exceção, cache, resposta nem armazenamento do navegador. Do cartão só
ficam bandeira e quatro últimos dígitos.

### Contratação e upgrade com PIX ou boleto

1. Mesma tentativa (plano, periodicidade e meio) já pendente → `409 payment_pending` com a
   pendente, sem chamar o provedor. Tentativa **diferente** cancela a anterior (regra da 005).
2. Fora de transação: cria a assinatura recorrente no provedor com `value` = total com crédito
   (falha → `503`, nada gravado).
3. Transação curta com trava: grava a cobrança; falha → cancela a assinatura criada (compensação).
4. Resposta `202 { result: "pending" }` com as instruções:
   - **PIX**: QR Code e código copia e cola, válido por 24 h;
   - **boleto**: linha digitável e `pdfUrl` = `/api/companies/{id}/payments/{paymentId}/boleto.pdf`.
     O PDF é relido no provedor **a cada download** e devolvido pela API (`application/pdf`,
     `Cache-Control: no-store`); só o responsável baixa; `404` se não for boleto aberto. Vence em
     hoje + 3 dias corridos.
5. A tela consulta `GET payments/{id}` a cada 3 s; o detalhe relê o provedor se a última consulta
   tiver mais de 30 s.
6. A confirmação chega pelo aviso (`/api/webhooks/payments`), pelo polling ou pela conciliação —
   os três passam pelo mesmo ponto único e o plano muda uma vez.

```mermaid
sequenceDiagram
    autonumber
    actor Resp as Responsável
    participant App as PWA Pontua
    participant API as API Pontua
    participant DB as PostgreSQL
    participant Prov as Instituição de pagamento
    participant Rec as Conciliação

    Resp->>App: Escolhe plano e PIX ou boleto
    App->>API: POST plan/change
    API->>Prov: Cria assinatura com valor total
    Prov-->>API: Assinatura e 1a cobrança
    API->>DB: Grava tentativa Pending
    API-->>App: 202 com QR Code ou linha digitável e pdfUrl
    Resp->>Prov: Paga no banco
    par Aviso
        Prov->>API: POST /api/webhooks/payments com token no header
        API->>API: Compara token em tempo constante antes de ler o corpo
        API->>DB: Registra evento por id único
        API->>Prov: Relê a cobrança
        Prov-->>API: Confirmada com valor
        API->>DB: applied_at atômico, plano ativado
        API-->>Prov: 200 received true
    and Polling da tela
        App->>API: GET payments/id a cada 3 s
        API-->>App: confirmed
    end
    Note over Rec,DB: Se o aviso se perder
    Rec->>DB: Lista cobranças abertas sem consulta há mais de 5 min
    Rec->>Prov: Relê cada cobrança
    Rec->>DB: Aplica pelo mesmo ponto único, uma única vez
```

### Renovação pela assinatura recorrente

- Cada plano pago tem uma assinatura recorrente no provedor (`provider_subscription_id`). No
  cartão, a renovação é cobrada sozinha no vencimento; em PIX/boleto, o provedor gera a cobrança
  antes do vencimento.
- A cobrança de renovação chega ao Pontua pelo aviso `PAYMENT_CREATED` ou, se ele se perder, pela
  rotina diária / leitura do responsável (até 15 dias antes do fim da vigência), que lista as
  cobranças da assinatura e registra as desconhecidas como `Renewal`.
- Com downgrade agendado para plano pago, a renovação é do plano de destino; com o Grátis agendado,
  a renovação registrada é cancelada na hora.
- Renovação confirmada: vigência avança a partir do **fim da anterior** (pagamento atrasado não
  estende); paga antes do fim, fica confirmada e é aplicada na virada.
- Cartão de renovação recusado: a cobrança segue `Pending` (o provedor tenta de novo) com motivo
  fixo e e-mail `payment-refused`.
- O provedor tem as notificações ao pagador **desligadas**; os e-mails de cobrança são do Pontua
  (outbox da 007), com link só para a página do plano. **Só renovações geram e-mail de cobrança**:

| Template | Quando |
|---|---|
| `payment-created` | renovação nova em PIX/boleto registrada e ainda aberta |
| `payment-confirmed` | renovação confirmada |
| `payment-overdue` | renovação vencida (bloqueio), uma vez por cobrança |
| `payment-refused` | cartão da renovação recusado |

Contratação/upgrade não usam esses templates de cobrança: o resultado aparece na própria tela.

### Pagamento de renovação vencida

`POST payments/{paymentId}/pay` (permitido com a empresa bloqueada):

- **cartão** (digitado ou salvo): paga a cobrança existente no provedor — a assinatura continua a
  mesma; aprovada → aplica pelo ponto único e **desbloqueia na hora**;
- **PIX/boleto**: devolve as instruções da própria cobrança;
- tentativa de troca ou cobrança fechada → `422 payment_not_payable` ("Só é possível pagar uma
  cobrança pendente."); recusa → `402`; dados rejeitados → `400 card_invalid`; provedor fora ou
  desligado → `503`.

### Troca do cartão das renovações

`PUT plan/payment-method` com `method = creditCard` (cartão digitado, salvo ou "salvar este") troca
o cartão **da assinatura** no provedor; com PIX/boleto troca o meio das próximas renovações.
Recusado → `402`; rejeitado → `400 card_invalid`; Grátis ou sem assinatura no provedor → `422`.
Remover o cartão salvo **não** altera o cartão da assinatura.

---

## Estados da cobrança e efeitos na assinatura

```mermaid
stateDiagram-v2
    [*] --> Pending : cobrança criada
    Pending --> Confirmed : confirmada e valor confere, applied_at
    Pending --> Review : confirmada com valor diferente
    Pending --> Declined : cartão recusado na tentativa
    Pending --> Canceled : cancelada pelo responsável, substituída ou tentativa vencida
    Pending --> Overdue : renovação vencida, bloqueia a empresa
    Overdue --> Confirmed : renovação paga, desbloqueia
    Overdue --> Canceled : downgrade para o Grátis no bloqueio
    Canceled --> Refunded : paga mesmo assim, estorno automático
    Declined --> Refunded : paga mesmo assim, estorno automático
    Confirmed --> Refunded : estorno ou contestação, bloqueia
    Review --> [*] : tratamento manual
    Confirmed --> [*]
    Refunded --> [*]
```

| Status (API) | Significado | Efeito |
|---|---|---|
| `pending` | aguardando pagamento ou em análise | nenhum; valem os limites do plano atual |
| `confirmed` | paga, valor conferido, `applied_at` preenchido | tentativa de troca: plano novo ativo, vigência recomeça na confirmação, assinatura anterior cancelada no provedor; renovação: vigência avança e a empresa é desbloqueada |
| `review` | confirmada no provedor com valor **diferente** do gravado | **nada liberado**; motivo "Valor pago diferente do cobrado: em conferência."; log de alerta; tratada manualmente pela equipe |
| `declined` | cartão recusado (tentativa de troca) | plano não muda; histórico registra a recusa |
| `canceled` | cancelada pelo responsável, substituída por outra tentativa, **tentativa de troca vencida** (motivo "O prazo de pagamento venceu."; a tela mostra "Expirada"), cancelada no provedor, ou renovação com Grátis agendado | assinatura da tentativa cancelada no provedor; cartão salvo por ela é apagado |
| `overdue` | **renovação** vencida sem pagamento (a tela mostra "Vencida") | **bloqueia** a empresa (`blocked_at`, `blocked_payment_id`) |
| `refunded` | estornada/contestada depois de confirmada, ou paga depois de cancelada/recusada | estorno/contestação da cobrança vigente bloqueia a empresa; paga depois de cancelada é estornada sem mudar o plano |

Uma tentativa de troca vencida **não** fica `overdue`: vai para `canceled`. O status `overdue` é
exclusivo de renovações.

### Bloqueio por falta de pagamento (005)

- Começa quando a renovação vence sem pagamento (ou na virada preguiçosa da vigência) e quando a
  cobrança que ativou o período é estornada ou contestada. O Grátis nunca é bloqueado.
- Bloqueada: marcação de ponto e qualquer criação/reativação são recusadas (filtro global; ações
  liberadas levam `[AllowWhenCompanyBlocked]`). O responsável pode pagar, alterar dados de cobrança,
  desativar membros, excluir equipes, excluir/arquivar cargos e revogar convites. Nada é apagado.
- Desbloqueia: pagamento confirmado da renovação vencida, ou downgrade para o Grátis com a empresa
  dentro dos limites (vale na hora, encerra a assinatura e cancela a cobrança vencida).
- No bloqueio o crédito proporcional é **zero**.

---

## Aplicação única, conferência de valor, aviso e conciliação

### Ponto único de aplicação

Todo caminho que muda plano por pagamento — cartão aprovado na hora, aviso, polling e conciliação —
passa por `PaymentEventService.ApplyAsync`:

1. **Relê a cobrança no provedor** (nunca confia só no corpo do aviso). Inexistente no provedor =
   cancelada.
2. Confirmada (`CONFIRMED`/`RECEIVED`/`RECEIVED_IN_CASH`) **e** valor × 100 == `amount_cents` →
   aplica; valor diferente → `Review`, outcome `AmountMismatch`, nada liberado.
3. Transação com a assinatura travada (`FOR UPDATE`) e a cobrança **relida depois da trava**; a
   aplicação usa `UPDATE payments SET applied_at = … WHERE payment_id = @id AND applied_at IS NULL`.
   Zero linhas = já aplicada por outro caminho → sem efeito. Vale entre réplicas.
4. Chamadas ao provedor (cancelar assinatura anterior, estornar, ajustar valor/vencimento) rodam
   **depois do commit**, em melhor esforço; falha não desfaz a aplicação — a rotina diária corrige.
   Falha de estorno gera log de erro "estornar manualmente".

### Aviso de pagamento — `POST /api/webhooks/payments`

1. Token do header do provedor (`asaas-access-token`) comparado em **tempo constante antes de ler o
   corpo**; ausente, errado ou não configurado → `401` sem corpo.
2. Corpo até 256 KB; inválido ou maior → `200` e ignorado.
3. `provider_event_id` único → aviso repetido = `Duplicate`, `200`.
4. Só eventos `PAYMENT_*` com id de cobrança; demais → `Ignored`.
5. Cobrança desconhecida: se for de uma assinatura vigente, vira renovação; senão `UnknownPayment`.
6. Aplica pelo ponto único → `Applied` / `AmountMismatch` / `Error` (erro de negócio ou de
   infraestrutura fica registrado; a conciliação reaplica).
7. Autenticado → **sempre** `200 { "received": true }` (respostas não-2xx pausam a fila do provedor).

Se a conferência no provedor falhar, eventos que liberam acesso não são aplicados (erro registrado,
a conciliação aplica depois); os demais usam os dados do aviso. O conteúdo do aviso não é gravado nem
logado — só id, tipo, cobrança, resultado e datas.

### Conciliação em segundo plano

`PaymentReconciliationService` (`BackgroundService` em `Pontua.Infra/Workers`) é registrado só com
`Payment__Provider=asaas`. Executa `PaymentReconciliationRunner`.

| Item | Valor |
|---|---|
| 1ª rodada | 60 s após a API subir (`ReconciliationFirstDelaySeconds`) |
| Frequente | a cada 10 min (`ReconciliationIntervalMinutes`) |
| Carência | relê cobranças sem consulta há mais de 5 min (`ReconciliationPendingAgeMinutes`) |
| Lote | até 200 itens por consulta (`ReconciliationBatchSize`) |
| Diária | uma vez por dia, na primeira rodada **a partir das 06:00 UTC** (`DailyRunHourUtc`); a marca em `payment_reconciliation_runs` (índice único por `run_date`) impede repetição após reinício |
| Várias réplicas | cada rodada roda dentro de `pg_try_advisory_lock` (chave fixa da conciliação); sem a trava, a réplica pula a rodada |
| Isolamento | cada item em escopo de DI próprio e `try/catch` próprio; erro conta em `items_failed` e a rodada segue |

**Rodada frequente** (só com o provedor ligado):

- cobranças `Pending`/`Overdue` com id no provedor → `ApplyAsync`;
- tentativas de troca sem id no provedor (cartão interrompido) → resolve pela assinatura;
- assinaturas com `provider_cancel_pending_at` (cancelamento pendente de quando o pagamento estava
  desligado) → cancela no provedor.

**Rodada diária**:

- sempre (mesmo desligado): viradas vencidas — downgrade agendado, Grátis, bloqueio;
- com o provedor ligado: para cada empresa com assinatura no provedor, registra renovações sem aviso
  (e envia o e-mail), relê cobranças abertas e **realinha valor e vencimento** da assinatura no
  provedor (ex.: assinatura que ficou com o valor com desconto do upgrade);
- cadastros de pagador ainda com notificações do provedor ligadas → desliga;
- apaga rodadas frequentes com mais de 30 dias.

Com avisos desligados, um pagamento confirmado é aplicado em até ~15 min (10 min de intervalo + 5
min de carência).

---

## Cartão salvo por empresa

- **Consentimento**: caixa "Salvar este cartão para as próximas compras", **desmarcada por padrão**.
  Sem ela, nada do cartão fica além de bandeira e final na cobrança.
- **Um por empresa**; salvar outro substitui (upsert por `company_id`).
- **O que é guardado**: só o token do cartão emitido pelo provedor, **cifrado com AES-256-GCM**
  (`AesGcmSecretProtector`, nonce aleatório de 12 bytes, `base64(nonce|tag|cifra)`) com a chave
  `Security__SecretEncryptionKey`; mais bandeira, final, cliente no provedor que gerou o token, quem
  salvou e `source_payment_id` (a cobrança que o salvou). Validade, número e CVV não são guardados.
  O token nunca é devolvido nem logado.
- **Quando é gravado**: tokeniza antes de cobrar e grava só quando a cobrança é aceita (aprovada ou
  em análise). Falha de tokenização (ex.: tokenização não liberada na conta de produção) ou de
  gravação não bloqueia a compra: `cardSaved = false` e a mensagem "Não foi possível salvar o
  cartão. A compra foi concluída normalmente.".
- **Uso**: em contratações, pagamento de renovação e troca do cartão da assinatura, sem pedir CVV.
  O token só vale com o mesmo cliente no provedor.
- **Desligado** sem `Security__SecretEncryptionKey`: `savedCardEnabled = false`, a caixa não aparece
  e `saveCard` é ignorado. Chave presente e inválida derruba a subida.

Quando o cartão salvo é **apagado**:

| Gatilho | Detalhe |
|---|---|
| Responsável remove | `DELETE saved-card` (confirmação "Remover o cartão salvo? As assinaturas já ativas continuam cobrando no cartão delas.") |
| CPF/CNPJ de cobrança alterado | troca o cliente no provedor; resposta com `savedCardRemoved: true` |
| Cliente divergente ou token ilegível ao usar | apagado e `400 saved_card_unavailable` (chave trocada torna os tokens ilegíveis) |
| A cobrança que o salvou termina sem pagamento | recusada, cancelada ou vencida — apagado **só se** `source_payment_id` do cartão for essa cobrança (e bandeira/final conferirem); um cartão salvo depois por outra compra não é afetado |

Recusa com o cartão salvo **não** o apaga ("O cartão salvo foi recusado. Use outro cartão.").

---

## Crédito proporcional no upgrade

Vale para **upgrade** e **troca de mensal para anual** no meio da vigência (substitui o "sem
pró-rata" da 004/005). Função pura `ProrationCalculator.Compute`:

- datas em **data de Brasília**;
- `totalDays` = dias do período vigente **real** (`current_period_start` → `current_period_end`, fim
  exclusivo: 28–31 no mensal, 365/366 no anual);
- o dia do início e o dia da troca contam como usados:
  `remaining = max(0, totalDays − (troca − início + 1))`;
- `credit = floor(pago × remaining ÷ totalDays)` (truncado no centavo), onde `pago` = `amount_cents`
  da cobrança confirmada que abriu o período vigente (o que foi efetivamente pago);
- `total = max(preço cheio − credit, R$ 5,00)`; o excedente do crédito **se perde** (não vira
  saldo);
- crédito **zero** com a empresa bloqueada, sem cobrança confirmada que abriu o período (ex.:
  assinatura herdada do simulado) ou com o período ainda não iniciado.

A prévia (`GET plan/preview`) mostra preço cheio, crédito, dias restantes, total, mínimo aplicado e
próxima cobrança. O `POST plan/change` **recalcula no servidor** (nunca usa o valor da prévia) e grava
`list_amount_cents`, `proration_credit_cents` e `amount_cents`. A assinatura nova nasce com o total;
após a confirmação, o valor da assinatura no provedor volta ao preço cheio (`full_amount_cents`) para
as renovações — e a rotina diária confere.

**Exemplo** (valores do catálogo usados no contrato da 008):

| Item | Valor |
|---|---|
| Plano atual | Equipe mensal, pago R$ 39,90, período 01/11 → 01/12 (30 dias) |
| Troca em | 10/11 (dias 01 a 10 usados = 10) |
| Dias restantes | 30 − 10 = **20** |
| Crédito | floor(3990 × 20 ÷ 30) = **2660** → R$ 26,60 |
| Destino | Empresa mensal, preço cheio R$ 79,90 |
| Total da 1ª cobrança | 7990 − 2660 = **5330** → R$ 53,30 |
| Renovações seguintes | R$ 79,90 |

Se `preço cheio − crédito` ficar abaixo de R$ 5,00, cobra-se R$ 5,00 (`minimumApplied = true`).

---

## Pagamento desligado

Com `Payment__Provider=asaas` e **sem** `Asaas__ApiKey`, a API sobe normalmente (inclusive em
produção) com `DisabledPaymentGatewayAppService`:

- `paymentMode = "disabled"`; a interface desabilita os meios de pagamento com a dica;
- ações que cobram (contratação/upgrade imediato, `payments/{id}/pay`, troca de cartão) respondem
  `503 payment_unavailable` "Pagamento temporariamente indisponível. Tente de novo mais tarde.", sem
  gravar nada;
- marcação de ponto, leituras, downgrade agendado, cancelamento de agendamento e Grátis no bloqueio
  continuam funcionando;
- downgrade/cancelamento que precisaria cancelar a assinatura no provedor é aplicado no Pontua e
  marcado em `provider_cancel_pending_at`; a conciliação cancela no provedor quando a chave voltar;
- a conciliação roda só as partes locais (viradas);
- log de subida: "Pagamento DESLIGADO …".

A subida **falha** (mensagem cita o item, nunca o valor) com: provedor desconhecido; Production sem
provedor ou com `simulated`; chave de outro ambiente (prefixo × `Asaas__Environment`); chave sem
token de avisos; `Payments:*` inválido; `Security__SecretEncryptionKey` presente e inválida.

---

## Configuração e secrets por ambiente

### Variáveis da API

| Variável | Papel |
|---|---|
| `Payment__Provider` | `asaas` (provedor real) ou `simulated` (só desenvolvimento/testes; proibido em Production) |
| `Payment__SimulatedResult` | resultado do simulado (`approve` etc.) |
| `Asaas__Environment` | `Sandbox` ou `Production`; define a URL da API e o prefixo esperado da chave (`$aact_hmlg_` / `$aact_prod_`) |
| `Asaas__ApiKey` | chave de API (secret); vazia = pagamento desligado |
| `Asaas__WebhookToken` | token do aviso (secret); obrigatório se houver chave |
| `Asaas__ApiUrl`, `Asaas__UserAgent`, `Asaas__TimeoutSeconds` | ajustes opcionais da integração |
| `Security__SecretEncryptionKey` | chave AES de 32 bytes em base64 (secret); vazia = cartão salvo desligado |
| `Payments__*` | regras (mínimo, prazos, agenda da conciliação), sem segredos |

### Secrets por ambiente

| Ambiente | Chave de API | Token do aviso | Chave de cifragem | Onde |
|---|---|---|---|---|
| Dev (`Development`) | `Asaas:ApiKey` | `Asaas:WebhookToken` | `Security:SecretEncryptionKey` | `dotnet user-secrets` em `backend/Pontua.API`; ou `Payment:Provider=simulated` / sem chave |
| Homolog (`Docker`, compose via WSL) | `PONTUA_HOMOLOG_PAYMENT_API_KEY` | `PONTUA_HOMOLOG_PAYMENT_WEBHOOK_TOKEN` | `PONTUA_HOMOLOG_SECRET_ENCRYPTION_KEY` | `.env` não versionado (modelo em `.env.example`, vazio), mapeado no `docker-compose.yml` para `Asaas__*`/`Security__*`; `PAYMENT_PROVIDER` escolhe `simulated`/`asaas` |
| Prod (`Production`, Kubernetes) | `PONTUA_PAYMENT_API_KEY` | `PONTUA_PAYMENT_WEBHOOK_TOKEN` | `PONTUA_SECRET_ENCRYPTION_KEY` | environment `production` do GitHub → Secret `pontua-api-secrets` (`Asaas__ApiKey`, `Asaas__WebhookToken`, `Security__SecretEncryptionKey`); ConfigMap `pontua-api-env` com `Payment__Provider=asaas` e `Asaas__Environment` |

Regras:

- Os três são **opcionais** e só entram no Secret do cluster se existirem no GitHub.
- O passo **Validar secrets** da pipeline falha antes de tocar no cluster (citando só o nome do
  secret) quando: o prefixo da chave não bate com `Asaas__Environment`; há chave sem token; a chave de
  cifragem não é 32 bytes em base64.
- Homologação usa valores **diferentes** dos de produção (chave de Sandbox, token e chave de cifragem
  próprios).
- Gerar: token com `openssl rand -hex 32`; chave de cifragem com `openssl rand -base64 32`. Cadastrar
  com `gh secret set … --env production` lendo da entrada padrão (passo a passo em
  `deploy/k8s/README.md`, seção Pagamento). Nunca colocar valores em arquivo versionado.
- Os nomes antigos `PONTUA_ASAAS_API_KEY`/`PONTUA_ASAAS_WEBHOOK_TOKEN` **não são mais lidos**:
  cadastrar os novos **antes** do primeiro deploy da 008 e apagar os antigos só depois do primeiro
  deploy verde (o deploy recria o Secret só com o que existe).

### Cadastro do aviso por ambiente

No painel da instituição (Integrações → Webhooks), **na conta de cada ambiente** (Sandbox e
Produção):

1. URL: `https://<domínio do ambiente>/api/webhooks/payments` (a antiga `/api/webhooks/asaas` não
   existe mais — responde 404).
2. *Token de autenticação* = o mesmo valor do secret de token do ambiente.
3. API v3, eventos de cobrança e de assinatura, fila ativa.
4. Conferir: `curl -i -X POST https://<domínio>/api/webhooks/payments` sem header → `401`; no
   painel, as entregas respondem `200`.
5. Em produção, pedir à instituição a liberação da **tokenização de cartão** (sem ela o cartão salvo
   falha sem bloquear a compra).

Avisos perdidos na janela de troca são cobertos pelo reenvio do provedor e pela conciliação.

### Rotação

| O quê | Como | Impacto |
|---|---|---|
| Chave de API | atualizar o secret no GitHub e rodar o deploy de produção (pode ser com a ref atual) | rollout com o valor novo |
| Token do aviso | atualizar o secret **e** o painel | entre as duas trocas, entregas podem receber `401`; o provedor reenvia e a conciliação cobre |
| Sandbox ↔ Produção | trocar a chave **e** `Asaas__Environment` no ConfigMap no mesmo deploy; cadastrar o aviso na conta do ambiente novo | chave e ambiente divergentes barram o deploy |
| Chave de cifragem | **não rotacionar** sem aceitar a perda: todos os cartões salvos ficam ilegíveis e são apagados no próximo uso; os clientes salvam de novo | — |
| Desligar o pagamento | remover a chave (e o token) do GitHub e rodar o deploy | API sobe com pagamento desligado |

---

## Operação e diagnóstico

### Como diagnosticar uma cobrança

Partir do `payment_id` do Pontua (é o que aparece na tela e na API; ids do provedor ficam só no
banco e nos logs internos).

1. **A cobrança**:

   ```sql
   SELECT payment_id, company_id, kind, plan, billing_period, method, status,
          list_amount_cents, proration_credit_cents, amount_cents,
          due_date, applied_at, last_synced_at, failure_reason,
          card_brand, card_last4, saved_card_on_payment, paid_with_saved_card,
          created_at, updated_at
   FROM payments
   WHERE payment_id = <id>;
   ```

   - `status = 2` sem `applied_at` não deve existir para cobranças novas; `applied_at` preenchido =
     plano aplicado.
   - `last_synced_at` antigo com `status` 1/3 → a conciliação ainda não releu (provedor fora? ver
     logs).
   - `status = 7` (`Review`) → comparar `amount_cents` com o valor pago no painel do provedor e
     tratar manualmente (estorno ou ajuste); nada foi liberado.
   - `failure_reason` é sempre um texto fixo do Pontua.

2. **Avisos recebidos** dessa cobrança (pelo `provider_payment_id` da linha acima):

   ```sql
   SELECT provider_event_id, event, outcome, error, received_at, processed_at
   FROM payment_webhook_events
   WHERE provider_payment_id = '<provider_payment_id>'
   ORDER BY received_at;
   ```

   `outcome`: 2 aplicado, 3 ignorado, 4 duplicado, 5 cobrança desconhecida, 6 valor divergente, 7
   erro (ver `error`). Nenhuma linha → o aviso não chegou (ver cadastro no painel e `401` nos logs da
   API).

3. **Assinatura e bloqueio** da empresa:

   ```sql
   SELECT plan, billing_period, current_period_start, current_period_end,
          scheduled_plan, payment_method, card_brand, card_last4, full_amount_cents,
          blocked_at, blocked_payment_id, provider_cancel_pending_at
   FROM company_subscriptions
   WHERE company_id = <company_id>;
   ```

4. **Conciliação**:

   ```sql
   SELECT kind, run_date, started_at, finished_at, items_checked, items_changed, items_failed
   FROM payment_reconciliation_runs
   ORDER BY started_at DESC
   LIMIT 20;
   ```

   Sem rodadas recentes → verificar se `Payment__Provider=asaas` e se o pod está de pé. Rodadas com
   `items_failed > 0` → logs "Conciliação: item com erro (…)".

5. **Logs da API** (só ids internos, situação, valor e tipo do erro): procurar o `payment_id` e
   mensagens como "Aviso … : Applied", "em conferência, nada liberado", "Conciliação …",
   "estornar manualmente". Homologação: `wsl --cd <repo> -e docker compose logs api`; produção:
   `kubectl logs` no namespace do Pontua (ver `deploy/k8s/README.md`).

6. **Painel do provedor**: conferir a situação e o valor da cobrança e da assinatura, e as entregas
   do webhook (HTTP 200/401).

Situações comuns:

| Sintoma | Causa provável | Ação |
|---|---|---|
| Pago, plano não mudou, cobrança `pending` | aviso não chegou e conciliação ainda não rodou | aguardar até ~15 min; abrir a cobrança na tela força releitura (intervalo mínimo de 30 s) |
| Cobrança `review` | valor pago ≠ valor cobrado | conferir no painel; estornar ou ajustar manualmente |
| Entregas com 401 no painel | token do painel ≠ secret | alinhar painel e secret (ver Rotação) |
| Empresa bloqueada após pagar | renovação paga ainda não conferida | ver avisos e conciliação; pagar pela tela com cartão desbloqueia na hora |
| `saved_card_unavailable` | CPF/CNPJ trocado ou chave de cifragem trocada | cliente usa outro cartão (e salva de novo, se quiser) |
| Contratar responde 503 | pagamento desligado ou provedor fora | ver log de subida ("Pagamento DESLIGADO") e secrets |
| Estorno não feito | falha pós-commit | log "estornar manualmente"; fazer no painel |

### Testes de vazamento e neutralidade

| Teste | O que garante |
|---|---|
| `backend/Pontua.Tests/Integration/CardLeakTests.cs` | checkout com cartão de teste e `saveCard`: número, CVV e token em claro ausentes de logs (inclusive exceções), entidades (exceto `token_encrypted`), respostas e `ToString()` dos DTOs (que devolvem `***`) |
| `backend/Pontua.Tests/API/PaymentNeutralityTests.cs` | respostas da API sem o nome da instituição, sem ids `pay_`/`cus_`/`sub_`/`evt_` e sem domínio/URLs da instituição |
| Frontend | `CreditCardForm` sem persistência (nada em `localStorage`/`sessionStorage` após envio); `grep -ri asaas frontend/src frontend/dist` = 0 (inclusive source maps); chunk de pagamento fora do precache do PWA |
| Manual (homologação) | `docker compose logs api` sem número de cartão, `ccv` ou token; DevTools sem requisições ao domínio da instituição; e-mails sem o nome |

Rodar: `dotnet test backend/Pontua.Tests` e `cd frontend; npm test`. Testes automatizados nunca usam
a conta real; o roteiro manual (cartões de teste do Sandbox) está em
`specs/008-pagamento-padrao-skill/quickstart.md`.

---

## Referências

- `specs/004-planos-assinatura/`, `specs/005-pagamento-asaas/`, `specs/006-cadastro-plano-pago/`
- `specs/008-pagamento-padrao-skill/` — `spec.md`, `research.md`, `data-model.md`,
  `contracts/api.md`, `quickstart.md`
- `deploy/k8s/README.md` — seção Pagamento (secrets, cadastro do aviso, rotação)
- `.specify/memory/constitution.md` — variáveis de ambiente e princípios
- Código: `PaymentEventService`, `SubscriptionService`, `BillingService`, `SavedCardService`,
  `ProrationCalculator`, `PaymentReconciliationRunner` (`backend/Pontua.Domain/Services/`);
  `PaymentReconciliationService` (`backend/Pontua.Infra/Workers/`); `PaymentWebhookController`
  (`backend/Pontua.API/Controllers/`); `Startup.AddPontuaPayment` (`backend/Pontua.Application/`)
