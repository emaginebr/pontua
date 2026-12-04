# Research: Cadastro já contratando um plano pago

**Feature**: `006-cadastro-plano-pago` · **Date**: 2026-12-03

Não havia `NEEDS CLARIFICATION` no contexto técnico; as decisões abaixo resolvem as escolhas de
desenho. Base: features 004 (planos) e 005 (pagamento Asaas) já em produção.

## R-01 — Como a escolha sai da landing

- **Decision**: o botão de cada plano da landing aponta para `/cadastro?plano=<code>&periodo=<mensal|anual>`
  (query string, mesmos valores de `periodo` já usados por `/empresa/plano`). O Grátis aponta para
  `/cadastro` sem parâmetros.
- **Rationale**: funciona sem JS, é compartilhável, sobrevive a recarregar a página e deixa o
  cadastro como única porta de entrada da escolha.
- **Alternatives**: `location.state` (perde-se ao recarregar e no redirecionamento do Google);
  gravar direto no storage ao clicar (precisa de JS e não deixa o link autoexplicativo).

## R-02 — Onde a escolha fica até ser usada ("intenção de compra")

- **Decision**: ao abrir `/cadastro` ou `/entrar` com `plano`/`periodo` válidos, o app grava em
  `localStorage` `pontua:planIntent` = `{ plan, period, createdAt, companyId?, deferredAt? }`.
  Expira 24 h depois de `createdAt` enquanto não tiver `companyId`; com `companyId` (pessoa adiou o
  pagamento) fica até contratar, dispensar ou escolher outro plano. Valor inválido, `free` ou
  expirado = sem intenção (removido sem erro).
- **Rationale**: `localStorage` sobrevive ao login com Google, a abas novas e a fechar o navegador —
  requisito das 24 h (FR-003). Não há dado pessoal (só código do plano e periodicidade).
- **Alternatives**: `sessionStorage` (como `returnTo`/convite) — morre ao fechar a aba, não cumpre
  24 h; guardar no backend — exige conta antes da escolha e endpoint novo sem ganho real.

## R-03 — Para onde ir depois de cadastrar/entrar

- **Decision**: `resolvePostLoginPath` ganha um passo depois do convite: havendo intenção válida, o
  destino é a rota nova **`/contratar`** (autenticada, sem exigir empresa selecionada). A página
  `/contratar` decide, com a lista de empresas já carregada:
  - 0 empresas em que a pessoa é responsável → `/empresas/nova` (com a intenção exibida);
  - 1 → seleciona essa empresa e vai a `/empresa/plano?contratar=<code>&periodo=<p>&origem=cadastro`;
  - >1 → lista as empresas de que é responsável para escolher; a escolhida segue como acima.
  Convite pendente continua com prioridade e **descarta** a intenção (FR-013).
- **Rationale**: `resolvePostLoginPath` é síncrono e não conhece as empresas; uma rota resolvedora
  mantém o login/cadastro simples e cobre a P3 (conta existente) com a mesma lógica.
- **Alternatives**: decidir dentro do `RegisterPage`/`LoginPage` (duplicaria lógica e o fluxo do
  Google); redirecionar sempre para `/empresas/nova` (quebra a P3).

## R-04 — Etapa de pagamento: reaproveitar a contratação existente

- **Decision**: depois de `POST /api/companies`, com intenção paga, o `NewCompanyPage` navega para
  `/empresa/plano?contratar=<code>&periodo=<p>&origem=cadastro`. A `PlanPage` ganha o parâmetro
  `contratar`: se o plano é superior ao atual, abre o `PlanChangeModal` já no plano/periodicidade
  (passos existentes: dados de cobrança → meio → instruções/fatura → confirmação por polling); se
  igual ou inferior, só mostra a página (FR-012) e descarta a intenção. Com `origem=cadastro` o
  modal mostra o modo "boas-vindas": título de conclusão do cadastro, ação secundária **"Pagar
  depois"** e, na confirmação, **"Começar a usar"** → `/`.
- **Rationale**: zero regra de cobrança nova (FR-005/FR-006); o modal da 005 já trata PIX, boleto,
  cartão, recusa, indisponibilidade e polling; o sandbox já foi validado com ele.
- **Alternatives**: tela de checkout nova dentro do onboarding (duplicaria o modal e seus testes);
  cobrar antes de criar a empresa (a cobrança pertence à empresa — R-07 da 005).

## R-05 — Avisos no app (pendente e adiado)

- **Decision**: novo componente `PlanIntentNotice` no topo da Home e de `/empresa` para o
  responsável:
  1. **Pagamento pendente** — quando `CompanyPlanSummary.pendingPayment` (campo novo, R-06) indica
     cobrança de contratação/troca `pending`/`overdue`: "Pagamento do plano X pendente" → `/empresa/plano?pagar=1`
     (parâmetro já existente que abre as instruções).
  2. **Contratação adiada** — sem cobrança pendente, com intenção cujo `companyId` é a empresa atual:
     "Continue a contratação do plano X" → `/empresa/plano?contratar=…`; botão "Dispensar" remove a
     intenção.
  O aviso de bloqueio (005) tem prioridade e esconde estes. Some quando o plano da empresa já é o
  escolhido.
- **Rationale**: FR-008/FR-009 e SC-004 (1 toque a partir da primeira tela).
- **Alternatives**: chamar `GET plan` na Home para descobrir a pendência (reconcilia com o Asaas a
  cada abertura e pesa na tela mais usada — a marcação de ponto).

## R-06 — Backend: só um campo no resumo do plano

- **Decision**: `CompanyPlanSummary` (em `GET /api/companies` e `GET /api/companies/{id}`) ganha
  `pendingPayment: { plan, billingPeriod, status } | null`, preenchido **só para o responsável**
  quando há cobrança de `contract`/`change` com status `pending`/`overdue`; `null` para os demais e
  para renovação (renovação já tem o fluxo de bloqueio). Sem reconciliação nessa leitura (dado do
  banco). Nenhuma tabela, migration ou endpoint novo.
- **Rationale**: dá à Home a informação sem custo de rede extra nem chamada ao Asaas.
- **Alternatives**: endpoint novo `GET pending-payment` (mais uma chamada na Home); nenhum backend
  (Home sem saber da pendência → FR-008 só na página do plano).

## R-07 — Trocar o plano no cadastro

- **Decision**: o cadastro e o login mostram um cartão-resumo "Plano escolhido: Empresa · Anual ·
  R$ 959,00/ano" com as ações **"Trocar plano"** (volta para `/#planos`, mantendo a periodicidade) e
  **"Seguir no Grátis"** (remove a intenção). Preço vem de `PUBLIC_PLANS` (mesmo catálogo da
  landing, FR-015).
- **Rationale**: FR-002 com o menor número de componentes novos; a landing já é o seletor de planos.
- **Alternatives**: seletor completo de planos no cadastro (duplica a seção de preços).

## R-08 — Convites e PWA

- **Decision**: abrir `/convite/:token` remove a intenção. O PWA instalado continua indo para
  `/entrar` sem sessão; se houver intenção válida gravada, o login mostra o resumo e segue o fluxo.
- **Rationale**: colaborador não paga; PWA sem landing não cria intenção nova (edge cases da spec).
