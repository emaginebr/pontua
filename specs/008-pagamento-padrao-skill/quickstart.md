# Quickstart: Pagamento no padrão da skill

**Feature**: `008-pagamento-padrao-skill`. Testes automatizados **nunca** usam a conta real; o roteiro
manual roda em **homologação** (compose via WSL) com a conta de testes (Sandbox).

## 1. Configuração

### Desenvolvimento

```powershell
# sem chave: pagamento desligado (paymentMode = disabled) ou Payment:Provider = simulated
dotnet user-secrets --project backend/Pontua.API set 'Asaas:ApiKey' '$aact_hmlg_...'
dotnet user-secrets --project backend/Pontua.API set 'Asaas:WebhookToken' '<openssl rand -hex 32>'
dotnet user-secrets --project backend/Pontua.API set 'Security:SecretEncryptionKey' '<openssl rand -base64 32>'
```

### Homologação (compose via WSL — skill `wsl-docker`)

`.env` (não versionado), mapeado no `docker-compose.yml` para `Asaas__ApiKey`, `Asaas__WebhookToken`,
`Security__SecretEncryptionKey`:

```text
PONTUA_HOMOLOG_PAYMENT_API_KEY=$aact_hmlg_...
PONTUA_HOMOLOG_PAYMENT_WEBHOOK_TOKEN=...
PONTUA_HOMOLOG_SECRET_ENCRYPTION_KEY=...
```

### Produção (k8s — `devops-engineer`, com autorização do responsável pela conta)

1. Criar no environment `production` do GitHub: `PONTUA_PAYMENT_API_KEY` (`$aact_prod_…`),
   `PONTUA_PAYMENT_WEBHOOK_TOKEN`, `PONTUA_SECRET_ENCRYPTION_KEY`.
2. Deploy (a pipeline valida prefixo × `Asaas__Environment`, chave sem token).
3. No painel da instituição, **trocar** a URL de avisos para `https://{dominio}/api/webhooks/payments`
   com o novo token, API v3, eventos de cobrança, fila ativa.
4. Testar sem header: `curl -i -X POST https://{dominio}/api/webhooks/payments` → `401`.
5. Depois do primeiro deploy verde, remover `PONTUA_ASAAS_API_KEY` e `PONTUA_ASAAS_WEBHOOK_TOKEN`.
6. Pedir à instituição a liberação da **tokenização de cartão** na conta de produção (sem ela o cartão
   salvo falha sem bloquear a compra: `cardSaved = false`).

## 2. Testes automatizados

```powershell
dotnet test backend/Pontua.Tests
cd frontend; npm test
```

Obrigatórios (skill `pagamento-asaas › testes`): `PaymentCardRules`, `ProrationCalculator` (tabela com
datas de Brasília: dia da contratação, 10º dia, último dia, bloqueada = 0, mínimo aplicado, ano
bissexto), `ApplyAsync` (uma vez, valor divergente → `Review`, estado final não muda), webhook (401
sem ler corpo, duplicado, corpo inválido 200, sempre 200), conciliação (pendente recuperada, erro de um
item não para os outros, sem chave só local, diária uma vez por dia), cartão salvo (todos os caminhos),
pagamento desligado (503 nas que cobram; downgrade e ponto funcionam), **vazamento** (número, CVV e
token fora de logs, entidades e respostas) e **neutralidade** (respostas sem o nome, `pay_`, `cus_`,
`sub_`, `evt_`, domínio da instituição). Frontend: `CreditCardForm` sem persistência (nada em
`localStorage`/`sessionStorage` após envio), acessibilidade (vitest-axe) dos componentes novos, e
`grep -ri asaas frontend/src frontend/dist` = 0.

## 3. Roteiro em homologação (Sandbox)

Cartões de teste: aprovado `5162 3062 1937 8829`; recusado `5184 0197 4037 3151`.

| # | Cenário | Esperado |
|---|---|---|
| 1 | Contratar Equipe mensal com cartão aprovado | confirmado na mesma tela, sem sair do Pontua; histórico "Cartão •••• 8829" |
| 2 | Cartão recusado | "O cartão foi recusado. Use outro cartão."; plano não muda; campos do cartão limpos |
| 3 | Clique duplo / duas abas | uma cobrança só |
| 4 | PIX | QR e copia e cola; confirmar no Sandbox; tela muda em ≤ 10 s |
| 5 | Boleto | linha digitável; PDF baixado de `/api/.../boleto.pdf`; confirmar libera |
| 6 | Aviso repetido (reenviar no Sandbox) | nada aplicado de novo; evento `duplicate` |
| 7 | Avisos desligados no Sandbox + pagar PIX | plano aplicado pela conciliação em ≤ 15 min |
| 8 | Upgrade Equipe → Empresa no meio do mês | prévia com crédito; total cobrado = cheio − crédito; após confirmar, assinatura no Sandbox com valor cheio |
| 9 | Salvar cartão | caixa desmarcada por padrão; marcada: "Cartão salvo…", token cifrado no banco |
| 10 | Usar cartão salvo | "Pagar R$ X com Mastercard •••• 8829" aprova sem digitar |
| 11 | Remover cartão / trocar CPF | volta a pedir o cartão completo |
| 12 | Renovação vencida (bloqueio) paga com cartão | desbloqueia na hora |
| 13 | E-mails | renovação gerada, confirmação e atraso enviados pelo Pontua; nenhum e-mail/SMS da instituição |
| 14 | Pagamento desligado (sem chave) | API sobe; ponto funciona; contratar → "Pagamento temporariamente indisponível…" |
| 15 | Neutralidade | DevTools: nenhuma requisição ao domínio da instituição; respostas e bundle sem o nome; e-mails sem o nome |
| 16 | Vazamento | `wsl ... docker compose logs api \| grep -E "<numero>\|ccv\|creditCardToken"` vazio; banco sem número/CVV |
| 17 | Webhook sem token | `401` |
| 18 | Membro não responsável | vê situação, sem valores, botões, boleto nem cartão salvo |
| 19 | Link antigo `/pagamento/retorno` | vai para `/empresa/plano` |
