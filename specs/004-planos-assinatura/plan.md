# Implementation Plan: Planos de assinatura

**Branch**: `004-planos-assinatura` | **Date**: 2026-12-02 | **Spec**: [spec.md](./spec.md)
**Input**: Feature specification from `/specs/004-planos-assinatura/spec.md`

## Summary

Toda empresa passa a ter uma assinatura (Grátis, Equipe, Empresa ou Ilimitado) que limita
equipes e colaboradores:

1. **Catálogo fixo no código** (`PlanCatalog`) e assinatura 1:1 em `company_subscriptions`, com
   histórico em `plan_changes`. Empresas existentes e novas começam no Grátis.
2. **Limites** checados num `PlanLimitGuard` dentro de transação com a linha da assinatura
   travada (`FOR UPDATE`): criar equipe, gerar convite, aceitar convite e reativar membro. Erro
   422 com `codigo` `plan_limit_*` para o app mostrar o link de upgrade.
3. **Convites com vagas** (`max_uses`): o link reutilizável da 001 passa a ter um número de
   usos, e as vagas não usadas de convites ativos contam no limite (clarificação Q4).
4. **Troca de plano** pelo responsável: upgrade e mensal → anual valem na hora com pagamento
   simulado; downgrade e anual → mensal ficam agendados para o fim do período, só se a empresa já
   cabe no destino. A virada de período (renovação ou aplicação do agendamento) é feita de forma
   preguiçosa na próxima leitura, sem job.
5. **Pagamento simulado** atrás de `IPaymentGatewayAppService`, ativo em todos os ambientes e
   configurável para recusar.
6. **App**: página `/empresa/plano`, uso do plano nas telas de equipes, membros e convites,
   `UpgradeLink` em toda recusa por limite e aviso de limite excedido.
7. **Adendo — limite de cargos** (3 / 10 / 25 / ilimitado): cargos arquivados não contam.
   `positions.archived_at` + ações arquivar/desarquivar (desarquivar checa o limite); exclusão
   passa a valer para cargo que nunca teve colaborador (remove os convites do cargo); criar cargo
   passa pelo `PlanLimitGuard` (`plan_limit_positions`); gap do downgrade ganha `positionsToRemove`.
   Migration `AddPositionArchiving`. Telas de cargos ganham uso do plano, "Ativos | Arquivados",
   arquivar/desarquivar/excluir.

Decisões em [research.md](./research.md) (R-01 a R-13).

## Technical Context

**Language/Version**: C# 12 / .NET 8 (SDK 9.0.309); TypeScript 5 / React 18
**Primary Dependencies**: ASP.NET Core 8, EF Core 9 + Npgsql, FluentValidation 11 (backend); Vite 6, Tailwind 4, React Router 6, i18next, Radix Dialog, sonner, lucide-react (frontend) — **nenhuma dependência nova**
**Storage**: PostgreSQL — 2 tabelas novas (`company_subscriptions`, `plan_changes`), 1 coluna nova (`invitations.max_uses`), migration `AddSubscriptionPlans` com carga inicial do Grátis; adendos `AddPlanChangeEffectiveAt` (`plan_changes.effective_at`) e `AddPositionArchiving` (`positions.archived_at/archived_by_user_id`)
**Testing**: xUnit + Moq + FluentAssertions + EF InMemory (`Pontua.Tests`); teste de concorrência do limite contra PostgreSQL real (o InMemory não trava linhas); Vitest + vitest-axe
**Target Platform**: API Linux/container (Kubernetes, várias réplicas — por isso nada de job em memória); PWA mobile-first
**Project Type**: web-service + PWA (feature transversal)
**Performance Goals**: checagem de limite ≤ 3 consultas indexadas dentro da transação; upgrade em ≤ 3 toques a partir do `UpgradeLink` (SC-003)
**Constraints**: nunca ultrapassar o limite por cadastro novo, mesmo com aceites simultâneos (SC-001); nenhuma desativação automática (FR-018); troca do mock pelo gateway real sem mexer nas regras (SC-006); WCAG 2.1 AA
**Scale/Scope**: até centenas de membros por empresa; 6 endpoints novos (4 de plano + arquivar/desarquivar cargo), 9 alterados; 1 tela nova e 8 alteradas

