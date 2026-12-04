# Implementation Plan: Emails transacionais, validação de email e assistente de cadastro

**Branch**: `007-emails-cadastro-assistente` | **Date**: 2026-12-04 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `/specs/007-emails-cadastro-assistente/spec.md`

## Summary

Introduzir envio de email transacional pela MailerSend (skill `dotnet-mailersend`) com templates
HTML/texto versionados em `backend/Pontua.Infra/EmailTemplates/`, outbox no PostgreSQL e um
`BackgroundService` de envio com novas tentativas. Sobre isso: cadastro em assistente de 6 passos
(dados com confirmação de senha → código de 6 dígitos por email → empresa → plano → pagamento →
concluir), recuperação de senha por link, email de boas-vindas, email de convite com quem convidou e
a empresa, e emails de upgrade/downgrade. A validação é imposta no backend por uma claim no JWT e um
filtro global; sessões passam a ter versão para "encerrar sessões" na troca de senha.

## Technical Context

**Language/Version**: C# 12 / .NET 8 (backend); TypeScript 5 / React 18 (frontend)
**Primary Dependencies**: existentes — ASP.NET Core, EF Core 9 + Npgsql, FluentValidation, JwtBearer;
`Microsoft.AspNetCore.RateLimiting` e `BackgroundService` (nativos do .NET 8); MailerSend via
`HttpClient` (sem SDK). Frontend: React Router 6, i18next, Tailwind 4. **Nenhum pacote novo.**
**Storage**: PostgreSQL — `users` (+6 colunas), `invitations` (+2), novas `email_verifications`,
`password_resets`, `email_messages` (outbox); 1 migration.
**Testing**: xUnit (+ `PONTUA_TEST_DB`), fake `IEmailAppService` capturando mensagens; Vitest +
Testing Library + vitest-axe.
**Target Platform**: API no k8s (várias réplicas possíveis → outbox com `SKIP LOCKED`); PWA.
**Project Type**: web application (backend/ + frontend/)
**Performance Goals**: email de código/redefinição despachado em < 5 s após a ação (SC-002 ≤ 1 min
na caixa); emails de evento em ≤ 15 s; nenhuma consulta extra ao banco por requisição autenticada
além do cache de `session_version` (60 s).
**Constraints**: nenhum segredo (código, token de redefinição, token MailerSend, CPF/CNPJ) em log
ou no outbox; templates só pt-BR; precache do PWA ≤ 900 KiB (hoje 898,2 KiB → **o assistente e as
telas de senha precisam ficar em chunks fora do precache**, e o `RegisterPage` atual deixa de ser
pré-cacheado ou encolhe); WCAG 2.1 AA.
**Scale/Scope**: 9 tipos de email; 6 endpoints novos + 4 alterados; 9 telas/estados novos no
frontend (6 passos, esqueci/redefinir senha, campo de email no convite).

## Constitution Check

| Princípio | Situação |
|---|---|
| I. Skills | Backend: `dotnet-architecture` (entidades/repos/serviços), `dotnet-mailersend` (integração), `dotnet-fluent-validation` (DTOs), `dotnet-auth` (senha/JWT), `dotnet-env` (variáveis). Frontend: `react-architecture` (service/context `OnboardingContext` se necessário), `react-modal`, `react-pwa`. ✅ |
| II. Stack | Sem pacote novo; rate limiter e hosted service são nativos. ✅ |
| III. Case | Pastas existentes; `EmailTemplates/` é pasta de recursos no Infra. ✅ |
| IV. Convenções | DTOs com `[JsonPropertyName]` camelCase; MailerSend em snake_case só nos DTOs da integração (padrão da skill). ✅ |
| V. Banco | snake_case, PK `{entidade}_id`, timestamps sem fuso, enums `integer`, `ClientSetNull`; `payload` em `jsonb`. ✅ |
| VI. Segurança | Hash de senha mantido; códigos/tokens só como hash; anti-enumeração; rate limit. **Exceção**: novos endpoints anônimos além de cadastro/login (`password/forgot`, `password/reset`) — ver Complexity Tracking. Novas variáveis precisam entrar na tabela "Variáveis de Ambiente" da constituição (tarefa em `.specify/`). ⚠️ justificado |
| VII. Erros | `DomainException` → `DomainError` como hoje; controllers com `try/catch` → 500. ✅ |
| VIII. Agentes | `ux-designer` (stepper, 6 passos, telas de senha, campo de convite, **e o visual dos templates de email**) → `react-developer`; `dotnet-developer` (backend, templates HTML/texto a partir do layout do designer); `devops-engineer` (secret, ConfigMap, pipeline); contrato em `contracts/api.md` antes. ✅ |
| IX. Acessibilidade | Stepper com `aria-current`, código com `autocomplete="one-time-code"`, erros com `aria-describedby`/`aria-live`, contagem de reenvio anunciada sem spam; emails com HTML semântico, contraste e versão texto. ✅ |

