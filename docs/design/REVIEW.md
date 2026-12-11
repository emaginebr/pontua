# Pontua — Revisão visual (T070)

Feature `002-pontua-frontend-pwa` · revisão feita em 25/11/2026 por `ux-designer` contra a direção
[Expediente](./DESIGN_DIRECTION.md), [`components.md`](./components.md), [`tokens.css`](./tokens.css)
e os mockups em [`screens/`](./screens/index.html). Ambiente: homologação `http://localhost:8081`
(nginx + API em `/api`), Chrome 158 headless, 360 × 740 (DSF 2, toque) e 1280 × 800.

Destino: `react-developer` aplica em T071. Nada em `frontend/src` foi alterado aqui.

> Feature 003: a revisão de contraste das cores novas (selos de situação do dia e "Não registra
> ponto") está no fim deste arquivo, em [Feature 003 — revisão de contraste (T006)](#feature-003--revisão-de-contraste-t006).
> Feature 004: contraste e foco das peças de planos em [Feature 004 — revisão de contraste e foco (T004)](#feature-004--revisão-de-contraste-e-foco-t004).
> Feature 006: contraste e foco do cadastro com plano em [Feature 006 — revisão de contraste e foco (T002)](#feature-006--revisão-de-contraste-e-foco-t002).
> Feature 007: contraste e foco do assistente de cadastro, telas de senha, convites com email e emails transacionais em [Feature 007 — revisão de contraste e foco (T004)](#feature-007--revisão-de-contraste-e-foco-t004).
> Feature 008: emails de cobrança neutros (`payment-*` e `plan-upgraded`) em [Feature 008 — revisão dos emails de cobrança (T044)](#feature-008--revisão-dos-emails-de-cobrança-t044).

## Resumo

A implementação segue bem a direção: paleta, tipografia (Plus Jakarta Sans), painel navy do
relógio, botão de ponto dominante na zona do polegar (centro em ≈ 460 px de 740 no celular),
BottomNav/SideNav, contador âmbar de pendências, selos texto + ícone + cor, folhas inferiores no
celular e diálogos centrais no computador. **Nenhuma tela tem rolagem horizontal** (360 e 1280),
todos os `document.title` seguem "{Tela} · Pontua", `lang="pt-BR"`, e o Lighthouse dá 100 em
Acessibilidade nas duas telas medidas.

Os problemas se concentram em três frentes: (1) **marcações pendentes apresentadas como
concluídas** no painel do relógio e correções duplicadas no histórico (informação errada);
(2) um **bug global de borda** nos botões `secondary`/`reject`/`google`; (3) **densidade do
histórico no celular** (linhas espremidas, todos os dias abertos, grupos de folga ilegíveis).

| Severidade | Qtde |
|---|---|
| **Bloqueante** | 3 |
| **Importante** | 17 |
| **Ajuste fino** | 23 |

Dados de teste: empresa "Padaria Revisão" (id 4), responsável Ana Revisão, membro Bruno Carvalho
(cargo Atendente, semanal) e cargo Padeiro (diário); Bruno com 2 marcações normais hoje, 1
correção manual pendente (08:01 substituindo 19:03), 1 inclusão manual pendente (13:02) e
marcações manuais em 18–24/11 (aprovadas, 1 rejeitada, pendentes). Usuária Carla sem empresa para
`/bem-vindo` e convite logado.

Fora do escopo visual (registrado para não ser confundido com desvio):

- **Botão "Continuar com Google" ausente** em login/cadastro/convite: o build de homologação não
  tem `VITE_GOOGLE_CLIENT_ID`; o componente corretamente não renderiza. Validar com a variável.
- **Cartão "Instale o Pontua"** não aparece nas capturas porque a revisão gravou
  `pontua:install-dismissed` e o Chrome headless não dispara `beforeinstallprompt`.
- **Painel de aprovações vazio para 18–24/11**: as marcações manuais desses dias são anteriores à
  entrada do Bruno e à vigência do cargo (dias `isWorkDay=false`), e a API não as lista no painel.
  Comportamento de backend/dados, não de UI. As capturas de Aprovações usam as pendências de hoje.

---

## Achados por tela

Formato: **[ID] Severidade** — o que está errado → o que mudar (referência).

### Login e cadastro (`01-login-*`, `02-cadastro-*`, `02b-login-erro-*`)

- **[I-01] Importante** — Em 1280, o título "Entrar" e o subtítulo não ficam centralizados na
  coluna do formulário (o `h1` aparece deslocado ≈ 100 px à esquerda do centro e o subtítulo
  alinhado à esquerda), apesar do `text-center`. O `PageHeader` usa um contêiner flex em que o
  bloco de título não ocupa a largura toda. → No login (e no cadastro, ver I-02), o bloco de
  título deve ter `w-full` e `items-center`; ou não usar `PageHeader` nas telas públicas e
  renderizar `h1` + `p` centralizados direto (`login.html` §1).
- **[I-02] Importante** — Cadastro em 1280 tem o título "Criar conta" alinhado à esquerda,
  enquanto o login centraliza. → Centralizar título e subtítulo do cadastro igual ao login
  (`login.html` §3).
- O estado de erro (Notice "Corrija 2 campos…", borda 2 px `danger`, ícone + mensagem, foco no
  primeiro campo) está **exatamente** como `components.md` §7.1.

### Boas-vindas (`03-boas-vindas-*`)

Sem desvios. Cartões-botão, textos e largura em 1280 iguais a `welcome.html` §1.

### Ponto (`04-*`, `04b-*`, `04c-*`, `05-*`, `05b-*`)

- **[B-01] Bloqueante (informação errada)** — O painel do relógio trata marcações **pendentes**
  como feitas: Bruno tem Entrada 08:01 e Pausa 13:02 pendentes (manuais), mas o painel mostra `✓`
  verde nos 4 períodos, o texto "Jornada de hoje completa", o anel 100 % e "4 de 4 marcações
  feitas hoje" (`04-ponto-membro-360.png`). A lista "Marcações de hoje" logo abaixo diz
  "Pendente" — as duas partes da tela se contradizem. → Aplicar a regra agora explícita em
  `components.md` §2.1: período coberto só por pendente mostra `Hourglass` (`warning-solid`
  sobre o navy) no lugar do `Check`; texto "Jornada de hoje registrada · 2 pendentes" enquanto
  houver pendente; anel e "N de M" contam só `valid`/`approved`; fila offline usa `CloudUpload`.
- **[I-03] Importante** — Em 360 com a etiqueta "Sem conexão", a linha secundária do botão
  ("Extra · enviada depois") encosta e passa da borda interna do círculo (`05-ponto-offline-360.png`).
  → Na `PunchButton`, limitar o bloco de texto a `max-w-[136px]` (74 % do diâmetro útil de
  184 px), `text-wrap: balance`, e reduzir o `gap` vertical de 8 para 4 px quando a etiqueta
  offline estiver presente (`components.md` §2.2, `clock.html` §5).
- **[I-04] Importante** — Toast de marcação guardada offline usa ícone `Info` azul, sem a faixa
  de 4 px na cor do tipo, e o botão fechar do sonner tem ≈ 20 px no canto superior esquerdo
  (`05b-ponto-offline-fila-*.png`). → Tipo `offline`: ícone `CloudOff` em `offline`, faixa 4 px
  `offline` à esquerda; para todos os tipos, faixa 4 px na cor do tipo; botão `X` 44 × 44 px no
  canto superior **direito**, `aria-label="Fechar"` (`components.md` §8.3).
- **[I-05] Importante (Lighthouse CLS 0,105)** — A zona do botão de ponto desce ≈ 40 px quando
  os dados do dia chegam (o painel ganha a linha "Próxima…"/"Jornada…" e a faixa de períodos).
  → Reservar a altura final do painel no carregamento: o `LoadingState` do `ClockFace` deve
  ter as mesmas linhas (data, hora, linha de status 24 px, faixa de períodos 44 px), ou
  `min-h` igual no painel; meta CLS < 0,1.
- **[I-06] Importante (WCAG 2.5.3 Rótulo no nome)** — Dois nomes acessíveis não começam pelo
  texto visível: o `CompanySwitcher` ("Empresa ativa: Padaria Revisão, Responsável. Trocar de
  empresa" para o visível "Padaria Revisão / Responsável") e a `PunchButton` em espera
  ("Registrar ponto: aguarde 42 segundos" para o visível "Aguarde 42 s / para marcar de novo").
  → `comum:companySwitcher.label` = "{{name}}, {{role}}. Trocar de empresa";
  `ponto:button.waitLabel` = "Aguarde {{seconds}} s para marcar de novo".
- **[A-01] Ajuste fino** — "Próxima: Retorno · **prevista** 13:00" no painel e "Retorno ·
  **previsto** 13:00" no botão/lista. → Usar "previsto" em todos (`clock.html` §1).
- **[A-02] Ajuste fino** — Botão "Confirmar" da `PunchConfirm` sem o ícone `Check` à esquerda
  (`clock.html` §2). → Incluir `Check` 20 px.
- **[A-03] Ajuste fino** — "Esta semana" mostra "23/11–29/11". → "23–29 nov" (formato de
  intervalo curto, `clock.html` §1; DESIGN_DIRECTION §6).
- **[A-04] Ajuste fino** — Na `TopBar`, o link do símbolo (logo) tem 28 × 28 px de área de
  toque. → Envolver com `min-h-touch min-w-touch` (44 px) mantendo o símbolo em 28 px.
- **[A-05] Ajuste fino (verificar)** — Com a rede cortada após o carregamento, "Marcações de
  hoje" não exibe o `StaleDataNotice` "Sem conexão — dados de 25/11 às 19:22" (`clock.html` §5,
  `components.md` §9.2). Confirmar se o aviso aparece quando os dados vêm do cache; se não, incluir.

### Histórico (`06-*`, `06b-*`, `06c-*`, `06d-*`)

- **[B-02] Bloqueante (informação errada)** — No dia de hoje, a mesma correção pendente
  ("Original 19:03 → Correção pedida 08:01") aparece **duas vezes**, sob "Entrada" e sob
  "Retorno", e a inclusão pendente "Pausa 13:02" aparece **antes** de "Entrada"
  (`06-historico-1280.png`, também em `13-membro-detalhe-*`). Duas causas:
  1. **Backend** — `DayRecord.periods` e `PunchInfo.periodName` já contam as pendentes: a
     correção #29 ocupa "Entrada" e empurra a original #5 (19:03, ainda válida) para "Retorno".
     A original deveria continuar no período dela até a correção ser aprovada. Encaminhar ao
     `dotnet-developer` (cálculo de períodos deve ignorar `pending` ou tratá-las à parte).
  2. **Frontend** — o `DayCard` renderiza o par original/correção a partir de cada linha que o
     referencia. → Renderizar cada par **uma vez**, na linha do período da **original**
     (`replacesPunchId`); ordenar as linhas por `sequence` do período e, para extras, pelo
     horário (`components.md` §3.3).
- **[I-07] Importante** — Em 360 a linha da marcação reserva uma coluna à direita para horário +
  menu, e o conteúdo fica com ≈ 160 px: os selos empilham um por linha, a justificativa vira
  uma coluna estreita e, no par original/correção, o menu `⋯` fica solto no meio da linha com um
  vão vazio acima e abaixo (`crops` de `06-historico-360.png`). → Layout da linha em grade:
  linha 1 = marcador · nome do período · horário · `⋯` (44 px); linhas seguintes (selos,
  original/correção, justificativa, "Analisada por…") ocupam **toda** a largura a partir da
  coluna do nome (`col-span` 2–4). Um único `⋯` por linha (o do par vai para o mesmo menu).
  (`history.html` §1, 360 px).
- **[I-08] Importante** — Dias de folga consecutivos são agrupados listando cada data: o
  último cartão vira um parágrafo de 17 datas ("ter, 17 de nov · seg, 16 de nov · …").
  → Rótulo de intervalo: "1–17 nov · Folga" (2 dias: "dom, 23 nov · sáb, 22 nov" como no
  mockup; 3+ dias: intervalo) (`history.html` §1, cartão "dom, 23 nov · sáb, 22 nov").
- **[I-09] Importante** — Em < 1024 todos os `DayCard` vêm abertos; o histórico de novembro
  chega a ≈ 5 800 px de altura em 360 e o detalhe de membro a ≈ 6 500 px. → Em < 1024, abrir
  por padrão só "Hoje", dias com pendência e dias úteis sem marcação; os demais recolhidos
  (cabeçalho com resumo, `aria-expanded`) (`components.md` §3.3; `history.html` §1).
- **[I-10] (mesmo defeito de I-16, não contado)** — O botão "Incluir marcação" (secondary)
  aparece sem borda, parecendo um cartão branco.
- **[A-06] Ajuste fino** — "Original **19:03** [Original]" repete a palavra (rótulo + selo).
  → Manter só o selo `Original` ao lado do horário; o rótulo acima vira desnecessário.
- **[A-07] Ajuste fino** — Linhas de extra manual mostram três selos ([+ Extra] [Manual]
  [Pendente]), e o nome da linha já é "Extra". → Seguir a regra corrigida em
  `components.md` §3.1: sem selo "Extra" quando já houver selo de tipo (máx. 2 selos).
- **[A-08] Ajuste fino** — Datas "ter, 24 **de** nov" e semanas "16/11–22/11". → "ter, 24 nov"
  e "16–22 nov" (DESIGN_DIRECTION §6; `history.html`).
- **[A-09] Ajuste fino** — Botões só-ícone desabilitados (`>` do próximo mês, `↑` do primeiro
  período, `↓` do último) ganham círculo `surface-2`, que lê como "selecionado". → Variante
  `icon` desabilitada sem fundo, só ícone `text-disabled` (regra adicionada em
  `components.md` §0).
- `06c-historico-dia-aberto-*` ficou igual a `06-historico-*` porque todos os dias já vêm
  abertos (ver I-09).

### Aprovações (`07-*`, `07b-*`)

- **[I-11] (mesmo defeito de I-16, não contado)** — "Rejeitar" aparece como bloco branco **sem** a borda 1 px `danger`
  (`components.md` §5.2), perdendo o reforço visual ao lado do "Aprovar" verde. Ver causa
  global em **I-16**.
- **[A-10] Ajuste fino** — Subtítulo "2 pendências · **0 dia útil** sem marcação". → Com zero,
  "nenhum dia útil sem marcação" (ou omitir o trecho); plural "2 dias úteis sem marcação".
- **[A-11] Ajuste fino** — No `SegmentedControl` em 360, "Sem marcação" quebra em duas linhas e
  a opção fica mais alta que as outras. → `px-2` e `text-body-sm` nas opções abaixo de 400 px,
  ou rótulo "Sem marcação" com `white-space: nowrap` e as 3 opções em `grid-cols-[auto_auto_auto]`.
- Cartão do membro, faixa `warning-soft` nas pendentes, "Correção de 19:03", "Pedida em…",
  botões 50/50 no celular e à direita no computador, contador "2" na navegação: conforme
  `approvals.html` §1. A posição "Retorno 19:03" da original decorre do backend (B-02, item 1).

### Empresa e cargos (`08-*`, `08b-*`)

- **[A-12] Ajuste fino** — "0 membro" no cargo Padeiro. → "Nenhum membro" (i18next com
  `_zero`), e "1 membro"/"2 membros".

### Editor de cargo — semanal e diário (`09-*`, `09b-*`, `09c-*`)

- **[I-12] Importante** — O rótulo "Previsto (opcional)" quebra em duas linhas e o campo de
  horário fica ≈ 20 px abaixo do campo "Nome do período" na mesma linha, nas duas larguras.
  → Rótulo só "Previsto" (o cabeçalho do grupo já diz "Horário previsto é opcional", como no
  mockup) e `items-end` na linha (`position-editor.html` §1).
- **[I-13] Importante** — Em ≥ 1024, os botões `↑ ↓ 🗑` ficam numa linha própria abaixo dos
  campos, dobrando a altura de cada período. → Em `lg:`, colocá-los à direita do campo
  "Previsto", na mesma linha (`position-editor.html` §1, 1280 px); abaixo de 1024 continuam
  abaixo.
- **[I-14] Importante** — Modo diário em 1280 usa o mesmo acordeão do celular. → Em `lg:`,
  lista vertical dos 7 dias à esquerda (abas verticais, com switch e resumo) e o painel do dia
  selecionado à direita (`components.md` §6.1 "Modo diário"; `position-editor.html` §2, 1280).
- **[A-13] Ajuste fino** — Resumo "Seg–Sex · 4 marcações · 44 / h/semana" quebra entre o número
  e a unidade. → `44 h/semana` (espaço não separável) em `ScheduleSummary`.
- **[A-14] Ajuste fino** — Switch do dia (modo diário) sem rótulo visível "Dia útil". → Texto
  `caption` "Dia útil" à esquerda do switch (`components.md` §6.1).
- **[A-15] Ajuste fino** — Novo cargo não mostra "Vale a partir de" (item 6 de §6.1). → Exibir
  com padrão hoje, como na edição.

### Convites e convite público (`10-*`, `11-*`, `11b-*`)

- **[I-15] Importante** — Ao abrir `/convite/:token`, o `h1` "Você foi convidado…" aparece com o
  anel de foco laranja (foco programático no `h1` com `tabIndex=-1`). A origem é a regra base
  que eu mesmo especifiquei em `tailwind-theme.css` (incluía `[tabindex]`) — **corrigida** nesta
  revisão. → Copiar o bloco `@layer base` atualizado de `docs/design/tailwind-theme.css` para
  `frontend/src/styles/theme.css` (exclui `[tabindex="-1"]` e zera `outline` no foco dele).
- **[A-16] Ajuste fino** — O convite público mostra "Criar conta e aceitar" como botão, enquanto
  `invite.html` §1 traz o cadastro curto (Nome, E-mail, Senha) na própria página. Se o botão
  leva a `/cadastro`, é um passo a mais no fluxo do convidado. → Preferir o formulário inline;
  se mantiver o botão, garantir retorno automático ao convite após o cadastro.
- **[A-17] Ajuste fino** — Cartão do convite tem ≈ 48 px de vão abaixo de "Convite válido até…".
  → Padding uniforme 24 px.
- **[A-18] Ajuste fino** — Textos "0 aceitou" / "1 aceitou". → "Ninguém aceitou ainda",
  "1 pessoa aceitou", "2 pessoas aceitaram" (`invite.html` §3 usa "2 aceitaram").

### Membros e detalhe (`12-*`, `13-*`)

- **[B-03] Bloqueante (informação cortada)** — Em 360 os nomes são cortados com reticências
  ("Ana Revis…", "Bruno Carval…"); "(você)" some. Viola o princípio 5 da direção (sem
  `text-overflow` em informação) e impede distinguir pessoas com nomes parecidos. → Nome com
  quebra de linha (`break-words`, sem `truncate`); em < 1024 o `RoleBadge` vai para a linha do
  cargo, abaixo do nome; "· desde dd/mm/aaaa" vira linha própria `caption` (`members.html` §1).
- **[I-16] Importante (global)** — Botões `secondary`, `reject` e `google` são renderizados sem
  borda (`border-color: transparent`): "Convidar", "Incluir marcação", "Rejeitar", "Transferir"…
  Causa: `BASE` em `components/buttonStyles.ts` tem `border border-transparent`, as variantes
  acrescentam `border-border`/`border-danger`, e `cn` não resolve conflito de classes — na CSS
  gerada `border-transparent` vence. → Tirar `border-transparent` do `BASE` (deixar só `border`)
  e colocá-lo nas variantes sem borda (`primary`, `tertiary`, `danger`, `danger-ghost`,
  `success`, `icon`); ou usar `tailwind-merge` em `cn` com as cores do tema registradas.
- **[I-17] Importante** — Em 1280 a lista ocupa toda a largura e o detalhe é outra página; o
  design pede tabela com colunas Nome · Cargo · Papel · Desde · Situação (`components.md` §11
  MemberRow) ou lista + detalhe lado a lado (`members.html` §1, 1280). → Implementar a tabela
  em `lg:` (mínimo); lista + detalhe é desejável.
- **[A-19] Ajuste fino** — SideNav: o item da conta mostra "Minha conta" + e-mail cortado com
  reticências. → Nome do usuário (`body-sm` 600) + e-mail `caption` com `break-all`, em até 2
  linhas (`components.md` §1.1 SideNav).
- Detalhe de membro (1280) com "Ações" e "Histórico de cargo e jornada" na coluna direita ficou
  **melhor** que o mockup (ver abaixo). Em 360 as ações só aparecem depois de todos os dias —
  resolvido junto com I-09.

### Configurações da empresa (`14-*`)

- **[I-18] Importante** — Em 360 o `select` de fuso corta o texto da opção ("Brasília — SP, RJ,
  MG, ES, Sul, G("). → Rótulos curtos nas opções ("Brasília (UTC−3)") e a lista de estados no
  texto de ajuda abaixo do campo (`settings.html` §3 usa "Horário de Brasília (GMT−3)").
- "Transferir responsabilidade" deveria ser botão com contorno `danger` (`settings.html` §3);
  hoje aparece sem borda — mesma causa de I-16.
- **[A-20] Ajuste fino** — Campo "CNPJ ou CPF" sem placeholder. → `00.000.000/0000-00`
  (`settings.html` §3).

### Minha conta (`15-*`)

- **[I-19] Importante** — Em 360 o e-mail no campo somente leitura é cortado
  ("ana.revisao+1795644212394@exan"). → Exibir o e-mail como texto (`<p>` com `break-all`,
  fundo `surface-2`, `rounded-md`, padding 12 × 14 px), não como `input` (`components.md` §7.1
  "Somente leitura").
- **[A-21] Ajuste fino** — Em 1280 os campos se estendem por ≈ 920 px. → Limitar a coluna do
  formulário a `max-w-[560px]`.

### Trocar de empresa (`16-*`)

Sem desvios relevantes. Radio com `Check`, "Criar empresa" e "Tenho um convite" conforme
`components.md` §1.1 CompanySwitcher.

---

## Contagem final

Lista canônica para T071:

| ID | Sev. | Tela | Resumo |
|---|---|---|---|
| B-01 | Bloqueante | Ponto | Pendentes mostradas como feitas no painel, anel e "N de M" |
| B-02 | Bloqueante | Histórico / Detalhe | Correção duplicada em 2 períodos; ordem errada (+ ajuste de backend) |
| B-03 | Bloqueante | Membros | Nomes cortados com reticências em 360 |
| I-01 | Importante | Login | Título/subtítulo descentralizados em 1280 |
| I-02 | Importante | Cadastro | Título alinhado à esquerda (inconsistente com login) |
| I-03 | Importante | Ponto offline | Texto do botão encosta na borda do círculo em 360 |
| I-04 | Importante | Toasts | Ícone/faixa do tipo errados; fechar 20 px |
| I-05 | Importante | Ponto | CLS 0,105 ao carregar |
| I-06 | Importante | Ponto / TopBar | Nome acessível não começa pelo texto visível (2.5.3) |
| I-07 | Importante | Histórico 360 | Linha espremida, selos empilhados, `⋯` solto |
| I-08 | Importante | Histórico | Grupo de folgas vira parágrafo de datas |
| I-09 | Importante | Histórico / Detalhe 360 | Todos os dias abertos por padrão |
| I-12 | Importante | Editor de cargo | "Previsto (opcional)" desalinha os campos |
| I-13 | Importante | Editor de cargo 1280 | Ações ↑↓🗑 em linha própria |
| I-14 | Importante | Editor diário 1280 | Acordeão no lugar de abas verticais |
| I-15 | Importante | Convite | Anel de foco no `h1` (doc corrigido) |
| I-16 | Importante | Global | Botões secondary/reject/google sem borda |
| I-17 | Importante | Membros 1280 | Sem tabela / lista + detalhe |
| I-18 | Importante | Configurações | Select de fuso corta o rótulo em 360 |
| I-19 | Importante | Conta | E-mail somente leitura cortado em 360 |
| A-01…A-19 | Ajuste fino | várias | conforme as seções acima |
| A-20 | Ajuste fino | Configurações | Placeholder do CNPJ |
| A-21 | Ajuste fino | Conta 1280 | Largura máx. do formulário 560 px |
| A-22 | Ajuste fino | Logos | `width`/`height` intrínsecos nas `<img>` (Lighthouse) |
| A-23 | Ajuste fino | PWA/SEO | `public/robots.txt` (Lighthouse SEO) |

I-10 ("Incluir marcação") e I-11 ("Rejeitar") são o mesmo defeito de I-16 e **não** entram na conta; ao corrigir I-16, conferir os dois.
Totais: **3 Bloqueantes · 17 Importantes · 23 Ajustes finos.**

---

## O que ficou melhor que o mockup

- **Filtro avançado em 360**: as duas datas cabem lado a lado sem cortar; no meu mockup
  (`history.html` §2) o campo "Data final" vaza da folha. Mantido como referência.
- **Detalhe de membro em 1280**: "Ações" e "Histórico de cargo e jornada" na coluna direita,
  junto do resumo e das semanas — mais fácil de achar do que no mockup.
- **Histórico**: "Analisada por Ana Revisão em 25/11 às 19:04 · Motivo: …" sob cada marcação
  analisada, e horário rejeitado riscado — mais transparente que o mockup.
- **Offline**: legenda do relógio "Horário de Brasília · sem conexão", linha "Extra ·
  Aguardando envio" com destaque e a explicação "Ao reconectar…" logo abaixo da lista; botão em
  espera ("Aguarde 60 s") também offline.
- **Aprovações**: metadados "Correção de 19:03" / "Pedida em 25/11 às 19:21" e o link "Ver
  histórico de Bruno Carvalho" no rodapé do cartão.
- **Cargos**: resumo "Seg–Sáb · 4 marcações (Sáb: 2) · 40 h/semana" e "Versões da jornada" no
  editor.
- **Convites**: filtro "Situação" na própria tela.

## Correções feitas nos documentos de design

| Arquivo | Correção |
|---|---|
| `tailwind-theme.css` (`@layer base`) | Regra de foco não se aplica mais a `[tabindex="-1"]` (headings com foco programático); `[tabindex="-1"]:focus { outline: none }`. Origem de I-15. |
| `components.md` §0 | Botão `icon` desabilitado sem fundo (A-09). |
| `components.md` §2.1 | Regra explícita para pendentes no painel do relógio, anel e "N de M" (B-01). |
| `components.md` §2.2 | Posição do botão de ponto no desktop: abaixo do painel (o texto dizia "à direita da hora", o mockup sempre mostrou abaixo; o app seguiu o mockup). |
| `components.md` §3.1 | Selo "Extra" só sem outro selo de tipo — máximo de dois selos (A-07). |
| `components.md` §4.2 | Filtros de Situação e Cargo das Aprovações ficam na tela (como no mockup e no app), não no modal; regra para datas lado a lado. |

Erros conhecidos nos mockups, não corrigidos nos HTML: `history.html` §2 (campo "Data final"
vazando em 360) e `invite.html` §1 ("Convite de Mariana Costa" — a API pública do convite não
devolve quem convidou; o app está certo em não mostrar).

---

## Lighthouse (mobile, Lighthouse 13.6, Chrome 158)

O Lighthouse 12+ **removeu a categoria PWA**. A instalabilidade foi verificada direto no Chrome
via DevTools Protocol (`Page.getInstallabilityErrors`) e pelo manifest servido.

| Página | Desempenho | Acessibilidade | Boas práticas | SEO | Instalável |
|---|---|---|---|---|---|
| `/entrar` (frio, sem cache) | **100** | **100** | **100** | **92** | sim — 0 erros; SW ativo |
| `/` ponto, logado (Ana) | **97** | **100** | **96** | **92** | sim — 0 erros; SW ativo |

Métricas `/entrar` (frio, 4G simulado): FCP 0,8 s · LCP 0,8 s · TBT 20 ms · CLS 0,001 · SI 0,8 s.
Métricas `/` (logado): TBT 20–50 ms · **CLS 0,105** · SI 0,4 s. FCP/LCP saíram "0,0 s" porque a
sessão precisa ser injetada na mesma aba antes da medição (artefato do Lantern); tratar o 97 como
indicativo e o CLS como real.

Manifest: `name`/`short_name` "Pontua", `display: standalone`, `theme_color #FFFFFF`,
`background_color #F3F6F9`, `lang pt-BR`, ícones `any` + `maskable` 192/512, atalho "Registrar
ponto" — igual a DESIGN_DIRECTION §8.

Auditorias reprovadas (viram itens de T071):

- `cumulative-layout-shift` / `layout-shifts` (ponto) → **I-05**.
- `label-content-name-mismatch` (ponto) → **I-06**. Não pesa na nota, mas é WCAG 2.5.3 (A).
- `image-aspect-ratio` (ponto) e `unsized-images` (`/entrar`): `<img>` da logo com só `height`
  (ou sem dimensões). → **[A-22] Ajuste fino**: colocar `width`/`height` intrínsecos
  (`logo.png` 1086 × 297 ou o `.webp` gerado) além das classes `h-9 w-auto`.
- `robots-txt` (SEO 92): `/robots.txt` devolve o `index.html` (fallback de SPA do nginx). → **[A-23] Ajuste fino**: criar
  `frontend/public/robots.txt` (`User-agent: *` / `Allow: /`).
- `render-blocking-insight`: CSS único de 13 KB bloqueia ≈ 150 ms — aceitável; sem ação.

Relatórios completos: [`review/lighthouse/entrar-mobile.html`](./review/lighthouse/entrar-mobile.html)
e [`review/lighthouse/ponto-mobile.html`](./review/lighthouse/ponto-mobile.html) (execução com o
service worker já ativo; a execução fria de `/entrar` está resumida acima).

---

## Screenshots

Pasta [`review/`](./review/) — 60 PNG, cada tela em `-360.png` (DSF 2) e `-1280.png`. No celular,
a altura da janela foi ajustada à página para que a BottomNav fixa apareça no rodapé; os arquivos
`-dobra.png` mostram só a primeira dobra (360 × 740 / 1280 × 800) da tela de ponto.

| Arquivo | Conteúdo |
|---|---|
| `01-login`, `02b-login-erro`, `02-cadastro` | Login, login com erros, cadastro |
| `03-boas-vindas` | `/bem-vindo` (Carla, sem empresa) |
| `04-ponto-membro(-dobra)` | Ponto do membro com 2 pendentes (B-01) |
| `04b-ponto-responsavel(-dobra)` | Ponto da responsável, 2 de 4, contador "2" |
| `04c-ponto-confirmar` | Folha / diálogo "Registrar ponto?" |
| `05-ponto-offline`, `05b-ponto-offline-fila` | Sem conexão; marcação na fila + toast + espera |
| `06-historico`, `06c-historico-dia-aberto` | Histórico de novembro |
| `06b-historico-filtro`, `06d-historico-incluir` | Filtro avançado aberto; incluir marcação |
| `07-aprovacoes`, `07b-aprovacoes-filtro` | Painel como responsável; filtro avançado |
| `08-empresa`, `08b-cargos` | Hub da empresa; lista de cargos |
| `09-cargo-semanal`, `09b-cargo-diario`, `09c-cargo-novo` | Editor de cargo |
| `10-convites`, `11-convite-publico`, `11b-convite-logado` | Convites; página pública sem e com sessão |
| `12-membros`, `13-membro-detalhe` | Membros; detalhe do Bruno |
| `14-configuracoes`, `15-conta`, `16-trocar-empresa` | Configurações; conta; seletor de empresa |

---

## Verificação (v2)

Refeita em 25/11/2026 pelo `ux-designer` contra o build de homologação com T071 aplicado e a
correção de servidor do B-02 (`http://localhost:8081`, Chrome headless via Puppeteer, 360 × 740
DSF 2 com toque e 1280 × 800). Dados novos: empresa "Padaria Revisão" (seed v2) com Bruno tendo 2
marcações normais, 1 correção pendente (08:01 → 19:49) e 1 inclusão pendente (13:02) hoje; mais a
empresa "Padaria Sol" criada pela interface no roteiro do quickstart
([`review/QUICKSTART_RESULT.md`](./review/QUICKSTART_RESULT.md)). Capturas em
[`review/v2/`](./review/v2/) — mesmos nomes da v1 e os novos `02c-cadastro-erro`,
`06e-historico-botoes`, `07b-aprovacoes-rejeitar`, `09d-cargo-novo-diario`, `09e-cargo-diario-1440`,
`17-toast-sucesso` (360), `17b-ponto-espera`, `17c-toast-sucesso` (1280). Nenhuma tela tem rolagem
horizontal em 360 e 1280 (`scrollWidth` = `clientWidth` nas 66 capturas).

Legenda: ✅ resolvido · ⚠️ parcial · ❌ não resolvido.

| ID | Situação | Observação |
|---|---|---|
| B-01 | ✅ | Período só com pendente mostra `Hourglass` âmbar; anel e "2 de 4" contam só válidas; com a jornada fechada: "Jornada de hoje registrada · 1 pendente"; fila offline com `CloudUpload` (`04-ponto-membro-360-dobra`, `05b`, `17b`). |
| B-02 | ✅ (v3) | Histórico: o par Original 19:49 → Correção pedida 08:01 aparece **uma vez**, na linha do período da original (`06-historico-*`). **v3:** uma inclusão pendente não desloca mais as válidas (N-02 ✅), e a tela de ponto mostra o par original/correção numa linha só (N-04 ✅) — ver [Reverificação (v3)](./review/QUICKSTART_RESULT.md#reverificação-v3). |
| B-03 | ✅ | Nomes completos com quebra, "(você)" visível, papel na linha do cargo, "desde" em linha própria; nenhum elemento com `text-overflow` cortando texto (`12-membros-360`). |
| I-01 | ✅ | Centro do `h1` = centro do formulário (934 px em 1280; 180 px em 360); subtítulo `text-align: center`. |
| I-02 | ✅ | Cadastro centralizado como o login. |
| I-03 | ✅ | Em 360 offline, "Saída · enviada depois" fica a 24 px das bordas internas do círculo de 184 px (`05-ponto-offline-360`). |
| I-04 | ✅ | Toast offline com `CloudOff` e faixa de 4 px `offline`; sucesso com faixa `success`; fechar 44 × 44 no canto superior direito, `aria-label="Fechar"` (`05b`, `17`, `17c`). |
| I-05 | ✅ | Lighthouse mobile na tela de ponto: CLS **0** (antes 0,105). |
| I-06 | ✅ (v3) | Os nomes acessíveis começam pelo texto visível (WCAG 2.5.3). Na v2 o Lighthouse ainda reprovava `label-content-name-mismatch` em 3 nós. **v3:** Lighthouse mobile em `/` como responsável e como membro → 100/100/100/100, auditoria **não aplicável** (nenhum nó divergente) e nenhuma auditoria de acessibilidade reprovada (`review/v3/lighthouse/`). |
| I-07 | ✅ | Linha em grade: nome · horário · `⋯`; selos, par original/correção e justificativa na largura toda; um `⋯` por linha (`06-historico-360`). |
| I-08 | ✅ | "1–24 nov · Folga". |
| I-09 | ✅ | Em 360 só "Hoje" vem aberto; histórico com 1 318 px de altura (antes ≈ 5 800). |
| I-12 | ✅ | Rótulo "Previsto"; nome e horário alinhados na mesma linha (360 e 1280). |
| I-13 | ✅ | No modo semanal em 1280, ↑ ↓ 🗑 ficam à direita do campo "Previsto" (`09-cargo-semanal-1280`). Ver N-01 para o modo diário. |
| I-14 | ✅ (v3) | Na v2 o painel do dia quebrava entre 1024 e 1439 px (N-01). **v3:** com o menu lateral visível, o campo "Nome do período" tem 172 px (1024, lista em cima e painel embaixo), 280 px (1280, dias em grade de 2 colunas e painel embaixo) e 324 px (1440, lista à esquerda e painel à direita); em 360 tem 130 px. Rótulo em 1 linha, sem cortes nem sobreposições (`review/v3/N01-cargo-diario-*`). |
| I-15 | ✅ | `h1` do convite recebe o foco sem anel (`outline: none`). |
| I-16 | ✅ | Bordas certas: "Convidar"/"Incluir marcação"/"Copiar de outro dia" `border` cinza; "Rejeitar" e "Transferir responsabilidade" `danger` 1 px. |
| I-17 | ✅ | Em 1280, tabela Nome · Cargo · Papel · Desde · Situação. |
| I-18 | ✅ | Opções curtas "Brasília (UTC−3)"; estados no texto de ajuda. |
| I-19 | ✅ | E-mail como texto (`span`), sem corte. |
| A-01 | ✅ | "previsto" em todos os lugares. |
| A-02 | ✅ | "Confirmar" com `Check`. |
| A-03 | ✅ | "23–29 nov". |
| A-04 | ✅ | Link do símbolo na TopBar com 44 × 44. |
| A-05 | ✅ | "Sem conexão — dados de 25/11 às 19:53." aparece offline. |
| A-06 | ✅ | Só o selo "Original" ao lado do horário. |
| A-07 | ✅ | Extra offline com 2 selos (Offline · Pendente); extra normal só com "+ Extra". |
| A-08 | ✅ | "qua, 25 nov", "16–22 nov". |
| A-09 | ✅ | Ícones desabilitados sem fundo (`Próximo mês`, `↑` do 1º período). |
| A-10 | ✅ | "nenhum dia útil sem marcação" / "1 dia útil sem marcação". |
| A-11 | ✅ | "Sem marcação" numa linha em 360. |
| A-12 | ✅ | "Nenhum membro" / "1 membro". |
| A-13 | ✅ | "44 h/semana" sem quebra entre número e unidade. |
| A-14 | ✅ | Texto "Dia útil" visível ao lado do switch nas duas larguras; nome acessível "Segunda é dia útil" contém o texto visível. O dev marcou como parcial, mas o pedido da revisão está atendido. |
| A-15 | ⚠️ aceito | Novo cargo mostra "Vale a partir de" somente leitura com hoje e a ajuda "Cargos novos valem a partir de hoje. Para agendar outra data, edite a jornada depois de criar o cargo." Fica aceitável no MVP porque o texto é verdadeiro e o fluxo alternativo existe; quando o backend aceitar `effectiveFrom` na criação, liberar o campo. |
| A-16 | ⚠️ aceito | Manteve o botão "Criar conta e aceitar" → `/cadastro`, mas o retorno é automático: no quickstart o convidado foi de `/cadastro` → `/convite/:token` → `/` já como membro, sem clique extra (≈ 6 s). Aceitável. |
| A-17 | ✅ | Cartão do convite com padding uniforme. |
| A-18 | ✅ | "Ninguém aceitou ainda" / "1 pessoa aceitou". |
| A-19 | ✅ | SideNav com nome + e-mail quebrando (`break-all`) em 2 linhas. |
| A-20 | ✅ | Placeholder `00.000.000/0000-00`. |
| A-21 | ✅ | Formulário da conta com 510 px em 1280. |
| A-22 | ✅ | `<img>` das logos com `width`/`height` (527 × 144; 28 × 28). |
| A-23 | ✅ | `/robots.txt` servido; SEO 100. |

**Contagem v2:** ✅ **38** · ⚠️ **4** (B-02, I-06, A-15 aceito, A-16 aceito) · ❌ **1** (I-14).

**Contagem após a v3:** ✅ **41** · ⚠️ **2** (A-15 aceito, A-16 aceito) · ❌ **0**.

### Novos achados (v2 + roteiro do quickstart)

- **[N-01] Bloqueante (regressão de I-13/I-14)** — Editor de cargo no modo **diário** entre 1024
  e ≈ 1439 px: o painel do dia é estreito demais para a linha "nome · previsto · ↑ ↓ 🗑", o
  campo do nome encolhe a 30 px (1280) e o rótulo "Nome do período" vira uma letra por linha; em
  1024 o painel tem 72 px. Impossível ler ou editar os nomes dos períodos. → No painel do dia,
  usar o layout empilhado do celular (ações abaixo) até o painel ter ≥ 560 px — de preferência
  com container query (`@container` no painel, `@[560px]:` na linha do período) em vez de `lg:`
  da viewport; e lista de dias com `w-60` (240 px) em `lg:` e 280 px só em `xl:`.
- **[N-02] Importante (backend, continuação do B-02)** — Uma **inclusão** manual pendente ainda
  entra no cálculo de períodos: com 4 válidas (20:00–20:03) e uma inclusão pendente 07:30, a API
  devolve 07:30 como "Entrada", 20:00 válida como "Pausa", … e a Saída válida 20:03 como **Extra**
  (histórico, Aprovações e tela de ponto). As horas não mudam. → `dotnet-developer`:
  períodos das válidas calculados só com `valid`/`approved`; a pendente recebe o período que
  *teria* se aprovada, sem empurrar as demais. No front, o painel de Aprovações atualiza só a
  marcação analisada: após rejeitar, as outras linhas continuam com o período antigo até recarregar
  (a API já devolvia Entrada 20:00) → recarregar o dia do membro após aprovar/rejeitar.
- **[N-03] Importante (WCAG 2.4.3)** — Ao fechar qualquer `Modal` (Esc, "Cancelar" ou `X`), o foco
  vai para o `body` em vez de voltar ao gatilho (verificado no "Registrar ponto?" e no "Incluir
  marcação", 360 e 1280). `components.md` §8.1 pede "foco volta ao gatilho". → Guardar o elemento
  ativo ao abrir e devolvê-lo em `onCloseAutoFocus` do `ModalContent` (sem `preventDefault`).
- **[N-04] Importante** — "Marcações de hoje" na tela de ponto lista a correção pendente como linha
  própria com o mesmo nome do período ("Pausa 08:01 Manual Pendente" no topo e "Pausa 19:49 Válida"
  abaixo) (`04-ponto-membro-*`, `05b`). → Mesmo tratamento do histórico: par original/correção
  numa linha só, ou a correção com o texto "Correção de 19:49".
- **[N-05] Ajuste fino** — "trabalhado 0 minuto de 0 minuto previstos" e "0 minuto" no resumo
  (pt-BR trata 0 como `one`). → Chaves `_zero` em `historico:duration` ("0 minutos" ou "nada").
- **[N-06] Ajuste fino** — No acordeão diário em 360 o resumo "4 períodos · 07:00" quebra deixando
  o "4" sozinho na primeira linha. → `text-wrap: balance` ou `whitespace-nowrap` em cada parte.

Totais dos novos: **1 Bloqueante · 3 Importantes · 2 Ajustes finos.**

**Situação na v3** ([Reverificação (v3)](./review/QUICKSTART_RESULT.md#reverificação-v3)): N-01 ✅ ·
N-02 ✅ · N-03 ✅ (11 de 11 fechamentos devolvem o foco ao gatilho) · N-04 ✅ · N-05 ✅ · N-06 ✅.

- **[N-07] Ajuste fino (novo na v3)** — Editor diário em ≥ 1440 px: na lista estreita de dias
  (116 px por item), o resumo "4 períodos · 07:00" quebra e "· 07:00" começa a 2ª linha pelo
  separador (`review/v3/N01-cargo-diario-1440-lista-dias`). → Pôr separador e carga num `span`
  `whitespace-nowrap`, ou mostrar a carga em linha própria sem "·".

---

## Feature 003 — revisão de contraste (T006)

Tarefa T006 de [`specs/003-equipes-gerentes/tasks.md`](../../specs/003-equipes-gerentes/tasks.md).
Revisão **dos mockups** (o app ainda não implementa a 003): cores novas e combinações novas
usadas em [`home.html`](./screens/home.html), [`collaborator-punches.html`](./screens/collaborator-punches.html),
[`teams.html`](./screens/teams.html), [`position-editor.html`](./screens/position-editor.html)
(variantes 4–5) e [`members.html`](./screens/members.html) (variante 4). Razões calculadas com
a fórmula de luminância relativa da WCAG 2.1 (mesmo script da tabela de `tokens.css`).
Mínimos: 4,5:1 texto normal; 3:1 ícones, bordas de controle, indicadores e anel de foco.

### Cor nova: `exempt` / `exempt-soft` ("Não registra ponto")

| Combinação | Razão | Uso | Resultado |
|---|---|---|---|
| `exempt` #0E6767 / `surface` #FFFFFF | 6,66 | ícone `TimerOff` e texto fora do selo | ✓ AA |
| `exempt` / `bg` #F3F6F9 | 6,14 | — | ✓ AA |
| `exempt` / `surface-2` #EAF0F5 | 5,79 | selo sobre linha em hover | ✓ AA |
| `exempt` / `surface-3` #DCE5EE (pior caso) | 5,23 | selo sobre linha pressionada | ✓ AA |
| `exempt` / `exempt-soft` #E0F2F1 | 5,75 | texto do selo "Não registra ponto" | ✓ AA |
| `text` / `exempt-soft` | 13,42 | corpo do `NoPunchNotice` e do aviso no colaborador | ✓ AAA |
| `text-muted` / `exempt-soft` | 6,35 | texto de apoio no aviso | ✓ AA |
| `focus` #C2410C / `exempt-soft` | 4,47 | anel de foco sobre o aviso | ✓ (≥ 3:1) |
| trilho do interruptor ligado `exempt` / `surface` | 6,66 | componente não textual | ✓ (≥ 3:1) |

### Selos de situação do dia (`DaySituationBadge`)

| Situação | Texto/ícone · fundo | Razão | Ícone (forma) | Resultado |
|---|---|---|---|---|
| Em jornada | `primary` · `primary-soft` | 6,67 | `Timer` (relógio) | ✓ AA |
| Sem marcação | `danger` · `danger-soft` | 5,75 | `CalendarX` (calendário com X) | ✓ AA |
| Completo | `success` · `success-soft` | 5,44 | `CircleCheck` (círculo com check) | ✓ AA |
| Folga | `neutral` · `neutral-soft` | 6,25 | `CalendarOff` (calendário cortado) | ✓ AA |
| Não registra ponto | `exempt` · `exempt-soft` | 5,75 | `TimerOff` (relógio cortado) | ✓ AA |

- **Nunca só cor (1.4.1)**: todo selo tem rótulo escrito; os cinco ícones têm silhuetas
  diferentes, então a situação continua identificável em escala de cinza ou com daltonismo
  (protanopia/deuteranopia confundem `success` × `danger`, mas "Completo" e "Sem marcação"
  estão escritos e os ícones diferem).
- `Em jornada` usa o mesmo par do selo "Manual"; os dois nunca aparecem no mesmo lugar (selo
  de situação fica no resumo/cabeçalho do colaborador; "Manual" fica na linha da marcação) e
  têm ícones distintos.

### Outras combinações novas

| Elemento | Combinação | Razão | Resultado |
|---|---|---|---|
| Aba ativa (`HomeTabs`) | `primary` / `surface` (texto e barra de 3 px) | 7,84 | ✓ AA (barra ≥ 3:1) |
| Aba inativa | `text-muted` / `surface` | 7,35 | ✓ AA |
| Contador na aba "Equipes" | `brand-navy` / `warning-solid` | 6,78 | ✓ AA (já validado na 002) |
| Foco interno da aba | `focus` / `surface` | 5,18 | ✓ (≥ 3:1) |
| `TeamCard` contador zerado | `text-muted` / `surface` | 7,35 | ✓ AA |
| Borda tracejada "Sem equipe" | `border` / `bg` | 3,66 | ✓ (≥ 3:1, embora decorativa) |
| Caixa do picker desmarcada | `border` / `surface` · / `primary-soft` | 3,96 · 3,37 | ✓ (≥ 3:1) |
| Caixa marcada | branco / `primary` (check) | 7,84 | ✓ AA |
| Legenda do candidato na linha marcada | `text-muted` / `primary-soft` | 6,25 | ✓ AA |
| Chip de selecionado (picker) | `primary` / `primary-soft` | 6,67 | ✓ AA |
| Foco sobre linha marcada | `focus` / `primary-soft` | 4,40 | ✓ (≥ 3:1) |
| Aprovar/Rejeitar no dia (fundo `warning-soft`) | `text` / `warning-soft` · `focus` / `warning-soft` | 13,91 · 4,64 | ✓ |
| Ação bloqueada ("Trocar cargo") | `text-disabled` / `surface` + motivo em `text-muted` | 3,03 + 7,35 | ✓ (desabilitado é isento — 1.4.3; o **motivo** tem contraste AA) |
| Aviso de migração | `text` / `warning-soft`, ícone `warning` | 13,91 · 6,09 | ✓ |

### Outros pontos verificados nos mockups

- **Alvos ≥ 44 px**: abas 48 px; `TeamCard` ≥ 96 px; `CollaboratorRow` ≥ 64 px; linha do
  picker 56 px (caixa visual de 24 px dentro de um `label` de 56 px); chips de filtro 44 px;
  botão "Mais ações" 44 px; interruptor com linha-rótulo de 56 px; `X` dos chips de
  selecionados 44 px (o chip visual tem 32 px, o botão interno extrapola com margem negativa).
- **Foco visível**: demonstrado na aba "Equipes" (home, variante 3; anel interno para não ser
  cortado pela barra grudada), no interruptor (cargo, variante 4), na caixa do picker e no botão
  "Mais ações" (equipes, variantes 5–6).
- **Tablist**: `role="tablist"`/`tab`/`tabpanel`, `aria-selected`, `aria-controls`, `tabindex`
  0/−1, painéis montados com `hidden`; setas, `Home`/`End` especificados em components.md §12.2.
- **Pendência para o app**: validar com leitor de tela (NVDA + Chrome, TalkBack) o anúncio
  "Equipes, 5 pendências" da aba e o `aria-label` composto do `TeamCard`/`CollaboratorRow`
  depois da implementação; a revisão visual pós-implementação (como a T070) fica para a fase de
  polimento da 003.

Totais: **0 combinações reprovadas**. Nenhuma cor existente mudou.

---

## Feature 003 — revisão das telas implementadas (T065)

Tarefa T065 de [`specs/003-equipes-gerentes/tasks.md`](../../specs/003-equipes-gerentes/tasks.md).
Comparação do **app real** (Chrome headless, 390 px e 1280 px, 02/12/2026) com os mockups da
Fase 1 ([`home.html`](./screens/home.html), [`collaborator-punches.html`](./screens/collaborator-punches.html),
[`teams.html`](./screens/teams.html), [`position-editor.html`](./screens/position-editor.html)
variantes 4–5, [`members.html`](./screens/members.html) variante 4) e com
[`components.md` §12](./components.md#12-equipes--feature-003). Roteiro de dados: Ana
(responsável), João (gerente de Suporte), Lia (gerente de Vendas e colaboradora de Suporte), Rui
(sem ponto, gerente de Vendas), Nova (sem ponto, sem gerência), Caio (colaborador comum), Bia
(colaboradora com pendência), Duda (colaboradora de Vendas com 2 pendências).

Classificação: **bloqueante** (quebra o Princípio IX — contraste, informação só por cor, alvo
< 44 px, texto ilegível, layout quebrado), **ajuste** (diferença visual que vale corrigir) e
**aceita** (diferença deliberada, melhoria ou já combinada). Os ajustes numerados (A-n) estão
detalhados na lista final, com arquivo e correção.

### Tela principal — quatro variantes (`HomePage`, `HomeTabs`, `ClockTabContent`, `NoPunchNotice`)

Capturas: `joao-home-ponto`, `joao-home-equipes`, `caio-home-colaborador`,
`rui-home-sem-ponto-gerente`, `nova-home-sem-ponto`.

- **Fiel**: as quatro combinações de §12.1 aparecem como especificado — Caio (registra, não
  gerencia) vê só o ponto, sem abas, e o primeiro destino da navegação é "Ponto" (`Clock`); João e
  Ana veem `HomeTabs` "Meu ponto · Equipes"; Rui (gerente sem ponto) vê o resumo da equipe direto,
  sem abas, com "Início" (`House`) na navegação; Nova vê o `NoPunchNotice`.
- **HomeTabs**: < 1024 largura total, colada sob a TopBar, abas `flex-1` de 48 px; ≥ 1024
  alinhada à esquerda com largura mínima. Aba ativa com texto `primary` em peso maior **e** barra
  inferior (duas pistas além da cor). Contador âmbar na aba "Equipes" com nome acessível
  "Equipes, N pendências" (confirmado no texto da página). `role="tab"`, `aria-selected`,
  `tabIndex` 0/−1 e foco interno (`outline-offset: -5px`) conferidos em `HomeTabs.tsx`.
- **Aba "Meu ponto"**: idêntica à tela de ponto da 002 (relógio navy, botão redondo, linha do
  dia, semana); nada mudou para quem só registra.
- **NoPunchNotice**: círculo `exempt-soft` com `TimerOff`, título, texto com empresa e cargo em
  negrito, "Ver histórico" e "Empresa" empilhados < 1024 e lado a lado ≥ 1024, legenda final —
  fiel ao §12.8. A navegação de Nova fica com 3 destinos (sem Aprovações), correto.
- **Ajuste A-2**: o contador da navegação ("Aprovações") e o da aba "Equipes" mostram números
  diferentes na mesma tela: Ana 2 × 3, Lia 1 × 2 (João 1 × 1). Os dois são anunciados como
  "N pendências". A navegação soma as pendentes dos **últimos 31 dias** (`PENDING_COUNT_DAYS`); a
  aba soma `pendingPunches` das equipes (**qualquer data**) — provavelmente uma das pendências de
  Duda está fora da janela. Não é bloqueante (cada número está certo no seu critério), mas o
  usuário vê dois números para a mesma coisa.

### Lista e resumo de equipes (`TeamsView`, `TeamCard`, `CollaboratorRow`, `DaySituationBadge`)

Capturas: `ana-home-equipes`, `ana-home-equipe-aberta`, `joao-home-equipes`, `lia-home-equipes`,
`rui-home-sem-ponto-gerente`.

- **Fiel — lista (responsável)**: `h2` "Equipes" + "Hoje, qua, 2 dez" + secundário "Gerenciar
  equipes"; grade de `TeamCard` (1 coluna < 1024, 3 colunas a 1280); cartão inteiro clicável
  com `ChevronRight`; contadores zerados como texto `text-muted` ("0 sem marcação",
  "0 pendências") e não zerados como selo (`CalendarX` `danger`, `Hourglass` `warning`); cartão
  "Sem equipe" por último, borda tracejada, `CircleDashed` e legenda; nota de rodapé "Quem está em
  duas equipes conta nas duas…" igual ao mockup.
- **Fiel — resumo**: gerente de uma equipe cai direto no resumo; cabeçalho com nome, subtítulo
  "N colaboradores · N sem marcação hoje · N pendências" e "Gerenciar equipe"; equipe aberta a
  partir da lista ganha "‹ Equipes" acima. Rótulo visível "Buscar colaborador" com ícone; chips
  "Situação" com `Check` no selecionado (forma além da cor), quebrando em linha a 390 px e ao lado
  da busca a 1280 px.
- **Fiel — CollaboratorRow**: < 1024 avatar + nome + legenda "Atendente · 2 marcações hoje" +
  selos; ≥ 1024 tabela com cabeçalho visual "Colaborador · Situação de hoje · Pendências" e "—"
  quando não há pendência. Linhas ≥ 64 px. Os selos usados aparecem com texto e ícone próprios:
  "Em jornada" (`Timer`), "Sem marcação" (`CalendarX`), "Não registra ponto" (`TimerOff`, cor
  `exempt`) — Nova aparece na lista de Vendas como linha normal e clicável, nunca "desabilitada"
  (US5-5).
- **Aceita**: subtítulo da lista "Hoje, qua, 2 dez" sem o complemento "· 4 equipes e membros sem
  equipe" do mockup (redundante com a grade). Chips "Todos · Sem marcação · Com pendência" (já
  combinado).

### Pontos do colaborador (`CollaboratorPunchesPage`)

Capturas: `joao-colaborador-bia`, `joao-colaborador-bia-pendentes`.

- **Fiel**: "‹ Suporte" (nome da equipe) → avatar 56 + `h1` "Bia" + "Atendente · Suporte" + selo
  de hoje "Em jornada" (com "Hoje:" oculto); `PeriodFilter` + `SegmentedControl` "Todas ·
  Pendentes · Manuais"; totais no topo < 1024 e na coluna direita ≥ 1024; marcação pendente com
  fundo `warning-soft`, justificativa em bloco e **Rejeitar / Aprovar** de 44 px (50/50 < 1024, à
  direita ≥ 1024); "Pendentes" mostra só os dias com pendência. Marcação já analisada mostra
  "Analisada por Joao em 02/12 às 14:24".
- **Ajuste A-1**: nenhum item da navegação fica ativo nesta rota (nem no `SideNav`, nem na
  `BottomNav`) — o usuário perde a referência de onde está. O mockup (`data-nav="ponto"`) marca
  "Início", que é a origem (aba "Equipes" da tela principal).
- **Ajuste A-3**: o cabeçalho do mockup mostra, ao lado do selo de situação, o selo
  [`Hourglass` "N pendências" · `warning`]; o app mostra só a situação. Para o gerente é a
  informação que motivou abrir a tela.
- **Ajuste A-4**: a legenda dos totais diz "Marcações pendentes não entram no total. 1 marcação
  pendente no período." — o mockup põe o número primeiro ("1 marcação pendente no período ·
  pendentes não entram no total."). Vale também para o detalhe do membro, que usa o mesmo texto.
- **Aceitas**: "Um dia · Intervalo" global no `PeriodFilter`; aviso 409 sem o nome de quem
  decidiu; data "Não registra ponto desde" derivada; cartão "Pendências fora do período" não
  implementado (todas já combinadas).

### Empresa › Equipes (`TeamsPage`)

Capturas: `ana-empresa-equipes`.

- **Fiel**: título "Equipes" + "2 equipes" + primário "Nova equipe"; `TeamRow` de 64 px com nome
  e "2 colaboradores · Gerente: Joao" / "Gerentes: Lia e Rui"; botão `Ellipsis` 44 px por equipe;
  nota sobre "Sem equipe" no rodapé. No celular "Empresa" fica ativo na `BottomNav`; no computador
  "Equipes" fica ativo no `SideNav` — como em §12.1.
- **Aceita**: link de volta "‹ Voltar" em vez de "‹ Empresa" (padrão do `PageHeader` desde a 002;
  vale para todas as telas desta revisão).

### Gestão da equipe (`TeamDetailPage`)

Capturas: `ana-gestao-suporte` (responsável), `lia-gestao-vendas` (gerente).

- **Fiel**: `h1` + "2 colaboradores · 1 gerente"; três cartões — empilhados < 1024; colaboradores
  à esquerda e gerentes + convites numa coluna de 360 px ≥ 1024. Colaboradores com "Trocar
  cargo" (`Briefcase`) e "Remover" (`UserMinus`, `danger`) visíveis ≥ 1024 e `Ellipsis` 44 px
  < 1024. Gerentes com `ShieldCheck` `success`, "Não é colaborador desta equipe · Designado por
  Ana em 02/12/2026", "Designar gerente" e "Remover" (com `aria-label` "Remover a gerência de …",
  como no mockup) só para a responsável; Lia vê a lista sem ações + "Só o responsável designa ou
  remove gerentes." e "(você)" no próprio nome. Convites com "Gerar convite" e vazio "Nenhum
  convite ativo para esta equipe.".
- **Ajuste A-5**: na visão da gerente (linha sem botão "Remover"), a legenda do gerente encosta na
  borda direita do cartão a 1280 px — a linha tem `pr-2`, pensado para quando há botão.
- **Ajuste A-6**: o convite aparece como **cartão dentro do cartão** (borda + sombra do
  `InvitationRow` dentro do cartão "Convites da equipe", com recuo de 12 px). No mockup é uma linha
  da lista, separada por divisória, com "Compartilhar · Copiar link · Revogar" numa única linha de
  ações. A moldura dupla rouba largura na coluna de 360 px e faz "Revogar" cair sozinho numa
  terceira linha.
- **Aceita**: ações da equipe num secundário rotulado "··· Ações" em vez do `Ellipsis` só com
  ícone do mockup (rótulo visível é melhor).
- **Não verificado nas capturas**: ação desabilitada com motivo (FR-014), `MemberPickerModal`,
  confirmações e "também em …".

### Editor de cargo sem ponto (`PositionEditorPage`, `RecordsPunchesSwitch`)

Capturas: `ana-cargo-diretoria` (cargo já salvo como "Não registra ponto").

- **Fiel**: interruptor logo abaixo de "Nome do cargo", título + descrição + trilho `exempt`
  ligado com o botão à direita (posição + cor); alvo do `switch` 44 × 44 (`size-touch`); Modo,
  Dias úteis, Períodos e Carga fora do DOM; "Versões da jornada" com o selo `exempt`; resumo
  `exempt-soft` com `TimerOff`.
- **Ajuste A-7**: "Não registra ponto" aparece **quatro vezes** na mesma tela (título do
  interruptor, faixa no cartão do meio, selo em "Versões da jornada" e faixa no "Resumo"), e o
  "Resumo" perdeu a data — o mockup diz "Não registra ponto · a partir de 02/12/2026".
- **Aceitas**: para cargo já salvo e sem mudança, o app mostra o texto "Este cargo já não registra
  ponto. Para voltar a registrar, desligue o interruptor…" em vez do campo "Vale a partir de" (a
  vigência só faz sentido quando o valor muda — FR-004); só o rótulo e o `switch` são clicáveis,
  não a linha inteira (o alvo de 44 px está garantido).
- **Não verificado nas capturas**: variantes 4 (cargo novo) e 5 (aviso `warning` com membros
  afetados ao ligar/desligar).

### Detalhe do membro (`MemberDetailPage`)

Capturas: `ana-membro-bia`.

- **Fiel**: sem "Tornar gestor(a)"; `dl` com Entrou em / Cargo / Jornada / **Equipes**;
  marcações e horas do membro; ações "Trocar cargo", "Definir jornada própria", "Desativar Bia";
  histórico de cargo e jornada.
- **Ajuste A-8**: a linha "Equipes" mostra texto corrido ("Suporte"; várias equipes viram
  "Suporte, Vendas") e as equipes gerenciadas vão para uma linha `dt` separada. O mockup e o
  §12.13 pedem chips `tchip` por equipe, com `ShieldCheck` + "· gerente" nas que a pessoa
  gerencia, e "Sem equipe" em `text-muted`.

### Lista de membros do gerente (`MembersPage`)

Capturas: `joao-membros`.

- **Fiel**: filtro "Equipe" ("Todas as equipes" + equipes do gerente) ao lado de "Cargo"; só
  colaboradores das equipes do gerente (Bia, Lia); `RoleBadge` "Gerente" (`ShieldCheck`,
  `success`) para Lia; nenhuma ação de responsável visível.
- **Ajuste A-9**: falta a equipe de cada membro — o mockup traz a legenda "Atendente · Loja
  Centro, Loja Norte" na linha e o subtítulo "Colaboradores da Loja Centro e da Loja Norte" no
  cabeçalho; na tabela ≥ 1024 não há coluna de equipes. Com "Todas as equipes", o gerente de duas
  equipes não sabe de qual equipe é cada pessoa.

### Aprovações (`ApprovalsPage`)

Capturas: `joao-aprovacoes`.

- **Fiel**: filtro "Equipe" ao lado de "Cargo" (< 1024 empilhados; ≥ 1024 na linha do
  `SegmentedControl`); o gerente só vê colaboradores das suas equipes; cartão do membro,
  justificativa e Rejeitar/Aprovar como na 002.
- **Ajuste A-10**: a legenda do cartão do membro mostra só o cargo ("Atendente"); o §12.13 e o
  mockup pedem "Atendente · Suporte" (cargo · equipes do membro).
- **Aceitas**: filtro "Equipe" como `Select` (igual ao "Cargo") em vez do chip `Users` do mockup —
  mais consistente; subtítulo da 002 ("1 pendência · nenhum dia útil sem marcação") em vez de
  "Colaboradores da …".

### Histórico de quem não registra ponto (`HistoryPage`, `DayCard`)

Capturas: `nova-historico`.

- **Fiel**: dia sem ponto como `DayCard` recolhido, cabeçalho `text-muted`, selo [`TimerOff` Não
  registra ponto · `exempt`], sem saldo e sem "Incluir marcação"; totais com previsto 00:00.
- **Aceitas**: a legenda genérica "Marcações pendentes não entram no total." e a semana "00:00 /
  00:00 em andamento" continuam aparecendo para quem não registra (textos da 002, inofensivos).

### Acessibilidade (Princípio IX) — conferido nas capturas e no código

- Todos os selos têm texto + ícone de forma própria; nada depende só de cor.
- Alvos: abas 48 px, `TeamCard` ≥ 96 px, `CollaboratorRow` ≥ 64 px, chips 44 px, `Ellipsis` e
  `switch` em `size-touch` (44 px), Aprovar/Rejeitar 44 px.
- Nenhum texto cortado ou sobreposto a 390 px; nenhuma quebra de layout a 1280 px.
- Pendente (fora do alcance das capturas): leitor de tela (NVDA/TalkBack) para "Equipes, N
  pendências", `aria-label` composto do `TeamCard`/`CollaboratorRow` e o foco ao voltar da equipe
  aberta para o cartão de origem.

### Resumo

| Tela | Status | Itens |
|---|---|---|
| Tela principal (4 variantes) | Ajuste | A-2 |
| Lista / resumo de equipes | Fiel | — |
| Pontos do colaborador | Ajuste | A-1, A-3, A-4 |
| Empresa › Equipes | Fiel | — |
| Gestão da equipe | Ajuste | A-5, A-6 |
| Editor de cargo sem ponto | Ajuste | A-7 |
| Detalhe do membro | Ajuste | A-8 (+ A-4) |
| Lista de membros do gerente | Ajuste | A-9 |
| Aprovações | Ajuste | A-10 |
| Histórico de quem não registra | Fiel | — |

Totais: **0 bloqueantes · 10 ajustes · 14 aceitas** (5 já combinadas — aviso 409 sem nome, data
"desde" derivada, cartão "Pendências fora do período", "Um dia · Intervalo" global, chips
"Todos · Sem marcação · Com pendência" — e 9 novas: subtítulo curto da lista de equipes, "Voltar"
genérico, botão "Ações" rotulado, texto no lugar da vigência em cargo salvo, linha do interruptor
não inteira clicável, filtro "Equipe" como `Select`, subtítulo da 002 em Aprovações, legenda
genérica e semana 00:00/00:00 no Histórico sem ponto).

### Ajustes para o react-developer

1. **A-1 — Navegação sem item ativo nos pontos do colaborador.** Arquivos:
   `frontend/src/components/SideNav.tsx` e `frontend/src/components/BottomNav.tsx` (ou
   `navItems.ts`, para centralizar). O item `clock` (`/`, `end: true`) deve ficar ativo também
   quando `pathname.startsWith("/equipes/")` — mesma técnica do `inTeams` que o `SideNav` já usa
   para "Empresa". Resultado: "Início" destacado (fundo `primary-soft` + barra lateral no
   `SideNav`; pílula `primary-soft` + texto `primary` bold na `BottomNav`) e
   `aria-current="page"`.
2. **A-2 — Dois números de "pendências" na mesma tela.** Arquivos:
   `frontend/src/hooks/usePendingCount.ts`, `frontend/src/Contexts/ApprovalContext.tsx`,
   `frontend/src/pages/HomePage.tsx`. Os dois contadores devem contar a mesma coisa. Recomendado:
   quando o resumo das equipes estiver carregado, a navegação usa a mesma soma de
   `pendingPunches` da aba "Equipes" (qualquer data); sem resumo, mantém a contagem atual. Se a
   janela de 31 dias tiver de ficar, ao menos o texto oculto da navegação vira "N pendências nos
   últimos 31 dias" — mas os números visíveis continuarão diferentes, por isso a primeira opção é
   a recomendada.
3. **A-3 — Selo de pendências no cabeçalho do colaborador.** Arquivo:
   `frontend/src/pages/CollaboratorPunchesPage.tsx` (bloco `subtitle`, ao lado do
   `DaySituationBadge`). Quando `collaborator.pendingPunches > 0`, acrescentar na mesma fila
   (`flex flex-wrap gap-1.5`) o selo de 24 px `rounded-sm bg-warning-soft text-warning px-2
   text-caption font-semibold` com `Hourglass` 14 px `aria-hidden` + "1 pendência" / "N
   pendências" (o mesmo selo do `CollaboratorRow`). Com 0, nada.
4. **A-4 — Ordem da legenda dos totais.** Arquivo: o componente que renderiza `pendingNote`
   (resumo do período usado em `CollaboratorPunchesPage` e `MemberDetailPage`; chaves em
   `frontend/src/i18n/pt-BR.json`). Com N > 0: "1 marcação pendente no período · pendentes não
   entram no total." (número primeiro, separador "·", "pendentes" minúsculo). Com 0: manter
   "Marcações pendentes não entram no total.".
5. **A-5 — Legenda do gerente colada na borda.** Arquivo:
   `frontend/src/pages/TeamDetailPage.tsx`, `li` da lista de gerentes (hoje
   `py-2.5 pr-2 pl-4`). Usar `pr-4` quando não houver botão (`!isOwner`) e manter `pr-2` com o
   botão "Remover" — ou sempre `pr-4` e o botão com `-mr-2`.
6. **A-6 — Convite como cartão dentro de cartão.** Arquivos:
   `frontend/src/pages/TeamDetailPage.tsx` (lista de convites, hoje
   `ul className="flex flex-col gap-3 p-3"`) e `frontend/src/components/InvitationRow.tsx`. Criar
   uma variante `appearance="row"` do `InvitationRow` sem borda, sombra e raio, com padding
   14/16 px; a lista vira `ul className="divide-y divide-separator"` sem padding. "Compartilhar"
   e "Copiar link" (terciários `sm`) e "Revogar" (`danger-ghost` `sm`, `ml-auto`) ficam numa só
   linha, que quebra só se faltar espaço.
7. **A-7 — "Não registra ponto" repetido e Resumo sem data.** Arquivos:
   `frontend/src/pages/PositionEditorPage.tsx` / `frontend/src/components/ScheduleEditor.tsx`
   (cartão do meio e cartão "Resumo"). (a) No cartão do meio, tirar a faixa `exempt-soft`
   duplicada e deixar só o texto, com a data: "Este cargo não registra ponto desde 02/12/2026.
   Para voltar a registrar, desligue o interruptor e defina a jornada.". (b) No "Resumo", a faixa
   passa a dizer "Não registra ponto · a partir de 02/12/2026" (`effectiveFrom` da versão vigente,
   ou a vigência digitada quando houver mudança), como no mockup.
8. **A-8 — Equipes do membro em chips.** Arquivo: `frontend/src/pages/MemberDetailPage.tsx`
   (`dd` de `membros:teams.label`, hoje `teamNames.join(", ")`, e a linha `managedLabel`).
   Trocar por uma fila `flex flex-wrap gap-1.5` de chips (`h-7 inline-flex items-center gap-1
   rounded-full border border-separator bg-surface-2 px-2.5 text-caption font-semibold
   text-text`), um por equipe de `member.teams`; equipe de `member.managedTeams` ganha
   `ShieldCheck` 14 px `text-success` antes do nome e "· gerente" depois (se for colaborador e
   gerente da mesma equipe, um chip só). Remover a linha `managedLabel` separada. Sem nenhuma:
   "Sem equipe" em `text-muted`.
9. **A-9 — Equipe de cada membro na lista do gerente.** Arquivo:
   `frontend/src/pages/MembersPage.tsx`. (a) < 1024: legenda da linha "Atendente · Suporte"
   (cargo · nomes de `member.teams` unidos por ", "; sem equipe: "sem equipe"), mantendo "desde …"
   abaixo. (b) ≥ 1024: coluna "Equipes" entre "Cargo" e "Papel", com o mesmo texto. (c) Para o
   gerente (`!isOwner`), subtítulo no `PageHeader`: "Colaboradores da Suporte" / "Colaboradores
   da Loja Centro e da Loja Norte" (nomes de `managedTeams`).
10. **A-10 — Equipe na legenda do cartão de Aprovações.** Arquivo:
    `frontend/src/pages/ApprovalsPage.tsx` (legenda do membro, hoje só `member.position`).
    Mostrar "Atendente · Suporte" (cargo · equipes unidas por ", "). `PendingPanelMember` não traz
    equipes: o caminho preferido é a API devolver `teams` no painel (tarefa separada para o
    `dotnet-developer`, com o contrato definido antes); como alternativa só de frontend, cruzar
    `memberId` com `teams` da lista de membros já carregada.

---

## Feature 004 — revisão de contraste e foco (T004)

Tarefa T004 de [`specs/004-planos-assinatura/tasks.md`](../../specs/004-planos-assinatura/tasks.md).
Revisão **dos mockups** [`plan.html`](./screens/plan.html) e
[`plan-limits.html`](./screens/plan-limits.html) (o app ainda não implementa a 004), feita em
02/12/2026 com Chrome headless (molduras de 360 px e 1280 px) e o mesmo cálculo de luminância
relativa da WCAG 2.1 usado em `tokens.css`. Mínimos: 4,5:1 texto normal; 3:1 ícones, bordas de
controle, indicadores e anel de foco. **Nenhum token novo**: todas as peças recombinam cores já
existentes.

### Combinações novas

| Elemento | Combinação | Razão | Resultado |
|---|---|---|---|
| Selo "Plano atual" (sólido) | branco / `primary` | 7,84 | ✓ AA |
| Borda do cartão do plano atual (2 px) | `primary` / `surface` · / `bg` | 7,84 · 7,23 | ✓ (≥ 3:1) |
| Selo "economize X%" e "economize até 25%" | `primary` / `primary-soft` | 6,67 | ✓ AA |
| Selo "Muda em 02/12/2027" | `warning` / `warning-soft` | 6,09 | ✓ AA |
| Faixa "Pagamento simulado" | `text` / `primary-soft` · ícone `primary` | 13,21 · 6,67 | ✓ AAA / ✓ |
| Aviso de troca agendada (texto + "Cancelar mudança") | `text` / `warning-soft` · botão `primary` sobre `surface` | 13,91 · 7,84 | ✓ |
| `PlanUsage` — texto normal | `text` / `bg` e `surface` · "· 2 vagas em convites" `text-muted` / `surface` | ≥ 14,32 · 7,35 | ✓ AA |
| `PlanUsage` — "limite atingido" | `warning` / `bg` · / `surface` | 6,27 · 6,80 | ✓ AA |
| `PlanUsage` — "acima do limite" | `danger` / `surface` · / `warning-soft` (dentro do `OverLimitBanner`) | 6,57 · 5,89 | ✓ AA |
| Barra de uso — preenchimento × trilho | `primary` · `warning` · `danger` / `surface-2` | 6,83 · 5,92 · 5,72 | ✓ (≥ 3:1; a barra é redundante ao texto) |
| Segmento hachurado (vagas em convites) | listras `primary` / `surface-2` | 6,83 | ✓ — distinguível pela forma |
| `PlanLimitError` | `text` / `danger-soft` · ícone `danger` / `danger-soft` · link `primary` / `danger-soft` | 13,59 · 5,75 · 6,86 | ✓ AA |
| "Fale com o responsável…" | `text-muted` / `surface` · / `danger-soft` | 7,35 · 6,42 | ✓ AA |
| `OverLimitBanner` | `text` / `warning-soft` · ícone `warning` · explicação `text-muted` | 13,91 · 6,09 · 6,58 | ✓ AA |
| Resumo do modal (`dl` em `surface-2`) | `text` · `text-muted` / `surface-2` | 13,53 · 6,40 | ✓ AA |
| Selo "Esgotado" | `neutral` / `neutral-soft` | 6,25 | ✓ AA |
| Selos do histórico | Aprovado `success`/`success-soft` 5,44 · Recusado `danger`/`danger-soft` 5,75 · Sem cobrança `neutral`/`neutral-soft` 6,25 | — | ✓ AA |
| Stepper — borda dos botões | `border` / `surface` | 3,96 | ✓ (≥ 3:1) |
| "Nova equipe"/"Gerar convite" bloqueados | `text-disabled` / `surface-2` + motivo `text-muted` / `bg` | 2,64 + 6,77 | ✓ (desabilitado é isento — 1.4.3; o **motivo** tem contraste AA) |
| Ícone do estado vazio "Seu plano não permite criar equipes" | `primary` / `primary-soft` | 6,67 | ✓ |
| Aceite recusado (convidado) | ícone `warning` / `warning-soft` · Esgotado `neutral` / `neutral-soft` | 6,09 · 6,25 | ✓ |
| Offline da página de plano | ícone `offline` / `offline-soft` | 6,16 | ✓ |

### Foco

| Onde | Combinação | Razão | Demonstrado em |
|---|---|---|---|
| Botão "Fazer upgrade" do cartão | `focus` / `surface` (anel fora do botão) | 5,18 | `plan.html` var. 1 |
| "Confirmar" no modal de upgrade · "Fechar" no bloqueado | `focus` / `surface` | 5,18 | `plan.html` var. 4 e 7 |
| Opção do `BillingPeriodToggle` | `focus` / `surface-2` | 4,51 | `plan-limits.html` peças |
| `UpgradeLink inline` dentro de `PlanLimitError` | `focus` / `danger-soft` | 4,53 | `plan-limits.html` var. 8 |
| `UpgradeLink` dentro do `OverLimitBanner` / aviso de troca agendada | `focus` / `warning-soft` | 4,64 | — (mesmo anel) |
| Link da faixa/avisos `info` | `focus` / `primary-soft` | 4,40 | — |
| "Fazer upgrade" do estado vazio de equipes | `focus` / `surface` | 5,18 | `plan-limits.html` var. 1 |

Todos ≥ 3:1. O anel é `outline` (não `box-shadow`), então aparece no modo de alto contraste.

### Outros pontos verificados

- **Nada só por cor (1.4.1)**: plano atual = borda + "Plano atual" + `Check`; troca agendada =
  data escrita + `CalendarClock`; limite = "limite atingido"/"acima do limite" + ícone; reserva
  = hachura + "· N vagas em convites"; resultado do pagamento = texto + ícone; upgrade/downgrade
  = rótulo + `CircleArrowUp`/`CircleArrowDown`. Em escala de cinza, o cartão atual e os estados
  da barra continuam identificáveis.
- **Alvos ≥ 44 px**: botões 48 px (cartões, modal, stepper 48 × 48); opções do seletor 44 px;
  `UpgradeLink inline` com 44 px de altura; links dos passos do downgrade bloqueado 44 px;
  "Histórico de trocas" 56 px; linhas do histórico ≥ 64 px.
- **Ação bloqueada visível**: "Nova equipe" e "Gerar convite" ficam na tela com
  `aria-disabled` + `aria-describedby` para o motivo; o "Reativar" continua habilitado (o servidor
  decide) e a recusa aparece em linha.
- **Anúncios**: `role="alert"` só em respostas a uma ação (limite, pagamento recusado, downgrade
  bloqueado, aceite recusado); `role="status"` no `OverLimitBanner`; `role="note"` na faixa
  simulada; `PlanUsage` com `aria-label` completo e o texto visual `aria-hidden` (sem leitura dupla).
- **Seletor de periodicidade**: `radiogroup` com roving tabindex e setas (components.md §13.6).
- **360 px**: preços até "R$ 2.249,00" cabem numa linha (`white-space: nowrap` no valor); o
  título longo do modal bloqueado quebra em 2 linhas sem cortar; os quatro cartões empilham.
- **Pendências para o app**: conferir com leitor de tela (NVDA + Chrome, TalkBack) o nome
  acessível do bloco de preço ("R$ 399,00 por ano, equivale a R$ 33,25 por mês, economia de
  16,7%") e do `PlanUsage`; e conferir que o "R$ " do `Intl.NumberFormat` não quebra linha.

Totais: **0 combinações reprovadas**. Nenhuma cor existente mudou.

---

## Feature 004 — revisão das telas implementadas (T050)

Tarefa T050 de [`specs/004-planos-assinatura/tasks.md`](../../specs/004-planos-assinatura/tasks.md).
Comparação do **app real** (homologação, build de produção em `http://localhost:8081`, Chrome
headless, 360 px e 1280 px, 02/12/2026) com [`plan.html`](./screens/plan.html),
[`plan-limits.html`](./screens/plan-limits.html) e [`components.md` §13](./components.md#13-planos--feature-004).
Roteiro de dados: Ana (responsável da "Empresa P4 259045"), U2 (membro comum), U1 (designado
gerente da equipe Alfa durante o roteiro), uma convidada nova e uma empresa nova no Grátis
("Padaria Limpa", 1 membro). Estados percorridos, nesta ordem: Grátis acima do limite (11 de 10
colaboradores, 2 equipes) → U10 desativado e reativação recusada → upgrade para Equipe anual →
3 equipes criadas (5 de 5) → convite pendente de 1 vaga → upgrade para Empresa mensal → troca
agendada para Equipe mensal. A recusa do aceite por limite (visão do convidado) foi obtida
interceptando o `POST /accept` com o 422 `plan_limit_members` e a `mensagem` exata do contrato
(o servidor reserva a vaga do convite, então o caso real só acontece quando o limite cai depois).

Classificação igual à da T065: **bloqueante** (quebra o Princípio IX — contraste, informação só
por cor, alvo < 44 px, texto ilegível, layout quebrado), **ajuste** e **aceita**. Os ajustes
numerados (A-n) estão detalhados na lista final, com arquivo e correção.

### `/empresa/plano` — responsável (`PlanPage`, `PlanCard`, `BillingPeriodToggle`, `PlanUsage`)

Capturas: `p1-ana-plano`, `p1-ana-plano-historico`, `p2-ana-plano-equipe`,
`p2-ana-plano-equipe-mensal`, `p3-ana-plano-agendado`, `p4-gratis-plano`.

- **Fiel**: ordem da §13.8 (faixa "Pagamento simulado" → "Seu plano" → "Escolha o plano" +
  seletor → grade → "Histórico de trocas"); "Seu plano" em duas colunas a 1280 (identificação |
  uso) e empilhado a 360; "Sem cobrança · Sem vencimento" no Grátis, "Anual · R$ 399,00/ano ·
  Renova em 02/12/2027" no pago e "Vigente até 02/01/2027" com troca agendada; `PlanUsage` com
  "acima do limite" (`CircleAlert` + `danger`), "limite atingido" (`TriangleAlert` + `warning`)
  e o segmento hachurado de "· 1 vaga em convite"; "Sem equipes neste plano" (`Ban`) no Grátis.
- **Fiel — cartões**: 1 coluna a 360 e 4 colunas de altura igual a 1280; plano atual com borda
  2 px + selo sólido [`Check` Plano atual]; anual com "equivale a R$ 33,25/mês" + selo
  [`Percent` economize 16,7%]; valores com `nowrap` ("R$ 2.249,00" numa linha); destino da troca
  agendada com [`CalendarClock` Muda em 02/01/2027] e "Mudança já agendada"; "Fazer upgrade"
  (`primary`), "Mudar para mensal" e "Mudar para este plano" (`secondary` + `CircleArrowDown`).
  Texto oculto do preço confere: "R$ 399,00 por ano, equivale a R$ 33,25 por mês, economia de
  16,7%".
- **Fiel — troca agendada**: aviso `warning-soft` com `CalendarClock`, "**Muda para Equipe em
  02/01/2027.** Até lá, vale o plano Empresa; novos cadastros já seguem os limites do Equipe." e
  "Cancelar mudança" (`Undo2`) alinhado ao texto, como no mockup var. 2.
- **Fiel — histórico**: divulgação de 56 px fechada por padrão; linhas ≥ 64 px com título por
  `kind`, "02/12/2026 · Ana", valor e selos [Aprovado · `success`] / [Recusado · `danger`] /
  [Sem cobrança · `neutral`].
- **Ajuste A-5**: no Grátis (e em qualquer plano menor) o botão "Mudar para este plano" quebra em
  **duas linhas** dentro do botão de 48 px a 1280 (cartão de ~232 px). Os textos "Seu plano hoje"
  e "Mudança já agendada" ficam à esquerda; no mockup são centralizados.
- **Ajuste A-7**: a 360 px o selo "economize até 25%" da opção "Anual" quebra em duas linhas e o
  ícone `Percent` se separa do texto; o seletor cresce para ~74 px. No mockup o selo cabe numa
  linha.
- **Aceita**: a coluna de uso de "Seu plano" mostra os limites **efetivos** do contrato
  (`limits` = mínimo com o agendado): com Empresa → Equipe agendado aparece "10 de 30
  colaboradores · 5 de 5 equipes · limite atingido". O mockup var. 2 mostra os limites do plano
  vigente; o app segue `api.md`, e o aviso ("novos cadastros já seguem os limites do Equipe")
  explica o número. Vale corrigir o mockup numa próxima revisão.
- **Aceita (já combinada)**: histórico sem "vale em" na linha de agendamento.

### `/empresa/plano` — não responsável

Capturas: `p1-u2-plano`, `p3-u2-plano-agendado`.

- **Fiel**: rótulo "Plano da empresa"; aviso `info` único "Só o responsável pela empresa pode
  trocar o plano." acima da grade; cartões sem nenhuma ação; sem "Histórico de trocas"; sem
  "Cancelar mudança" no aviso de troca agendada.
- **Ajuste A-9**: o título da grade continua "Escolha o plano" — um convite a uma ação que esta
  pessoa não pode fazer. O mockup var. 3 usa "Planos".

### Modais de troca (`PlanChangeModal`)

Capturas: `p1-ana-modal-upgrade`, `p1-ana-modal-upgrade-anual`, `p2-ana-modal-bloqueado`,
`p2-ana-modal-anual-mensal`, `p3-ana-modal-downgrade`, `p3-ana-modal-upgrade-com-agendamento`,
`p3-ana-modal-teclado`.

- **Fiel — upgrade**: título "Fazer upgrade para o plano Empresa"; resumo Plano · Periodicidade
  · Valor ("R$ 959,00 por ano" + "equivale a R$ 79,92/mês") · Quando vale ("Agora — vigência até
  02/12/2027"); ganho com `CircleArrowUp` "Até 15 equipes e 100 colaboradores"; faixa simulada;
  "Confirmar" (48 px, largura total a 360) e "Cancelar"; com troca agendada, aviso "A mudança
  agendada para Equipe será cancelada.".
- **Fiel — agendado**: "Mudar para o plano Equipe" / "Mudar o plano Equipe para mensal", "Em
  02/12/2027, no fim do período já pago", aviso `CalendarClock` "Até lá, o plano Equipe continua
  anual." e "No dia da mudança, o pagamento simulado do novo plano é feito.".
- **Fiel — bloqueado**: aberto direto no estado C (pré-cálculo no cliente); `Notice danger` "Exclua
  2 equipes para mudar para o plano Grátis."; passo numerado "Excluir 2 equipes · Hoje são 2; o
  plano Grátis não permite equipes." com "Ir para Equipes" (44 px); "Nada foi alterado. O Pontua
  não desativa nada sozinho."; só "Fechar" no rodapé.
- **Foco**: aberto pelo teclado (Tab + Enter), o foco inicial cai em "Fechar"/"Confirmar" com o
  anel visível (`:focus-visible`, 3 px `focus`, deslocamento 2 px). Aberto pelo toque não há anel,
  que é o comportamento esperado.
- **Ajuste A-6**: o resumo (`dl`) aparece solto no corpo do modal; no mockup (var. 4 e 6) e na
  tabela de contraste da T004 ("Resumo do modal — `dl` em `surface-2`") ele fica num bloco
  `surface-2` arredondado, que separa os dados da troca dos avisos.
- **Ajuste A-8**: a descrição visível do modal ("O pagamento é feito agora e o novo plano vale na
  hora." / "A mudança vale no fim do período já pago.") repete o "Quando vale" e, presa ao
  `pr-12` do cabeçalho, quebra cedo ("…período já / pago."). Não existe no mockup.
- **Aceita**: "Pagamento simulado" e "No dia da mudança…" em dois blocos (faixa + legenda) em
  vez de um texto só como no mockup var. 6 — a faixa é o mesmo componente da página.

### `/empresa` — item "Plano" e `OverLimitBanner`

Capturas: `p1-ana-empresa`, `p1-u2-empresa`, `p2-ana-empresa`, `p3-ana-empresa-agendado`.

- **Fiel**: banner `warning-soft` com `TriangleAlert`, título "Sua empresa está acima do limite do
  plano Grátis.", "11 de 10 colaboradores · acima do limite", explicação e "Fazer upgrade"; some
  quando a empresa volta a caber. Item "Plano" (`CreditCard`) entre "Equipes" e "Configurações",
  para todos (U2 vê só "Plano"); legenda "Grátis" e "Empresa · muda para Equipe em 02/01/2027".
- **Ajuste A-1**: a 1280 px o "Fazer upgrade" do banner ocupa a **largura toda** (~900 px); a
  §13.5 pede largura automática ≥ 1024 (o mockup var. 11 mostra o botão do tamanho do texto).
- **Ajuste A-2**: a linha das equipes no Grátis ("2 equipes · o plano Grátis não permite
  equipes") sai como texto comum, sem o ícone `CircleAlert` e sem o trecho de estado em `danger`
  que a linha dos colaboradores tem logo acima. No mockup var. 11 as duas linhas têm o mesmo
  tratamento; no app só uma delas parece um problema.
- **Aceita (já combinada)**: legenda do item "Plano" sem periodicidade ("Empresa", não "Empresa
  · mensal").

### `/empresa/equipes` — Grátis e no limite (`TeamsPage`, `TeamsView`)

Capturas: `p4-gratis-equipes`, `p4-gratis-foco-upgrade-vazio`, `p4-gratis-home`,
`p1-ana-equipes`, `p2-ana-equipes`, `p2-ana-equipes-limite`, `p2-ana-equipes-limite-foco`.

- **Fiel — Grátis**: sem "Nova equipe"; `EmptyState` com `LayoutGrid` em círculo `primary-soft`,
  "Seu plano não permite criar equipes", o texto do §13.10 e "Fazer upgrade" (anel de foco
  visível). Na tela principal (`TeamsView`) o "Criar equipe" virou "Seu plano não permite criar
  equipes." + `UpgradeLink`.
- **Fiel — no limite**: "5 de 5 equipes · limite atingido" com barra `warning`; "Nova equipe"
  visível, `aria-disabled`, **focável** (anel visível) e ligado ao motivo "Seu plano permite até
  5 equipes."; "Fazer upgrade" logo abaixo. Com 2 de 5 (`p2-ana-equipes`) o botão fica normal.
- **Ajuste A-1 (mesma causa)**: no estado vazio do Grátis, a 360 px, o "Fazer upgrade" tem
  largura automática (177 px); a §13.3 pede `w-full` < 1024 (o mockup var. 1 mostra o botão de
  ponta a ponta).
- **Ajuste A-4**: a 1280 px o motivo "Seu plano permite até 5 equipes." fica alinhado à direita
  sob o botão, mas o "Fazer upgrade" fica alinhado à **esquerda** da coluna (o `self-start` do
  `UpgradeLink inline` vence o `lg:items-end`), e a coluna mais alta empurra o "‹ Voltar" para
  baixo. A 360 px a ordem é botão → motivo → link → uso; no mockup var. 2 o uso vem antes.
- **Aceita**: Grátis **com** equipes antigas (empresa acima do limite) mostra a lista, sem "Nova
  equipe", com "Seu plano não permite criar equipes." + "Fazer upgrade" acima — caso que o
  mockup não cobre; a solução é coerente com o estado vazio.

### `/empresa/convites` + modal de novo convite (`InvitationsPage`, `NewInvitationModal`, `NumberStepper`, `InvitationRow`)

Capturas: `p1-ana-convites`, `p2-ana-convites`, `p2-ana-modal-convite`, `p2-ana-stepper-erro`,
`p2-u1-equipe-modal-convite`, `p4-gratis-modal-convite`.

- **Fiel — sem vagas**: "11 de 10 colaboradores · acima do limite"; "Gerar convite"
  `aria-disabled` + motivo "Sem vagas: 11 colaboradores ocupam o limite de 10." + "Fazer
  upgrade"; o estado vazio não repete o botão.
- **Fiel — lista**: "Vale até 09/12 · 0 de 1 uso · criado em 02/12"; selo [`UserCheck` Esgotado ·
  `neutral`] sem Compartilhar/Copiar/Revogar; filtro "Situação" com "Esgotados".
- **Fiel — stepper**: rótulo "Quantas pessoas podem usar este convite"; botões 48 × 48 com
  "Diminuir"/"Aumentar", "−" desabilitado em 1; máximo = vagas livres ("De 1 a 20" no Equipe com
  10 membros; "De 1 a 19" com 1 vaga reservada; "De 1 a 9" no Grátis limpo); fora do intervalo o
  erro "Escolha de 1 a 19 pessoas." aparece no campo, com borda `danger` e ícone.
- **Ajuste A-3**: o campo central do stepper **estica** até ocupar a linha (~216 px a 360 px); a
  §13.10 e o mockup var. 4 pedem 72 px, com os três controles agrupados à esquerda.
- **Ajuste A-4 (mesma regra)**: a 1280 px o "Gerar convite" bloqueado fica no canto direito do
  cabeçalho e o motivo + "Fazer upgrade" ficam à esquerda, sob a barra de uso — longe do botão que
  explicam. A 360 px o botão vem antes do uso (mockup var. 5: uso → botão → motivo → link).
- **Ajuste A-10**: nos convites esgotados a legenda é "criado em 02/12 · 2 de 2 usos"; no mockup
  var. 5 os usos vêm primeiro ("2 de 2 usos · criado em 28/11"), como já acontece nos ativos
  ("Vale até … · 0 de 1 uso · criado em …").
- **Ajuste A-11**: o modal não mostra o uso ("7 de 10 colaboradores · 1 vaga em convite" do
  mockup var. 4, abaixo do stepper). Para a responsável o número está na página atrás da folha,
  mas o gerente só gera convites pela gestão da equipe (`/empresa/convites` é só do responsável)
  e, com vagas, não vê o uso em lugar nenhum — só o "De 1 a 19".
- **Aceitas**: título "Novo convite" e "Validade (dias)" em campo numérico (da 002); "Sem vagas:
  11 colaboradores ocupam o limite de 10." também quando a empresa já passou do limite.
  **Já combinadas**: gerente vê uso/bloqueio dentro do modal; filtro "Esgotados" no plural.

### Reativar membro recusado (`MemberDetailPage`)

Capturas: `p1-ana-membro-reativar`, `p1-ana-membro-reativar-recusado`.

- **Fiel**: "Reativar U10" (`secondary`, `UserCheck`) habilitado mesmo no limite; depois da
  confirmação, `PlanLimitError` em linha logo abaixo do botão, `danger-soft` com `CircleAlert`,
  "Seu plano permite até 10 colaboradores." e "Fazer upgrade" (44 px). Igual nas duas larguras.
- **Aceita**: a confirmação "Reativar U10?" antes da chamada (fluxo da 002) — o mockup var. 8 só
  mostra o resultado.

### Aceite do convidado (`InvitePage`)

Capturas: `p1-convidado-esgotado`, `p1-anon-esgotado`, `p2-convidado-convite`,
`p2-convidado-limite`.

- **Fiel — esgotado**: círculo `neutral-soft` com `UserCheck`, "Este convite já foi usado", texto
  do §13.10 e "Ir para o Pontua"; igual logado e sem sessão.
- **Fiel — recusa por limite**: círculo `warning-soft` com `Users`, "Não foi possível entrar na
  Empresa P4 259045", a `mensagem` do contrato sem reescrita ("Esta empresa atingiu o limite de
  colaboradores do plano. Fale com o responsável da empresa."), "O convite continua valendo até
  09/12/2026." e nenhum link de upgrade.
- **Aceita**: o bloco não tem `role="alert"` (mockup var. 9), mas o foco vai para o `h1` "Não foi
  possível entrar…", que é anunciado — mesma solução dos outros estados do convite.

### Acessibilidade (Princípio IX) — conferido nas capturas e no DOM

- **Alvos**: nenhum controle novo da 004 abaixo de 44 px em 360 ou 1280 (varredura de todos os
  `a`, `button`, `input` e `[role=radio]` visíveis). Opções do seletor 48 px a 1280 (66 px a 360,
  ver A-7); botões dos cartões, do modal e do stepper 48 px; "Nova equipe" 44 px; `UpgradeLink
  inline` e links dos passos do bloqueio 44 px; divulgação do histórico 56 px. Fora do escopo,
  já existentes: "Instalar app" do `SideNav` com 36 px de altura e os nomes da tabela de membros
  com 20 px (a linha toda é o alvo).
- **Foco**: anel 3 px `focus` + 2 px nas opções do seletor (roving tabindex: só a marcada recebe o
  Tab), nos botões dos cartões, no "Nova equipe" bloqueado e no "Fazer upgrade" do estado vazio.
- **Nada só por cor**: estados de uso com texto + ícone; plano atual com borda + selo escrito +
  `Check`; troca agendada com data + `CalendarClock`; resultados do histórico com texto + ícone.
  A linha das equipes do `OverLimitBanner` (A-2) tem o texto, só falta o ícone e a cor de estado
  da linha vizinha — não é informação só por cor, por isso não é bloqueante.
- **Textos**: acentos e cedilhas corretos em todas as telas; mensagens de limite iguais às do
  `api.md` ("Seu plano permite até 10 colaboradores.", "Seu plano permite até 5 equipes.",
  "Seu plano não permite criar equipes.", aceite do convidado). Nenhum transbordo horizontal a
  360 px.
- **Pendente (fora do alcance das capturas)**: leitor de tela (NVDA/TalkBack) no `aria-label` do
  `PlanUsage` e do bloco de preço; offline da página de plano; pagamento recusado no modal (o
  ambiente aprovou todas as tentativas deste roteiro).

### Resumo

| Tela | Status | Itens |
|---|---|---|
| `/empresa/plano` — responsável | Ajuste | A-5, A-7 |
| `/empresa/plano` — não responsável | Ajuste | A-9 |
| Modais de troca | Ajuste | A-6, A-8 |
| `/empresa` — item Plano + `OverLimitBanner` | Ajuste | A-1, A-2 |
| `/empresa/equipes` — Grátis e no limite | Ajuste | A-1, A-4 |
| `/empresa/convites` + modal | Ajuste | A-3, A-4, A-10, A-11 |
| Reativar recusado | Fiel | — |
| Aceite do convidado (esgotado e limite) | Fiel | — |

Totais: **0 bloqueantes · 11 ajustes · 12 aceitas** (4 já combinadas — item "Plano" sem
periodicidade, histórico sem "vale em", uso/bloqueio do gerente no modal, filtro "Esgotados" — e
8 novas: limites efetivos em "Seu plano", faixa simulada + legenda separadas no modal, Grátis com
equipes antigas, título "Novo convite", "Validade (dias)", "Sem vagas" acima do limite,
confirmação antes de reativar, aceite recusado sem `role="alert"`).

Estado em que a empresa P4 ficou: plano **Empresa mensal** (vigente até 02/01/2027) com **troca
agendada para Equipe mensal**; 10 membros ativos (U10 desativado), 5 equipes (Alfa, Beta, Gama,
Delta, Épsilon), U1 gerente da Alfa, 1 convite pendente de 1 vaga. Empresa extra "Padaria Limpa"
(Grátis, 1 membro) criada para o Grátis limpo.

### Ajustes para o react-developer

1. **A-1 — Largura do `UpgradeLink variant="button"`.** Arquivos:
   `frontend/src/components/UpgradeLink.tsx`, `frontend/src/components/OverLimitBanner.tsx`,
   `frontend/src/pages/TeamsPage.tsx`. A regra é uma só: `w-full` < 1024 e largura do conteúdo
   ≥ 1024. Hoje o pai em `flex-col` estica o link a 1280 (banner) e o `EmptyState` encolhe a 360.
   No `UpgradeLink` (variante `button`) usar `w-full lg:w-auto lg:self-start`; no `TeamsPage`,
   passar ao `EmptyState` a ação embrulhada em `div className="w-full lg:w-auto"` (sem mudar o
   `EmptyState` das outras telas).
2. **A-2 — Linha das equipes no `OverLimitBanner`.** Arquivos:
   `frontend/src/components/OverLimitBanner.tsx` e `frontend/src/i18n/pt-BR.json`
   (`plano:usage.teamsNotAllowed`). Renderizar como a linha do `PlanUsage` acima do limite:
   `CircleAlert` 16 px `text-danger` + "2 equipes" (`text-text` 600) + `span` "· o plano Grátis não
   permite equipes" (`text-danger` 650). Separar a chave em `teamsCount` ("{{count}} equipes") e
   `teamsNotAllowedState` ("· o plano {{plan}} não permite equipes"), e dar ao bloco
   `role="group"` + `aria-label` "Equipes: 2, o plano Grátis não permite equipes", com o texto
   visível `aria-hidden` (mesma regra do `PlanUsage`).
3. **A-3 — Campo do stepper com 72 px.** Arquivo: `frontend/src/components/NumberStepper.tsx`
   (e, se preciso, `frontend/src/components/fieldStyles.ts`). O `cn` só concatena, então o
   `w-full` de `fieldInputClasses` vence o `w-[72px]`. Opções: acrescentar a `fieldInputClasses`
   um parâmetro `fullWidth = true` e chamar com `false` no stepper; ou envolver o `input` num
   `div className="w-[72px] shrink-0"`. Resultado: [− 48] [72] [+ 48] com `gap-2`, agrupados à
   esquerda; ajuda e erro continuam embaixo, na largura toda.
4. **A-4 — Ação bloqueada junto do motivo.** Arquivos: `frontend/src/pages/InvitationsPage.tsx`,
   `frontend/src/pages/TeamsPage.tsx`, `frontend/src/components/UpgradeLink.tsx`. (a) No
   `UpgradeLink inline`, trocar o `self-start` fixo por uma prop `align?: "start" | "end"`
   (padrão `start`; `end` → `lg:self-end`), porque o `cn` não resolve conflito de classes. (b) Em
   `/empresa/convites`, quando `noSeats`, levar o motivo "Sem vagas: …" e o `UpgradeLink` para a
   mesma coluna do botão no `PageHeader` (igual ao `TeamsPage`): `flex flex-col gap-1
   lg:items-end`, motivo `text-caption text-muted lg:max-w-[320px] lg:text-right`,
   `UpgradeLink align="end"`. O `PlanUsage` fica sozinho logo abaixo do cabeçalho. (c) No
   `TeamsPage`, `UpgradeLink align="end"`. Com isso o motivo fica sempre colado ao botão que ele
   explica, nas duas larguras.
5. **A-5 — Ação do `PlanCard` numa linha.** Arquivos: `frontend/src/components/PlanCard.tsx`,
   `frontend/src/i18n/pt-BR.json` (`plano:card.downgrade`). Rótulo visível "Mudar para
   {{plan}}" ("Mudar para Grátis", "Mudar para Equipe") — o `aria-label` já traz plano e período;
   [`components.md` §13.7](./components.md#137-plancard) foi atualizado. Acrescentar
   `whitespace-nowrap` ao rótulo dos botões do cartão. "Seu plano hoje" e "Mudança já agendada"
   com `text-center` e altura mínima de 48 px (`min-h-12 grid place-items-center`), para a base
   dos quatro cartões ficar alinhada como no mockup.
6. **A-6 — Resumo do modal em bloco.** Arquivo: `frontend/src/components/PlanChangeModal.tsx`
   (`dl aria-label="Resumo da troca"`). Acrescentar `rounded-control bg-surface-2 px-3.5 py-3`.
   `dt text-muted` e `dd` 650 continuam (contraste conferido na T004: 13,53 e 6,40 sobre
   `surface-2`).
7. **A-7 — Selo do seletor numa linha a 360 px.** Arquivo:
   `frontend/src/components/BillingPeriodToggle.tsx`. Na opção "Anual", empilhar rótulo e selo
   (`flex-col gap-0.5`: rótulo com o `Check` numa linha, selo embaixo) e dar ao selo
   `whitespace-nowrap px-1.5`. Alvo: opções de 52–56 px a 360, sem quebra dentro do selo; a 1280
   o visual atual se mantém.
8. **A-8 — Descrição do modal de troca.** Arquivo: `frontend/src/components/PlanChangeModal.tsx`.
   Manter o `ModalDescription` (o Radix usa como descrição acessível) com `className="sr-only"`
   — a informação visível já está em "Quando vale". Alternativa, se preferirem mantê-la visível:
   mover a frase para a primeira linha do corpo, fora do cabeçalho com `pr-12`.
9. **A-9 — Título da grade para quem não é responsável.** Arquivos:
   `frontend/src/pages/PlanPage.tsx` (`h2#plano-escolha`) e `frontend/src/i18n/pt-BR.json`.
   `canManage ? "Escolha o plano" : "Planos"` (chave nova `plano:page.plans`).
10. **A-10 — Ordem da legenda dos convites esgotados e vencidos.** Arquivo:
    `frontend/src/components/InvitationRow.tsx`. Para `used`: "2 de 2 usos · criado em 02/12";
    para `expired`: "Venceu em 25/11 · 0 de 1 uso" (mockup var. 5). Ativos ficam como estão.
11. **A-11 — Uso do plano no modal de convite.** Arquivo:
    `frontend/src/components/NewInvitationModal.tsx`. Logo abaixo do `NumberStepper` (antes do
    `PlanLimitError` e do rodapé), `PlanUsage kind="members" showBar={false}` com
    `used`/`reserved`/`limit` de `company.plan`, para todos os papéis. Sem `company.plan`, nada.

Nenhum bloqueante: as diferenças são de alinhamento, largura e hierarquia; contraste, foco, alvos
e textos passam em todas as telas revisadas.

---

## Feature 004 — adendo de cargos: revisão de contraste e foco (T052)

Tarefa T052 de [`specs/004-planos-assinatura/tasks.md`](../../specs/004-planos-assinatura/tasks.md).
Revisão **dos mockups** novos de [`plan-limits.html`](./screens/plan-limits.html) (var. 12–20 e
peças da var. 21) e das linhas de cargos em [`plan.html`](./screens/plan.html) (var. 1–4, 6 e 8),
feita em 02/12/2026 com Chrome headless (molduras de 360 px e 1280 px, conferindo que nenhuma
moldura corta conteúdo) e o mesmo cálculo de luminância relativa da WCAG 2.1. Especificação em
[`components.md` §13.12](./components.md#1312-cargos--limite-arquivar-e-excluir-adendo).
**Nenhum token novo**; a única peça nova de CSS é a variante `neutral` do `Notice`, que reaproveita
`neutral-soft`/`neutral`.

### Combinações novas

| Elemento | Combinação | Razão | Resultado |
|---|---|---|---|
| Selo "Arquivado" | `neutral` / `neutral-soft` | 6,25 | ✓ AA |
| `Notice neutral` (cargo arquivado) — texto · ícone | `text` / `neutral-soft` · `neutral` / `neutral-soft` | 13,69 · 6,25 | ✓ AAA / ✓ |
| Legendas do cartão arquivado ("Arquivado em…", "Já teve colaboradores…") | `text-muted` / `surface` | 7,35 | ✓ AA |
| "Nenhum membro hoje" (linha ativa) | `text-subtle` / `surface` | 5,74 | ✓ AA |
| `PlanUsage` cargos "limite atingido" | `warning` / `bg` | 6,27 | ✓ AA |
| "Desarquivar" / "Arquivar cargo" (`secondary`) — texto · borda | `primary` / `surface` · `border` / `surface` | 7,84 · 3,96 | ✓ |
| "Excluir" / "Excluir cargo" (`danger-ghost`) | `danger` / `surface` | 6,57 | ✓ AA |
| "Excluir cargo" no modal (`danger` cheio) | branco / `danger` | 6,57 | ✓ AA |
| Motivo das ações bloqueadas (`.why`) | `text-muted` / `surface` · / `bg` | 7,35 · 6,77 | ✓ AA |
| "Novo cargo" / "Arquivar" / "Excluir" bloqueados | `text-disabled` / `surface-2` | 2,64 | ✓ isento (1.4.3); o **motivo** escrito é AA |
| `PlanLimitError` dentro do cartão arquivado | `text` / `danger-soft` · link `primary` / `danger-soft` | 13,59 · 6,86 | ✓ AA |
| Aviso da aba Arquivados (`Notice info`) | `text` / `primary-soft` | 13,21 | ✓ AAA |
| Lista do modal de confirmação — texto · ícones | `text` / `surface` · `text-muted` / `surface` | ≥ 14 · 7,35 | ✓ |
| 409 no modal | `text` / `danger-soft` · ícone `danger` | 13,59 · 5,75 | ✓ AA |
| Períodos só leitura — número · horário | `text` / `surface-2` · `text-muted` / `surface` | 13,53 · 7,35 | ✓ AA |
| Linha "Até 3 cargos" nos cartões de plano (ícone `Briefcase`) | `text` / `surface` · ícone `text-muted` | ≥ 14 · 7,35 | ✓ |

### Foco

| Onde | Combinação | Razão | Demonstrado em |
|---|---|---|---|
| Opção "Ativos" da alternância | `focus` / `surface-2` | 4,51 | `plan-limits.html` var. 12 |
| "Arquivar cargo" no editor | `focus` / `surface` | 5,18 | var. 15 |
| "Arquivar cargo" no modal (confirmação e 409) | `focus` / `surface` | 5,18 | var. 17 e 19 |
| "Cancelar" no modal de excluir (foco inicial, `tone="danger"`) | `focus` / `surface` | 5,18 | var. 18 |
| "Fazer upgrade" no `PlanLimitError` do cartão | `focus` / `danger-soft` | 4,53 | var. 14 |
| Link dentro do `Notice neutral` (se houver) | `focus` / `neutral-soft` | 4,56 | — |
| "Fechar" no downgrade bloqueado por cargos | `focus` / `surface` | 5,18 | `plan.html` var. 8 |

Todos ≥ 3:1. O anel do botão `danger` fica fora do botão (offset 2 px), sobre `surface`; contra o
próprio vermelho seria 1,27:1, por isso o offset é obrigatório.

### Outros pontos verificados

- **Nada só por cor**: arquivado = selo escrito + `Archive` + aviso; bloqueio = motivo escrito
  ligado por `aria-describedby`; limite = "limite atingido" + ícone; arquivar × excluir = rótulo +
  ícone diferente (`Archive` × `Trash2`), não só azul × vermelho.
- **Alvos ≥ 44 px**: alternância 44 px; link do cartão arquivado 64 px; ações `sm` 44 px;
  botões do editor e dos modais 48 px; linhas de período só leitura 44 px.
- **Ações bloqueadas visíveis**: "Novo cargo" no limite e "Arquivar"/"Excluir" com membros ficam na
  tela, com o motivo e o caminho (upgrade ou "Ir para Membros"). "Desarquivar" fica habilitado e
  a recusa aparece em linha.
- **Só leitura sem campos desabilitados**: o cargo arquivado mostra os dados em texto (AA), não em
  `input disabled` (2,64:1).
- **Anúncios**: `role="alert"` só em resposta a ação (recusa ao desarquivar, 409, 422 do arquivar,
  downgrade bloqueado); o aviso de cargo arquivado é conteúdo estático, sem `role`.
- **360 px**: "Arquivado em 15/11/2026 · Seg–Sáb · 40 h/semana" quebra só entre itens (espaço
  inseparável antes de "h/semana"); "Desarquivar" e "Excluir" cabem na mesma linha do rodapé.
- **Pendências para o app**: conferir com leitor de tela o nome do link do cartão arquivado
  ("Padeiro, Arquivado, Arquivado em 15/11/2026…") e o anúncio da troca de título do modal no 409.

Totais: **0 combinações reprovadas**. Nenhuma cor existente mudou.

---

## Feature 004 — adendo de cargos: revisão das telas implementadas (T069)

Tarefa T069 de [`specs/004-planos-assinatura/tasks.md`](../../specs/004-planos-assinatura/tasks.md).
Comparação do **app real** (homologação, build de produção em `http://localhost:8081`, Chrome
headless, 360 px e 1280 px, 02/12/2026) com [`plan-limits.html`](./screens/plan-limits.html)
var. 11–21, as linhas de cargos de [`plan.html`](./screens/plan.html) (var. 1–4 e 8) e
[`components.md` §13.12](./components.md#1312-cargos--limite-arquivar-e-excluir-adendo).
Roteiro de dados, todo pela API: "Mercado Cargos" no **Grátis** com 3 de 3 cargos ativos
(Responsável, Caixa com 1 membro ativo, Estoquista sem membros) e 2 arquivados (Padeiro, que já
teve colaborador — membro desativado antes de arquivar —, e Atendente, que nunca teve);
"Padaria Seis" no **Equipe mensal** com 6 cargos. Dois estados foram obtidos interceptando a
resposta no navegador, porque a API não os produz neste roteiro: o **409** da exclusão (o app só
mostra "Excluir" em cargo sem histórico, então o 409 real só acontece em corrida) e o
**`OverLimitBanner`** com a linha de cargos (a "Padaria Seis" com o `GET /companies/{id}`
devolvido como Grátis, 6 de 3 cargos — não dá para forçar o Grátis com > 3 cargos pela API).
Os fluxos de sucesso (arquivar, excluir, desarquivar com vaga) não foram executados.

Classificação igual à da T050: **bloqueante** (quebra o Princípio IX — contraste, informação só
por cor, alvo < 44 px, texto ilegível, layout quebrado), **ajuste** e **aceita**. Desvios já
combinados e não repetidos abaixo: modais sem número de convites afetados; cartão "Histórico" sem
contagem de pessoas; selo "Arquivado" abaixo do `h1` no editor em leitura.

### `/empresa/cargos` — no limite, Ativos | Arquivados (`PositionsPage`)

Capturas: `c1-cargos-ativos`, `c1-cargos-ativos-foco-novo`, `c1-cargos-arquivados`,
`c1-cargos-desarquivar-recusado`.

- **Fiel**: ordem da §13.12 (cabeçalho com "3 ativos · 2 arquivados" → `PlanUsage` "3 de 3
  cargos · limite atingido" com `TriangleAlert` e barra `warning` → alternância → lista); "Novo
  cargo" bloqueado visível com `aria-disabled`, motivo "Seu plano permite até 3 cargos." e
  "Fazer upgrade" logo abaixo — a 360 botão em largura total, a 1280 coluna à direita alinhada
  pela direita (regra A-4 da T050). Foco de teclado no botão bloqueado: anel 3 px `focus` +
  2 px, 44 px de altura.
- **Fiel — alternância**: "Ativos (3)" · "Arquivados (2)", 44 px, largura total a 360 e 400 px a
  1280; `?situacao=arquivados` na URL.
- **Fiel — aba Arquivados**: `Notice info` com o complemento do limite ("…com 3 de 3 cargos,
  libere uma vaga ou faça upgrade antes."); cartões com nome 650 + selo [`Archive` Arquivado],
  "Arquivado em 02/12/2026 · …" e a segunda legenda certa por cargo ("Nunca teve colaboradores."
  / "Já teve colaboradores, por isso não pode ser excluído."); "Excluir" (`danger-ghost`) **só**
  no cargo sem histórico, à direita; "Desarquivar" (`secondary`) nos dois.
- **Fiel — desarquivar recusado**: `PlanLimitError` dentro do cartão, abaixo do rodapé, com a
  `mensagem` da API e "Fazer upgrade"; o resto da lista não se mexe.
- **Aceita**: a legenda do cartão arquivado traz o resumo completo da jornada ("Seg–Sex · 2
  marcações · 40 h/semana") — o mockup mostra só dias e carga; é o mesmo resumo da linha ativa e
  quebra só entre itens a 360.
- **Ajuste**: voltar diz "Voltar" (padrão do `PageHeader`) em vez de "Empresa" (**A-2**).

### Editor de cargo ativo — bloco "Arquivar ou excluir" (`PositionEditorPage`)

Capturas: `c1-editor-vazio`, `c1-editor-membros`.

- **Fiel**: bloco próprio com `h2` "Arquivar ou excluir"; a 1280 segundo cartão do `aside`, abaixo
  de "Resumo"; a 360 depois do cartão com "Salvar cargo". Sem membros: "Arquivar cargo"
  (`secondary` + `Archive`) e "Excluir cargo" (`danger-ghost` + `Trash2`), cada um com a sua
  legenda. Com 1 membro ativo: os dois botões visíveis com `aria-disabled`, motivo "1 membro tem
  este cargo. Troque o cargo dele para poder arquivar ou excluir." e "Ir para Membros" (`Users`).
  Editar nome e jornada continua liberado no limite.
- **Ajuste**: voltar diz "Voltar"; no editor arquivado (mesma rota) já diz "Cargos" (**A-2**).

### Modais de arquivar e excluir (`PositionArchiveModals`)

Capturas: `c1-modal-arquivar`, `c1-modal-excluir`, `c1-modal-409`, `c1-modal-409-arquivado`,
`c1-modal-excluir-arquivado`.

- **Fiel — arquivar**: título "Arquivar o cargo Estoquista?"; lista com ícone por item
  (`CircleArrowDown` "de **3 de 3** para **2 de 3 cargos**", `EyeOff`, `Ban`, `History`,
  `ArchiveRestore`); "Arquivar cargo" `primary` com foco inicial; folha inferior a 360 e diálogo
  central a 1280.
- **Fiel — excluir**: título "Excluir o cargo Estoquista?", `Trash2` / `Ban` / `TriangleAlert`,
  "Excluir cargo" `danger` cheio, foco inicial em **Cancelar**.
- **Fiel — 409**: o modal não fecha; título vira "Não dá para excluir o cargo Estoquista",
  `Notice danger` com a `mensagem`, "Ao arquivar:" + lista curta e "Arquivar cargo" `primary`
  com o foco. Pela aba Arquivados, o texto do cliente "…Ele continua arquivado e fora do limite."
  com só "Fechar".

### Editor de cargo arquivado — só leitura (`ArchivedPositionView`)

Capturas: `c1-editor-arquivado-historico`, `c1-editor-arquivado-nunca`,
`c1-editor-arquivado-recusado`.

- **Fiel**: voltar "Cargos"; `Notice neutral` "**Este cargo está arquivado** desde 02/12/2026…";
  "Dados do cargo" em `dl` de texto (nenhum campo desabilitado); "Períodos" numerados com horário
  à direita em `tabular-nums`; "Histórico" só no cargo que já teve colaborador; "Desarquivar"
  `primary` no cartão "Resumo" com "Volta a contar no limite do plano (hoje 3 de 3 cargos)." e,
  conforme o caso, "Já teve colaboradores, então não pode ser excluído." ou "Excluir cargo"
  (`danger-ghost`) abaixo. Recusa por limite: `PlanLimitError` logo abaixo do botão e da legenda.
  Sem "Salvar cargo", sem interruptor.
- **Aceita**: valores do `dl` em 650 (o mockup usa peso normal) — mesma hierarquia do resumo do
  `PlanChangeModal`; contraste não muda.
- **Aceita**: título "Períodos" + linha "Seg–Sex · 8 h por dia" no lugar de "Períodos de segunda
  a sexta" — mesma informação, e funciona igual no modo diário.
- **Aceita**: a 360, "Desarquivar" fica dentro de um cartão "Resumo" no fim da página (o mockup
  mostra o botão solto, em largura total). Continua no fim e em largura total; o cartão repete o
  padrão do editor ativo.

### `/empresa/plano` com cargos (`PlanPage`, `PlanCard`, `PlanUsage`, `PlanChangeModal`)

Capturas: `c1-plano`, `c2-plano-equipe`, `c2-modal-downgrade-bloqueado`.

- **Fiel**: "Seu plano" com a terceira linha de uso — "3 de 3 cargos · limite atingido" no Grátis
  e "6 de 10 cargos" com barra no Equipe; cartões com a terceira linha `Briefcase` "Até 3 / 10 /
  25 cargos" e `Infinity` "Cargos ilimitados", altura igual a 1280.
- **Fiel — downgrade bloqueado por cargos**: "Ainda não dá para mudar para o plano Grátis",
  `Notice danger` "Exclua ou arquive 3 cargos para mudar para o plano Grátis.", passo 1
  "Excluir ou arquivar 3 cargos" com "Hoje são 6 cargos ativos; o plano Grátis permite 3. Cargos
  arquivados não contam. Só cargos sem membros podem ser arquivados." e "Ir para Cargos"; só
  "Fechar", com o foco.

### `/empresa` — `OverLimitBanner` com a linha de cargos

Capturas: `c2-empresa` (Equipe, sem aviso) e `c2-empresa-overlimit-mock` (resposta interceptada).

- **Fiel**: linha "6 de 3 cargos · acima do limite" com `CircleAlert` `danger`, na mesma forma das
  linhas de colaboradores e equipes; "Fazer upgrade" com a largura do conteúdo a 1280 (A-1 da
  T050 aplicado). Item "Plano" do hub mostra "Grátis".
- **Não verificado no dado real**: a combinação Grátis + > 3 cargos não é alcançável pela API;
  a ordem colaboradores → equipes → cargos com as três linhas juntas também não foi vista.

### Fora dos mockups

Captura: `c1-cargos-novo-direto`.

- **Ajuste**: com 3 de 3 cargos, `/empresa/cargos/novo` aberto pela URL (favorito, histórico do
  navegador, outra aba) mostra o formulário inteiro sem nenhum aviso; a recusa só aparece depois
  de preencher tudo e tocar em "Salvar cargo" (**A-1**).

### Acessibilidade (Princípio IX) — conferido nas capturas e no DOM

- **Alvos**: nenhum controle novo abaixo de 44 px em 360 ou 1280 (alternância 44 px; "Novo
  cargo" bloqueado 44 px; "Desarquivar"/"Excluir" do cartão 44 px; botões do editor e dos
  modais 48 px). O único item < 44 px da varredura é do `SideNav` a 1280, já registrado na T050.
- **Foco**: anel visível no "Novo cargo" bloqueado; foco inicial dos modais no elemento da §13.12
  (arquivar → "Arquivar cargo"; excluir → "Cancelar"; 409 → "Arquivar cargo"; 409 arquivado e
  downgrade bloqueado → "Fechar").
- **Nada só por cor**: arquivado = selo escrito + ícone + aviso; bloqueio = motivo escrito ao lado
  do botão; arquivar × excluir com rótulo e ícone diferentes.
- **Sem rolagem horizontal** em nenhuma tela, nas duas larguras.
- **Pendente**: leitor de tela no nome do link do cartão arquivado e no anúncio da troca de
  título do modal no 409 (já apontado na T052).

### Resumo

| Tela | Status | Itens |
|---|---|---|
| `/empresa/cargos` — no limite, Ativos e Arquivados, desarquivar recusado | Ajuste | A-2 |
| Editor de cargo ativo — "Arquivar ou excluir" (livre e bloqueado) | Ajuste | A-2 |
| Modais de arquivar, excluir e 409 (ativo e arquivado) | Fiel | — |
| Editor de cargo arquivado — só leitura (com e sem histórico, recusa) | Fiel | — |
| `/empresa/plano` — uso, cartões e downgrade bloqueado por cargos | Fiel | — |
| `OverLimitBanner` — linha de cargos | Fiel (resposta interceptada) | — |
| `/empresa/cargos/novo` no limite (fora dos mockups) | Ajuste | A-1 |

Totais: **0 bloqueantes · 2 ajustes · 4 aceitas novas** (legenda do cartão arquivado com o resumo
completo, `dd` em 650, título "Períodos" com linha de dias, "Desarquivar" dentro do cartão
"Resumo" a 360) além dos 3 desvios já combinados.

Estado em que os dados ficaram: "Mercado Cargos" (Grátis) com Responsável, Caixa (1 membro) e
Estoquista ativos, Padeiro e Atendente arquivados; "Padaria Seis" (Equipe mensal) com 6 cargos.
Nenhum dado foi alterado pelas interceptações.

### Ajustes para o react-developer

1. **A-1 — Cargo novo aberto já no limite.** Arquivo: `frontend/src/pages/PositionEditorPage.tsx`
   (modo criação). Quando o responsável abre `/empresa/cargos/novo` com
   `usage.positions ≥ limits.maxPositions` (limite efetivo, como na lista), mostrar logo abaixo
   do cabeçalho o mesmo `PlanLimitError` usado na corrida, com o texto do cliente "Seu plano
   permite até 3 cargos." e o `UpgradeLink`, e deixar "Salvar cargo" com `aria-disabled` +
   `aria-describedby` apontando para esse aviso (o formulário continua visível; nada é apagado).
   O 422 `plan_limit_positions` na gravação continua como está, para a corrida.
2. **A-2 — Rótulo do voltar nas telas de cargos.** Arquivos: `frontend/src/pages/PositionsPage.tsx`
   (`backLabel={t("empresa:title")}` → "Empresa", como em `PlanPage`) e
   `frontend/src/pages/PositionEditorPage.tsx` (os `PageHeader` com `backTo="/empresa/cargos"`
   passam `backLabel={t("cargos:title")}` → "Cargos", igual ao modo arquivado). Assim a mesma
   rota não alterna entre "Voltar" e "Cargos" quando o cargo é arquivado ou desarquivado.

Nenhum bloqueante: contraste, foco, alvos e textos passam em todas as telas revisadas; as
diferenças são de rótulo e de um estado de entrada não desenhado.

---

## Feature 005 — revisão de contraste e foco (T005)

Tarefa T005 de [`specs/005-pagamento-asaas/tasks.md`](../../specs/005-pagamento-asaas/tasks.md).
Revisão **dos mockups** de [`payment.html`](./screens/payment.html) (var. 1–21; o app ainda não
implementa a 005), feita em 03/12/2026 com Chrome headless (molduras de 360 px e 1280 px) e o mesmo
cálculo de luminância relativa da WCAG 2.1 de `tokens.css`. Especificação em
[`components.md` §15](./components.md#15-pagamento--feature-005). Mínimos: 4,5:1 texto normal; 3:1
ícones, bordas de controle e anel de foco. **Nenhum token novo**; ícones novos no sprite: `qr-code`,
`barcode`, `external-link`, `receipt`, `file-text`.

### Combinações novas

| Elemento | Combinação | Razão | Resultado |
|---|---|---|---|
| Faixa "Ambiente de testes" | `text` / `primary-soft` · ícone `primary` / `primary-soft` | 13,21 · 6,67 | ✓ AAA / ✓ |
| Caixa "Aguardando pagamento…" — texto · ícone `Hourglass` | `text` / `warning-soft` · `warning` / `warning-soft` | 13,91 · 6,09 | ✓ AAA / ✓ |
| Selo "Aguardando pagamento" | `warning` / `warning-soft` | 6,09 | ✓ AA |
| Selo "Paga" | `success` / `success-soft` | 5,44 | ✓ AA |
| Selos "Vencida" · "Recusada" · "Não enviado: empresa bloqueada" | `danger` / `danger-soft` | 5,75 | ✓ AA |
| Selos "Cancelada" · "Estornada" | `neutral` / `neutral-soft` | 6,25 | ✓ AA |
| `CompanyBlockedBanner` — título/detalhe · linha secundária · `Lock` | `text` / `danger-soft` · `text-muted` / `danger-soft` · `danger` / `danger-soft` | 13,59 · 6,42 · 5,75 | ✓ AA |
| "Pagar agora" (`primary`) dentro do banner | branco / `primary` · contorno do botão `primary` / `danger-soft` | 7,84 · 6,86 | ✓ |
| "Mudar para o Grátis" (`secondary`) dentro do banner | `primary` / `surface` · borda `border` / `danger-soft` | 7,84 · 3,47 | ✓ (≥ 3:1) |
| Opção do `PaymentMethodPicker` — borda (não selecionada) | `border` / `surface` · / `bg` | 3,96 · 3,66 | ✓ (≥ 3:1) |
| Opção selecionada — borda 2 px · rádio cheio · texto · descrição | `primary` / `primary-soft` · `primary` · `text` / `primary-soft` · `text-muted` / `primary-soft` | 6,67 · 6,67 · 13,21 · 6,25 | ✓ AA |
| Ícone do meio em quadrado | `primary` / `primary-soft` (ou `surface` quando selecionada) | 6,67 · 7,84 | ✓ |
| Opção desabilitada (gerando cobrança) | `text-muted` / `surface` + borda `separator` | 7,35 | ✓ (desabilitado é isento; o texto continua AA) |
| Código PIX e linha digitável (mono) | `text` / `surface-2` | 13,53 | ✓ AAA |
| QR code | preto / branco, margem branca de 16 px | 21,00 | ✓ |
| "Ver fatura" / "Abrir boleto (PDF)" | `primary` / `surface` | 7,84 | ✓ AA |
| Estado confirmado — ícone · texto | `success` / `success-soft` · `text` / `surface` | 5,44 · 15,54 | ✓ AA |
| Botão de ponto bloqueado — rótulo · borda · motivo abaixo | `text` / `surface-2` · `border` / `bg` · `text` / `bg` | 13,53 · 3,66 · 14,32 | ✓ (o botão não usa `text-disabled`: o rótulo "Ponto bloqueado" é lido) |
| "Gerar convite" e "Fazer upgrade" bloqueados | `text-disabled` / `surface-2` + motivo `text-muted` / `bg` | 2,64 + 6,77 | ✓ isento (1.4.3); o **motivo** é AA |
| Aviso único de bloqueio acima da grade | `text` / `danger-soft` · `Lock` `danger` | 13,59 · 5,75 | ✓ AA |
| Aviso de cobrança pendente a cancelar | `text` / `warning-soft` · ícone `warning` | 13,91 · 6,09 | ✓ AA |
| Aviso de cartão no ambiente do Asaas | `text` / `primary-soft` · `ShieldCheck` `primary` | 13,21 · 6,67 | ✓ AA |
| "Passo 2 de 4" | `text-muted` / `surface` | 7,35 | ✓ AA |

### Foco

| Onde | Combinação | Razão | Demonstrado em |
|---|---|---|---|
| "Alterar" (meio das renovações) | `focus` / `surface` | 5,18 | var. 1 |
| "Continuar" do passo 1 · "Concluir" · "Mudar para o Grátis" (modal) | `focus` / `surface` | 5,18 | var. 3, 9 e 20 |
| Opção PIX do picker | `focus` / `bg` (modal: `surface`) | 4,77 · 5,18 | var. 5 |
| "Pagar com cartão" | `focus` / `surface` | 5,18 | var. 8 |
| "Tentar de novo" (serviço indisponível) | `focus` / `surface` | 5,18 | var. 11 |
| Campo CPF/CNPJ na edição | `focus` / `surface` | 5,18 | var. 13 |
| "Pagar agora" no banner | `focus` / `danger-soft` | 4,53 | var. 15 |
| "Mudar para o Grátis" no cartão Grátis | `focus` / `surface` | 5,18 | var. 19 |
| "Pagar" no aviso de renovação · "Entendi" no aviso da fila recusada | `focus` / `primary-soft` · / `danger-soft` | 4,40 · 4,53 | — (mesmo anel) |
| "Fechar" do downgrade bloqueado | `focus` / `surface` | 5,18 | var. 21 |

Todos ≥ 3:1. O anel é `outline` com recuo de 2 px, então aparece no modo de alto contraste e não
encosta no fundo vermelho do botão `danger`.

### Outros pontos verificados

- **Nada só por cor (1.4.1)**: situação da cobrança = texto + ícone; meio selecionado = borda 2 px +
  rádio cheio + `aria-checked`; bloqueio = título escrito + `Lock`; ponto bloqueado = "Ponto
  bloqueado" + motivo escrito; item da fila recusado = selo escrito.
- **Alvos ≥ 44 px**: botões 48 px (`sm` 44); opções do picker 72 px; "Ver fatura" 44 px; links dos
  passos 44 px; divulgação "Cobranças" 56 px.
- **Anúncios**: `role="status"` + `aria-live="polite"` na espera e no confirmado (um texto por
  mudança, sem anúncio a cada consulta de 5 s); `role="alert"` só em resposta a ação (recusa, 503,
  fila recusada, gap) e na primeira exibição do banner na sessão; `role="note"` no aviso de ambiente.
- **Movimento**: a espera não tem spinner contínuo (só `Hourglass` estático); o único spinner é o
  do botão "Gerando cobrança…", que para com `prefers-reduced-motion`.
- **Nova aba**: "Pagar com cartão", "Abrir boleto (PDF)" e "Ver fatura" têm `ExternalLink` e "(abre
  em nova aba)" no nome acessível.
- **Privacidade (FR-023/FR-024)**: nenhum campo de cartão em nenhuma tela; CPF/CNPJ só mascarado na
  leitura; na edição, o documento é pedido de novo (a API não devolve o valor completo).
- **360 px**: código PIX e linha digitável quebram em qualquer ponto, sem rolagem horizontal; banner
  com as duas ações empilhadas em largura total; "Aguardando pagamento" cabe em 3 linhas.
- **Pendências para o app**: conferir com leitor de tela (NVDA + Chrome, TalkBack) que a troca de
  "Aguardando pagamento…" para "Pagamento confirmado…" é anunciada uma vez; que o botão de ponto
  bloqueado lê o motivo (`aria-describedby`); e que o QR tem o `alt` com o valor.

Totais: **0 combinações reprovadas**. Nenhuma cor existente mudou.

---

## Feature 005 — revisão das telas implementadas (T044)

Tarefa T044 de [`specs/005-pagamento-asaas/tasks.md`](../../specs/005-pagamento-asaas/tasks.md).
Comparação do código do frontend com [`payment.html`](./screens/payment.html) (var. 1–21) e
[`components.md` §15](./components.md#15-pagamento--feature-005), feita em 03/12/2026. A homologação
(`http://localhost:8081`) roda com pagamento **simulado**, então os passos com cobrança real (PIX,
boleto, cartão, espera, confirmado), o bloqueio e a lista de cobranças não aparecem nela: a revisão
foi feita **pelo código** (componentes, páginas, `pagamento.pt-BR.json`, `pt-BR.json`) e pelos testes
de `frontend/src/components/__tests__/`. Os pontos de layout em dúvida foram conferidos num
arquivo de teste com as **classes exatas** dos componentes sobre o CSS do build de produção
(`vite build` fora do repositório), no Chrome headless a 360 px e 1280 px, com `getComputedStyle`.
Nada em `frontend/` foi alterado.

Classificação pedida para esta revisão: **ajuste necessário** (diverge do mockup/especificação ou
fere o Princípio IX) e **aceitável** (diferença que não muda o entendimento nem a acessibilidade).

### Faixa de ambiente, selos e textos (`PaymentModeNotice`, `PaymentStatusBadge`, i18n)

- **Fiel**: "**Ambiente de testes:** nenhuma cobrança real é feita." com `FlaskConical`, `role="note"`;
  simulado mantém a frase da 004; produção não mostra nada. Selos com ícone + texto nas seis situações
  e nas cores da §15.0. Textos de `pagamento.pt-BR.json` batem com a §15 palavra por palavra (meios,
  prazos, passos, espera, confirmado, erros, bloqueio, lista).
- **Aceitável**: na edição dos dados de cobrança a ajuda do documento diz "Atual: 12.\*\*\*.\*\*\*/0001-\*\*.
  Deixe em branco para manter." e o campo é opcional — é o ramo que a §15.2 já previa ("se a API passar
  a aceitar `cpfCnpj` vazio para manter"). A §15.2 foi atualizada para registrar a decisão.

### `PlanChangeModal` em passos (var. 3–12)

- **Fiel**: "Passo N de M" acima do título (visível com `aria-hidden` e repetido no
  `Dialog.Description`), total 3 ou 4 conforme `billingProfileComplete`; foco inicial em "Continuar" no
  passo 1 e no `h2` a cada troca de passo; "Quando vale: Assim que o pagamento for confirmado" com a
  legenda de vigência; aviso `warning` "A cobrança pendente de … será cancelada."; passo 3 com a linha
  "Empresa mensal · R$ 99,90", o seletor e a nota das renovações; recusa e 503 em `Notice danger
  role="alert"` depois da faixa de ambiente, com o principal virando "Tentar de novo" (`RefreshCw`);
  "Gerando cobrança…" com `Esc`/clique fora bloqueados; passo 4 com 640 px só no PIX; espera em
  `role="status"` com `Hourglass` estático (sem spinner); confirmado com o círculo `success`, anúncio
  `sr-only` "Pagamento confirmado.", limites novos, vigência e foco em "Concluir"; fechar no passo 4 com
  o toast "A cobrança continua pendente…".
- **Ajuste necessário — "Voltar" à direita no computador** (**A-4**): a 1280 px o mockup (var. 4, 5, 10,
  11) põe "Voltar" na ponta esquerda do rodapé (`margin-right: auto`); o app deixa "Voltar" colado ao
  botão principal, à direita.
- **Ajuste necessário — `X` ativo enquanto gera a cobrança** (**A-5**): o clique no `X` é ignorado
  (`close` retorna), mas o botão continua com aparência e foco de ativo. O mockup (var. 12) mostra o `X`
  desabilitado.
- **Aceitável**: carregando as instruções mostra o `LoadingState` de 3 linhas em vez do esqueleto com o
  quadrado do QR; `aria-busy` e o texto oculto estão lá.
- **Aceitável**: "Pagar" aberto pela página (cobrança pendente) começa direto no passo de pagamento sem
  "Passo N de M" — não há passos anteriores nesse caminho.

### `PaymentMethodPicker` (var. 5, 10–12, 14)

- **Fiel**: `radiogroup` com `role="radio"` + `aria-checked`, roving tabindex, setas circulares que
  movem e selecionam, opções de 72 px, borda 1 px `border` nas não selecionadas, rádio cheio de 22 px,
  anel de foco global.
- **Ajuste necessário — opção selecionada sem fundo `primary-soft`** (**A-2**): o `cn` do projeto só
  junta classes (não resolve conflitos), e `bg-surface` vence `bg-primary-soft` na ordem do CSS. Medido
  no build: a opção marcada fica com fundo **branco** (`rgb(255,255,255)`), sobrando só a borda 2 px e o
  rádio. Pelo mesmo motivo, com o seletor desabilitado ("Gerando cobrança…") a opção marcada perde a
  borda `primary` (vira `separator`), diferente da var. 12, em que a marcada continua com a aparência de
  selecionada e só as outras ficam apagadas. O quadrado do ícone na opção marcada deve ir para `surface`
  (mockup `.method.on .mi`), senão some no fundo `primary-soft` depois da correção.

### `PaymentInstructions` (var. 6–8)

- **Fiel**: PIX com a ordem do celular (valor → copiar → código → QR com a dica → validade) e o QR à
  esquerda a 1280; QR de 200 px de imagem + 16 px de margem branca (232 px no total; 232 + 32 ≥ 1024),
  borda `separator`, `alt` com o valor; código e linha digitável em mono que quebra em qualquer ponto;
  falha da área de transferência seleciona o código; boleto com "Copiar" (`aria-label` "Copiar linha
  digitável"), "Abrir boleto (PDF)" com `ExternalLink` e "(abre em nova aba)" no nome acessível, prazo de
  3 dias úteis escrito; cartão sem nenhum campo, aviso `ShieldCheck` e "Pagar com cartão" em nova aba.
- **Aceitável**: a 1280 o boleto põe "Copiar" e "Abrir boleto (PDF)" lado a lado (o mockup empilha);
  alvos e ordem de leitura não mudam.
- **Aceitável**: sem instruções do Asaas ainda, PIX/boleto mostram "Abrir a fatura" — estado não
  desenhado, mas coerente com o cartão.

### `/empresa/plano` — blocos novos (var. 1, 2, 13, 14, 19)

- **Fiel**: ordem `PageHeader` → faixa → aviso de renovação (`CalendarClock`, "Pagar" com `aria-label`
  "Pagar a renovação de R$ 39,90"; no cartão, sem botão) → "Seu plano" com "Renovação por **PIX**" +
  "Alterar" → "Cobrança pendente" (selo, `dl`, "Pagar", "Cancelar cobrança" só para troca, com
  confirmação) → "Dados de cobrança" (`dl` com CPF/CNPJ mascarado, "Editar"; vazio com "Informar
  dados") → grade → "Cobranças" (divulgação 56 px fechada) → histórico. Modais de edição e de "Meio de
  pagamento das renovações" com os textos da §15.2/§15.3. Bloqueado: o bloco vencido sobe ao topo com o
  `Notice danger` + `Lock`, "Pagar" e "Mudar para o Grátis"; aviso único acima da grade; cartões pagos com
  `aria-disabled` + `aria-describedby` para ele; Grátis habilitado.
- **Ajuste necessário — "Dados de cobrança" com meia largura** (**A-3**): a grade
  `lg:grid-cols-2` existe sempre, então, sem cobrança pendente (var. 1) ou com a pendente no topo
  (var. 19), o cartão "Dados de cobrança" fica sozinho na coluna da esquerda a 1280, com a direita
  vazia. Conferido no build. O lado a lado só vale quando há os dois cartões (var. 2).
- **Ajuste necessário — vigência ao bloquear** (**A-6**): com a empresa bloqueada, "Seu plano" continua
  dizendo "Renova em 02/12/2026"; o mockup (var. 19) diz "Renovação vencida em 02/12/2026".
- **Ajuste necessário — "Mudar para o Grátis" sem ícone** (**A-7**): no bloco vencido do topo falta o
  `CircleArrowDown` (var. 19), e o `dd` do plano diz só "Equipe mensal" — o mockup diz "Equipe mensal
  (renovação)" para deixar claro que é a renovação.
- **Ajuste necessário — botões indisponíveis offline sem motivo** (**A-9**): "Alterar" (meio das
  renovações), "Editar"/"Informar dados" e "Pagar a renovação" ficam com `aria-disabled` offline, mas
  sem o texto "Disponível com conexão" nem `aria-describedby` — o leitor de tela ouve "indisponível" sem
  saber por quê (os demais botões da página já seguem o padrão).
- **Aceitável**: com a empresa bloqueada, o bloco vencido aparece **antes** da faixa "Ambiente de
  testes" (o mockup põe a faixa primeiro). Segue a frase da §15.6 ("logo abaixo do `PageHeader`") e é o
  que precisa ser lido primeiro.
- **Aceitável**: no cartão Grátis bloqueado o rótulo é "Mudar para Grátis" (texto da 004) em vez de
  "Mudar para o Grátis", e o nome acessível não tem "agora".
- **Aceitável**: falha ao salvar dados de cobrança mostra "Tentar de novo" sem o `RefreshCw`.

### `PaymentsList` (var. 1)

- **Fiel**: título "Renovação · Equipe mensal", legenda por situação ("Vence em…", "Paga em…",
  "Cancelada · Boleto", "Recusada em…" + motivo), valor `tabular-nums` 650, selo; "Pagar" nas abertas e
  "Ver fatura" (`ExternalLink`, nome acessível "Ver fatura de … (abre em nova aba)") nas demais;
  `ul aria-label="Cobranças"`; vazio, carregando e erro.
- **Ajuste necessário — linha transborda a 360 px** (**A-1**, prioritário): valor e selo ficam lado a
  lado na mesma linha do título; o título tem `flex-1` com base 0, então a linha não quebra e o selo
  "Aguardando pagamento" sai do cartão (cortado, com rolagem horizontal). Conferido no build a 360 px.
  O mockup empilha valor e selo numa coluna à direita (`.amt`: valor em cima, selo embaixo, alinhados à
  direita). Na mesma linha: a 360 "Pagar" ocupa a largura toda (o mockup põe um botão `sm` à esquerda,
  sob a legenda) e a 1280 "Pagar"/"Ver fatura" ficam **à esquerda** do valor, quando a §15.7 pede à
  direita do selo.
- **Aceitável**: "Ver fatura de {data}" usa a data de vencimento; o mockup usa a data do pagamento.

### Bloqueio (var. 15–18, 20, 21)

- **Fiel**: `CompanyBlockedBanner` no topo do conteúdo (antes do `PageHeader`), fora de `/empresa/plano`;
  `Lock` 24 `danger`, título 700; responsável com valor e vencimento, "Pagar agora" e "Mudar para o
  Grátis" empilhados a 360 e lado a lado a 1280; demais com "Fale com o responsável…" e a legenda;
  `role="alert"` só na primeira exibição da sessão por empresa, depois `status`; offline com "Pagar
  agora" `aria-disabled` + "Disponível com conexão". Ponto bloqueado com a aparência "Aguarde", `Lock` 40,
  "Ponto bloqueado", legenda, `aria-disabled`, motivo visível ligado por `aria-describedby`, sem anel de
  progresso e sem ação. Fila recusada com "Uma marcação feita sem conexão não foi enviada." e
  "Entendi". "Nova equipe", "Novo cargo" e "Gerar convite" visíveis com `aria-disabled` e o motivo; as
  ações permitidas continuam habilitadas. Modal do Grátis no bloqueio: título, "Agora — desbloqueia a
  empresa", aviso da cobrança vencida, "Mudando…", toast; acima dos limites, o `gap` com "Enquanto isso,
  você também pode pagar…" + "Pagar agora" no mesmo modal.
- **Ajuste necessário — "Mudar para o Grátis" sem ícone no banner** (**A-7**): falta o
  `CircleArrowDown` (var. 15 e 18). Os dois botões do banner são `sm` (44 px) e o mockup usa o tamanho
  normal (48 px) — aceitável, o alvo continua ≥ 44 px.
- **Ajuste necessário — linha do dia sem o selo de recusada** (**A-8**): a marcação recusada com
  `company_blocked` sai da lista "Marcações de hoje" (o filtro descarta `state === "rejected"`), então o
  selo [`CircleX` Não enviado: empresa bloqueada] com a bolinha `bad` da var. 17 nunca aparece; só o
  aviso abaixo do botão fica.
- **Ajuste necessário — `/empresa` não diz que o plano está bloqueado** (**A-10**): o item "Plano" do
  hub mostra "Equipe · mensal" com a empresa bloqueada; o mockup (var. 15) diz "Equipe · mensal ·
  pagamento vencido".
- **Ajuste necessário — demais ações de criação sem o estado bloqueado** (**A-11**): a §15.9 lista
  também "Incluir marcação", "Aprovar/Rejeitar", "Reativar", "Transferir" e o "Salvar cargo" de cargo
  novo; nessas telas não há `aria-disabled` + motivo com a empresa bloqueada — o 422 `company_blocked`
  só aparece depois de tentar. (Fora da lista de arquivos desta revisão; levantado porque a T038 cita
  membros e aprovações.)

### Acessibilidade (Princípio IX) — pelo código

- **Alvos**: botões 48 px (`sm` 44); opções do seletor 72 px; "Ver fatura", "Abrir boleto", links dos
  passos e do `gap` com `min-h-touch`; divulgação "Cobranças" 56 px.
- **Foco**: anel global `:focus-visible` em botões, links e opções; foco inicial e de troca de passo
  conforme §15.5; "Concluir" recebe o foco no confirmado; fechar devolve o foco a "Seu plano".
- **Nada só por cor**: situação sempre escrita + ícone; meio marcado com borda 2 px + rádio cheio +
  `aria-checked` (o fundo de A-2 é a terceira pista); bloqueio com título escrito + `Lock`.
- **Anúncios**: `role="alert"` só em recusa, 503, erro de envio, fila recusada e primeira exibição do
  banner; espera e confirmado em `role="status"` sem repetir a cada consulta; faixa em `role="note"`.
- **Movimento**: nenhum spinner contínuo na espera; o do botão "Gerando cobrança…" para com
  `prefers-reduced-motion`.
- **Privacidade**: nenhum campo de cartão; CPF/CNPJ só mascarado na leitura.
- **Pendente** (precisa de homologação em `sandbox`, T045): ouvir no NVDA/TalkBack a troca
  "Aguardando pagamento…" → "Pagamento confirmado" uma vez só, o motivo do ponto bloqueado e o `alt`
  do QR; conferir os passos 4 a 360 e 1280 com dados reais.

### Resumo

| Tela / peça | Status | Itens |
|---|---|---|
| Faixa de ambiente, selos, textos | Fiel | — |
| `PlanChangeModal` em passos | Ajuste | A-4, A-5 |
| `PaymentMethodPicker` | Ajuste | A-2 |
| `PaymentInstructions` (PIX, boleto, cartão) | Fiel | — |
| `/empresa/plano` — blocos novos e bloqueada | Ajuste | A-3, A-6, A-7, A-9 |
| `PaymentsList` | Ajuste (prioritário) | A-1 |
| `CompanyBlockedBanner`, ponto bloqueado, criação bloqueada, Grátis no bloqueio | Ajuste | A-7, A-8, A-10, A-11 |

Totais: **11 ajustes necessários** (A-1 prioritário: transborda a 360 px) · **10 aceitáveis**. Nenhum
contraste novo; as combinações são as já aprovadas na T005.

### Ajustes para o react-developer

1. **A-1 — Linha da lista de cobranças.** `frontend/src/components/PaymentsList.tsx`, linhas 65–102.
   Trocar o `<li>` por duas colunas sem `flex-wrap`: à esquerda (`min-w-0 flex-1`) título, legenda e, abaixo
   da legenda, a ação (`Button`/link `sm`, **sem** `basis-full`, alinhada à esquerda); à direita
   (`flex flex-col items-end gap-1 shrink-0`) o valor em cima e o `PaymentStatusBadge` embaixo. A
   1280 a ação pode subir para a direita, **depois** do selo (`lg:order-last`), como pede a §15.7. Conferir
   a 360 px que nada sai do cartão com "Aguardando pagamento" e "Cartão de crédito".
2. **A-2 — Opção selecionada do seletor.** `frontend/src/components/PaymentMethodPicker.tsx`, linhas 87–99.
   Tirar `bg-surface` da lista fixa e aplicá-lo só quando `!checked`; marcada = `border-2 border-primary
   bg-primary-soft px-[13px] py-[11px]` e o quadrado do ícone (linha 97) com `bg-surface` quando
   `checked`. Desabilitado: aplicar `border-separator text-muted` só às **não** marcadas (a marcada
   mantém a aparência de selecionada, var. 12). Como o `cn` não resolve conflitos, nenhuma classe da
   mesma propriedade deve aparecer duas vezes na mesma combinação.
3. **A-3 — Largura de "Dados de cobrança".** `frontend/src/pages/PlanPage.tsx`, linha 271: usar
   `lg:grid-cols-2` só quando `pendingCard` estiver dentro da grade (`showPending && !pendingOnTop`);
   senão o cartão ocupa a largura toda.
4. **A-4 — "Voltar" à esquerda.** `frontend/src/components/PlanChangeModal.tsx`, linhas 742–746
   (`backButton`): `className="lg:mr-auto"`. Vale para os passos 2 e 3.
5. **A-5 — `X` desabilitado ao gerar a cobrança.** `frontend/src/components/Modal.tsx`, linhas 116–122:
   aceitar uma prop (ex.: `closeDisabled`) que passe `disabled` ao `DialogPrimitive.Close` (cor
   `text-disabled`); `PlanChangeModal.tsx` linha 920 passa `closeDisabled={submitting}`.
6. **A-6 — Vigência com a empresa bloqueada.** `frontend/src/pages/PlanPage.tsx`, linhas 367–371
   (`MyPlan`): com `overview.subscription.blocked` (ou a empresa bloqueada), usar um texto novo
   `plano:page.renewalOverdue` "Renovação vencida em {{date}}".
7. **A-7 — Ícone de "Mudar para o Grátis" e rótulo da renovação.** `CompanyBlockedBanner.tsx` linhas
   89–91 e `PlanBillingBlocks.tsx` linhas 109–113: `CircleArrowDown` 20 px antes do texto.
   `PlanBillingBlocks.tsx` linha 86: para `payment.kind === "renewal"`, `dd` "Equipe mensal
   (renovação)" (texto novo `pagamento:page.planRenewal` "{{plan}} (renovação)").
8. **A-8 — Selo na linha do dia.** `frontend/src/components/ClockTabContent.tsx`, linhas 146–155 e o
   `PunchBadge` da linha 439: manter na lista do dia as recusadas da empresa ativa com
   `rejectReason === "company_blocked"`, com a bolinha `bad` e o selo [`CircleX` Não enviado: empresa
   bloqueada · `danger`] (texto novo em `ponto:`), até o "Entendi" dispensar o item. Elas não contam no
   progresso nem no "próximo período".
9. **A-9 — Motivo offline.** `frontend/src/components/PlanBillingBlocks.tsx`: "Editar"/"Informar dados"
   (linhas 166–176), "Pagar a renovação" (linhas 288–295) e "Alterar" (linhas 345–350) ganham
   `aria-describedby` para um `caption text-muted` "Disponível com conexão" (`comum:availableOnline`)
   visível quando offline, como já faz o `PendingPaymentCard`.
10. **A-10 — Plano bloqueado no hub.** `frontend/src/pages/CompanyPage.tsx`, linhas 66–82 (`planText`):
    com `isCompanyBlocked(activeCompany)`, acrescentar " · pagamento vencido" (texto novo
    `empresa:hub.shortcuts.plan.blocked` "{{plan}} · {{period}} · pagamento vencido").
11. **A-11 — Ações de criação nas demais telas.** `CollaboratorPunchesPage.tsx` ("Incluir marcação"),
    `ApprovalsPage.tsx` ("Aprovar"/"Rejeitar"), `MemberDetailPage.tsx` ("Reativar", "Transferir") e
    `PositionEditorPage.tsx` (modo criação, "Salvar cargo"): com `isCompanyBlocked(activeCompany)`,
    botão visível com `aria-disabled` + `aria-describedby` para o `BlockedReason`; a resposta
    `422 company_blocked` vira `Notice danger role="alert"` em linha com a `mensagem` da API.

Nenhum ajuste muda tokens nem textos já aprovados além das quatro chaves novas citadas (A-6, A-7, A-8,
A-10).

---

## Feature 006 — revisão de contraste e foco (T002)

Tarefa T002 de [`specs/006-cadastro-plano-pago/tasks.md`](../../specs/006-cadastro-plano-pago/tasks.md).
Revisão **dos mockups** de [`signup-plan.html`](./screens/signup-plan.html) (var. 1–20; o app ainda
não implementa a 006), feita em 03/12/2026 com Chrome headless (molduras de 360 px e 1280 px) e o
mesmo cálculo de luminância relativa da WCAG 2.1 de `tokens.css`. Especificação em
[`components.md` §16](./components.md#16-cadastro-com-plano--feature-006). Mínimos: 4,5:1 texto
normal; 3:1 ícones, bordas de controle e anel de foco. **Nenhum token novo, nenhum ícone novo**
(todos já estão no sprite).

### Combinações novas

| Elemento | Combinação | Razão | Resultado |
|---|---|---|---|
| `ChosenPlanCard` — borda 2 px (pista de "escolhido") | `primary` / `bg` · / `surface` | 7,23 · 7,84 | ✓ (≥ 3:1) |
| `ChosenPlanCard` — "Plano escolhido", "equivale a", próxima etapa | `text-muted` / `surface` | 7,35 | ✓ AA |
| `ChosenPlanCard` — nome e preço | `text` / `surface` | 15,54 | ✓ AAA |
| `ChosenPlanCard` — ícone `CreditCard` no quadrado | `primary` / `primary-soft` | 6,67 | ✓ |
| "Trocar plano" · "Seguir no Grátis" (`tertiary`) | `primary` / `surface` | 7,84 | ✓ AA |
| "Seguir no Grátis" desabilitado (criando a empresa) | `text-disabled` / `surface-2` | 2,64 | ✓ isento (1.4.3); o motivo é o botão "Criando empresa…" ao lado |
| Painel navy com intenção — passos | `text-on-dark-muted` / `brand-navy` · `brand-leaf` (ícone) | 9,52 · 8,21 | ✓ (herdado da §14.9) |
| Landing — "Contratar" (`secondary`) | `primary` / `surface` · borda `border` / `bg` | 7,84 · 3,66 | ✓ |
| Modal — "Conta e empresa criadas" + `CircleCheck` | `success` / `surface` | 6,26 | ✓ AA |
| Modal — "Enquanto o pagamento não é confirmado…" | `text` / `primary-soft` · `Info` `primary` | 13,21 · 6,67 | ✓ AA |
| Modal — "Pagar depois" (`tertiary`) | `primary` / `surface` | 7,84 | ✓ AA |
| `/contratar` — linha da empresa (nome · plano atual) | `text` / `surface` · `text-muted` / `surface` | 15,54 · 7,35 | ✓ AA |
| `/contratar` — "Já está no plano … ou acima" (`CircleCheck`) · "Bloqueada…" (`Lock`) | `text-muted` / `surface` + ícone `success` 6,26 · ícone `danger` 6,57 | 7,35 | ✓ AA (situação escrita, ícone é reforço) |
| `/contratar` — carregando (`LoaderCircle` · texto) | `primary` / `bg` · `text` / `bg` | 7,23 · 14,32 | ✓ |
| `/contratar` offline — linhas `aria-disabled` | `text-muted` / `surface` | 7,35 | ✓ (desabilitado é isento; o texto continua AA) |
| `PlanIntentNotice` pendente/vencido — título e detalhe | `text` / `warning-soft` | 13,91 | ✓ AAA |
| `PlanIntentNotice` pendente/vencido — `Hourglass` · `TriangleAlert` | `warning` / `warning-soft` | 6,09 | ✓ |
| "Ver pagamento" (`primary`) sobre o aviso | branco / `primary` · contorno `primary` / `warning-soft` | 7,84 · 7,02 | ✓ |
| `PlanIntentNotice` adiado — título e detalhe · `CircleArrowUp` | `text` / `primary-soft` · `primary` / `primary-soft` | 13,21 · 6,67 | ✓ AA |
| "Continuar contratação" (`primary`) sobre o aviso adiado | branco / `primary` · contorno `primary` / `primary-soft` | 7,84 · 6,67 | ✓ |
| "Dispensar" (`tertiary`) sobre o aviso adiado | `primary` / `primary-soft` | 6,67 | ✓ AA |
| Aviso adiado offline — "Disponível com conexão" | `text-muted` / `primary-soft` | 6,25 | ✓ AA |
| "Continuar contratação" desabilitado (offline) | `text-disabled` / `surface-2` | 2,64 | ✓ isento; o motivo ao lado é AA |
| Toast `info` ("Aviso dispensado…") — faixa e ícone | `primary` / `surface` | 7,84 | ✓ (variante nova só no mockup; o sonner já tem `info` na §8.3) |

### Foco

| Onde | Combinação | Razão | Demonstrado em |
|---|---|---|---|
| "Contratar" do plano Empresa na landing | `focus` / `bg` | 4,77 | var. 1 |
| "Trocar plano" no `ChosenPlanCard` | `focus` / `surface` (o anel fica dentro do cartão) | 5,18 | var. 3 |
| Campo "Nome da empresa" | `focus` / `bg` | 4,77 | var. 5 |
| Linha "Café Aurora" em `/contratar` | `focus` / `bg` | 4,77 | var. 7 |
| "Continuar" (passo 1) · "Ir para o app" · "Começar a usar" · "Tentar de novo" | `focus` / `surface` | 5,18 | var. 10, 12, 14, 15 |
| "Ver pagamento" no aviso vencido | `focus` / `warning-soft` | 4,64 | var. 17 |
| "Dispensar" no aviso adiado | `focus` / `primary-soft` | 4,40 | var. 18 |

Todos ≥ 3:1. O anel continua `outline` com recuo de 2 px.

### Outros pontos verificados

- **Nada só por cor (1.4.1)**: plano escolhido = título "Plano escolhido" + borda; variantes do aviso
  = título diferente ("pendente", "venceu", "Continue…") + ícone diferente; situação das empresas em
  `/contratar` sempre escrita.
- **Alvos ≥ 44 px**: "Trocar plano", "Seguir no Grátis", "Dispensar", "Ver pagamento" e "Continuar
  contratação" são `sm` (44 px); linhas de `/contratar` ≥ 88 px; botões do modal 48 px.
- **360 px**: nada rola na horizontal; o cartão do plano cabe com as duas ações na mesma linha;
  no aviso adiado, "Continuar contratação" ocupa a linha e "Dispensar" quebra embaixo; no
  computador, texto à esquerda e ações à direita.
- **Toasts**: a revisão no 360 px mostrou que um toast no topo (posição da §8.3) cobriria o próprio
  `PlanIntentNotice` logo depois de sair do modal. Decisão registrada na §16.5: **sem toast** ao sair
  do modo boas-vindas; o foco vai para o título do aviso. Toast só depois de **remover** o aviso
  ("Dispensar").
- **Textos com o nome da empresa** não usam artigo antes de `{company}` ("Tudo pronto: Mercado Bom
  Preço já está no plano Empresa."), porque o gênero do nome varia.
- **Anúncios**: `role="status"` no aviso (nunca `alert`), em "Preparando a contratação…" e em
  "Plano Grátis selecionado…"; `role="alert"` só na recusa/503 do modal e no erro de `/contratar`.
- **Pendências para o app**: conferir com leitor de tela que o foco no título do aviso, ao chegar do
  modal, é lido uma vez (NVDA + Chrome, TalkBack); que "Seguir no Grátis" não deixa o foco no
  `body`; e que o `aria-label` de "Contratar" acompanha a periodicidade na landing.

Totais: **0 combinações reprovadas**. Nenhuma cor existente mudou.

## Feature 006 — revisão da implementação (T027)

Tarefa T027 de [`specs/006-cadastro-plano-pago/tasks.md`](../../specs/006-cadastro-plano-pago/tasks.md).
Revisão **do código** em `frontend/` (sem commit, branch `006-cadastro-plano-pago`), feita em
03/12/2026, contra [`components.md` §16](./components.md#16-cadastro-com-plano--feature-006) e
[`signup-plan.html`](./screens/signup-plan.html) (incluindo `mockup.css` da §16). Arquivos lidos:
`ChosenPlanCard`, `LazyChosenPlanCard`, `PlanIntentNotice`, `PlanIntentNoticeSlot`,
`PlanChangeModal` (prop `welcome`), `PlanCard`, `landing/PricingSection`, as páginas `RegisterPage`,
`LoginPage`, `NewCompanyPage`, `ContractPlanPage`, `PlanPage`, `HomePage`, `CompanyPage`, os hooks
`useChosenPlanFromUrl`/`useKeepFree`, `utils/planIntent.ts` e os i18n `contratacao`, `pagamento`,
`landing` e `pt-BR`. Não houve renderização com dados reais (exige sessão e empresa no backend):
espaçamentos foram conferidos pelas classes Tailwind contra o CSS do mockup. Contraste: nenhuma
combinação nova além das já aprovadas na T002 (mesmos tokens).

### Conferido e aprovado

- **Textos**: todos os textos finais da §16 estão no i18n exatamente como especificados
  (`auth.chosenPlan`, `auth.login.leadWithPlan`, `auth.brand.plan*`, `empresa.newWithPlan`,
  `plano.contract`, `plano.intent`, `pagamento.welcome`, `landing.planCard.contract*`,
  `landing.pricing.note`).
- **Landing (§16.1)**: pagos com `secondary` "Contratar" e `href` que acompanha o toggle; nome
  acessível "Contratar o plano {plan}, {period}" começa pelo texto visível (2.5.3); volta de
  "Trocar plano" lê `?periodo` e foca a seção `#planos` (`tabIndex=-1`) só na chegada.
- **`ChosenPlanCard` (§16.2/§16.3)**: borda 2 px `primary`, padding 12/14, quadrado 40 px
  `primary-soft` com `CreditCard`, `h2` caption 650 muted, nome `title-sm`, preço `tabular-nums`
  com "equivale a" no anual, próxima etapa com `border-t separator`, ações `tertiary sm` (44 px)
  com `-ml-3`; `aria-disabled` durante o envio; `company` sem "Trocar plano". "Seguir no Grátis":
  `status` sempre montado fora do cartão, foco no `h1` de `#conteudo` (nunca no `body`); painel
  navy troca título e lista (continua `aria-hidden`); links cadastro↔login preservam
  `?plano&periodo`; lead do login troca com intenção.
- **`/empresas/nova` (§16.3)**: ordem `h1` → cartão → formulário; "Voltar" omitido com intenção;
  "Criar empresa e continuar"/"Criando empresa…"; sem toast no sucesso; segue para
  `?contratar…&origem=cadastro`.
- **`/contratar` (§16.4)**: carregando com `role="status"` e spinner parado com reduced-motion;
  `h1` "Para qual empresa?" recebe foco; só `isOwner`, ordem alfabética (`pt-BR`); linhas ≥ 88 px
  com `Building2`/`ChevronRight`; offline com `Notice` + linhas `aria-disabled` +
  `aria-describedby`, "Seguir no Grátis" habilitado com toast `info`; erro com `role="alert"`.
- **Modal boas-vindas (§16.5)**: linha "Conta e empresa criadas" acima de "Passo 1 de 4" (só no
  passo 1, lida pela descrição); título "Contratar o plano {plan}"; `Notice info` "Enquanto o
  pagamento…"; "Pagar depois" `tertiary` no passo 1 e na recusa/503; "Ir para o app" `secondary`;
  confirmado com "Começar a usar"; todas as saídas vão para `/` com `replace`, sem toast, e
  `focusPlanNotice` quando há aviso; FR-012 com toast `info` e sem modal.
- **`PlanIntentNotice` (§16.6)**: variantes `warning-soft`+`Hourglass`/`TriangleAlert` e
  `primary-soft`+`CircleArrowUp`; padding 16/14; `role="status"` (nunca `alert`); título
  `tabIndex=-1` focado uma vez ao voltar do modal (flag consumida); prioridade bloqueio > pendente
  > adiado; não "pisca" (espera a recarga do resumo); nomes acessíveis com `{planWithPeriod}`;
  "Dispensar" com toast `info` e foco no `h1`; offline com ação `aria-disabled` +
  `aria-describedby` → "Disponível com conexão"; < 1024 ação principal em largura total e
  "Dispensar" embaixo, ≥ 1024 ações à direita. Posição: acima do `PageHeader` em `/empresa` e
  primeiro bloco da Home.

### Desvios relatados pelo react-developer

| # | Desvio | Decisão |
|---|---|---|
| D1 | `/contratar` sem "Plano atual: …" e sem as situações "Já está no plano…"/"Bloqueada…" (a listagem `myCompanies` não traz plano); linhas como `button` | **Aceito.** `button` é a semântica certa (a linha seleciona a empresa e grava a intenção antes de navegar; não é um destino de link). Sem o dado na listagem, não se inventa situação: a `PlanPage` já resolve FR-012 e o bloqueio da 005. §16.4 atualizada. Se a API passar a trazer o plano no resumo da listagem, as linhas voltam a ter a situação escrita |
| D2 | Corpo do `PlanIntentNotice` fora do precache (offline sem cache HTTP, o aviso não aparece) | **Aceito** pelo teto de 900 KiB: offline a ação principal já ficaria indisponível e a `PlanPage` exige conexão; nada se perde além do lembrete. Ver sugestão S1 |
| D3 | Depois de "Dispensar" em `/empresa`, o foco vai para o `h1` "Empresa" | **Aceito.** O nome da empresa é o subtítulo, não o `h1`; a regra que importa é "foco no `h1` da tela, nunca no `body`". §16.6 corrigida |
| D4 | `rounded-card` em vez de `rounded-lg` | **Aceito.** `--radius-card` = `--pt-radius-lg` (mesmo valor); `rounded-card` é o nome semântico preferível |
| D5 | `PlanPage` trata o mesmo plano em outra periodicidade como "já contratado"; o `PlanIntentNotice` (`planCoversChoice`) acha que Empresa mensal **não** cobre Empresa anual e mostra "Continuar contratação", que leva à `PlanPage`, que só limpa | **Não aceito — vale a regra da `PlanPage`.** FR-012 ("no plano escolhido **ou acima**"), R-04 e `ui-routes.md` ("se superior ao atual") comparam **só o plano**. A troca de periodicidade de um plano já contratado é a da 005 (Empresa › Plano, "Mudar para anual"), não uma contratação nova. Correção O1 |

### Achados

| # | Onde | Achado | Classe |
|---|---|---|---|
| O1 | `frontend/src/utils/planIntent.ts` (`planCoversChoice`) | Regra divergente da `PlanPage` (D5): hoje o mesmo plano com periodicidade menor não cobre a intenção → aviso "Continue a contratação" que leva a um beco (a `PlanPage` só limpa e mostra o toast). Passar a comparar **só o plano**: `PLAN_RANK[current.code] >= PLAN_RANK[choice.plan]` (o `billingPeriod` deixa de importar; tirar do `Pick`). Adicionar testes de `planCoversChoice`/`resolvePlanIntentNotice` (não existem): mesmo plano mensal × intenção anual → coberto e `clearIntent`; plano menor → não coberto | **obrigatório** |
| O2 | `frontend/src/pages/HomePage.tsx` (variante com abas) + `PlanIntentNotice` | < 1024 o aviso encosta nas abas: o aviso tem `mb-4` e o `HomeTabs` tem `-mt-4` (que só existe para anular o `pt-4` do `main` quando as abas são o primeiro bloco) → **0 px** entre o aviso e a barra de abas. O mockup usa `.intentban + .htabs { margin-top: 0 }` com o `gap` de 16 px da página → **16 px**. Anular o `-mt-4` das abas quando o aviso estiver presente (ex.: o aviso com um `data-plan-notice` e, nas abas, a variante `[[data-plan-notice]~&]:mt-0`, ou o slot informando à Home se renderizou). ≥ 1024 já está certo (`lg:mt-0`) | **obrigatório** |
| S1 | `frontend/vite.config.ts` (workbox) | Para reduzir D2/D-lazy: `runtimeCaching` `StaleWhileRevalidate` para `assets/PlanIntentNotice-*.js`, `ChosenPlanCard-*.js` e `contratacao-*.js` (não entra no precache, mas fica disponível offline depois da primeira carga) | sugestão |
| S2 | `frontend/src/components/landing/PricingSection.tsx` / `PlanCard` | O `ChosenPlanCard` é carregado sob demanda no cadastro/login e aparece **depois** do formulário, empurrando o botão do Google e os campos (salto de layout logo quando a pessoa começa a tocar). Pré-carregar o chunk na landing (`import()` em `requestIdleCallback` quando a seção de planos montar, ou no `pointerdown`/foco do "Contratar") | sugestão |
| S3 | `frontend/src/components/PlanIntentNotice.tsx` (`dismiss`) | Usar o mesmo seletor do `useKeepFree` (`#conteudo h1`, depois `h1`) em vez de `h1[tabindex='-1']` global: evita pegar um `h1` fora do conteúdo se a casca ganhar outro | sugestão |
| S4 | `frontend/src/components/PlanIntentNotice.tsx` | ≥ 1024 o mockup centraliza ícone e texto verticalmente (`align-items: center`); o código mantém `items-start` na `section`. Usar `lg:items-center`. Distância título→detalhe 4 px (mockup 2 px): irrelevante | sugestão |
| S5 | `frontend/src/pages/ContractPlanPage.tsx` (estado `failed`) | A falha é ao **selecionar** a empresa, mas o título é "Não foi possível carregar suas empresas."; aceitável (o texto da §16.4 cobre "carregar"), mas o `ErrorState` poderia ter também "Seguir no Grátis" para ninguém ficar preso. `ul` e `section` rotulados pelo mesmo `h2` (rótulo repetido no leitor de tela): manter só no `ul` | sugestão |
| S6 | `frontend/src/pages/ContractPlanPage.tsx` (carregando) | O `PageHeader` oculto usa "Preparando a contratação…" como `h1`, então o título da aba muda duas vezes; usar `documentTitle` "Para qual empresa?" desde o início | sugestão |

### Pendências de verificação com leitor de tela (herdadas da T002)

Continuam para a T028 (homologação): foco no título do aviso ao chegar do modal lido uma vez (NVDA
+ Chrome, TalkBack); "Seguir no Grátis" sem foco no `body`; `aria-label` de "Contratar"
acompanhando a periodicidade.

Totais: **2 correções obrigatórias** (O1, O2), **6 sugestões**, **5 desvios** (4 aceitos, 1
recusado → O1). Nenhum token, cor ou ícone novo.

---

## Feature 007 — revisão de contraste e foco (T004)

Tarefa T004 de [`specs/007-emails-cadastro-assistente/tasks.md`](../../specs/007-emails-cadastro-assistente/tasks.md).
Revisão **dos mockups** de [`signup-wizard.html`](./screens/signup-wizard.html) (var. 1–24; o app
ainda não implementa a 007) e dos **emails** de [`emails/`](./emails/README.md) (T005), feita em
04/12/2026 com Chrome headless (molduras de 360 px e 1280 px; emails em 360 e 760 px, claro e
escuro) e o mesmo cálculo de luminância relativa da WCAG 2.1 de `tokens.css`. Especificação em
[`components.md` §17](./components.md#17-assistente-de-cadastro-e-emails--feature-007). Mínimos: 4,5:1
texto normal; 3:1 ícones, bordas de controle e anel de foco. **Nenhum token novo, nenhum ícone novo.**

### Combinações novas — app

| Elemento | Combinação | Razão | Resultado |
|---|---|---|---|
| Trilho do stepper — nomes e "Concluído"/"Não se aplica…" | `text-on-dark-muted` / `brand-navy` · / `brand-navy-2` (fim do degradê) | 9,52 · 6,01 | ✓ AA |
| Trilho — passo atual (nome e "Agora") | branco / `brand-navy` · / `brand-navy-2` | 14,43 · 9,11 | ✓ AAA |
| Trilho — marcador concluído (círculo) | `brand-leaf` / `brand-navy` · / `brand-navy-2` | 8,21 · 5,19 | ✓ (≥ 3:1) |
| Trilho — `Check` no marcador concluído | `brand-navy` / `brand-leaf` | 8,21 | ✓ |
| Trilho — marcador atual (número) | `brand-navy` / branco | 14,43 | ✓ |
| Trilho — anel "a fazer" e anel tracejado "não se aplica" | `text-on-dark-muted` / `brand-navy` | 9,52 | ✓ (≥ 3:1) |
| Trilho — "Entrar"/"Sair" e foco | branco / navy · anel `focus-on-dark` / `brand-navy` · / `brand-navy-2` | 14,43 · 8,56 · 5,40 | ✓ |
| Progresso compacto — "Passo 2 de 6" · nome do passo | `text-muted` / `surface` · `text` / `surface` | 7,35 · 15,54 | ✓ AA |
| Progresso compacto — barra | `primary` / `surface-3` (decorativa, `aria-hidden`; a informação está no texto) · contorno tracejado `border` / `surface` | — · 3,96 | ✓ isenta (1.4.11) · ✓ |
| Campo do código (24 px 750) · ajuda | `text` / `surface` · `text-muted` / `bg` | 15,54 · 6,77 | ✓ |
| "Reenviar código em 0:42" (`aria-disabled`) | `text-muted` / `surface-2` | 6,40 | ✓ AA (mais forte que `text-disabled`: o texto informa o tempo) |
| Bloco "Alterar email" / "Tenho um convite" — texto · borda do campo | `text` / `surface-2` 13,53 · `border` / `surface-2` | 3,45 | ✓ |
| Foco sobre `surface-2` (campos dos blocos) | `focus` / `surface-2` | 4,51 | ✓ (≥ 3:1) |
| Cartão de plano marcado — nome/preço · limites | `text` / `primary-soft` · `text-muted` / `primary-soft` | 13,21 · 6,25 | ✓ AA |
| Cartão de plano — rádio marcado · desmarcado | `primary` / `primary-soft` · `border` / `surface` | 6,67 · 3,96 | ✓ (≥ 3:1) |
| Selo "Selecionado" | `primary` / `surface` | 7,84 | ✓ AA |
| Foco no cartão de plano | `focus` / `bg` | 4,77 | ✓ |
| Concluir — círculo `CircleCheck` · selo "Confirmado" | `success` / `success-soft` | 5,44 | ✓ |
| Concluir — selo "Pendente" | `warning` / `warning-soft` | 6,09 | ✓ AA |
| "Confira seu email" — `Mail` · "Este link não vale mais" — `CalendarX` | `primary` / `primary-soft` · `danger` / `danger-soft` | 6,67 · 5,75 | ✓ |
| Convites — linha do email | `text-muted` / `surface` | 7,35 | ✓ AA |
| "Convite enviado por email…" | `text` / `success-soft` | 13,51 | ✓ AAA |

### Emails (claro / escuro)

Tabela completa em [`emails/README.md`](./emails/README.md#contraste-wcag-21-luminância-relativa). Menor
razão de texto: 6,40 (claro, apoio sobre caixa) e 6,92 (escuro, apoio sobre caixa); botão 7,84 nos
dois. Menor texto: 13 px (rodapé). Logo com fundo branco opaco: legível com inversão automática de
cores (Gmail app). Verificação em clientes reais fica para T035.

### Foco e ordem

- Passo 2: foco inicial no campo do código (única ação); demais passos: `h1`. Ordem: campo →
  "Confirmar código" → "Reenviar código" → "Alterar email".
- "Esqueci minha senha" (`/entrar`) vem **depois** do campo Senha e antes de "Entrar" (var. 16).
- Blocos recolhidos ("Alterar email", "Tenho um convite") recebem o foco no primeiro campo ao abrir e
  devolvem ao gatilho ao cancelar.
- Alvos: todos os botões ≥ 44 px (`sm`) ou 48 px; cartões de plano ≥ 88 px; nenhuma rolagem
  horizontal em 360 px (var. 1–24).

### Achados

Nenhum bloqueante. Ajuste fino registrado na própria especificação: o selo "Selecionado" e o
fundo `primary-soft` do cartão de plano seguem o `PaymentMethodPicker` (§15.3), para a mesma pista
de "escolhido" nas duas telas seguidas (passos 4 e 5).

## Feature 007 — revisão da implementação (T035)

Tarefa T035 de [`specs/007-emails-cadastro-assistente/tasks.md`](../../specs/007-emails-cadastro-assistente/tasks.md).
Revisão **do código** em `frontend/` e `backend/` (sem commit, branch `007-emails-cadastro-assistente`),
feita em 04/12/2026, somente leitura, contra [`components.md` §17](./components.md#17-assistente-de-cadastro-e-emails--feature-007)
e [`signup-wizard.html`](./screens/signup-wizard.html). Arquivos lidos: `pages/signup/*` (`SignupLayout`,
`SignupStepper`, `StepAccount`, `StepVerify`, `StepCompany`, `StepPlan`, `StepPayment`, `StepDone`),
`CompanyForm`, `PaymentSteps`, `ForgotPasswordPage`, `ResetPasswordPage`, `LoginPage`, `InvitePage`,
`InvitationsPage`, `NewInvitationModal`, `InvitationRow`, `InvitationContext`, `i18n/cadastro.pt-BR.json`,
`i18n/pt-BR.json` (`convites`), `i18n/contratacao.pt-BR.json`; e `backend/Pontua.Infra/EmailTemplates/*`
com o `EmailTemplateRenderer`. Sem renderização com dados reais (exige sessão no backend): espaçamentos
conferidos pelas classes Tailwind contra o CSS do mockup. Contraste: nenhuma combinação além das
aprovadas na T004 (mesmos tokens).

### Conferido e aprovado

- **Textos**: todos os textos finais das tabelas da §17 estão no i18n exatamente como especificados
  (conferência automática de todas as linhas das tabelas; `auth.chosenPlan.nextRegisterWizard` em `contratacao.pt-BR.json`).
- **Stepper**: `nav aria-label` + `ol`, `aria-current="step"` só no atual, situação escrita
  ("Concluído", "Agora", "Não se aplica no plano Grátis"); no `compact` a lista é `sr-only` e o resumo
  é `aria-hidden`; passo 5 vira "Não se aplica" na hora ao marcar o Grátis; sem animação.
- **Foco**: `h1` a cada passo (`PageHeader`); passo 2 e telas de senha focam o campo (efeito roda depois
  do `PageHeader`); blocos "Alterar email"/"Tenho um convite" focam o campo ao abrir e devolvem ao
  gatilho; passo 5 foca o `h2` da seção e, no confirmado, o "Continuar"; resultados ("Confira seu
  email", "Senha alterada", "Este link não vale mais") remontam o `PageHeader` e focam o `h1`.
- **Código**: campo único `one-time-code`/`numeric`, colar "123 456" normaliza, sem envio automático,
  botão nunca `disabled` (mensagem "Digite os 6 dígitos"), bloqueio com `aria-describedby` no erro,
  contagem `m:ss` sem `aria-live` e liberação anunciada uma vez.
- **Plano**: rádios nativos num `fieldset` com `legend`, anel de foco via `has-focus-visible`, selo
  "Selecionado" em texto, cartões ≥ 88 px, 2 colunas ≥ 1024.
- **Concluir**: selos texto + ícone (nada só por cor), `Notice warning` só em aguardando/adiado.
- **Senha**: token sai da URL ao montar (`replaceState`); `new-password` + "Mostrar senha" próprio na
  confirmação; "Esqueci minha senha" no `/entrar` depois do campo Senha.
- **Convites**: campo de email depois de "Quantas pessoas…", botão troca para `Mail` "Gerar e enviar
  convite" só com email válido, `Notice success` na folha de criado, linha do email com `Mail` +
  data no fuso da empresa, "Reenviar email" só em ativo com `aria-label` completo; a linha atualiza a
  data (contexto substitui o item) e `409` recarrega a lista. `InvitePage` leva a `/cadastro?convite=`.
- **Emails**: os 20 arquivos de `backend/Pontua.Infra/EmailTemplates/` são **cópias byte a byte** de
  `docs/design/emails/` (`cmp`); `EmailTemplateRendererTests` 46/46 aprovados (seções `#`/`^`, encode
  no HTML, `@content` só no layout). As chaves que os serviços enviam (`firstName`, `code`, `resetUrl`,
  `inviteUrl`, `companyName`, planos…) batem com as dos templates. Verificação em clientes reais
  (Gmail web/app, Outlook) fica para a homologação com MailerSend (T037).

### Obrigatório (vira correção — ⚛️ react-developer)

| # | Arquivo | O que mudar |
|---|---|---|
| A-1 | `pages/signup/SignupLayout.tsx` (+ `StepPlan.tsx`, `StepPayment.tsx`) | ≥ 1024 o conteúdo está sempre centralizado na vertical (`lg:justify-center`). A §17.1 e o mockup (`data-wztop` em t-s4/t-s5) pedem **alinhado ao topo** nos passos 4 e 5: nova prop `top?: boolean` que troca para `lg:justify-start` (manter o padding `lg:p-12`); passar `top` em `StepPlan` e `StepPayment`. Sem isso o passo 5 "pula" ao trocar de seção (dados → forma → instruções têm alturas diferentes). |
| A-2 | `pages/ForgotPasswordPage.tsx`, `pages/ResetPasswordPage.tsx` | Estado de formulário com `h1`/lead alinhados à esquerda, mas os estados de resultado da mesma tela são centralizados e o mockup (t-forgot, t-reset, moldura `pub` igual ao `/entrar`) centraliza o título: usar `PageHeader ... centered` nos formulários. Em `/esqueci-senha`, "Voltar para entrar" é `tertiary` **largura total** (mockup), não `self-start -ml-3`. |

### Sugestões

| # | Arquivo | O que mudar |
|---|---|---|
| S-1 | `pages/signup/StepVerify.tsx` | "Alterar email" tem `aria-expanded={false}` fixo e o `changeBlockId` não é usado. Como o gatilho some ao abrir, remover `aria-expanded` (ou manter o gatilho visível com `aria-expanded`/`aria-controls={changeBlockId}`). |
| S-2 | `pages/signup/StepVerify.tsx`, `ForgotPasswordPage.tsx` | A região `role="status"` não repete um anúncio igual ao anterior (ex.: reenviar duas vezes para o mesmo email). Limpar `status` antes de definir o novo texto (`setStatus("")` + `requestAnimationFrame`). |
| S-3 | `pages/signup/StepPlan.tsx` | O selo "Selecionado" entra no nome acessível do rádio, que já anuncia "marcado": `aria-hidden="true"` no selo. |
| S-4 | `pages/signup/StepAccount.tsx` | `aria-disabled` num `div` sem papel não é exposto e o botão do Google (iframe) continua focável durante "Criando conta…"; usar `inert` no invólucro enquanto `busy`. |
| S-5 | `pages/signup/StepPayment.tsx` | "Pagar depois" usa `disabled` nativo (sai da ordem de foco enquanto salva/gera); padrão do app é `aria-disabled`. |
| S-6 | `pages/signup/StepDone.tsx` | "Começar a usar" sem tratamento offline: `aria-disabled` + "Disponível com conexão", como nos outros passos. |
| S-7 | `pages/ForgotPasswordPage.tsx` | Mockup t-forgot tem ícone `Mail` em "Enviar instruções". |
| S-8 | `pages/signup/StepAccount.tsx` | Link "Entrar" de "Já tem conta?" só sublinha no hover; dentro de frase, preferir sublinhado permanente (WCAG 1.4.1), como os links do painel navy. |

### Contagem

0 bloqueantes · 2 obrigatórios (A-1, A-2) · 8 sugestões. Emails: 0 achados.

---

## Feature 008 — revisão de contraste e foco (T005)

Tarefa T005 de [`specs/008-pagamento-padrao-skill/tasks.md`](../../specs/008-pagamento-padrao-skill/tasks.md).
Revisão **dos mockups** de [`payment-008.html`](./screens/payment-008.html) (var. 1–23; o app ainda não
implementa a 008), feita em 10/12/2026 com Chrome headless (molduras de 360 px e 1280 px) e o mesmo
cálculo de luminância relativa da WCAG 2.1 de `tokens.css`. Especificação em
[`components.md` §19](./components.md#19-pagamento--feature-008). Mínimos: 4,5:1 texto normal; 3:1
ícones, bordas de controle e anel de foco. **Nenhum token novo**; ícone novo: `ScanSearch` (selo "Em
revisão"). Nenhum texto dos mockups cita a instituição de pagamento.

### Combinações novas

| Elemento | Combinação | Razão | Resultado |
|---|---|---|---|
| `ProrationSummary` — rótulos · valores · total | `text-muted` / `surface-2` · `text` / `surface-2` · `text` / `surface-2` (750) | 6,40 · 13,53 · 13,53 | ✓ AA / AAA |
| `ProrationSummary` — crédito "− R$ 26,60" | `success` / `surface-2` | 5,45 | ✓ AA (sinal "−" e rótulo carregam o sentido) |
| Selo da bandeira (`bg-brand`) — texto · ícone | `text` / `surface-2` · `text-muted` / `surface-2` | 13,53 · 6,40 | ✓ AAA / ✓ |
| Bandeira em linha ("Visa •••• 4242") — ícone · texto | `text-muted` / `surface` · `text` / `surface` | 7,35 · 15,54 | ✓ |
| `SavedCardOption` — borda 2 px · título · descrição · `CircleCheck` | `primary` / `primary-soft` · `text` / `primary-soft` · `text-muted` / `primary-soft` · `primary` / `primary-soft` | 6,67 · 13,21 · 6,25 · 6,67 | ✓ AA |
| `SavedCardOption` — ícone no quadrado | `primary` / `surface` | 7,84 | ✓ |
| Campos do formulário — borda · texto · ajuda · placeholder "MM/AA" | `border` / `surface` · `text` / `surface` · `text-muted` / `surface` · `text-subtle` / `surface` | 3,96 · 15,54 · 7,35 · 5,74 | ✓ |
| Campo `readOnly` (enviando) — borda · texto | `separator` / `surface-2` (decorativa) · `text` / `surface-2` | — · 13,53 | ✓ (o texto continua AA; campo bloqueado durante o envio é isento 1.4.11) |
| Erro de campo — borda 2 px · mensagem · ícone | `danger` / `surface` | 6,57 | ✓ AA |
| Caixa "Salvar este cartão…" — borda · marcada · ajuda | `border` / `surface` · `primary` + `Check` branco (7,84) · `text-muted` / `surface` | 3,96 · 7,84 · 7,35 | ✓ |
| Nota de segurança — texto · `ShieldCheck` | `text-muted` / `surface` · `primary` / `surface` | 7,35 · 7,84 | ✓ AA |
| Avisos de recusa / dados não aceitos / cartão salvo indisponível / indisponível | `text` / `danger-soft` · ícone `danger` / `danger-soft` | 13,59 · 5,75 | ✓ AA |
| Aviso "Pagamento temporariamente indisponível" (`disabled`) | `text` / `warning-soft` · `TriangleAlert` `warning` / `warning-soft` | 13,91 · 6,09 | ✓ AA |
| Opções do picker desabilitadas | `text-muted` / `surface` + borda `separator` | 7,35 | ✓ (desabilitado é isento; o texto continua AA) |
| Botões desabilitados com motivo ("Fazer upgrade", "Alterar", "Continuar para pagamento") | `text-disabled` / `surface-2` + motivo `text` / `warning-soft` | 2,64 + 13,91 | ✓ isento (1.4.3); o **motivo** é AA |
| Espera "Aguardando confirmação…" / "Ainda não recebemos…" — texto · ícone | `text` / `warning-soft` · `warning` / `warning-soft` | 13,91 · 6,09 | ✓ AA |
| "Verificar de novo" (`secondary` dentro da caixa de espera) | `primary` / `surface` · borda `border` / `warning-soft` | 7,84 · 3,55 | ✓ |
| "Cartão salvo para as próximas compras." | `text` / `success-soft` · `CircleCheck` `success` | 13,51 · 5,44 | ✓ AA |
| "Não foi possível salvar o cartão…" (neutro) | `text` / `neutral-soft` · `Info` `neutral` / `neutral-soft` | 13,69 · 6,25 | ✓ AA |
| Selo "Em revisão" | `warning` / `warning-soft` | 6,09 | ✓ AA |
| Selo "Expirada" | `neutral` / `neutral-soft` | 6,25 | ✓ AA |
| `PaymentsList` — legenda do crédito | `text-muted` / `surface` | 7,35 | ✓ AA |
| `SavedCardPanel` — ícone · título · data · "Remover cartão" | `primary` / `primary-soft` · `text` / `surface` · `text-muted` / `surface` · `danger` / `surface` | 6,67 · 15,54 · 7,35 · 6,57 | ✓ AA |
| Confirmação em linha — texto · "Cancelar" · "Remover cartão" | `text` / `warning-soft` · `primary` / `surface` (borda `border` / `warning-soft` 3,55) · branco / `danger` | 13,91 · 7,84 · 6,57 | ✓ AA |
| Estado vazio do cartão salvo | `text-muted` / `surface` | 7,35 | ✓ AA |
| "Baixando…" (`secondary` ocupado) | `primary` / `surface` | 7,84 | ✓ |

Razões calculadas sobre os valores de `tokens.css` (`surface-2` #EAF0F5, `primary-soft` #E3EEF8,
`warning-soft` #FFF1D6, `danger-soft` #FDECEA, `success-soft` #E5F3E3, `neutral-soft` #EDF1F5).

### Foco

| Onde | Combinação | Razão | Demonstrado em |
|---|---|---|---|
| "Continuar" do resumo · "Concluir" · "Tentar de novo" | `focus` / `surface` | 5,18 | var. 1, 11, 13, 14 |
| Opção "Cartão de crédito" do picker | `focus` / `surface` (modal) | 5,18 | var. 2 |
| "Pagar R$ 73,30 com Visa •••• 4242" | `focus` / `surface` | 5,18 | var. 3 |
| Número do cartão (padrão, erro, após recusa) | `focus` / `surface` | 5,18 | var. 4, 5, 7–10 |
| "Verificar de novo" dentro da caixa de espera | `focus` / `warning-soft` | 4,64 | var. 17 |
| "Alterar" (forma das renovações) | `focus` / `surface` | 5,18 | var. 19 |
| Pergunta da confirmação em linha (`tabIndex=-1`) | `focus` / `warning-soft` | 4,64 | var. 20 |
| Selo da bandeira / campos sobre `surface-2` (se focáveis em outro contexto) | `focus` / `surface-2` | 4,51 | — |
| Itens dentro de `SavedCardOption` (fundo `primary-soft`) | `focus` / `primary-soft` | 4,40 | — (o botão de pagar fica fora da caixa) |

Todos ≥ 3:1. O anel é `outline` com recuo de 2 px (aparece no modo de alto contraste e não encosta no
vermelho do botão "Remover cartão").

### Outros pontos verificados

- **Nada só por cor (1.4.1)**: bandeira sempre com nome escrito; situação da cobrança = texto + ícone;
  crédito = rótulo "Crédito de…" + sinal "−"; cartão salvo selecionado = borda + `CircleCheck` +
  `sr-only` "selecionado"; pagamento desligado = aviso escrito.
- **Alvos ≥ 44 px**: botões 48 (`sm` 44); campos 48; linha "Salvar este cartão…" 48; opções 72; links
  terciários 44. Em 360 px, Validade/Código e CEP/Número lado a lado ficam com 148 px cada, sem
  rolagem horizontal.
- **Rótulos e erros (1.3.1, 3.3.1, 3.3.2)**: todos os campos com `label` visível; `fieldset`/`legend`;
  erros com `aria-invalid` + `aria-describedby` (erro + ajuda) e texto fixo da API, sem eco do valor.
- **Identificar propósito (1.3.5)**: `autocomplete` `cc-number`, `cc-name`, `cc-exp`, `cc-csc`, `name`,
  `email`, `tel`, `postal-code`.
- **Anúncios (4.1.3)**: `role="alert"` só em resposta a ação (recusa, dados não aceitos, indisponível,
  falha ao baixar); `role="status"` na espera (um texto por mudança); `role="note"` no aviso de modo
  `disabled`; o selo da bandeira **não** é região viva (seria lido a cada tecla).
- **Valores negativos**: "−" (U+2212) + `sr-only` "menos".
- **Sem saída do app**: nenhum `target="_blank"`, nenhum `ExternalLink`, nenhuma URL de terceiros nos
  mockups; o PDF do boleto é um `button` que baixa pela API.
- **Movimento**: a espera não tem spinner contínuo; spinners só nos botões ("Pagando…", "Baixando…"),
  parados com `prefers-reduced-motion`.
- **Pendências para o app**: conferir com leitor de tela (NVDA + Chrome, TalkBack) que o selo da
  bandeira é lido como descrição do número (uma vez, ao focar); que a recusa é anunciada antes do foco
  no número; e que "Visa •••• 4242" é lido "Visa final 4242".

Totais: **0 combinações reprovadas**. Nenhuma cor existente mudou.

## Feature 008 — revisão dos emails de cobrança (T044)

Revisão feita em 10/12/2026 por `ux-designer` dos templates que o `dotnet-developer` criou em
`backend/Pontua.Infra/EmailTemplates/` na T044 de
[`specs/008-pagamento-padrao-skill/tasks.md`](../../specs/008-pagamento-padrao-skill/tasks.md):
`payment-created`, `payment-confirmed`, `payment-overdue`, `payment-refused` (novos) e
`plan-upgraded` (frase da instituição de pagamento retirada). A fonte de design
[`emails/`](./emails/README.md) foi **sincronizada** com o backend (texto idêntico; só a quebra de
linha CRLF da pasta `docs/`, que o teste normaliza) e o README dos emails ganhou os quatro tipos e as
chaves. Com isso, as substituições de `PENDING_DESIGN_CHANGES` em
`backend/Pontua.Tests/Infra/EmailTemplateRendererTests.cs` deixam de casar e podem ser removidas pelo
`dotnet-developer` (o teste continua passando com ou sem elas).

### Conferido e aprovado

- **Nenhuma menção à instituição de pagamento** em assunto, pré-cabeçalho, HTML ou texto dos cinco
  emails (nem nos demais da pasta). A única ação de cada email é a página do plano do Pontua,
  `{{appUrl}}/empresa/plano`, no botão e no `.txt`.
- **Contraste**: nenhuma combinação nova — os emails reutilizam só as da tabela "Contraste" de
  [`emails/README.md`](./emails/README.md): texto `#0A2540`/`#FFFFFF` 15,54; apoio
  `#44586C`/`#FFFFFF` 7,35; rótulos `#44586C`/`#EAF0F5` 6,40; valores `#0A2540`/`#EAF0F5` 13,53;
  botão `#FFFFFF`/`#0A5394` 7,84 (modo escuro idem, pelas classes `pt-*`). Tudo AA, quase tudo AAA.
- **Texto alternativo**: não há `<img>` no conteúdo nem no layout (wordmark "Pontua" em texto), então
  não há `alt` a escrever; clientes que bloqueiam imagens mostram o email inteiro.
- **Links descritivos**: "Pagar no Pontua", "Pagar agora no Pontua", "Atualizar o pagamento", "Ver o
  plano da empresa" — fazem sentido fora do contexto (2.4.4) e dizem para onde levam; nenhum "clique
  aqui". Destino único e conhecido (o próprio app), por isso sem o "copie e cole" dos links de token.
- **Estrutura**: um `h1` por email; resumo em tabela de dados com `th scope="row"` e `aria-label`
  ("Resumo da cobrança…"); tabelas de layout com `role="presentation"`; valores com
  `tabular-nums`; nada só por cor (situação dita no título: "Cobrança vencida", "Cartão recusado").
- **Saudação sem nome** para o email de cobrança da empresa (`{{^firstName}}Olá.`) e rodapé que
  explica por que a pessoa recebeu ("responsável ou contato de cobrança").
- **Tom**: direto e calmo, sem alarme nem culpa; o vencido diz o efeito (uso suspenso), tranquiliza
  (dados guardados) e oferece saída (outra forma de pagamento ou plano Grátis). O `payment-created`
  tem um bom alerta antifraude ("Não pague cobranças recebidas por outros canais sem conferir lá").

### Sugestões de texto (vão para o `dotnet-developer`; templates do backend não foram alterados)

Se aceitas, o `dotnet-developer` muda `backend/` e o `ux-designer` espelha em `docs/design/emails/`
na mesma entrega (ou o backend registra a diferença em `PENDING_DESIGN_CHANGES`).

1. **`payment-overdue` — coerência com o bloqueio (importante).** O texto afirma "o uso do Pontua
   fica suspenso", mas `PaymentEventService` só chama `BlockAsync` quando
   `payment.ProviderSubscriptionId == subscription.ProviderSubscriptionId` e envia o aviso em
   qualquer caso. Ou o aviso só sai quando o bloqueio acontece, ou o texto deixa de afirmar a
   suspensão nesses casos. Decisão do backend.
2. **`payment-overdue` — dizer como volta.** Trocar "Até o pagamento, o uso do Pontua fica suspenso;
   os dados da empresa continuam guardados." por "Enquanto a cobrança não for paga, o uso do Pontua
   fica suspenso. Os dados da empresa continuam guardados e o acesso volta assim que o pagamento for
   confirmado." (html e txt).
3. **`payment-created` — parágrafo de apoio sem citar a outra forma.** O email vai só para PIX **ou**
   boleto, mas cita os dois. Trocar "O código PIX e a linha digitável do boleto ficam na página do
   plano." por "Os dados para pagar pelo {{methodLabel}} ficam na página do plano." e, para clareza,
   "Não pague cobranças recebidas por outros canais sem conferir lá." por "Recebeu uma cobrança por
   outro canal? Confira se ela aparece lá antes de pagar."
4. **`payment-refused` — tirar a dúvida de cobrança em dobro.** Trocar "Uma nova tentativa no mesmo
   cartão pode acontecer automaticamente nos próximos dias." por "Nos próximos dias, pode haver uma
   nova tentativa automática no mesmo cartão; se ela for aprovada, você recebe a confirmação por
   email." (mantém só o que o sistema garante: o `payment-confirmed`).
5. **`plan-upgraded` — abranger cartão.** Para assinatura no cartão não há `payment-created`, só
   confirmação ou recusa; "Os avisos das próximas cobranças chegam por email, enviados pelo próprio
   Pontua." fica mais exato como "Os avisos sobre as próximas cobranças chegam por email, enviados pelo
   próprio Pontua." (ajuste fino).

### Pendências

- Captura em clientes reais (Gmail web/app, Outlook, Apple Mail) com os emails do outbox em
  homologação, como na T035 da 007.

Totais: **0 combinações reprovadas**, **0 imagens sem texto alternativo**, **0 links genéricos**;
1 sugestão importante (coerência do aviso de vencida com o bloqueio) e 4 ajustes de texto.

### Situação das sugestões (10/12/2026)

As cinco sugestões foram **aceitas e aplicadas** pelo `dotnet-developer` em
`backend/Pontua.Infra/EmailTemplates/` com o texto proposto acima, e o item 1 foi resolvido no
comportamento: o `payment-overdue` só é enviado quando a empresa é de fato bloqueada, então a frase
"o uso do Pontua fica suspenso" é sempre verdadeira. `payment-overdue`, `payment-created`,
`payment-refused` e `plan-upgraded` (html e txt) foram espelhados de novo em
[`emails/`](./emails/README.md); o teste de identidade passa e as entradas de
`PENDING_DESIGN_CHANGES` não casam mais com nenhum arquivo do design (podem ser removidas).
