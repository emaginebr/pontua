# Quickstart: Emails, validação de email e assistente de cadastro

**Feature**: `007-emails-cadastro-assistente`

## Configuração local

`.env` (não versionado):

```dotenv
PONTUA_MAILERSEND_API_TOKEN='mlsn....'   # secret; aspas simples por segurança na interpolação
EMAIL_PROVIDER=mailersend                 # ou log (sem envio real)
MAILERSEND_FROM_EMAIL=noreply@<domínio verificado>
MAILERSEND_FROM_NAME=Pontua
```

Produção: GitHub secret `PONTUA_MAILERSEND_API_TOKEN` (environment `production`);
`Email__Provider=mailersend`, `MailerSend__FromEmail`, `MailerSend__FromName` no ConfigMap.

## Testes automatizados

```bash
cd backend && PONTUA_TEST_DB="Host=localhost;Port=5432;Database=pontua_test;Username=pontua;Password=pontua" \
  dotnet test Pontua.Tests/Pontua.Tests.csproj
cd frontend && npm run lint && npm run test && npm run build && npm run check:pwa
```

## Roteiro na homologação (`EMAIL_PROVIDER=mailersend`, Asaas Sandbox)

1. Aba anônima → `/cadastro` → stepper com 6 passos; senha ≠ confirmação → erro no campo.
2. Dados válidos → passo 2 mostra o email mascarado; email com código de 6 dígitos chega em ≤ 1 min.
3. Código errado → "restam N tentativas"; 5 erros → código bloqueado, pedir outro.
4. "Reenviar código" bloqueado por 60 s; após reenviar, o código antigo não vale.
5. "Alterar email" → novo endereço recebe o código.
6. Código certo → email "Conta criada" chega (uma vez) → passo 3.
7. Fechar a aba; entrar de novo → volta ao passo pendente. Antes de validar, `GET /api/companies`
   com o token → `403 email_not_verified`.
8. Passo 3 → criar empresa → passo 4 → Grátis → passo 5 pulado → concluir → app.
9. Novo cadastro vindo da landing com Empresa anual → passo 4 pré-selecionado → PIX → confirmar no
   painel sandbox → concluir mostra "confirmado"; email "Plano Empresa ativado" chega.
10. Novo cadastro → passo 3 → "Tenho um convite" com link válido → fluxo de aceite do convite.
11. `/entrar` → "Esqueci minha senha" → email existente e inexistente mostram a mesma mensagem;
    o existente recebe o link; redefinir → email "Senha alterada"; sessão antiga em outro navegador
    cai para a entrada; link reutilizado → "link não é mais válido".
12. Conta só Google → "Esqueci minha senha" → email orientando a entrar com Google.
13. Convite com email → convidado recebe email com quem convidou e a empresa; "Reenviar email";
    cadastro pelo link com o mesmo email → entra sem código; com outro email → pede código.
14. Responsável agenda downgrade → email com a data; cancela → email "plano mantido"; bloqueio por
    inadimplência não gera email de plano.
15. Conta criada antes da 007 → entra normalmente, sem validação nem assistente.
16. Logs da API: nenhum código, token, link de redefinição, CPF/CNPJ ou token da MailerSend.
17. Acessibilidade: teclado e leitor de tela no stepper, no campo de código (anúncio de erro e de
    reenvio) e nas telas de senha.

## Resultado parcial na homologação — 2026-12-04 (`EMAIL_PROVIDER=log`, sem MailerSend)

Homologação reconstruída; migration `AddEmailsAndOnboarding` aplicada. Roteiro de API:
confirmação de senha diferente → 400 ✅; cadastro → 201 com `emailVerificationRequired` e
`onboarding.step=verify` ✅; sem validar, `GET /api/companies` → 403 e `/auth/me` liberado ✅;
reenvio < 60 s → 429 com `retryAfterSeconds` ✅; código errado → 400 com `attemptsLeft` ✅;
`password/forgot` → 202 para email existente e inexistente ✅; reset com token inválido → 400 ✅.
Logs da API sem código, link de redefinição, token ou email completo ✅.

**Pendente**: passos 1–17 com envio real (precisa de `PONTUA_MAILERSEND_API_TOKEN` e domínio
verificado), conferência dos emails no Gmail/Outlook e leitor de tela.

## Envio real pela MailerSend na homologação — 2026-12-04 (`EMAIL_PROVIDER=mailersend`)

Remetente `noreply@pontua.site` ("Equipe Pontua"); destinatário de teste numa caixa Google Workspace
(endereços com `+`). Secret `PONTUA_MAILERSEND_API_TOKEN` criado no environment `production`.

- Cadastro → "Confirme seu email no Pontua" chegou em segundos; código do email validado → 200 e
  `onboarding.step=company` ✅; "Boas-vindas ao Pontua" chegou uma vez ✅ (passos 2 e 6).
- Empresa criada → convite com `inviteeEmail` → "Teste 007 convidou você para Padaria Teste 007 no
  Pontua", com empresa, cargo, quem convidou, validade e link ✅ (passo 13, parte do email).
- `password/forgot` → "Redefina sua senha do Pontua" com o link `#token=` ✅; reset → 204; token
  antigo → 401; link reutilizado → 400 `password_reset_invalid` ✅; "Sua senha do Pontua foi
  alterada" chegou ✅ (passo 11).
- Upgrade para Empresa mensal por boleto, confirmado no sandbox Asaas → "Padaria Teste 007 agora
  está no plano Empresa mensal" ✅; downgrade agendado → "Mudança para o plano Grátis confirmada" ✅;
  cancelado → "Mudança de plano cancelada: … continua no plano Empresa mensal" ✅ (passo 14).
- Todos na caixa de entrada (aba Atualizações), nenhum no spam.
- Logs da API (15 min): nenhuma ocorrência do código, do token de redefinição, do token do convite,
  do token MailerSend, do CPF ou do email completo ✅ (passo 16).

**Ainda pendente**: passagem pelas telas (passos 1, 3–5, 7–10, 12, 15), conferência visual no
Outlook e leitor de tela (passo 17).
