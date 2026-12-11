# Implementation Plan: Uma rota por página

**Branch**: `009-rotas-por-pagina` | **Date**: 2026-12-11 | **Spec**: [spec.md](./spec.md)
**Input**: Feature specification from `/specs/009-rotas-por-pagina/spec.md`

## Summary

Reestrutura as rotas do frontend para endereços em inglês, com `/login` e a tela inicial em `/app`, e
dá endereço próprio às abas da tela inicial e aos formulários que hoje abrem em modal:

1. **Módulo central de caminhos** (`routes/paths.ts`) substitui ~150 literais em ~45 arquivos (R-01).
2. **Endereços antigos** redirecionam no cliente, com tradução de parâmetros e fragmento preservado,
   num chunk fora do precache (R-02, R-03, R-08).
3. **Raiz, login e PWA**: `/` decide entre landing, `/login` e `/app`; `start_url` → `/app?source=pwa`,
   `id` do manifesto mantido (R-05).
4. **Abas** em `/app` e `/app/teams` sem remontar a tela (R-04).
5. **Formulários como páginas** com `FormPageLayout` (desenho do `ux-designer`), origem por
   `state.from` e dados pelos contextos globais (R-06); fluxo de plano/pagamento em páginas fora do
   precache, cobrança criada vira `/company/plan/payments/:id` (R-07).
6. **Backend**: links de convite, senha e e-mails nos caminhos novos (R-09).

Decisões em [research.md](./research.md) (R-01 a R-12); contrato em
[contracts/ui-routes.md](./contracts/ui-routes.md).

## Technical Context

**Language/Version**: TypeScript 5 / React 18 (frontend); C# 12 / .NET 8 (só constantes e templates)
**Primary Dependencies**: React Router 6.30.6 (`BrowserRouter` + `useRoutes`; segmento opcional `/app/:tab?`), vite-plugin-pwa, i18next, Radix Dialog (só para confirmações), sonner — **nenhum pacote novo**
**Storage**: N/A (sem banco); navegador: `pontua:returnTo` (sessionStorage) e `pontua:planIntent` (localStorage) passam pelo tradutor de legados ao serem lidos
**Testing**: Vitest + Testing Library + vitest-axe (paths, legacy, matriz de acesso, páginas de formulário, guarda de literais antigos); xUnit (URLs de e-mail/convite/senha); roteiro manual ([quickstart.md](./quickstart.md))
**Target Platform**: PWA mobile-first servido pelo nginx (fallback SPA genérico) no k8s; API inalterada
**Project Type**: web app (frontend React + ajuste pontual do backend)
**Performance Goals**: abertura das páginas sem piora perceptível (SC-006); redirecionamento de legado num único salto (`replace`)
**Constraints**: precache ≤ 900 KiB com folga atual de ~1,8 KiB (R-08); plano/pagamento fora do precache; nada de cartão em URL/estado de navegação; neutralidade da 008; WCAG 2.1 AA; manifesto com o mesmo `id`
**Scale/Scope**: 32 rotas renomeadas, 2 rotas de aba, 13 rotas de formulário novas, 30 regras de legado; ~45 arquivos de produção e 44 de teste no frontend; 2 constantes + 9 templates (18 arquivos) e 6 testes no backend; 7 modais viram páginas

Nenhum NEEDS CLARIFICATION pendente (Q1–Q3 da spec resolvidas).

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

Avaliado contra a constituição **v1.4.0**.

| # | Princípio | Avaliação | Status |
|---|---|---|---|
| I | Skills obrigatórias | Sem entidade nova. Páginas seguem a `react-architecture` (contextos existentes, sem estado de formulário em Context); confirmações continuam pela `react-modal`; avisos pela `react-alert`; PWA pela `react-pwa` (manifesto, atalho). Backend: só constantes/templates (`dotnet-architecture` não muda estrutura). | ✅ |
| II | Stack fixa | Nenhum pacote novo; React Router 6 já em uso. | ✅ |
| III | Case de diretórios | Nova pasta `frontend/src/routes/` (minúscula, como `pages/`, `hooks/`); arquivos `paths.ts`, `legacy.ts`; páginas em `pages/` com PascalCase. Atenção ao conflito com `routes.tsx` (arquivo) × `routes/` (pasta): o arquivo vira `routes/index.tsx` ou continua `routes.tsx` importando de `./routes/paths` — decidido no `react-developer` sem casing divergente. | ✅ |
| IV | Convenções | `interface` no TS, arrow functions, constantes em `paths.ts`. | ✅ |
| V | Banco | N/A. | ✅ |
| VI | Autenticação e segurança | Guardas inalteradas, só destinos novos; `state.from` só aceita caminho interno (sem open redirect); nenhum endpoint novo; dados de cartão fora da URL e do `state`. | ✅ |
| VII | Erros no backend | N/A (sem endpoint novo). | ✅ |
| VIII | Agentes | `ux-designer` (página de formulário e páginas de plano/pagamento) **antes** do `react-developer`; `dotnet-developer` para links do backend; `analyst` para `docs/ROUTES.md`; sessão principal só em `specs/`. Contrato de rotas definido antes (este plano). | ✅ |
| IX | Acessibilidade | Título e foco no `h1` por página (`PageHeader`); abas mantêm o `tablist` e o foco na aba; páginas de formulário com "Voltar" alcançável por teclado, rótulos e alvos de 44 px; erros anunciados como hoje. | ✅ |
| — | Variáveis | Nenhuma nova. | ✅ |

