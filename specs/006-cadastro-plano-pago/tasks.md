# Tasks: Cadastro já contratando um plano pago

**Input**: Design documents from `/specs/006-cadastro-plano-pago/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/api.md, contracts/ui-routes.md, quickstart.md

**Tests**: incluídos — o projeto exige testes de backend (xUnit) e de frontend (Vitest + vitest-axe)
para cada mudança (constituição, Fluxo de Desenvolvimento).

**Agentes** (Princípio VIII): 🎨 `ux-designer` · 🟣 `dotnet-developer` · ⚛️ `react-developer` ·
📄 sessão principal (specs/homologação) · 🚢 `devops-engineer`.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: pode rodar em paralelo (arquivos diferentes, sem dependência pendente)
- **[Story]**: US1, US2, US3 (spec.md)

## Path Conventions

`backend/Pontua.*/…`, `frontend/src/…`, `docs/design/…` (web application, plan.md).

---

## Phase 1: Setup

Sem setup: nenhuma dependência, variável de ambiente ou migration nova.

---

## Phase 2: Foundational (bloqueia todas as histórias)

### 2a. Design 🎨

- [X] T001 🎨 Especificar em `docs/design/components.md` (§16 "Cadastro com plano — feature 006"): `ChosenPlanCard` (cadastro e login: nome, periodicidade, preço; "Trocar plano" e "Seguir no Grátis"), indicação do plano em `/empresas/nova`, página `/contratar` (lista de empresas de que a pessoa é responsável, estado vazio/carregando), modo boas-vindas do `PlanChangeModal` (título, "Pagar depois", "Começar a usar") e `PlanIntentNotice` (variantes "pagamento pendente" e "contratação adiada" com "Dispensar"; prioridade abaixo do `CompanyBlockedBanner`), com estados padrão/foco/carregando/erro, conforme `specs/006-cadastro-plano-pago/contracts/ui-routes.md`
- [X] T002 🎨 Criar `docs/design/screens/signup-plan.html` (360 px e 1280 px): landing → cadastro com plano → nova empresa com plano → modal em modo boas-vindas (PIX, boleto, cartão, confirmado, recusado) → Home com cada variante do aviso; `/contratar` com 2 empresas; registrar em `docs/design/screens/index.html` e contraste em `docs/design/REVIEW.md` (depende de T001)

### 2b. Backend 🟣 (contrato em contracts/api.md)

- [X] T003 🟣 `backend/Pontua.DTO/Plans/PendingPaymentSummaryInfo.cs` (`Plan`, `BillingPeriod`, `Status`, camelCase) e `CompanyPlanSummary.PendingPayment` (nullable) em `backend/Pontua.DTO/Plans/CompanyPlanSummary.cs`; consulta da cobrança `Contract`/`Change` mais recente em `Pending`/`Overdue` por empresa em `backend/Pontua.Infra.Interfaces/Repository/IBillingRepository.cs` + `backend/Pontua.Infra/Repository/BillingRepository.cs` (uma consulta indexada; para a listagem de empresas, em lote por ids); preencher no serviço que monta o resumo (`GET /api/companies` e `GET /api/companies/{id}`) **só quando o usuário é o responsável**, `null` para os demais e para renovação; sem chamar o Asaas
- [X] T004 [P] 🟣 Testes em `backend/Pontua.Tests/Domain/` (arquivo do serviço que monta o resumo): responsável com cobrança de contratação pendente → preenchido; vencida (`overdue`) → preenchido; confirmada/cancelada → `null`; membro não responsável → `null`; renovação pendente → `null`; lista de empresas com várias empresas sem N+1 (depende de T003)

### 2c. Frontend ⚛️ (base compartilhada)

- [X] T005 ⚛️ `frontend/src/utils/planIntent.ts`: `readPlanIntent()`, `savePlanIntent({plan, period})`, `attachCompany(companyId)`, `markDeferred()`, `clearPlanIntent()`, `parsePlanParams(searchParams)` (aceita só `team|business|unlimited` e `mensal|anual`), expiração de 24 h sem `companyId`, JSON inválido tolerado, chave `pontua:planIntent` em `localStorage` (data-model.md); hook `frontend/src/hooks/usePlanIntent.ts` reativo (evento `storage` + atualização local); testes `frontend/src/utils/__tests__/planIntent.test.ts`
- [X] T006 [P] ⚛️ Tipo `pendingPayment: { plan; billingPeriod; status } | null` em `CompanyPlanSummary` (`frontend/src/types/plan.ts` ou `types/company.ts`, onde o resumo estiver) e fixtures de teste que usam o resumo

**Checkpoint**: design aprovado, contrato do backend pronto, util de intenção testado.

---

## Phase 3: User Story 1 - Cadastrar, pagar e começar no plano escolhido (Priority: P1) 🎯 MVP

**Goal**: plano escolhido na landing → cadastro → empresa → pagamento → app no plano pago.

**Independent Test**: landing sem sessão → Equipe mensal → cadastro novo → empresa → PIX (sandbox) →
app abre com a empresa no Equipe mensal sem visitar a página do plano (quickstart 1–5, 13–14).

### Tests for User Story 1 ⚛️

- [X] T007 [P] [US1] ⚛️ `frontend/src/pages/__tests__/RegisterPage.test.tsx` e `LoginPage.test.tsx`: `?plano=business&periodo=anual` grava a intenção e mostra o `ChosenPlanCard` com o preço de `PUBLIC_PLANS`; "Seguir no Grátis" remove; parâmetro inválido ignorado; "Já tenho conta"/"Criar conta" preservam a query; axe sem violações
- [X] T008 [P] [US1] ⚛️ `frontend/src/Services/__tests__/authSession.test.ts`: com intenção → `/contratar`; convite pendente tem prioridade e limpa a intenção; sem intenção → comportamento atual
- [X] T009 [P] [US1] ⚛️ `frontend/src/pages/__tests__/ContractPlanPage.test.tsx` e `NewCompanyPage.test.tsx`: sem empresa própria → `/empresas/nova`; uma → seleciona e navega para `/empresa/plano?contratar=…&origem=cadastro`; sem intenção → `/`; criar empresa com intenção → navega para a contratação e grava `companyId`
- [X] T010 [P] [US1] ⚛️ `frontend/src/pages/__tests__/PlanPage.test.tsx` e `frontend/src/components/__tests__/PlanChangeModal.test.tsx`: `?contratar=team&periodo=mensal` abre o modal no plano; plano igual/inferior não abre e limpa a intenção; `origem=cadastro` mostra "Pagar depois" e, confirmado, "Começar a usar" → `/`; cobrança gerada (`pending`) ou `applied` limpa a intenção; parâmetros removidos da URL

### Implementation for User Story 1

- [X] T011 [P] [US1] ⚛️ Landing: `frontend/src/components/landing/PricingSection.tsx` e a variante pública de `frontend/src/components/PlanCard.tsx` montam `to` = `/cadastro?plano=<code>&periodo=<mensal|anual>` para planos pagos (período atual do toggle) e `/cadastro` para o Grátis; atualizar `frontend/src/pages/__tests__/LandingPage.test.tsx`
- [X] T012 [US1] ⚛️ `frontend/src/components/ChosenPlanCard.tsx` (T001) e uso em `frontend/src/pages/RegisterPage.tsx` e `frontend/src/pages/LoginPage.tsx`: ler `?plano&periodo` → `savePlanIntent`; mostrar o cartão a partir da intenção (também quando vier só do storage); "Trocar plano" → `/#planos`; "Seguir no Grátis" → `clearPlanIntent`; links entre cadastro e login preservam a query; vale para e-mail/senha e Google (depende de T005)
- [X] T013 [US1] ⚛️ `resolvePostLoginPath` em `frontend/src/Services/authSession.ts`: convite pendente → limpa a intenção e segue o convite; intenção válida → `/contratar`; `frontend/src/pages/InvitePage.tsx` limpa a intenção ao abrir (depende de T005)
- [X] T014 [US1] ⚛️ Nova página `frontend/src/pages/ContractPlanPage.tsx` + rota `/contratar` em `frontend/src/routes.tsx` (autenticada, sem exigir empresa, carregamento preguiçoso fora do precache): aguarda a lista de empresas; 0 empresas com `isOwner` → `/empresas/nova`; 1 → seleciona a empresa, `attachCompany` e vai para `/empresa/plano?contratar=<code>&periodo=<p>&origem=cadastro`; sem intenção → `/`; `frontend/src/pages/WelcomePage.tsx` redireciona para `/contratar` quando há intenção (depende de T005, T001)
- [X] T015 [US1] ⚛️ `frontend/src/pages/NewCompanyPage.tsx`: com intenção paga, mostra o plano escolhido (T001); após `createCompany`, `attachCompany(id)`, seleciona a empresa e navega para `/empresa/plano?contratar=<code>&periodo=<p>&origem=cadastro` em vez de `/` (depende de T005)
- [X] T016 [US1] ⚛️ `frontend/src/pages/PlanPage.tsx`: parâmetro `contratar` (+`periodo`, `origem`) — só responsável; se o plano é superior ao atual, abre o `PlanChangeModal` no plano/periodicidade; senão limpa a intenção e só mostra a página (FR-012); remove os parâmetros da URL. `frontend/src/components/PlanChangeModal.tsx`: prop `welcome` (modo boas-vindas — título de conclusão do cadastro, "Pagar depois", "Começar a usar" → `/`); ao obter `pending` ou `applied`, `clearPlanIntent` (depende de T005, T001)
- [X] T017 [US1] ⚛️ i18n dos textos novos (cadastro/login, `/contratar`, nova empresa, modal boas-vindas) em `frontend/src/i18n/` (arquivo do domínio, carregado sob demanda se fora do precache), seguindo o vocabulário do `ux-designer`

