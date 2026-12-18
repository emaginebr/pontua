# Implementation Plan: Justificativa parcial do dia

**Branch**: `013-justificativa-parcial` | **Date**: 2026-12-18 | **Spec**: [spec.md](./spec.md)
**Input**: Feature specification from `specs/013-justificativa-parcial/spec.md`

## Summary

Estender a justificativa da 012 com um intervalo opcional (`startTime`/`endTime`). Parcial aprovada
reduz o previsto do dia pela duração (mín. 0) sem tirar "Sem marcação"/"Incompleto"; dia inteiro
continua como na 012. Backend: duas colunas + check constraint, regra no `DayEvaluator`, DTOs e
validação. Frontend: escolha "Dia inteiro | Parte do dia" no `JustifyDayModal` e exibição do horário.

## Technical Context

**Language/Version**: C# 12 / .NET 8; TypeScript 5 / React 18
**Primary Dependencies**: existentes (EF Core 9 + Npgsql, FluentValidation; Vite, Tailwind 4, i18next)
**Storage**: PostgreSQL — `day_justifications` ganha `start_time`, `end_time` (migration aditiva)
**Testing**: xUnit (backend); Vitest + vitest-axe (frontend)
**Target Platform**: API Linux (k8s) + PWA mobile-first
**Project Type**: web (backend + frontend)
**Performance Goals**: sem consultas novas (justificativas já carregadas em lote na 012)
**Constraints**: precache do PWA ≤ 900 KiB (hoje ~895 KiB); contrato aditivo
**Scale/Scope**: 1 entidade estendida, 2 DTOs, 1 regra de cálculo, 1 modal e exibição

## Constitution Check

- I (skills de arquitetura): segue `dotnet-architecture`/`react-architecture` — ✓
- IV/V (convenções, banco snake_case, UTC; horário local só para `time` do dia, como `work_date`) — ✓
- VI (segurança): permissões da 012 inalteradas — ✓
- VIII (agentes): backend `dotnet-developer`; frontend `react-developer`. Sem `ux-designer`: não há
  tela nova, só dois campos no modal existente e texto na etiqueta, dentro da §22 (research R-04) — ✓
- IX (acessibilidade): campos com rótulo, erro associado, alvos 44 px — ✓

Pós-design: sem violações.

## Project Structure

```text
specs/013-justificativa-parcial/
├── plan.md, research.md, data-model.md, quickstart.md, contracts/api.md, tasks.md

backend/
├── Pontua.Domain/Models/DayJustification.cs        # StartTime/EndTime, IsPartial, PartialMinutes
├── Pontua.Domain/Services/DayEvaluator.cs          # abono parcial (R-02)
├── Pontua.Domain/Services/JustificationMapper.cs   # campos novos
├── Pontua.Domain/Validators/DayJustificationInsertInfoValidator.cs
├── Pontua.Domain/Services/DayJustificationService.cs
├── Pontua.DTO/Justifications/*.cs
├── Pontua.Infra/Context/PontuaContext.cs + Migrations/*_AddPartialJustification.cs
└── Pontua.Tests/Domain/*

frontend/src/
├── types/justification.ts, utils/justification.ts
├── components/JustifyDayModal.tsx, components/DayCard.tsx, pages/ApprovalsPage.tsx
└── i18n/pt-BR.json, i18n/justificativa.pt-BR.json
```

**Structure Decision**: estende a estrutura da 012; nada novo de arquitetura.

## Complexity Tracking

Sem violações a justificar.
