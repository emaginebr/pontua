# Implementation Plan: Equipes, gerentes de equipe e cargos sem ponto

**Branch**: `003-equipes-gerentes` | **Date**: 2026-12-02 | **Spec**: [spec.md](./spec.md)
**Input**: Feature specification from `/specs/003-equipes-gerentes/spec.md`

## Summary

Evolução do backend (001) e do PWA (002) em três frentes:

1. **Cargo sem ponto** — flag `records_punches` em cada versão de jornada do cargo (vigência
   já existente). O `ScheduleResolver`/`DayEvaluator` passam a tratar o dia como "sem ponto":
   sem previsto, sem falta, marcações recusadas (422 / `not_allowed` no offline).
2. **Equipes N:N com vários gerentes** — tabelas `teams`, `team_members`, `team_managers`
   (remoção lógica para auditoria). A política de acesso troca "cargos supervisionados" por
   "equipes gerenciadas": o gerente inclui/remove colaboradores, convida para a equipe, aprova
   marcações e troca cargos só dentro das equipes que gerencia. O **gestor por cargo é
   removido** (`manager_positions`, `members.is_manager`), com aviso ao responsável.
3. **Tela principal por papel** — `/` vira `HomePage`: "Meu ponto", "Equipes" ou as duas em
   abas. A visão de equipes usa dois endpoints agregados (`teams/overview` e
   `teams/{id}/collaborators`) e abre direto nos colaboradores quando o gerente tem uma única
   equipe; tocar no colaborador leva à lista de pontos com filtro de período e situação.

Decisões em [research.md](./research.md) (R-01 a R-10).

## Technical Context

**Language/Version**: C# 12 / .NET 8 (SDK 9.0.309); TypeScript 5 / React 18
**Primary Dependencies**: ASP.NET Core 8, EF Core 9 + Npgsql, FluentValidation 11, Swashbuckle 8 (backend); Vite 6, Tailwind 4, React Router 6, i18next, Radix Dialog, sonner, lucide-react, Fetch API (frontend) — **nenhuma dependência nova**
**Storage**: PostgreSQL — 3 tabelas novas, 3 colunas novas, 1 tabela e 1 coluna removidas, numa única migration (`AddTeamsAndNoPunchPositions`); IndexedDB `pontua-cache` para leitura offline da visão de equipes
**Testing**: xUnit + Moq + FluentAssertions + EF InMemory (`Pontua.Tests`); Vitest + vitest-axe (frontend)
**Target Platform**: API Linux/container; PWA mobile-first (funciona em desktop)
**Project Type**: web-service + PWA (feature transversal backend + frontend)
**Performance Goals**: resumo de equipe com 100 colaboradores < 2 s em conexão móvel (SC-006); visão de gerente em 1 chamada de API por tela (SC-001)
**Constraints**: marcações imutáveis e NSR (inalterados); isolamento por empresa e por equipe (SC-003); vigência preservada para dias passados (FR-004); WCAG 2.1 AA (Princípio IX); Docker só via WSL
**Scale/Scope**: até ~100 membros e ~20 equipes por empresa; ~16 endpoints novos/alterados; 6 telas novas ou alteradas

Nenhum NEEDS CLARIFICATION pendente.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

Avaliado contra a constituição **v1.2.0**.

| # | Princípio | Avaliação | Status |
|---|---|---|---|
| I | Skills obrigatórias | Backend: `Team`, `TeamMember`, `TeamManager` pela `dotnet-architecture` (DTO → Infra.Interfaces → Domain → Infra → Application), validadores com `dotnet-fluent-validation`, testes com `dotnet-test`. Frontend: entidade `team` (types/service/context/hook/provider) pela `react-architecture`; modais pela `react-modal`; toasts pela `react-alert`. | ✅ |
| II | Stack fixa | Sem bibliotecas novas; EF Core como único ORM (índices únicos parciais via Fluent API `HasFilter`); Context API para estado; Fetch API nos serviços novos; Docker só via WSL. | ✅ |
| III | Case de diretórios | Arquivos novos em `Contexts/`, `Services/`, `hooks/`, `types/` com o casing exigido. | ✅ |
| IV | Convenções de código | `[JsonPropertyName]` camelCase em todos os DTOs novos (`TeamInfo`, `TeamDetail`, `TeamOverview`, `CollaboratorStatus`, `MemberPick`…); `interface` e arrow functions no frontend. | ✅ |
| V | Banco de dados | `teams`, `team_members`, `team_managers` em snake_case plural, PK `{entidade}_id` bigint identity, `fk_{pai}_{filho}`, `ClientSetNull`, timestamps sem timezone, booleans com default. Remoção lógica no lugar de `DELETE` (sem cascata). | ✅ |
| VI | Autenticação | Todos os endpoints novos com `[Authorize]`; nenhum endpoint anônimo novo (só o `GET invitations/{token}` existente ganha `teamName`). | ✅ |
| VII | Erros no backend | Controllers novos com `catch (Exception ex) { return StatusCode(500, ex.Message); }` após mapear exceções de domínio (403/409/422). | ✅ |
| VIII | Agentes especializados | Contrato da API definido aqui antes da implementação. Tarefas separadas: `dotnet-developer` (backend), `ux-designer` (telas novas **antes** do frontend), `react-developer` (frontend). A sessão principal não edita `backend/`/`frontend/`. | ✅ |
| IX | Acessibilidade | Abas com `role="tablist"` e navegação por setas; selos de situação com texto + ícone; alvos ≥ 44 px; foco preso nos modais (Radix); estados de carregamento/erro anunciados; testes `vitest-axe` nas telas novas. | ✅ |
| — | Variáveis de ambiente | Nenhuma nova. | ✅ |