**Checkpoint**: US1 funcional e testável sozinha (quickstart 1–5, 13–14).

---

## Phase 4: User Story 2 - Pagamento que demora ou que fica para depois (Priority: P2)

**Goal**: quem não paga na hora entra no Grátis e retoma o pagamento/contratação em 1 toque.

**Independent Test**: cadastro com plano pago → boleto → app no Grátis com aviso "pagamento pendente"
→ abre o boleto → pagar no painel → plano muda e o aviso some; "Pagar depois" → aviso "continuar
contratação" → reabre o modal; "Dispensar" remove (quickstart 6–8, 15).

### Tests for User Story 2 ⚛️

- [X] T018 [P] [US2] ⚛️ `frontend/src/components/__tests__/PlanIntentNotice.test.tsx`: responsável com `plan.pendingPayment` → variante pendente com link `/empresa/plano?pagar=1`; sem pendência e intenção adiada da empresa atual → variante "continuar" com link `?contratar…` e "Dispensar" que limpa; empresa bloqueada → não renderiza; membro → não renderiza; plano atual já é o escolhido → não renderiza e limpa; anúncio para leitor de tela; axe sem violações
- [X] T019 [P] [US2] ⚛️ `frontend/src/components/__tests__/PlanChangeModal.test.tsx` (modo boas-vindas): "Pagar depois" antes de gerar cobrança → `markDeferred` e navega para `/`; boleto gerado → ação "Ir para o app"; cartão recusado → nova tentativa e "Pagar depois" disponíveis; serviço indisponível → mensagem e "Pagar depois"

