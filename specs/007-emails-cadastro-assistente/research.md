# Research: Emails transacionais, validação de email e assistente de cadastro

**Feature**: `007-emails-cadastro-assistente` · **Date**: 2026-12-04

Estado atual levantado no código (resumo): não há envio de email, nenhum `BackgroundService`, nenhum
rate limiter, `users` não tem email validado, convites são links sem email do convidado, todo
histórico de plano passa por `SubscriptionService.RecordAsync` e há `IUnitOfWork.AfterCommit`.
O cadastro (`POST /api/auth/register`) já devolve o token e loga direto.

## R-01 — Integração com MailerSend

- **Decision**: seguir a skill `dotnet-mailersend`: `MailerSendSettings` (seção `MailerSend`),
  `IMailerSendAppService`/`MailerSendAppService` com `IHttpClientFactory`, DTOs snake_case, só o
  endpoint `POST /v1/email` com **HTML + texto renderizados pelo Pontua** (sem templates hospedados
  na MailerSend). HttpClient com `.RemoveAllLoggers()` + logger próprio (método, path, status,
  duração), como o do Asaas — sem corpo, destinatário ou token em log.
- **Rationale**: templates no repositório (pedido explícito: "pasta no backend com todos os
  templates"), versionados e revisáveis em PR; troca de provedor sem migrar templates.
- **Alternatives**: templates hospedados na MailerSend (`template_id` + personalization) — rejeitado:
  conteúdo fora do Git; SMTP — rejeitado: a skill e a API REST dão status/erros melhores.

## R-02 — Provedor configurável (envio real × registro)

- **Decision**: `Email__Provider` = `mailersend` | `log` (padrão `log` em Development/testes;
  `mailersend` em Docker/Production). `LogEmailAppService` grava só tipo + destinatário mascarado +
  assunto em log e guarda a última mensagem em memória para testes; **no modo `log` o código de
  verificação é exibido no log de Development** (só Development) para permitir testar localmente.
  Em Production, `mailersend` é obrigatório e a API não sobe sem `MailerSend__ApiToken` e
  `MailerSend__FromEmail` (validação na subida, mensagens sem valores).
- **Rationale**: mesmo padrão de `Payment__Provider` (004/005); dev e CI sem credencial.
- **Alternatives**: sempre MailerSend com domínio de teste — rejeitado: exige token em todo dev.

## R-03 — Entrega confiável: outbox + `BackgroundService`

- **Decision**: tabela `email_messages` (outbox). Emails de evento (boas-vindas, convite, plano,
  senha alterada) são **inseridos na mesma transação** da ação (atômico com a regra de negócio) e
  enviados por um `EmailDispatcherService : BackgroundService` que a cada 10 s pega até 20
  pendentes com `FOR UPDATE SKIP LOCKED` (seguro com várias réplicas), envia e marca `sent`; em erro
  transitório (429/5xx/timeout) reagenda com backoff (1, 5, 15, 60 min; até 5 tentativas → `failed`);
  erro permanente (401/403/422) → `failed` direto, com log sem dados pessoais. O dispatcher também é
  acordado logo após o commit (`AfterCommit` sinaliza um `Channel`), para o email sair em segundos.
- **Emails com segredo (código e link de redefinição)**: **não** guardam o segredo no outbox. São
  enviados **inline depois do commit** (até 3 tentativas rápidas), e a linha em `email_messages`
  registra só tipo/destinatário/status. Se falhar, a API responde `503 email_unavailable` no
  reenvio do código (a tela orienta a tentar de novo); a recuperação de senha mantém a resposta
  genérica (anti-enumeração) e registra a falha.
- **Rationale**: FR-004 (falha não desfaz ação + nova tentativa) sem guardar segredo em texto puro.
- **Alternatives**: envio síncrono de tudo — rejeitado: falha do provedor quebraria convite/plano;
  fila externa (RabbitMQ etc.) — rejeitado: stack fixa, volume baixo; guardar payload do código
  criptografado com Data Protection — rejeitado: exige key ring persistente no k8s.

## R-04 — Templates na pasta do backend

- **Decision**: `backend/Pontua.Infra/EmailTemplates/` com um par por email
  (`<tipo>.html` + `<tipo>.txt`) mais `_layout.html`/`_layout.txt` (cabeçalho, rodapé, cores da
  marca, CSS inline). Arquivos como **EmbeddedResource**; renderizador simples
  `{{chave}}` com **HTML-encode obrigatório** de todo valor (`{{{chave}}}` não existe). Assunto
  definido no próprio template (`<!-- subject: ... -->`). Testes garantem que todo tipo tem os dois
  arquivos e que nenhum placeholder fica sem valor.
- **Tipos**: `email-verification-code`, `password-reset`, `password-changed`, `account-created`,
  `invitation`, `plan-upgraded`, `plan-downgrade-scheduled`, `plan-downgrade-canceled`,
  `password-reset-google` (conta só Google pedindo recuperação).
- **Rationale**: pedido explícito; sem dependência nova (nada de Razor/Scriban).
- **Alternatives**: RazorLight/Scriban — rejeitado: dependência nova, sem ganho para ~9 templates.

## R-05 — Validação de email e bloqueio de acesso

- **Decision**:
  - `users.email_verified_at` (null = não validado) e `users.email_verification_required`
    (bool, default `false`; `true` só em cadastro por email/senha **desta feature** sem convite
    correspondente). Contas antigas ficam `false` → não são obrigadas (clarificação Q1).
  - Código: 6 dígitos (`RandomNumberGenerator`), guardado como **HMAC-SHA256** com chave derivada
    do `Jwt__Secret` (só comparação, tempo constante), válido 15 min, 5 tentativas, reenvio ≥ 60 s,
    ≤ 5 por hora por conta (contado em `email_verifications`).
  - Bloqueio: o JWT ganha a claim `email_verified` (`true|false`) quando a verificação é exigida;
    um filtro global (`EmailVerificationFilter`) devolve `403 email_not_verified` para qualquer rota
    exceto `api/auth/*` (me, verificação, reenvio, troca de email). Ao validar, a API devolve **novo
    token** sem a restrição.
- **Rationale**: sem consulta ao banco por requisição; FR-010; contas antigas intactas.
- **Alternatives**: checar o banco a cada request — rejeitado: custo; só esconder no frontend —
  rejeitado: segurança.

## R-06 — Recuperação de senha e encerramento de sessões

- **Decision**: `POST /api/auth/password/forgot` (anônimo, resposta sempre `202`) e
  `POST /api/auth/password/reset` (anônimo, token + nova senha). Token = 32 bytes aleatórios
  base64url, guardado como SHA-256, uso único, 1 h, pedido novo invalida anteriores, ≤ 5 pedidos por
  email/hora. Link: `{App__FrontendBaseUrl}/redefinir-senha#token=…` — o token vai no **fragmento**
  (`#`), que o navegador não envia ao servidor, então não aparece em logs de nginx/ingress; a página
  lê o fragmento, limpa a URL com `history.replaceState` e envia o token no corpo do POST.
  - "Encerrar sessões": `users.session_version` (int); claim `sv` no JWT; validação do JwtBearer
    (`OnTokenValidated`) compara com o valor atual usando cache em memória de 60 s por usuário
    (invalidado na troca). Reset e troca de senha incrementam a versão.
  - Conta só Google: recebe email `password-reset-google` orientando a entrar com Google (mesma
    resposta genérica na API).
  - Usar o link marca `email_verified_at` (FR-020).
- **Rationale**: padrão de mercado; anti-enumeração; tokens irrecuperáveis do banco.
- **Alternatives**: código numérico também para reset — rejeitado: link é mais simples no email;
  lista de tokens revogados — rejeitado: `session_version` é mais simples.

## R-07 — Limites contra abuso

- **Decision**: duas camadas, sem pacote novo:
  1. Regras de domínio por conta/email contadas no banco (FR-009, FR-018) → `429` com
     `retryAfterSeconds`.
  2. `Microsoft.AspNetCore.RateLimiting` (nativo do .NET 8) com política `auth-anon` por IP
     (janela fixa: 10 req/min) em `register`, `login`, `password/forgot`, `password/reset`, e
     `auth-verify` (20 req/10 min por usuário) nos endpoints de código. IP real via
     `X-Forwarded-For` já tratado pelo ingress (`ForwardedHeaders`).
- **Rationale**: protege contra força bruta do código de 6 dígitos e spam de envio.

## R-08 — Assistente de cadastro (frontend) e estado retomável

- **Decision**: rotas `/cadastro` (1 Dados), `/cadastro/verificar` (2), `/cadastro/empresa` (3),
  `/cadastro/plano` (4), `/cadastro/pagamento` (5), `/cadastro/concluir` (6), com componente
  `SignupStepper` (lista ordenada com `aria-current="step"`). O passo atual é derivado do servidor:
  `GET /api/auth/me` passa a devolver `emailVerified`, `emailVerificationRequired` e
  `onboarding` (`{ pending: bool, companyId?: number, step: "verify"|"company"|"plan"|"payment"|"done" }`).
  Persistido em `users.onboarding_completed_at` (null = assistente em andamento para contas novas
  desta feature; migration preenche `now()` para contas existentes) e `users.onboarding_company_id`.
  - Passo 4 reaproveita o catálogo de planos (`PlanCard`) e a intenção da landing (006).
  - Passo 5 reaproveita o fluxo de contratação do `PlanChangeModal` (perfil de cobrança, PIX/boleto/
    cartão, "Pagar depois") renderizado como etapa de página (o modal em modo boas-vindas da 006 é
    substituído no fluxo de cadastro; continua existindo para a página do plano).
  - Passo 6 chama `POST /api/auth/onboarding/complete` e leva ao app.
  - `resolvePostLoginPath`: conta com `onboarding.pending` → passo pendente; `/contratar` (006)
    continua para quem já tem conta (US3 da 006).
  - "Tenho um convite" no passo 3: aceita link completo ou token; extrai o token e navega para
    `/convite/:token` (fluxo atual), encerrando o assistente (`onboarding/complete`).
- **Rationale**: retomável entre dispositivos; reutiliza 004/005/006 sem regra de cobrança nova.
- **Alternatives**: estado só no navegador — rejeitado: não retoma em outro dispositivo/login.

## R-09 — Convite com email

- **Decision**: `invitations.invitee_email` (varchar 254, null) e `invitations.email_sent_at`;
  `InvitationInsertInfo.inviteeEmail?`; `POST …/invitations/{id}/send-email` para reenviar (≤ 1 por
  minuto por convite). Email com nome de quem convidou, empresa, cargo, equipe (se houver) e link.
  Convite com email continua respeitando `maxUses` (default 1). No aceite/cadastro: se o email da
  conta == `invitee_email`, marca `email_verified_at` e não exige código; se diferente, a conta nova
  exige verificação antes de concluir o aceite (`403 email_not_verified` no accept).
  - Cadastro vindo do convite: `RegisterInfo.invitationToken?`; com token válido não cria
    onboarding pendente (sem passos de empresa/plano).
- **Rationale**: FR-025–FR-027 e clarificação Q2 (opcional).

## R-10 — Emails de mudança de plano

- **Decision**: gerar no `RecordAsync` (ponto único do histórico) só para ações do responsável:
  `Upgrade` e `PeriodChange` quando aplicados (`plan-upgraded`, inclui troca de periodicidade com
  valor), `DowngradeScheduled` (`plan-downgrade-scheduled` com `effectiveAt`) e `DowngradeCanceled`
  (`plan-downgrade-canceled`). Não geram email: `Initial`, `Renewal`, `DowngradeApplied`, `Blocked`,
  `Unblocked` (FR-024). Destinatário: responsável (owner) atual da empresa. O email entra no outbox
  na mesma transação. Downgrade imediato para Grátis com empresa bloqueada (005) conta como ação do
  responsável → `plan-downgrade-scheduled` com "vale a partir de agora".
- **Rationale**: um único ponto evita esquecer caminhos (webhook, reconciliação, cartão síncrono).

## R-11 — Segredos e configuração

- **Decision**: `.env`: `PONTUA_MAILERSEND_API_TOKEN` (secret), `EMAIL_PROVIDER`,
  `MAILERSEND_FROM_EMAIL`, `MAILERSEND_FROM_NAME`. Compose mapeia para `Email__Provider`,
  `MailerSend__ApiToken`, `MailerSend__FromEmail`, `MailerSend__FromName`. Produção: GitHub secret
  `PONTUA_MAILERSEND_API_TOKEN` (environment `production`) incluído nos passos "Validar secrets" e
  "Secrets do cluster" do `deploy-prod.yml`; `Email__Provider`, `MailerSend__FromEmail`,
  `MailerSend__FromName` no ConfigMap (não são segredos). Proteção de padrões de credencial da
  MailerSend (`mlsn.`) no check de manifestos.
- **Rationale**: mesmo padrão da 005 (pedido explícito).
