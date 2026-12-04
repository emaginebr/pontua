# Tasks: Emails transacionais, validação de email e assistente de cadastro

**Input**: Design documents from `/specs/007-emails-cadastro-assistente/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/api.md, contracts/ui-routes.md, quickstart.md

**Tests**: incluídos — a constituição exige testes de backend (xUnit) e frontend (Vitest + vitest-axe).

**Agentes** (Princípio VIII): 🎨 `ux-designer` · 🟣 `dotnet-developer` · ⚛️ `react-developer` ·
🚢 `devops-engineer` · 📄 sessão principal (specs/.specify/homologação).

## Format: `[ID] [P?] [Story] Description`

- **[P]**: pode rodar em paralelo (arquivos diferentes, sem dependência pendente)
- **[Story]**: US1 (assistente + validação), US2 (recuperar senha), US3 (emails de conta/plano), US4 (convite)

---

## Phase 1: Setup

- [X] T001 [P] 🚢 Configuração de email (R-11): `.env.example` (`PONTUA_MAILERSEND_API_TOKEN`, `EMAIL_PROVIDER`, `MAILERSEND_FROM_EMAIL`, `MAILERSEND_FROM_NAME`, com comentário do mapeamento), `docker-compose.yml` (serviço `api`: `Email__Provider: ${EMAIL_PROVIDER:-log}`, `MailerSend__ApiToken: ${PONTUA_MAILERSEND_API_TOKEN:-}`, `MailerSend__FromEmail`, `MailerSend__FromName`), `deploy/k8s/pontua/api-configmap.yaml` (`Email__Provider: "mailersend"`, `MailerSend__FromEmail`, `MailerSend__FromName`), `.github/workflows/deploy-prod.yml` (secret `PONTUA_MAILERSEND_API_TOKEN` nos passos "Validar secrets" e "Secrets do cluster" → `MailerSend__ApiToken`; padrão `mlsn.` na checagem de credenciais em `deploy/k8s/`), `deploy/k8s/README.md`
- [X] T002 [P] 📄 Atualizar `.specify/memory/constitution.md`: tabela "Variáveis de Ambiente" (`Email__Provider`, `MailerSend__ApiToken`, `MailerSend__FromEmail`, `MailerSend__FromName`) e Princípio VI (anônimos: cadastro, login, `password/forgot`, `password/reset`), com bump de versão PATCH/MINOR no rodapé
- [X] T003 [P] 🎨 `docs/design/components.md` §17 "Assistente de cadastro e emails — feature 007": `SignupStepper` (desktop e "Passo X de 6"), passos 1–6, campo de código (6 dígitos, reenviar com contagem, alterar email, erros/tentativas), "Tenho um convite", telas "Esqueci minha senha"/"Redefinir senha" (sucesso, link inválido), campo "Email do convidado" + "Reenviar email" nos convites; estados padrão/foco/carregando/erro e textos PT-BR finais (fonte do i18n), conforme `specs/007-emails-cadastro-assistente/contracts/ui-routes.md`
- [X] T004 🎨 `docs/design/screens/signup-wizard.html` (360 e 1280 px) com todos os passos e as telas de senha/convite, registrado em `docs/design/screens/index.html` e contraste em `docs/design/REVIEW.md` (depende de T003)
- [X] T005 [P] 🎨 Visual dos emails em `docs/design/emails/`: `_layout.html` (tabela, CSS inline, 600 px, logo/cores da marca, rodapé, modo escuro tolerante) e um exemplo por tipo (`email-verification-code`, `password-reset`, `password-reset-google`, `password-changed`, `account-created`, `invitation`, `plan-upgraded`, `plan-downgrade-scheduled`, `plan-downgrade-canceled`) com assunto, texto PT-BR final, placeholders `{{chave}}` e versão texto simples

---

## Phase 2: Foundational (bloqueia todas as histórias)

### Backend 🟣

- [X] T006 🟣 Integração MailerSend (R-01/R-02, skill `dotnet-mailersend`): `backend/Pontua.DTO/Settings/MailerSendSettings.cs` e `EmailSettings.cs` (`Provider`), `backend/Pontua.DTO/MailerSend/MailerSendDtos.cs`, `backend/Pontua.Infra.Interfaces/AppServices/IEmailAppService.cs` (envio de mensagem renderizada) e `IMailerSendAppService.cs`, `backend/Pontua.Infra/AppServices/MailerSendAppService.cs`, `LogEmailAppService.cs` (destinatário mascarado; código visível só em Development), `MailerSendHttpClientLogger.cs` (método, path, status, duração); DI em `backend/Pontua.Application/Startup.cs` com `.RemoveAllLoggers()`, validação na subida (Production exige `mailersend`, `ApiToken`, `FromEmail`; mensagens sem valores) e log do provedor; seções `Email`/`MailerSend` nos `backend/Pontua.API/appsettings*.json` (token vazio); testes em `backend/Pontua.Tests/Infra/MailerSendAppServiceTests.cs` (202 + `X-Message-Id`, 401/403/422 permanentes, 429/5xx transitórios, JSON snake_case, nada sensível em log)
- [X] T007 🟣 Templates (R-04): `backend/Pontua.Infra/EmailTemplates/` com `_layout.html`, `_layout.txt` e os 9 pares `<tipo>.html`/`<tipo>.txt` a partir de `docs/design/emails/` (T005), como `EmbeddedResource` em `backend/Pontua.Infra/Pontua.Infra.csproj`; `backend/Pontua.Infra/AppServices/EmailTemplateRenderer.cs` (`{{chave}}` com HTML-encode sempre, assunto em `<!-- subject: … -->`, erro se faltar valor); testes em `backend/Pontua.Tests/Infra/EmailTemplateRendererTests.cs` (todo `EmailType` tem html+txt+assunto, encode de `<script>`, nenhum `{{` restante) (depende de T005, T006)
- [X] T008 🟣 Modelo e migration (data-model.md): `backend/Pontua.Domain/Models/User.cs` (+`EmailVerifiedAt`, `EmailVerificationRequired`, `SessionVersion`, `OnboardingCompletedAt`, `OnboardingCompanyId`, `WelcomeEmailSentAt`), novos `EmailVerification.cs`, `PasswordReset.cs`, `EmailMessage.cs`, `Invitation.cs` (+`InviteeEmail`, `EmailSentAt`), enums `backend/Pontua.Domain/Enums/EmailType.cs`, `EmailStatus.cs`; `Configure*` em `backend/Pontua.Infra/Context/PontuaContext.cs`; repositórios + interfaces em `backend/Pontua.Infra/Repository/` e `backend/Pontua.Infra.Interfaces/Repository/`; migration `backend/Pontua.Infra/Migrations/*_AddEmailsAndOnboarding.cs` preenchendo `onboarding_completed_at = now()` para usuários existentes
- [X] T009 🟣 Outbox e envio (R-03): `backend/Pontua.Domain/Services/EmailOutbox.cs` (enfileira na transação atual com `dedupe_key`; sinaliza o dispatcher no `AfterCommit`), envio imediato para tipos com segredo (`SendNowAsync`, 3 tentativas, registra linha sem payload); `backend/Pontua.Infra/Workers/EmailDispatcherService.cs` (`BackgroundService`, 10 s + `Channel`, lote 20 com `FOR UPDATE SKIP LOCKED`, backoff 1/5/15/60 min, 5 tentativas, `Sending` > 5 min volta a `Pending`), registrado em `Startup.cs` (desligável em testes); testes em `backend/Pontua.Tests/Domain/EmailOutboxTests.cs` e `backend/Pontua.Tests/Infra/EmailDispatcherServiceTests.cs` (integração com `PONTUA_TEST_DB`: duas instâncias não enviam a mesma mensagem) (depende de T006–T008)
- [X] T010 🟣 Segurança transversal (R-05/R-06/R-07): claims `sv` e `email_verified` em `backend/Pontua.Domain/Services/TokenService.cs`; `OnTokenValidated` em `Startup.cs` comparando `sv` com cache de 60 s (invalidável); `backend/Pontua.API/Filters/EmailVerificationFilter.cs` (`403 email_not_verified` fora de `api/auth/*`); rate limiter nativo (`auth-anon` por IP 10/min, `auth-verify` por usuário 20/10 min) com `ForwardedHeaders`; testes em `backend/Pontua.Tests/API/EmailVerificationFilterTests.cs` e `SessionVersionTests.cs` (depende de T008)

### Frontend ⚛️

- [X] T011 ⚛️ Base de autenticação: `frontend/src/types/auth.ts` (`UserInfo.emailVerified`, `emailVerificationRequired`, `onboarding {pending, step, companyId}`), `frontend/src/Services/authService.ts` (`sendVerification`, `confirmVerification`, `changeVerificationEmail`, `forgotPassword`, `resetPassword`, `completeOnboarding`; `register` com `passwordConfirmation`/`invitationToken`; `updatePassword` recebendo `AuthResult`), `frontend/src/Contexts/AuthContext.tsx` (troca de token após validar, `refreshMe`), tratamento de `403 email_not_verified` e `429 retryAfterSeconds` em `frontend/src/Services/apiClient.ts`; testes em `frontend/src/Services/__tests__/authService.test.ts`
- [X] T012 ⚛️ Esqueleto do assistente: `frontend/src/pages/signup/SignupLayout.tsx` + `SignupStepper.tsx` (T003), rotas `/cadastro`, `/cadastro/verificar|empresa|plano|pagamento|concluir` lazy fora do precache em `frontend/src/routes.tsx`, guardas (email não validado → `/cadastro/verificar`; onboarding pendente → passo de `onboarding.step`), i18n lazy `frontend/src/i18n/cadastro.pt-BR.json` + loader; `vite.config.ts`/`scripts/check-pwa-build.mjs` garantem os chunks fora do precache; testes do stepper (axe, `aria-current`) em `frontend/src/pages/signup/__tests__/SignupStepper.test.tsx` (depende de T003, T011)

**Checkpoint**: email envia (modo log e MailerSend), templates renderizam, outbox entrega, JWT/filtro prontos, esqueleto do assistente navegável.

---

## Phase 3: User Story 1 - Criar conta em um assistente com validação de email (Priority: P1) 🎯 MVP

**Goal**: cadastro em 6 passos com código de 6 dígitos logo após os dados básicos, retomável.

**Independent Test**: aba anônima → dados + confirmação → código recebido → validar → empresa → Grátis → concluir → app; repetir com plano pago (PIX sandbox) e com saída no meio (quickstart 1–10, 15).

### Tests for User Story 1

- [X] T013 [P] [US1] 🟣 `backend/Pontua.Tests/Domain/EmailVerificationServiceTests.cs` e `AuthServiceRegisterTests.cs`: confirmação diferente → 400; cadastro cria conta com exigência + código enviado; código certo → `email_verified_at` e token novo; errado → `attemptsLeft`; 5 erros → bloqueado; expirado; reenvio < 60 s → 429; 6º na hora → 429; troca de email (em uso → 409); falha do provedor no cadastro → conta criada e `verificationEmailSent=false`; Google → validado e sem passo; contas antigas → sem exigência; `me` devolve `onboarding.step` correto em cada estado; `POST /api/companies` grava `onboarding_company_id`; `onboarding/complete` idempotente; código nunca em log
- [X] T014 [P] [US1] ⚛️ `frontend/src/pages/signup/__tests__/`: `StepAccount.test.tsx` (confirmação, email em uso com atalhos, Google), `StepVerify.test.tsx` (6 dígitos, colar código, erro com tentativas, contagem de reenvio anunciada, alterar email, 503), `StepCompany.test.tsx` ("Tenho um convite" com link/token válido e inválido), `StepPlan.test.tsx` (pré-seleção da intenção 006, Grátis pula pagamento), `StepPayment.test.tsx` (PIX/boleto/cartão/"Pagar depois"), `StepDone.test.tsx`, e guardas de retomada em `frontend/src/__tests__/routes.signup.test.tsx`; axe em todos

### Implementation for User Story 1

- [X] T015 [US1] 🟣 Backend do cadastro: `backend/Pontua.DTO/Auth/` (`RegisterInfo.PasswordConfirmation`, `UserInfo` com verificação/onboarding, `EmailVerificationConfirmInfo`, `EmailChangeInfo`, `OnboardingInfo`), validators em `backend/Pontua.Domain/Validators/`, `backend/Pontua.Domain/Services/EmailVerificationService.cs` (HMAC do código, regras FR-008/FR-009, envio via `SendNowAsync`), `OnboardingService.cs` (derivação do passo, `complete`), ajustes em `AuthService.cs` (register/Google/me) e `CompanyService.cs` (`onboarding_company_id`), rotas em `backend/Pontua.API/Controllers/AuthController.cs` (`email-verification/send|confirm|email`, `onboarding/complete`) com rate limit (depende de T006–T010)
- [X] T016 [US1] ⚛️ `frontend/src/pages/signup/StepAccount.tsx` (nome, email, senha, confirmação com `aria-describedby`, Google, links "Entrar"/"Esqueci minha senha" quando email em uso; preserva `?plano&periodo`), substituindo o formulário de `frontend/src/pages/RegisterPage.tsx` (a rota `/cadastro` passa a ser o passo 1) (depende de T012)
- [X] T017 [US1] ⚛️ `frontend/src/pages/signup/StepVerify.tsx`: campo único de 6 dígitos (`inputmode="numeric"`, `autocomplete="one-time-code"`), email mascarado, "Reenviar código" com contagem de 60 s e `retryAfterSeconds`, "Alterar email", erros/tentativas via `aria-live`; ao validar troca o token e segue (depende de T011, T012)
- [X] T018 [US1] ⚛️ `frontend/src/pages/signup/StepCompany.tsx` reaproveitando o formulário de `frontend/src/pages/NewCompanyPage.tsx` (extrair componente compartilhado) + "Tenho um convite" (aceita URL `/convite/<token>` ou token puro → `completeOnboarding` → `/convite/:token`) (depende de T012)
- [X] T019 [US1] ⚛️ `frontend/src/pages/signup/StepPlan.tsx` (catálogo com `PlanCard`, toggle mensal/anual, pré-seleção por `readPlanIntent()` da 006; Grátis pula o pagamento e vai direto para `/cadastro/concluir`) e `StepPayment.tsx` reaproveitando as etapas do `frontend/src/components/PlanChangeModal.tsx` (extrair o conteúdo das etapas para componente usado no modal e na página), "Pagar depois" → concluir com pagamento pendente (depende de T012)
- [X] T020 [US1] ⚛️ `frontend/src/pages/signup/StepDone.tsx` (resumo empresa/plano/situação do pagamento, "Começar a usar" → `completeOnboarding` + `/`); `frontend/src/Services/authSession.ts` `resolvePostLoginPath` (convite > onboarding pendente > intenção 006 > atual); `/bem-vindo` e `/empresas/nova` redirecionam contas com onboarding pendente para o assistente; limpar a intenção da 006 ao concluir (depende de T016–T019)
- [X] T021 [US1] ⚛️ i18n dos passos 1–6 em `frontend/src/i18n/cadastro.pt-BR.json` com os textos da §17 (T003)

**Checkpoint**: US1 funcional sozinha (quickstart 1–10, 15).

---

## Phase 4: User Story 2 - Recuperar a senha por email (Priority: P1)

**Goal**: "Esqueci minha senha" → link de 1 h → nova senha + confirmação → sessões antigas encerradas.

**Independent Test**: conta existente → pedir recuperação → abrir link → nova senha → entrar; link reutilizado falha; outra sessão cai (quickstart 11–12).

### Tests for User Story 2

- [X] T022 [P] [US2] 🟣 `backend/Pontua.Tests/Domain/PasswordResetServiceTests.cs`: resposta igual para email existente/inexistente/Google/limite excedido; token só como hash; 1 h; uso único; pedido novo invalida anterior; senha ≠ confirmação → 400; reset → `session_version++`, `email_verified_at` preenchido, `password-changed` no outbox; conta Google recebe `password-reset-google`; `PUT me/password` devolve `AuthResult` com `sv` novo; token nunca em log
- [X] T023 [P] [US2] ⚛️ `frontend/src/pages/__tests__/ForgotPasswordPage.test.tsx` e `ResetPasswordPage.test.tsx`: mensagem genérica, 429 com tempo, token lido do fragmento e removido da URL, confirmação, link inválido com "pedir outro", sucesso leva a `/entrar`; link "Esqueci minha senha" na `LoginPage`; axe

### Implementation for User Story 2

- [X] T024 [US2] 🟣 `backend/Pontua.DTO/Auth/PasswordForgotInfo.cs`, `PasswordResetInfo.cs` + validators; `backend/Pontua.Domain/Services/PasswordResetService.cs` (R-06, link `{App:FrontendBaseUrl}/redefinir-senha#token=…`); `AuthService.UpdatePasswordAsync` incrementa `session_version` e devolve `AuthResult`; rotas anônimas `password/forgot` e `password/reset` em `AuthController.cs` com `auth-anon` (depende de T006–T010)
- [X] T025 [US2] ⚛️ `frontend/src/pages/ForgotPasswordPage.tsx` e `ResetPasswordPage.tsx` (lazy, fora do precache), rotas `/esqueci-senha` e `/redefinir-senha` em `routes.tsx`, link na `frontend/src/pages/LoginPage.tsx`, `updatePassword` na tela de conta aplica o novo token, i18n em `frontend/src/i18n/cadastro.pt-BR.json` (depende de T011)

**Checkpoint**: US1 + US2 (quickstart 1–12, 15).

---

## Phase 5: User Story 3 - Emails de confirmação de conta e de mudança de plano (Priority: P2)

**Goal**: boas-vindas uma vez; email ao responsável em upgrade aplicado, downgrade agendado e downgrade cancelado.

**Independent Test**: validar email → boas-vindas; contratar Equipe e confirmar → email de upgrade; agendar Grátis → email com data; cancelar → "plano mantido"; bloqueio → nenhum email (quickstart 6, 9, 14).

- [X] T026 [P] [US3] 🟣 `backend/Pontua.Tests/Domain/AccountEmailTests.cs` e `PlanChangeEmailTests.cs`: `account-created` uma única vez (validação por código, conta Google nova, email validado por convite/redefinição) via `dedupe_key`; `plan-upgraded` em `Upgrade`/`PeriodChange` pelos 3 caminhos (cartão síncrono, webhook, reconciliação) com plano anterior/novo/periodicidade/valor; `plan-downgrade-scheduled` com `effectiveAt`; `plan-downgrade-canceled`; nada para `Initial`, `Renewal`, `DowngradeApplied`, `Blocked`, `Unblocked`; destinatário = responsável atual; sem CPF/CNPJ no payload
- [X] T027 [US3] 🟣 Enfileirar `account-created` em `EmailVerificationService`, `AuthService` (Google novo) e nos pontos que marcam `email_verified_at` (usando `welcome_email_sent_at`/`dedupe_key`) (depende de T015)
- [X] T028 [US3] 🟣 Enfileirar emails de plano em `backend/Pontua.Domain/Services/SubscriptionService.cs` `RecordAsync` conforme R-10 (payload com nomes de plano, periodicidade, valor formatado em BRL, data no fuso da empresa, link `{App:FrontendBaseUrl}/empresa/plano`) (depende de T009)

**Checkpoint**: emails de conta e plano (quickstart 6, 9, 14).

---

## Phase 6: User Story 4 - Email do convite de colaborador (Priority: P2)

**Goal**: convite com email opcional enviado com quem convidou e a empresa; cadastro do colaborador inalterado.

**Independent Test**: criar convite com email → email com convidante, empresa e link → cadastrar pelo link com o mesmo email (sem código) e com outro email (com código) (quickstart 13).

- [X] T029 [P] [US4] 🟣 `backend/Pontua.Tests/Domain/InvitationEmailTests.cs`: `inviteeEmail` opcional e validado; com email → outbox `invitation` (convidante, empresa, cargo, equipe, link); sem email → nada; `send-email` (sem email 409, inativo 409, < 60 s 429); register com `invitationToken` e email igual → validado sem onboarding; email diferente → exige código e accept dá `403 email_not_verified` até validar; `GET /api/invitations/{token}` devolve `inviteeEmailHint` mascarado
- [X] T030 [P] [US4] ⚛️ `frontend/src/components/__tests__/NewInvitationModal.test.tsx` e `frontend/src/pages/__tests__/InvitationsPage.test.tsx`: campo opcional "Email do convidado" com validação, "Email enviado" e "Reenviar email" (429 com tempo); `frontend/src/pages/__tests__/InvitePage.test.tsx`: "Criar conta" leva a `/cadastro?convite=<token>` com sugestão do email; axe
- [X] T031 [US4] 🟣 `backend/Pontua.DTO/Invitations/InvitationInsertInfo.cs` (+`InviteeEmail`), `InvitationInfo.cs` (+`InviteeEmail`, `EmailSentAt`), info pública (+`InviteeEmailHint`), validator; `backend/Pontua.Domain/Services/InvitationService.cs` (enfileira no create, `SendEmailAsync`, regras do accept); `AuthService.RegisterAsync` com `invitationToken` (R-09); rota `POST …/invitations/{invitationId}/send-email` em `backend/Pontua.API/Controllers/InvitationsController.cs` (depende de T009, T015)
- [X] T032 [US4] ⚛️ `frontend/src/components/NewInvitationModal.tsx` (+email), `frontend/src/pages/InvitationsPage.tsx` (status e reenviar), `frontend/src/types/invitation.ts`, `frontend/src/Services/invitationService.ts` (`sendEmail`), `frontend/src/pages/InvitePage.tsx` + `StepAccount` em modo convite (`?convite=` → só passos 1–2, email sugerido pelo hint), i18n (depende de T016, T017)

**Checkpoint**: todas as histórias (quickstart 1–17).

---

## Phase 7: Polish & Cross-Cutting

- [X] T033 ⚛️ `npm run lint`, `npm run test`, `npm run build`, `npm run check:pwa` em `frontend/` (precache ≤ 900 KiB; assistente, telas de senha e i18n `cadastro` fora do precache)
- [X] T034 🟣 `dotnet build` e `dotnet test backend/Pontua.Tests/Pontua.Tests.csproj` com `PONTUA_TEST_DB` (todos aprovados); verificar `dotnet ef migrations` sem pendências do modelo
- [X] T035 🎨 Revisão visual/acessibilidade das telas implementadas contra `docs/design/screens/signup-wizard.html` e dos emails renderizados (amostras geradas pelo renderer) contra `docs/design/emails/`, registrada em `docs/design/REVIEW.md` (correções obrigatórias viram tarefas para ⚛️/🟣)
- [X] T036 🚢 Criar o GitHub secret `PONTUA_MAILERSEND_API_TOKEN` (environment `production`) a partir do `.env` sem exibir o valor; conferir `MailerSend__FromEmail` com domínio verificado no ConfigMap
- [ ] T037 📄 (envio real pela API feito em 2026-12-04; faltam passagem pelas telas, Outlook e leitor de tela) Reconstruir a homologação (`MSYS_NO_PATHCONV=1 wsl --cd /mnt/c/repos/pontua -e docker compose up -d --build api frontend`) com `EMAIL_PROVIDER=mailersend` e executar `specs/007-emails-cadastro-assistente/quickstart.md` 1–17, incluindo busca nos logs da API por códigos, tokens e CPF (passo 16); registrar o resultado no quickstart
- [X] T038 📄 Atualizar `specs/006-cadastro-plano-pago/contracts/ui-routes.md` com nota de que, para contas novas, o cadastro com plano passa pelo assistente da 007 (`/contratar` segue para contas existentes)

---

## Dependencies & Execution Order

- **Setup**: T001, T002, T003, T005 em paralelo; T004 depois de T003.
- **Foundational**: T006 → T007 (precisa de T005) ; T008 em paralelo a T006 → T009 (T006–T008) ; T010 (T008).
  Frontend: T011 → T012 (precisa de T003). Backend e frontend em paralelo (contrato definido).
- **US1**: T015 (backend, depois de T006–T010) ∥ T016–T019 (frontend, depois de T012) → T020 → T021.
  Testes T013/T014 junto com a implementação.
- **US2**: independente de US1 no backend (T024 depende só da base); T025 depende de T011.
- **US3**: T027 depende de T015; T028 só da base (T009).
- **US4**: T031 depende de T009 e T015; T032 de T016/T017.
- **Polish**: T035 antes de T037; T036 antes do deploy; T037 precisa do token MailerSend e de domínio verificado.

| Agente | Tarefas |
|---|---|
| 🎨 ux-designer | T003, T004, T005, T035 |
| 🟣 dotnet-developer | T006–T010, T013, T015, T022, T024, T026–T029, T031, T034 |
| ⚛️ react-developer | T011, T012, T014, T016–T021, T023, T025, T030, T032, T033 |
| 🚢 devops-engineer | T001, T036 |
| 📄 sessão principal | T002, T037, T038 |

## Parallel Example

```text
# Início
devops-engineer:  T001
ux-designer:      T003 → T004 ; T005
dotnet-developer: T006 ∥ T008 → T007 → T009 → T010
react-developer:  T011 → (após T003) T012
sessão principal: T002

# Depois da base
dotnet-developer: T015 → T027 ; T024 ; T028 ; T031
react-developer:  T016 → T017 → T018 → T019 → T020 → T021 ; T025 ; T032
```

## Implementation Strategy

1. **MVP = Base + US1 + US2** (ambas P1): cadastro validado e recuperação de senha → homologar
   quickstart 1–12, 15–16 → pode ir para produção.
2. **+US3**: emails de boas-vindas e de plano (quickstart 6, 9, 14).
3. **+US4**: convite por email (quickstart 13).
4. Polish: revisão do design, secret em produção, homologação com MailerSend real; commit/PR/deploy só
   quando o usuário pedir.
