# Research: Uma rota por página

Fase 0 do plano. Base: inventário do código em 2026-12-11 (React Router 6.30.6 com `BrowserRouter` +
`useRoutes`; ~150 literais de rota em ~45 arquivos de produção; 44 arquivos de teste com ~630 linhas
com caminho literal; 6 arquivos de teste do backend com URLs).

## R-01 — Módulo central de caminhos

**Decision**: criar `frontend/src/routes/paths.ts` com **todas** as rotas novas como constantes e
funções construtoras tipadas (`paths.history()`, `paths.teamDetail(teamId)`, `paths.planChange({ plan,
period, from })`…), além dos nomes dos parâmetros de query (`QUERY.period`, `QUERY.plan`…). Nenhum
literal de rota fica fora dele (código e testes). A tabela de rotas (`routes.tsx`) passa a usar os
padrões (`ROUTE_PATTERNS`) do mesmo módulo. Constantes espalhadas (`PLAN_ROUTE`, `CONTRACT_ROUTE`,
`SIGNUP_STEP_ROUTES`, `SIGN_UP_ROUTE`/`SIGN_IN_ROUTE`, `NAV_ITEMS`, `SHORTCUTS`) passam a importar dele.

**Rationale**: a troca toca ~150 pontos; um módulo único torna a mudança verificável (busca por
`"/empresa`, `"/entrar"` etc. deve dar zero fora do mapa de legados) e evita a próxima dispersão.
FR-019 (links internos direto nos endereços novos) fica testável por busca.

**Alternatives considered**: substituir literal por literal (deixa a dispersão e não impede regressão);
gerador de rotas tipadas de terceiros (dependência nova — Princípio II).

## R-02 — Redirecionamento dos endereços antigos

**Decision**: redirecionamento **no cliente**, por um componente `LegacyRedirect` montado nas rotas
antigas (`/entrar`, `/cadastro/*`, `/convite/:token`, `/empresa/*`, `/historico/*`, `/equipes/*`,
`/bem-vindo`, `/empresas/nova`, `/contratar`, `/conta`, `/aprovacoes`, `/esqueci-senha`,
`/redefinir-senha`, `/pagamento/retorno`). Ele monta o endereço novo a partir de uma tabela declarativa
(padrão antigo → construtor novo), traduz os parâmetros de query (R-03), **preserva o fragmento**
(`#token=…`) e navega com `replace` (o antigo não fica no histórico — FR-006). A tabela e as funções
de tradução ficam em `frontend/src/routes/legacy.ts`, carregadas sob demanda e **fora do precache**
(R-08). As rotas antigas ficam antes do `*` (não encontrada) e não exigem sessão: a guarda roda só no
endereço novo (edge case "antigo protegido sem sessão" → novo → `/login` → volta ao novo).

`/` não é endereço legado: a raiz decide entre landing, `/login` e `/app` (R-05).

**Rationale**: o nginx já faz fallback genérico para `index.html`; o fragmento não chega ao servidor
(redirect 301 no nginx perderia o controle da tradução de parâmetros e não cobre o PWA offline);
manter tudo no app deixa a regra testável em Vitest.

**Alternatives considered**: 301 no nginx (duplicaria a tabela fora do app e não traduz `state`);
manter as rotas antigas renderizando as páginas (duas URLs para a mesma página, contra FR-006).

## R-03 — Parâmetros de query em inglês

**Decision**: todos os parâmetros passam a ter nome e valores em inglês; o `LegacyRedirect` traduz os
antigos. As páginas **não** aceitam os valores antigos: só o redirect traduz, e as páginas leem apenas
o formato novo (uma única forma no código).