### Implementation for User Story 2

- [X] T020 [US2] ⚛️ `frontend/src/components/PlanIntentNotice.tsx` (T001) usando `plan.pendingPayment` (T006) e `usePlanIntent` (T005); exibir em `frontend/src/pages/HomePage.tsx` e `frontend/src/pages/CompanyPage.tsx` abaixo/em vez do `CompanyBlockedBanner` conforme prioridade; recarregar o resumo da empresa ao voltar do modal para refletir a confirmação
- [X] T021 [US2] ⚛️ `frontend/src/components/PlanChangeModal.tsx` modo boas-vindas, casos de saída: "Pagar depois"/fechar sem cobrança → `markDeferred` + `/`; com cobrança pendente (PIX/boleto/cartão aguardando) → ação "Ir para o app" (o aviso pendente cobre a retomada); recusa e indisponibilidade mantêm "Pagar depois" (depende de T016)
- [X] T022 [US2] ⚛️ i18n do `PlanIntentNotice` e dos novos estados do modal em `frontend/src/i18n/`

**Checkpoint**: US1 + US2 funcionais (quickstart 1–8, 13–15).

---

## Phase 5: User Story 3 - Quem já tem conta escolhe um plano na landing (Priority: P3)

**Goal**: conta existente entra a partir de um plano e cai na contratação da sua empresa.

