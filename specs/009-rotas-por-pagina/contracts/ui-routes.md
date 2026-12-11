# Contract: Rotas do app (UI)

Contrato das rotas do frontend após a feature 009. Fonte única no código: `frontend/src/routes/paths.ts`
(rotas novas) e `frontend/src/routes/legacy.ts` (equivalência dos antigos). Endereços da API
(`/api/...`), `/health` e o aviso de pagamento não mudam.

## 1. Rotas

Legenda de acesso: **pub** = pública; **auth** = com sessão (empresa opcional); **nocomp** = com
sessão, layout sem empresa; **comp** = com empresa ativa; **sup** = supervisor (gestor ou responsável);
**owner** = responsável; **step** = guarda do passo pendente do cadastro.

| Rota | Página | Acesso | Precache | Observações |
|---|---|---|---|---|
| `/` | Landing / redirecionamento | pub | landing não | sessão → `/app`; PWA sem sessão → `/login`; navegador sem sessão → landing (`#plans`) |
| `/login` | LoginPage | pub | sim | `state.from` (destino), `state.email` |
| `/forgot-password` | ForgotPasswordPage | pub | não | `state.email` |
| `/reset-password` | ResetPasswordPage | pub | não | `#token=` (removido da URL após leitura) |
| `/signup` | StepAccount | pub | não | `?plan&period`, `?invite=<token\|link>` |
| `/signup/verify` | StepVerify | step | não | |
| `/signup/company` | StepCompany | step | não | |
| `/signup/plan` | StepPlan | step | não | `?plan&period` |
| `/signup/payment` | StepPayment | step | não | `?plan&period` |
| `/signup/done` | StepDone | step | não | |
| `/invite/:code` | InvitePage | pub | sim | |
| `/welcome` | WelcomePage | nocomp | sim | `?invite=1` abre "Tenho um convite" |
| `/companies/new` | NewCompanyPage | nocomp | sim | |
| `/subscribe` | ContractPlanPage | nocomp | não | intenção de compra da landing |
| `/account` | AccountPage | auth | sim | AppShell com empresa, BareLayout sem |
| `/app` | HomePage (aba "Meu ponto" ou visão única) | comp | sim | `?action=punch` (atalho do PWA, removido após leitura); `?team&q&status&list` para quem só tem Equipes |
| `/app/teams` | HomePage (aba "Equipes") | comp | sim | só para quem tem as duas abas; demais → `/app`; `?team=<id\|no-team>&q&status=all\|no-punch\|pending&list=1` |
| `/history` | HistoryPage | comp | sim | `?month` ou `?start&end` |
| `/history/manual-punch` | ManualPunchPage (incluir) | comp | sim | `?date=YYYY-MM-DD`; origem natural `/history` |
| `/history/punches/:punchId` | PunchDetailPage | comp | sim | |
| `/history/punches/:punchId/correct` | ManualPunchPage (corrigir) | comp | sim | origem natural `/history` |
| `/approvals` | ApprovalsPage | sup | sim | `?type=all\|pending\|missing&position&team&month\|start&end` |
| `/company` | CompanyPage | comp | sim | |
| `/company/plan` | PlanPage | comp | **não** | `?period=monthly\|yearly`; troca só pelo responsável |
| `/company/plan/change` | PlanChangePage | comp (ação: owner) | **não** | `?plan=<code>&period=<p>[&origin=signup]`; passos internos fora da URL |
| `/company/plan/pay` | PlanPayShortcut | owner | **não** | resolve a cobrança pendente → `replace` para `/company/plan/payments/:id`; sem pendente → `/company/plan` |
| `/company/plan/payments/:paymentId` | PlanPaymentPage | owner | **não** | PIX/boleto/cartão da cobrança existente; recarregar nunca cria outra |
| `/company/plan/billing` | BillingProfilePage | owner | **não** | dados de cobrança da empresa |
| `/company/plan/payment-method` | PaymentMethodPage | owner | **não** | forma de pagamento da renovação |
| `/company/members` | MembersPage | sup | sim | `?status=inactive&position&team` |
| `/company/members/:memberId` | MemberDetailPage | sup | sim | `?month\|start&end` |
| `/company/members/:memberId/position` | ChangePositionPage | sup | sim | origem: detalhe do membro (ou a equipe via `state.from`) |
| `/company/teams` | TeamsPage | sup | sim | |
| `/company/teams/new` | TeamFormPage (criar) | sup | sim | origem natural `/company/teams` |
| `/company/teams/:teamId` | TeamDetailPage | sup | sim | |
| `/company/teams/:teamId/edit` | TeamFormPage (editar) | sup | sim | |
| `/company/teams/:teamId/members/add` | TeamMembersPickerPage | sup | sim | colaboradores |
| `/company/teams/:teamId/manager` | TeamMembersPickerPage (gerente) | sup | sim | |
| `/teams/:teamId/members/:memberId` | CollaboratorPunchesPage | sup | sim | `:teamId` = id ou `no-team` (só responsável); `?filter=all\|pending\|manual&month\|start&end` |
| `/company/positions` | PositionsPage | owner | sim | `?status=archived` |
| `/company/positions/new` | PositionEditorPage | owner | sim | |
| `/company/positions/:positionId` | PositionEditorPage | owner | sim | |
| `/company/invitations` | InvitationsPage | owner | sim | `?status=active\|used\|expired\|revoked&month\|start&end` |
| `/company/invitations/new` | NewInvitationPage | owner | sim | `?team=<id>` (equipe fixa); fase "criado" (compartilhar/copiar) na própria página |
| `/company/settings` | CompanySettingsPage | owner | sim | |
| `*` | NotFoundPage | pub | sim | |

