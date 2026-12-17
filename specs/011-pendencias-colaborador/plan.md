# Implementation Plan: Aviso de dias com pendência e pendências visíveis ao responsável

**Branch**: `011-pendencias-colaborador` | **Date**: 2026-12-17 | **Spec**: [spec.md](./spec.md)
**Input**: Feature specification from `specs/011-pendencias-colaborador/spec.md`

## Summary

Criar uma regra única de "dia com pendência" no domínio (`DayIssues.Classify`: aguardando aprovação >
incompleto > sem marcação, falta/incompleto só em dias anteriores a hoje) e usá-la em todas as leituras:
`DayRecord.issue` + filtro `issues` no histórico, situação `incomplete` no painel de pendências e
`pendingDays` (janela de 30 dias) na visão de equipes. No frontend, um aviso "N dias com pendência" na
primeira tela do colaborador (reusa `punches/me?filter=issues`), filtros e etiquetas com o motivo vindo do
backend, e a indicação por colaborador na visão de equipes. Corrige o defeito em que dias incompletos
nunca chegavam ao responsável (research R-01).

## Technical Context

**Language/Version**: C# 12 / .NET 8 (backend); TypeScript 5 / React 18 (frontend)
**Primary Dependencies**: ASP.NET Core, EF Core 9 + Npgsql; React Router 6, i18next, Tailwind 4
**Storage**: PostgreSQL — sem alterações de schema
**Testing**: xUnit (`Pontua.Tests`); Vitest + vitest-axe
**Target Platform**: API Linux (Kubernetes); PWA mobile-first
**Project Type**: web (backend + frontend)
**Performance Goals**: aviso visível em até 2 s após a primeira tela (SC-003); visão de equipes avalia
até 31 dias × membros, mesmo custo do painel de pendências
**Constraints**: leitura offline do aviso pelo cache existente de `punches/me`; sem dependências novas
**Scale/Scope**: 4 leituras alteradas no backend, ~6 telas/componentes no frontend

## Constitution Check

| Princípio | Situação |
|---|---|
| I. Skills de arquitetura | `DayIssues` no Domain (Services), constantes no DTO; tipos/serviços frontend seguem `react-architecture`. OK |
| II. Stack fixa | Sem pacote novo. OK |
| III. Case de diretórios | Usar pastas existentes (`Services`, `Contexts`, `Pontua.DTO/Punches`). OK |
| IV/VII. Convenções e erros | Filtros inválidos continuam 400 pelo fluxo atual. OK |
| V. Banco | Sem migration. OK |
| VI. Segurança | Regras de acesso inalteradas (FR-010); nenhuma rota nova. OK |
| VIII. Agentes | Backend → `dotnet-developer`; frontend → `react-developer`; contrato definido antes (contracts/api.md). Sem tela nova → sem passe do `ux-designer` (R-08). OK |
| IX. Acessibilidade | Aviso com texto legível, link com alvo de 44 px, etiquetas com texto; testes axe. OK |

Gate: aprovado (pré e pós-design).

## Project Structure

### Documentation (this feature)

```text
specs/011-pendencias-colaborador/
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/api.md
└── tasks.md            # /speckit.tasks
```

### Source Code

```text
backend/
├── Pontua.DTO/Punches/DayFilters.cs, DayRecord.cs, DayIssues.cs (novo)
├── Pontua.DTO/Approvals/PanelQuery.cs, PendingPanelMember.cs
├── Pontua.DTO/Teams/CollaboratorStatus.cs
├── Pontua.Domain/Services/DayIssueClassifier (DayIssues.Classify, novo), PunchService.cs (filtro + mapeamento),
│   ApprovalService.cs (situação), TeamOverviewService.cs (pendingDays)
└── Pontua.Tests/...      # testes de regra, filtro, painel e equipes

frontend/src/
├── types/punch.ts, types/approval*.ts, types/team*.ts
├── Services/punchService.ts
├── components/ClockTabContent.tsx (+ PendingDaysNotice novo), DayCard.tsx, TeamsView.tsx/CollaboratorRow.tsx
├── pages/HistoryPage.tsx (filtros), ApprovalsPage.tsx, CollaboratorPunchesPage.tsx
├── utils/dayRows.ts (remover recálculo de falta/incompleto)
└── i18n/pt-BR.json
```

**Structure Decision**: web app existente (`backend/` + `frontend/`), alterações aditivas.

## Complexity Tracking

Nenhuma violação a justificar.
