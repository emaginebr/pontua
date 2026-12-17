# Pontua — Design (feature `002-pontua-frontend-pwa`, Fase 1a)

Ponto de consumo único para o `react-developer`. Direção visual: **Expediente**.

| Artefato | Finalidade | Tarefa | Origem |
|---|---|---|---|
| [`DESIGN_DIRECTION.md`](./DESIGN_DIRECTION.md) | Conceito, paleta da logo, tipografia, iconografia, uso da logo, tom de voz, princípios mobile-first, manifest | T001, T005 | ux-designer |
| [`tokens.css`](./tokens.css) | Tokens `--pt-*` em `:root` (cores, tipografia, espaçamento, raios, sombras, z-index, movimento) + tabela de contraste AA | T002 | ux-designer (`design-system`) |
| [`tailwind-theme.css`](./tailwind-theme.css) | Mapeamento `@theme inline` para Tailwind 4 + base de foco e movimento reduzido | T002 (complemento) | ux-designer |
| [`components.md`](./components.md) | Especificação de componentes com props, estados e acessibilidade | T003 | ux-designer (`ui-styling`) |
| [`screens/index.html`](./screens/index.html) | Galeria dos mockups, paleta e ícones | T004 | ux-designer |
| `screens/login.html`, `welcome.html`, `clock.html`, `history.html`, `approvals.html`, `position-editor.html`, `invite.html`, `members.html`, `settings.html` | Mockups estáticos em 360 px e 1280 px | T004 | ux-designer |
| [`screens/states.html`](./screens/states.html) | Catálogo de selos, carregando/vazio/erro, offline, atualização, instalação iOS | T004 (extra) | ux-designer |
| `screens/mockup.css`, `screens/mockup.js` | Só para os mockups (casca do app e sprite lucide); **não** copiar para o app | T004 | ux-designer |
| [`REVIEW.md`](./REVIEW.md) | Revisão visual do app implementado (achados por tela e severidade, notas do Lighthouse, correções nos docs) | T070 | ux-designer (`ui-ux-pro-max`) |
| `review/*.png`, `review/lighthouse/*.html` | Screenshots 360/1280 do app em homologação e relatórios Lighthouse | T070 | ux-designer (Chrome headless + Lighthouse 13) |
| `assets/logo.png`, `assets/logo-symbol.png` | Cópias usadas pelos mockups | T004 | gerado de `docs/logomarca/logo.png` |
| `frontend/public/icon-any-{192,512}.png`, `icon-maskable-{192,512}.png`, `apple-touch-icon.png`, `favicon.ico`, `favicon.svg`, `favicon-32.png`, `logo.png`, `logo-symbol.png`, `shortcut-punch-96.png`, `og-image.png` | Ícones e imagens do PWA | T005 | gerado de `docs/logomarca/logo.png` (Pillow + Chrome headless) |

## Feature `003-equipes-gerentes` (Fase 1, T001–T006)