Regras comuns:
- Sem sessão numa rota protegida → `/login` com `state.from = pathname + search`; depois de entrar,
  volta para `from` (ignorando `/login` e `/signup*`) ou vai para `/app`.
- Sem papel → toast de falta de permissão + `/app` (comportamento atual, só muda o destino).
- Sem empresa numa rota **comp** → `/welcome`.
- Páginas de formulário: `state.from` = página de origem; concluir/cancelar volta a ela (ou à origem
  natural quando aberta por link direto). Confirmações simples continuam modais.
- Nenhum dado de cartão em caminho, query, fragmento ou `state`.

## 2. Endereços antigos → novos

Todas com `replace`, preservando o fragmento. Parâmetros não listados são descartados.

| Antigo | Novo |
|---|---|
| `/entrar` | `/login` (`state` preservado) |
| `/esqueci-senha` | `/forgot-password` |
| `/redefinir-senha#token=X` | `/reset-password#token=X` |
| `/cadastro?plano=P&periodo=Q&convite=C` | `/signup?plan=P&period=Q'&invite=C` |
| `/cadastro/verificar` | `/signup/verify` |
| `/cadastro/empresa` | `/signup/company` |
| `/cadastro/plano?plano&periodo` | `/signup/plan?plan&period` |
| `/cadastro/pagamento?plano&periodo` | `/signup/payment?plan&period` |
| `/cadastro/concluir` | `/signup/done` |
| `/convite/:token` | `/invite/:token` |
| `/pagamento/retorno` | `/company/plan` |
| `/bem-vindo[?convite=1]` | `/welcome[?invite=1]` |
| `/empresas/nova` | `/companies/new` |
| `/contratar` | `/subscribe` |
| `/conta` | `/account` |
| `/?aba=equipes[&equipe&busca&situacao&lista]` | `/app/teams?team&q&status&list` |
| `/?aba=ponto` | `/app` |
| `/?acao=registrar` | `/app?action=punch` |
| `/historico[?month\|start&end]` | `/history[...]` |
| `/historico/marcacao/:punchId` | `/history/punches/:punchId` |
| `/aprovacoes?tipo&cargo&equipe&...` | `/approvals?type&position&team&...` |
| `/empresa` | `/company` |
| `/empresa/plano?periodo=Q` | `/company/plan?period=Q'` |
| `/empresa/plano?pagar=1` | `/company/plan/pay` |
| `/empresa/plano?gratis=1` | `/company/plan/change?plan=free` |
| `/empresa/plano?contratar=P&periodo=Q[&origem=cadastro]` | `/company/plan/change?plan=P&period=Q'[&origin=signup]` |
| `/empresa/membros?situacao=inativos&cargo&equipe` | `/company/members?status=inactive&position&team` |
| `/empresa/membros/:memberId` | `/company/members/:memberId` |
| `/empresa/equipes` · `/empresa/equipes/:teamId` | `/company/teams` · `/company/teams/:teamId` |
| `/equipes/:teamId/colaboradores/:memberId?filtro=F` | `/teams/:teamId'/members/:memberId?filter=F'` (`sem-equipe` → `no-team`) |
| `/empresa/cargos[?situacao=arquivados]` | `/company/positions[?status=archived]` |
| `/empresa/cargos/novo` · `/empresa/cargos/:positionId` | `/company/positions/new` · `/company/positions/:positionId` |
| `/empresa/convites?situacao=S` | `/company/invitations?status=S` |
| `/empresa/configuracoes` | `/company/settings` |

Tradução de valores: `mensal`→`monthly`, `anual`→`yearly`; `inativos`→`inactive`;
`arquivados`→`archived`; `todas`→`all`, `pendentes`→`pending`, `manuais`→`manual`;
`todos`→`all`, `sem-marcacao`→`no-punch`, `com-pendencia`→`pending`; `sem-equipe`→`no-team`.
Valores já em inglês passam sem tradução; valor desconhecido é descartado.

A raiz `/` com `aba`/`acao` é tratada pela própria rota `/` (não é legado separado): com sessão aplica a
tradução acima; sem sessão segue a regra da raiz.

Valores gravados no aparelho antes do deploy (`pontua:returnTo`, `pontua:planIntent`) passam pelo
mesmo tradutor ao serem lidos.

## 3. PWA

| Item | Antes | Depois |
|---|---|---|
| `id` | `/` | `/` (inalterado) |
| `start_url` | `/?source=pwa` | `/app?source=pwa` |
| `scope` | `/` | `/` |
| Atalho "Registrar ponto" | `/?acao=registrar` | `/app?action=punch` |
| `navigateFallback` / denylist | `/index.html`, `/api`, `/health`, `/swagger` | inalterado |

## 4. Links gerados pelo servidor

| Origem | Antes | Depois |
|---|---|---|
| Convite (`InvitationService`) | `{FrontendBaseUrl}/convite/{token}` | `{FrontendBaseUrl}/invite/{token}` |
| Redefinição de senha | `{FrontendBaseUrl}/redefinir-senha#token={t}` | `{FrontendBaseUrl}/reset-password#token={t}` |
| E-mails de cobrança e plano (7 templates) | `{{appUrl}}/empresa/plano` | `{{appUrl}}/company/plan` |
| E-mails de senha (2 templates) | `{{appUrl}}/entrar`, `{{appUrl}}/esqueci-senha` | `{{appUrl}}/login`, `{{appUrl}}/forgot-password` |
| Demais | `{{appUrl}}` | inalterado |