**Pós-design**: mantém a exceção do Princípio VI (justificada); nenhuma outra violação.

## Project Structure

### Documentation (this feature)

```text
specs/007-emails-cadastro-assistente/
├── plan.md
├── research.md          # R-01..R-11
├── data-model.md
├── quickstart.md        # testes + roteiro 1–17
├── contracts/
│   ├── api.md
│   └── ui-routes.md
└── tasks.md             # /speckit.tasks
```

### Source Code (repository root)

```text
backend/
├── Pontua.DTO/
│   ├── Settings/MailerSendSettings.cs, EmailSettings.cs
│   ├── MailerSend/MailerSendDtos.cs
│   ├── Auth/ (RegisterInfo +passwordConfirmation/+invitationToken, UserInfo +emailVerified/+onboarding,
│   │          EmailVerificationConfirmInfo, EmailChangeInfo, PasswordForgotInfo, PasswordResetInfo, OnboardingInfo)
│   └── Invitations/ (InvitationInsertInfo +inviteeEmail, InvitationInfo +inviteeEmail/+emailSentAt)
├── Pontua.Domain/
│   ├── Models/ EmailVerification.cs, PasswordReset.cs, EmailMessage.cs; User.cs (+campos)
│   ├── Enums/ EmailType.cs, EmailStatus.cs
│   ├── Services/ EmailVerificationService.cs, PasswordResetService.cs, OnboardingService.cs,
│   │             EmailOutbox.cs (enfileira), AuthService/InvitationService/SubscriptionService (ganchos)
│   └── Validators/ (confirmação de senha, email do convite, código)
├── Pontua.Infra.Interfaces/ AppServices/IEmailAppService.cs, IMailerSendAppService.cs; Repository/…
├── Pontua.Infra/
│   ├── EmailTemplates/  _layout.html, _layout.txt, <tipo>.html, <tipo>.txt  (EmbeddedResource)
│   ├── AppServices/ MailerSendAppService.cs, LogEmailAppService.cs, EmailTemplateRenderer.cs,
│   │                MailerSendHttpClientLogger.cs
│   ├── Repository/ EmailVerificationRepository.cs, PasswordResetRepository.cs, EmailMessageRepository.cs
│   ├── Context/PontuaContext.cs (+Configure*) ; Migrations/…_AddEmailsAndOnboarding
│   └── Workers/EmailDispatcherService.cs (BackgroundService)
├── Pontua.API/ Controllers/AuthController.cs (+rotas), InvitationsController.cs (+send-email),
│               Filters/EmailVerificationFilter.cs ; appsettings*.json (seções Email/MailerSend)
├── Pontua.Application/Startup.cs (DI, rate limiter, JwtBearer OnTokenValidated, hosted service)
└── Pontua.Tests/ (Domain/, Infra/ templates, API/ filtro e rate limit)

frontend/src/
├── pages/signup/ SignupLayout.tsx (+SignupStepper), StepAccount.tsx, StepVerify.tsx, StepCompany.tsx,
│                 StepPlan.tsx, StepPayment.tsx, StepDone.tsx      # lazy, fora do precache
├── pages/ForgotPasswordPage.tsx, ResetPasswordPage.tsx           # lazy
├── pages/LoginPage.tsx (link), RegisterPage.tsx (vira passo 1 ou é substituída)
├── components/NewInvitationModal.tsx (+email), InvitationsPage (reenviar)
├── Services/authService.ts (+verify/send/changeEmail/forgot/reset/onboarding), authSession.ts
├── Contexts/AuthContext.tsx (+emailVerified/onboarding, troca de token após validar)
├── routes.tsx (guardas de verificação e onboarding)
├── types/auth.ts, types/invitation.ts
└── i18n/ cadastro.pt-BR.json (lazy)
docs/design/                        # ux-designer: §17 + screens/signup-wizard.html + emails/*.html
deploy/k8s/pontua/api-configmap.yaml, .github/workflows/deploy-prod.yml, docker-compose.yml,
.env.example                        # devops-engineer
```

**Structure Decision**: web application existente; backend concentra a maior parte (integração,
outbox, segurança); frontend troca o cadastro por um assistente e adiciona telas de senha.

## Complexity Tracking

| Violação | Por que é necessária | Alternativa mais simples rejeitada porque |
|---|---|---|
| Princípio VI: endpoints anônimos além de cadastro/login (`POST /api/auth/password/forgot`, `POST /api/auth/password/reset`) | Recuperar senha é, por definição, feito por quem não consegue entrar | Exigir autenticação torna a recuperação impossível; protegidos por rate limit, resposta genérica e token de uso único com hash |
| Primeiro `BackgroundService` do projeto (outbox) | FR-004 exige nova tentativa automática sem desfazer a ação | Envio síncrono quebraria convite/plano quando o provedor falha; fila externa viola a stack fixa |
