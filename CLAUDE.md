# Pontua

Software de ponto eletrônico: backend .NET em `backend/` e frontend React PWA (mobile-first) em
`frontend/`. A constituição do projeto está em `.specify/memory/constitution.md` e prevalece
sobre qualquer outra orientação.

## Agentes obrigatórios (Princípio VIII da constituição)

A sessão principal **não edita** código em `backend/` nem em `frontend/` e não produz layout ou
aparência diretamente. Toda alteração é delegada pelo tool `Agent` ao agente da área:

| Área | Agente (`subagent_type`) |
|---|---|
| Backend .NET (`backend/`): entidades, services, repositórios, migrations, controllers, DI, testes | `dotnet-developer` |
| Frontend React/TypeScript (`frontend/`): tipos, services, contexts, hooks, páginas, componentes, i18n | `react-developer` |
| Layout e aparência do frontend: direção visual, design tokens, mockups, especificação de componentes, ícones | `ux-designer` |

- Telas novas passam primeiro pelo `ux-designer` e só depois pelo `react-developer`.
- Mudanças que atravessam backend e frontend viram tarefas separadas, uma por agente, com o
  contrato da API definido antes.
- A sessão principal pode ler código, planejar, revisar e editar `specs/`, `.specify/` e este
  arquivo.

## Tecnologias ativas

- C# 12 / .NET 8 (`net8.0`, SDK 9.0.309), ASP.NET Core Web API, EF Core 9 + Npgsql,
  Swashbuckle 8, JwtBearer, Google.Apis.Auth, FluentValidation 11
  (001-pontua-backend-core)
- PostgreSQL: snake_case, UTC sem timezone, marcações imutáveis com NSR por empresa
  (001-pontua-backend-core)
- TypeScript 5, React 18, Vite 6, Tailwind 4, React Router 6, i18next, vite-plugin-pwa,
  Radix Dialog, sonner, lucide-react; Fetch API; Vitest + vitest-axe (002-pontua-frontend-pwa)
- Navegador: `localStorage` `pontua:auth`/`pontua:company`; IndexedDB `pontua-queue` (marcações
  offline) e `pontua-cache` (leitura offline) (002-pontua-frontend-pwa)
- Sem dependências novas; PostgreSQL ganha `teams`, `team_members`, `team_managers` (vínculos
  com remoção lógica) e `schedules.records_punches`; gestor por cargo (`manager_positions`)
  removido (003-equipes-gerentes)
- Sem dependências novas; PostgreSQL ganha `company_subscriptions` (1:1 com a empresa, travada
  com `FOR UPDATE` nas checagens de limite), `plan_changes`, `invitations.max_uses` e `positions.archived_at` (cargo arquivado não conta no
  limite); catálogo de
  planos fixo no código; pagamento simulado atrás de `IPaymentGatewayAppService`
  (`Payment__SimulatedResult`) (004-planos-assinatura)
- Asaas (API REST v3, skill `dotnet-asaas`, sandbox primeiro) via `HttpClient` nativo, sem pacote
  novo; assinatura recorrente por plano pago, webhook `/api/webhooks/asaas` idempotente +
  reconciliação; PostgreSQL ganha `company_billing_profiles`, `payments`,
  `payment_webhook_events` e bloqueio em `company_subscriptions.blocked_at` (filtro global com
  `[AllowWhenCompanyBlocked]`); `Payment__Provider`, `Asaas__*` (005-pagamento-asaas)
- Sem dependências nem migrations novas; intenção de compra da landing em `localStorage`
  `pontua:planIntent` (24 h), rota `/contratar` e `CompanyPlanSummary.pendingPayment` (só para o
  responsável) (006-cadastro-plano-pago)