| Antigo | Novo | Onde |
|---|---|---|
| `?aba=ponto` / `?aba=equipes` | caminho `/app` / `/app/teams` | tela inicial (R-04) |
| `?acao=registrar` | `?action=punch` | atalho do PWA, ClockTabContent |
| `?pagar=1` (em `/empresa/plano`) | caminho `/company/plan/pay` | R-06 |
| `?gratis=1` | caminho `/company/plan/change?plan=free` | R-06 |
| `?contratar=<code>&periodo=<p>[&origem=cadastro]` | `/company/plan/change?plan=<code>&period=<p>[&origin=signup]` | R-06 |
| `periodo=mensal\|anual` | `period=monthly\|yearly` | plano, cadastro, landing |
| `plano=<code>` | `plan=<code>` | cadastro, landing |
| `convite=<token\|link>` / `convite=1` | `invite=<token\|link>` / `invite=1` | cadastro / boas-vindas |
| `tipo=all\|pending\|missing` | `type=…` (valores já em inglês) | aprovações |
| `cargo`, `equipe` | `position`, `team` | aprovações, membros |
| `situacao=inativos` | `status=inactive` | membros |
| `situacao=arquivados` | `status=archived` | cargos |
| `situacao=active\|used\|expired\|revoked` | `status=…` | convites |
| `filtro=todas\|pendentes\|manuais` | `filter=all\|pending\|manual` | pontos do colaborador |
| `equipe=<id\|sem-equipe>`, `busca`, `situacao=todos\|sem-marcacao\|com-pendencia`, `lista=1` | `team=<id\|no-team>`, `q`, `status=all\|no-punch\|pending`, `list=1` | aba Equipes |
| segmento `sem-equipe` em `/equipes/:teamId/...` | `no-team` | pontos do colaborador |
| `month`, `start`, `end` | inalterados (já em inglês) | filtros de período |
| `#planos` (landing) | `#plans` | landing |
| `#token=` | inalterado | redefinir senha |

Códigos de plano (`code`) não mudam (vêm da API).

**Rationale**: FR-005; uma única forma de leitura por parâmetro evita ramificações em cada página.

## R-04 — Tela inicial e abas

**Decision**: uma rota com segmento opcional, `/app/:tab?` (suportado no RR 6.5+), renderizando a mesma
`HomePage` (sem remontar ao trocar de aba — os dois painéis continuam montados e o inativo `hidden`,
como hoje). `tab` ausente = "Meu ponto"; `teams` = "Equipes"; outro valor → `/app` (replace).
A aba ativa sai de `?aba=` para o caminho; a troca de aba navega **com histórico** (o "voltar" volta
à aba anterior — US3 cenário 2), em vez do `replace` atual.

Perfis (mesma regra de hoje): só ponto → `/app` sem abas, `/app/teams` redireciona para `/app`; só
equipes → `/app` mostra Equipes, `/app/teams` redireciona para `/app` (uma URL canônica); nenhum dos
dois → aviso de hoje; os dois → abas. Os parâmetros da aba Equipes (`team`, `q`, `status`, `list`)
vivem em `/app/teams?...` (ou em `/app` para quem só tem equipes).

`NAV_ITEMS`: "Início" ativo em `/app`, `/app/teams` e `/teams/...`.

**Alternatives considered**: duas rotas separadas com o mesmo elemento (React Router remonta ao trocar
de rota — perderia o estado dos painéis); manter `?aba=` (a spec pede endereço próprio por aba).

## R-05 — Raiz, login e destino depois de entrar

**Decision**:
- `/` (rota pública, fora do `RequireAuth`): com sessão → `Navigate /app` (replace); sem sessão no
  navegador → landing; sem sessão no PWA instalado (standalone) → `/login`.
- `RequireAuth` manda para `/login` com `state.from`; `resolvePostLoginPath` termina em `/app` (não
  `/`); a lista de "não voltar para" passa a ser `/login` e `/signup*`.
- `pontua:returnTo` (sessionStorage) e a intenção de compra (`pontua:planIntent`, localStorage) podem
  conter caminhos antigos gravados antes do deploy: ao ler, passam pelo mesmo tradutor da R-02
  (`translateLegacyPath`), sem depender da navegação passar pelo redirect.
- PWA: `start_url` → `/app?source=pwa`; atalho → `/app?action=punch`; **`id` do manifesto continua
  `/`** (mudar o `id` faria o navegador tratar como outro app e perder a instalação). `scope` `/`.
  `check-pwa-build.mjs` atualizado para os valores novos. Apps instalados antes do deploy abrem a raiz
  `/?source=pwa` até o manifesto ser atualizado pelo navegador; a raiz já leva a `/app` ou `/login`
  (US2 cenário 4).

## R-06 — Formulários como páginas

**Decision**: cada formulário da FR-010 vira uma **página** (arquivo em `pages/`) que reaproveita o
corpo do modal atual, extraído para um componente sem a moldura de `Modal` (ex.: `ManualPunchForm`,
`TeamForm`, `MemberPicker`, `ChangePositionForm`, `NewInvitationForm`, `PlanChangeFlow`,
`BillingProfileForm`, `RenewalMethodForm`). Os modais deixam de existir onde viraram página;
confirmações simples continuam modais (FR-014).