**Independent Test**: conta responsável por 1 empresa no Grátis, deslogada → Equipe na landing →
"Já tenho conta" → entrar → modal do Equipe para a empresa; com 2 empresas, escolhe antes
(quickstart 9–12).

### Tests for User Story 3 ⚛️

- [X] T023 [P] [US3] ⚛️ `frontend/src/pages/__tests__/ContractPlanPage.test.tsx`: várias empresas com `isOwner` → lista só essas, escolha leva à contratação com `attachCompany`; só colaborador (nenhuma `isOwner`) → `/empresas/nova`; teclado/axe na lista

### Implementation for User Story 3

- [X] T024 [US3] ⚛️ `frontend/src/pages/ContractPlanPage.tsx`: lista de escolha da empresa (T001) quando há mais de uma empresa com `isOwner`; ao escolher, seleciona a empresa no `CompanyContext`, `attachCompany` e navega para `/empresa/plano?contratar=…&origem=cadastro`; empresa já no plano escolhido ou acima segue para a página do plano (tratado em T016)

**Checkpoint**: todas as histórias funcionais (quickstart 1–16).

---

## Phase 6: Polish & Cross-Cutting

- [X] T025 ⚛️ Verificar `npm run lint`, `npm run test`, `npm run build` e `npm run check:pwa` (precache ≤ 900 KiB; `ContractPlanPage` e textos novos fora do precache se necessário)
- [X] T026 🟣 `cd backend && dotnet build` e `dotnet test Pontua.Tests/Pontua.Tests.csproj` com `PONTUA_TEST_DB` (todos aprovados)
- [X] T027 🎨 Revisão visual e de acessibilidade das telas implementadas contra `docs/design/screens/signup-plan.html`, registrada em `docs/design/REVIEW.md` (correções obrigatórias viram tarefas para o ⚛️)
- [ ] T028 📄 (API + smoke feitos; roteiro manual no navegador pendente) Reconstruir a homologação (`MSYS_NO_PATHCONV=1 wsl --cd /mnt/c/repos/pontua -e docker compose up -d --build api frontend`) e executar `specs/006-cadastro-plano-pago/quickstart.md` 1–16 contra o Asaas Sandbox, registrando o resultado no quickstart
- [X] T029 📄 Atualizar `specs/005-pagamento-asaas/contracts/api.md` com referência ao campo `pendingPayment` do resumo (006) para manter o contrato consolidado

---

## Dependencies & Execution Order

- **Foundational**: T001 → T002 (design); T003 → T004 (backend); T005, T006 em paralelo ao backend
  (o contrato já está definido). US1 começa quando T001, T005 e T006 estiverem prontos; US2 precisa
  também de T003 (campo `pendingPayment` real para homologar, testes usam mocks).
- **US1 (P1)**: T011 ∥ (T012 → T013 → T014 → T015 → T016) → T017. Testes T007–T010 junto com a
  implementação correspondente.
- **US2 (P2)**: depende de T016 (modal boas-vindas). T020 ∥ T021 → T022.
- **US3 (P3)**: depende de T014. T024.
- **Polish**: depois das histórias desejadas; T027 antes de T028.

| Agente | Tarefas |
|---|---|
| 🎨 ux-designer | T001, T002, T027 |
| 🟣 dotnet-developer | T003, T004, T026 |
| ⚛️ react-developer | T005–T025 |
| 📄 sessão principal | T028, T029 |

## Parallel Example

```text
# Depois do contrato (já definido):
dotnet-developer: T003 → T004
ux-designer:      T001 → T002
react-developer:  T005, T006, T011
```

## Implementation Strategy

1. **MVP = US1**: Foundational + US1 → homologar quickstart 1–5 → pode ir para produção sozinho
   (quem não paga na hora cai no Grátis, como hoje).
2. **+US2**: avisos de pendente/adiado → quickstart 6–8, 15.
3. **+US3**: conta existente → quickstart 9–12.
4. Polish, revisão do design, homologação no sandbox; commit/PR/deploy só quando o usuário pedir.
