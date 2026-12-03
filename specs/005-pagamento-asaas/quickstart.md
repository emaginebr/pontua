# Quickstart: Pagamento real pelo Asaas

**Feature**: `005-pagamento-asaas`

## 1. Conta sandbox do Asaas (uma vez, feito pela equipe)

1. Criar conta em `https://sandbox.asaas.com` e gerar a chave de API (começa com `$aact_hmlg_`).
2. Inventar um token de webhook longo (ex.: `openssl rand -hex 32`).
3. No painel sandbox › Integrações › Webhooks: URL `https://pontua.site/api/webhooks/asaas`,
   token do passo 2, eventos de **cobrança** ligados, fila habilitada.
4. Guardar chave e token com o **mesmo nome** nos dois lugares (nunca no Git):
   - produção: secrets do GitHub `PONTUA_ASAAS_API_KEY` e `PONTUA_ASAAS_WEBHOOK_TOKEN`
     (recomendado no environment `production`; ver `deploy/k8s/README.md`, seção Asaas). A
     pipeline **Deploy Production** os grava no Secret `pontua-api-secrets` como `Asaas__ApiKey` e
     `Asaas__WebhookToken`; nenhum Secret é criado à mão no cluster;
   - homologação: `.env` local (`PONTUA_ASAAS_API_KEY`, `PONTUA_ASAAS_WEBHOOK_TOKEN`), lido pelo
     `docker-compose.yml`.

## 2. Configuração por ambiente

| Ambiente | `Payment__Provider` | `Asaas__Environment` | Observação |
|---|---|---|---|
| Development | `simulated` (padrão) | — | testes e dev sem rede |
| Docker (homologação) | `PAYMENT_PROVIDER` do `.env` (padrão `simulated`; `asaas` exige `PONTUA_ASAAS_API_KEY` e `PONTUA_ASAAS_WEBHOOK_TOKEN` no `.env`) | `ASAAS_ENVIRONMENT` (padrão `Sandbox`) | o Asaas não alcança `localhost`: a confirmação chega pela **reconciliação** (R-05) |
| Production | `asaas` (obrigatório, ConfigMap `pontua-api-env`) | `Sandbox` até decisão (ConfigMap) | chave e token dos secrets do GitHub `PONTUA_ASAAS_API_KEY`/`PONTUA_ASAAS_WEBHOOK_TOKEN`; a pipeline confere o prefixo da chave contra `Asaas__Environment`; webhook real em `pontua.site` |

Subida recusada (mensagem sem o valor) quando: chave de sandbox com `Production` (ou o contrário);
Production com `simulated`; Production sem chave ou sem token.

## 3. Testes automatizados

```bash
cd backend && dotnet test                     # unitários (gateway simulado, Asaas com HttpMessageHandler falso)
PONTUA_TEST_DB="Host=localhost;..." dotnet test   # + integração (webhook concorrente, trava, idempotência)
cd frontend && npm run lint && npm run test && npm run build && npm run check:pwa
```

## 4. Roteiro de validação no sandbox

Cartões de teste do sandbox: ver a documentação do Asaas (aprovado e recusado). PIX e boleto
são "pagos" pelo painel sandbox (cobrança › "Confirmar pagamento" / "Receber em dinheiro").

1. Empresa no Grátis, responsável sem dados de cobrança → escolhe Equipe mensal → modal pede
   dados de cobrança; CPF inválido é recusado no campo.
2. Informa dados válidos, escolhe **PIX** → aparecem QR e "Copiar código"; plano continua Grátis;
   `GET plan` mostra `pendingPayment` `pending`.
3. Confirma o pagamento no painel sandbox → em até 1 min (webhook) o modal mostra "Pagamento
   confirmado"; empresa no Equipe; criar equipe funciona; histórico com `Upgrade` e `payment_id`.
4. Reenviar o mesmo evento pelo painel (ou `curl` com o mesmo `id`) → nada muda (idempotência).
5. `curl` no webhook sem token ou com token errado → 401, nada muda.
6. Equipe → Empresa com **boleto** → linha digitável + PDF; antes de pagar, escolher Ilimitado com
   **cartão** → aviso de cancelamento da pendente; a cobrança do boleto fica `canceled` no Asaas.
7. Abrir a fatura do cartão e pagar com cartão de teste aprovado → plano Ilimitado; assinatura
   antiga cancelada no Asaas (só uma assinatura ativa para a empresa).
8. Pagar no painel a cobrança do boleto cancelada (se o sandbox permitir) → estorno automático; o
   plano não muda.
9. Agendar downgrade Ilimitado → Equipe → no Asaas a assinatura passa a valor/ciclo do Equipe;
   cancelar o agendamento → volta ao Ilimitado. **Validar `PUT subscriptions` trocando ciclo** (R-03).
10. Agendar downgrade para o Grátis → assinatura com `endDate` = fim da vigência; cancelar o
    agendamento → `endDate` limpo.
