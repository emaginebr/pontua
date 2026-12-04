# Data Model: Emails transacionais, validação de email e assistente de cadastro

**Feature**: `007-emails-cadastro-assistente` · Convenções: Princípio V (snake_case, bigint
identity, `timestamp without time zone` em UTC, `ClientSetNull`, enums como `integer`).

Uma migration: `AddEmailsAndOnboarding`.

## `users` *(alterada)*

| Coluna | Tipo | Regra |
|---|---|---|
| `email_verified_at` | timestamp null | preenchida ao validar código, usar link de redefinição, aceitar convite com o mesmo email ou criar conta Google |
| `email_verification_required` | boolean default false | `true` só para cadastro email/senha desta feature sem convite correspondente; contas existentes ficam `false` |
| `session_version` | integer default 1 | incrementa em redefinição/troca de senha; claim `sv` do JWT |
| `onboarding_completed_at` | timestamp null | null = assistente em andamento; **migration preenche `now()` para todos os usuários existentes** |
| `onboarding_company_id` | bigint null FK `companies` | empresa criada no passo 3 (retomada dos passos 4–6) |
| `welcome_email_sent_at` | timestamp null | garante o email de confirmação de conta uma única vez |

Derivado (não persistido): `onboarding.step` = `verify` se exige e não validou; `company` se não há
`onboarding_company_id`; `plan` se a empresa existe e o passo de plano não foi concluído; `payment`
se há cobrança de contratação pendente iniciada no assistente; `done` se `onboarding_completed_at`.
(O passo `plan`/`payment` é concluído pelo `POST onboarding/complete` ou pela escolha do Grátis.)

## `email_verifications` *(nova)*

| Coluna | Tipo | Regra |
|---|---|---|
| `email_verification_id` | bigint PK | |
| `user_id` | bigint FK `users` | |
| `email` | varchar(254) | email para o qual o código foi enviado |
| `code_hash` | varchar(64) | HMAC-SHA256 hex do código; nunca o código |
| `expires_at` | timestamp | `created_at + 15 min` |
| `attempts` | integer default 0 | ≥ 5 → invalida |
| `consumed_at` | timestamp null | uso único |
| `superseded_at` | timestamp null | preenchida quando um novo código é gerado |
| `created_at` | timestamp | base para "reenvio ≥ 60 s" e "≤ 5 por hora" |

Índice `ix_email_verifications_user_created (user_id, created_at desc)`. Ativo = não consumido, não
substituído, não expirado, `attempts < 5`.

## `password_resets` *(nova)*

| Coluna | Tipo | Regra |
|---|---|---|
| `password_reset_id` | bigint PK | |
| `user_id` | bigint FK `users` | |
| `token_hash` | varchar(64) unique | SHA-256 hex do token de 32 bytes |
| `expires_at` | timestamp | `created_at + 1 h` |
| `used_at` | timestamp null | uso único |
| `superseded_at` | timestamp null | novo pedido invalida os anteriores |
| `created_at` | timestamp | base para "≤ 5 por email/hora" |

## `invitations` *(alterada)*

| Coluna | Tipo | Regra |
|---|---|---|
| `invitee_email` | varchar(254) null | normalizado em minúsculas; opcional |
| `email_sent_at` | timestamp null | último envio; reenvio ≥ 60 s |

## `email_messages` *(nova — outbox + registro)*

| Coluna | Tipo | Regra |
|---|---|---|
| `email_message_id` | bigint PK | |
| `type` | integer | `EmailType` (abaixo) |
| `to_email` | varchar(254) | |
| `to_name` | varchar(120) null | |
| `payload` | jsonb null | parâmetros do template (nomes, plano, datas, valores, link de convite); **null** para tipos com segredo (código, redefinição) |
| `status` | integer | `Pending 1`, `Sending 2`, `Sent 3`, `Failed 4` |
| `attempts` | integer default 0 | máx. 5 |
| `next_attempt_at` | timestamp | agendamento do dispatcher |
| `provider_message_id` | varchar(100) null | header `X-Message-Id` da MailerSend |
| `last_error` | varchar(300) null | código/categoria do erro, **sem** dados pessoais |
| `company_id` | bigint null | rastreio |
| `user_id` | bigint null | rastreio |
| `dedupe_key` | varchar(100) null unique | ex.: `account-created:{userId}`, `plan:{planChangeId}` — evita duplicados |
| `created_at` / `sent_at` | timestamp / timestamp null | |

Índice parcial `ix_email_messages_pending (next_attempt_at) where status = 1`.

`EmailType`: `VerificationCode 1`, `PasswordReset 2`, `PasswordResetGoogle 3`, `PasswordChanged 4`,
`AccountCreated 5`, `Invitation 6`, `PlanUpgraded 7`, `PlanDowngradeScheduled 8`,
`PlanDowngradeCanceled 9`.

## Transições

- **Verificação**: `register` (email/senha, sem convite) → `email_verification_required=true`, código
  #1 → `verify` correto → `email_verified_at=now`, código consumido, `account-created` no outbox,
  novo JWT sem restrição. Errado → `attempts++` (5 → invalida). Reenvio → anterior `superseded_at`.
  Troca de email (antes de validar) → `users.email` atualizado (unicidade), novo código.
- **Redefinição**: `forgot` → anteriores `superseded_at`, token novo, email inline → `reset` válido →
  senha nova, `used_at`, `session_version++`, `email_verified_at` (se null), `password-changed` no
  outbox.
- **Outbox**: `Pending` → (dispatcher) `Sending` → `Sent` | erro transitório → `Pending` com
  `next_attempt_at` + backoff | 5 tentativas ou erro permanente → `Failed`. `Sending` há > 5 min
  volta a `Pending` (réplica caiu no meio).
- **Onboarding**: cadastro desta feature → `onboarding_completed_at=null` → `POST /api/companies`
  (com onboarding pendente) grava `onboarding_company_id` → plano Grátis ou contratação iniciada →
  `onboarding/complete` → `onboarding_completed_at=now`. "Tenho um convite" → `onboarding/complete`.
