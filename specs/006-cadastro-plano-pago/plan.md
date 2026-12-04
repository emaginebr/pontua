# Implementation Plan: Cadastro já contratando um plano pago

**Branch**: `006-cadastro-plano-pago` | **Date**: 2026-12-03 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `/specs/006-cadastro-plano-pago/spec.md`

## Summary

Levar o plano escolhido na landing até o pagamento: os botões dos planos passam o plano e a
periodicidade para o cadastro; a escolha vira uma "intenção de compra" no navegador (24 h) que
atravessa cadastro, login com Google e "Já tenho conta"; uma rota resolvedora (`/contratar`) leva à
criação da empresa ou à empresa existente; e a página do plano abre o modal de contratação da 005
já no plano escolhido, em modo boas-vindas ("Pagar depois", "Começar a usar"). Avisos na Home
retomam pagamento pendente ou contratação adiada. Backend: só um campo de leitura
(`CompanyPlanSummary.pendingPayment`) para a Home saber da pendência sem chamar o Asaas.

## Technical Context

**Language/Version**: C# 12 / .NET 8 (backend); TypeScript 5 / React 18 (frontend)
**Primary Dependencies**: as já existentes — ASP.NET Core, EF Core 9 + Npgsql; Vite 6, React Router 6,
i18next, Tailwind 4, Radix Dialog, vite-plugin-pwa. Nenhuma dependência nova.
**Storage**: PostgreSQL sem mudança de esquema; `localStorage` `pontua:planIntent` no navegador
**Testing**: xUnit (backend, `PONTUA_TEST_DB` para integração); Vitest + Testing Library + vitest-axe
**Target Platform**: PWA mobile-first (navegador) + API no k8s
**Project Type**: web application (backend/ + frontend/)
**Performance Goals**: SC-001 — landing → empresa no plano pago em ≤ 5 min; Home sem chamada extra
**Constraints**: nenhuma regra de cobrança nova (reuso do `PlanChangeModal`/005); precache do PWA
≤ 900 KiB (hoje 890 KiB → código novo do onboarding fora do precache ou enxuto); WCAG 2.1 AA
**Scale/Scope**: 1 rota nova, 1 componente de aviso, 1 cartão-resumo, ajustes em 6 páginas; 1 campo
de DTO no backend

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Princípio | Situação |
|---|---|
| I. Skills de arquitetura | Sem entidade nova. Backend: ajuste de DTO/serviço seguindo `dotnet-architecture`. Frontend: intenção como util/hook (sem Context novo — estado local do navegador); se virar contexto, seguir `react-architecture`. ✅ |
| II. Stack fixa | Nenhuma dependência nova. ✅ |
| III. Case sensitivity | Arquivos novos seguem as pastas existentes (`Services/`, `Contexts/`, `pages/`, `components/`). ✅ |
| IV. Convenções de código | DTO `CompanyPlanSummary` + classe `PendingPaymentSummaryInfo`; camelCase no JSON. ✅ |
| V. Banco | Sem migration. ✅ |
| VI. Segurança | `pendingPayment` só para o responsável (mesma regra de visibilidade da 005); intenção sem dado pessoal; parâmetros de URL validados por lista fechada. ✅ |
| VII. Erros backend | Sem fluxo de erro novo. ✅ |
| VIII. Agentes | `ux-designer` (cartão "Plano escolhido", `/contratar`, modo boas-vindas do modal, `PlanIntentNotice`) → `react-developer`; `dotnet-developer` para o campo do DTO; contrato em `contracts/api.md` definido antes. ✅ |
| IX. Acessibilidade | Cartão-resumo, lista de empresas e aviso com semântica nativa, foco, `aria-live` e alvos de 44 px; verificado com vitest-axe e na revisão do `ux-designer`. ✅ |

**Pós-design**: sem violações; Complexity Tracking vazio.

## Project Structure

### Documentation (this feature)

```text
specs/006-cadastro-plano-pago/
├── plan.md
├── research.md          # R-01..R-08
├── data-model.md        # intenção no navegador + CompanyPlanSummary.pendingPayment
├── quickstart.md        # testes + roteiro 1–16
├── contracts/
│   ├── api.md           # delta: pendingPayment no resumo do plano
│   └── ui-routes.md     # rotas e parâmetros
└── tasks.md             # /speckit.tasks
```

### Source Code (repository root)

```text
backend/
├── Pontua.DTO/Plans/CompanyPlanSummary.cs            # + PendingPayment
├── Pontua.DTO/Plans/PendingPaymentSummaryInfo.cs     # novo { Plan, BillingPeriod, Status }
├── Pontua.Domain/Services/(CompanyService|SubscriptionService)…  # monta o campo p/ o responsável
├── Pontua.Infra/Repository/BillingRepository.cs      # consulta da cobrança contract/change aberta
└── Pontua.Tests/…                                    # responsável x membro, renovação fora

frontend/src/
├── utils/planIntent.ts                 # ler/gravar/expirar/validar a intenção (R-02)
├── hooks/usePlanIntent.ts              # estado reativo da intenção
├── Services/authSession.ts             # resolvePostLoginPath → /contratar com intenção (R-03)
├── components/landing/PricingSection.tsx, PlanCard.tsx   # links com ?plano&periodo (R-01)
├── components/ChosenPlanCard.tsx       # cartão "Plano escolhido" (R-07)
├── components/PlanIntentNotice.tsx     # avisos pendente/adiado (R-05)
├── components/PlanChangeModal.tsx      # modo boas-vindas (R-04)
├── pages/RegisterPage.tsx, LoginPage.tsx, WelcomePage.tsx, NewCompanyPage.tsx, InvitePage.tsx
├── pages/ContractPlanPage.tsx          # nova rota /contratar
├── pages/PlanPage.tsx                  # parâmetro ?contratar&origem
├── pages/HomePage.tsx, CompanyPage.tsx # PlanIntentNotice
├── types/company.ts                    # pendingPayment no resumo
├── routes.tsx                          # /contratar
└── i18n/…                              # textos novos
docs/design/                            # ux-designer: specs/mockups das telas acima
```

**Structure Decision**: web application existente (`backend/` + `frontend/`); a maior parte é
frontend, com um único ajuste de leitura no backend.

## Complexity Tracking

Nenhuma violação.
