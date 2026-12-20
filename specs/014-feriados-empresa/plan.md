# Implementation Plan: Feriados da empresa (nacionais, regionais e por equipe)

**Branch**: `014-feriados-empresa` | **Date**: 2026-12-19 | **Spec**: [spec.md](spec.md)

## Summary

Cadastro de feriados por empresa (abrangência empresa, região ou equipe), regiões da empresa com
região opcional na equipe e importação dos feriados nacionais calculados no código. O feriado entra
na resolução da jornada (`ScheduleResolver`, via `ScheduleVersions`), tornando o dia "não útil" em
todos os caminhos já existentes; o dia é abonado no saldo semanal pelo `JustifiedMinutes` (R-01/R-02).

## Technical Context

**Language/Version**: C# 12 / .NET 8; TypeScript 5 / React 18
**Primary Dependencies**: as existentes (EF Core 9 + Npgsql, FluentValidation; Vite, Tailwind 4,
i18next, Radix). Nenhuma nova.
**Storage**: PostgreSQL — tabelas `regions`, `holidays`; coluna `teams.region_id` (migration
`AddCompanyHolidays`)
**Testing**: xUnit (backend); Vitest + vitest-axe (frontend)
**Target Platform**: API ASP.NET Core; PWA mobile-first
**Constraints**: precache ≤ 900 KiB (hoje ~875 KiB); telas novas fora do precache; datas no dia local
da empresa
**Scale/Scope**: ~15 feriados por ano por empresa

## Constitution Check

| Princípio | Situação |
|---|---|
| I. Skills de arquitetura | `dotnet-architecture` (entidades, repositórios, services, controller) e `react-architecture` (types/service/context/hook) |
| IV/V. Convenções e banco | snake_case, enums como inteiro, índices únicos parciais, FKs da mesma empresa |
| VI. Segurança | Gestão só do dono; validação de empresa em `regionId`/`teamId` |
| VIII. Agentes | backend `dotnet-developer`; telas novas `ux-designer` → `react-developer` |
| IX. Acessibilidade | alvos 44 px, rótulos, axe nos testes |

Sem violações.

## Project Structure

```text
backend/
├── Pontua.Domain/Models/            # Region, Holiday, HolidayScope; Team.RegionId; ResolvedSchedule.Holiday
├── Pontua.Domain/Services/          # ScheduleVersions (+HolidayCalendar), ScheduleResolver, DayEvaluator,
│                                    # HolidayService, RegionService, BrazilNationalHolidays, TeamService
├── Pontua.DTO/{Holidays,Regions}/   # DTOs do contrato; DayRecord.holiday; TeamInfo.region
├── Pontua.Infra/                    # repositórios, PontuaContext, migration AddCompanyHolidays
├── Pontua.API/Controllers/          # HolidaysController, RegionsController
└── Pontua.Tests/Domain/
frontend/src/
├── types/, Services/, Contexts/, hooks/   # holiday, region
├── pages/HolidaysPage.tsx, HolidayFormPage.tsx, RegionsPage.tsx   # fora do precache
├── components/DayCard.tsx, TeamForm/TeamDetailPage                 # feriado no dia; região na equipe
└── routes/paths.ts, i18n
```

## Complexity Tracking

Nenhuma violação a justificar.