Padrão comum (`FormPageLayout`, desenhado pelo `ux-designer`):
- `PageHeader` (título, `document.title`, foco no `h1` — FR-018) com link "Voltar".
- **Origem**: quem abre passa `state.from` (caminho + query da página de origem). Ao concluir ou
  cancelar: com `state.from` → `navigate(-1)` quando a entrada anterior do histórico é a origem
  (navegação interna), senão `navigate(origem, { replace: true })`; sem `state.from` (link direto) →
  origem natural da tabela da FR-010 (US4 cenário 4).
- **Dados**: a página carrega pelo id da rota usando os contextos globais já existentes (`useTeam`,
  `useMembers`, `useHistory`, `usePlan`…), em vez de receber props da página de origem; mesmos
  tratamentos de não encontrado/sem permissão da página de origem (edge case).
- **Sucesso**: o toast é disparado antes de navegar (o `Toaster` é global e sobrevive à navegação) e a
  origem recarrega o que precisa (os contextos já atualizam listas: `createManual`, `create`,
  `changePosition`, `applyDetail`).
- **Acesso**: a rota fica sob a mesma guarda de papel da origem (FR-013); regras adicionais (ex.:
  período fechado, pagamento desligado) mostram o aviso da origem em vez do formulário.

Rotas (finais; ajustam os nomes provisórios da spec):

| Formulário | Rota | Origem natural | Guarda |
|---|---|---|---|
| Marcação manual (incluir) | `/history/manual-punch?date=YYYY-MM-DD` | `/history` | empresa (o próprio colaborador) |
| Marcação manual (corrigir) | `/history/punches/:punchId/correct` | `/history` | empresa |
| Nova equipe | `/company/teams/new` | `/company/teams` | supervisor + regra atual de criação |
| Editar equipe | `/company/teams/:teamId/edit` | `/company/teams/:teamId` | supervisor |
| Adicionar colaboradores | `/company/teams/:teamId/members/add` | `/company/teams/:teamId` | supervisor |
| Definir gerente | `/company/teams/:teamId/manager` | `/company/teams/:teamId` | supervisor |
| Novo convite | `/company/invitations/new[?team=<id>]` | `/company/invitations` (ou a equipe) | owner |
| Trocar cargo | `/company/members/:memberId/position` | `/company/members/:memberId` | supervisor |
| Trocar de plano | `/company/plan/change?plan=<code>&period=<p>[&origin=signup]` | `/company/plan` | empresa; ação só para o responsável |
| Pagar cobrança pendente | `/company/plan/payments/:paymentId` | `/company/plan` | responsável |
| Atalho "pagar" (banner de bloqueio) | `/company/plan/pay` → resolve a cobrança pendente e faz `replace` para `/company/plan/payments/:id` (sem pendente → `/company/plan`) | — | responsável |
| Dados de cobrança | `/company/plan/billing` | `/company/plan` | responsável |
| Forma de pagamento da renovação | `/company/plan/payment-method` | `/company/plan` | responsável |

(A "Adicionar membros" da spec se divide em duas porque o modal atual tem dois modos: colaboradores e
gerente.)

**Rationale**: os contextos são globais (exceto `BillingProvider`, ver R-07), então carregar pelo id é
viável sem passar estado; reaproveitar o corpo dos modais preserva validações e mensagens (FR-011).

**Alternatives considered**: rota que abre o modal por cima da página de origem ("modal route" com
`backgroundLocation`) — mantém a aparência de hoje, mas a spec pede página própria; passo do assistente
no endereço — exporia etapas do cartão e permitiria voltar a um passo com dados de cartão descartados.

## R-07 — Fluxo de plano e pagamento em páginas

**Decision**:
- `PlanChangeFlow` (corpo do `PlanChangeModal`, 1399 linhas) é uma página; os **passos internos**
  (resumo, dados de cobrança, forma, cartão, pagamento, confirmado) continuam em estado local, **fora
  do endereço** (FR-016: nada de cartão no histórico; recarregar no meio volta ao início da troca).
- Quando uma cobrança PIX/boleto é criada, a página faz `replace` para
  `/company/plan/payments/:paymentId`: recarregar mostra a mesma cobrança (QR/linha digitável/PDF) e
  nunca cria outra (US4 cenário 7). O "Pagar" da lista de cobranças e do bloco de pendente leva à mesma
  rota.
- O estado que hoje a `PlanPage` deriva de `pagar`/`gratis`/`contratar`/`origem`/`openPay`/
  `openRenewal`/`openFree` vira rota + query (tabela da R-03/R-06); a `PlanPage` deixa de abrir
  modal. O "modo boas-vindas" (`origin=signup`) ao concluir vai para `/app` com `focusPlanNotice`.