Nenhum NEEDS CLARIFICATION pendente.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

Avaliado contra a constituição **v1.2.0**.

| # | Princípio | Avaliação | Status |
|---|---|---|---|
| I | Skills obrigatórias | Backend: `CompanySubscription` e `PlanChange` pela `dotnet-architecture`; `PlanChangeInfo`/`InvitationInsertInfo` com `dotnet-fluent-validation`; testes `dotnet-test`. Gateway como AppService (Infra.Interfaces/Infra). Frontend: entidade `plan` (types/service/context/hook/provider) pela `react-architecture`; modal de confirmação pela `react-modal`; toasts pela `react-alert`. | ✅ |
| II | Stack fixa | Sem bibliotecas novas; EF Core; trava com `FOR UPDATE` via SQL dentro da transação EF (mesmo padrão do `NsrAllocator`); Context API; Fetch API. | ✅ |
| III | Case de diretórios | Arquivos novos em `Contexts/`, `Services/`, `hooks/`, `types/`. | ✅ |
| IV | Convenções de código | `[JsonPropertyName]` camelCase em todos os DTOs novos; enums serializados como string camelCase (`free`, `monthly`…). | ✅ |
| V | Banco de dados | Tabelas snake_case plural, PK `{entidade}_id` bigint identity, `fk_{pai}_{filho}`, `ClientSetNull`, timestamps sem timezone, valores monetários em centavos (`int`). | ✅ |
| VI | Autenticação | Endpoints novos com `[Authorize]`; troca de plano só para o responsável (`RequireOwnerAsync`). | ✅ |
| VII | Erros no backend | `catch (DomainException) → DomainError` + `catch (Exception) → 500`. Nova exceção `PlanLimitException : BusinessRuleException` com `Code` (e `Gap` no downgrade); `ErrorResult` ganha `codigo` opcional. | ✅ |
| VIII | Agentes especializados | Contrato definido antes. `dotnet-developer` (backend), `ux-designer` (página de plano e estados de limite **antes** do frontend), `react-developer` (frontend). | ✅ |
| IX | Acessibilidade | Seletor mensal/anual como `radiogroup` com setas; cartões com o plano atual anunciado em texto; uso com texto (nunca só barra/cor); erro de limite anunciado (`role="alert"`) junto do campo; alvos ≥ 44 px; `vitest-axe`. | ✅ |
| — | Variáveis de ambiente | **Nova**: `Payment__SimulatedResult` (opcional, padrão `approve`). Adicionar à tabela da constituição e ao `.env.example`/manifestos k8s (sem segredo). | ✅ (atualização de doc) |

**Resultado do gate (pré-pesquisa)**: aprovado.
**Re-check pós-design (Fase 1)**: [data-model.md](./data-model.md), [contracts/api.md](./contracts/api.md)
e [contracts/ui-routes.md](./contracts/ui-routes.md) revisados — sem violações. O campo
`codigo` no envelope de erro e `maxUses` no convite são aditivos (consumidores antigos seguem
funcionando).

## Project Structure

### Documentation (this feature)

```text
specs/004-planos-assinatura/
├── plan.md              # Este arquivo
├── research.md          # Fase 0 — R-01 a R-10
├── data-model.md        # Fase 1 — tabelas, catálogo, regras de checagem
├── quickstart.md        # Fase 1 — ambiente, testes e roteiro de validação
├── contracts/
│   ├── api.md           # Fase 1 — delta da API REST
│   └── ui-routes.md     # Fase 1 — delta de rotas e telas
├── checklists/requirements.md
└── tasks.md             # Fase 2 (/speckit.tasks)
```

### Source Code (repository root)