**Resultado do gate (pré-pesquisa)**: aprovado, sem violações.
**Re-check pós-design (Fase 1)**: [data-model.md](./data-model.md),
[contracts/api.md](./contracts/api.md) e [contracts/ui-routes.md](./contracts/ui-routes.md)
revisados contra a tabela — nenhuma violação nova. Observação: a remoção do
`PUT members/{id}/manager` é uma quebra de contrato **interna** (único consumidor é o PWA desta
mesma entrega), coordenada pela ordem de execução abaixo.

## Project Structure

### Documentation (this feature)

```text
specs/003-equipes-gerentes/
├── plan.md              # Este arquivo
├── research.md          # Fase 0 — R-01 a R-10
├── data-model.md        # Fase 1 — tabelas novas/alteradas, objetos calculados
├── quickstart.md        # Fase 1 — migration, testes e roteiro de validação
├── contracts/
│   ├── api.md           # Fase 1 — delta da API REST
│   └── ui-routes.md     # Fase 1 — delta de rotas e telas do PWA
├── checklists/
│   └── requirements.md
└── tasks.md             # Fase 2 (/speckit.tasks — não criado aqui)
```

### Source Code (repository root)

```text
backend/
├── Pontua.DTO/
│   ├── Teams/                 # NOVO: TeamInsertInfo, TeamUpdateInfo, TeamInfo, TeamDetail,
│   │                          #   TeamMembersAddInfo, TeamManagerAddInfo, MemberPick,
│   │                          #   TeamOverview, CollaboratorStatus
│   ├── Schedules/             # ScheduleInput/ScheduleInfo + RecordsPunches
│   ├── Positions/             # PositionInfo + RecordsPunches
│   ├── Members/               # MemberInfo: −isManager/managedPositionIds, +teams/managedTeams;
│   │                          #   ManagerUpdateInfo REMOVIDO
│   ├── Companies/             # MyAccessInfo e CompanySummary novos campos
│   ├── Invitations/           # + teamId / team / teamName
│   └── Punches/               # DayRecord + RecordsPunches; OfflineSyncResult + not_allowed
├── Pontua.Infra.Interfaces/Repository/
│   ├── ITeamRepository.cs     # NOVO (equipes, colaboradores, gerentes, candidatos)
│   └── IMemberRepository.cs   # −ListManagedPositionIdsAsync/ReplaceManagedPositionsAsync
├── Pontua.Domain/
│   ├── Models/                # NOVO Team, TeamMember, TeamManager; −ManagerPosition;
│   │                          #   Member −IsManager; Schedule/ResolvedSchedule +RecordsPunches;
│   │                          #   Company +TeamsMigrationNotice; Invitation +TeamId;
│   │                          #   AccessContext: ManagedTeamIds/TeamIds
│   ├── Interfaces/            # NOVO ITeamService, ITeamOverviewService
│   ├── Services/              # NOVO TeamService, TeamOverviewService;
│   │                          #   CompanyAccessPolicy (escopo por equipe), ScheduleResolver,
│   │                          #   DayEvaluator, PunchService (rejeição sem ponto),
│   │                          #   ApprovalService (escopo/teamId/409), MemberService
│   │                          #   (troca de cargo por gerente, −SetManagerAsync, desativação),
│   │                          #   InvitationService (teamId), CompanyService (myAccess, aviso),
│   │                          #   PositionService (recordsPunches)
│   └── Validators/            # NOVO validadores de equipe; ScheduleInput condicional;
│                              #   −ManagerUpdateInfoValidator
├── Pontua.Infra/
│   ├── Context/PontuaContext.cs   # Fluent API das 3 tabelas, índices parciais, colunas novas
│   ├── Repository/TeamRepository.cs
│   └── Migrations/            # AddTeamsAndNoPunchPositions (com UPDATE do aviso antes do DROP)
├── Pontua.Application/Startup.cs  # DI de ITeamRepository/ITeamService/ITeamOverviewService
├── Pontua.API/Controllers/
│   ├── TeamsController.cs     # NOVO — rotas literais (overview, unassigned) antes de {teamId:long}
│   └── Members/Invitations/Punches/Approvals/Companies/Positions  # ajustes do contrato
└── Pontua.Tests/Domain/       # NOVO TeamServiceTests, TeamOverviewServiceTests;
                               #   ajustes em CompanyAccessPolicy, ApprovalService, PunchService,
                               #   MemberService, InvitationService, ScheduleResolver, DayEvaluator

frontend/src/
├── types/team.ts              # NOVO
├── Services/teamService.ts    # NOVO (Fetch, network-first nas leituras)
├── Contexts/TeamContext.tsx   # NOVO + registro em main.tsx
├── hooks/useTeam.ts           # NOVO; useRole.ts reescrito (hasClock, hasTeamsView, managedTeams)
├── pages/
│   ├── HomePage.tsx           # NOVO — rota "/" (abas)
│   ├── CollaboratorPunchesPage.tsx   # NOVO
│   ├── TeamsPage.tsx          # NOVO — /empresa/equipes
│   ├── TeamDetailPage.tsx     # NOVO — /empresa/equipes/:teamId
│   ├── ClockPage.tsx          # conteúdo extraído para components/ClockTabContent.tsx
│   ├── MemberDetailPage.tsx   # −modal de gestor; +equipes; troca de cargo para gerente
│   ├── PositionEditorPage.tsx # interruptor "Não registra ponto"
│   ├── InvitationsPage.tsx / InvitationPage   # equipe no convite
│   ├── ApprovalsPage.tsx      # filtro por equipe
│   └── HistoryPage.tsx        # dias "não registra ponto"
├── components/                # HomeTabs, ClockTabContent, TeamsView, TeamCard, CollaboratorRow,
│                              #   DaySituationBadge, MemberPickerModal, NoPunchNotice;
│                              #   navItems/RouteGuards ajustados
├── routes.tsx                 # rotas novas
└── i18n/pt-BR.json            # namespaces "equipes" e "inicio"; ajustes em cargos/membros/convites

docs/design/                   # ux-designer: mockups e especificação das telas novas
```