- As páginas de pagamento ficam **fora do precache** e dentro do `BillingProvider`: entram em
  `ONLINE_ONLY_PAGES` (nomes de arquivo `PlanChangePage`, `PlanPaymentPage`, `PlanPayShortcut`,
  `BillingProfilePage`, `PaymentMethodPage`) e a barreira `PAYMENT_MODULES` do `vite.config.ts` passa a
  cobrir os componentes extraídos; falha de download cai no aviso `PlanPageUnavailable`.
- Neutralidade da 008 (`__tests__/neutrality.test.ts`) cobre os arquivos novos.

## R-08 — Precache (teto de 900 KiB, folga atual ~1,8 KiB)

**Decision**: medir no build de cada etapa. Para não consumir a folga:
- `legacy.ts` (tabela + tradução) em chunk sob demanda **fora do precache** (abrir endereço antigo
  exige rede — os links antigos vêm de e-mails); o registro das rotas antigas no `routes.tsx` é só a
  lista de padrões apontando para um `lazy` único.
- O tradutor usado por `returnTo`/`planIntent` (R-05) é importado sob demanda no login.
- Páginas de formulário não-pagamento são `lazyPage` (chunks próprios); o código migra dos modais
  (já precacheados dentro das páginas de origem) para chunks próprios — saldo esperado ≈ neutro,
  com leve custo de `FormPageLayout`.
- O teto **não** é aumentado (FR-017). Se estourar, o `react-developer` reporta o tamanho e a causa
  antes de qualquer outra medida.

## R-09 — Links gerados pelo servidor

**Decision** (`dotnet-developer`):
- `InvitationService.INVITE_PATH` → `/invite/`; `PasswordResetService.RESET_PATH` →
  `/reset-password#token=`.
- Templates de e-mail: `{{appUrl}}/empresa/plano` → `{{appUrl}}/company/plan` (14 ocorrências),
  `/entrar` → `/login` (4), `/esqueci-senha` → `/forgot-password` (2); raiz `{{appUrl}}` inalterada.
- Testes do backend que conferem URLs (6 arquivos, 12 linhas) atualizados.
- Sem migration, sem mudança de API. `frontend/src/utils/invite.ts` (extração do token de um link
  colado) aceita **os dois** formatos (`/convite/` e `/invite/`), porque convites antigos continuam
  válidos.
- Ordem de deploy: o frontend com os redirecionamentos sobe junto com o backend (mesma pipeline);
  e-mails gerados depois do deploy já usam os endereços novos.

## R-10 — Título e foco

**Decision**: sem mudança de mecanismo: `PageHeader` já define `document.title` ("{{title}} · Pontua")
e move o foco para o `h1` a cada troca de tela; todas as páginas novas de formulário usam `PageHeader`
via `FormPageLayout`. A troca de aba em `/app` **não** move o foco para o `h1` (o foco fica na aba,
como hoje) — a `HomePage` não remonta (R-04).

## R-11 — Testes

**Decision**:
- Testes existentes passam a usar `paths` (sem literais), incluindo `renderWithProviders`.
- Novos: `paths.test.ts` (construtores e escaping de ids), `legacy.test.ts` (cada linha da tabela de
  equivalência, com id, query traduzida e fragmento), `routes.access.test.tsx` (matriz perfil × rota da
  SC-007, nos endereços novos), testes de cada página de formulário (abrir direto, voltar, concluir,
  sem permissão), `HomePage` com `/app/teams` (recarregar e voltar), pagamento (`/company/plan/
  payments/:id` recarregado não cria cobrança; nenhum dado de cartão em `location`).
- Guarda contra regressão (FR-019): teste que varre `src/` (exceto `routes/legacy.ts` e testes de
  legado) e falha se encontrar literais de rota antigos (`"/empresa`, `"/entrar"`, `"/cadastro`,
  `"/historico`, `"/convite/`…).
- Backend: testes de URL dos e-mails e do convite/senha nos caminhos novos.

## R-12 — Documentação e design

**Decision**:
- `ux-designer`: especificação do `FormPageLayout` (página de formulário mobile-first, voltar,
  rodapé de ações, largura no desktop) e das páginas de plano/pagamento em página cheia em
  `docs/design/components.md` + mockup; atualiza os `href` dos mockups e e-mails em `docs/design`
  para os endereços novos (referência viva). Specs antigas (`specs/001`–`008`) **não** são reescritas
  (histórico).
- `analyst`: mapa de rotas e tabela de equivalência em `docs/` (ex.: `docs/ROUTES.md`).
- Constituição: sem mudança de princípio; nenhuma variável de ambiente nova.