```text
backend/
├── Pontua.DTO/
│   ├── Plans/                 # NOVO: PlanOverview, PlanCatalogItem, SubscriptionInfo,
│   │                          #   ScheduledChangeInfo, PlanUsageInfo, PlanLimitsInfo,
│   │                          #   PlanChangeInsertInfo, PlanChangeResult, PlanChangeInfo,
│   │                          #   DowngradeGapInfo, CompanyPlanSummary
│   ├── ErrorResult.cs         # + Codigo (opcional) e Gap (opcional)
│   ├── Companies/CompanyInfo  # + Plan (CompanyPlanSummary)
│   └── Invitations/           # InvitationInsertInfo/InvitationInfo + MaxUses; status "used"
├── Pontua.Infra.Interfaces/
│   ├── Repository/ISubscriptionRepository.cs   # NOVO: GetForUpdate, Insert/Update, history, usage counts
│   └── AppServices/IPaymentGatewayAppService.cs # NOVO
├── Pontua.Domain/
│   ├── Enums/                 # NOVO PlanCode, BillingPeriod, PlanChangeKind, PaymentResult
│   ├── Models/                # NOVO CompanySubscription, PlanChange, PlanDefinition, PlanUsage;
│   │                          #   Invitation + MaxUses
│   ├── Exceptions/            # NOVO PlanLimitException (Code, Gap)
│   ├── Interfaces/ISubscriptionService.cs      # NOVO
│   ├── Services/              # NOVO PlanCatalog, SubscriptionService (overview, change, cancel,
│   │                          #   EnsureCurrentAsync), PlanLimitGuard;
│   │                          #   TeamService.CreateAsync, InvitationService.Create/Accept,
│   │                          #   MemberService.ReactivateAsync passam pelo guard;
│   │                          #   CompanyService.CreateAsync cria a assinatura; BuildInfo + plan
│   └── Validators/            # NOVO PlanChangeInsertInfoValidator; InvitationInsertInfo + maxUses
├── Pontua.Infra/
│   ├── Context/PontuaContext.cs                # Fluent API das 2 tabelas + max_uses
│   ├── Repository/SubscriptionRepository.cs    # FOR UPDATE via FromSql na transação
│   ├── AppServices/SimulatedPaymentGatewayAppService.cs
│   └── Migrations/            # AddSubscriptionPlans (tabelas + carga Grátis + max_uses)
├── Pontua.Application/Startup.cs               # DI + PaymentSettings (IOptions)
├── Pontua.API/
│   ├── Controllers/PlanController.cs           # NOVO
│   ├── Extensions/ControllerErrorExtensions.cs # codigo/gap no envelope
│   └── appsettings*.json                       # Payment:SimulatedResult = approve
└── Pontua.Tests/Domain/       # NOVO SubscriptionServiceTests, PlanLimitGuardTests, PlanCatalogTests;
                               #   ajustes Team/Invitation/Member/CompanyService tests;
                               #   Integration/PlanLimitConcurrencyTests (PostgreSQL)

frontend/src/
├── types/plan.ts              # NOVO
├── Services/planService.ts    # NOVO
├── Contexts/PlanContext.tsx   # NOVO + registro em main.tsx
├── hooks/usePlan.ts           # NOVO
├── Services/apiClient (ou equivalente)          # expor `codigo`/`gap` do erro
├── pages/PlanPage.tsx         # NOVO — /empresa/plano
├── pages/                     # CompanyPage, TeamsPage, MembersPage, InvitationsPage,
│                              #   InvitationPage (aceite), MemberDetailPage (reativar)
├── components/                # UpgradeLink, PlanUsage, OverLimitBanner, PlanLimitError,
│                              #   PlanCard, BillingPeriodToggle, PlanChangeModal; TeamsView ajuste
├── types/company.ts / invitation.ts            # plan, maxUses, status used
├── routes.tsx                 # rota /empresa/plano
└── i18n/pt-BR.json            # namespace "plano"; ajustes equipes/membros/convites/empresa

docs/design/                   # ux-designer: mockups da PlanPage e dos estados de limite
.specify/memory/constitution.md + .env.example + k8s   # Payment__SimulatedResult
```

**Structure Decision**: mantém a Clean Architecture da 001 e o PWA da 002. Nenhum projeto novo.

### Execução por agente (Princípio VIII)