**Structure Decision**: mantém a solução .NET em `backend/` (Clean Architecture da 001) e o
PWA em `frontend/` (estrutura da 002). Nenhum projeto novo.

### Execução por agente (Princípio VIII)

| Ordem | Escopo | Agente | Depende de |
|---|---|---|---|
| 1 | Migration, entidades, repositório, services, policy, endpoints, remoção do gestor por cargo, testes xUnit | `dotnet-developer` | contrato ([api.md](./contracts/api.md)) |
| 1 (paralelo) | Mockups e especificação: tela principal com abas, `TeamsView`, pontos do colaborador, gestão de equipe, interruptor no cargo, aviso de migração, aviso de cargo sem ponto | `ux-designer` | [ui-routes.md](./contracts/ui-routes.md) |
| 2 | Entidade `team`, `HomePage`, rotas, `useRole`, ajustes de páginas, i18n, testes Vitest/axe | `react-developer` | 1 (ambos) |

O backend e o frontend devem ser publicados juntos: o PWA atual depende de `isManager` e
do `PUT members/{id}/manager`, removidos aqui.

### Fluxos-chave de design

- **Escopo do gerente** (`CompanyAccessPolicy.GetContextAsync`): carrega `ManagedTeamIds` e
  `TeamIds` do chamador (2 consultas indexadas por `member_id where removed_at is null`).
  `CanSuperviseAsync(target)` = responsável ∨ ∃ vínculo ativo de `target` em `ManagedTeamIds`.
- **Overview** (`TeamOverviewService.GetOverviewAsync`): equipes visíveis → colaboradores
  ativos (1 consulta) → `ScheduleVersions` + `member_positions` + marcações de hoje (1 consulta
  cada) → `ScheduleResolver` + `DayEvaluator` para hoje → pendências de qualquer data (1
  consulta agregada `GROUP BY member_id`) → soma por equipe (um colaborador em duas equipes
  conta nas duas).
- **Marcação** (`PunchService`): após `ScheduleResolver.Resolve(membro, dia)`, se
  `!RecordsPunches` → 422 (normal/manual) ou `not_allowed` (offline, por item).
- **Revisão concorrente** (`ApprovalService`): atualização de status condicionada a `Pending`;
  0 linhas → `ConflictException` (409).
- **Migration**: `UPDATE companies SET teams_migration_notice = true WHERE company_id IN
  (SELECT DISTINCT m.company_id FROM manager_positions mp JOIN members m …)` **antes** do
  `DROP TABLE manager_positions` e do `DROP COLUMN members.is_manager`.

## Complexity Tracking

Nenhuma violação da constituição a justificar.