11. **Renovação**: no banco, recuar `current_period_end` para ontem e, no painel, forçar o
    vencimento da cobrança de renovação → `PAYMENT_OVERDUE` → empresa bloqueada: colaborador não
    marca ponto (online e offline novo), criar cargo/convite/equipe → `company_blocked`;
    desativar membro, revogar convite e arquivar cargo funcionam.
12. Pagar a cobrança vencida no painel → desbloqueio em até 1 min; vigência nova a partir do fim
    da anterior.
13. Repetir o bloqueio com a empresa acima do Grátis → "Mudar para o Grátis" mostra o gap; após
    reduzir, o downgrade vale na hora, desbloqueia, e a assinatura e a cobrança vencida somem do
    Asaas.
14. Marcação offline feita antes do bloqueio e enviada depois → aceita; feita depois → recusada no
    lote com "empresa bloqueada".
15. Membro de duas empresas, uma bloqueada → na outra tudo funciona.
16. Logs da API: nenhum CPF/CNPJ completo, chave ou token (SC-005).
17. Trocar `Asaas__ApiKey` por uma chave `$aact_prod_` mantendo `Sandbox` → a API não sobe, com
    mensagem que não mostra a chave.
18. **Recorrência do cartão pago pela fatura** (R-04): no sandbox, avançar a assinatura paga com
    cartão e conferir que a renovação é cobrada sozinha no cartão salvo.

## Resultado na homologação — 2026-12-03 (provedor simulado, sem chave do sandbox)

Sem chave do Asaas no `.env` (hoje `PONTUA_ASAAS_API_KEY`), a homologação subiu com `Payment__Provider=simulated`. Roteiro
`roteiro005.py` (scratchpad) — 17/17 OK:

- `paymentMode = simulated`; perfil inexistente → 404; CPF inválido → 400; CPF válido → mascarado;
  edição sem `cpfCnpj` mantém o documento; Equipe contratado (`applied`); `GET payments` responde;
  membro não vê dados de cobrança; webhook sem token → 401.
- Bloqueio: API com `PAYMENT_SIMULATED_RESULT=decline` e `current_period_end` recuado 3 dias →
  empresa bloqueada; membro não marca ponto (422 `company_blocked`, "Fale com o responsável…");
  criar equipe e upgrade → `company_blocked`; desativar membro permitido; Grátis no bloqueio →
  aplicado na hora e desbloqueia; ponto volta a funcionar.

Testes: backend 847/847 (com `PONTUA_TEST_DB`); frontend 353/353, lint e build OK, `check:pwa`
886,3 KiB.

**Pendente com a chave do sandbox**: passos 1–18 deste roteiro contra o Asaas (T045) e os pontos
abertos de R-03/R-04 (T046).

## Resultado no Asaas Sandbox — 2026-12-03 (homologação, `Payment__Provider=asaas`)

Roteiro `roteiro005s.py` (scratchpad) — 30/30 OK (empresas 18 e 19); o pagamento é simulado pela API
do sandbox (`receiveInCash` para PIX, `payWithCreditCard` com cartão de teste) e a confirmação chega
pela **reconciliação** (o Asaas não alcança `localhost`).

- Passos 1–3: sem perfil → `billing_profile_required`; CPF inválido → 400; cliente criado no Asaas;
  PIX com QR e copia-e-cola, `invoiceUrl` do sandbox; plano segue Grátis com `pendingPayment`;
  pago → Equipe aplicado, histórico ligado à cobrança, assinatura `MONTHLY` ativa.
- Passos 4–5 (webhook local com o token do `.env`): evento repetido gravado uma vez; token errado → 401.
- Passo 6: boleto com linha digitável e PDF; trocar para Ilimitado/cartão cancela a cobrança e a
  assinatura do boleto no Asaas.
- Passo 7: cartão de teste aprovado → Ilimitado; assinatura antiga cancelada; uma só ativa.
- Passos 9–10 (**R-03 confirmado**): `PUT subscriptions` troca ciclo e valor (Ilimitado mensal →
  Equipe anual) e o cancelamento restaura; Grátis define `endDate` = fim da vigência e o
  cancelamento limpa.
- Meio das renovações → `BOLETO` no Asaas. Lista de cobranças correta.
- Passo 16: log padrão do `HttpClient` gravava `customers?cpfCnpj=…` → corrigido (`RemoveAllLoggers`
  + `AsaasHttpClientLogger` sem query string, teste `AsaasHttpClientLoggingTests`); depois da
  correção, 0 ocorrências de CPF, `cpfCnpj`, chave ou token. Backend 853/853.
- Passo 17: chave `$aact_prod_` com `Sandbox` → a API não sobe; mensagem sem a chave.
- Observação: na 1ª execução, logo após criar a conta sandbox, a cobrança PIX foi gerada como
  `BOLETO` pelo Asaas (chave Pix ainda não ativa); na repetição saiu PIX. Em produção, conferir a
  chave Pix ativa antes de abrir as vendas.

**Não testável localmente**: webhook real (T047, após o deploy), bloqueio por renovação vencida
(o sandbox não força vencimento; validado com o simulado) e R-04 (renovação automática no cartão —
conferir no painel em 2027-01-03).