| Ordem | Escopo | Agente | Depende de |
|---|---|---|---|
| 1 | Migration, entidades, repositório com trava, catálogo, `SubscriptionService`, `PlanLimitGuard`, integração nos serviços, `max_uses`, gateway simulado, endpoints, envelope `codigo`, testes (incluindo concorrência) | `dotnet-developer` | [api.md](./contracts/api.md) |
| 1 (paralelo) | Mockups e especificação: `PlanPage` (cartões, alternância mensal/anual, confirmação, downgrade bloqueado, agendamento), `UpgradeLink`, `PlanUsage`, `OverLimitBanner`, estados de limite em equipes/membros/convites, campo de vagas do convite | `ux-designer` | [ui-routes.md](./contracts/ui-routes.md) |
| 2 | Entidade `plan`, `PlanPage`, componentes, ajustes de páginas, tratamento de `codigo`, i18n, testes Vitest/axe | `react-developer` | 1 (ambos) |
| 3 | Constituição (variável nova), `.env.example`, manifestos k8s | sessão principal (docs/infra) + `dotnet-developer` para appsettings | 1 |

Backend e frontend podem ir separados: o backend novo é compatível com o PWA atual (campos
aditivos; convite sem `maxUses` usa 1), mas o PWA antigo mostraria as recusas por limite só como
erro genérico — publicar juntos.

### Fluxos-chave de design

- **Checagem de limite** (`PlanLimitGuard.EnsureCanAddAsync(companyId, kind, n, invitationId?)`),
  sempre dentro da transação do serviço chamador:
  1. `SELECT * FROM company_subscriptions WHERE company_id = @id FOR UPDATE`;
  2. `SubscriptionService.EnsureCurrentAsync` (virada de período, R-03) sob a mesma trava;
  3. limites efetivos = mínimo(atual, agendado);
  4. `COUNT` membros ativos, soma de vagas de convites ativos, `COUNT` equipes ativas;
  5. regra da tabela em [data-model.md](./data-model.md) → `PlanLimitException` ou segue.
  `TeamService.CreateAsync` e `MemberService.ReactivateAsync` passam a abrir transação (hoje
  gravam direto); `InvitationService.AcceptAsync` já tem transação — o guard entra logo no início
  dela, antes de inserir o membro.
- **Troca de plano** (`SubscriptionService.ChangeAsync`): trava → `EnsureCurrent` → classifica
  (upgrade / periodicidade / downgrade) → upgrade: `ChargeAsync`, grava `plan_changes` e
  atualiza a assinatura na mesma transação (o simulado é instantâneo; a cobrança real, que pode
  ser assíncrona, é da outra spec); recusa grava só o histórico. Downgrade: calcula o `gap` e
  agenda ou recusa.
- **Virada de período** (`EnsureCurrentAsync`): enquanto `current_period_end <= agora`: se há
  agendamento → aplica (destino pago cobra; recusado → Grátis se couber, senão renova o atual);
  senão → renova (cobra simulado). Cada passo vira uma linha em `plan_changes`.
- **Leituras** (`GET plan`, `GET companies/{id}`): chamam `EnsureCurrentAsync` numa transação
  curta própria (a trava evita que duas réplicas renovem duas vezes).

### Adendo — limite de cargos (execução)

| Ordem | Escopo | Agente |
|---|---|---|
| 1 | Migration `AddPositionArchiving`, `PlanCatalog.MaxPositions`, uso/limites/gap/overLimit com cargos, `EnsureCanAddPositionAsync`, arquivar/desarquivar, nova regra de exclusão, recusas para cargo arquivado (convite, troca de cargo, edição), `GET positions?status=`, testes | `dotnet-developer` |
| 1 (paralelo) | Estados de cargos em `docs/design/screens/plan-limits.html` (uso, limite, Ativos/Arquivados, arquivar/excluir, editor só leitura) e linha de cargos em `plan.html` | `ux-designer` |
| 2 | `PositionsPage`, `PositionEditorPage`, seletores de cargo só com ativos, cargos em `PlanPage`/`PlanChangeModal`/`OverLimitBanner`/`PlanUsage`, i18n, testes | `react-developer` |

Constitution Check do adendo: sem mudança de avaliação (colunas novas seguem o Princípio V; ações
novas só para o responsável com `[Authorize]`; nenhuma variável de ambiente nova).

## Complexity Tracking

Nenhuma violação da constituição a justificar.