- MailerSend (API REST v1, skill `dotnet-mailersend`) via `HttpClient`, sem pacote novo; templates
  HTML/texto em `backend/Pontua.Infra/EmailTemplates/`; outbox `email_messages` + primeiro
  `BackgroundService` (`EmailDispatcherService`, `FOR UPDATE SKIP LOCKED`); PostgreSQL ganha
  `email_verifications`, `password_resets` e colunas de verificação/onboarding/`session_version` em
  `users`; rate limiter nativo; `Email__Provider` (`mailersend`|`log`), `MailerSend__*`
  (007-emails-cadastro-assistente)
- Sem pacote novo; pagamento no padrão da skill `pagamento-asaas`: cartão digitado no próprio site
  (sem redirecionamento), boleto em PDF por proxy, aviso em `/api/webhooks/payments`, instituição de
  pagamento invisível fora do servidor, conciliação em `BackgroundService` com advisory lock, cartão
  salvo por empresa (AES-GCM, `Security__SecretEncryptionKey`) e crédito proporcional no upgrade;
  PostgreSQL ganha `company_saved_cards`, `payment_reconciliation_runs` e `payments.applied_at`;
  secrets `PONTUA_PAYMENT_*`; sem `Asaas__ApiKey` o pagamento fica desligado (008-pagamento-padrao-skill)
- Sem pacote novo; rotas do frontend em inglês (`/login`, `/app`, `/company/...`) com fonte única em
  `frontend/src/routes/paths.ts`, endereços antigos redirecionados no cliente (`routes/legacy.ts`, fora
  do precache), abas em `/app/:tab?` e formulários como páginas (`FormPageLayout`); PWA com
  `start_url` `/app?source=pwa` e o mesmo `id`; links do servidor em `/invite/`, `/reset-password`,
  `/company/plan` (009-rotas-por-pagina)
- Sem pacote nem migration novos; regra única de dia com pendência (`DayIssues.Classify`:
  aguardando aprovação > incompleto > sem marcação), `DayRecord.issue`, filtro `issues`, painel com
  `incomplete` e `CollaboratorStatus.pendingDays` (janela de 30 dias) (011-pendencias-colaborador)
- Sem pacote novo; PostgreSQL ganha `day_justifications` (dispensa/feriado/justificativa médica por
  dia do colaborador; `pending|approved|rejected|cancelled`, único parcial por membro e dia); justificativa
  aprovada zera o previsto no `DayEvaluator`; `DayRecord.justification` (012-justificativa-falta)
- Sem pacote novo; `day_justifications` ganha `start_time`/`end_time` (nulos = dia inteiro); parcial
  aprovada reduz o previsto pela duração sem tirar falta/incompleto (013-justificativa-parcial)
- Sem pacote novo; PostgreSQL ganha `regions`, `holidays` (escopo empresa/região/equipe, importação
  dos nacionais calculada no código) e `teams.region_id`; o feriado entra no `ScheduleResolver`
  (dia não útil, abonado no saldo semanal) (014-feriados-empresa)

## Commits e versionamento

O repositório usa GitVersion (`GitVersion.yml`): o prefixo da primeira linha do commit decide o
incremento da versão a cada push no `main`.

- **Todo commit DEVE usar o prefixo `fix:`** (ex.: `fix(backend): corrige calculo de saldo`),
  a menos que o usuário peça explicitamente outro prefixo (`feat:`, `feat!:`, `major:`, `chore:`
  etc.).
- Formato: `fix(<escopo opcional>): <descrição no imperativo, minúscula, sem ponto final>` — `:`
  colado ao tipo, escopo entre parênteses.

## Comandos e restrições

- Docker só via WSL2 (skill `wsl-docker`): `wsl --cd <dir> -e docker compose ...`. Não há
  Docker no Windows.
- Ambientes: Dev (`Development`, local), Homolog (`Docker`, compose via WSL com banco, API e
  frontend) e Prod (`Production`, cluster Kubernetes — ainda não configurado).
- Novas entidades seguem as skills `dotnet-architecture` (backend) e `react-architecture`
  (frontend).
