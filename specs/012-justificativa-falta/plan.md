# Implementation Plan: Justificativa de falta (dispensa, feriado e justificativa médica)

**Branch**: `012-justificativa-falta` | **Date**: 2026-12-17 | **Spec**: [spec.md](spec.md)

## Summary

Nova entidade de justificativa por dia de um colaborador (tipos Dispensa, Feriado, Justificativa
médica). Responsável registra já aprovada; colaborador pede e aguarda aprovação no painel de
pendências. A justificativa aprovada zera o previsto do dia e tira falta/incompleto em todas as
leituras, porque a regra entra no `DayEvaluator` (fonte única do dia) e a 011 (`DayIssueClassifier`)
herda o efeito.

## Technical Context

- **Backend**: C# 12 / .NET 8, EF Core 9 + Npgsql, FluentValidation (skill `dotnet-architecture`).
  Uma migration (`day_justifications`). Sem pacote novo.
- **Frontend**: React 18 + TS, Tailwind 4, i18next, Radix Dialog (skill `react-modal`), sonner; vitest +
  vitest-axe. Sem dependência nova.
- **Testes**: xUnit (`Pontua.Tests`) e vitest.
- **Restrições**: offline — leitura do histórico em cache mostra a justificativa já carregada; registrar
  e decidir exigem rede (ações desabilitadas offline, como as demais de gestão). Precache do PWA abaixo
  do teto de 900 KiB (`npm run check:pwa`) — telas/modais novos só com rede ficam fora do precache
  (padrão `lazyModals`/`ONLINE_ONLY_PAGES`).

## Constitution Check

- I (skills de arquitetura): entidade nova segue `dotnet-architecture` e `react-architecture`. ✓
- IV/V (convenções, PostgreSQL): snake_case, UTC sem tz, índice único parcial. ✓
- VI (segurança): autorização pela política existente de supervisão; colaborador só age sobre si. ✓
- VII (erros): 400/403/404/409 no `ErrorResult` existente. ✓
- VIII (agentes): backend → `dotnet-developer`; telas novas → `ux-designer` e depois `react-developer`;
  contrato fixado em `contracts/api.md` antes. ✓
- IX (acessibilidade): alvos de 44 px, rótulos, foco, contraste — via especificação do `ux-designer`. ✓

Sem violações; reavaliado após o desenho: sem mudança.

## Project Structure

```text
backend/
  Pontua.Domain/Models/DayJustification.cs            (novo)
  Pontua.Domain/Enums/JustificationType.cs, JustificationStatus.cs (novos)
  Pontua.Domain/Models/DayEvaluation.cs                (+Justification)
  Pontua.Domain/Services/DayEvaluator.cs               (efeito R-01)
  Pontua.Domain/Services/DayJustificationService.cs    (novo: registrar, decidir, cancelar/remover)
  Pontua.Domain/Services/{MemberDays,PunchService,ApprovalService,TeamOverviewService,SummaryService}.cs
  Pontua.Domain/Validators/DayJustificationInsertInfoValidator.cs (novo)
  Pontua.DTO/Justifications/*.cs                       (novo)
  Pontua.DTO/Punches/DayRecord.cs, Approvals/PendingPanelMember.cs (+justification)
  Pontua.Infra.Interfaces/Repository/IDayJustificationRepository.cs (novo)
  Pontua.Infra/Repository/DayJustificationRepository.cs (novo), Context/PontuaContext.cs, Migrations/
  Pontua.API/Controllers/JustificationsController.cs   (novo)
  Pontua.Application (DI)
  Pontua.Tests/...
frontend/src/
  types/justification.ts, Services/justificationService.ts (novos; padrão react-architecture)
  types/punch.ts, types/approval.ts                    (+justification)
  components/JustifyDayModal.tsx (novo), DayCard.tsx, utils/dayRows.ts
  pages/HistoryPage.tsx, CollaboratorPunchesPage.tsx, ApprovalsPage.tsx, Contexts/ApprovalContext.tsx
  i18n/pt-BR.json
docs/design/components.md (§ nova), docs/design/screens/justify-012.html
```

## Phases

- Phase 0: [research.md](research.md). Phase 1: [data-model.md](data-model.md),
  [contracts/api.md](contracts/api.md), [quickstart.md](quickstart.md).
- Execução: backend e design em paralelo (contrato fixo); frontend depois do design.
