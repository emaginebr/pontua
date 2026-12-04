# Quickstart: Cadastro já contratando um plano pago

**Feature**: `006-cadastro-plano-pago`

## Testes automatizados

```bash
cd backend && PONTUA_TEST_DB="Host=localhost;Port=5432;Database=pontua_test;Username=pontua;Password=pontua" \
  dotnet test Pontua.Tests/Pontua.Tests.csproj      # pendingPayment no resumo (responsável x membro)
cd frontend && npm run lint && npm run test && npm run build && npm run check:pwa
```

## Roteiro na homologação (Asaas Sandbox, `PAYMENT_PROVIDER=asaas`)

1. Landing (aba anônima) → toggle **Anual** → botão do **Empresa** → URL
   `/cadastro?plano=business&periodo=anual`; cartão "Plano escolhido: Empresa · Anual" com o preço
   da landing.
2. "Trocar plano" volta para `/#planos`; escolher **Equipe mensal** → cadastro mostra Equipe mensal.
3. Cadastrar conta nova → cai em `/empresas/nova` (não em `/bem-vindo`) com o plano indicado.
4. Criar a empresa → modal de contratação do Equipe mensal já aberto em modo boas-vindas.
5. Informar dados de cobrança, escolher **PIX** → QR; confirmar no painel sandbox ("Receber em
   dinheiro") → modal mostra confirmação; "Começar a usar" → Home com a empresa no Equipe.
6. Novo cadastro com Ilimitado → no modal, **"Pagar depois"** → Home no Grátis com aviso
   "Continue a contratação do plano Ilimitado"; o aviso reabre o modal; "Dispensar" some com ele.
7. Novo cadastro com Empresa → **boleto** → seguir para o app → aviso "Pagamento do plano Empresa
   pendente" → abre as instruções do boleto; pagar no painel → na próxima abertura, plano Empresa e
   aviso some.
8. Cartão recusado no modal → mensagem e nova tentativa/outro meio; "Pagar depois" funciona.
9. Conta existente (responsável por 1 empresa no Grátis), deslogada → plano Equipe na landing →
   "Já tenho conta" → entrar → modal de contratação do Equipe para a empresa.
10. Conta responsável por 2 empresas → `/contratar` lista as duas; escolher uma → modal.
11. Empresa já no Ilimitado e intenção de Equipe → página do plano sem modal; intenção removida.
12. Com intenção gravada, abrir um link de convite → aceitar → nenhum aviso de contratação.
13. Cadastro com o plano **Grátis** da landing → fluxo atual (`/bem-vindo` ou `/empresas/nova`),
    sem pagamento.
14. URL adulterada `/cadastro?plano=xyz` → cadastro normal, sem erro.
15. Membro (não responsável) da empresa com pagamento pendente não vê o aviso; `GET /api/companies`
    devolve `pendingPayment: null` para ele.
16. Acessibilidade: teclado e leitor de tela no cartão "Plano escolhido", na lista de `/contratar` e
    no `PlanIntentNotice` (anúncio, foco, alvos de 44 px).

## Resultado na homologação — 2026-12-03 (Asaas Sandbox)

Homologação reconstruída (`docker compose up -d --build api frontend`). Roteiro de API automatizado
(script local, sem expor chave/CPF):

- Criar empresa → `plan.pendingPayment: null`; `GET /api/companies` segue sem `plan` ✅
- Contratar Empresa anual por boleto → `202 pending`; responsável vê
  `pendingPayment {business, yearly, pending}`; plano segue Grátis ✅
- Membro (convite aceito) recebe `pendingPayment: null` (passo 15) ✅
- `receiveInCash` no sandbox → reconciliação aplica Empresa e `pendingPayment` volta a `null` (passo 7) ✅
- Frontend: `/`, `/cadastro?plano=business&periodo=anual`, `/contratar`, `/empresas/nova` servidos (200) ✅

Frontend coberto por testes automatizados (433 testes, vitest-axe) para os passos 1–6, 8–14.
**Pendente (manual, no navegador)**: percorrer 1–14 clicando de ponta a ponta e o passo 16 com
leitor de tela (NVDA/TalkBack).