**Resultado do gate (pré-pesquisa)**: aprovado, sem justificativas.
**Re-check pós-design (Fase 1)**: [data-model.md](./data-model.md) e
[contracts/ui-routes.md](./contracts/ui-routes.md) revisados — sem novas violações. Mudança
incompatível com o PWA publicado: endereços mudam, mas os antigos redirecionam (R-02) e o `id` do
manifesto é mantido; backend e frontend sobem na mesma pipeline (R-09).

## Project Structure

### Documentation (this feature)

```text
specs/009-rotas-por-pagina/
├── plan.md              # Este arquivo
├── research.md          # Fase 0 — R-01 a R-12
├── data-model.md        # Fase 1 — estruturas de rota (sem banco)
├── quickstart.md        # Fase 1 — testes e roteiro manual
├── contracts/
│   └── ui-routes.md     # Fase 1 — rotas, equivalência dos antigos, PWA, links do servidor
├── checklists/requirements.md
└── tasks.md             # Fase 2 (/speckit.tasks)
```

### Source Code (repository root)

```text
frontend/
├── vite.config.ts                     # start_url /app?source=pwa, atalho /app?action=punch, ONLINE_ONLY_PAGES e PAYMENT_MODULES ampliados
├── scripts/check-pwa-build.mjs        # valores novos do manifesto; teto 900 KiB inalterado
└── src/
    ├── routes/
    │   ├── paths.ts                   # NOVO — rotas e parâmetros (fonte única)
    │   ├── legacy.ts                  # NOVO — tabela antigo→novo + translateLegacyPath (chunk fora do precache)
    │   └── LegacyRedirect.tsx         # NOVO — aplica a tradução com replace, preservando hash/state
    ├── routes.tsx                     # árvore nova (+ rotas antigas → LegacyRedirect lazy)
    ├── components/
    │   ├── RouteGuards.tsx            # destinos /login, /app, /welcome; raiz
    │   ├── FormPageLayout.tsx         # NOVO — moldura das páginas de formulário (ux-designer)
    │   ├── HomeTabs.tsx, navItems.ts, AppShell.tsx, SideNav.tsx, BottomNav.tsx, CompanyBlockedBanner.tsx, …
    │   ├── ManualPunchForm.tsx, TeamForm.tsx, MemberPicker.tsx, ChangePositionForm.tsx,
    │   │   NewInvitationForm.tsx       # corpos extraídos dos modais (modais removidos)
    │   └── PlanChangeFlow.tsx, PlanBillingBlocks.tsx, PaymentsList.tsx   # sem modais de formulário
    ├── pages/
    │   ├── HomePage.tsx               # aba pelo caminho (/app/:tab?)
    │   ├── ManualPunchPage.tsx, TeamFormPage.tsx, TeamMembersPickerPage.tsx,
    │   │   ChangePositionPage.tsx, NewInvitationPage.tsx                    # NOVAS (precache)
    │   └── PlanChangePage.tsx, PlanPayShortcut.tsx, PlanPaymentPage.tsx,
    │       BillingProfilePage.tsx, PaymentMethodPage.tsx                    # NOVAS (fora do precache, BillingProvider)
    ├── Services/authSession.ts        # resolvePostLoginPath → /app; returnTo traduzido
    ├── utils/plan.ts, planIntent.ts, invite.ts   # via paths; invite aceita /convite/ e /invite/
    ├── i18n/                          # textos que citam endereços (ex.: cadastro.pt-BR.json "pontua.app/convite/…")
    └── **/__tests__/                  # 44 arquivos migrados para paths + testes novos

backend/
├── Pontua.Domain/Services/InvitationService.cs        # INVITE_PATH = "/invite/"
├── Pontua.Domain/Services/PasswordResetService.cs     # RESET_PATH = "/reset-password#token="
├── Pontua.Infra/EmailTemplates/*.html|*.txt           # /company/plan, /login, /forgot-password
└── Pontua.Tests/…                                      # 6 arquivos de teste com URLs

docs/
├── ROUTES.md                         # NOVO (analyst) — mapa e equivalência
└── design/components.md, screens/, emails/   # FormPageLayout + hrefs novos (ux-designer)
```

**Structure Decision**: web app existente; a mudança é concentrada no frontend (roteamento, páginas e
testes), com um ajuste pequeno e independente no backend e documentação/design em paralelo.

## Ordem de entrega (para `/speckit.tasks`)

1. `ux-designer`: `FormPageLayout` + páginas de plano/pagamento em página cheia (bloqueia a US4).
2. `react-developer` — fundação: `paths.ts`, `legacy.ts`, `LegacyRedirect`, árvore de rotas nova,
   guardas, raiz, login, PWA, migração dos literais e testes (US1 + US2, MVP).
3. `dotnet-developer` (paralelo à etapa 2): links do servidor (US2).
4. `react-developer`: abas `/app/teams` (US3).
5. `react-developer`: formulários como páginas, um por vez; plano/pagamento por último (US4).
6. `analyst` e `ux-designer`: `docs/ROUTES.md` e hrefs de `docs/design`.
7. Verificação: testes, build, `check:pwa`, busca de regressão, roteiro manual.

## Complexity Tracking

Nenhuma violação constitucional.

Riscos registrados:
- **Folga do precache (~1,8 KiB)**: mitigado pelo chunk de legados fora do precache e por medir a cada
  etapa (R-08); se estourar, reportar antes de qualquer outra medida (teto não muda).
- **`PlanChangeModal` (1399 linhas)** é o maior acoplamento com a página de origem; fica por último na
  US4 e mantém os passos internos em estado local (R-07).
- **Volume de testes** (44 arquivos): migração mecânica para `paths`, feita junto da fundação para o
  CI não ficar vermelho entre etapas.