| Artefato | Finalidade | Tarefa | Origem |
|---|---|---|---|
| [`components.md` §12](./components.md#12-equipes--feature-003) | HomePage, HomeTabs, TeamsView, TeamCard, CollaboratorRow, DaySituationBadge, MemberPickerModal, NoPunchNotice, aviso de migração, interruptor "Não registra ponto", gestão de equipes, pontos do colaborador, ajustes em componentes existentes | T001 | ux-designer (`ui-styling`) |
| `tokens.css` / `tailwind-theme.css` | cor `exempt`/`exempt-soft` e tokens `tabs-h`, `tab-indicator`, `checkbox` | T001 | ux-designer (`design-system`) |
| [`screens/home.html`](./screens/home.html) | Tela principal: 4 variantes por papel + aba Equipes (lista, resumo direto, migração, carregando, offline, erro) | T002 | ux-designer |
| [`screens/collaborator-punches.html`](./screens/collaborator-punches.html) | Pontos do colaborador com filtros e aprovação no dia | T003 | ux-designer |
| [`screens/teams.html`](./screens/teams.html) | Lista e gestão de equipes, picker de membros, convite da equipe | T004 | ux-designer |
| `screens/position-editor.html` (var. 4–5), `screens/members.html` (var. 4), `screens/settings.html`, `screens/states.html`, `screens/approvals.html` | Interruptor "Não registra ponto"; membros sem gestor por cargo e com equipes; atalho Equipes no hub; selos de situação; "Gerente" | T005 | ux-designer |
| [`screens/index.html`](./screens/index.html), [`REVIEW.md`](./REVIEW.md#feature-003--revisão-de-contraste-t006) | Links das telas novas; revisão de contraste das cores novas | T006 | ux-designer |
| `screens/mockup.js` | Novas opções `data-home`, `data-teamsnav`, `data-me`, `data-nav="equipes"`; papel `manager` = "Gerente" | T002–T005 | ux-designer |

## Feature `004-planos-assinatura` (Fase 1, T001–T004)

| Artefato | Finalidade | Tarefa | Origem |
|---|---|---|---|
| [`components.md` §13](./components.md#13-planos--feature-004) | SimulatedPaymentNotice, PlanUsage, UpgradeLink, PlanLimitError, OverLimitBanner, BillingPeriodToggle, PlanCard, PlanPage, PlanChangeModal (upgrade, agendado, bloqueado) e telas alteradas por limite | T001 | ux-designer (`ui-styling`) |
| [`screens/plan.html`](./screens/plan.html) | `/empresa/plano` em 360 e 1280 px: Grátis, Equipe anual com troca agendada e histórico, não responsável, modais, offline, carregando | T002 | ux-designer |
| [`screens/plan-limits.html`](./screens/plan-limits.html) | Estados de limite em 360 px (equipes, convites, reativar, aceite, `OverLimitBanner`) + peças isoladas | T003 | ux-designer |
| [`screens/index.html`](./screens/index.html), [`REVIEW.md`](./REVIEW.md#feature-004--revisão-de-contraste-e-foco-t004) | Links das telas novas; revisão de contraste e foco | T004 | ux-designer (`ui-ux-pro-max`) |
| `screens/mockup.css`, `screens/mockup.js` | Classes da 004 (só mockup) e ícones novos do sprite (`flask-conical`, `calendar-clock`, `circle-arrow-up/down`, `infinity`, `percent`, `credit-card`, `layout-grid`, `message-circle`, `user-check`, `arrow-right`, `minus`) | T002–T003 | ux-designer |
| [`components.md` §13.12](./components.md#1312-cargos--limite-arquivar-e-excluir-adendo) | Adendo de cargos: `/empresa/cargos` no limite, Ativos/Arquivados, arquivar/excluir/desarquivar, confirmações, 409, editor só leitura; linhas de cargos em §13.2, §13.4, §13.5, §13.7–§13.9 | T052 | ux-designer (`ui-styling`) |
| [`screens/plan-limits.html`](./screens/plan-limits.html#cargos) var. 12–20, [`screens/plan.html`](./screens/plan.html) var. 1–4, 6 e 8 | Telas de cargos em 360 e 1280 px; cargos nos cartões, em "Seu plano" e no downgrade bloqueado | T052 | ux-designer |
| [`REVIEW.md`](./REVIEW.md#feature-004--adendo-de-cargos-revisão-de-contraste-e-foco-t052) | Contraste e foco do adendo de cargos | T052 | ux-designer (`ui-ux-pro-max`) |
| `screens/mockup.css`, `screens/mockup.js` | `Notice neutral`, classes dos cargos (só mockup) e ícones `archive`, `archive-restore`, `eye-off` | T052 | ux-designer |

Nenhum token novo nesta feature (`tokens.css` e `tailwind-theme.css` sem mudança).

## Feature `005-pagamento-asaas` (Fase 2a, T004–T005)

| Artefato | Finalidade | Tarefa | Origem |
|---|---|---|---|
| [`components.md` §15](./components.md#15-pagamento--feature-005) | Aviso "Ambiente de testes", BillingProfileForm, PaymentMethodPicker, PaymentInstructions (PIX, boleto, cartão; espera e confirmado), PlanChangeModal em passos, blocos novos da PlanPage, PaymentsList, CompanyBlockedBanner e bloqueio nas telas | T004 | ux-designer (`ui-styling`) |
| [`screens/payment.html`](./screens/payment.html) | 21 variantes em 360 e 1280 px: plano do responsável, passos da troca, erros, edição, bloqueio (banner, ponto, fila offline, criação, plano só com Grátis) | T005 | ux-designer |
| [`screens/index.html`](./screens/index.html), [`REVIEW.md`](./REVIEW.md#feature-005--revisão-de-contraste-e-foco-t005) | Link da tela nova; revisão de contraste e foco | T005 | ux-designer (`ui-ux-pro-max`) |
| `screens/mockup.css`, `screens/mockup.js` | Classes da 005 (só mockup) e ícones `qr-code`, `barcode`, `external-link`, `receipt`, `file-text` | T005 | ux-designer |

Nenhum token novo.

## Feature `006-cadastro-plano-pago` (Fase 2a, T001–T002)

| Artefato | Finalidade | Tarefa | Origem |
|---|---|---|---|
| [`components.md` §16](./components.md#16-cadastro-com-plano--feature-006) | Botões "Contratar" da landing, ChosenPlanCard (cadastro, login, nova empresa), `/contratar`, modo boas-vindas do PlanChangeModal, PlanIntentNotice (pendente, vencido, adiado) — com todos os textos finais em PT-BR e chaves i18n sugeridas | T001 | ux-designer (`ui-styling`) |
| [`screens/signup-plan.html`](./screens/signup-plan.html) | 20 variantes em 360 e 1280 px: landing → cadastro/login com plano → nova empresa → `/contratar` → modal boas-vindas (PIX, boleto, cartão, confirmado, recusado) → avisos na tela inicial e em `/empresa` | T002 | ux-designer |
| [`screens/index.html`](./screens/index.html), [`REVIEW.md`](./REVIEW.md#feature-006--revisão-de-contraste-e-foco-t002) | Link da tela nova; revisão de contraste e foco | T002 | ux-designer (`ui-ux-pro-max`) |
| `screens/mockup.css`, `screens/mockup.js` | Classes da 006 (`.chosen`, `.pickco`, `.intentban`, `.welcomedone`; só mockup) e toast `info` no montador | T002 | ux-designer |

Nenhum token novo, nenhum ícone novo.

## Feature `007-emails-cadastro-assistente` (Fase 1, T003–T005)

| Artefato | Finalidade | Tarefa | Origem |
|---|---|---|---|
| [`components.md` §17](./components.md#17-assistente-de-cadastro-e-emails--feature-007) | SignupLayout e SignupStepper (trilho navy ≥ 1024, "Passo X de 6" + barra < 1024), passos 1–6, CodeField com reenvio/contagem/alterar email/erros, "Tenho um convite", cadastro por convite, "Esqueci minha senha", Redefinir senha (sucesso, link inválido), convites com "Email do convidado" e "Reenviar email" — textos finais PT-BR e chaves i18n sugeridas (namespace `cadastro`) | T003 | ux-designer (`ui-styling`) |
| [`screens/signup-wizard.html`](./screens/signup-wizard.html) | 24 variantes em 360 e 1280 px: assistente completo, telas de senha e convites com email | T004 | ux-designer |
| [`screens/index.html`](./screens/index.html), [`REVIEW.md`](./REVIEW.md#feature-007--revisão-de-contraste-e-foco-t004) | Link da tela nova; revisão de contraste e foco (app e emails) | T004 | ux-designer (`ui-ux-pro-max`) |
| `screens/mockup.css` | Classes da 007 (`.wz-*`, `.code-in`, `.inv-mail`, `.pwrow`; só mockup) | T004 | ux-designer |
| [`emails/`](./emails/README.md) | `_layout.html`/`.txt` + 9 pares `<tipo>.html`/`.txt` (assunto, pré-cabeçalho, placeholders `{{chave}}` e seções opcionais), regras do renderizador, chaves por tipo, contraste claro/escuro; sem imagens (cabeçalho só com o wordmark em texto, porque a imagem quebrava em clientes de email) | T005 | ux-designer (`design-system`) |

Nenhum token novo, nenhum ícone novo. Os templates são copiados sem alterar o texto para
`backend/Pontua.Infra/EmailTemplates/` (T007). Os emails não usam imagem: o cabeçalho é só o
wordmark "Pontua" em texto (a logo em PNG quebrava no Gmail e foi retirada).

## Cartão com retorno automático do Asaas (ajuste das features 005 e 007)

| Artefato | Finalidade | Origem |
|---|---|---|
| [`components.md` §18](./components.md#18-cartão-com-retorno-automático-do-asaas) | Instruções do cartão com textos novos, `CardRedirectModal` (aviso antes de sair, mesma aba), registro de retorno local, `PaymentReturnPage` (`/pagamento/retorno`: conferindo, demorando, offline, não aprovado, cobrança inválida, sem informação; desfechos para `/cadastro/concluir` e `/empresa/plano` com toasts) e acessibilidade — textos finais PT-BR e chaves i18n sugeridas. Notas de substituição em §15.4, §15.10 e §17.6 | ux-designer (`ui-styling`) |
| [`screens/card-return.html`](./screens/card-return.html) | 14 variantes em 360 e 1280 px: diálogo no assistente, aninhado na troca de plano e carregando; página de retorno no assistente (passo 5) e no `BareLayout`; desfechos e estados de erro | ux-designer |
| [`screens/index.html`](./screens/index.html) | Link da tela nova | ux-designer |

Nenhum token novo, nenhum ícone novo.

## Landing pública (proposta, sem feature associada)

| Artefato | Finalidade | Origem |
|---|---|---|
| [`screens/landing.html`](./screens/landing.html) | Proposta da página inicial pública para visitantes (`/` sem sessão): primeira dobra, página inteira em "Mensal" e Planos em "Anual" com foco, em 360 e 1280 px; seletor Mensal/Anual funcional | ux-designer (`ui-ux-pro-max`) |
| [`components.md` §14](./components.md#14-landing-pública--proposta) | LandingPage, LandingHeader, LandingHero, ProductPreview, FeatureGrid, PricingSection (reusa `BillingPeriodToggle` e `PlanCard`), FinalCta, LandingFooter | ux-designer (`ui-styling`) |
| `screens/mockup.css`, `screens/mockup.js` | Classes `.lp-*`, variantes de botão `btn-light`/`btn-outline-dark` (só mockup) e ícone `smartphone` no sprite | ux-designer |

Nenhum token novo.

Como abrir os mockups: duplo clique em `screens/index.html` (funciona via `file://`; a fonte vem do
Google Fonts, com fallback do sistema sem internet).

Breakpoint de navegação: os mockups usam *container queries* em 1024 px para mostrar o mesmo
conteúdo nas duas molduras; no app isso é `@media`/variante `lg:` do Tailwind.

## Feature `009-rotas-por-pagina` (US4, T033)

| Artefato | Finalidade | Tarefa | Origem |
|---|---|---|---|
| [`components.md` §20](./components.md#20-formulários-em-página-própria--feature-009) | `FormPageLayout` (cabeçalho com volta para a origem, corpo, barra de ações fixa no celular/em linha no computador, larguras, estados, foco), encaixe no AppShell (BottomNav escondida nas páginas de formulário), o que muda em cada formulário, `StepIndicator`, `PlanChangePage`, `PlanPaymentPage`, `BillingProfilePage`, `PaymentMethodPage`, chaves novas | T033 | ux-designer (`ui-styling`) |
| [`screens/form-pages-009.html`](./screens/form-pages-009.html) | 15 variantes em 360 e 1280 px | T033 | ux-designer |
| `screens/mockup.css`, `screens/mockup.js` | Classes `.fp-*`, `.stp-*`, `.ordbar`, `.inv-share` e opção `data-form="1"` (só mockup) | T033 | ux-designer |
| [`screens/index.html`](./screens/index.html) | Link da tela nova | T033 | ux-designer |
| [`emails/`](./emails/README.md) | Links dos templates nas rotas novas (`/company/plan`, `/login`, `/forgot-password`), idênticos a `backend/Pontua.Infra/EmailTemplates/` | T048 (parte) | ux-designer |

Nenhum token novo, nenhuma cor nova, nenhum ícone novo.

## Feature 010 — raiz independente, logomarca-link e toque

| Artefato | Conteúdo | Tarefa | Origem |
|---|---|---|---|
| [`DESIGN_DIRECTION.md` §10](./DESIGN_DIRECTION.md#10-feature-010--logomarca-link-e-app-feito-para-o-polegar) | Logomarca = início; princípios de toque (44/48, 8 px, pressionado, nada por hover, polegar) | — | ux-designer (`ui-ux-pro-max`) |
| [`components.md` §21](./components.md#21-toque-e-logomarca-link--feature-010) | Tokens de toque, `BrandHomeLink`, landing com sessão ("Abrir o app"), pressionado por variante, medidas por componente, `FormActionBar` + teclado virtual, **inventário de implementação (§21.6)** | — | ux-designer (`ui-styling`) |
| [`tokens.css`](./tokens.css), [`tailwind-theme.css`](./tailwind-theme.css) | `--pt-touch-gap`, `--pt-control-h-lg`, `--pt-action-bar-*`, `--pt-inline-link-pad`, `--pt-pressed*`; utilitários `touch-hit`/`inline-hit`; base de toque | — | ux-designer (`design-system`) |
| [`screens/touch-010.html`](./screens/touch-010.html) | Barra do app com logomarca-link (repouso/foco/pressionado), cadastro, landing com sessão (320/360/1280), formulário com barra de ação fixa (com BottomNav, teclado aberto, fora do AppShell) | — | ux-designer |
