# API Contract: Emails, validação de email e assistente de cadastro

**Feature**: `007-emails-cadastro-assistente` · JSON camelCase · erros no formato atual
(`{ "codigo": "...", "mensagem": "..." }`, `DomainError`).

## Autenticação *(alterado)*

### `POST /api/auth/register` (anônimo, rate limit `auth-anon`)

```json
{ "name": "Ana", "email": "ana@ex.com", "password": "********", "passwordConfirmation": "********",
  "invitationToken": "opcional" }
```

- `passwordConfirmation` obrigatório e igual a `password` → senão `400` (validação, campo
  `passwordConfirmation`).
- Sem `invitationToken` (ou token de convite sem `inviteeEmail` igual ao email): conta com
  `emailVerificationRequired=true`, `onboarding` pendente, código enviado. Envio falhou → a conta é
  criada mesmo assim; `user.verificationEmailSent=false` (a tela oferece reenviar).
- Com `invitationToken` válido cujo `inviteeEmail` == email: `emailVerified=true`, sem onboarding.
- Com `invitationToken` válido sem email ou com outro email: sem onboarding de empresa, mas exige
  verificação por código.
- `201` → `AuthResult` (token já com a claim de restrição quando aplicável).

### `AuthResult.user` / `GET /api/auth/me` → `UserInfo` ganha

```json
{ "emailVerified": false, "emailVerificationRequired": true,
  "onboarding": { "pending": true, "step": "verify", "companyId": null } }
```

`step`: `verify` | `company` | `plan` | `payment` | `done`. Para contas antigas:
`emailVerificationRequired=false`, `onboarding.pending=false`, `step="done"`.

### Verificação por código (autenticado; permitido mesmo com email não validado)

| Método | Rota | Corpo | Respostas |
|---|---|---|---|
| POST | `/api/auth/email-verification/send` | — | `202 { "resendAvailableInSeconds": 60, "sentTo": "a***@ex.com" }` · `429 verification_resend_too_soon { retryAfterSeconds }` · `429 verification_hourly_limit { retryAfterSeconds }` · `503 email_unavailable` · `409 email_already_verified` |
| POST | `/api/auth/email-verification/confirm` | `{ "code": "123456" }` | `200 AuthResult` (novo token sem restrição) · `400 verification_code_invalid { attemptsLeft }` · `400 verification_code_expired` · `400 verification_code_locked` (5 erros) |
| PUT | `/api/auth/email-verification/email` | `{ "email": "novo@ex.com" }` | `202` como `send` (novo código ao novo email) · `409 email_in_use` · `409 email_already_verified` |

### Recuperação de senha (anônimo, rate limit `auth-anon`)

| Método | Rota | Corpo | Respostas |
|---|---|---|---|
| POST | `/api/auth/password/forgot` | `{ "email": "ana@ex.com" }` | sempre `202` (exista ou não a conta; limite por email excedido também `202`, sem envio) |
| POST | `/api/auth/password/reset` | `{ "token": "…", "password": "…", "passwordConfirmation": "…" }` | `204` · `400 password_reset_invalid` (expirado, usado, substituído ou inexistente — mesma resposta) · `400` validação |

### Onboarding (autenticado)

| Método | Rota | Corpo | Respostas |
|---|---|---|---|
| POST | `/api/auth/onboarding/complete` | — | `204` (idempotente) |

### Bloqueio por email não validado

Com a claim `email_verified=false`, qualquer rota fora de `api/auth/*` → `403 email_not_verified`
("Valide seu email para continuar."). Tokens de contas sem exigência não têm a claim.

### Sessões

JWT ganha `sv` (`users.session_version`). Token com `sv` diferente do atual → `401` (o frontend já
descarta o token e volta à entrada). `PUT /api/auth/me/password` também incrementa a versão e
devolve `200 AuthResult` com token novo (antes `204`) para a sessão atual continuar.

## Empresa *(alterado)*

`POST /api/companies`: se o usuário tem onboarding pendente sem empresa, grava
`onboarding_company_id`. Contrato da resposta inalterado.

## Convites *(alterado)*

- `POST /api/companies/{companyId}/invitations` aceita `"inviteeEmail": "bia@ex.com"` (opcional,
  email válido ≤ 254). Com email: outbox `invitation`. Resposta `InvitationInfo` ganha
  `inviteeEmail` e `emailSentAt`.
- `POST /api/companies/{companyId}/invitations/{invitationId}/send-email` → `202` · `409
  invitation_without_email` · `409 invitation_not_active` (revogado/expirado/esgotado) · `429
  invitation_email_too_soon { retryAfterSeconds }`. O `202` devolve o `InvitationInfo` atualizado
  (`emailSentAt`).
- `POST /api/invitations/{token}/accept`: conta com email não validado e diferente do
  `inviteeEmail` → `403 email_not_verified`; email igual ao `inviteeEmail` → marca validado.
  Resposta `200` continua com os campos de `CompanySummary` e ganha o campo opcional `auth`
  (`AuthResult`: `token`, `expiresAt`, `isNewUser`, `user`) **somente** quando o aceite marcou o
  email como validado — token novo sem a restrição de email (o app troca o token da sessão). Nos
  demais casos `auth` é omitido:
  ```json
  { "companyId": 3, "name": "Padaria Sol", "isOwner": false, "managesTeams": false,
    "memberId": 100, "positionName": "Atendente",
    "auth": { "token": "eyJ…", "expiresAt": "2027-03-04T15:00:00Z", "isNewUser": false,
              "user": { "emailVerified": true, "…": "…" } } }
  ```
- `GET /api/invitations/{token}` (público) ganha `inviteeEmailHint` (`b***@ex.com`) para a tela
  sugerir o email certo; sem o email completo.

## Plano *(efeito colateral, contrato inalterado)*

Upgrade/troca de periodicidade aplicados, downgrade agendado e downgrade cancelado geram email ao
responsável (outbox). Nenhuma resposta muda.

## Configuração

| Variável | Onde | Descrição |
|---|---|---|
| `Email__Provider` | env/ConfigMap | `mailersend` \| `log` (padrão `log` em Development; obrigatório `mailersend` em Production) |
| `MailerSend__ApiToken` | secret (`PONTUA_MAILERSEND_API_TOKEN`) | token da API |
| `MailerSend__FromEmail` | env/ConfigMap | remetente de domínio verificado |
| `MailerSend__FromName` | env/ConfigMap | padrão `Pontua` |
| `MailerSend__ApiUrl` / `MailerSend__TimeoutSeconds` | opcional | padrão da skill |
