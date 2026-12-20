# Pontua — Especificação de componentes

Tarefa T003 · direção [Expediente](./DESIGN_DIRECTION.md) · tokens [`tokens.css`](./tokens.css)
(classes Tailwind via [`tailwind-theme.css`](./tailwind-theme.css)) · telas em
[`screens/`](./screens/index.html).

Este documento é a especificação para o `react-developer` (T020+). Ele descreve
**props, estados, variantes, tokens e acessibilidade**; não contém `.tsx`. Os nomes de classe
citados são utilitários do Tailwind gerados pelo `@theme` (ex.: `bg-surface`, `text-muted`,
`rounded-card`). Os mockups usam classes próprias (`.btn`, `.badge`…) apenas para demonstração.

## 0. Regras comuns a todos os componentes

| Estado | Regra visual | Regra técnica |
|---|---|---|
| **Padrão** | conforme cada componente | — |
| **Hover** (só ponteiro fino) | fundo um passo acima (`surface` → `surface-3`; `primary` → `primary-hover`) | `@media (hover:hover)` — nunca depender de hover para revelar ação |
| **Foco** | anel `focus` 3 px + recuo 2 px (`outline`, não `box-shadow`, para aparecer no modo de alto contraste); sobre navy usar `focus-on-dark` | `:focus-visible`; ordem de foco = ordem visual |
| **Pressionado** | fundo dois passos acima (`primary-pressed`, `surface-3`) + `scale(0.98)` só em botões (remove com reduced-motion) | `:active` / `data-state` |
| **Desabilitado** | fundo `surface-2` (exceto botões `icon`: sem fundo, só ícone `text-disabled` — um círculo cinza parece "selecionado"), texto `text-disabled`, sem sombra, cursor `not-allowed`; **sempre** acompanhado de explicação visível perto quando o motivo não for óbvio (ex.: "Disponível com conexão") | `disabled` nativo; se precisar continuar focável para ler o motivo, `aria-disabled="true"` + `aria-describedby` |
| **Carregando** | spinner `LoaderCircle` 20 px girando no lugar do ícone; texto muda para gerúndio ("Registrando…"); largura não muda | `aria-busy="true"`; botão não reenvia; anúncio via toast ao concluir |
| **Erro** | borda `danger` 2 px + ícone `CircleAlert` + mensagem `danger` abaixo | `aria-invalid="true"` + `aria-describedby` → id da mensagem |

Outras regras:

- Alvo mínimo 44 × 44 px (`min-h-touch min-w-touch`); controles padrão 48 px (`h-control`).
- Todos os textos vêm de i18next (chaves em `pt-BR`); nada de texto fixo em componente.
- Horas/saldos: `tabular-nums`. Saldo negativo com "−" (U+2212), nunca hífen.
- Movimento: só `transition-[background-color,box-shadow,transform]` com `duration-(--pt-duration-fast)`;
  tudo some com `motion-reduce:`.
- Composição: Radix Dialog (modais/folhas), sonner (toasts), lucide-react (ícones). Nenhum outro
  kit de componentes é necessário; shadcn/ui pode servir de **referência de estrutura** para
  `Button`, `Dialog` e `Select`, mas os estilos vêm destes tokens.

---

## 1. Layout

### 1.1 AppShell

Casca de todas as rotas autenticadas com empresa ativa.

| Faixa | Estrutura |
|---|---|
| `< 1024 px` | `TopBar` (56 px, `surface`, sombra inferior `separator`) · `OfflineBanner`/`UpdatePrompt` (quando houver) · `<main>` rolável · `BottomNav` (64 px + safe-area, fixa) |
| `≥ 1024 px` | `SideNav` fixa à esquerda (264 px, `surface`, borda direita `separator`) · coluna de conteúdo com banners no topo e `<main>` com `max-w-content` centralizado, padding 24 px |

Props: `children`, `title` (título da tela, vira `h1` dentro do `<main>`; a TopBar mostra o nome
da empresa, não o título), `actions?` (botões do cabeçalho da tela).

Acessibilidade: link "Pular para o conteúdo" como primeiro foco (visível no foco); landmarks
`header`, `nav aria-label="Principal"`, `main id="conteudo"`; ao trocar de rota, foco vai para o
`h1` (tabIndex -1) e `document.title` = "{Tela} · Pontua".

#### TopBar (< 1024 px)

`[símbolo 28 px] [CompanySwitcher (flex-1)] [botão Conta 44 px, ícone UserRound, aria-label "Minha conta"]`

> **Feature 010:** o símbolo é o `BrandHomeLink` (§21.1) — alvo 44 × 44, nome "Pontua — início do app", `img alt=""`.

#### BottomNav (< 1024 px)

- Até 4 destinos, largura igual, 64 px de altura; ícone 24 px sobre rótulo `caption`.
- Destinos: **Ponto** (`Clock`, `/`) · **Histórico** (`History`) · **Aprovações**
  (`ClipboardCheck`, só responsável/gestor) · **Empresa** (`Building2`). Membro comum vê 3 destinos.
- Ativo: ícone e texto `primary`, "pílula" `primary-soft` de 56 × 32 px atrás do ícone, peso 700;
  `aria-current="page"`. Inativo: `text-muted`.
- `padding-bottom: env(safe-area-inset-bottom)`; o `<main>` recebe `padding-bottom` igual à altura
  da barra para nada ficar escondido.

#### SideNav (≥ 1024 px)

Ordem: `logo.png` (altura 36 px, `BrandHomeLink` §21.1 — feature 010) → `CompanySwitcher` (largura total) → destinos
(itens de 48 px, ícone 20 + rótulo `body-sm` 600, ativo `bg-primary-soft text-primary` com barra
de 3 px `primary` à esquerda) → espaço → `InstallAppButton` (variante discreta) → item "Minha conta"
com nome e e-mail do usuário.

#### PendingCounter (contador de pendências)

- Pílula `warning-solid` com número `brand-navy` 12 px/700, mínimo 20 × 20 px, borda 2 px
  `surface` (separa do ícone). No BottomNav fica no canto superior direito do ícone; no SideNav,
  à direita do rótulo. "99+" acima de 99. Some quando 0.
- Texto acessível: o link recebe `aria-label="Aprovações, 3 pendências"` (singular "1 pendência");
  o número visual fica `aria-hidden`. Quando o número muda, não anunciar (evitar ruído) — o toast
  da aprovação já anuncia.

#### CompanySwitcher

- Botão 44 px: nome da empresa (`title-sm`, quebra em até 2 linhas, nunca corta) + papel em
  `caption text-muted` ("Responsável", "Gerente", "Membro" — feature 003) + `ChevronsUpDown`.
- Abre `Modal` (folha no celular) "Trocar de empresa": lista de empresas como `radio` (linha de
  56 px, nome + papel, `Check` na ativa), botão secundário "Criar empresa" e link "Tenho um convite".
- Com fila offline de outra empresa: linha mostra `CloudUpload` + "1 aguardando envio".
- Com 1 empresa só: continua sendo botão (abre a folha com "Criar empresa"), nunca texto estático.

### 1.2 PageHeader

`h1` `title-lg` + subtítulo opcional `body-sm text-muted` + ações à direita (≥ 1024) ou abaixo
(< 1024, botões largura total). Em telas de detalhe, botão "Voltar" (`ChevronLeft` + texto) acima
do título.

---

## 2. Ponto

### 2.1 ClockPanel

Cartão `rounded-xl` com degradê `brand-navy → brand-navy-2` (160°), texto branco, classe `on-dark`
(foco `focus-on-dark`).

Conteúdo: data longa (`body-sm on-dark-muted`, "terça-feira, 25 de novembro") → hora `text-clock`
`tabular-nums` ("08:42", segundos **não** exibidos, evita anúncio e movimento) → linha "Próxima:
**Retorno** · previsto 13:00" (`body` 600) → fuso da empresa em `caption on-dark-muted` quando
diferente do aparelho ("Horário de Brasília").

- A hora mostrada é a do servidor (`serverOffset`); o elemento é `<time>` com `aria-live="off"`
  (não anunciar a cada minuto).
- Sem jornada para o dia: "Hoje não é dia útil para você" no lugar de "Próxima".
- Todas marcadas: "Jornada de hoje completa" + `CircleCheck` `brand-leaf`. "Marcada" = marcação
  que conta (`valid`/`approved`). Período coberto só por marcação **pendente** mostra `Hourglass`
  (`warning-solid` sobre o navy) no lugar do `Check`, e enquanto houver pendente o texto é
  "Jornada de hoje registrada · 2 pendentes" (nunca "completa"); o mesmo vale para o anel e para
  "N de M marcações feitas hoje" (pendentes não contam). Fila offline: `CloudUpload`.
  (Regra explicitada na revisão T070.)

### 2.2 PunchButton (botão de ponto)

O elemento dominante da tela.

| Propriedade | Valor |
|---|---|
| Forma | círculo `size-punch` (184 px; 216 px ≥ 1024), `bg-primary`, `shadow-punch` |
| Conteúdo | ícone `Clock` 40 px + "Registrar ponto" (`text-punch`) + linha `caption` com o período ("Retorno") |
| Anel de progresso | SVG ao redor (8 px, `brand-green` sobre fundo claro): arco = marcações feitas / previstas; decorativo (`aria-hidden`) — o progresso também está escrito na lista do dia |
| Posição | centralizado, na metade inferior da área visível acima da BottomNav (≈ 120–320 px acima da borda inferior em 360 × 740); no desktop, centralizado **abaixo** do painel do relógio, na coluna esquerda (como em `screens/clock.html`; texto corrigido na revisão T070) |
| Rótulo acessível | `aria-label="Registrar ponto: Retorno"` (ou "Registrar ponto: marcação extra") |

Estados:

| Estado | Visual | Comportamento |
|---|---|---|
| Padrão | como acima | toque → `ConfirmModal` de registro |
| Hora prevista (±10 min) | halo verde pulsante (`animate-punch-pulse`) | sem pulso com reduced-motion |
| Hover / pressionado | `primary-hover` / `primary-pressed` + `scale(0.97)` | — |
| Foco | anel `focus` 3 px com recuo 4 px (fora do anel de progresso) | — |
| Carregando | spinner no lugar do ícone, "Registrando…" | `aria-busy`; ignora toques |
| Aguarde (< 1 min da última) | `surface-2` com borda `border`, texto `text` "Aguarde 42 s" + `caption` "para marcar de novo" | `aria-disabled` + contagem atualizada no texto a cada 5 s (não a cada segundo); explicação em `aria-describedby` |
| Offline | igual ao padrão + selo `CloudOff` "Sem conexão" no topo do botão; linha abaixo: "Será guardada e enviada depois" | registra na fila; toast "Marcação guardada…" |
| Fora do dia útil | igual ao padrão; aviso âmbar `Notice` acima do botão | confirmação inclui o aviso |
| Sem permissão / sem cargo | não renderiza; `EmptyState` explica | — |

Toque com `?acao=registrar` (atalho do PWA) abre a confirmação direto.

### 2.3 PunchConfirm (variante de ConfirmModal)

Título "Registrar ponto?" · corpo: hora grande (`display`, `tabular-nums`) + "Período: **Retorno**"
(ou "Marcação extra") · aviso âmbar quando fora do dia útil · aviso índigo quando offline ·
botões: **"Confirmar"** primário (largura total, 56 px, recebe o foco inicial) e "Cancelar"
secundário. Ao confirmar: fecha, toast de sucesso "Retorno registrado às 13:02" (`CircleCheck`)
e a lista do dia ganha a linha nova com destaque `success-soft` por 2 s (sem animação com
reduced-motion).

### 2.4 TodayTimeline (marcações de hoje)

Lista ordenada (`<ol>`) dos períodos do dia: cada linha 56 px = marcador (círculo 12 px: cheio
`success` se marcado, contorno `border` se previsto, `warning` se pendente) + nome do período
(`body` 600) + previsto (`caption text-muted` "previsto 13:00") + horário marcado à direita
(`title-sm tabular-nums`) + `PunchBadge` quando houver tipo/status. Marcações extras entram na
ordem cronológica com nome "Extra". Linha da próxima marcação: fundo `primary-soft` + texto
"Próxima". Itens da fila offline aparecem com selo "Aguardando envio".

---

## 3. Marcações e dias

### 3.1 PunchBadge

Selo de 24 px de altura, `rounded-sm`, padding 0 8 px, ícone 14 px + `caption` 600, fundo `*-soft`
e texto/ícone na cor do estado. Combina **tipo** + **status** em até dois selos lado a lado
(tipo primeiro).

| Entrada (`kind`, `status`, `periodName`) | Selo(s) |
|---|---|
| `normal`, `valid` | nenhum selo (a linha mostra `CircleCheck` `success` 16 px com texto oculto "Válida") |
| `manual` | [`PenLine` Manual · `primary`/`primary-soft`] |
| `offline` | [`CloudOff` Offline · `offline`/`offline-soft`] |
| `pending` | [`Hourglass` Pendente · `warning`/`warning-soft`] |
| `approved` | [`CircleCheck` Aprovada · `success`/`success-soft`] |
| `rejected` | [`CircleX` Rejeitada · `danger`/`danger-soft`] |
| `cancelled` | [`Ban` Cancelada · `neutral`/`neutral-soft`] — horário riscado (`line-through`) e `text-muted` |
| `superseded` | [`Undo2` Substituída · `neutral`/`neutral-soft`] — horário riscado |
| `periodName == null` | o nome do período vira "Extra"; o selo [`Plus` Extra · `neutral`] só aparece quando a marcação **não** tem outro selo de tipo (manual/offline), para manter o máximo de dois selos (regra esclarecida na revisão T070) |
| fila local `waiting` | [`CloudUpload` Aguardando envio · `offline`] |
| fila local `rejected` | [`TriangleAlert` Recusada · `danger`] + motivo na linha |
| `pendingReason == outsideWorkday` | Pendente + `caption` "Fora do dia útil" na linha |

Exemplos de leitura completa: "Manual · Pendente", "Offline · Pendente", "Manual · Aprovada".
Acessibilidade: o selo é texto real (não `title`), então o leitor lê "Saída, 17:04, Manual,
Pendente". Nunca usar só o ícone.

### 3.2 HoursBalance

Exibe saldo `±hh:mm` com sinal sempre visível: positivo `success` "+01:15", negativo `danger`
"−00:30", zero `text-muted` "00:00". Tamanhos: `display` (totais), `title-sm` (dia). `aria-label`
"Saldo: mais 1 hora e 15 minutos" / "menos 30 minutos".

### 3.3 DayCard

Cartão do dia no histórico e no detalhe de membro.

- **Cabeçalho** (botão de 56 px que expande/recolhe em < 1024; sempre aberto ≥ 1024): data
  "seg, 24 nov" (`title-sm`) + resumo à direita "08:48 / 08:00" + `HoursBalance` do dia.
  `aria-expanded`.
- **Corpo**: lista dos períodos previstos com a marcação de cada um (mesma linha da
  `TodayTimeline`), marcações extras e pedidos manuais. Correção pendente mostra **original e
  correção lado a lado**: original com horário riscado e selo "Substituída" quando aprovada, ou
  "Original" (`neutral`) enquanto a correção está pendente; correção com "Manual · Pendente".
- **Ações** (rodapé, botões terciários 44 px): "Incluir marcação" (`Plus`), por linha um menu
  "Mais ações" (`Ellipsis`, `aria-label="Ações da marcação Saída 17:04"`) com "Corrigir horário",
  "Cancelar pedido" (só pendente próprio), "Ver detalhes".
- **Variantes**:
  - *Dia útil sem marcação*: faixa esquerda 4 px `danger` + selo [`CalendarX` Sem marcação ·
    `danger`] no cabeçalho + texto "Nenhuma marcação neste dia útil" + ação "Incluir marcação".
  - *Fim de semana / folga*: cabeçalho `text-muted`, "Folga", recolhido, sem saldo.
  - *Hoje*: selo `primary` "Hoje".
  - *Fora do limite manual*: ação "Incluir marcação" não aparece (as datas também ficam bloqueadas
    no seletor).

#### 3.3a Variante compacta — horários em uma linha (revisão "até 4 horários numa linha")

Pedido: "caso tenha até 4 horários para marcar, fique tudo em uma linha. Apenas os horários".
Direção: **faixa de fichas de horário** (flat, tabular), sem rótulos visíveis; a ordem da jornada
(Entrada → Pausa → Retorno → Saída) já diz qual é qual.

**Quando entra** (`compact`): `rows = buildDayRows(day)` com `1 ≤ rows.length ≤ 4` (previstos +
extras, já juntos e ordenados) **e** nenhuma linha que só a lista completa sabe mostrar:
- nenhuma linha com `corrections.length > 0` (par original/correção lado a lado);
- com `renderReview` (Pontos do colaborador): nenhuma marcação `pending` (os botões
  Aprovar/Rejeitar ficam embaixo da linha);
- sem `renderPunchAction`: nenhuma marcação com `justification` ou `reviewLine` (sem a ficha
  clicável, o texto se perderia). Com `renderPunchAction` o detalhe fica atrás do toque.

Fora disso (> 4 linhas, correção, pendente para analisar…) o corpo fica **exatamente como hoje**.
`rows.length === 0`, bloco da justificativa do dia, rodapé ("Incluir marcação", "Justificar",
cancelar/remover) e cabeçalho não mudam. Vale em **todas as larguras** (≥ 1024 o cartão fica
sempre aberto e também ganha altura).

**Layout** (`ol`, `aria-label={t("historico:day.punchesLabel")}`): `grid grid-flow-col
auto-cols-fr gap-2 px-4 py-3`; ≥ 1024 `lg:auto-cols-[6rem] lg:justify-start lg:gap-3`.

```
343 px de cartão → 311 úteis; 4 fichas: (311 − 3×8) / 4 = 71 px cada
[ 08:02 ] [ 12:01 ] [ ⌛13:05 ] [ ┆17:00┆ ]
  feita     feita    pendente    prevista, não marcada (tracejada, esmaecida)
```

**Ficha** (`li` → `span` estático ou o gatilho da ação): `relative flex min-h-touch items-center
justify-center rounded-control border text-[1.0625rem] tabular-nums whitespace-nowrap`; o horário
nunca quebra. Indicador de estado = **forma + ícone**, a cor só reforça. Ícone num selo de canto
(`absolute -top-1.5 -right-1.5 grid size-4 place-items-center rounded-full bg-surface ring-1
ring-current`, ícone lucide `size-3`, `aria-hidden`) — não consome largura. Um ícone por ficha,
nesta prioridade:

| Estado (marcação que vale: `effectivePunchOf(row)`) | Ficha | Horário | Selo de canto |
|---|---|---|---|
| Feita (`valid`/`approved`, `normal`) | borda sólida `border-separator`, `bg-surface` | `localTime`, `font-bold text-text` | — |
| Pendente | borda sólida `border-warning`, `bg-warning-soft` | `localTime`, `font-bold text-text` | `Hourglass` `text-warning` |
| Recusada (`rejected`) | borda sólida `border-separator` | `localTime` `text-muted line-through` | `CircleX` `text-danger` |
| Cancelada / substituída | idem recusada | idem | `Ban` / `Undo2` `text-neutral` |
| Manual (feita) | como feita | idem | `PenLine` `text-primary` |
| Offline (feita) | como feita | idem | `CloudOff` `text-offline` |
| Extra (sem período) | como feita | idem | `Plus` `text-neutral` |
| **Prevista, não marcada** (`punch === null`) | borda **tracejada** `border-dashed border-border`, `bg-transparent` | `expectedTime` `font-medium text-subtle` (o previsto esmaecido, não "—") | — |

Prioridade do selo: pendente > recusada > cancelada/substituída > manual > offline > extra.
Período sem `expectedTime` e sem marcação (raro): "—" `text-subtle` na ficha tracejada.

**Ações por ficha** — `renderPunchAction` ganha um 3º argumento opcional, só no modo compacto:
`renderPunchAction(punch, name, chip?: { label: string; className: string; children: ReactNode })`.
Com `chip`, a tela renderiza **o mesmo gatilho de hoje** (Histórico: `button` que abre o menu
"Mais ações"; Detalhe do membro: `Link` para `punchDetail`) com `className={chip.className}`,
conteúdo `chip.children` (horário + selo) e `aria-label` = `t("historico:actions.label", { punch:
chip.label })` / `t("membros:punchDetails", { punch: chip.label })`. A ficha inteira é o alvo
(≥ 44 × 71 px; foco `focus-visible:ring-2 ring-focus ring-offset-2`; `active:bg-pressed`).
Ficha sem `actionPunchOf(row)` (não marcada) fica estática. Sem `renderPunchAction` (Pontos do
colaborador) todas são estáticas.

**Acessibilidade** — cada ficha tem nome completo (`sr-only` na estática, `chip.label` na
clicável), montado como `[nome, previsto?, marcação|não marcada, selos…].join(", ")`:
"Entrada, previsto 08:00, marcado às 08:02" · "Saída, previsto 17:00, sem marcação" ·
"Retorno, previsto 13:00, marcado às 13:05, Manual, Pendente" · "Extra, marcado às 19:10, Extra".
Selos via `ponto:badges.*` (mesma regra do `PunchBadge`); `pendingReason === "outsideWorkday"`
acrescenta `ponto:today.outsideWorkday`. O texto visível fica `aria-hidden` para não ser lido duas vezes.

**i18n novas** (`historico:day`):

| Chave | pt-BR |
|---|---|
| `historico:day.punchesLabel` | `Marcações do dia` |
| `historico:day.chip.punchedAt` | `marcado às {{time}}` |
| `historico:day.chip.notPunched` | `sem marcação` |

Reutilizadas: `ponto:today.expected` ("previsto {{time}}"), `ponto:extra`, `ponto:badges.*`,
`ponto:today.outsideWorkday`, `historico:actions.label`, `membros:punchDetails`.

**Testes** (`DayCard.test.tsx`): 4 previstas → um `ol` "Marcações do dia" com 4 itens e nenhum
rótulo visível "Entrada"; 5 linhas → lista completa; correção ou pendente com `renderReview` →
lista completa; nome acessível da ficha não marcada = "Saída, previsto 17:00, sem marcação";
ficha clicável chama `renderPunchAction` com `chip`; axe sem violações.

### 3.4 HoursSummary (totais)

Grade de 3 métricas: Trabalhado · Previsto · Saldo (`display` tabular, rótulo `caption
text-muted`). < 1024: cartão de largura total no topo, 3 colunas iguais (quebra para 1 coluna
com zoom 200 %). ≥ 1024: cartão fixo (sticky) na coluna lateral direita, com a lista de
**semanas** abaixo (linha por semana "17–23 nov · 44:10 / 44:00 · +00:10"). Aviso `caption`
"Marcações pendentes não entram no total."

### 3.5 ManualPunchForm (folha "Incluir marcação" / "Corrigir horário")

Campos: Data (`input type="date"` com `min`/`max` calculados — R-13; datas fora do intervalo
ficam desabilitadas no seletor nativo e, se digitadas, erro "Escolha uma data entre 26/10 e
hoje."), Horário (`type="time"`, erro "O horário não pode estar no futuro."), Justificativa
(`textarea`, obrigatória, contador "0/500", erro "Explique o motivo da marcação."). Em "Corrigir
horário" aparece acima o bloco somente leitura "Original: Saída · 17:04". Rodapé: "Enviar pedido"
primário + "Cancelar". Nota `caption`: "O pedido fica pendente até o responsável aprovar e não
conta nas horas antes disso."

---

## 4. Filtros

### 4.1 PeriodFilter

Barra de 48 px: botão `ChevronLeft` (44 px, `aria-label="Mês anterior"`) · rótulo central do
período (`title-sm`, "Novembro de 2026"; com intervalo: "01/11 – 15/11/2026") · `ChevronRight`
(`aria-label="Próximo mês"`; desabilitado no mês corrente quando o futuro não faz sentido) · botão
"Filtro avançado" (`SlidersHorizontal` + texto a partir de 400 px; abaixo disso só o ícone, com
`aria-label="Filtro avançado"`, para o rótulo do mês caber em uma linha). O rótulo central é
`aria-live="polite"` para anunciar a troca.

**Uma linha só, sempre** (revisão "não quebrar linha", 375 px → 343 px úteis). O contêiner deixa
de ser `flex-wrap`: `flex min-h-control flex-nowrap items-center gap-2`, altura fixa 48 px. A
pílula "Período personalizado" visível na segunda linha some; no modo personalizado a **própria
data vira a pílula**:

```
mês:           [‹ 44] 8 [   Novembro de 2026   (flex-1) ] 8 [› 44] 8 [⚙ 44]
personalizado: [‹ 44] 8 [ 18/12 – 17/01/2026 | ✕ 44 ] (flex-1) 8 [› 44]
               44 + 8 + 231 + 8 + 44 = 335 ≤ 343 (pior caso, intervalo cruzando anos)
```

- **Pílula (só com `isRange`)**: `span` `flex min-w-0 flex-1 items-center justify-between
  rounded-control border border-primary bg-primary-soft text-primary` contendo dois alvos:
  1. `button` (abre o modal, `aria-haspopup="dialog"`) `min-h-touch flex-1 pl-3 pr-1 text-left
     active:bg-pressed`, conteúdo = `<span class="sr-only">{t("comum:period.custom")}, </span>` +
     `<span aria-live="polite" class="text-body font-semibold tabular whitespace-nowrap">{label}</span>`.
     Nome acessível: "Período personalizado, 18/12 – 17/01/2026"; o `aria-live` continua só na data.
  2. `button` só-ícone `X` (`size-5`), `inline-grid size-touch place-items-center rounded-control
     active:bg-pressed`, `aria-label={t("comum:period.clear")}` = "Limpar período personalizado".
- **Significado sem depender de cor**: forma de pílula com **borda** `border-primary` (o rótulo do
  mês é texto solto), o `✕` presente e o prefixo `sr-only`. Sem ícone extra: não cabe no pior caso.
- **Data**: `text-body` (16 px, `font-semibold`, `tabular`), **nunca** abaixo disso e nunca
  `truncate`; `whitespace-nowrap` (substitui `text-balance wrap-normal`). Largura medida do pior
  caso "18/12 – 17/01/2026" ≈ 175 px. No modo mês o rótulo segue `title-sm` + `whitespace-nowrap`.
- **Setas no personalizado**: continuam visíveis e ativas — hoje `previousMonth/nextMonth` saem do
  intervalo e vão ao mês anterior/seguinte ao início dele (comportamento mantido). Em telas
  `< 360 px` (`max-[359px]:hidden` nas duas setas, só com `isRange`) elas somem para a pílula caber;
  o `✕` devolve ao mês com setas.
- **"Filtro avançado"** só aparece no modo mês (ícone 44; texto a partir de 400 px, como antes).
  No personalizado o modal abre tocando a data.
- **Desktop**: mesma estrutura e mesmas classes (cabe com folga); nada específico.
- **i18n**: só `comum:period.clear` muda → "Limpar período personalizado" (era "Limpar filtro
  avançado"). `comum:period.custom` ("Período personalizado") passa a ser usado como prefixo `sr-only`.
  Nenhuma chave nova.

### 4.2 AdvancedFilterModal

Título "Filtro avançado" · campos "Data inicial" e "Data final" (`type="date"`) lado a lado
≥ 360 px · atalhos em chips: "Esta semana", "Semana passada", "Últimos 30 dias" · erros:
"A data final deve ser depois da inicial.", "O período máximo é de 366 dias." · botões
"Aplicar" (primário) e "Limpar" (terciário). Em Aprovações, os filtros de **Situação**
(segmented: Todas · Pendências · Sem marcação) e **Cargo** (`Select`) ficam **na própria tela**,
logo abaixo do `PeriodFilter` (como em `screens/approvals.html`), e não dentro do modal (texto
corrigido na revisão T070). Datas lado a lado a partir de 360 px só se cada campo tiver
≥ 150 px úteis; abaixo disso, empilhadas.

### 4.3 SegmentedControl

Grupo de `radio` estilizado: trilho `surface-2` `rounded-md`, opção 44 px, selecionada `surface`
com `shadow-sm` e texto `text` 650; não selecionada `text-muted`. Usado em: modo semanal/diário,
ativos/inativos, situação no painel. `role="radiogroup"` + `aria-label`.

**Variante `count`** (filtro "Situação" do painel, §12.3): opção ganha `count?: number` e
`ariaLabel?: string`; o trilho passa a `grid grid-cols-{n}` (partes iguais) e cada parte empilha
contagem (`text-body font-bold leading-5 tabular-nums`) sobre rótulo (`text-caption font-semibold
leading-4 truncate`), mantendo 44 px de altura mínima. Selecionada também ganha `ring-1 ring-border`
(a borda reforça a pastilha sobre o trilho claro). Detalhes e medidas em §12.3.

---

## 5. Aprovações

### 5.1 ApprovalDayGroup

Cabeçalho grudado (`sticky`, `z-sticky`, fundo `bg`) "Segunda, 24 de novembro" + contagem
"3 pessoas". Itens: `ApprovalMemberCard`.

### 5.2 ApprovalMemberCard

Cartão: avatar de iniciais 40 px (`primary-soft`/`primary`) + nome (`title-sm`) + cargo
(`caption text-muted`) + selo de situação: [`CalendarX` Sem marcação · `danger`] ou
[`Hourglass` 2 pendências · `warning`]. Corpo: todas as marcações do dia (linhas da
`TodayTimeline` compactas), cada marcação pendente com justificativa em bloco `surface-2`
(`body-sm`, itálico não) e ações por marcação:

- **Aprovar**: botão `success-solid`, texto branco, `Check` + "Aprovar", 44 px.
- **Rejeitar**: botão secundário com borda `danger` e texto `danger`, `X` + "Rejeitar", 44 px.
- `aria-label` completo: "Aprovar Saída 17:04 de Ana Souza".
- < 1024: os dois botões dividem a largura (50 %/50 %) abaixo da justificativa; ≥ 1024: à direita
  da linha.
- Após aprovar: a linha troca para selo "Aprovada" na hora (otimista), botões somem, toast
  "Marcação aprovada". Se outra pessoa já analisou (409): toast de aviso "Esta marcação já foi
  analisada por Carlos." e a linha atualiza.
- Gerente vendo a própria marcação: sem botões, `caption` "Você não pode aprovar a própria
  marcação."

### 5.3 RejectModal

ConfirmModal com `textarea` "Motivo (opcional)" e botão destrutivo "Rejeitar marcação".

---

## 6. Jornada

### 6.1 ScheduleEditor

Formulário do cargo (`/empresa/cargos/novo` e `/:id`).

1. **Nome do cargo** (`TextField`, obrigatório).
2. **Modo** (`SegmentedControl`): "Igual todos os dias" (semanal) · "Diferente por dia" (diário).
   Texto de ajuda abaixo explicando o modo.
3. **Dias úteis** (só semanal): 7 `checkbox` estilizados como botões de 48 px de altura com a
   sigla (SEG…DOM) — em linha a partir de 460 px; abaixo disso em 2 linhas (4 + 3) para cada
   botão manter ≥ 44 px de largura; marcado = `bg-primary text-on-primary` + `Check` 14 px no canto (não só cor);
   `fieldset`/`legend` "Dias úteis". Erro "Escolha pelo menos um dia útil."
4. **Períodos**: lista ordenada de linhas: número (1–n) · campo "Nome do período" (obrigatório,
   placeholder "Ex.: Entrada") · campo "Previsto" (`type="time"`, opcional) · botões 44 px
   `ArrowUp`/`ArrowDown` ("Mover Pausa para cima") e `Trash2` ("Remover Pausa"). Arrastar é
   opcional e nunca o único meio. Botão terciário "+ Adicionar período". Erros no lugar exato:
   "Dê um nome ao período.", "O horário deve ser depois de Pausa (12:00)."
5. **Carga**: "Carga diária" e "Carga semanal" (`hh:mm`), lado a lado.
6. **Vigência**: "Vale a partir de" (`type="date"`, padrão hoje).
7. **Resumo** (cartão `primary-soft`, `aria-live="polite"`): "Seg–Sex · 4 marcações · 44 h/semana".
8. Rodapé: "Salvar cargo" (primário) · "Excluir cargo" (terciário `danger`, só edição).

**Modo diário**: no lugar de "Dias úteis" aparece a lista dos 7 dias, cada um um painel recolhível
(`DayScheduleRow`): cabeçalho com switch "Dia útil" + resumo ("4 períodos · 08:00"); corpo com a
mesma lista de períodos e "Carga do dia". Ação por dia "Copiar de outro dia" (`Copy`) → menu com
os dias configurados → copia períodos e carga e anuncia "Períodos de Segunda copiados para Sábado".
≥ 1024: os dias ficam em lista vertical à esquerda (abas verticais) e o dia selecionado à direita.

Erros de envio do servidor (`erros[campo]`) mapeiam para o campo correspondente; erro sem campo
vai para um `Notice` `danger` no topo do formulário com foco movido para ele.

### 6.2 PositionCard (lista de cargos)

Nome (`title-sm`) + resumo da jornada (`body-sm text-muted`) + "5 membros" + `ChevronRight`.
Linha inteira é o link (56 px+).

---

## 7. Formulários

### 7.1 TextField / Select / Textarea

- Rótulo `label` acima (sempre visível; placeholder nunca substitui rótulo), campo 48 px,
  `surface`, borda 1 px `border`, `rounded-md`, padding 12 px 14 px, texto `body`.
- Ajuda: `caption text-muted` abaixo, ligada por `aria-describedby`.
- Erro: borda 2 px `danger`, ícone `CircleAlert` 16 px + mensagem `body-sm danger` abaixo
  (`id` ligado por `aria-describedby`), `aria-invalid`. Mensagem aparece ao sair do campo ou ao
  enviar; no envio, foco vai para o primeiro campo com erro e um `Notice` no topo lista
  "Corrija 2 campos para continuar." com links para eles.
- Senha: botão `Eye`/`EyeOff` 44 px dentro do campo ("Mostrar senha"/"Ocultar senha").
- Obrigatório: rótulo sem asterisco; opcionais marcados "(opcional)".
- Somente leitura: fundo `surface-2`, sem borda forte.
- `autocomplete` correto (`email`, `current-password`, `new-password`, `name`, `organization`).

### 7.2 Button

| Variante | Visual | Uso |
|---|---|---|
| `primary` | `bg-primary text-on-primary`, 48 px, `rounded-md`, `text-button` | ação principal da tela (1 por contexto) |
| `secondary` | `surface`, borda 1 px `border`, texto `primary` | ação alternativa |
| `tertiary` | sem fundo, texto `primary`, sublinhado no hover | ação de baixa ênfase, "Cancelar" |
| `danger` | `bg-danger` texto branco | confirmação destrutiva dentro de modal |
| `danger-ghost` | sem fundo, texto `danger` | "Excluir cargo", "Desativar" |
| `success` | `bg-success-solid` texto branco | só "Aprovar" |
| `google` | `surface`, borda `border`, logo G colorido + "Continuar com Google" | login/cadastro |
| `icon` | 44 × 44, `rounded-full`, `aria-label` obrigatório | voltar, mais ações, setas |

Tamanhos: `md` 48 px (padrão), `sm` 44 px (listas densas), `lg` 56 px (confirmar ponto). Largura
total (`w-full`) no celular para a ação principal de formulários.

### 7.3 Notice (aviso inline)

Bloco `rounded-md` padding 12 px, ícone 20 px + texto `body-sm`; variantes `info` (`primary-soft`,
`Info`), `warning` (`warning-soft`, `TriangleAlert`), `danger` (`danger-soft`, `CircleAlert`),
`offline` (`offline-soft`, `CloudOff`), `success`. `role="status"` (ou `alert` para danger após
envio).

---

## 8. Sobreposições (Radix Dialog)

### 8.1 Modal / Sheet

> **Feature 009:** formulários e fluxos (marcação manual, equipe, picker de membros, convite, troca de
> cargo, plano e pagamento) **não** usam mais `Modal`: viraram páginas com o `FormPageLayout` (§20).
> `Modal`/`Sheet` continua para confirmações simples, filtros, folhas de ações e `CompanySwitcher`.

- < 1024: **folha inferior** — largura total, `rounded-t-sheet`, alça decorativa 36 × 4 px,
  altura máx. 90 dvh com rolagem interna, rodapé de ações fixo, `padding-bottom` safe-area;
  entra com `animate-sheet-in`.
- ≥ 1024: diálogo central 480 px (640 px para ScheduleEditor/filtros com 2 colunas),
  `rounded-xl`, `shadow-lg`.
- Scrim `bg-scrim`. Foco preso; `Esc` e botão `X` (44 px, `aria-label="Fechar"`) fecham; foco
  volta ao gatilho. `Dialog.Title` sempre presente (pode ser visualmente igual ao cabeçalho).

### 8.2 ConfirmModal

Props: `title`, `description`, `confirmLabel`, `cancelLabel` ("Cancelar"), `tone`
(`primary`|`danger`), `requireText?` (digitar o nome para confirmar — só transferência),
`children?` (avisos), `onConfirm` (promise → estado carregando no botão).
Ordem dos botões: confirmar em cima/à direita, largura total no celular. Foco inicial: no botão
**Cancelar** quando `tone="danger"`; no **Confirmar** quando `primary`.

Usos: registrar ponto (`PunchConfirm`), rejeitar (com motivo), desativar membro, cancelar pedido,
revogar convite, transferir responsabilidade (`danger` + lista de consequências + campo
"Digite o nome do novo responsável para confirmar").

### 8.3 Toasts (sonner)

- Posição: `top-center` < 1024 (não cobre o botão de ponto nem a BottomNav), `bottom-right` ≥ 1024;
  `z-toast`; largura máx. 420 px.
- Visual: `surface`, `shadow-lg`, `rounded-lg`, faixa de 4 px à esquerda na cor do tipo + ícone
  (`CircleCheck` success, `CircleAlert` danger, `TriangleAlert` warning, `CloudOff` offline,
  `Info` info) + título `body-sm` 650 + descrição opcional `caption`.
- Duração: 4 s (sucesso/info), 6 s (aviso), erros ficam até fechar (botão `X` 44 px). Pausa no
  hover/foco. Região `aria-live="polite"` (erros: `assertive`).
- Textos: "Entrada registrada às 08:02", "Marcação guardada. Será enviada quando a conexão
  voltar.", "Marcação aprovada", "Link copiado".

---

## 9. Offline e PWA

### 9.1 OfflineBanner

Faixa logo abaixo da TopBar (no SideNav layout, no topo da coluna de conteúdo), `bg-banner-offline`,
texto branco `body-sm`, 44 px mín., ícone `CloudOff`: "**Sem conexão.** Você ainda pode registrar o
ponto." Aparece após 2 s offline (R-08), `role="status"`. Ao reconectar, vira por 3 s
`success-soft`/`success` "Conexão restabelecida" e some.

### 9.2 StaleDataNotice

`Notice` `offline` no topo do conteúdo de telas com cache: "Sem conexão — dados de 25/11 às 07:58."
Ações que precisam de servidor ficam desabilitadas com `caption` "Disponível com conexão" ao lado
(nunca escondidas, para não "sumir" funcionalidade).

### 9.3 OfflineQueueIndicator

- Na tela de ponto, entre o botão e a lista: pílula `offline-soft`/`offline` 44 px com
  `CloudUpload` + "**2** aguardando envio" (singular "1 aguardando envio"). `role="status"`.
  Enviando: `LoaderCircle` + "Enviando 2 marcações…". Concluído: some e toast "2 marcações
  enviadas. Ficam pendentes de aprovação."
- Na TopBar/SideNav: ponto índigo de 8 px no ícone "Ponto" + texto oculto "2 aguardando envio".
- **Marcação offline recusada**: `Notice` `danger` persistente na tela de ponto, **abaixo** do botão
  (nunca acima, para não tirá-lo da zona do polegar): `TriangleAlert`
  "Uma marcação feita sem conexão foi recusada" + detalhe "25/11 às 07:58 — horário fora do
  limite permitido." (`too_old`) ou "— horário no futuro." (`future`) + botão "Entendi"
  (dispensa e remove da fila).

### 9.4 UpdatePrompt

Cartão fixo acima da BottomNav (< 1024) / canto inferior esquerdo da coluna de conteúdo (≥ 1024),
`surface`, `shadow-lg`, `rounded-lg`: `RefreshCw` + "Nova versão disponível" + botões "Atualizar"
(primário sm) e "Depois" (terciário). `role="status"`, não rouba foco. Nunca aparece com a
`PunchConfirm` aberta.

### 9.5 InstallAppButton (+ folha iOS)

- Variante `card` (em `/conta` e `/bem-vindo`): cartão com `logo-symbol` 40 px + "Instale o Pontua"
  + "Abra direto da tela inicial, em tela cheia." + botão "Instalar app" (`Download`). Botão
  "Agora não" grava `pontua:install-dismissed`.
- Variante `nav` (SideNav): item discreto "Instalar app".
- Com `beforeinstallprompt`: chama o prompt nativo. Já instalado (`display-mode: standalone`):
  não renderiza.
- **iOS Safari**: abre folha "Instalar no iPhone": passos numerados com ícones — 1. Toque em
  **Compartilhar** (`Share` ícone iOS: quadrado com seta) na barra do Safari; 2. Escolha
  **Adicionar à Tela de Início** (`SquarePlus`); 3. Toque em **Adicionar**. Botão "Entendi".

---

## 10. Estados de conteúdo (FR-006)

### 10.1 LoadingState

Skeleton com a forma do conteúdo (linhas 16 px `surface-2` → `surface-3`), sem shimmer com
reduced-motion. `aria-busy="true"` no contêiner + texto oculto "Carregando…". Exibir após
300 ms (evita piscar). Botões em ação usam o estado "carregando" do Button.

### 10.2 EmptyState

Centralizado, padding 32 px: ícone lucide 40 px em círculo 72 px `primary-soft` → título
`title-sm` → texto `body-sm text-muted` → ação opcional (botão secundário). Exemplos:
"Nenhuma pendência neste mês." (`ClipboardCheck`), "Nenhuma marcação neste período." (`History`)
com "Incluir marcação", "Nenhum convite neste mês." com "Gerar convite".

### 10.3 ErrorState

Igual ao Empty, ícone `TriangleAlert` em círculo `danger-soft`, título "Não foi
possível carregar", texto com a `mensagem` da API ou "Verifique sua conexão e tente de novo.",
botão secundário "Tentar de novo" (`RefreshCw`). `role="alert"`.

---

## 11. Diversos

| Componente | Especificação |
|---|---|
| **Avatar** | iniciais (2 letras) `caption` 700, 40 px (lista) / 56 px (detalhe), `primary-soft`/`primary`; inativo `neutral-soft`/`neutral`. `aria-hidden` (o nome está ao lado). |
| **RoleBadge** | [`Crown` Responsável · `primary`], [`ShieldCheck` Gerente · `success`] (era "Gestor" até a feature 003), [Membro · `neutral`], [Inativo · `neutral`, `Ban`]. |
| **InvitationRow** | cargo (`title-sm`) + selo de situação [Ativo `success` / Expirado `neutral` / Revogado `danger`] + "Vale até 02/12" + "2 aceitaram" + ações `Share2` "Compartilhar", `Copy` "Copiar link", "Revogar" (danger-ghost). |
| **ShareInvite** | após gerar: cartão `primary-soft` com o link em campo somente leitura (fonte mono, quebra) + "Compartilhar" (Web Share API; oculto sem suporte) + "Copiar link" (vira "Copiado" com `Check` por 2 s, `aria-live`). |
| **MemberRow** | Avatar + nome + cargo + RoleBadge + `ChevronRight`; ≥ 1024 em tabela com colunas Nome · Cargo · Papel · Desde · Situação. |
| **SkipLink** | "Pular para o conteúdo", visível só no foco, topo-esquerda, `bg-primary` texto branco. |

---

## 12. Equipes — feature 003

Tarefa T001 da feature [`003-equipes-gerentes`](../../specs/003-equipes-gerentes/spec.md) ·
contratos [`ui-routes.md`](../../specs/003-equipes-gerentes/contracts/ui-routes.md) e
[`api.md`](../../specs/003-equipes-gerentes/contracts/api.md) · mockups
[`home.html`](./screens/home.html), [`collaborator-punches.html`](./screens/collaborator-punches.html),
[`teams.html`](./screens/teams.html), [`position-editor.html`](./screens/position-editor.html)
(variantes 4 e 5) e [`members.html`](./screens/members.html).

A direção continua **Expediente**; nada muda no sistema visual além de uma cor nova
("isento de ponto") e três tokens de componente. As regras da §0 (hover, foco, pressionado,
desabilitado, carregando, erro) valem para tudo abaixo; as tabelas só listam o que é específico.

### 12.0 Tokens novos

| Token (`tokens.css`) | Valor | Utilitário Tailwind | Uso |
|---|---|---|---|
| `--pt-exempt` | `#0E6767` | `text-exempt`, `bg-exempt` | texto/ícone de "Não registra ponto"; trilho do interruptor ligado |
| `--pt-exempt-soft` | `#E0F2F1` | `bg-exempt-soft` | fundo do selo, do `NoPunchNotice` e do aviso no editor de cargo |
| `--pt-tabs-h` | 48 px | `h-tabs` | altura da `HomeTabs` |
| `--pt-tab-indicator` | 3 px | `h-(--pt-tab-indicator)` | barra da aba ativa |
| `--pt-checkbox` | 24 px | `size-checkbox` | caixa visual do `MemberPickerModal` (o alvo é a linha de 56 px) |

Contraste (detalhe em [`REVIEW.md`](./REVIEW.md#feature-003--revisão-de-contraste-t006)):
`exempt` 6,66:1 em `surface`, 5,23:1 no pior caso (`surface-3`), 5,75:1 em `exempt-soft`.
Por que uma cor nova: "não registra ponto" é uma condição permanente do cargo, não um resultado
(verde), uma espera (âmbar), uma falta de conexão (índigo) nem uma folga (cinza). Com cinza,
diretores pareceriam "inativos"; com verde, pareceriam "aprovados".

### 12.1 HomePage (`/`) — composição

| `hasClock` (`recordsPunchesToday`) | `hasTeamsView` (`isOwner ∨ managedTeams.length`) | Renderiza |
|---|---|---|
| sim | não | `ClockPanel` sozinho (tela de ponto atual, sem abas) — nada muda para o membro comum |
| sim | sim | `HomeTabs` + dois `tabpanel`: "Meu ponto" (`ClockPanel`) e "Equipes" (`TeamsView`) |
| não | sim | `TeamsView` sozinho, sem abas; `h1` visualmente oculto "Início" |
| não | não | `NoPunchNotice` |

- **Primeiro destino da navegação**: rótulo "Ponto" (`Clock`) quando `hasClock && !hasTeamsView`;
  nos outros três casos "Início" (`House`). Rota continua `/`. O `aria-label` muda junto.
- **"Equipes" na navegação** (`/empresa/equipes`, `Users`): só no `SideNav` (≥ 1024), entre
  "Aprovações" e "Empresa". A `BottomNav` continua com no máximo 4 destinos; no celular o
  acesso é pela aba "Equipes" da tela principal ("Gerenciar equipe") e pelo hub `/empresa`
  (novo item "Equipes", `Users`, logo abaixo de "Membros").
- **Carregando `myAccess`**: skeleton neutro (barra de 48 px + cartão de 200 px), nunca o
  relógio "por engano" — evita mostrar ponto a quem não registra.
- `?acao=registrar` sem `hasClock`: ignorado em silêncio (sem toast).

### 12.2 HomeTabs

Props: `value: "ponto" | "equipes"`, `onChange(value)`, `teamsPending?: number` (soma de
`pendingPunches` do `overview`; some quando 0 ou desconhecido).

| Parte | Especificação |
|---|---|
| Contêiner | `div role="tablist" aria-label="Tela principal"`; < 1024: largura total, sangrando até as bordas (anula o padding do `main`), `bg-surface`, borda inferior `separator`, **grudado** abaixo da TopBar (`sticky top-topbar z-sticky`); ≥ 1024: alinhado à esquerda, sem fundo, não grudado |
| Aba | `button role="tab"`, `id="aba-ponto"`/`"aba-equipes"`, `aria-controls` → painel; `h-tabs` (48 px); < 1024 `flex-1`; ≥ 1024 `min-w-[168px]` com `rounded-t-md`; ícone 20 px (`Clock` "Meu ponto", `Users` "Equipes") + rótulo `text-button` |
| Ativa | `aria-selected="true"`, `tabIndex=0`, texto/ícone `primary` peso 750 + barra inferior 3 px `primary` (inset 12 px dos lados, `rounded-t`) — duas pistas além da cor: barra e peso |
| Inativa | `aria-selected="false"`, `tabIndex=-1`, `text-muted` 650 |
| Hover / pressionado | `surface-2` / `surface-3` (só o fundo; a barra não muda) |
| Foco | anel `focus` 3 px **interno** (`outline-offset: -5px`) para não ser cortado pelo contêiner grudado |
| Desabilitado | não existe — as abas nunca são desabilitadas (offline, cada painel mostra seu próprio aviso) |
| Contador | `PendingCounter` (§1.1) à direita do rótulo "Equipes"; número `aria-hidden` + texto oculto ", 5 pendências" dentro da aba (nome acessível: "Equipes, 5 pendências") |

Painéis: `div role="tabpanel" id="painel-ponto" aria-labelledby="aba-ponto" tabIndex=0`. **Os dois
ficam montados**; o inativo recebe `hidden` (estado de filtros, busca e equipe aberta preservado —
US6-5).

Teclado (ativação automática — trocar de painel é instantâneo e não faz requisição nova):
`←`/`→` vão para a aba anterior/próxima (circular) e já a selecionam; `Home`/`End` primeira/última;
`Tab` sai da tablist direto para o painel. URL: `?aba=ponto|equipes` com `replace` (não empilha
histórico); padrão "ponto" (FR-020). Trocar de aba não move a rolagem do painel que volta.

### 12.3 TeamsView

Decide entre lista de equipes e resumo direto. Props: nenhuma (lê `useRole` e a URL
`?equipe=:teamId|sem-equipe` e `?busca=`).

| Situação | Conteúdo |
|---|---|
| Gerente de 1 equipe (não responsável) | direto o **resumo** da equipe: cabeçalho com nome da equipe (`h2 title`), subtítulo de uma linha "12 colaboradores · 5 pendências" (ver **Subtítulo do resumo** abaixo), link secundário "Gerenciar equipe" (`Settings2`) → `/empresa/equipes/:id`; depois `SearchField` e lista de `CollaboratorRow` |
| Gerente de ≥ 2 equipes, ou responsável | `h2` "Equipes" + subtítulo "Hoje, ter 25 nov"; grade de `TeamCard` (1 coluna < 1024; `auto-fill minmax(300px,1fr)` ≥ 1024); responsável vê o cartão "Sem equipe" por último (só se a API o devolver) |
| Equipe aberta a partir da lista | botão "Voltar" (`ChevronLeft` + "Equipes") acima do cabeçalho do resumo; o foco vai para o `h2` da equipe; voltar devolve o foco ao cartão de origem |
| Aviso de migração (responsável, `teamsMigrationNotice`) | `TeamsMigrationNotice` (§12.9) no topo, acima de tudo |

**Subtítulo do resumo** (abaixo do `h2` da equipe, de "Colaboradores" e de "Sem equipe") —
**uma linha só, nunca quebra**, mesmo com 3 dígitos em 320 px:

- Conteúdo visual: só **pessoas · pendências** — "12 colaboradores · 5 pendências" (no grupo
  "Sem equipe": "12 membros · 5 pendências"). Chaves: `equipes:collaborators` (ou
  `equipes:card.members` em "Sem equipe") + `equipes:card.pending` (`pendências` = soma de
  `pendingDays` dos colaboradores listados, mesmo número dos selos das linhas). Nenhum texto i18n
  novo nem alterado.
- **"Sem marcação hoje" sai do subtítulo visual**: o número já aparece logo abaixo no filtro
  "Situação" (parte "Sem marcação N"), e era ele que fazia a linha quebrar. Pendências ficam porque
  o filtro conta **pessoas** com pendência, não a soma de dias.
- Medidas (Plus Jakarta Sans 14 px/500 ≈ 7,5 px por caractere): pior caso "120 colaboradores ·
  999 pendências" (34 caracteres) ≈ 255 px — cabe em 343 px (375) e em 288 px (320). Com "sem
  marcação" seriam ~400 px (quebrava). Tamanho mantido em `text-body-sm` (não reduzir).
- Classes: coluna do título `flex min-w-0 flex-1 flex-col gap-0.5`; `p` `text-body-sm text-muted
  truncate` (= `overflow-hidden whitespace-nowrap text-ellipsis`) + `tabular-nums` — o `truncate` é
  só a rede de segurança (zoom de texto 200 %, idioma mais longo); nunca quebra em 2 linhas. O link
  "Gerenciar equipe"/"Criar equipes" continua ao lado e desce para a linha de baixo pelo
  `flex-wrap` do cabeçalho quando não couber (não aperta o subtítulo).
- Leitor de tela: o `p` tem dois filhos — `span aria-hidden="true"` com o texto curto e
  `span.sr-only` com o texto **completo** "12 colaboradores · 2 sem marcação hoje · 5 pendências"
  (chaves existentes `equipes:collaborators`/`card.members` + `equipes:card.missingToday` +
  `equipes:card.pending`, unidas por " · "). Assim nada se perde mesmo se o `truncate` cortar.
- Antes de carregar (`!ready`) o subtítulo não aparece (como hoje); com 0 colaboradores mostra
  "0 colaboradores · 0 pendências".

**SearchField** (busca por nome): rótulo **visível** "Buscar colaborador" acima do campo
(`TextField` §7.1), `input type="search"` com placeholder "Nome", ícone `Search` 20 px à
esquerda (padding 44 px), botão `X` 44 px "Limpar busca" à direita quando houver texto. Filtra no
cliente (lista já carregada), sem acento e sem caixa ("joao" acha "João"); `?busca=` na URL.
Resultado num parágrafo `aria-live="polite"` ("4 colaboradores encontrados com “ca”"; visível
quando há busca, oculto sem busca). Sem resultado: `EmptyState` compacto "Ninguém encontrado com
“xyz”." + "Limpar busca".

**Filtro rápido** (recomendado para SC-001, também no cliente): rótulo visível "Situação"
(`text-label`, `id` ligado por `aria-labelledby`) + **`SegmentedControl` com contagem** (§4.3,
variante `count`) — **uma linha só, 3 partes iguais, sem quebra e sem rolagem horizontal**, em
qualquer largura ≥ 320 px. Substitui os chips (que quebravam em 2 linhas, ~96 px, a 375 px).

```
┌ trilho bg-surface-2 rounded-control p-1 (52 px de altura, largura total) ──────────┐
│ ┌──── 12 ────┐    2           3                                                   │
│ │   Todos    │ Sem marcação  Com pendência                                        │
│ └────────────┘                                                                    │
└────────────────────────────────────────────────────────────────────────────────────┘
  selecionado = "pastilha" branca elevada         não selecionado = sem fundo, texto muted
```

- Trilho: `grid grid-cols-3 gap-1 rounded-control bg-surface-2 p-1` (largura total da coluna).
  A 375 px: 343 − 8 (p-1) − 8 (2 × gap) = **109 px por parte**.
- Parte (`label` com `input type="radio"` nativo invisível por cima, como no §4.3): `relative flex
  min-h-touch min-w-0 cursor-pointer flex-col items-center justify-center rounded-[9px] px-1 py-1
  text-center` — alvo de toque = parte inteira (≥ 109 × 44 px).
- Conteúdo empilhado em 2 linhas **dentro** da parte (o grupo continua numa linha):
  contagem em cima `text-body font-bold leading-5 tabular-nums` (até "120" ≈ 30 px) e rótulo
  embaixo `text-caption font-semibold leading-4 whitespace-nowrap truncate` ("Com pendência" ≈ 84 px
  a 12 px; cabe nos 101 px úteis). Rótulos completos: "Todos" · "Sem marcação" · "Com pendência"
  (sem encurtar). Opção com 0 continua visível com "0".
- Não selecionada: sem fundo, `text-muted` (#44586c sobre #eaf0f5 ≈ 6,3:1), `hover:bg-surface/60`.
- Selecionada: `bg-surface shadow-sm ring-1 ring-border` + contagem e rótulo `text-text`
  `font-bold` (rótulo 700 × 600). **Sem ícone `Check`**: a seleção é indicada por forma (pastilha
  elevada com borda e sombra) + peso, não só por cor.
- Foco: `has-[:focus-visible]:outline-2 has-[:focus-visible]:outline-offset-2
  has-[:focus-visible]:outline-focus` (anel visível na parte inteira).
- A11y: rádios nativos dão `role="radio"`, "1 de 3" e setas/Home/End; nome acessível pelo
  `aria-label` do `input` = chave existente `equipes:view.chips.*` ("Sem marcação (2)"); os dois
  `span` visuais ficam `aria-hidden`. Trocar a opção não move o foco nem a rolagem.
- `?situacao=` na URL (com `replace`). Sem animação (troca instantânea; nada a respeitar em
  `prefers-reduced-motion`).
- Altura total do filtro: rótulo 20 + 6 + trilho 52 = **~78 px** (antes ~122 px com rótulo).
- Mesma versão em todas as larguras: < 1024 busca e filtro empilhados; ≥ 1024 lado a lado (50/50),
  o trilho ocupa a coluna inteira.

Ordem da lista: por nome (API). O próprio gerente aparece com "(você)".

| Estado | Visual |
|---|---|
| Carregando | 3 cartões skeleton (lista) ou 6 linhas skeleton (resumo); `aria-busy` + "Carregando equipes…" oculto; aparece após 300 ms |
| Vazio — responsável sem equipes | `EmptyState` `Users` "Nenhuma equipe ainda" · "Crie equipes e escolha gerentes para dividir as aprovações." · botão secundário "Criar equipe" → `/empresa/equipes`. O cartão "Sem equipe" continua aparecendo abaixo se houver membros |
| Vazio — equipe sem colaboradores | `EmptyState` `UserPlus` "Esta equipe ainda não tem colaboradores." · "Incluir colaboradores" (abre `MemberPickerModal`) |
| Erro | `ErrorState` (§10.3) dentro do painel; a outra aba continua funcionando |
| Sem conexão | `StaleDataNotice` "Sem conexão — dados de 25/11 às 07:58." no topo; contadores e situações mostram o cache; "Gerenciar equipe" e o picker ficam desabilitados com "Disponível com conexão" |

### 12.4 TeamCard

Props: `team: TeamOverview` (`teamId | null`, `name`, `collaborators`, `missingToday`,
`pendingPunches`), `href`.

- O cartão inteiro é **um link** (`a`), `rounded-card`, `bg-surface`, borda `separator`,
  `shadow-sm`, padding 14/16 px, altura natural ≥ 96 px (alvo muito acima de 44 px).
- Linha 1: nome (`title-sm` 700, quebra em até 2 linhas, nunca corta) + `ChevronRight` 20 px
  `text-muted` à direita.
- Linha 2 (métricas, quebram em linha): `Users` "12 colaboradores" (`body-sm` 600
  `text-muted`) · quando `missingToday > 0`: selo [`CalendarX` 2 sem marcação · `danger`] ·
  quando `pendingPunches > 0`: selo [`Hourglass` 5 pendências · `warning`]. Contador **zero não
  vira selo**: aparece como texto `text-muted` "0 sem marcação" / "0 pendências" (o gerente lê
  "nada a fazer" sem ruído de cor).
- Singular/plural: "1 colaborador", "1 pendência", "1 sem marcação".
- Nome acessível (`aria-label` no link): "Loja Centro: 12 colaboradores, 2 sem marcação hoje,
  5 pendências". Os textos visuais ficam `aria-hidden` para não duplicar.

| Estado | Visual |
|---|---|
| Padrão | como acima |
| Hover | `shadow-md` |
| Foco | anel `focus` 3 px + recuo 2 px em volta do cartão |
| Pressionado | `bg-surface-3` |
| Carregando | skeleton: barra 60 % (nome) + 3 pílulas 24 px |
| Variante "Sem equipe" (`teamId: null`) | borda **tracejada** 1 px `border`, sem sombra; ícone `CircleDashed` antes do nome "Sem equipe"; legenda `caption text-muted` "Membros ativos que não estão em nenhuma equipe"; sem o contador de pendências se a API não o devolver; link `?equipe=sem-equipe`. Sempre o último da grade |

### 12.5 CollaboratorRow

Props: `item: CollaboratorStatus`, `href` (`/equipes/:teamId/colaboradores/:memberId`),
`isSelf: boolean`.

Linha-link de ≥ 64 px dentro de um cartão-lista (`ul.card`, separador entre itens):

```
< 1024   [Avatar 40] Nome (você)                         [›]
                     Cargo · Gerente
                     [TimerOff Sem ponto] [CalendarClock 5 pendências]   ← 1 linha, nunca quebra
≥ 1024   [Avatar] Nome / Cargo · Gerente | Situação de hoje | Pendências | ›
         (cabeçalho visual "Colaborador · Situação de hoje · Pendências" aria-hidden)
```

- Nome `body` 650; cargo `caption text-muted`; "Gerente" (quando `isManager`) vem depois do
  cargo como texto `caption` com `ShieldCheck` 14 px `success` — não é um terceiro selo.
- Situação: `DaySituationBadge` (§12.6). Pendências: selo [`Hourglass` N pendência(s) ·
  `warning`] para `pendingPunches > 0` e selo [`CalendarClock` N dias com pendência · `danger`]
  para `pendingDays > 0`; com os dois em 0, ≥ 1024 mostra "—" `text-subtle` com texto oculto
  "sem pendências"; < 1024 não mostra nada.
- `punchesToday` vai na legenda em `working`/`complete`: "Atendente · 2 marcações hoje".
- Nome acessível: "Bia Souza, Atendente, Em jornada, 1 pendência" (`aria-label` no link).
  Continua **completo** em todas as larguras, com os textos longos atuais ("Não registra ponto",
  "5 dias com pendência", "3 pendências"), mesmo quando a linha mostra rótulos curtos.

#### Linha de selos < 1024: nunca quebra (revisão)

Coluna de texto ≈ 229 px no celular de 375 px (cartão com margem de 16 px, `pl-4`, avatar 40,
`gap-3`, chevron 20, `pr-3`). Fonte do selo: `caption` 13 px 650 (Plus Jakarta Sans), que é o
mínimo e não diminui.

1. **No máximo 2 selos visíveis**: situação + **um** selo de pendência.
   - `pendingDays > 0` → selo de dias (`CalendarClock` · `danger`). Ele já inclui os dias
     aguardando aprovação (`DayIssues.Classify`), então o selo de marcações (`Hourglass`) **não
     aparece** < 1024 nesse caso (continua no `aria-label` e na coluna ≥ 1024). Não há "+1".
   - `pendingDays = 0` e `pendingPunches > 0` → selo de marcações (`Hourglass` · `warning`).
2. **Rótulos curtos só < 1024** (ícone de forma própria + cor + texto: nunca só cor):

   | Selo | Rótulo curto (< 1024) | Rótulo longo (≥ 1024 e `aria-label`) |
   |---|---|---|
   | `working` | Em jornada | Em jornada |
   | `missing` | Não marcou | Sem marcação |
   | `complete` | Completo | Completo |
   | `dayOff` | Folga | Folga |
   | `noPunch` | Sem ponto | Não registra ponto |
   | dias com pendência | 5 pendências / 1 pendência | 5 dias com pendência |
   | marcações aguardando | 3 a aprovar (acima de 99: "99+ a aprovar") | 3 pendências |

   `pendingDays` cabe em 2 dígitos (janela de 30 dias); só `pendingPunches` pode ter 3, por isso
   o teto "99+".
3. **Selo compacto < 1024**: `h-6 rounded-sm px-1.5 gap-1`, ícone 14 px traço 2,25,
   `whitespace-nowrap`. ≥ 1024 volta a `px-2` e ao rótulo longo.
4. **Ordem e quem cede**: situação primeiro, pendência depois. Linha de selos
   `flex flex-nowrap items-center gap-1.5 min-w-0 overflow-hidden`. Selo de pendência
   `shrink-0` (nunca corta: é o dado de ação). Selo de situação `min-w-0` com o texto em
   `truncate` só como rede de segurança (fonte de sistema mais larga, zoom de texto): o ícone fica
   inteiro e o texto completo está no `aria-label`.
5. **Pior caso medido** (estimativa 13 px 650): "Não marcou" ≈ 100 px + 6 + "30 pendências"
   ≈ 115 px = **≈ 221 px ≤ 229**. "Não registra ponto" + "5 dias com pendência" (≈ 302 px) é o caso
   que quebrava; agora "Sem ponto" ≈ 93 + 6 + "5 pendências" ≈ 107 = ≈ 206 px.
6. **≥ 1024 (grade) fica como está**: coluna "Situação de hoje" com o rótulo longo e coluna
   "Pendências" em `flex-col` com os dois selos longos (`Hourglass` e `CalendarClock`) quando
   existirem.

`DaySituationBadge` ganha a prop `compact?: boolean` (padrão `false`): com `compact`, < 1024 usa
`px-1.5`, `min-w-0` e o rótulo curto (`truncate`); ≥ 1024 mostra o rótulo longo com `px-2`. Só a
`CollaboratorRow` usa `compact`; os demais usos (§12.6) não mudam.

Chaves i18n novas (as atuais ficam para o `aria-label` e o ≥ 1024):

| Chave | pt-BR |
|---|---|
| `equipes:situationShort.working` | Em jornada |
| `equipes:situationShort.missing` | Não marcou |
| `equipes:situationShort.complete` | Completo |
| `equipes:situationShort.dayOff` | Folga |
| `equipes:situationShort.noPunch` | Sem ponto |
| `equipes:row.pendingDaysShort_zero` | {{count}} pendências |
| `equipes:row.pendingDaysShort_one` | {{count}} pendência |
| `equipes:row.pendingDaysShort_other` | {{count}} pendências |
| `equipes:row.awaitingShort_zero` | {{value}} a aprovar |
| `equipes:row.awaitingShort_one` | {{value}} a aprovar |
| `equipes:row.awaitingShort_other` | {{value}} a aprovar |

`awaitingShort` recebe `count` (plural) e `value` (`count > 99 ? "99+" : String(count)`).
- Estados: hover `surface-2`; pressionado `surface-3`; foco anel em volta da linha (recuo
  −3 px para não ser cortado pelo cartão); carregando = skeleton de linha; colaborador
  `noPunch` usa o mesmo layout (nunca cinza "desabilitado": a linha continua clicável — US5-5).

### 12.6 DaySituationBadge

Selo de 24 px igual ao `PunchBadge` (§3.1): `rounded-sm`, padding 0 8 px, ícone 14 px traço
2,25 + `caption` 650. Prop `situation: "working" | "missing" | "complete" | "dayOff" | "noPunch"`.

| `situation` | Rótulo | Ícone lucide | Cores (texto/ícone · fundo) | Contraste |
|---|---|---|---|---|
| `working` | Em jornada | `Timer` | `primary` · `primary-soft` | 6,67:1 |
| `missing` | Sem marcação | `CalendarX` | `danger` · `danger-soft` | 5,75:1 |
| `complete` | Completo | `CircleCheck` | `success` · `success-soft` | 5,44:1 |
| `dayOff` | Folga | `CalendarOff` | `neutral` · `neutral-soft` | 6,25:1 |
| `noPunch` | Não registra ponto | `TimerOff` | `exempt` · `exempt-soft` | 5,75:1 |

- Texto **sempre** visível (nunca só ícone, nem em ≥ 1024). Ícone `aria-hidden`.
- Cada ícone tem forma própria (relógio, calendário riscado, círculo com check, calendário
  cortado, relógio cortado): mesmo em escala de cinza os cinco são distinguíveis.
- `title` não é usado; se for preciso explicar, o texto vai na legenda da linha.
- `missing` só existe em dia útil com marcação esperada; `noPunch` nunca vira `missing` (SC-004).
- Também usado no cabeçalho de `CollaboratorPunchesPage` (situação de hoje) e, com `noPunch`, no
  `DayCard` (§12.12) e na lista de cargos ("Não registra ponto" ao lado do nome do cargo).

### 12.7 MemberPickerModal

`Modal` (§8.1; folha inferior < 1024, diálogo 480 px ≥ 1024) para incluir membros existentes na
equipe. Props: `teamId`, `teamName`, `mode: "multiple" | "single"` (padrão `multiple`),
`source: "candidates" | "activeMembers"`, `excludeIds?`, `onConfirm(memberIds)`.

- `multiple` + `candidates` = **"Incluir colaboradores"** (`GET teams/{id}/candidates?search=`).
- `single` + `activeMembers` = **"Designar gerente"** (só responsável; fonte
  `GET members?status=active` menos os gerentes atuais; botão "Designar gerente"). Em `single` as
  linhas são `radio` (círculo 24 px com ponto interno), não caixas.

Estrutura:

1. Título "Incluir colaboradores" + subtítulo `body-sm text-muted` "Equipe Loja Centro".
2. `SearchField` "Buscar por nome" com foco inicial; busca no servidor com *debounce* de 300 ms
   a partir de 0 caracteres (lista inicial = primeiros 50 por nome).
3. Selecionados (só `multiple`, quando ≥ 1): fila de chips `primary-soft` "Caio Reis ×" (botão
   `X` 44 px, `aria-label="Tirar Caio Reis da seleção"`), para revisar sem rolar.
4. Lista `fieldset` (`legend` oculta "Membros encontrados") de linhas `label` de 56 px:
   caixa 24 px (borda 2 px `border`; marcada = `bg-primary` + `Check` branco — forma além da cor)
   + `Avatar` 40 + nome (`body` 650) + legenda `caption text-muted` "Atendente · também em Loja
   Norte" (de `MemberPick.teams`; sem equipe: "Atendente · sem equipe"). Linha marcada: fundo
   `primary-soft`. A linha inteira é o alvo; o `input` nativo continua no DOM (teclado: `Tab`
   percorre, `Espaço` marca).
5. Aviso `caption`: "Mostrando os 50 primeiros. Refine a busca." quando vier 50.
6. Rodapé: primário **"Incluir 3 pessoas"** (singular "Incluir 1 pessoa"; com 0: desabilitado
   "Incluir" + `caption` "Selecione ao menos uma pessoa." ligado por `aria-describedby`) +
   terciário "Cancelar". Contagem em `aria-live="polite"`: "3 selecionadas".

| Estado | Visual |
|---|---|
| Carregando busca | 4 linhas skeleton; `aria-busy` na lista; o campo continua editável |
| Vazio (busca) | `EmptyState` compacto `Search` "Ninguém encontrado com “ped”." + "Limpar busca" |
| Vazio (todos já na equipe) | `EmptyState` `UserPlus` "Todos os membros ativos já estão nesta equipe." + link "Gerar convite" (fecha e rola até Convites) |
| Erro | `ErrorState` compacto dentro da lista ("Tentar de novo"); seleção preservada |
| Enviando | botão "Incluindo…" com `LoaderCircle`, `aria-busy`; lista e busca `inert` |
| Sucesso | fecha; toast "3 pessoas incluídas na Loja Centro"; foco volta ao botão "Incluir colaboradores" |
| Erro 422 (alguém foi desativado nesse meio-tempo) | `Notice` `danger` no topo do modal: "Caio Reis não está mais ativo e não foi incluído." — os demais são incluídos; a linha some |
| Sem conexão | o gatilho já fica desabilitado ("Disponível com conexão"); se cair com o modal aberto, `Notice` `offline` e botão desabilitado |

Ao incluir quem já está em outra equipe **não há confirmação extra** (US3-2 é o comportamento
esperado): a legenda "também em …" já informa.

### 12.8 NoPunchNotice

Tela principal de quem não registra ponto e não gerencia (FR-026). Cartão centralizado
(`max-w-form`), padding 32 px:

- círculo 72 px `exempt-soft` com `TimerOff` 40 px `exempt` (decorativo);
- `h1` `title-lg` "Seu cargo não registra ponto";
- `body text-muted`: "Você está na Padaria Sol no cargo **Diretoria**, que não registra ponto.
  Não é preciso marcar entrada nem saída." — variáveis: empresa, cargo;
- atalhos (botões secundários 48 px, largura total < 1024, lado a lado ≥ 1024): "Ver histórico"
  (`History`, `/historico` — mostra marcações de antes da mudança de cargo) e "Empresa"
  (`Building2`, `/empresa`);
- `caption text-muted`: "Se isso não estiver certo, fale com o responsável pela empresa."

Sem estados de erro próprios (depende só de `myAccess`); carregando = skeleton do §12.1.

### 12.9 TeamsMigrationNotice (aviso de migração dispensável)

Só para o responsável com `myAccess.teamsMigrationNotice = true` (FR-027). Aparece no topo da
`TeamsView` e no topo de `/empresa/equipes`.

- `Notice` variante `warning` (`warning-soft`, `TriangleAlert` `warning`), `role="region"` com
  `aria-labelledby` no título (não `alert`: é persistente e não deve ser anunciado a cada visita).
- Título `body-sm` 700: "Os gestores por cargo foram substituídos por equipes."
- Texto: "As designações de gestor deixaram de valer e ninguém além de você aprova marcações
  agora. Crie equipes e escolha os gerentes de cada uma para voltar a dividir as aprovações."
- Ações (44 px): primário `sm` "Criar equipes" (`Users`, → `/empresa/equipes`; na própria
  `/empresa/equipes` vira "Criar equipe" e abre o modal) + terciário "Dispensar aviso".
- "Dispensar aviso": `POST …/teams-migration-notice/dismiss`; carregando "Dispensando…";
  sucesso: o aviso some, foco vai para o `h2` seguinte, toast "Aviso dispensado"; erro: toast
  `danger` e o aviso fica. Offline: "Dispensar aviso" desabilitado + "Disponível com conexão".
- Não tem `X` de fechar sem efeito: dispensar é definitivo e precisa ser explícito.

### 12.10 Interruptor "Não registra ponto" (`RecordsPunchesSwitch`, no ScheduleEditor)

Primeiro bloco do formulário de cargo, logo abaixo de "Nome do cargo" (§6.1 passa a ter este
item 1b). Props: `checked`, `onChange`, `membersCount`, `isNew`.

- Linha-rótulo inteira clicável (≥ 56 px): título `title-sm` "Não registra ponto" + descrição
  `body-sm text-muted` "Para cargos como diretoria e sócios. Quem tem este cargo não marca
  ponto, não aparece como “sem marcação” e não tem saldo de horas." + `switch` à direita
  (trilho 44 × 28, alvo 44 × 44; desligado `bg-border`, ligado **`bg-exempt`** com o botão à
  direita). `button role="switch" aria-checked aria-describedby` → descrição.
- **Ligado**: as seções Modo, Dias úteis, Períodos e Carga **saem do DOM** (não só ficam
  desabilitadas — FR-001); no lugar entra o resumo `exempt-soft` com `TimerOff`: "Não registra
  ponto · a partir de 02/12/2026" (`aria-live="polite"`).
- **Vigência** ("Vale a partir de", `type="date"`, padrão hoje, ajuda "Os dias anteriores
  continuam como estão.") aparece sempre que o interruptor estiver ligado e, na edição, sempre
  que o valor for diferente do salvo (FR-004).
- **Edição com membros** (`membersCount > 0`) e mudança de estado: `Notice` `warning` acima do
  rodapé — ligar: "Os 5 membros deste cargo deixam de registrar ponto a partir de 02/12/2026.
  Marcações pendentes de antes dessa data continuam aprováveis."; desligar: "A partir de
  02/12/2026, os 5 membros voltam a registrar ponto com a jornada abaixo." (a jornada volta a
  ser obrigatória e os campos reaparecem com os últimos valores salvos ou vazios).
- Estados: foco no `switch` (anel 3 px em volta do trilho); desabilitado offline
  (`aria-disabled` + "Disponível com conexão"); carregando = botão "Salvando…" no rodapé;
  erro do servidor no `Notice` `danger` do topo (§6.1).
- Na lista de cargos (`PositionCard`) e na troca de cargo: selo [`TimerOff` Não registra
  ponto · `exempt`] no lugar do resumo da jornada.

### 12.11 Gestão de equipes (`/empresa/equipes`, `/empresa/equipes/:teamId`)

**TeamsPage (lista)** — `PageHeader` "Equipes" + primário `sm` "Nova equipe" (`Plus`, só 👑).
Cada `TeamRow` (linha-link 64 px): nome `title-sm` + legenda "12 colaboradores · Gerentes: João
Lima, Carla Mendes" (sem gerente: selo [`TriangleAlert` Sem gerente · `warning`]) + menu
`Ellipsis` (44 px, `aria-label="Ações da equipe Loja Centro"`, só 👑) com "Renomear"
(`Pencil`) e "Excluir equipe" (`Trash2`, `danger`). Gerente vê só as suas, sem menu.
Vazio: `EmptyState` `Users` "Nenhuma equipe ainda" + "Nova equipe".

**TeamFormModal** ("Nova equipe" / "Renomear equipe") — campo "Nome da equipe" (obrigatório,
até 80 caracteres, contador); erros "Dê um nome à equipe." e 409 "Já existe uma equipe com este
nome." no campo; primário "Criar equipe" / "Salvar nome".

**DeleteTeamConfirm** — `ConfirmModal tone="danger"`: título "Excluir a equipe Loja Centro?";
lista de consequências: "Os 12 colaboradores saem desta equipe, mas continuam na empresa e nas
outras equipes.", "Os 2 gerentes perdem os poderes sobre ela.", "Os 3 convites ativos da equipe
são revogados."; botão "Excluir equipe"; foco inicial em "Cancelar".

**TeamDetailPage** — `PageHeader` com "Voltar · Equipes", `h1` nome + subtítulo "12
colaboradores · 2 gerentes". Três seções em cartões (< 1024 empilhadas; ≥ 1024 colaboradores à
esquerda, gerentes + convites numa coluna de 360 px à direita):

1. **Colaboradores** — cabeçalho com secundário `sm` "Incluir colaboradores" (`UserPlus`, abre
   `MemberPickerModal`) e `SearchField` quando > 10. `TeamMemberRow` (64 px): Avatar + nome +
   legenda "Atendente · também em Loja Norte" + "Gerente" (`ShieldCheck`) se for gerente.
   Ações: ≥ 1024 botões terciários `sm` visíveis "Trocar cargo" (`Briefcase`) e "Remover"
   (`UserMinus`, `danger-ghost`); < 1024 um botão `Ellipsis` que abre folha "Ações de Bia Souza"
   (`menu-list`, linhas de 56 px). **Ação não permitida** (FR-014: o próprio gerente, o
   responsável, outro gerente da mesma equipe) fica **visível e desabilitada** com o motivo na
   própria linha: "Você não pode trocar o cargo de outro gerente desta equipe." / "…o seu
   próprio cargo." / "…do responsável pela empresa.". Remover da equipe é permitido para
   qualquer colaborador (inclusive gerente, que continua gerente).
2. **Gerentes** — lista de linhas com `ShieldCheck` + nome + "Designado por Ana Silva em
   02/12/2026"; 👑: secundário `sm` "Designar gerente" (`ShieldPlus`, picker `single`) e por
   linha "Remover gerência" (`ShieldMinus`, `danger-ghost`, confirmação "João perde
   imediatamente os poderes sobre a Loja Centro."). Gerente vê a lista sem ações + `caption`
   "Só o responsável designa gerentes." Sem gerentes: `Notice` `warning` "Esta equipe está sem
   gerente. Só você administra até designar alguém."
3. **Convites da equipe** — reaproveita `InvitationRow` (§11) filtrado por `teamId`; primário
   `sm` "Gerar convite" abre o formulário de convite com a equipe **fixa** (campo somente leitura
   "Equipe: Loja Centro" + `Select` de cargo + validade) e depois `ShareInvite`. Vazio: "Nenhum
   convite ativo para esta equipe."

Remover colaborador: `ConfirmModal danger` "Remover Bia Souza da Loja Centro?" + "Ela continua
na empresa e na equipe Loja Norte." (ou "…e fica sem equipe.") + "Remover da equipe". Toast
"Bia Souza saiu da Loja Centro".

### 12.12 CollaboratorPunchesPage (`/equipes/:teamId/colaboradores/:memberId`)

- Cabeçalho: "Voltar" (`ChevronLeft` + nome da equipe, ou "Sem equipe") → `Avatar` 56 + `h1`
  nome + legenda "Padeiro · Produção" + `DaySituationBadge` de hoje.
- Filtros: `PeriodFilter` (§4.1; padrão mês corrente) + `SegmentedControl`
  `role="radiogroup" aria-label="Situação"` **"Todas · Pendentes · Manuais"** (`?filtro=`),
  logo abaixo, como em Aprovações. O `AdvancedFilterModal` ganha no topo um `SegmentedControl`
  "Um dia · Intervalo": "Um dia" mostra só "Data" (vira `from = to`); "Intervalo" mostra as duas
  datas (§4.2). O rótulo do `PeriodFilter` mostra "seg, 24 nov" (um dia) ou "01/11 – 15/11/2026".
- Totais: `HoursSummary` (§3.4) + linha `caption` "2 marcações pendentes no período ·
  pendentes não entram no total." < 1024 no topo; ≥ 1024 coluna direita grudada (340 px).
- Dias: `DayCard` (§3.3) com as marcações. Marcação **pendente de outra pessoa**: a linha ganha
  fundo `warning-soft`, justificativa em bloco e as ações **Aprovar** (`success-solid`) /
  **Rejeitar** (`btn-reject`) do §5.2, 44 px, 50/50 < 1024, à direita ≥ 1024, `aria-label`
  "Aprovar Saída 18:00 de Rafael Pereira". Rejeitar abre `RejectModal` (§5.3). Após decidir:
  atualização otimista, toast e recarga do dia (lição N-02); 409 → toast de aviso "Esta
  marcação já foi analisada por Carla." (US3-7a).
- Gerente vendo **a si mesmo** (é colaborador da equipe): sem botões; `caption` "Você não pode
  aprovar a própria marcação. Outro gerente da equipe ou o responsável aprova."
- **Variante `DayCard` "Não registra ponto"** (dias com `recordsPunches = false`): como "Folga"
  (recolhido, cabeçalho `text-muted`, sem saldo), com selo [`TimerOff` Não registra ponto ·
  `exempt`]; dias consecutivos agrupados ("01–05 dez"). Sem "Incluir marcação".
- Colaborador hoje sem ponto: `Notice` com fundo `exempt-soft` + `TimerOff` no topo: "Rafael não
  registra ponto desde 01/12/2026 (cargo Diretoria). As marcações de antes disso continuam
  abaixo." — `HoursSummary` mostra previsto 00:00 nos dias sem ponto.
- Vazio por filtro: `EmptyState` `ClipboardCheck` "Nenhuma marcação pendente neste período." +
  secundário "Ver todas" (volta `filtro=todas`); manuais: "Nenhuma marcação manual neste período.".
- Carregando/erro/offline: como Histórico (§10, §9.2); aprovar/rejeitar desabilitados offline
  com "Disponível com conexão".

### 12.13 Ajustes em componentes existentes

| Componente | Mudança |
|---|---|
| `RoleBadge` (§11) | "Gestor" vira [`ShieldCheck` **Gerente** · `success`] — papel de quem gerencia ≥ 1 equipe. Ordem de precedência: Responsável > Gerente > Membro |
| `CompanySwitcher` (§1.1) | papel exibido "Responsável", "Gerente" ou "Membro" (`managesTeams`) |
| `MemberRow` / detalhe do membro | **sem** "Tornar gestor(a)" e sem modal de gestor. Detalhe ganha a linha "Equipes" (`dl`) com chips `tchip` por equipe — colaborador: "Loja Centro"; gerente: "Produção" + `ShieldCheck` 14 px `success` e texto "· gerente"; nenhuma: "Sem equipe" `text-muted`. Lista ganha `Select`/chip "Todas as equipes" (`teamId`). Gerente vê só colaboradores das suas equipes e só a ação "Trocar cargo" (quando permitida) |
| `ApprovalMemberCard` (§5.2) | legenda "Atendente · Loja Centro" (equipes do membro); filtro "Equipe" (chip `Users` "Todas as equipes") ao lado de "Cargo" |
| `InvitationRow` / convite público | mostra "Equipe: Loja Centro" quando houver; formulário do responsável ganha `Select` opcional "Equipe (opcional)" |
| `DayCard` no Histórico próprio | variante "Não registra ponto" (§12.12) e "Incluir marcação" oculto nesses dias |
| Conteúdo da aba "Meu ponto" | **Atenção ao nome**: `ui-routes.md` chama de `ClockPanel` o conteúdo extraído da `ClockPage`, mas §2.1 já usa `ClockPanel` para o cartão navy do relógio. Sugestão: o extraído se chama `ClockTabContent` (ou `PunchArea`) e contém `ClockPanel` + `PunchButton` + `TodayTimeline`. Sem mudança visual; dentro da aba, o `h1` da página é "Início" (oculto) e as seções mantêm seus `h2` |

---

## 13. Planos — feature 004

Tarefa T001 da feature [`004-planos-assinatura`](../../specs/004-planos-assinatura/spec.md) ·
contratos [`ui-routes.md`](../../specs/004-planos-assinatura/contracts/ui-routes.md) e
[`api.md`](../../specs/004-planos-assinatura/contracts/api.md) · mockups
[`plan.html`](./screens/plan.html) (`/empresa/plano`) e
[`plan-limits.html`](./screens/plan-limits.html) (estados de limite em equipes, convites,
membros, aceite e `/empresa`).

A direção continua **Expediente**. **Nenhum token novo**: a feature só recombina cores já
validadas (contraste em [`REVIEW.md`](./REVIEW.md#feature-004--revisão-de-contraste-e-foco-t004)).
As regras da §0 (hover, foco, pressionado, desabilitado, carregando, erro) valem para tudo; as
tabelas só listam o que é específico. Textos no namespace i18n `plano` (e ajustes em `equipes`,
`membros`, `convites`, `empresa`).

### 13.0 Decisões visuais

| Decisão | Motivo |
|---|---|
| Plano **atual** = borda 2 px `primary` no cartão + selo **sólido** [`Check` Plano atual · `bg-primary text-on-primary`] | três pistas (borda, texto, ícone); é o único selo cheio da página, então se destaca sem cor nova |
| "economize X%" = selo [`Percent` · `primary-soft`/`primary`] | verde fica reservado para "deu certo" (DIRECTION §2); desconto é informação, não resultado |
| Troca agendada = `warning` (selo [`CalendarClock` Muda em 02/12/2027]) | mesma semântica de "Pendente": algo que ainda vai acontecer |
| Pagamento simulado = aviso `primary-soft` com `FlaskConical` | informativo e permanente; não é erro nem alerta, mas precisa ser lido (FR-023) |
| Uso no limite = `warning` + texto "limite atingido"; acima = `danger` + "acima do limite" | a barra é **opcional e redundante**; o texto sempre diz o estado |
| Vagas reservadas em convites = segmento **hachurado** da barra (listras `primary` sobre `surface-2`) | distingue "ocupado por membro" de "reservado por convite" pela forma |
| Upgrade = `CircleArrowUp`; mudar para menor = `CircleArrowDown` | direção da troca legível sem cor |
| Grátis não tem periodicidade | o cartão mostra "R$ 0 · sem cobrança" nos dois modos do seletor |

Formatação: valores com `Intl.NumberFormat('pt-BR', { style: 'currency', currency: 'BRL' })`
(o "R$ " sai com espaço inseparável e nunca quebra). Equivalente mensal do anual =
`Math.round(yearlyCents / 12)` → Equipe R$ 33,25 · Empresa R$ 79,92 · Ilimitado R$ 187,42.
Desconto: `Intl.NumberFormat('pt-BR', { maximumFractionDigits: 1 })` → "16,7", "20", "25".
Datas `DD/MM/AAAA` a partir de `YYYY-MM-DD` **sem** conversão de fuso (já vêm no fuso da
empresa; não usar `new Date("2027-12-02")`, que vira UTC). Números com `tabular-nums`.

### 13.1 SimulatedPaymentNotice (faixa "Pagamento simulado")

| Parte | Especificação |
|---|---|
| Onde | primeiro bloco de `/empresa/plano` (acima de "Seu plano") e repetido no `PlanChangeModal` (acima do rodapé), sempre que `overview.paymentMode === "simulated"`, em todos os ambientes |
| Visual | `Notice` (§7.3) `info`: `rounded-md bg-primary-soft`, padding 12/14, ícone `FlaskConical` 20 px `text-primary`, texto `body-sm text-text`: "**Pagamento simulado:** nenhuma cobrança é feita." |
| Comportamento | não dispensável (sem `X`); não gruda no topo (a `OfflineBanner` já usa essa posição); `role="note"` (não interrompe o leitor de tela) |
| Offline | não aparece no estado offline (sem `overview` não há `paymentMode`) |

### 13.2 PlanUsage

Props: `kind: "members" | "teams" | "positions"`, `used: number`, `limit: number | null` (`null` =
ilimitado), `reserved?: number` (só `members`; vagas em convites pendentes), `showBar?: boolean`
(padrão `true` nas páginas de gestão e em "Seu plano"; `false` no `OverLimitBanner`).

| Parte | Especificação |
|---|---|
| Texto (sempre) | `body-sm` 600 `text-text`, `tabular-nums`: "8 de 10 colaboradores" + "· 2 vagas em convites" (`text-muted`, só com `reserved > 0`; singular "1 vaga em convite") · "3 de 5 equipes" · "3 de 3 cargos" (adendo; cargos não têm reserva) |
| Ilimitado | ícone `Infinity` 16 px + "8 colaboradores · ilimitado" / "3 equipes · ilimitado" / "12 cargos · ilimitado"; **sem barra** |
| Grátis + equipes (`limit = 0`) | não renderiza; `/empresa/equipes` mostra o estado vazio da §13.10 |
| Barra (opcional) | trilho 8 px (`h-2`) `rounded-full bg-surface-2`; preenchimento `bg-primary` = `used/limit`; segmento hachurado `reserved/limit` logo depois: `repeating-linear-gradient(135deg, var(--pt-primary) 0 3px, var(--pt-surface-2) 3px 6px)`; `aria-hidden="true"` |
| No limite (`used + reserved ≥ limit`, `used ≤ limit`) | preenchimento `bg-warning`; ícone `TriangleAlert` 16 px `text-warning` antes do texto + sufixo "· limite atingido" (`text-warning` 650) |
| Acima do limite (`used > limit`) | barra cheia `bg-danger`; ícone `CircleAlert` 16 px + sufixo "· acima do limite" (`text-danger` 650) |
| Acessibilidade | contêiner com `role="group"` + `aria-label` completo ("Colaboradores: 8 de 10 usados, 2 vagas reservadas em convites"); texto visível com `aria-hidden` para não ler duas vezes. Alternativa aceitável: deixar o texto visível legível e omitir o `aria-label` — nunca os dois |
| Carregando | skeleton 16 × 160 px + trilho skeleton |

Quem vê: 👑 em `/empresa/membros`, `/empresa/equipes` e `/empresa/cargos` (logo abaixo do `PageHeader`); 🧭 em
`/empresa/convites`; todos em "Seu plano" de `/empresa/plano`.

### 13.3 UpgradeLink

Props: `canManage: boolean` (é o responsável), `variant?: "inline" | "button"` (padrão `inline`).

| Variante | Visual | Uso |
|---|---|---|
| Responsável · `inline` | link do React Router `text-primary` 650, sublinhado, ícone `CircleArrowUp` 16 px à esquerda, "Fazer upgrade" → `/empresa/plano`; `inline-flex min-h-touch items-center` (alvo 44 px) | dentro de `PlanLimitError` e ao lado de um motivo de bloqueio |
| Responsável · `button` | link com aparência de `Button` `primary` 48 px (`w-full` < 1024) + `CircleArrowUp` "Fazer upgrade" | estado vazio de equipes no Grátis, `OverLimitBanner` |
| Demais (`canManage = false`) | **texto, não link**: `body-sm text-muted` com `MessageCircle` 16 px: "Fale com o responsável pela empresa para aumentar o limite." | toda recusa por limite vista por gerente ou membro |

Sempre `<a>` (navega), nunca `button`. Offline: continua visível (a página de plano explica a
falta de conexão). Do link até o upgrade concluído: cartão → "Confirmar" = 3 toques (SC-003).

### 13.3.1 Aviso "sem equipes no plano" como toast no rodapé (TeamsView, adendo)

Substitui o par "Seu plano não permite criar equipes." + `UpgradeLink` que ficava à direita do
cabeçalho do resumo "Todos os colaboradores" (`TeamsView`, `allCollaborators && teamsNotAllowed`).
O cabeçalho fica só com `h2` + subtítulo; no Grátis não há ação à direita.

- **Componente**: toast do **sonner** (sem aviso fixo próprio). `toast.info(..., { id:
  "plan-no-teams", duration: Infinity, closeButton: true, action: <UpgradeLink canManage /> })` —
  `id` fixo evita duplicar ao voltar à aba; `action` como ReactNode mantém o `<a>` de §13.3.
- **Posição** (rodapé, sem cobrir ações fixas):
  - < 1024 px: segundo `<Toaster id="footer">` (montado no `AppShell`, só < 1024),
    `position="bottom-center"`, `mobileOffset={{ bottom: "calc(var(--pt-tabbar-h) +
    env(safe-area-inset-bottom) + 8px)" }}` — fica **acima da BottomNav**, largura da tela − 16 px.
    O toast é emitido com `toasterId: "footer"`. Enquanto visível, a lista do painel ganha
    `pb-24` para a última `CollaboratorRow` não ficar escondida atrás dele.
  - ≥ 1024 px: o Toaster global (`bottom-right`, §8.3), sem `toasterId`. Ao cruzar o breakpoint o
    toast é reemitido no Toaster certo (mesmo `id`).
  - Os toasts transitórios continuam `top-center` no celular (§8.3) — não disputam o rodapé.
- **Conteúdo**: variante `info` (faixa `primary` + ícone `Info`; é limite do plano, não erro).
  Título `plano:limit.noTeamsTitle` "Seu plano não permite criar equipes"; descrição
  `caption` "A partir do plano Equipe, você cria até 5 equipes e escolhe gerentes."; ação
  `UpgradeLink` `inline` "Fazer upgrade" (`CircleArrowUp`) → `/company/plan`; botão `X` 44 px.
- **Quem/quando**: só o **responsável** (`isOwner`), com `teamsNotAllowed`, na visão "Todos os
  colaboradores", depois do carregamento (`ready`), sem `TeamsMigrationNotice` visível. Gerentes
  e membros não veem (não há o que fazer). Offline: aparece igual (§13.3).
- **Ciclo**: `toast.dismiss("plan-no-teams")` ao sair da visão/aba/rota (cleanup do efeito) — o
  toast não acompanha o usuário por outras telas. Fechar no `X` (ou deslizar) ou tocar "Fazer
  upgrade" grava `sessionStorage["pontua:hint:planNoTeams:<companyId>"] = "1"` e o toast **não
  reaparece na sessão** para aquela empresa; nova sessão (aba/app reaberto) mostra de novo.
  Atenção: o `onDismiss` do sonner também pode disparar no dismiss programático — só gravar a
  marca quando o fechamento veio do usuário.
- **Acessibilidade**: anúncio pela região `aria-live="polite"` do sonner (não `alert`; não rouba
  o foco). Rótulo do `X`: `closeButtonAriaLabel` "Fechar aviso" (i18n `comum:closeNotice`; no
  Toaster `footer` e no toast). Link e `X` alcançáveis por Tab, foco visível `focus` 2 px,
  ambos 44 × 44 px; sem animação de entrada com `prefers-reduced-motion`. Contraste do título
  e da descrição ≥ 4.5:1 sobre `surface`.
- **Fora do escopo** (mantidos): o aviso dentro do `EmptyState` da lista de equipes (§12.3) e o
  de `/company/teams` (`TeamsPage`) — ali o aviso **é** o conteúdo do estado vazio/da página,
  não polui cabeçalho; trocar por toast esconderia a explicação.

### 13.3.2 Aviso "não registra ponto" como toast no rodapé (CollaboratorPunchesPage, adendo)

Substitui o `div role="note"` (`bg-exempt-soft` + `TimerOff`) logo abaixo do `PageHeader` em
`/teams/:teamId/members/:memberId`. O selo "Não registra ponto" do cabeçalho continua; o toast
explica a data e o que a lista mostra. Mesmo mecanismo de §13.3.1 (posição, ciclo, a11y,
`pb-24 lg:pb-0` no contêiner raiz da página enquanto visível); só muda o que segue:

- **Hook genérico**: extrair de `usePlanNoTeamsToast` um `useFooterToast({ id, show, hintKey,
  title, description, variant?, icon?, className?, action? })` (troca de `toasterId` no breakpoint,
  `duration: Infinity`, `closeButton`, dismiss no cleanup, `sessionStorage` "1" só quando o
  usuário fecha, guarda `closedByCode`) que devolve `visible`. `usePlanNoTeamsToast` vira um
  invólucro fino dele; o novo aviso usa `useMemberNoPunchToast(member, since, companyId)`.
- **Id**: fixo `"member-no-punch"` (só há uma tela de colaborador por vez). A dependência do
  efeito inclui `memberId` + `since`: trocar de colaborador na mesma rota dispensa e reemite.
- **Visual**: tom **exempt**, não `info` — coerente com o selo e o `DaysOffCard`. Toast padrão
  (`toast(...)`) com `icon: <TimerOff className="size-5" aria-hidden />` e `className:
  "pt-toast-exempt"` (CSS como `pt-toast-offline`: faixa esquerda e ícone em `--pt-exempt`, 6,66:1
  sobre `surface`). Sem botão de ação (não há o que fazer aqui); sem `pt-toast-stacked`.
- **Quando**: `member` carregado e `!recordsToday` (mesma condição do aviso atual), para qualquer
  visualizador (gerente ou responsável), inclusive em si mesmo. Some ao sair da rota, ao trocar de
  colaborador ou se `recordsToday` virar `true`.
- **sessionStorage**: `pontua:hint:memberNoPunch:<companyId>:<memberId>:<since ?? "none">` — fechar
  vale para aquele colaborador e aquela data; nova mudança de cargo/jornada mostra de novo.
- **i18n** (`equipes:collaborator.noPunchToast.*`, novas): `titleSince` "{{name}} não registra ponto
  desde {{date}}" · `title` "{{name}} não registra ponto" · `description` "Cargo {{position}}. As
  marcações de antes disso continuam abaixo." (`date` com `formatYmdNumeric`, `name` = primeiro
  nome). Remover `equipes:collaborator.noPunchSince` e `equipes:collaborator.noPunch` (sem `<strong>`:
  o título do toast já é 650).

### 13.4 PlanLimitError

Props: `message: string` (a `mensagem` da API, sem reescrever), `code: "plan_limit_teams" |
"plan_limit_members" | "plan_limit_positions"`, `canManage: boolean`.

| Parte | Especificação |
|---|---|
| Contêiner | `div role="alert"` **em linha**, logo abaixo/acima da ação tentada (rodapé do modal, botão da página) — nunca só toast (SC-002) |
| Visual | `Notice` `danger`: `rounded-md bg-danger-soft`, `CircleAlert` 20 px `text-danger`, mensagem `body-sm` 600 `text-text` |
| Ação | segunda linha: `UpgradeLink inline` (👑) ou o texto "Fale com o responsável…" (demais) |
| Foco | não move o foco (o `role="alert"` anuncia); o botão que falhou volta ao estado padrão |
| Some quando | o usuário altera o formulário, tenta de novo ou fecha o modal |
| Mensagens | "Seu plano não permite criar equipes." · "Seu plano permite até 5 equipes." · "Seu plano permite até 10 colaboradores." · "A troca agendada para o plano Equipe permite até 30 colaboradores." · "Seu plano permite até 3 cargos." (criar e desarquivar cargo) |

Onde: `TeamFormModal` (criar equipe), `InvitationFormModal` (gerar convite), detalhe do membro
inativo (reativar), `/empresa/cargos` e editor de cargo (criar e desarquivar — §13.12). **Não** no `MemberPickerModal` (FR-011). O helper `isPlanLimitError(err)`
escolhe entre este componente e o tratamento de erro genérico.

### 13.5 OverLimitBanner (👑, `/empresa`)

Quando `company.plan.overLimit === true` e o usuário é o responsável; logo abaixo do `PageHeader`
de `/empresa`, antes do hub.

| Parte | Especificação |
|---|---|
| Visual | `Notice` `warning` (`bg-warning-soft`, `TriangleAlert` 20 px `text-warning`), padding 14/16, `rounded-card` |
| Título | `body` 700: "Sua empresa está acima do limite do plano Grátis." |
| Uso | uma linha por limite estourado, `PlanUsage showBar={false}`, na ordem colaboradores → equipes → cargos: "15 de 10 colaboradores · acima do limite"; equipes no Grátis: "2 equipes · o plano Grátis não permite equipes"; cargos: "5 de 3 cargos · acima do limite" |
| Explicação | `body-sm text-muted`: "Tudo continua funcionando. Só novos cadastros ficam bloqueados até você fazer upgrade ou reduzir." |
| Ação | `UpgradeLink variant="button"` (`w-full` < 1024; largura automática ≥ 1024) |
| A11y | `role="status"`; não dispensável |

### 13.6 BillingPeriodToggle

Props: `value: "monthly" | "yearly"`, `onChange`, `maxDiscountPercent: number` (25).

| Parte | Especificação |
|---|---|
| Estrutura | `SegmentedControl` (§4.3) `role="radiogroup" aria-label="Periodicidade"`; duas opções `role="radio"` + `aria-checked` |
| Opções | "Mensal" · "Anual" + selo `caption` 700 "economize até 25%" (`primary-soft`/`primary`, `Percent` 14 px) dentro da opção. O desconto exato de cada plano fica no cartão |
| Tamanho | contêiner 52 px (opções 44 px), largura total < 1024; 400 px ≥ 1024 |
| Selecionada | fundo `surface` + `shadow-sm` + peso 700 + ícone `Check` 16 px antes do rótulo (forma além do fundo) |
| Teclado | roving tabindex (só a marcada tem `tabIndex=0`); `←`/`→`/`↑`/`↓` movem **e** selecionam (circular); `Space` marca a focada |
| Valor inicial | periodicidade da assinatura atual (Grátis → "Mensal"); `?periodo=anual` na URL com `replace` |
| Desabilitado | não existe (só muda a exibição) |

### 13.7 PlanCard

Props: `plan: PlanCatalogItem`, `period: BillingPeriod`, `subscription`, `canManage`,
`onSelect(plan, period)`.

`article` `rounded-card bg-surface border border-separator shadow-sm p-4 flex flex-col gap-3`,
`aria-labelledby` → nome:

1. **Cabeçalho**: `h3` nome (`title-sm` 700) + selo à direita: "Plano atual" (sólido) **ou**
   [`CalendarClock` Muda em 02/12/2027 · `warning`] no destino da troca agendada.
2. **Preço**: valor `text-title-lg` 750 `tabular-nums` + sufixo `body-sm text-muted` "/mês" ou
   "/ano". Anual: "equivale a R$ 33,25/mês" (`body-sm text-muted`) + selo [`Percent` economize
   16,7% · `primary-soft`]. Grátis: "R$ 0" + "sem cobrança". Texto oculto para leitor de tela:
   "R$ 399,00 por ano, equivale a R$ 33,25 por mês, economia de 16,7%".
3. **Limites** (`ul`, ícone 16 px `text-muted` + `body-sm`): `Users` "Até 30 colaboradores" ·
   `LayoutGrid` "Até 5 equipes" · `Briefcase` "Até 10 cargos" (Grátis 3 · Equipe 10 · Empresa 25).
   Grátis: `Ban` "Sem equipes". Ilimitado: `Infinity` "Colaboradores ilimitados" · `Infinity`
   "Equipes ilimitadas" · `Infinity` "Cargos ilimitados". Ordem fixa: colaboradores, equipes, cargos.
4. **Ação** (`mt-auto`, botão `w-full` 48 px):

| Situação (👑) | Ação |
|---|---|
| mesmo plano e mesma periodicidade do seletor | sem botão; `caption text-muted` "Seu plano hoje" |
| mesmo plano; seletor **anual**, assinatura mensal | `secondary` `CircleArrowUp` "Mudar para anual" |
| mesmo plano; seletor **mensal**, assinatura anual | `secondary` `CircleArrowDown` "Mudar para mensal" |
| plano maior | `primary` `CircleArrowUp` "Fazer upgrade" |
| plano menor | `secondary` `CircleArrowDown` "Mudar para Equipe" (nome do plano; cabe numa linha na grade de 4 colunas — revisão T050, A-5) |
| destino da troca agendada (mesma periodicidade) | sem botão; `caption` "Mudança já agendada" |
| não responsável | nenhum botão (a explicação aparece uma vez, acima da grade) |

- `aria-label` do botão inclui plano e período: "Fazer upgrade para o plano Empresa, mensal".
- Plano atual: `border-2 border-primary` (padding 15 px para não pular).
- Grade: 1 coluna < 1024 (ordem do catálogo: Grátis → Ilimitado); ≥ 1024 `grid-cols-4`
  (`minmax(0,1fr)`), cartões com altura igual e ações alinhadas embaixo.

### 13.8 PlanPage (`/empresa/plano`)

Ordem: `PageHeader` ("Voltar · Empresa", `h1` "Plano") → `SimulatedPaymentNotice` → cartão
**Seu plano** → `h2` "Escolha o plano" + `BillingPeriodToggle` → aviso do não responsável →
grade de `PlanCard` → **Histórico de trocas** (👑).

**Seu plano** (`section`, cartão `p-4`; ≥ 1024 duas colunas: identificação | uso):
- Rótulo `section-t` "Seu plano" + nome `text-title` 700 "Equipe" + `body-sm text-muted`
  "Anual · R$ 399,00/ano" (Grátis: "Sem cobrança").
- Vigência: `Calendar` 16 + "Renova em 02/12/2027" (pagos) · "Vigente até 02/12/2027" (pagos
  com troca agendada — não renova) · "Sem vencimento" (Grátis). Para quem não é responsável o
  rótulo é "Plano da empresa".
- Uso: `PlanUsage` com barra para colaboradores (com `reserved`), equipes (exceto no Grátis, onde
  aparece `Ban` "Sem equipes neste plano") e **cargos** (`usage.positions` × `limits.maxPositions`;
  "3 de 3 cargos · limite atingido" no estado cheio). Mesma ordem dos cartões.
- **Troca agendada** (`scheduledChange`): `Notice` `warning` dentro do cartão com
  `CalendarClock`: "**Muda para Grátis em 02/12/2027.** Até lá, vale o plano Equipe; novos
  cadastros já seguem os limites do Grátis." + 👑 `secondary sm` "Cancelar mudança" (`Undo2`).
  Carregando: "Cancelando…". Sucesso: toast "Mudança cancelada.", o aviso some e o foco vai para
  o título "Seu plano" (`tabIndex=-1`).

**Não responsável**: `Notice` `info` (`Info`) acima da grade: "Só o responsável pela empresa pode
trocar o plano." Cartões sem ações; histórico oculto.

**Histórico de trocas** (👑): botão de divulgação de largura total, 56 px (`History` + "Histórico
de trocas" + `ChevronDown`, que gira 180° aberto — sem rotação animada com reduced-motion),
`aria-expanded` + `aria-controls`. Fechado por padrão; ao abrir faz `GET plan/history`
(skeleton de 3 linhas; erro → `ErrorState` compacto com "Tentar de novo"). Linhas (≥ 64 px):
- Título `body` 650 por `kind`: `initial` "Início no plano Grátis" · `upgrade` "Upgrade de
  Grátis para Equipe anual" · `periodChange` "Equipe: de mensal para anual" ·
  `downgradeScheduled` "Mudança para Grátis agendada" · `downgradeCanceled` "Mudança para
  Grátis cancelada" · `downgradeApplied` "Mudou para Grátis" · `renewal` "Renovação do plano
  Equipe anual".
- Legenda `caption text-muted`: "02/12/2026 · Ana Silva" (automáticas: "02/12/2026 · automática").
- À direita: valor `tabular-nums` (omitido quando 0) + selo de pagamento [`CircleCheck` Aprovado
  · `success`] · [`CircleX` Recusado · `danger`] · [`Minus` Sem cobrança · `neutral`].

| Estado | Visual |
|---|---|
| Carregando | skeleton: aviso 48 px + cartão 160 px + 4 cartões 280 px; `aria-busy`, "Carregando plano…" oculto |
| Erro | `ErrorState` (§10.3) com "Tentar de novo" |
| **Offline** (sem cache) | `EmptyState` com `CloudOff` em círculo `offline-soft`/`offline`: "Conecte-se para ver e trocar o plano" · "Os planos e o uso da empresa precisam de conexão." · secundário "Tentar de novo" (`RefreshCw`). A `OfflineBanner` global continua no topo |
| Perdeu a conexão com a página aberta | conteúdo fica; botões de troca e "Cancelar mudança" `aria-disabled` + `caption` "Disponível com conexão" (§9.2) |

Toasts (`react-alert`): "Plano alterado para Empresa." · "Mudança agendada para 02/12/2027." ·
"Mudança cancelada." · erro "Pagamento não aprovado. Tente novamente.". Depois de qualquer troca:
recarregar o `PlanOverview` **e** a empresa ativa (`company.plan`).

### 13.9 PlanChangeModal

Modal/Sheet (§8.1, Radix Dialog via `react-modal`), 480 px ≥ 1024. Props: `target: { plan,
billingPeriod }`, `overview`, `onDone`. Classificação no cliente pelo par (ordem, periodicidade),
igual à tabela de `api.md`; o servidor decide no fim.

**A. Upgrade / mensal → anual** (cobra agora)
- Título: "Fazer upgrade para o plano Empresa" (periodicidade: "Mudar o plano Equipe para anual").
- Resumo `dl` (`dt text-muted`, `dd` 650): **Plano** Empresa · **Periodicidade** Mensal ·
  **Valor** "R$ 99,90 por mês" (anual: "R$ 959,00 por ano" + `caption` "equivale a R$ 79,92/mês")
  · **Quando vale** "Agora — vigência até 02/01/2027" (hoje + 1 ou 12 meses).
- Ganho: `CircleArrowUp` `text-primary` + "Até 15 equipes, 100 colaboradores e 25 cargos"
  (Ilimitado: "Equipes, colaboradores e cargos ilimitados").
- Com troca agendada: `Notice info` "A mudança agendada para Grátis será cancelada."
- `SimulatedPaymentNotice`.
- Rodapé: `tertiary` "Cancelar" · `primary` "Confirmar" (foco inicial em **Confirmar**).
- Carregando: "Confirmando…" + spinner, `aria-busy`; "Cancelar", `X` e `Esc` desabilitados.
- Recusado (`payment_declined`): modal **fica aberto**; `Notice danger role="alert"` acima do
  rodapé "Pagamento não aprovado. Tente novamente."; botão volta a "Confirmar". O toast do
  contrato também dispara.
- Aprovado: fecha, toast "Plano alterado para Empresa.", foco no título "Seu plano".

**B. Downgrade / anual → mensal** (agendado, dentro dos limites)
- Título: "Mudar para o plano Equipe" (ou "Mudar o plano Empresa para mensal").
- Resumo: Plano · Periodicidade · Valor ("R$ 39,90 por mês"; Grátis: "Sem cobrança") ·
  **Quando vale** "Em 02/12/2027, no fim do período já pago".
- `Notice info` com `CalendarClock`: "Até lá, sua empresa continua no plano Empresa. Novos
  cadastros já ficam limitados a 5 equipes, 30 colaboradores e 10 cargos."
- Já existe agendamento: linha extra "Substitui a mudança agendada para Grátis."
- `SimulatedPaymentNotice`; destino pago acrescenta "No dia da mudança, o pagamento simulado do
  novo plano é feito."
- Rodapé: "Cancelar" · `primary` "Confirmar". Sucesso: toast "Mudança agendada para 02/12/2027."

**C. Downgrade bloqueado** (422 `plan_downgrade_blocked`; recomendado pré-calcular no cliente a
partir de `usage` × limites do destino para abrir direto neste estado, sem um toque inútil)
- Título: "Ainda não dá para mudar para o plano Equipe".
- `Notice danger role="alert"` com a `mensagem` da API ("Exclua 2 equipes e desative 10
  colaboradores para mudar para o plano Equipe.").
- Passos (`ol`, número em círculo 24 px `surface-2`, item ≥ 56 px), só os que se aplicam:
  1. "**Excluir 2 equipes**" + `caption` "Hoje são 7; o plano Equipe permite 5." + link
     `ArrowRight` "Ir para Equipes" → `/empresa/equipes`.
  2. "**Desativar 10 colaboradores**" + `caption` "Hoje são 37 e 3 vagas em convites; o plano
     permite 30." + links "Ir para Membros" → `/empresa/membros` e, se `seatsInInvitations > 0`,
     "Revogar convites" → `/empresa/convites` com `caption` "Revogar convites também libera vagas."
  3. (adendo, `gap.positionsToRemove > 0`) "**Excluir ou arquivar 3 cargos**" (singular "1 cargo")
     + `caption` "Hoje são 6 cargos ativos; o plano Grátis permite 3. Cargos arquivados não contam.
     Só cargos sem membros podem ser arquivados." + link "Ir para Cargos" → `/empresa/cargos`.
     Ordem dos passos quando há vários: equipes → cargos → colaboradores. Mockup: `plan.html` var. 8.
- `caption text-muted`: "Nada foi alterado. O Pontua não desativa nada sozinho." (só cargos:
  "Nada foi alterado. O Pontua não arquiva nem exclui nada sozinho.")
- Rodapé: só `secondary` "Fechar" (foco inicial). Os links fecham o modal ao navegar.

**Comuns**: `X` 44 px "Fechar"; foco volta ao botão do cartão de origem; offline → "Confirmar"
`aria-disabled` + "Disponível com conexão".

### 13.10 Telas alteradas (limites)

| Tela | Especificação |
|---|---|
| `/empresa` (`CompanyPage`) | `OverLimitBanner` (👑) abaixo do `PageHeader` (com a linha de cargos — §13.5); legenda do item "Cargos e jornadas" conta só os ativos ("5 cargos ativos"); item novo do hub **"Plano"** (`CreditCard`) com legenda "Grátis" / "Equipe · anual" / "Equipe · muda para Grátis em 02/12/2027", para todos, entre "Convites" e "Configurações" |
| `/empresa/equipes` — Grátis | sem "Nova equipe"; `EmptyState` com `LayoutGrid` em círculo `primary-soft`: "Seu plano não permite criar equipes" · "No plano Grátis, todos os colaboradores formam uma equipe só. A partir do plano Equipe, você cria até 5 equipes e escolhe gerentes." · `UpgradeLink variant="button"` |
| `/empresa/equipes` — no limite | `PlanUsage` "5 de 5 equipes · limite atingido"; "Nova equipe" **visível** com `aria-disabled="true"` + `aria-describedby` → motivo `caption text-muted` "Seu plano permite até 5 equipes." e `UpgradeLink inline` logo abaixo |
| `TeamFormModal` | 422 `plan_limit_teams` (corrida) → `PlanLimitError` acima do rodapé |
| `TeamsView` (003) no Grátis | o "Criar equipe" do estado vazio vira `UpgradeLink` (👑) com "Seu plano não permite criar equipes." acima |
| `/empresa/membros` | `PlanUsage` de colaboradores (👑). Detalhe do membro **inativo**: "Reativar" (`secondary`, `UserCheck`) — fica **habilitado** mesmo no limite (o servidor decide; vagas podem ter sido liberadas); 422 → `PlanLimitError` logo abaixo do botão |
| `/empresa/convites` | `PlanUsage` (🧭). Sem vagas (`used + reserved ≥ limit`): "Gerar convite" `aria-disabled` + motivo "Sem vagas: 8 colaboradores e 2 vagas em convites ocupam o limite de 10." + `UpgradeLink inline` (👑) ou texto do responsável (gerente) |
| `InvitationFormModal` | campo novo **"Quantas pessoas podem usar este convite"** abaixo de Validade: `NumberStepper` — botões `Minus`/`Plus` 48 × 48 (`secondary`, `aria-label` "Diminuir"/"Aumentar", desabilitados nos extremos) + `input inputmode="numeric"` central 72 px, texto centralizado `title-sm` 700. Mín. 1, máx. `min(500, vagas livres)`, padrão 1. Ajuda `caption` (`aria-describedby`): "De 1 a 2. Cada pessoa ocupa uma vaga do plano até aceitar ou o convite vencer." Ilimitado: "De 1 a 500." Fora do intervalo: erro no campo "Escolha de 1 a 2 pessoas." (400 da API: mesma posição) |
| `InvitationRow` | aceites viram "1 de 3 usos" (`tabular-nums`); status novo [`UserCheck` Esgotado · `neutral`] para `used` — sem Compartilhar/Copiar/Revogar; filtro de situação ganha "Esgotados" |
| Aceite (`InvitationPage`, convidado) | recusa por limite: estado como "Este convite expirou" (invite.html), círculo `warning-soft`/`warning` com `Users`: "Não foi possível entrar na Padaria Sol" · `mensagem` da API ("Esta empresa atingiu o limite de colaboradores do plano. Fale com o responsável da empresa.") · `caption` "O convite continua valendo até 09/12/2026." · **sem** link de upgrade · secundário "Ir para o Pontua". Esgotado (`used`): círculo `neutral-soft`/`neutral` com `UserCheck`: "Este convite já foi usado" · "Este convite já foi usado por todas as pessoas previstas. Peça um novo link a quem convidou você." |

### 13.11 Acessibilidade (Princípio IX)

- Alvos ≥ 44 px: botões 48 px; opções do seletor 44 px; stepper 48 × 48; `UpgradeLink inline`
  com `min-h-touch`; divulgação do histórico 56 px; links dos passos do bloqueio 44 px; cargos:
  opções Ativos/Arquivados 44 px, link do cartão arquivado 64 px, "Desarquivar"/"Excluir" `sm` 44 px.
- Nada só por cor: plano atual (borda + selo escrito + `Check`), troca agendada (data escrita +
  `CalendarClock`), uso (texto "limite atingido"/"acima do limite" + ícone), reserva (hachura +
  texto "· 2 vagas em convites"), pagamento (texto + ícone), direção da troca (rótulo +
  `CircleArrowUp`/`CircleArrowDown`), cargo arquivado (selo escrito "Arquivado" + `Archive` + aviso
  em texto), ação bloqueada (motivo escrito, não só o cinza do botão).
- `role="alert"` só em respostas a uma ação (`PlanLimitError`, pagamento recusado, downgrade
  bloqueado); `role="status"` no `OverLimitBanner`; `role="note"` na faixa simulada.
- Foco 3 px `focus` + 2 px em tudo; sobre `primary-soft` 4,40:1, `warning-soft` 4,64:1,
  `danger-soft` 4,53:1 (≥ 3:1).

### 13.12 Cargos — limite, arquivar e excluir (adendo)

Tarefa T052 · adendo de 02/12/2026 ([`ui-routes.md`](../../specs/004-planos-assinatura/contracts/ui-routes.md)
› "Adendo 2026-12-02 — limite de cargos"; [`api.md`](../../specs/004-planos-assinatura/contracts/api.md)
› "Positions") · mockups [`plan-limits.html`](./screens/plan-limits.html) var. 12–21 e
[`plan.html`](./screens/plan.html) var. 1–3, 4, 6 e 8. Limites: Grátis 3 · Equipe 10 · Empresa 25
· Ilimitado sem limite. **Nenhum token novo.** Ícones novos do lucide: `Archive`, `ArchiveRestore`,
`EyeOff`. Textos nos namespaces `cargos` e `plano`.

**Decisões visuais**

| Decisão | Motivo |
|---|---|
| Selo "Arquivado" = [`Archive` Arquivado · `neutral-soft`/`neutral`] | mesma família de "Inativo" e "Esgotado": fora de uso, não é erro nem pendência |
| Aviso do cargo arquivado = `Notice` **neutro** (`bg-neutral-soft`, ícone `Archive` `text-neutral`) — variante nova `neutral` do `Notice` (§7.3), sem token novo | informa um estado, não pede ação urgente; `info` (azul) já é usado para dicas |
| Arquivar = `secondary` com `Archive`; Excluir = `danger-ghost` com `Trash2` (no modal, `danger` cheio) | arquivar é reversível; excluir é definitivo — o peso visual segue o risco |
| Dados do cargo arquivado em **texto** (`dl`, lista de períodos), não em campos desabilitados | campo desabilitado tem contraste isento e baixo (2,64:1); texto lido fica AA e é mais honesto |
| "Desarquivar" fica **habilitado** mesmo no limite; a recusa aparece em linha | igual a "Reativar" (§13.10): o servidor decide e vagas podem ter sido liberadas por outra aba |
| "Novo cargo" no limite fica visível com `aria-disabled` + motivo + `UpgradeLink` | mesmo padrão de "Nova equipe" (§13.10) |

**`/empresa/cargos` (`PositionsPage`)** — ordem: `PageHeader` (h1 "Cargos", legenda "3 ativos · 2
arquivados", ação "Novo cargo") → `PlanUsage kind="positions"` (👑) → alternância → lista.

| Parte | Especificação |
|---|---|
| "Novo cargo" livre | como hoje (`primary`, `Plus`) |
| "Novo cargo" no limite (`usage.positions ≥ limits.maxPositions`) | `aria-disabled="true"` + `aria-describedby` → motivo `caption text-muted` "Seu plano permite até 3 cargos." + `UpgradeLink inline` (👑). < 1024: botão `w-full` com motivo e link embaixo; ≥ 1024: coluna `flex-col items-end max-w-[320px] text-right` à direita do título (mesma regra A-4 da revisão T050). Com troca agendada, o motivo usa o limite efetivo |
| Corrida (422 `plan_limit_positions` ao criar) | `PlanLimitError` acima do rodapé do editor de cargo novo, com a `mensagem` da API |
| Alternância | `SegmentedControl` (§4.3) `role="radiogroup" aria-label="Situação dos cargos"`: "Ativos (3)" · "Arquivados (2)"; 44 px; largura total < 1024, 400 px ≥ 1024. Estado na URL: `?situacao=arquivados` com `replace`. Carrega `GET positions?status=active` / `status=archived` |
| Linha ativa | como hoje (link de 64 px com resumo da jornada e "6 membros"; 0 → "Nenhum membro hoje") |
| Aba "Arquivados" — aviso | `Notice info` acima da lista: "Cargos arquivados não contam no limite e não aparecem na escolha de cargo. Desarquivar volta a contar." + no limite: ": com 3 de 3 cargos, libere uma vaga ou faça upgrade antes." |
| Cartão arquivado | `li.card`: link de largura total (64 px) para `/empresa/cargos/:id` com nome (`body` 650) + selo "Arquivado", legenda `caption text-muted` "Arquivado em 15/11/2026 · Seg–Sáb · 40 h/semana" e segunda legenda "Já teve colaboradores, por isso não pode ser excluído." **ou** "Nunca teve colaboradores."; rodapé de ações (`border-t`, padding 6/8): `secondary sm` `ArchiveRestore` "Desarquivar" (`aria-label` "Desarquivar o cargo Padeiro") e, só se puder excluir, `danger-ghost sm` `Trash2` "Excluir" à direita |
| Desarquivar | sem confirmação (reversível e não destrói nada). Carregando: "Desarquivando…". Sucesso: toast "Cargo Padeiro desarquivado.", o cartão sai da aba e o uso sobe. 422 `plan_limit_positions` → `PlanLimitError` **dentro do cartão**, abaixo do rodapé (`role="alert"`) |
| Vazio (Arquivados) | `EmptyState` `Archive`: "Nenhum cargo arquivado" · "Arquive cargos sem membros para tirá-los do limite do plano." |
| Gerente/membro | a rota continua só do responsável (sem mudança) |

**Editor de cargo ativo (`PositionEditorPage`)** — novo bloco "Arquivar ou excluir" (cartão
próprio, `h2` "Arquivar ou excluir"), separado de "Salvar cargo": < 1024 depois do botão salvar;
≥ 1024 segundo cartão do `aside`, abaixo de "Resumo". Substitui o antigo "Excluir cargo" solto.

| Situação | Conteúdo do bloco |
|---|---|
| `activeMembers === 0` e pode excluir | `secondary` `Archive` "Arquivar cargo" + `caption` "Tira o cargo do limite do plano e da escolha de cargo. O histórico fica, e dá para desarquivar." · `danger-ghost` `Trash2` "Excluir cargo" + `caption` "Apaga o cargo e os convites dele. Não dá para desfazer." |
| `activeMembers === 0` e já teve colaborador | só "Arquivar cargo" + `caption` "Já teve colaboradores: não pode ser excluído, só arquivado." |
| `activeMembers > 0` (inclui o cargo do responsável) | os dois botões com `aria-disabled` + `aria-describedby` → "6 membros têm este cargo. Troque o cargo deles para poder arquivar ou excluir." + link `Users` "Ir para Membros" → `/empresa/membros` |
| 422 do arquivar (membro com o cargo agendado para o futuro) | no modal de arquivar: `Notice danger role="alert"` com a `mensagem` ("Este cargo tem colaboradores. Troque o cargo deles antes de arquivar.") + link "Ir para Membros" |
| No limite de cargos | nada muda: editar nome, jornada e "Não registra ponto" continua permitido (FR-007a) |

**Confirmações** (`react-modal`, `ConfirmModal` §8.2):

- **Arquivar** — título "Arquivar o cargo {nome}?", `tone="primary"`, foco inicial em
  "Arquivar cargo". Corpo: lista com ícone 20 px `text-muted` por item (`ul`, 10 px entre itens):
  `CircleArrowDown` "Deixa de contar no limite do plano: de **3 de 3** para **2 de 3 cargos**."
  (Ilimitado: omitir) · `EyeOff` "Sai da lista de cargos ativos e da escolha de cargo em convites e
  trocas de cargo." · `Ban` "**2 convites ativos** deste cargo serão revogados." (sem contagem
  disponível: "Os convites ativos deste cargo serão revogados."; com 0, omitir) · `History` "O
  histórico fica: jornadas, marcações e ex-membros continuam com o nome "{nome}"." ·
  `ArchiveRestore` "Você pode desarquivar depois, se houver vaga no plano." Rodapé: "Cancelar" ·
  `primary` `Archive` "Arquivar cargo" ("Arquivando…"). Sucesso: toast "Cargo {nome} arquivado.",
  volta para `/empresa/cargos` (aba Ativos), foco no `h1`.
- **Excluir** — título "Excluir o cargo {nome}?", `tone="danger"`, foco inicial em **Cancelar**.
  Corpo: `Trash2` "O cargo e a jornada dele são apagados." · `Ban` "**Os 2 convites** deste cargo
  serão revogados e removidos." (sem convites: omitir) · `TriangleAlert` "Não dá para desfazer. Se
  quiser só tirar o cargo do limite, arquive." Rodapé: "Cancelar" · `danger` `Trash2` "Excluir
  cargo" ("Excluindo…"). Sucesso: toast "Cargo {nome} excluído.", volta para a lista.
- **Excluir recusado (409)** — o modal **não fecha** e muda de estado: título "Não dá para excluir o
  cargo {nome}"; `Notice danger role="alert"` com a `mensagem` da API ("Este cargo já teve
  colaboradores e não pode ser excluído. Arquive-o para tirá-lo do limite."); `p` 650 "Ao arquivar:"
  + a lista curta (limite, convites, histórico); rodapé "Cancelar" · `primary` `Archive` "Arquivar
  cargo", que arquiva direto (um toque; a lista já explicou). O foco vai para "Arquivar cargo"
  (o botão "Excluir cargo" deixou de existir). Se o cargo já estiver arquivado (excluir pela aba
  Arquivados), usar o texto do cliente "Este cargo já teve colaboradores e não pode ser excluído.
  Ele continua arquivado e fora do limite." com só "Fechar".

**Editor de cargo arquivado (só leitura)** — `archivedAt !== null`:

- Cabeçalho: voltar "Cargos" → `/empresa/cargos?situacao=arquivados`; `h1` nome + selo "Arquivado".
- `Notice neutral` (sem `role`; é conteúdo da página): "**Este cargo está arquivado** desde
  15/11/2026. Ele não conta no limite do plano e não aparece na escolha de cargo. Para mudar o
  nome ou a jornada, desarquive."
- Cartões em texto: "Dados do cargo" (`dl`: Nome, Registra ponto, Jornada, Dias úteis, Carga
  semanal, Vale desde) · "Períodos" (lista numerada, linhas de 44 px, horário `tabular-nums` à
  direita; modo diário mostra um bloco por grupo de dias) · "Histórico" ("3 pessoas já tiveram este
  cargo. As marcações e os vínculos passados continuam mostrando "{nome}"." — omitir se nunca teve).
- Ação: `primary` `ArchiveRestore` "Desarquivar" (< 1024 no fim da página, largura total; ≥ 1024
  no cartão "Resumo" do `aside`) + `body-sm text-muted` "Volta a contar no limite do plano (hoje 3
  de 3 cargos)." e, se não puder excluir, "Já teve colaboradores, então não pode ser excluído.";
  se puder, `danger-ghost` "Excluir cargo" abaixo. Sem "Salvar cargo", sem interruptor, sem campos.
- Desarquivar com sucesso: o editor volta ao modo normal na mesma rota, toast "Cargo {nome}
  desarquivado.", foco no `h1`. 422 → `PlanLimitError` logo abaixo do botão.
- Se o servidor responder 422 "Este cargo está arquivado." em qualquer gravação (outra aba),
  recarregar o cargo e mostrar este modo.

**Escolha de cargo** (`NewInvitationModal`, troca de cargo no `MemberDetailPage`): lista só
`status=active`. Sem mudança visual; se a lista vier vazia, a ajuda do campo diz "Nenhum cargo
ativo. Desarquive ou crie um cargo em Cargos." com link. Histórico e detalhe do membro continuam
exibindo o nome de cargos arquivados, sem selo.

**Dado necessário da API**: para mostrar "Excluir" só em cargo que nunca teve colaborador (como
pede o contrato da tela) o `PositionInfo` precisa de um booleano — sugestão `hasMemberHistory`
(existe algum `member_positions` do cargo). Sem esse campo, a alternativa é mostrar "Excluir" sempre
que `activeMembers === 0` e depender do estado 409 acima.

## 14. Landing pública — proposta

Mockup: [`screens/landing.html`](./screens/landing.html) (360 e 1280 px). Proposta, ainda sem
feature/spec. Página pública para visitantes sem sessão; mesma direção "Expediente", **nenhum token
novo**. Reaproveita `BillingPeriodToggle` (§13.6) e `PlanCard` (§13.7) numa variante pública.

### 14.0 Decisões visuais

- **Hero claro, não navy.** O fundo navy é reservado ao painel do relógio; a logo só funciona sobre
  claro, então o cabeçalho é branco e o hero fica em `bg`. O "visual" do hero é o próprio produto
  (`ProductPreview`: painel do relógio + botão de ponto + "1 aguardando envio"), não ilustração
  genérica. Única cor de destaque no título: `brand-green` (permitido sobre `bg`, ≥ 24 px).
- **Um só azul de ação por bloco.** Hero e cartão Grátis usam `primary`; cartões pagos usam
  `secondary` — a conversão principal é "Criar conta grátis", pois toda empresa começa no Grátis.
- **Nada de "Mais popular" nem promessas de pagamento.** Nenhum selo de destaque inventado; nenhuma
  forma de pagamento; nenhum recurso além de ponto no celular, offline, NSR, histórico/saldo,
  jornadas por cargo, equipes/gerentes/aprovações, convites por link e várias empresas.
- **Chamada final** em faixa `brand-navy` **sólida** (sem degradê), com os 3 passos reais do
  onboarding (conta → empresa e cargos → convite por link).

### 14.1 LandingPage (`/` sem sessão — sugestão)

Estrutura: `LandingHeader` → `main#conteudo` [`LandingHero` → `FeatureGrid` (`#como-funciona`) →
`PricingSection` (`#planos`) → `FinalCta`] → `LandingFooter`. Link "Pular para o conteúdo" no topo.
Seções: padding 40 px 16 px (< 1024) / 72 px 24 px (≥ 1024); conteúdo em `max-w-content` (1120).
Sem `AppShell`, sem barra inferior, sem menu lateral. `<title>` "Pontua — ponto eletrônico no
celular". Rolagem para âncoras com `scroll-margin-top` = altura do cabeçalho; `scroll-behavior:
smooth` só sem `prefers-reduced-motion`.

### 14.2 LandingHeader

`header` `sticky top-0 z-nav bg-surface border-b border-separator`, altura 64 px (< 1024) / 72 px.
- Logo (`logo.png`, 28 px / 34 px) dentro do `BrandHomeLink` (§21.1, feature 010): `/` sem sessão, `/app` com sessão. Com sessão, "Entrar" vira "Abrir o app" (§21.2).
- `nav aria-label="Principal"`: "Planos" (`#planos`, só ≥ 600 px) · "Entrar" (`/entrar`, link de
  texto 650, alvo 44 px) · "Criar conta" (`/cadastro`, `primary` `sm` 44 px).
- < 600 px "Planos" sai do cabeçalho (não cabe com logo + 2 ações em 360 px) e reaparece como
  `tertiary` "Ver planos e preços" (`ArrowDown`) logo abaixo dos CTAs do hero.

### 14.3 LandingHero

- Selo (`primary-soft`/`primary`, `Smartphone` 16) "Ponto eletrônico no celular".
- `h1` 32/40 (< 1024) · 48/56 (≥ 1024), 750, `tracking-tight`: "Registre o ponto em dois toques,
  *até sem internet.*" (trecho final em `brand-green`).
- Lead 17/26 · 19/30 `text-muted`, máx. 52ch.
- CTAs `lg` (56 px): `primary` "Criar conta grátis" → `/cadastro`; `secondary` "Já tenho conta" →
  `/entrar`. Empilhados e `w-full` < 600; lado a lado ≥ 600.
- Fatos (`ul`, `CircleCheck` `success` 16 + `body-sm` muted): "Plano Grátis sem vencimento" ·
  "Instala na tela inicial".
- ≥ 1024: grade `1.15fr .85fr`, texto à esquerda, prévia à direita, centralizados verticalmente.

### 14.4 ProductPreview (decorativo)

`div aria-hidden="true"` — sem foco, sem botões reais (usar `span`, nunca `button`). Moldura
`surface` `rounded-[32px]` `shadow-lg` 300 px (340 ≥ 1024) com: painel do relógio (§2, data/hora
fixas), botão de ponto reduzido (124 / 148 px, anel em 50 %) e pílula de fila offline. Atrás, forma
de folha em `primary-soft` girada −8°. Nenhuma animação (o halo pulsante **não** é usado aqui).

### 14.5 FeatureGrid ("Como funciona")

Rótulo `section-t` + `h2` "O ponto do dia a dia, sem papel". `ul` de 4 cartões (`card` p-4/p-5):
ícone em quadrado 48 px `primary-soft`/`primary` (24 px) + `h3` `title-sm` 700 + texto 15/22 muted.
Grade: 1 coluna < 600 · 2 colunas ≥ 600 · 4 colunas ≥ 1024 (ícone em cima).

| Ícone | Título | Texto |
|---|---|---|
| `Clock` | Ponto em dois toques | Entrada, saída e intervalos pelo celular. Histórico e saldo de horas do mês sempre à mão. |
| `CloudOff` | Funciona sem internet | Sem sinal, a marcação fica guardada no aparelho e é enviada quando a conexão voltar. |
| `Lock` | Marcações que não se alteram | Cada marcação recebe um NSR sequencial da empresa. Esquecimentos viram solicitações para aprovação. |
| `ShieldCheck` | Equipes com gerentes | Jornada por cargo, semanal ou por períodos. Gerentes acompanham a equipe e aprovam ajustes. |

Abaixo, linha de fatos curtos: `UserPlus` "Convites por link" · `Building2` "Uma conta, várias
empresas" · `Download` "Celular ou computador".

### 14.6 PricingSection (`#planos`)

Faixa `bg-surface` com bordas `separator` em cima e embaixo; cartões em `bg` sem sombra (contraste
com a faixa). Cabeçalho centralizado: `section-t` "Planos" + `h2` "Comece grátis e cresça quando
precisar" + "Preço por empresa, com limite de equipes, colaboradores e cargos."

- **Seletor**: `BillingPeriodToggle` (§13.6) idêntico — `role="radiogroup"`
  `aria-label="Periodicidade dos preços"`, roving tabindex, setas movem e selecionam, `Space` marca,
  `Check` antes do rótulo selecionado, selo "economize até 25%" em "Anual". Centralizado, máx. 400
  px. Valor inicial "Mensal"; opcional `?periodo=anual` com `replace`.
- **Anúncio**: um único `p.sr-only aria-live="polite"` recebe "Mostrando preços anuais." /
  "Mostrando preços mensais." na troca (vazio no carregamento). Os cartões não são live regions.
- **Cartões** (`PlanCard` com `variant="public"`): mesma anatomia de §13.7, sem selo "Plano atual"
  e sem `current`. Linha `eq` sempre presente para alinhar alturas:

| Plano | Mensal | Anual | Linha `eq` (mensal · anual) | Limites |
|---|---|---|---|---|
| Grátis | R$ 0 sem cobrança | igual | "Sem vencimento" | 10 colaboradores · `Ban` Sem equipes · 3 cargos |
| Equipe | R$ 39,90/mês | R$ 399,00/ano | "ou R$ 399,00 no anual" · "equivale a R$ 33,25/mês" + selo economize 16,7% | 30 · 5 equipes · 10 cargos |
| Empresa | R$ 99,90/mês | R$ 959,00/ano | "ou R$ 959,00 no anual" · "equivale a R$ 79,92/mês" + selo economize 20% | 100 · 15 equipes · 25 cargos |
| Ilimitado | R$ 249,90/mês | R$ 2.249,00/ano | "ou R$ 2.249,00 no anual" · "equivale a R$ 187,42/mês" + selo economize 25% | `Infinity` ilimitados (3 linhas) |

- **Ação**: Grátis `primary` "Criar conta grátis"; pagos `secondary` "Criar conta"; todos `a` →
  `/cadastro`, `w-full` 48 px, `aria-label` com o plano ("Criar conta — plano Equipe"; o texto
  visível vem primeiro, WCAG 2.5.3). **Substituído pela feature 006 (§16.1)**: os planos pagos
  passam a "Contratar" → `/cadastro?plano=<code>&periodo=<mensal|anual>`.
- **Nota** (`Info` `primary` + `body-sm` muted) abaixo da grade: "Toda empresa começa no plano
  Grátis. Quem é responsável pela empresa troca de plano quando quiser, pelo próprio app, em
  Empresa › Plano."
- Grade: igual a §13.7 (1 coluna < 1024; 4 colunas ≥ 1024, ações alinhadas embaixo).

### 14.7 FinalCta

Cartão `bg-brand-navy` `rounded-xl` (sólido), `text-on-dark`, folha `brand-leaf` 8 % no canto;
classe `on-dark` (foco `#FDBA74`). `h2` "Comece hoje, no plano Grátis" + "Em poucos minutos sua
equipe registra o primeiro ponto." (`text-on-dark-muted`). `ol` de 3 passos com número em círculo
`brand-leaf`/`brand-navy` 28 px (`aria-hidden`; a ordem vem do `ol`):
1. **Crie sua conta** — Com o Google ou com e-mail e senha.
2. **Crie a empresa e os cargos** — Defina a jornada de cada cargo: semanal ou por períodos.
3. **Convide a equipe por link** — Cada pessoa entra com a própria conta e pode participar de mais
   de uma empresa.

Botões `lg`: **`light`** (fundo `surface`, texto `primary`, hover `primary-soft`) "Criar conta
grátis" e **`outline-dark`** (transparente, texto branco, borda branco 70 %) "Já tenho conta".
≥ 1024: duas colunas (título + botões | passos).

### 14.8 LandingFooter

`footer bg-surface border-t`: logo 28 px (`alt="Pontua"`), `nav aria-label="Rodapé"` (Planos ·
Entrar · Criar conta, links 44 px muted) e `small` "© 2026 Pontua · Ponto eletrônico para
celular". Empilhado < 1024; uma linha ≥ 1024.

### 14.9 Acessibilidade e contraste

Pares novos (demais herdados de `tokens.css`): `primary` sobre `surface` (botão `light`) 7,84:1;
branco sobre `brand-navy` 14,43:1; `text-on-dark-muted` sobre `brand-navy` 9,52:1; `brand-navy`
sobre `brand-leaf` (números dos passos) 8,21:1; borda do `outline-dark` sobre navy 7,71:1;
`brand-green` no título 4,57:1 sobre `bg` (passa AA mesmo como texto normal; usado só em 32 px+). Todos os alvos ≥ 44 px; foco visível em
todos os links/botões (laranja no claro, `#FDBA74` no navy); hierarquia `h1` → `h2` por seção →
`h3` por cartão; nenhuma informação só por cor (economia sempre escrita, preços com sufixo).

## 15. Pagamento — feature 005

> **Atualizada pela [§19](#19-pagamento--feature-008) (feature 008):** cartão (§15.4), "Abrir boleto"
> e "Ver fatura" (§15.4, §15.7), códigos de erro (§15.5) e a nota de privacidade (§15.2) foram
> substituídos; nada mais abre página externa. Picker, bloqueio e blocos da página continuam valendo
> com os ajustes da §19.

Tarefa T004 da feature [`005-pagamento-asaas`](../../specs/005-pagamento-asaas/spec.md) (US1, US3,
US4, US5) · contratos [`ui-routes.md`](../../specs/005-pagamento-asaas/contracts/ui-routes.md)
(fonte da verdade das telas) e [`api.md`](../../specs/005-pagamento-asaas/contracts/api.md)
(mensagens e códigos) · mockup [`screens/payment.html`](./screens/payment.html) (360 e 1280 px) ·
contraste e foco em [`REVIEW.md`](./REVIEW.md#feature-005--revisão-de-contraste-e-foco-t005).

A direção continua **Expediente**. **Nenhum token novo**: tudo recombina cores e componentes já
validados (§0, §7, §8, §13). Ícones novos do lucide: `QrCode`, `Barcode`, `ExternalLink`,
`Receipt`, `FileText` (os demais já existem: `CreditCard`, `Lock`, `ShieldCheck`, `Hourglass`,
`Copy`, `Pencil`, `FlaskConical`). Textos no namespace i18n novo `pagamento` (e ajustes em
`plano`, `ponto`, `empresa`). **Nenhum campo de cartão existe no Pontua**: o cartão é digitado
só na fatura do Asaas, aberta em nova aba (FR-023). **Atualização (§18):** a fatura do cartão
passa a abrir na mesma aba, depois de um aviso, com retorno automático para `/pagamento/retorno`.

### 15.0 Decisões visuais

| Decisão | Motivo |
|---|---|
| Aviso "Ambiente de testes" = mesma faixa `primary-soft` + `FlaskConical` da §13.1 | substitui o aviso simulado no mesmo lugar; informativo, não erro (FR-021) |
| "Aguardando pagamento" = `warning` + `Hourglass` (selo e caixa de espera) | mesma semântica de "Pendente": algo que ainda vai acontecer. **Sem spinner** girando por minutos (movimento contínuo); a frase diz que a tela se atualiza sozinha |
| "Paga" = `success` + `CircleCheck`; "Vencida"/"Recusada" = `danger` + `CircleAlert`/`CircleX`; "Cancelada"/"Estornada" = `neutral` + `Ban`/`Undo2` | reaproveita a semântica dos selos de marcação (DIRECTION §2) |
| Bloqueio da empresa = `Notice danger` grande com `Lock` | é a única situação em que **ninguém** marca ponto; precisa ser lido antes de tudo, mas sem cor nova |
| Meios de pagamento = cartões de opção (radio) com ícone em quadrado `primary-soft`, não `SegmentedControl` | cada meio precisa de uma explicação curta (prazo de confirmação); três rótulos + descrições não cabem num segmentado de 360 px |
| Botão de ponto bloqueado = aparência "Aguarde" da §2.2 (`surface-2` + borda `border`) com `Lock` | já conhecido pelo colaborador como "não dá agora"; o texto diz o porquê |
| QR code sobre `surface` com 16 px de margem branca, 200 px (232 px ≥ 1024) | leitores de QR precisam da zona de silêncio; preto/branco 21:1 |
| No celular, "Copiar código PIX" vem **antes** do QR; no computador, QR à esquerda | quem paga pelo mesmo celular não consegue escanear a própria tela (PIX Copia e Cola é o caminho principal no 360 px) |
| Cobrança de **renovação ainda não vencida** = aviso discreto; cobrança de **troca** pendente ou renovação **vencida** = bloco "Cobrança pendente" | evita dois blocos para a mesma cobrança; o bloco só aparece quando exige ação |
| Estado "confirmado" dentro do modal, com "Concluir" | o momento do pagamento confirmado merece um fim claro; a empresa é recarregada **na confirmação** (limites valem na hora), o modal fecha no "Concluir"/`Esc`/`X` |

Formatação: valores como na §13.0 (`Intl.NumberFormat` BRL); datas `DD/MM/AAAA` sem conversão de
fuso; validade do PIX `DD/MM/AAAA às HH:mm`; linha digitável e código PIX em fonte mono
(`--pt-font-mono`) `body-sm`, `overflow-wrap: anywhere` (nunca truncados).

Rótulos de dados da API (`pagamento.*`):

| Campo | Valor → texto |
|---|---|
| `method` | `pix` "PIX" · `boleto` "Boleto" · `creditCard` "Cartão de crédito" |
| `kind` | `contract` "Contratação" · `change` "Troca de plano" · `renewal` "Renovação" |
| `status` | `pending` [`Hourglass` Aguardando pagamento · `warning`] · `confirmed` [`CircleCheck` Paga · `success`] · `overdue` [`CircleAlert` Vencida · `danger`] · `canceled` [`Ban` Cancelada · `neutral`] · `refunded` [`Undo2` Estornada · `neutral`] · `declined` [`CircleX` Recusada · `danger`] |

### 15.1 TestEnvironmentNotice (faixa "Ambiente de testes")

| Parte | Especificação |
|---|---|
| Quando | `overview.paymentMode === "sandbox"`. `simulated` → mantém o `SimulatedPaymentNotice` da §13.1; `production` → nada |
| Onde | igual à §13.1: primeiro bloco de `/empresa/plano` (todos os papéis) e no `PlanChangeModal` acima do rodapé (passos 1, 3 e 4) |
| Visual | `simnote` (§13.1): `FlaskConical` 20 px `text-primary` + `body-sm`: "**Ambiente de testes:** nenhuma cobrança real é feita." |
| A11y | `role="note"`; não dispensável; não aparece offline |

Sugestão de implementação: um único `PaymentModeNotice mode={paymentMode}` com as duas frases.

### 15.2 BillingProfileForm

Props: `initial?: BillingProfileInfo`, `defaultEmail` (e-mail do responsável), `onSaved`,
`submitLabel` ("Continuar" no modal de troca · "Salvar dados" na edição).

| Campo | Especificação |
|---|---|
| **Nome ou razão social** | `TextField` (§7.1), `autocomplete="name"`, 2–120 caracteres. Ajuda: "Como deve aparecer na cobrança." |
| **CPF ou CNPJ** | `inputmode="numeric"`, `autocomplete="off"`, máscara aplicada enquanto digita pela quantidade de dígitos: até 11 → `000.000.000-00`; 12 a 14 → `00.000.000/0000-00` (colar com ou sem máscara funciona). Ajuda dinâmica (`aria-describedby`, **sem** `aria-live`): vazio "CPF para pessoa física, CNPJ para empresa." · 11 dígitos "CPF." · 14 dígitos "CNPJ." Validação local dos dígitos verificadores ao sair do campo: "CPF ou CNPJ inválido." |
| **E-mail de cobrança** | `type="email"`, `autocomplete="email"`, pré-preenchido com o e-mail do responsável. Ajuda: "As cobranças e os boletos também chegam neste e-mail." Erro: "Informe um e-mail válido." |
| Nota de privacidade | `caption text-muted` com `Lock` 16: "Usados só para emitir as cobranças no Asaas. O documento aparece mascarado no Pontua." |

- **Edição** (bloco "Dados de cobrança" › "Editar"): nome e e-mail vêm preenchidos; o documento
  **não** volta da API, então o campo fica vazio e obrigatório com ajuda "Atual: 12.\*\*\*.\*\*\*/0001-\*\*.
  Por segurança, digite o CPF ou CNPJ de novo para salvar." (se a API passar a aceitar `cpfCnpj`
  vazio para "manter", o campo vira opcional — decisão do contrato).
  **Decisão do contrato da 005 (registrada na T044):** a API aceita `cpfCnpj` vazio na edição, então o
  campo é **opcional** (marcado "opcional") e a ajuda é "Atual: 12.\*\*\*.\*\*\*/0001-\*\*. Deixe em
  branco para manter."
- **Estados**: padrão · foco (anel §0 em cada campo) · erro por campo (§7.1: borda 2 px `danger`,
  `CircleAlert` + mensagem, `aria-invalid`; no envio, foco no primeiro campo com erro) · carregando
  (botão "Salvando…" + `LoaderCircle`, campos `readonly`, `aria-busy` no formulário) ·
  desabilitado (offline: botão `aria-disabled` + "Disponível com conexão").
- **Erros da API**: 400 com campo (`cpfCnpj`, `email`, inclusive a descrição do Asaas) → erro no
  campo; 503 `payment_gateway_unavailable` → `Notice danger role="alert"` acima do rodapé com a
  mensagem da API e o botão vira "Tentar de novo".
- Sucesso na edição: toast "Dados de cobrança salvos.", modal fecha, foco volta ao "Editar".

### 15.3 PaymentMethodPicker

Props: `value: PaymentMethod | null`, `onChange`, `name` (para o rótulo do grupo), `disabled?`.

| Parte | Especificação |
|---|---|
| Estrutura | `div role="radiogroup" aria-labelledby` → `legend`/título "Forma de pagamento"; 3 opções `role="radio"` + `aria-checked` (ou `input type="radio"` nativo visualmente oculto dentro de `label` — preferível) |
| Opção | cartão de largura total, mín. 72 px, `rounded-lg`, `surface`, borda 1 px **`border`** (controle: ≥ 3:1, não `separator`), padding 12/14: quadrado 40 px `primary-soft`/`primary` com ícone 24 px + título `body` 650 + descrição `body-sm text-muted` + círculo de rádio 22 px à direita |
| Conteúdo | `QrCode` **PIX** — "Confirmação em instantes." · `Barcode` **Boleto** — "Confirmação em até 3 dias úteis." · `CreditCard` **Cartão de crédito** — "Renovações cobradas automaticamente." |
| Selecionada | borda 2 px `primary` (padding −1 px para não pular) + fundo `primary-soft` + círculo cheio `primary` com miolo branco — três pistas além da cor (borda, preenchimento do rádio, `aria-checked`) |
| Hover / pressionado | `surface-2` / `surface-3` |
| Foco | anel §0 em volta do cartão (`focus` sobre `bg`/`surface` ≥ 4,77) |
| Teclado | roving tabindex; `←`/`↑`/`→`/`↓` movem **e** selecionam (circular); `Space` marca |
| Valor inicial | `subscription.paymentMethod` quando existir; senão **PIX** (o mais rápido) |
| Desabilitado | offline ou enquanto a cobrança é gerada: opções `aria-disabled`, borda `separator`, texto `text-muted` (o motivo aparece no rodapé) |
| Rodapé do grupo | `caption text-muted`: "O mesmo meio será usado nas renovações. Dá para trocar depois em Plano." |

Uso 2: **"Alterar"** o meio das renovações (`PUT plan/payment-method`) — modal "Meio de pagamento
das renovações" com o picker, `caption` "Vale a partir da próxima cobrança de renovação, inclusive
a que estiver em aberto." e rodapé "Cancelar" · `primary` "Salvar" ("Salvando…"). Sucesso: toast
"Meio de pagamento alterado.", foco volta a "Alterar". Permitido no bloqueio.

### 15.4 PaymentInstructions

Props: `payment: PaymentDetailInfo`, `onConfirmed`. Título `h3` por meio; valor em destaque
(`title-lg` 750 `tabular-nums`) + `caption` "Equipe mensal · vence em 06/12/2026".

**PIX** (`payment.pix`)
- `img` do QR (`qrCodeImage`) 200 px (232 px ≥ 1024) sobre `surface` com margem branca de 16 px e
  borda `separator`; `alt="QR code PIX para pagar R$ 39,90"`.
- Código em caixa `surface-2` `rounded-md` padding 10/12, mono, quebra em qualquer ponto; rótulo
  `label` "Código PIX (Copia e Cola)".
- `primary` `Copy` **"Copiar código PIX"** (`w-full` < 1024) → `navigator.clipboard`; toast
  "Código copiado." Falha da área de transferência: toast `danger` "Não foi possível copiar.
  Selecione o código e copie." e o código fica selecionado.
- Validade `body-sm`: `Clock` 16 + "Válido até 04/12/2026 às 23:59."
- Ordem: < 1024 valor → botão copiar → código → QR (com `caption` "Para pagar de outro aparelho,
  escaneie o QR code.") → validade. ≥ 1024: o modal deste passo usa **640 px** (como o
  ScheduleEditor, §8.1); QR à esquerda, valor/botão/código/validade à direita.

**Boleto** (`payment.boleto`)
- Rótulo "Linha digitável" + caixa mono (como o código PIX).
- `primary` `Copy` **"Copiar"** (`aria-label` "Copiar linha digitável") → toast "Linha digitável
  copiada." · `secondary` `FileText` **"Abrir boleto (PDF)"** (`a target="_blank" rel="noopener"`,
  `ExternalLink` 16 depois do texto, `sr-only` "(abre em nova aba)").
- `body-sm`: `Calendar` 16 + "Vence em 06/12/2026." + `caption text-muted` "Depois de pago, o banco
  leva até 3 dias úteis para confirmar. O plano muda quando o pagamento for confirmado."

**Cartão de crédito** (`invoiceUrl`) — **substituído pela §18.1** (botão abre o aviso da §18.2 e
a fatura abre na mesma aba, com retorno automático para `/pagamento/retorno`). Texto original:
- `Notice info` com `ShieldCheck`: "**Você vai digitar o cartão no ambiente seguro do Asaas.** O
  Pontua não vê nem guarda os dados do cartão."
- `primary` `CreditCard` **"Pagar com cartão"** (link `target="_blank" rel="noopener"`, `ExternalLink`
  16 depois do texto, nome acessível "Pagar com cartão (abre em nova aba)").
- `caption text-muted`: "Depois de pagar, volte para esta aba. As renovações serão cobradas
  automaticamente neste cartão."

**Estado vivo** (`PaymentStatusLive`, comum aos três; logo abaixo das instruções):
`div role="status" aria-live="polite"`, um só texto por vez.

| Estado | Visual | Texto |
|---|---|---|
| Aguardando | caixa `warning-soft` `rounded-md` padding 12/14, `Hourglass` 20 `warning` (estático) | "**Aguardando pagamento…**" + `caption` "Esta tela se atualiza sozinha. Pode fechar: a cobrança continua em Plano › Cobrança pendente." |
| Confirmado | o título do modal vira "Pagamento confirmado" e o corpo é substituído: círculo 72 px `success-soft`/`success` com `CircleCheck` 40 + `body` 700 "Plano alterado para Equipe." + `body-sm text-muted` "Os limites novos já valem: até 5 equipes, 30 colaboradores e 10 cargos." + `caption` "Vigência até 03/01/2027." | anúncio: "Pagamento confirmado. Plano alterado para Equipe." |
| Vencida/cancelada enquanto aberto | `Notice danger` | "Esta cobrança não vale mais. Gere uma nova para continuar." + "Gerar nova cobrança" (volta ao passo 3) |

- Consulta `GET payments/{id}` a cada **5 s** só com o modal aberto e a aba visível
  (`document.visibilityState`); pausa offline e retoma ao voltar. Não anuncia a cada consulta.
- Confirmado: recarrega `PlanOverview` e a empresa ativa **na hora**; o foco vai para "Concluir"
  (`primary`, único botão do rodapé). Fechar → foco no título "Seu plano".
- Carregando as instruções: skeleton (QR 200 px + 2 linhas) com `aria-busy` e "Gerando
  cobrança…" oculto.

### 15.5 PlanChangeModal — fluxo em passos (substitui §13.9 A quando há cobrança)

Radix Dialog (§8.1). Indicador acima do título: `caption text-muted` "Passo 2 de 4" (o total é 3
quando `billingProfileComplete = true`) — também no `Dialog.Description`. Trocar de passo move o
foco para o `h2` do passo (`tabIndex=-1`). "Voltar" (`tertiary`, `ChevronLeft`) nos passos 2 e 3.

| Passo | Título | Conteúdo | Rodapé |
|---|---|---|---|
| 1. Resumo | "Fazer upgrade para o plano Empresa" (§13.9) | `dl` da §13.9, com **Quando vale** "Assim que o pagamento for confirmado" + `caption` "vigência de 1 mês a partir da confirmação" (anual: "de 12 meses"); ganho; avisos (abaixo); `TestEnvironmentNotice` | "Cancelar" · `primary` "Continuar" (foco inicial) |
| 2. Dados de cobrança (só se `billingProfileComplete = false`) | "Dados de cobrança" | `BillingProfileForm` + `caption` "Pedimos só uma vez." | "Voltar" · `primary` "Continuar" ("Salvando…") |
| 3. Forma de pagamento | "Como você quer pagar?" | resumo de 1 linha `body-sm` ("Empresa mensal · R$ 99,90") + `PaymentMethodPicker` | "Voltar" · `primary` "Continuar para pagamento" ("Gerando cobrança…", `aria-busy`; `X`/`Esc` desabilitados) |
| 4. Pagamento | "Pague com PIX" / "Pague com boleto" / "Pague com cartão de crédito" | `PaymentInstructions` + estado vivo + `TestEnvironmentNotice` | `secondary` "Fechar" (a cobrança fica pendente) · no confirmado só `primary` "Concluir" |

Avisos do passo 1 (`Notice`, na ordem):
- Cobrança de troca pendente (`overview.pendingPayment.kind ∈ {contract, change}`): `Notice warning`
  `TriangleAlert` "**A cobrança pendente de {plano} será cancelada.**" — `{plano}` = nome +
  periodicidade em minúscula ("Equipe mensal"). Sem botão extra: "Continuar" já aceita.
- Troca agendada: "A mudança agendada para Grátis será cancelada." (§13.9).
- Sem pagamento imediato (agendamento, Grátis) o modal segue a §13.9 B/C: um passo só,
  "Confirmar".

Respostas de `POST plan/change` (passo 3):

| Resposta | Comportamento |
|---|---|
| `202 pending` | vai ao passo 4 com `payment` (pede `GET payments/{id}` para `pix`/`boleto`) |
| `200 applied` (simulado aprovando) | estado confirmado direto |
| `422 billing_profile_required` | volta ao passo 2 com `Notice danger` "Informe os dados de cobrança antes de contratar." |
| `422 payment_declined` | fica no passo 3; `Notice danger role="alert"` acima do rodapé: "**Pagamento não aprovado. Tente novamente.**" + "Seu plano continua Equipe." O `primary` vira **"Tentar de novo"** (`RefreshCw`) |
| `503 payment_gateway_unavailable` | fica no passo 3; `Notice danger role="alert"`: "**Não foi possível falar com o serviço de pagamento. Tente de novo em instantes.**" + "Nada foi cobrado e seu plano não mudou." O `primary` vira **"Tentar de novo"** |
| `422 company_blocked` (destino pago no bloqueio) | não deveria ocorrer (só o Grátis é selecionável); se ocorrer, `Notice danger` com a mensagem |

Fechar no passo 4 (`X`, `Esc`, "Fechar"): sem confirmação; toast `info` "A cobrança continua
pendente. Você pode pagar em Plano › Cobrança pendente." e o bloco aparece na página.

### 15.6 PlanPage (👑) — blocos novos

Ordem: `PageHeader` → `PaymentModeNotice` → **aviso de renovação** → **Seu plano** (+ meio das
renovações) → **Cobrança pendente** → **Dados de cobrança** → "Escolha o plano" + grade →
**Cobranças** → Histórico de trocas. ≥ 1024: "Cobrança pendente" e "Dados de cobrança" lado a
lado (`grid-cols-2`); os demais em largura total.

| Bloco | Especificação |
|---|---|
| Aviso de renovação (`pendingPayment.kind = renewal`, `status = pending`) | `Notice info` discreto com `CalendarClock`: "Sua renovação de R$ 39,90 vence em 10/12." + `secondary sm` "Pagar" (abre o modal direto no passo 4). Cartão de crédito: "Sua renovação de R$ 39,90 será cobrada no cartão em 10/12." sem botão. Mesmo aviso em `/empresa` (abaixo do `PageHeader`) |
| Seu plano + meio | nova linha abaixo da vigência: `CreditCard`/`QrCode`/`Barcode` 16 + "Renovação por PIX" + `secondary sm` `Pencil` "Alterar" (`aria-label` "Alterar o meio de pagamento das renovações"). Grátis: linha omitida |
| Cobrança pendente (troca pendente ou renovação vencida) | `section.card` `h2` "Cobrança pendente" + selo de situação à direita; `dl`: **Plano** "Empresa mensal" · **Valor** "R$ 99,90" · **Vencimento** "06/12/2026" · **Meio** "Boleto". Ações: `primary` "Pagar" (passo 4 com as instruções) e, só para `kind ≠ renewal`, `tertiary` "Cancelar cobrança" (`POST payments/{id}/cancel`; confirmação curta `ConfirmModal` "Cancelar a cobrança de Empresa mensal?" → toast "Cobrança cancelada."). **Vencida com a empresa bloqueada**: o bloco sobe para logo abaixo do `PageHeader`, ganha `Notice danger` com `Lock` no topo ("A empresa está bloqueada por falta de pagamento. Pague esta cobrança ou mude para o plano Grátis.") e as ações "Pagar" · `secondary` "Mudar para o Grátis". Sem borda colorida grossa (DIRECTION §1): o selo "Vencida" e o aviso carregam o estado |
| Dados de cobrança | `section.card` `h2` "Dados de cobrança" + `secondary sm` `Pencil` "Editar" (`aria-label` "Editar dados de cobrança"); `dl`: **Nome** · **CPF/CNPJ** `cpfCnpjMasked` (`tabular-nums`) · **E-mail**. Sem perfil: texto "Nenhum dado de cobrança ainda. Eles são pedidos na primeira contratação." e botão "Informar dados" |
| Cobranças | divulgação igual à §13.8 (56 px, `Receipt` + "Cobranças" + `ChevronDown`, `aria-expanded`/`aria-controls`), fechada por padrão; abre `PaymentsList` |

Não responsável: nada disso aparece (FR-018) — só o `PaymentModeNotice`, "Plano da empresa" sem
valores de cobrança e a explicação da §13.8.

### 15.7 PaymentsList

Props: `payments: PaymentInfo[]`, `onPay(paymentId)`. `GET payments` ao abrir a divulgação.

| Parte | Especificação |
|---|---|
| Linha (`li`, ≥ 64 px, padding 12/16, separador) | título `body` 650 "{kind} · {plano} {periodicidade}" ("Renovação · Equipe mensal") + legenda `caption text-muted` por situação: pendente/vencida "Vence em 03/12/2026 · PIX" · paga "Paga em 02/11/2026 · Cartão de crédito" · cancelada "Cancelada · Boleto" · estornada "Estornada · PIX" · recusada "Recusada em 02/11/2026 · Cartão de crédito" + `failureReason` se vier |
| Direita | valor `tabular-nums` 650 + selo de situação (§15.0) |
| Ação da linha | pendente/vencida: `secondary sm` "Pagar" (abre passo 4) · demais com `invoiceUrl`: link `tertiary sm` "Ver fatura" + `ExternalLink` 16, nome acessível "Ver fatura de 02/11/2026 (abre em nova aba)". < 1024 a ação fica numa segunda linha alinhada à esquerda do texto; ≥ 1024 à direita do selo |
| Ordem | mais recentes primeiro (API); máx. 50, sem paginação |
| Vazio | `caption` dentro do cartão: "Nenhuma cobrança ainda." |
| Carregando / erro | skeleton de 3 linhas · `ErrorState` compacto com "Tentar de novo" |
| A11y | `ul aria-label="Cobranças"`; situação sempre escrita (nunca só cor) |

### 15.8 CompanyBlockedBanner

Quando `company.plan.blocked === true`. Topo do conteúdo de **todas** as telas da empresa (logo
abaixo da `OfflineBanner`/TopBar, antes do `PageHeader`); **não** é fixo ao rolar. Em
`/empresa/plano` o banner não aparece: o bloco "Cobrança pendente" (Vencida) vai para o topo com as
mesmas ações.

| Parte | 👑 Responsável | 👤 Demais (gerente, membro) |
|---|---|---|
| Visual | `Notice danger` largo: `rounded-card`, padding 14/16, `Lock` 24 `danger` | igual |
| Título (`body` 700) | "A empresa está bloqueada por falta de pagamento." | "A empresa está bloqueada por falta de pagamento." |
| Detalhe (`body-sm`) | "Renovação do plano Equipe de **R$ 39,90** vencida em **03/12/2026**. Ninguém registra ponto nem cadastra nada novo até o pagamento." | "Fale com o responsável pela empresa." + `caption` "Enquanto isso, não é possível registrar ponto. O histórico continua disponível." |
| Ações | `primary` "Pagar agora" (`a` → `/empresa/plano`, abre o passo 4) · `secondary` "Mudar para o Grátis" (abre o `PlanChangeModal` com o Grátis). Empilhadas `w-full` < 1024; lado a lado ≥ 1024 | nenhuma |
| A11y | `role="alert"` na **primeira** exibição da sessão (`sessionStorage` por empresa), depois `role="status"`; `Lock` `aria-hidden` | igual |

Estados: carregando — não renderiza até a empresa carregar; offline — continua visível com os dados
em cache, "Pagar agora" `aria-disabled` + "Disponível com conexão".

### 15.9 Bloqueio nas telas

| Tela | Especificação |
|---|---|
| Ponto (`/` · `PunchButton`) | estado novo **Bloqueado**: aparência "Aguarde" da §2.2 (`surface-2`, borda `border`, texto `text`), `Lock` 40 + "Ponto bloqueado" + `caption` "Empresa com pagamento pendente"; `aria-disabled="true"` + `aria-describedby` → motivo visível abaixo (`punchhint`, `body-sm text-text`): "Não é possível registrar ponto: a empresa está bloqueada por falta de pagamento." (o banner acima já diz o que fazer para cada papel) Toque não abre confirmação e **nada vai para a fila offline**; anel de progresso some. O `ClockPanel` e a lista do dia continuam |
| Ponto offline com bloqueio conhecido | igual (o `blocked` vem do cache da empresa) |
| Fila offline (`company_blocked`) | `Notice danger role="alert"` abaixo do botão (§9.3): "**Uma marcação feita sem conexão não foi enviada.**" + "25/11 às 13:02 — empresa bloqueada por falta de pagamento." + "Entendi"; na lista do dia, a linha ganha o selo [`CircleX` Não enviado: empresa bloqueada · `danger`] (bolinha `bad`) até "Entendi" |
| Ações de criação (Nova equipe, Novo cargo, Gerar convite, Incluir marcação, Aprovar/Rejeitar, Reativar, Transferir…) | visíveis com `aria-disabled` + `aria-describedby` → `caption text-muted` "Indisponível: a empresa está bloqueada por falta de pagamento." (padrão `head-act` da §13.12). Resposta `422 company_blocked` (corrida) → `Notice danger role="alert"` em linha com a `mensagem` da API |
| Ações permitidas | Desativar membro, Excluir equipe, Excluir/Arquivar cargo, Revogar convite seguem **habilitadas** para o 👑 — sem aviso extra |
| `PlanPage` no bloqueio | um único `Notice danger` com `Lock` acima da grade: "Com a empresa bloqueada, só dá para mudar para o Grátis. Pague a cobrança vencida para trocar para um plano pago."; botões dos cartões pagos `aria-disabled` + `aria-describedby` → esse aviso (sem repetir o motivo em cada cartão); cartão Grátis: `secondary` `CircleArrowDown` "Mudar para o Grátis" (habilitado). `BillingPeriodToggle` continua |
| `PlanChangeModal` → Grátis no bloqueio | **Dentro dos limites**: título "Mudar para o plano Grátis agora"; `dl` Plano Grátis · Valor "Sem cobrança" · **Quando vale** "Agora — desbloqueia a empresa"; `Notice info` "A cobrança vencida de R$ 39,90 será cancelada e as renovações param. Os dados, as marcações e os membros continuam." Rodapé "Cancelar" · `primary` "Mudar para o Grátis" ("Mudando…"). Sucesso: toast "Plano alterado para Grátis. A empresa foi desbloqueada.", banner some. **Acima dos limites**: estado C da §13.9 (título "Ainda não dá para mudar para o plano Grátis", `gap` com links), mais a linha `caption` "Enquanto isso, você também pode pagar a cobrança vencida." + link "Pagar agora" |

### 15.10 Acessibilidade (Princípio IX)

- Alvos ≥ 44 px: botões 48 px (`sm` 44); opções do picker ≥ 72 px; links "Ver fatura"/"Abrir boleto"
  44 px; divulgação "Cobranças" 56 px.
- Nada só por cor: situação sempre escrita + ícone; meio selecionado = borda + rádio cheio +
  `aria-checked`; bloqueio = título escrito + `Lock`; ponto bloqueado = rótulo "Ponto bloqueado" +
  motivo visível.
- Anúncios: `role="alert"` só em respostas a ação (recusa, serviço indisponível, fila recusada) e
  na primeira exibição do banner; `role="status" aria-live="polite"` no estado vivo do pagamento
  (um texto por mudança, sem repetir a cada consulta); `role="note"` no aviso de ambiente.
- Links que abrem nova aba: ícone `ExternalLink` + "(abre em nova aba)" no nome acessível.
  "Pagar com cartão" deixou de abrir nova aba (§18.1): sem `ExternalLink`, aviso antes de sair.
- QR: `alt` com o valor; o código copiável é a alternativa textual equivalente.
- Movimento: nenhum spinner contínuo na espera; transições de passo sem animação de deslize com
  `prefers-reduced-motion`.
- Privacidade: nenhum campo de cartão; CPF/CNPJ só mascarado na leitura (FR-024); dados de
  pagamento fora do cache offline.

## 16. Cadastro com plano — feature 006

Tarefa T001 da feature [`006-cadastro-plano-pago`](../../specs/006-cadastro-plano-pago/spec.md)
(US1, US2, US3) · rotas em [`ui-routes.md`](../../specs/006-cadastro-plano-pago/contracts/ui-routes.md)
(fonte da verdade da navegação) · decisões em
[`research.md`](../../specs/006-cadastro-plano-pago/research.md) (R-01 a R-08) · mockup
[`screens/signup-plan.html`](./screens/signup-plan.html) (360 e 1280 px) · contraste e foco em
[`REVIEW.md`](./REVIEW.md#feature-006--revisão-de-contraste-e-foco-t002).

A direção continua **Expediente**. **Nenhum token novo e nenhum ícone novo** (todos já estão no
sprite: `CreditCard`, `ArrowLeftRight`, `CircleArrowUp`, `CircleCheck`, `Hourglass`,
`TriangleAlert`, `Building2`, `ChevronRight`, `LoaderCircle`, `CloudOff`, `Crown`). A cobrança é a
da 005: esta seção só especifica **o que muda** quando a pessoa chega pela escolha de um plano na
landing. Tudo o que não está aqui segue §13.9 e §15 sem alteração.

Todos os textos desta seção são os **textos finais em PT-BR** e devem ir para o i18next como
estão. A coluna "Chave sugerida" é só uma sugestão de organização (namespaces já existentes:
`landing`, `auth`, `empresa`, `plano`, `pagamento`, `inicio`); o `react-developer` pode ajustar os
nomes, nunca os textos. `{plan}` = nome do plano ("Equipe", "Empresa", "Ilimitado");
`{period}` = "mensal"/"anual" em minúscula; `{planWithPeriod}` = `plano.planWithPeriod`
("Empresa anual"); `{company}` = nome da empresa.

### 16.0 Decisões visuais

| Decisão | Motivo |
|---|---|
| A escolha do plano aparece como um **cartão com borda 2 px `primary`** (`ChosenPlanCard`), a mesma pista visual de "opção selecionada" do `PaymentMethodPicker` (§15.3) e do `option.sel` | a pessoa reconhece que "isto já está escolhido"; não precisa de cor nova nem de selo inventado |
| **Nenhum indicador global de etapas** ("1 de 3") entre cadastro, empresa e pagamento | o modal já tem "Passo X de Y"; dois contadores diferentes na mesma jornada confundem. A próxima etapa é dita em texto no próprio cartão ("Depois de criar a conta, você cria a empresa e escolhe como pagar.") |
| O pagamento do cadastro é o **mesmo `PlanChangeModal`** da 005, num modo "boas-vindas" (`welcome`) que muda só título, abertura, rodapé e o fim | zero regra de cobrança nova (R-04); os mesmos testes e o mesmo sandbox |
| Abertura do modo boas-vindas com uma linha de conclusão em `success` ("Conta e empresa criadas") | marca o fim do cadastro sem tela extra; o título do passo continua sendo a ação ("Contratar o plano Empresa") |
| `PlanIntentNotice` "pagamento pendente" = caixa `warning-soft` + `Hourglass`; "contratação adiada" = caixa `primary-soft` + `CircleArrowUp` | `warning` já significa "algo que ainda vai acontecer" (selo "Aguardando pagamento"); adiar é só um convite, informativo. `danger` continua reservado ao bloqueio (§15.0) |
| Um aviso por vez no topo: `CompanyBlockedBanner` > pagamento pendente > contratação adiada | nunca empilhar avisos de cobrança acima do botão de ponto (tela mais usada) |
| "Pagar depois" e "Seguir no Grátis" sempre como `tertiary`, nunca escondidos | ninguém fica preso no pagamento (US2); a ação principal continua sendo pagar |

Formatação: preços iguais aos da landing (§14.6, `PUBLIC_PLANS`, FR-015): mensal "R$ 99,90/mês";
anual "R$ 959,00/ano" + "equivale a R$ 79,92/mês". `Intl.NumberFormat` BRL, `tabular-nums`.

### 16.1 Landing — botões dos planos (ajuste da §14.6)

| Parte | Especificação |
|---|---|
| Grátis | sem mudança: `primary` "Criar conta grátis" → `/cadastro` (sem parâmetros) |
| Pagos | `secondary` **"Contratar"** → `/cadastro?plano=<team\|business\|unlimited>&periodo=<mensal\|anual>`; o `href` acompanha o `BillingPeriodToggle` (é um `a` real: funciona sem JS e com "abrir em nova aba") |
| Nome acessível | `aria-label` "Contratar o plano {plan}, {period}" (texto visível primeiro, WCAG 2.5.3); muda junto com a periodicidade, sem anunciar (o anúncio do seletor já existe) |
| Nota abaixo da grade | troca o texto da §14.6 por: "Toda empresa começa no plano Grátis. Ao escolher um plano pago, você cria a conta e a empresa e paga em seguida; o plano vale assim que o pagamento for confirmado." |
| Hero, cabeçalho, chamada final | sem mudança ("Criar conta grátis"/"Criar conta" → `/cadastro`) |

| Chave sugerida | Texto |
|---|---|
| `landing.planCard.contract` | Contratar |
| `landing.planCard.contractLabel` | Contratar o plano {{plan}}, {{period}} |
| `landing.pricing.note` | Toda empresa começa no plano Grátis. Ao escolher um plano pago, você cria a conta e a empresa e paga em seguida; o plano vale assim que o pagamento for confirmado. |

### 16.2 ChosenPlanCard (cadastro e login)

Props: `plan: "team" | "business" | "unlimited"`, `period: "monthly" | "yearly"`,
`context: "register" | "login" | "company"`, `onKeepFree()`, `changeHref?` (omitido em
`company`). Preço vem de `PUBLIC_PLANS`. Renderiza só com intenção válida (`readPlanIntent()`);
sem intenção, nada (a tela fica exatamente como hoje).

**Onde**: `/cadastro` e `/entrar` — dentro do `pub-card`, logo abaixo do `h1` ("Criar conta" /
"Entrar") e **antes** do botão do Google. `/empresas/nova` — variante `company` (§16.3).

| Parte | Especificação |
|---|---|
| Contêiner | `section aria-labelledby` → título; `bg-surface`, borda 2 px `primary`, `rounded-lg`, padding 14/16 (12/14 dentro da borda de 2 px), `flex-col gap-3` |
| Linha principal | quadrado 40 px `primary-soft`/`primary` com `CreditCard` 24 (`aria-hidden`) + bloco de texto |
| Título (`h2`, `caption` 650 `text-muted`, maiúsculas não) | "Plano escolhido" |
| Nome | `title-sm` 700 `text`: "Empresa" |
| Preço | `body-sm` 600 `tabular-nums`: mensal "Mensal · R$ 99,90/mês"; anual "Anual · R$ 959,00/ano" + `caption text-muted` na linha de baixo "equivale a R$ 79,92/mês" |
| Próxima etapa | `caption text-muted`, separada por `border-t separator` (padding-top 10): ver tabela de textos por `context` |
| Ações | `div` `flex flex-wrap gap-2`, alinhadas à esquerda, `-ml-3` para alinhar o texto do botão ao texto do cartão: `tertiary sm` (44 px) `ArrowLeftRight` 16 **"Trocar plano"** (`a` → `changeHref`) · `tertiary sm` **"Seguir no Grátis"** (`button`) |

`changeHref` = `/?periodo=<mensal|anual>#planos` (a landing já lê `?periodo`, §14.6; volta com a
mesma periodicidade). Na landing a escolha antiga continua gravada até a pessoa clicar em outro
plano (que sobrescreve) — nenhum aviso extra.

**Estados**

| Estado | Comportamento |
|---|---|
| Padrão | como acima |
| Hover (ponteiro fino) | só nos botões (§0); o cartão não é clicável |
| Foco | anel §0 nos dois botões (`focus` sobre `surface` 5,18:1) |
| "Seguir no Grátis" | `clearPlanIntent()`; o cartão sai **sem animação**; um `p.sr-only` `role="status"` `aria-live="polite"` (sempre montado na página, fora do cartão) recebe "Plano Grátis selecionado. Você pode contratar outro plano depois, em Empresa › Plano."; o foco vai para o `h1` da página (`tabIndex=-1`) — nunca fica no `body` |
| Carregando | não há: o preço vem do catálogo no cliente. Durante o envio do formulário ("Criando conta…"/"Entrando…") os dois botões ficam `aria-disabled` |
| Erro | não há erro próprio: parâmetro inválido, `free` ou intenção expirada = cartão não aparece, sem mensagem (FR-013). Erros de formulário continuam os da §7.1 |
| Offline | igual ao padrão (o cadastro em si já avisa quando não há conexão) |

**Brand aside (≥ 1024, `aria-hidden`, decorativo)**: com intenção, o painel navy troca título e
lista por: `h2` "Contrate o plano {plan} em três passos." + lista com `CircleCheck` `brand-leaf`:
"Crie sua conta" · "Crie a empresa" · "Pague com PIX, boleto ou cartão". Sem intenção, o texto atual.

**Links entre as telas**: "Já tem conta? **Entrar**" e "Não tem conta? **Criar conta**" preservam
`?plano&periodo` (R-01). No `/entrar` com intenção, o `lead` "Use sua conta para registrar o
ponto." vira "Entre para contratar o plano escolhido."

| Chave sugerida | Texto |
|---|---|
| `auth.chosenPlan.title` | Plano escolhido |
| `auth.chosenPlan.priceMonthly` | Mensal · {{value}}/mês |
| `auth.chosenPlan.priceYearly` | Anual · {{value}}/ano |
| `auth.chosenPlan.equivalent` | equivale a {{value}}/mês |
| `auth.chosenPlan.nextRegister` | Depois de criar a conta, você cria a empresa e escolhe como pagar. O plano vale assim que o pagamento for confirmado. |
| `auth.chosenPlan.nextLogin` | Depois de entrar, você escolhe a empresa e como pagar. |
| `auth.chosenPlan.change` | Trocar plano |
| `auth.chosenPlan.changeLabel` | Trocar plano (volta para a lista de planos) |
| `auth.chosenPlan.keepFree` | Seguir no Grátis |
| `auth.chosenPlan.keptFree` | Plano Grátis selecionado. Você pode contratar outro plano depois, em Empresa › Plano. |
| `auth.login.leadWithPlan` | Entre para contratar o plano escolhido. |
| `auth.brand.planHeadline` | Contrate o plano {{plan}} em três passos. |
| `auth.brand.planStep1` | Crie sua conta |
| `auth.brand.planStep2` | Crie a empresa |
| `auth.brand.planStep3` | Pague com PIX, boleto ou cartão |

### 16.3 `/empresas/nova` com plano escolhido

Com intenção paga (`readPlanIntent()` válida), a tela de criar empresa (welcome.html var. 3) muda
assim; sem intenção, nada muda.

| Parte | Especificação |
|---|---|
| Ordem | `h1` "Criar empresa" → `ChosenPlanCard context="company"` → formulário atual (nome, CNPJ/CPF opcional, fuso, aviso `Crown` do responsável) → botão |
| `ChosenPlanCard` `company` | igual à §16.2, **sem** "Trocar plano" (a landing não existe para quem está logado); texto da próxima etapa: "Depois de criar a empresa, você escolhe como pagar. Até a confirmação, ela usa o plano Grátis." Ação única `tertiary sm` "Seguir no Grátis" |
| Link "Voltar" | omitido com intenção (`/bem-vindo` redirecionaria para `/contratar` e voltaria aqui). Volta a aparecer depois de "Seguir no Grátis" |
| Botão | `primary` `w-full` **"Criar empresa e continuar"** → carregando "Criando empresa…" (`LoaderCircle`, `aria-busy`, campos `readonly`, "Seguir no Grátis" `aria-disabled`) |
| Sucesso | `attachCompany(id)`, seleciona a empresa e `navigate("/empresa/plano?contratar=<code>&periodo=<p>&origem=cadastro", { replace: true })`. **Sem toast** "Empresa criada" (o modal anuncia a conclusão, §16.5) |
| Erro | os de hoje (campo, 409, rede). Sem conexão: botão `aria-disabled` + "Disponível com conexão" |
| Foco | anel §0 em campos, "Seguir no Grátis" e botão; foco inicial no campo "Nome da empresa" |
| Após "Seguir no Grátis" | cartão some, botão volta a "Criar empresa", status sr-only "Plano Grátis selecionado. Você pode contratar outro plano depois, em Empresa › Plano.", foco no `h1` |

| Chave sugerida | Texto |
|---|---|
| `empresa.newWithPlan.next` | Depois de criar a empresa, você escolhe como pagar. Até a confirmação, ela usa o plano Grátis. |
| `empresa.newWithPlan.submit` | Criar empresa e continuar |
| `empresa.newWithPlan.submitting` | Criando empresa… |

### 16.4 `/contratar` — ContractResolverPage

Rota autenticada, sem empresa obrigatória, casca **`bare`** (logo + "Minha conta", sem navegação,
como `/bem-vindo`). Resolve o destino (R-03) e só **mostra** conteúdo em três casos: carregando,
mais de uma empresa e erro.

| Situação | Comportamento |
|---|---|
| Sem intenção válida | `Navigate` `replace` → `/` (sem mensagem) |
| 0 empresas como responsável | `replace` → `/empresas/nova` (§16.3). **Não há tela vazia**: quem só é colaborador vai direto criar a própria empresa (US3-3) |
| 1 empresa | `attachCompany`, seleciona, `replace` → `/empresa/plano?contratar=<code>&periodo=<p>&origem=cadastro` |
| 2+ empresas | lista (abaixo) |
| Plano da empresa ≥ escolhido | a `PlanPage` resolve (FR-012, §16.5 "Já contratado") — a lista não filtra |

**Carregando** (`myCompanies` ainda não chegou): `pub-card` centralizado com `LoadingState` (§10.1):
`LoaderCircle` 32 px `primary` (parado com reduced-motion) + `body` "Preparando a contratação…";
`role="status"` `aria-live="polite"`; nenhum botão.

**Lista (2+ empresas)**

| Parte | Especificação |
|---|---|
| Cabeçalho | `h1` (alinhado à esquerda) "Para qual empresa?" (`tabIndex=-1`, recebe o foco ao montar) + `body text-muted` "Escolha a empresa que vai contratar o plano {planWithPeriod}." |
| Resumo | `ChosenPlanCard context="company"` **sem ações**, texto da próxima etapa "Você escolhe como pagar no próximo passo." |
| Lista | `ul aria-labelledby` → `h2.sr-only` "Empresas de que você é responsável"; cada item é um `a` no estilo `option` de `/bem-vindo` (≥ 88 px, `rounded-lg`, `surface`, borda `separator` + `shadow-sm`): quadrado 48 px `primary-soft`/`primary` com `Building2` 24 · nome `body` 700 · `body-sm text-muted` "Plano atual: Grátis" / "Plano atual: Equipe mensal" · `ChevronRight` à direita |
| Só responsável | lista **apenas** empresas com papel responsável (`isOwner`); as de colaborador não aparecem. Ordem alfabética |
| Situações na linha (texto + ícone, nunca só cor) | já no plano escolhido ou acima: `caption` com `CircleCheck` `success` "Já está no plano {plan} ou acima"; empresa bloqueada: `caption` com `Lock` `danger` "Bloqueada por falta de pagamento" (a `PlanPage` mostra o bloqueio da 005). **Implementação atual (REVIEW T027, D1)**: a listagem `myCompanies` não traz o plano, então a linha mostra só o nome (sem "Plano atual" e sem situações) e é um `button` (seleciona a empresa e grava a intenção antes de navegar); FR-012 e o bloqueio ficam com a `PlanPage`. Voltam quando a API trouxer o plano na listagem |
| Ação | toque/Enter na linha → `attachCompany(id)`, seleciona a empresa e navega como "1 empresa" |
| Rodapé | links `tertiary` (44 px), empilhados: **"Criar outra empresa com este plano"** → `/empresas/nova` · **"Seguir no Grátis"** (`clearPlanIntent()` → `/`, toast `info` "Plano Grátis mantido. Você pode contratar quando quiser em Empresa › Plano.") |
| Foco | anel §0 em cada linha (`focus` sobre `bg` 4,77) e nos links |
| ≥ 1024 | `pub-card` 560 px centralizado, mesma composição |

**Erro ao carregar as empresas**: `ErrorState` (§10.3) "Não foi possível carregar suas empresas." +
`secondary` `RefreshCw` "Tentar de novo"; `role="alert"`.

**Sem conexão** (lista do cache): `Notice offline` `CloudOff` no topo "Sem conexão. A contratação
fica disponível quando a internet voltar."; linhas `aria-disabled="true"` + `aria-describedby` →
aviso, texto `text-muted`, sem `ChevronRight`. "Seguir no Grátis" continua habilitado.

| Chave sugerida | Texto |
|---|---|
| `plano.contract.loading` | Preparando a contratação… |
| `plano.contract.title` | Para qual empresa? |
| `plano.contract.lead` | Escolha a empresa que vai contratar o plano {{planWithPeriod}}. |
| `plano.contract.next` | Você escolhe como pagar no próximo passo. |
| `plano.contract.listLabel` | Empresas de que você é responsável |
| `plano.contract.currentPlan` | Plano atual: {{plan}} |
| `plano.contract.alreadyThere` | Já está no plano {{plan}} ou acima |
| `plano.contract.blocked` | Bloqueada por falta de pagamento |
| `plano.contract.newCompany` | Criar outra empresa com este plano |
| `plano.contract.keepFree` | Seguir no Grátis |
| `plano.contract.keptFree` | Plano Grátis mantido. Você pode contratar quando quiser em Empresa › Plano. |
| `plano.contract.loadError` | Não foi possível carregar suas empresas. |
| `plano.contract.retry` | Tentar de novo |
| `plano.contract.offline` | Sem conexão. A contratação fica disponível quando a internet voltar. |

### 16.5 PlanChangeModal — modo boas-vindas (`origem=cadastro`)

Prop nova `welcome?: boolean` (ligada quando a `PlanPage` lê `origem=cadastro`; os parâmetros saem
da URL depois de lidos, `replace`). A página de fundo é a `PlanPage` normal. Passos, respostas da
API, polling, `TestEnvironmentNotice`, `BillingProfileForm`, `PaymentMethodPicker` e
`PaymentInstructions` são **os da §15.5, sem mudança**; abaixo, só as diferenças.

Empresa recém-criada não tem dados de cobrança → o fluxo tem **4 passos** ("Passo 1 de 4").

| Passo | Diferença no modo boas-vindas |
|---|---|
| 1. Resumo | Acima do indicador "Passo 1 de 4": linha de conclusão `body-sm` 650 `success` com `CircleCheck` 16 — "Conta e empresa criadas". Título **"Contratar o plano {plan}"** (não "Fazer upgrade…"). Depois do `dl` e da linha de ganho: `Notice info` "Enquanto o pagamento não é confirmado, a empresa usa o plano Grátis." Rodapé: `tertiary` **"Pagar depois"** · `primary` "Continuar" (foco inicial em "Continuar") |
| 2. Dados de cobrança | igual (§15.2). Rodapé "Voltar" · "Continuar" |
| 3. Forma de pagamento | igual. Rodapé "Voltar" · "Continuar para pagamento" |
| 3 com recusa (`422 payment_declined`) | `Notice danger role="alert"`: "**Pagamento não aprovado. Tente novamente.**" + "A empresa continua no plano Grátis. Tente outro cartão, outro meio ou pague depois." Rodapé: `tertiary` **"Pagar depois"** · `primary` `RefreshCw` "Tentar de novo" (o picker continua visível acima para trocar o meio) |
| 3 com serviço indisponível (`503`) | `Notice danger role="alert"`: "**Não foi possível falar com o serviço de pagamento. Tente de novo em instantes.**" + "Nada foi cobrado. Você pode começar no plano Grátis e pagar depois." Rodapé: "Pagar depois" · "Tentar de novo" |
| 4. Pagamento (PIX, boleto, cartão) | instruções iguais. Caixa de espera (`role="status"`): "**Aguardando pagamento…**" + "Esta tela se atualiza sozinha. Se preferir, vá para o app: a empresa usa o Grátis até a confirmação, e o aviso na tela inicial traz você de volta a esta cobrança." Rodapé: `secondary` **"Ir para o app"** (no lugar de "Fechar") |
| Confirmado | título "Pagamento confirmado"; corpo (§15.4) com `body` 700 **"Tudo pronto: {company} já está no plano {plan}."** + "Os limites novos já valem: até 15 equipes, 100 colaboradores e 25 cargos." + `caption` "Vigência até 03/12/2027." Anúncio: "Pagamento confirmado. {company} já está no plano {plan}." Rodapé: só `primary` **"Começar a usar"** (foco) |

**Saídas do modal** (todas levam a `/`; a página do plano não fica no histórico — `replace`)

| Como sai | Efeito |
|---|---|
| "Pagar depois", `X` ou `Esc` **antes** de gerar a cobrança (passos 1–3) | `markDeferred()`; `navigate("/", { replace: true })`; **sem toast** — o foco vai para o título do `PlanIntentNotice` "Contratação adiada" (`tabIndex=-1`), que é a confirmação (no celular um toast no topo cobriria justamente esse aviso) |
| "Ir para o app", `X` ou `Esc` **depois** de gerar a cobrança (passo 4) | intenção removida (a cobrança pendente assume, R-05); `navigate("/")`; **sem toast** — foco no título do `PlanIntentNotice` "Pagamento pendente" |
| "Começar a usar", `X` ou `Esc` no confirmado | intenção removida; `navigate("/")`; **sem toast** (o modal já confirmou) |
| Plano da empresa ≥ escolhido (FR-012) | o modal **não abre**; a `PlanPage` aparece com "Seu plano"; toast `info` "{company} já está no plano {plan} ou acima. Nada foi cobrado."; intenção removida |

**Estados comuns**: carregando ("Gerando cobrança…", `aria-busy`) desabilita também "Pagar depois",
`X` e `Esc` (§15.5); foco ao trocar de passo vai para o `h2` do passo; offline → "Continuar"
`aria-disabled` + "Disponível com conexão", "Pagar depois" continua habilitado. A linha "Conta e
empresa criadas" aparece **só no passo 1** e faz parte do `Dialog.Description` junto com
"Passo 1 de 4".

| Chave sugerida | Texto |
|---|---|
| `pagamento.welcome.done` | Conta e empresa criadas |
| `pagamento.welcome.title` | Contratar o plano {{plan}} |
| `pagamento.welcome.freeMeanwhile` | Enquanto o pagamento não é confirmado, a empresa usa o plano Grátis. |
| `pagamento.welcome.payLater` | Pagar depois |
| `pagamento.welcome.declinedDetail` | A empresa continua no plano Grátis. Tente outro cartão, outro meio ou pague depois. |
| `pagamento.welcome.gatewayDetail` | Nada foi cobrado. Você pode começar no plano Grátis e pagar depois. |
| `pagamento.welcome.waitText` | Esta tela se atualiza sozinha. Se preferir, vá para o app: a empresa usa o Grátis até a confirmação, e o aviso na tela inicial traz você de volta a esta cobrança. |
| `pagamento.welcome.goToApp` | Ir para o app |
| `pagamento.welcome.confirmed` | Tudo pronto: {{company}} já está no plano {{plan}}. |
| `pagamento.welcome.confirmedAnnounce` | Pagamento confirmado. {{company}} já está no plano {{plan}}. |
| `pagamento.welcome.start` | Começar a usar |
| `pagamento.welcome.alreadyOnPlan` | {{company}} já está no plano {{plan}} ou acima. Nada foi cobrado. |

Textos reaproveitados da 005 sem mudança: "Passo {{current}} de {{total}}", "Continuar",
"Continuar para pagamento", "Gerando cobrança…", "Voltar", "Tentar de novo", "Aguardando
pagamento…", "Pagamento confirmado", "Pagamento não aprovado. Tente novamente.", "Não foi possível
falar com o serviço de pagamento. Tente de novo em instantes.", "Os limites novos já valem: …",
"Vigência até …", "Assim que o pagamento for confirmado".

### 16.6 PlanIntentNotice

Props: `company` (com `plan.pendingPayment`), `intent` (`usePlanIntent()`), `onDismiss()`. Só para
o **responsável**; nada para gerente/membro. Calculado sem chamada extra (R-05/R-06).

**Onde**: primeiro bloco do conteúdo da Home (`/`, acima das abas/`h1`) e de `/empresa` (acima do
`PageHeader`, antes do `OverLimitBanner`) — o mesmo lugar do `CompanyBlockedBanner`. **Não** é
fixo ao rolar. Não aparece em `/empresa/plano` (a página já tem "Cobrança pendente").

**Prioridade (um aviso por vez)**

1. `company.plan.blocked` → só o `CompanyBlockedBanner` (§15.8); este componente não renderiza.
2. `pendingPayment` não nulo (`pending`/`overdue`) → variante **Pagamento pendente**.
3. Intenção com `companyId === company.id` e `deferredAt` definido, sem cobrança pendente → variante
   **Contratação adiada**.
4. Plano da empresa já ≥ o da intenção → remove a intenção e não renderiza. Compara **só o plano**, como a `PlanPage` (FR-012): o mesmo plano em outra periodicidade já cobre a intenção (troca de periodicidade é a da 005; REVIEW T027, D5).

| Parte | Pagamento pendente (`pending`) | Pagamento vencido (`overdue`) | Contratação adiada |
|---|---|---|---|
| Visual | caixa `warning-soft`, `rounded-lg`, padding 14/16, `Hourglass` 24 `warning` | igual, ícone `TriangleAlert` 24 `warning` | caixa `primary-soft`, `rounded-lg`, padding 14/16, `CircleArrowUp` 24 `primary` |
| Título (`body` 700) | "Pagamento do plano {planWithPeriod} pendente." | "O pagamento do plano {planWithPeriod} venceu." | "Continue a contratação do plano {planWithPeriod}." |
| Detalhe (`body-sm`) | "Até a confirmação, a empresa usa o plano Grátis. Veja as instruções, troque o meio de pagamento ou desista da contratação." | "A empresa continua no plano Grátis. Gere uma nova cobrança ou escolha outro meio de pagamento." | "Por enquanto, a empresa está no plano Grátis." |
| Ação principal | `primary sm` "Ver pagamento" → `/empresa/plano?pagar=1` | `primary sm` "Ver pagamento" → `/empresa/plano?pagar=1` | `primary sm` "Continuar contratação" → `/empresa/plano?contratar=<code>&periodo=<p>` (sem `origem`: modo normal da §15.5) |
| Nome acessível | "Ver o pagamento pendente do plano {planWithPeriod}" | "Ver o pagamento vencido do plano {planWithPeriod}" | "Continuar a contratação do plano {planWithPeriod}" |
| Ação secundária | nenhuma (some ao pagar, cancelar ou trocar) | nenhuma | `tertiary sm` "Dispensar" (`aria-label` "Dispensar o aviso de contratação do plano {planWithPeriod}") |
| Ações | `div` `flex flex-wrap gap-2` abaixo do texto (< 1024 a ação principal ocupa a linha; "Dispensar" quebra embaixo); ≥ 1024 em linha à direita do texto |

**Estados**

| Estado | Comportamento |
|---|---|
| Padrão | `section aria-labelledby` → título; `role="status"` (não `alert`: nada aconteceu por ação da pessoa). O título é `tabIndex=-1`: ao chegar do modal de boas-vindas ("Pagar depois"/"Ir para o app"), a Home move o foco para ele (uma vez; flag de navegação `state.focusPlanNotice`) |
| Foco | anel §0 nos botões: `focus` sobre `warning-soft` 4,64:1, sobre `primary-soft` 4,40:1 |
| Carregando | não renderiza até a empresa carregar (nunca "pisca" um aviso errado) |
| "Dispensar" | `clearPlanIntent()`; aviso sai sem animação; foco vai para o `h1` da tela (Home: o `h1` oculto "Início"; `/empresa`: o `h1` "Empresa" — o nome da empresa é o subtítulo; REVIEW T027, D3); toast `info` "Aviso dispensado. Você pode contratar quando quiser em Empresa › Plano." |
| Offline | continua visível com os dados do cache; ação principal `aria-disabled` + `aria-describedby` → `caption` "Disponível com conexão"; "Dispensar" continua habilitado (é local) |
| Erro | não há erro próprio; a navegação leva à `PlanPage`, que trata os erros da 005 |
| Confirmação depois (app fechado) | na próxima leitura da empresa `pendingPayment` vem `null` e o plano já é o novo: o aviso some sem mensagem (US2-5) |

| Chave sugerida | Texto |
|---|---|
| `plano.intent.pendingTitle` | Pagamento do plano {{planWithPeriod}} pendente. |
| `plano.intent.pendingText` | Até a confirmação, a empresa usa o plano Grátis. Veja as instruções, troque o meio de pagamento ou desista da contratação. |
| `plano.intent.overdueTitle` | O pagamento do plano {{planWithPeriod}} venceu. |
| `plano.intent.overdueText` | A empresa continua no plano Grátis. Gere uma nova cobrança ou escolha outro meio de pagamento. |
| `plano.intent.viewPayment` | Ver pagamento |
| `plano.intent.viewPendingLabel` | Ver o pagamento pendente do plano {{planWithPeriod}} |
| `plano.intent.viewOverdueLabel` | Ver o pagamento vencido do plano {{planWithPeriod}} |
| `plano.intent.deferredTitle` | Continue a contratação do plano {{planWithPeriod}}. |
| `plano.intent.deferredText` | Por enquanto, a empresa está no plano Grátis. |
| `plano.intent.continue` | Continuar contratação |
| `plano.intent.continueLabel` | Continuar a contratação do plano {{planWithPeriod}} |
| `plano.intent.dismiss` | Dispensar |
| `plano.intent.dismissLabel` | Dispensar o aviso de contratação do plano {{planWithPeriod}} |
| `plano.intent.dismissed` | Aviso dispensado. Você pode contratar quando quiser em Empresa › Plano. |
| `plano.intent.offline` | Disponível com conexão |

### 16.7 Acessibilidade (Princípio IX, FR-016)

- **Alvos ≥ 44 px**: "Trocar plano", "Seguir no Grátis", "Dispensar" e "Ver pagamento" são `sm`
  (44 px); linhas de `/contratar` ≥ 88 px; botões de formulário e do modal 48 px.
- **Nada só por cor**: plano escolhido = título "Plano escolhido" escrito + borda; situação do
  aviso = título escrito ("pendente", "venceu", "Continue…") + ícone diferente por variante;
  linhas de `/contratar` com situação escrita.
- **Anúncios**: `role="status"` `aria-live="polite"` em "Plano Grátis selecionado…", em "Preparando
  a contratação…" e no estado vivo do pagamento (§15.4); `role="alert"` só em recusa/503 (resposta
  a ação) e no erro de carregamento de `/contratar`. `PlanIntentNotice` é `role="status"` e nunca
  `alert`.
- **Foco**: nunca no `body` depois de remover algo ("Seguir no Grátis", "Dispensar" → `h1` com
  `tabIndex=-1`); `/contratar` foca o `h1` ao montar; o modal foca "Continuar" no passo 1 e
  "Começar a usar" no confirmado; ao sair do modal sem pagar, o foco vai para o título do
  `PlanIntentNotice`; ordem de foco = ordem visual.
- **Toasts**: nenhum toast na saída do modal de boas-vindas (cobririam o aviso no topo em 360 px);
  toasts só depois de remover o aviso/cartão ("Dispensar", "Seguir no Grátis" em `/contratar`).
- **Nomes acessíveis** com plano e periodicidade nos botões repetíveis ("Contratar o plano
  Empresa, anual", "Ver o pagamento pendente do plano Empresa anual").
- **Movimento**: nenhuma animação nova; spinners só em "Criando empresa…", "Gerando cobrança…" e
  "Preparando a contratação…", todos parados com `prefers-reduced-motion`.
- **Privacidade**: a intenção (`pontua:planIntent`) guarda só código do plano, periodicidade,
  datas e id da empresa — nenhum dado pessoal.

## 17. Assistente de cadastro e emails — feature 007

Tarefa T003 da feature [`007-emails-cadastro-assistente`](../../specs/007-emails-cadastro-assistente/spec.md)
(US1, US2, US4) · rotas em [`ui-routes.md`](../../specs/007-emails-cadastro-assistente/contracts/ui-routes.md)
(fonte da verdade da navegação e das guardas) · decisões em
[`research.md`](../../specs/007-emails-cadastro-assistente/research.md) (R-05, R-06, R-08, R-09) ·
contrato em [`api.md`](../../specs/007-emails-cadastro-assistente/contracts/api.md) · mockup
[`screens/signup-wizard.html`](./screens/signup-wizard.html) (360 e 1280 px) · contraste e foco em
[`REVIEW.md`](./REVIEW.md#feature-007--revisão-de-contraste-e-foco-t004) · emails em
[`emails/`](./emails/README.md) (T005).

A direção continua **Expediente**. **Nenhum token novo e nenhum ícone novo** (todos já estão no
sprite: `Check`, `Minus`, `Mail`, `Link`, `LogOut`, `LogIn`, `Building2`, `Crown`, `CircleCheck`,
`CircleAlert`, `Hourglass`, `RefreshCw`, `LoaderCircle`, `ChevronLeft`, `Eye`, `Lock`, `CalendarX`).

Todos os textos desta seção são os **textos finais em PT-BR** e devem ir para o i18next como
estão. Namespace novo **`cadastro`** (`frontend/src/i18n/cadastro.pt-BR.json`, carregado sob demanda
com as rotas do assistente e das telas de senha, T012/T025); o que fica em telas já existentes usa
os namespaces atuais (`auth`, `empresa`). A coluna "Chave sugerida" é só sugestão; o
`react-developer` pode ajustar os nomes, nunca os textos. `{email}` = email do usuário;
`{company}` = nome da empresa; `{plan}`/`{planWithPeriod}` como na §16.

### 17.0 Decisões visuais

| Decisão | Motivo |
|---|---|
| **Um indicador global de etapas** (`SignupStepper`), substituindo para contas novas a decisão "nenhum indicador global" da §16.0 | a 007 junta cadastro, validação, empresa, plano e pagamento num fluxo só (FR-006); o pagamento deixa de ser um modal com "Passo X de Y" próprio |
| Stepper é **só informativo** (não clicável); voltar é por botões "Voltar" na própria página, só onde faz sentido (5 → 4) | passos 1–3 criam coisas no servidor (conta, código, empresa) e não podem ser refeitos; links em passos concluídos levariam a estados inválidos |
| ≥ 1024: o **painel navy** das telas públicas (§16.2 "brand aside") vira o trilho do stepper (vertical); < 1024: faixa branca "Passo X de 6" + nome + barra de 6 segmentos | aproveita a moldura já conhecida de `/entrar` e `/cadastro`; no celular o stepper vertical ocuparia a primeira dobra inteira |
| Dentro do passo 5, as etapas da 005 (dados de cobrança, forma de pagamento, instruções) são **seções com `h2`**, sem "Passo X de Y" interno | dois contadores na mesma tela confundem (§16.0) |
| Código de 6 dígitos em **um único campo** (não 6 caixas), envio por botão (sem envio automático ao completar) | colar, preencher pelo teclado do sistema (`one-time-code`) e leitor de tela funcionam sem truques de foco; WCAG 3.2.2 (mudar de passo ao digitar é mudança de contexto inesperada) |
| No passo 2 o email aparece **completo** (vem da sessão), não mascarado | o objetivo é a pessoa notar um email digitado errado e usar "Alterar email" (FR-015) |
| "Tenho um convite" no passo 3 é um **bloco recolhido abaixo do formulário**, não uma segunda opção do mesmo peso | o caminho do assistente é criar empresa; o convite é a saída para quem chegou ao lugar errado (clarificação Q4) |
| Escolha do plano por **cartões de rádio** (um grupo, um botão "Continuar"), não pelos botões do `PlanCard` | escolha única dentro de um formulário; o rótulo do botão muda com a escolha ("Continuar no Grátis" / "Continuar para pagamento") |
| Telas de senha usam a moldura pública (`pub`) sem stepper | são fluxos curtos e independentes do assistente |

### 17.1 SignupLayout e SignupStepper

**SignupLayout** — casca das rotas `/cadastro`, `/cadastro/verificar|empresa|plano|pagamento|concluir`
(`data-shell="public"` dos mockups). Props: `step: 1..6`, `plan?: "free" | "paid"` (marca o passo 5),
`authenticated: boolean`, `children`.

| Parte | < 1024 | ≥ 1024 |
|---|---|---|
| Barra superior | `header` branco 56 px, borda inferior `separator`: `logo-symbol` 28 px (`alt=""`) + `body-sm` 700 "Pontua" · à direita, autenticado: `tertiary sm` `LogOut` **"Sair"**; no passo 1: `tertiary sm` `LogIn` **"Entrar"** (preserva `?plano&periodo`) | não existe; "Sair"/"Entrar" vão para o rodapé do painel navy |
| Progresso | `SignupStepper variant="compact"` logo abaixo da barra, fundo `surface`, borda inferior `separator`, padding 12/16 | dentro do painel navy (esquerda, 46 %, como `pub-brand`), `variant="rail"` |
| Conteúdo | `main` com `pub-card` (até 480 px; passo 4 até 720 px), padding 24/16 | coluna direita, `pub-card` centralizado verticalmente (passo 4: alinhado ao topo) |
| Título | `h1` alinhado à **esquerda** (diferente de `/entrar`, que centraliza), `tabIndex=-1`, recebe o foco a cada troca de passo | igual |

**SignupStepper** — `nav aria-label="Etapas do cadastro"` > `ol` com os 6 passos. Props:
`current: 1..6`, `skipPayment: boolean` (Grátis escolhido), `variant: "rail" | "compact"`.

| Passo | Nome | Chave sugerida |
|---|---|---|
| 1 | Dados básicos | `cadastro.steps.account` |
| 2 | Validação do email | `cadastro.steps.verify` |
| 3 | Empresa | `cadastro.steps.company` |
| 4 | Plano | `cadastro.steps.plan` |
| 5 | Pagamento | `cadastro.steps.payment` |
| 6 | Concluir | `cadastro.steps.done` |

Cada `li` = marcador 32 px + nome + situação escrita. **Nada só por cor**: a situação é sempre texto.

| Situação | Marcador (`rail`, sobre navy) | Nome | Situação escrita (`caption`) | ARIA |
|---|---|---|---|---|
| Concluído | círculo cheio `brand-leaf` com `Check` 16 `brand-navy` | `text-on-dark-muted` 650 | "Concluído" | texto `sr-only` não; a palavra é visível |
| Atual | círculo branco, número `brand-navy` 800 | branco 750 | "Agora" | `aria-current="step"` no `li` |
| A fazer | anel 2 px `text-on-dark-muted`, número `text-on-dark-muted` | `text-on-dark-muted` 650 | — (sem legenda) | — |
| Não se aplica (5 no Grátis) | anel **tracejado** 2 px `text-on-dark-muted` com `Minus` 16 | `text-on-dark-muted` 650 | "Não se aplica no plano Grátis" | — |

- Conector vertical de 2 px entre os marcadores: `rgb(255 255 255 / .18)`; vira `brand-leaf` abaixo
  de passos concluídos (decorativo).
- `rail`: acima da lista, `chip-logo` (logo sobre branco, como `/entrar`) e `h2` 24 px 750 branco
  **"Cadastre sua empresa"** + `body-sm` `text-on-dark-muted` "Leva uns 3 minutos." No pé do painel:
  "Já tem conta? **Entrar**" (passo 1) ou `LogOut` "Sair" (autenticado), links brancos sublinhados,
  foco `focus-on-dark`.
- `compact`: a **mesma `ol`** fica `sr-only` (leitor de tela continua recebendo a lista completa) e
  aparece o resumo visual `aria-hidden="true"`: `caption` 650 `text-muted` **"Passo 2 de 6"** +
  `title-sm` 700 **"Validação do email"** + barra de 6 segmentos (altura 6 px, `rounded-full`, gap
  4 px): concluídos e atual `primary`; a fazer `surface-3`; não se aplica: contorno tracejado 1 px
  `border`, sem preenchimento. No Grátis o passo 6 continua "Passo 6 de 6".
- Atualização: quando a pessoa seleciona o Grátis no passo 4, o passo 5 muda para "Não se aplica"
  **na hora** (sem anúncio; a informação é repetida no botão "Continuar no Grátis").
- Sem animação; movimento nenhum.

| Chave sugerida | Texto |
|---|---|
| `cadastro.stepper.label` | Etapas do cadastro |
| `cadastro.stepper.counter` | Passo {{current}} de {{total}} |
| `cadastro.stepper.done` | Concluído |
| `cadastro.stepper.current` | Agora |
| `cadastro.stepper.notApplicable` | Não se aplica no plano Grátis |
| `cadastro.stepper.railTitle` | Cadastre sua empresa |
| `cadastro.stepper.railLead` | Leva uns 3 minutos. |
| `cadastro.layout.signOut` | Sair |
| `cadastro.layout.signIn` | Entrar |
| `cadastro.layout.hasAccount` | Já tem conta? |

**Sair** (autenticado, passos 2–6): sem confirmação; encerra a sessão e vai para `/entrar`. A conta e o
que já foi feito ficam salvos; ao entrar de novo a pessoa volta ao passo pendente (FR-011).

### 17.2 Passo 1 — Dados básicos (`/cadastro`)

Ordem: `h1` **"Crie sua conta"** → `ChosenPlanCard context="register"` (§16.2, só com intenção) →
"Continuar com Google" → divisor "ou" → formulário → "Já tem conta? Entrar" (só < 1024; no
computador o link está no painel).

| Campo | Rótulo | Atributos | Ajuda / erro |
|---|---|---|---|
| Nome | Nome | `autocomplete="name"` | erro "Informe seu nome." |
| Email | Email | `type="email"` `autocomplete="email"` `inputmode="email"` | erro "Informe um email válido." · em uso: ver abaixo |
| Senha | Senha | `type="password"` `autocomplete="new-password"` + "Mostrar senha" | ajuda "Mínimo de 8 caracteres." · erro "A senha precisa ter pelo menos 8 caracteres." |
| Confirmação | Confirme a senha | `type="password"` `autocomplete="new-password"` + "Mostrar senha" próprio | erro "As senhas não são iguais." (no envio e ao sair do campo, só se já houver texto) |

- Botão: `primary` `w-full` **"Criar conta e continuar"** → carregando "Criando conta…" (`aria-busy`,
  campos `readonly`, Google `aria-disabled`).
- **Email em uso (`409`)**: erro no campo email "Já existe uma conta com este email." e, logo abaixo
  do erro, `div` `flex-wrap gap-2` com `secondary sm` `LogIn` **"Entrar"** (→ `/entrar` com o email
  preenchido, preservando `?plano&periodo`) e `tertiary sm` **"Esqueci minha senha"** (→
  `/esqueci-senha` com o email preenchido). Foco vai para o campo email.
- `ChosenPlanCard` no passo 1: texto da próxima etapa troca para "Depois de confirmar o email, você
  cria a empresa e escolhe como pagar. O plano vale assim que o pagamento for confirmado."
- Sucesso: guarda o token, `navigate("/cadastro/verificar", { replace: true })`. Se a resposta trouxer
  `verificationEmailSent=false`, o passo 2 abre já com o aviso de falha de envio (§17.3).
- Google: conta nova pula o passo 2 (FR-016) → `/cadastro/empresa`.
- Sem conexão: botão `aria-disabled` + "Disponível com conexão".

**Modo convite** (`/cadastro?convite=<token>`, R-09): **sem stepper** (o `SignupLayout` usa a moldura
pública normal, como `/convite/:token`). Acima do formulário, o cartão do convite de
`invite.html` ("Você foi convidado para {company} como {position}"). `h1` "Crie sua conta para
aceitar"; botão **"Criar conta e aceitar"**. Quando a API traz `inviteeEmailHint`, ajuda do campo
email: "O convite foi enviado para {hint}. Use esse email para entrar direto, sem código." Se o
cadastro exigir código (email diferente), o passo 2 aparece com a mesma moldura sem stepper e a linha
de contexto "Falta só confirmar seu email para entrar em {company}."

| Chave sugerida | Texto |
|---|---|
| `cadastro.account.title` | Crie sua conta |
| `cadastro.account.name` | Nome |
| `cadastro.account.email` | Email |
| `cadastro.account.password` | Senha |
| `cadastro.account.passwordHelp` | Mínimo de 8 caracteres. |
| `cadastro.account.passwordConfirmation` | Confirme a senha |
| `cadastro.account.submit` | Criar conta e continuar |
| `cadastro.account.submitting` | Criando conta… |
| `cadastro.account.errors.name` | Informe seu nome. |
| `cadastro.account.errors.email` | Informe um email válido. |
| `cadastro.account.errors.passwordLength` | A senha precisa ter pelo menos 8 caracteres. |
| `cadastro.account.errors.mismatch` | As senhas não são iguais. |
| `cadastro.account.errors.emailInUse` | Já existe uma conta com este email. |
| `cadastro.account.emailInUseSignIn` | Entrar |
| `cadastro.account.emailInUseForgot` | Esqueci minha senha |
| `cadastro.account.offline` | Disponível com conexão |
| `auth.chosenPlan.nextRegisterWizard` | Depois de confirmar o email, você cria a empresa e escolhe como pagar. O plano vale assim que o pagamento for confirmado. |
| `cadastro.invite.title` | Crie sua conta para aceitar |
| `cadastro.invite.submit` | Criar conta e aceitar |
| `cadastro.invite.emailHint` | O convite foi enviado para {{hint}}. Use esse email para entrar direto, sem código. |
| `cadastro.invite.verifyContext` | Falta só confirmar seu email para entrar em {{company}}. |

### 17.3 Passo 2 — Validação do email (`/cadastro/verificar`)

Ordem: `h1` **"Confirme seu email"** → texto → `CodeField` → "Confirmar código" → linha de ações
(reenviar · alterar email) → dica.

- Texto (`body`): "Enviamos um código de 6 dígitos para **{email}**." (`{email}` completo, da sessão;
  `overflow-wrap:anywhere`).
- **CodeField**: rótulo "Código de verificação"; `input` `type="text"` `inputmode="numeric"`
  `autocomplete="one-time-code"` `maxlength=6` (aceita colar "123 456"/"123-456": tira tudo que não é
  dígito antes de limitar) `pattern="[0-9]*"`; 56 px de altura, largura até 240 px, `text-align:center`,
  24 px 750 `tabular-nums`, `letter-spacing: .4em`; ajuda "O código vale por 15 minutos." Foco
  inicial no campo ao abrir o passo (exceção ao foco no `h1`: é a única ação da tela).
- Botão: `primary` `w-full` **"Confirmar código"**; com menos de 6 dígitos, erro "Digite os 6
  dígitos do código." (não desabilitar o botão). Carregando "Confirmando…". Sucesso: troca o token
  pelo novo (sem restrição), `navigate("/cadastro/empresa", { replace: true })`; o assistente anuncia
  o novo `h1` (foco); sem toast.
- **Reenviar**: `tertiary sm` `RefreshCw` **"Reenviar código"**. Durante a espera (60 s a partir do
  último envio, ou `retryAfterSeconds`), `aria-disabled="true"` com o texto **"Reenviar código em
  0:42"** (`tabular-nums`, atualiza a cada segundo, **sem** `aria-live`). Quando libera, um `p.sr-only
  role="status"` anuncia uma vez "Você já pode pedir um novo código." Enviado: status "Enviamos um
  novo código para {email}." e o campo é limpo e focado.
- **Alterar email**: `tertiary sm` `Mail` **"Alterar email"** (`aria-expanded`, `aria-controls`) →
  abre no lugar da linha de ações um bloco `surface-2 rounded-md p-3` com campo "Novo email"
  (`autocomplete="email"`), `primary sm` "Enviar código" ("Enviando…") e `tertiary sm` "Cancelar".
  Sucesso: o texto do topo passa a mostrar o novo email; status "Enviamos um código para {email}.";
  bloco fecha; foco no campo do código. `409 email_in_use`: erro no campo "Já existe uma conta com
  este email.".
- Dica (`caption text-muted`, `Mail` 16): "Não chegou? Confira a caixa de spam ou lixo eletrônico."

**Erros** (mensagem no campo do código, `aria-invalid`, `CircleAlert`; foco volta ao campo; o campo é
selecionado para redigitar):

| Resposta | Mensagem | Efeito |
|---|---|---|
| `400 verification_code_invalid` (`attemptsLeft` ≥ 2) | "Código incorreto. Você tem mais {n} tentativas." | — |
| idem com `attemptsLeft` = 1 | "Código incorreto. Você tem mais 1 tentativa." | — |
| `400 verification_code_locked` | "Você errou o código 5 vezes. Peça um novo código para continuar." | "Confirmar código" `aria-disabled` até pedir outro; "Reenviar código" liberado e realçado como `secondary` |
| `400 verification_code_expired` | "Este código expirou. Peça um novo código." | idem |
| `429 verification_resend_too_soon` | (nenhuma) | contagem com `retryAfterSeconds` |
| `429 verification_hourly_limit` | `Notice warning` acima das ações: "**Você pediu muitos códigos.** Tente de novo em {minutes} min." | reenviar e alterar email `aria-disabled` até o tempo passar |
| `503 email_unavailable` (ou `verificationEmailSent=false` ao chegar) | `Notice danger role="alert"`: "**Não foi possível enviar o código agora.** Tente reenviar em instantes." | "Reenviar código" liberado (sem contagem) |
| Sem conexão | `Notice offline` "Sem conexão. Você pode confirmar o código quando a internet voltar." | botões `aria-disabled` |

| Chave sugerida | Texto |
|---|---|
| `cadastro.verify.title` | Confirme seu email |
| `cadastro.verify.sentTo` | Enviamos um código de 6 dígitos para <strong>{{email}}</strong>. |
| `cadastro.verify.codeLabel` | Código de verificação |
| `cadastro.verify.codeHelp` | O código vale por 15 minutos. |
| `cadastro.verify.submit` | Confirmar código |
| `cadastro.verify.submitting` | Confirmando… |
| `cadastro.verify.resend` | Reenviar código |
| `cadastro.verify.resendIn` | Reenviar código em {{time}} |
| `cadastro.verify.resendAvailable` | Você já pode pedir um novo código. |
| `cadastro.verify.resent` | Enviamos um novo código para {{email}}. |
| `cadastro.verify.changeEmail` | Alterar email |
| `cadastro.verify.newEmail` | Novo email |
| `cadastro.verify.sendToNew` | Enviar código |
| `cadastro.verify.sendingToNew` | Enviando… |
| `cadastro.verify.cancel` | Cancelar |
| `cadastro.verify.sentToNew` | Enviamos um código para {{email}}. |
| `cadastro.verify.spamTip` | Não chegou? Confira a caixa de spam ou lixo eletrônico. |
| `cadastro.verify.errors.incomplete` | Digite os 6 dígitos do código. |
| `cadastro.verify.errors.invalid_one` | Código incorreto. Você tem mais 1 tentativa. |
| `cadastro.verify.errors.invalid_other` | Código incorreto. Você tem mais {{count}} tentativas. |
| `cadastro.verify.errors.locked` | Você errou o código 5 vezes. Peça um novo código para continuar. |
| `cadastro.verify.errors.expired` | Este código expirou. Peça um novo código. |
| `cadastro.verify.errors.hourlyTitle` | Você pediu muitos códigos. |
| `cadastro.verify.errors.hourlyText` | Tente de novo em {{minutes}} min. |
| `cadastro.verify.errors.sendFailedTitle` | Não foi possível enviar o código agora. |
| `cadastro.verify.errors.sendFailedText` | Tente reenviar em instantes. |
| `cadastro.verify.errors.emailInUse` | Já existe uma conta com este email. |
| `cadastro.verify.offline` | Sem conexão. Você pode confirmar o código quando a internet voltar. |

`{{time}}` = `m:ss` (`0:42`); leitor de tela recebe o `aria-label` do botão "Reenviar código,
disponível em 42 segundos" (`cadastro.verify.resendInLabel`: "Reenviar código, disponível em
{{seconds}} segundos").

### 17.4 Passo 3 — Empresa (`/cadastro/empresa`)

Formulário de `/empresas/nova` (welcome.html var. 3) extraído como componente compartilhado
(T018): `h1` **"Dados da empresa"** → Nome da empresa · CNPJ ou CPF (opcional) · Fuso horário · `Notice
info` `Crown` do responsável → `primary` `w-full` **"Criar empresa e continuar"** ("Criando empresa…").
Mesmos erros de hoje. Sem link "Voltar". Sucesso: `navigate("/cadastro/plano", { replace: true })`,
sem toast.

**"Tenho um convite"** (abaixo do botão, separado por divisor "ou"):

| Parte | Especificação |
|---|---|
| Gatilho | `tertiary` `Link` **"Tenho um convite"** (`aria-expanded`, `aria-controls`), 44 px, alinhado à esquerda |
| Bloco aberto | `section` `surface-2 rounded-lg p-4` com `h2` `title-sm` "Entrar por um convite" + `body-sm` "Se a sua empresa já usa o Pontua, peça o link a quem cuida do ponto. Ao usar o convite, você não cria empresa nem escolhe plano." + campo **"Link ou código do convite"** (`autocomplete="off"`, `spellcheck=false`, fonte mono `caption`/`body-sm`) com ajuda "Cole o link inteiro, como pontua.app/convite/k7Qm2xR9vLp4, ou só o código." + `secondary` `w-full` **"Usar convite"** ("Verificando convite…") |
| Abertura | foco no campo; o formulário da empresa continua acima e utilizável |
| Formato inválido (não é URL `/convite/<token>` nem token) | erro no campo "Não reconhecemos este link. Confira se copiou o link inteiro." |
| Convite inexistente, expirado, revogado ou esgotado (`GET /api/invitations/{token}`) | erro no campo "Este convite não vale mais. Peça um novo link a quem convidou você ou crie sua empresa acima." — a pessoa continua no passo 3 |
| Válido | `completeOnboarding()` e `navigate("/convite/<token>", { replace: true })`; o aceite segue o fluxo atual |

| Chave sugerida | Texto |
|---|---|
| `cadastro.company.title` | Dados da empresa |
| `cadastro.company.submit` | Criar empresa e continuar |
| `cadastro.company.submitting` | Criando empresa… |
| `cadastro.company.or` | ou |
| `cadastro.company.haveInvite` | Tenho um convite |
| `cadastro.company.inviteTitle` | Entrar por um convite |
| `cadastro.company.inviteText` | Se a sua empresa já usa o Pontua, peça o link a quem cuida do ponto. Ao usar o convite, você não cria empresa nem escolhe plano. |
| `cadastro.company.inviteLabel` | Link ou código do convite |
| `cadastro.company.inviteHelp` | Cole o link inteiro, como pontua.app/convite/k7Qm2xR9vLp4, ou só o código. |
| `cadastro.company.inviteSubmit` | Usar convite |
| `cadastro.company.inviteChecking` | Verificando convite… |
| `cadastro.company.errors.inviteFormat` | Não reconhecemos este link. Confira se copiou o link inteiro. |
| `cadastro.company.errors.inviteInvalid` | Este convite não vale mais. Peça um novo link a quem convidou você ou crie sua empresa acima. |

### 17.5 Passo 4 — Plano (`/cadastro/plano`)

Ordem: `h1` **"Escolha o plano"** → `body-sm text-muted` "Toda empresa pode trocar de plano depois, em
Empresa › Plano." → `BillingPeriodToggle` (§13.6) → `PlanChoiceGroup` → botão.

**PlanChoiceGroup** — `fieldset` com `legend.sr-only` "Plano da empresa"; um `input type="radio"` por
plano (nativo, setas trocam a escolha). Cada opção é um `label` cartão:

| Parte | Especificação |
|---|---|
| Cartão | `surface`, borda 1 px `separator`, `rounded-lg`, padding 14/16, grade `24px 1fr`; < 1024 uma coluna; ≥ 1024 duas colunas (2 × 2) |
| Rádio | círculo 22 px, borda 2 px `border`; marcado: borda `primary` + ponto 10 px `primary` |
| Cabeçalho | nome `title-sm` 700 + preço à direita `body-sm` 650 `tabular-nums` ("R$ 0 · sem cobrança", "R$ 99,90/mês", "R$ 959,00/ano") |
| Linha 2 | anual: `caption text-muted` "equivale a R$ 79,92/mês" |
| Limites | `caption text-muted`, uma linha separada por " · ": "Até 10 colaboradores · Sem equipes · Até 3 cargos" (dados do catálogo, ordem da §13.7) |
| Marcado | borda 2 px `primary` (padding −1 px) e fundo `primary-soft`, como o `PaymentMethodPicker` (§15.3); selo `surface`/`primary` `Check` "Selecionado" ao lado do nome (texto, não só borda) |
| Foco | anel §0 no cartão inteiro via `:has(:focus-visible)` (`focus` sobre `bg` 4,77) |

- **Pré-seleção**: intenção da 006 válida (`readPlanIntent()`) → plano e periodicidade dela; sem
  intenção → **Grátis**, periodicidade mensal.
- Botão `primary` `w-full`: Grátis marcado → **"Continuar no Grátis"**; pago → **"Continuar para
  pagamento"**. Grátis não chama a API (a empresa já nasce no Grátis): vai para `/cadastro/concluir`
  e o stepper marca o passo 5 como "Não se aplica". Pago: `/cadastro/pagamento?plano=<code>&periodo=<p>`.
- Abaixo do botão, só com Grátis marcado: `caption text-muted` "No Grátis não há pagamento: você vai
  direto para a conclusão."

| Chave sugerida | Texto |
|---|---|
| `cadastro.plan.title` | Escolha o plano |
| `cadastro.plan.lead` | Toda empresa pode trocar de plano depois, em Empresa › Plano. |
| `cadastro.plan.legend` | Plano da empresa |
| `cadastro.plan.selected` | Selecionado |
| `cadastro.plan.free` | R$ 0 · sem cobrança |
| `cadastro.plan.continueFree` | Continuar no Grátis |
| `cadastro.plan.continuePaid` | Continuar para pagamento |
| `cadastro.plan.freeNote` | No Grátis não há pagamento: você vai direto para a conclusão. |

Preços, "equivale a", limites e nomes de plano reaproveitam as chaves de `plano.*`/`landing.*` já
existentes (§13.7, §16).

### 17.6 Passo 5 — Pagamento (`/cadastro/pagamento`)

Conteúdo das etapas do `PlanChangeModal` (§15.5/§16.5) extraído para componente usado no modal e
nesta página (T019). Sem `Dialog`, sem "Passo X de Y" interno.

| Parte | Especificação |
|---|---|
| Cabeçalho | `h1` **"Pagamento"** + linha de resumo `body-sm`: "**{planWithPeriod}** · R$ 959,00/ano" e `tertiary sm` `ChevronLeft` **"Trocar plano"** (→ `/cadastro/plano`, mantém a escolha) |
| Aviso | `Notice info` "Enquanto o pagamento não é confirmado, a empresa usa o plano Grátis." + `TestEnvironmentNotice` (§15.1) quando sandbox |
| Seção A (só sem dados de cobrança) | `h2` "Dados de cobrança" + `BillingProfileForm` (§15.2) + `caption` "Pedimos só uma vez." · botão `primary` "Continuar" ("Salvando…") |
| Seção B | `h2` "Como você quer pagar?" + `PaymentMethodPicker` (§15.3) · botão `primary` **"Continuar para pagamento"** ("Gerando cobrança…") |
| Seção C (cobrança gerada) | `h2` "Pague com PIX" / "Pague com boleto" / "Pague com cartão de crédito" + `PaymentInstructions` (§15.4) + caixa de espera `role="status"`: "**Aguardando pagamento…**" + "Esta tela se atualiza sozinha. Se preferir, continue: a empresa usa o Grátis até a confirmação, e o aviso na tela inicial traz você de volta a esta cobrança." · botão `primary` **"Continuar"** (→ passo 6 com pagamento pendente) |
| Confirmado | caixa `success-soft` `CircleCheck` "**Pagamento confirmado.** {company} já está no plano {plan}." (`role="status"`) · botão `primary` **"Continuar"** (foco) |
| Saída | `tertiary` **"Pagar depois"** abaixo do botão principal nas seções A e B (→ passo 6 com "Pagamento adiado") |
| Recusa / serviço indisponível | os `Notice danger role="alert"` da §16.5 (textos `pagamento.welcome.declinedDetail`/`gatewayDetail`), botão vira `RefreshCw` "Tentar de novo" |
| Foco | ao trocar de seção, foco no `h2` da seção (`tabIndex=-1`); a seção anterior some (uma por vez, como no modal) |
| Já no plano escolhido ou acima | não acontece no cadastro (empresa nova no Grátis) |

| Chave sugerida | Texto |
|---|---|
| `cadastro.payment.title` | Pagamento |
| `cadastro.payment.changePlan` | Trocar plano |
| `cadastro.payment.waitText` | Esta tela se atualiza sozinha. Se preferir, continue: a empresa usa o Grátis até a confirmação, e o aviso na tela inicial traz você de volta a esta cobrança. |
| `cadastro.payment.confirmed` | {{company}} já está no plano {{plan}}. |
| `cadastro.payment.continue` | Continuar |
| `cadastro.payment.payLater` | Pagar depois |

Demais textos: os da §15 e `pagamento.welcome.*` (§16.5), sem mudança.

**Cartão — substituído pela §19.13 (feature 008).** Texto antigo: na seção C, "Pagar com cartão" abre o `CardRedirectModal` (§18.2) e sai para o
Asaas na mesma aba; a volta cai em `/pagamento/retorno` com este layout no passo 5 (§18.4), que
segue sozinha para o passo 6 com o selo "Confirmado" ou "Aguardando pagamento".

### 17.7 Passo 6 — Concluir (`/cadastro/concluir`)

| Parte | Especificação |
|---|---|
| Ícone | círculo 72 px `success-soft` com `CircleCheck` 40 `success` (`aria-hidden`), alinhado à esquerda |
| Título | `h1` **"Tudo pronto"** |
| Texto | `body` "Sua conta e a empresa {company} estão criadas." |
| Resumo | `dl` (`sumdl`): **Empresa** {company} · **Plano** {planWithPeriod} ou "Grátis" · **Pagamento** selo (abaixo) |
| Selo do pagamento | confirmado: [`CircleCheck` Confirmado · `success`] · aguardando (cobrança gerada): [`Hourglass` Aguardando pagamento · `warning`] · adiado ("Pagar depois"): [`Hourglass` Pendente · `warning`] · Grátis: `text-muted` "Não se aplica" |
| Linha de apoio (só aguardando/adiado) | `Notice warning` `Hourglass`: "Até a confirmação, a empresa usa o plano Grátis. O aviso na tela inicial leva você de volta à cobrança." |
| Próximos passos | `h2` `title-sm` "No app, comece por aqui" + `ul` `body-sm` com `UserPlus` "Convide sua equipe em Empresa › Convites" · `Briefcase` "Ajuste cargos e jornadas em Empresa › Cargos" · `Clock` "Registre seu primeiro ponto" |
| Botão | `primary` `w-full` **"Começar a usar"** → `POST onboarding/complete` → `navigate("/", { replace: true })`; carregando "Abrindo o app…"; erro: `Notice danger role="alert"` "Não foi possível concluir agora. Tente de novo." (botão continua) |
| Foco | `h1` ao abrir |
| Intenção 006 | removida aqui (T020); o `PlanIntentNotice` "Pagamento pendente" assume na Home |

| Chave sugerida | Texto |
|---|---|
| `cadastro.done.title` | Tudo pronto |
| `cadastro.done.text` | Sua conta e a empresa {{company}} estão criadas. |
| `cadastro.done.company` | Empresa |
| `cadastro.done.plan` | Plano |
| `cadastro.done.payment` | Pagamento |
| `cadastro.done.paymentConfirmed` | Confirmado |
| `cadastro.done.paymentWaiting` | Aguardando pagamento |
| `cadastro.done.paymentDeferred` | Pendente |
| `cadastro.done.paymentNotApplicable` | Não se aplica |
| `cadastro.done.pendingNotice` | Até a confirmação, a empresa usa o plano Grátis. O aviso na tela inicial leva você de volta à cobrança. |
| `cadastro.done.nextTitle` | No app, comece por aqui |
| `cadastro.done.nextInvite` | Convide sua equipe em Empresa › Convites |
| `cadastro.done.nextPositions` | Ajuste cargos e jornadas em Empresa › Cargos |
| `cadastro.done.nextPunch` | Registre seu primeiro ponto |
| `cadastro.done.start` | Começar a usar |
| `cadastro.done.starting` | Abrindo o app… |
| `cadastro.done.error` | Não foi possível concluir agora. Tente de novo. |

### 17.8 Entrar — "Esqueci minha senha" (`/entrar`)

No formulário de email e senha, logo abaixo do campo Senha e alinhado à direita: `tertiary sm`
(44 px) **"Esqueci minha senha"** → `/esqueci-senha`, levando o email digitado (`state.email`). Fica
**depois** do campo na ordem de foco (não entre o rótulo e o campo). Sem mudança no resto da tela.

| Chave sugerida | Texto |
|---|---|
| `auth.login.forgot` | Esqueci minha senha |

### 17.9 Esqueci minha senha (`/esqueci-senha`)

Moldura pública (`pub`), painel navy ≥ 1024 com o texto atual de `/entrar` (decorativo).

**Formulário**: `h1` **"Esqueci minha senha"** + `lead` "Informe o email da sua conta. Se ela
existir, enviaremos um link para criar uma nova senha." · campo **Email** (`autocomplete="email"`,
preenchido com `state.email`) · `primary` `w-full` **"Enviar instruções"** ("Enviando…") ·
`tertiary` `ChevronLeft` **"Voltar para entrar"**. Foco inicial no campo.

**Enviado** (sempre que a API responde `202`, exista ou não a conta — FR-017): o formulário é
substituído por: círculo 72 px `primary-soft` com `Mail` 40 `primary` · `h1` **"Confira seu email"**
(recebe o foco) · `body` "Se houver uma conta com **{email}**, enviamos as instruções. O link vale por 1
hora." · `caption text-muted` "Não chegou? Confira a caixa de spam ou lixo eletrônico." ·
`tertiary sm` `RefreshCw` **"Enviar de novo"** (contagem de 60 s no cliente, como §17.3: "Enviar de
novo em 0:42") · `secondary` `w-full` **"Voltar para entrar"**.

**Erros**: email inválido no campo ("Informe um email válido."); `429` (limite por IP):
`Notice warning` "**Muitas tentativas.** Tente de novo em {minutes} min."; rede: `Notice danger`
"Não foi possível enviar agora. Confira sua conexão e tente de novo."; sem conexão: botão
`aria-disabled` + "Disponível com conexão".

| Chave sugerida | Texto |
|---|---|
| `cadastro.forgot.title` | Esqueci minha senha |
| `cadastro.forgot.lead` | Informe o email da sua conta. Se ela existir, enviaremos um link para criar uma nova senha. |
| `cadastro.forgot.email` | Email |
| `cadastro.forgot.submit` | Enviar instruções |
| `cadastro.forgot.submitting` | Enviando… |
| `cadastro.forgot.back` | Voltar para entrar |
| `cadastro.forgot.sentTitle` | Confira seu email |
| `cadastro.forgot.sentText` | Se houver uma conta com <strong>{{email}}</strong>, enviamos as instruções. O link vale por 1 hora. |
| `cadastro.forgot.spamTip` | Não chegou? Confira a caixa de spam ou lixo eletrônico. |
| `cadastro.forgot.resend` | Enviar de novo |
| `cadastro.forgot.resendIn` | Enviar de novo em {{time}} |
| `cadastro.forgot.errors.email` | Informe um email válido. |
| `cadastro.forgot.errors.tooManyTitle` | Muitas tentativas. |
| `cadastro.forgot.errors.tooManyText` | Tente de novo em {{minutes}} min. |
| `cadastro.forgot.errors.network` | Não foi possível enviar agora. Confira sua conexão e tente de novo. |

### 17.10 Redefinir senha (`/redefinir-senha#token=…`)

Ao montar: lê o token do fragmento, `history.replaceState` sem o fragmento (R-06). Sem token → estado
**Link inválido** direto.

**Formulário**: `h1` **"Crie uma nova senha"** · campo **Nova senha** (`autocomplete="new-password"`,
"Mostrar senha", ajuda "Mínimo de 8 caracteres.") · **Confirme a nova senha** (erro "As senhas não
são iguais.") · `Notice info` `Lock`: "Depois de salvar, as sessões abertas com a senha antiga são
encerradas em todos os aparelhos." · `primary` `w-full` **"Salvar nova senha"** ("Salvando…"). Foco
inicial no primeiro campo.

**Sucesso** (`204`): círculo 72 px `success-soft` com `CircleCheck` 40 `success` · `h1` **"Senha
alterada"** (foco) · `body` "Agora é só entrar com a nova senha." · `primary` `w-full` **"Entrar"** →
`/entrar`. Enviamos também o email `password-changed`; a tela não precisa dizer.

**Link inválido** (`400 password_reset_invalid` ou sem token): círculo 72 px `danger-soft` com
`CalendarX` 40 `danger` · `h1` **"Este link não vale mais"** (foco) · `body` "O link para criar uma
nova senha expirou ou já foi usado. Peça outro: ele vale por 1 hora." · `primary` `w-full` **"Pedir
um novo link"** → `/esqueci-senha` · `tertiary` "Voltar para entrar". `role="alert"` não (a pessoa
acabou de abrir a página; o foco no `h1` basta).

| Chave sugerida | Texto |
|---|---|
| `cadastro.reset.title` | Crie uma nova senha |
| `cadastro.reset.password` | Nova senha |
| `cadastro.reset.passwordConfirmation` | Confirme a nova senha |
| `cadastro.reset.sessionsNotice` | Depois de salvar, as sessões abertas com a senha antiga são encerradas em todos os aparelhos. |
| `cadastro.reset.submit` | Salvar nova senha |
| `cadastro.reset.submitting` | Salvando… |
| `cadastro.reset.successTitle` | Senha alterada |
| `cadastro.reset.successText` | Agora é só entrar com a nova senha. |
| `cadastro.reset.signIn` | Entrar |
| `cadastro.reset.invalidTitle` | Este link não vale mais |
| `cadastro.reset.invalidText` | O link para criar uma nova senha expirou ou já foi usado. Peça outro: ele vale por 1 hora. |
| `cadastro.reset.requestNew` | Pedir um novo link |
| `cadastro.reset.back` | Voltar para entrar |

### 17.11 Convites com email (`/empresa/convites`)

**NewInvitationModal** — campo novo, **depois** de "Quantas pessoas podem usar este convite" e antes
do rodapé:

| Parte | Especificação |
|---|---|
| Campo | rótulo **"Email do convidado"** + `opt` "(opcional)"; `type="email"` `autocomplete="off"` `inputmode="email"` |
| Ajuda | "Com email, o Pontua envia o convite para a pessoa. Sem email, você compartilha o link." |
| Erro | "Informe um email válido." |
| Botão | sem email: `Link` "Gerar link" (como hoje); com email válido: `Mail` **"Gerar e enviar convite"** ("Gerando convite…") |

**Convite criado** (folha `ShareInvite`, invite.html var. 4): com email, `Notice success`
`CircleCheck` acima do link: "Convite enviado por email para **{email}**." O link, "Copiar link" e
"Compartilhar" continuam iguais.

**InvitationRow** — com `inviteeEmail`: linha `caption text-muted` com `Mail` 16: "{email} · email
enviado em 04/12 às 14:32" (sem `emailSentAt`: "{email} · envio em andamento"). Nas ações (só
convite **ativo** com email), antes de "Revogar": `tertiary sm` `Mail` **"Reenviar email"**
(`aria-label` "Reenviar o email do convite de {position} para {email}"), carregando "Reenviando…".

| Resposta de `send-email` | Feedback |
|---|---|
| `202` | toast `success` "Email reenviado para {email}."; a linha atualiza a data |
| `429 invitation_email_too_soon` | toast `warning` "Aguarde {seconds} s para reenviar este email." |
| `409 invitation_not_active` | toast `danger` "Este convite não está mais ativo." e a lista recarrega |
| sem conexão | botão `aria-disabled` + "Disponível com conexão" (já é o padrão da tela) |

**InvitePage** (`/convite/:token`): "Criar conta e aceitar" passa a levar a `/cadastro?convite=<token>`
(§17.2, modo convite); "Entrar e aceitar" sem mudança.

| Chave sugerida | Texto |
|---|---|
| `empresa.invitations.inviteeEmail` | Email do convidado |
| `empresa.invitations.optional` | (opcional) |
| `empresa.invitations.inviteeEmailHelp` | Com email, o Pontua envia o convite para a pessoa. Sem email, você compartilha o link. |
| `empresa.invitations.inviteeEmailError` | Informe um email válido. |
| `empresa.invitations.createAndSend` | Gerar e enviar convite |
| `empresa.invitations.createLink` | Gerar link |
| `empresa.invitations.creating` | Gerando convite… |
| `empresa.invitations.emailSentNotice` | Convite enviado por email para <strong>{{email}}</strong>. |
| `empresa.invitations.emailSentAt` | {{email}} · email enviado em {{date}} às {{time}} |
| `empresa.invitations.emailPending` | {{email}} · envio em andamento |
| `empresa.invitations.resend` | Reenviar email |
| `empresa.invitations.resendLabel` | Reenviar o email do convite de {{position}} para {{email}} |
| `empresa.invitations.resending` | Reenviando… |
| `empresa.invitations.resent` | Email reenviado para {{email}}. |
| `empresa.invitations.resendTooSoon` | Aguarde {{seconds}} s para reenviar este email. |
| `empresa.invitations.notActive` | Este convite não está mais ativo. |

### 17.12 Acessibilidade (Princípio IX)

- **Stepper**: `nav aria-label` + `ol`; `aria-current="step"` só no atual; situação escrita
  ("Concluído", "Agora", "Não se aplica no plano Grátis") — nunca só cor/ícone; no celular a lista
  continua no DOM como `sr-only` e o resumo visual é `aria-hidden`.
- **Foco**: a cada passo, foco no `h1` (`tabIndex=-1`) — exceto no passo 2, que foca o campo do
  código; telas de resultado (enviado, senha alterada, link inválido) focam o `h1`; ao abrir blocos
  recolhidos ("Alterar email", "Tenho um convite") o foco vai para o campo novo e, ao cancelar,
  volta ao gatilho. Nunca no `body`.
- **Anúncios**: `role="status"` para "Enviamos um novo código…", "Você já pode pedir um novo
  código." e espera do pagamento; `role="alert"` só para falha de envio (503), recusa/serviço
  indisponível e erro ao concluir. A contagem regressiva **não** é anunciada segundo a segundo.
- **Campos**: rótulos visíveis; erros com `aria-invalid` + `aria-describedby` (ajuda + erro);
  `autocomplete` correto (`name`, `email`, `new-password`, `one-time-code`); confirmação de senha
  com botão "Mostrar senha" próprio.
- **Alvos**: botões 48 px; `tertiary sm` 44 px ("Reenviar código", "Alterar email", "Esqueci minha
  senha", "Sair", "Trocar plano", "Reenviar email"); cartões de plano ≥ 88 px.
- **Desabilitado com motivo**: "Reenviar código em 0:42" (o próprio texto diz o motivo);
  "Confirmar código" bloqueado após 5 erros tem a mensagem do campo ligada por `aria-describedby`.
- **Movimento**: só spinners de carregamento, parados com `prefers-reduced-motion`.
- **Privacidade**: o token de redefinição sai da URL ao montar a página; o código nunca é guardado
  no `localStorage`.

## 18. Cartão com retorno automático — substituída pela feature 008

> **Substituída pela [§19](#19-pagamento--feature-008) (feature 008).** O cartão passa a ser digitado no
> próprio Pontua; o aviso antes de sair, o registro de retorno e `/pagamento/retorno` deixam de existir.
> O texto abaixo fica só como histórico.

Ajuste das §15.4 e §17.6 · mockup [`screens/card-return.html`](./screens/card-return.html)
(360 e 1280 px). O backend passa a pedir ao Asaas o redirecionamento automático para
`https://pontua.site/pagamento/retorno` depois do pagamento com cartão. Com isso, a fatura do Asaas
**deixa de abrir em nova aba**: o cliente sai do Pontua na mesma aba, paga e volta sozinho.

A direção continua **Expediente**. **Nenhum token novo e nenhum ícone novo** (todos já estão no
sprite: `ShieldCheck`, `Lock`, `ArrowLeftRight`, `CreditCard`, `LoaderCircle`, `CircleX`, `Receipt`,
`CloudOff`, `ChevronLeft`). Textos no namespace `pagamento`, exceto onde a chave indicada é de
`cadastro`. A coluna "Chave sugerida" é só sugestão; o `react-developer` pode ajustar os nomes,
nunca os textos. `{value}` = valor formatado ("R$ 99,90"); `{plan}` = nome + periodicidade em
minúscula ("Empresa mensal").

### 18.0 Decisões visuais

| Decisão | Motivo |
|---|---|
| Aviso **antes** de sair do Pontua, num diálogo de confirmação (`ConfirmModal`, §8.2) | sair do app na mesma aba é mudança de contexto (WCAG 3.2.5): a pessoa precisa saber para onde vai e que vai voltar. O aviso no corpo das instruções continua, mas o diálogo é o último ponto antes de sair |
| Três frases curtas com ícone, uma por ideia (ambiente seguro, privacidade, volta) | quem paga lê por varredura; cada linha responde a uma dúvida ("é seguro?", "vocês veem meu cartão?", "como eu volto?") |
| Primária com `Lock`, sem `ExternalLink` | não abre nova aba; o cadeado reforça "ambiente seguro" |
| No `PlanChangeModal`, o diálogo abre **por cima** da folha (diálogo aninhado do Radix) | trocar o conteúdo da folha perderia o passo 4 se a pessoa tocar "Voltar"; o diálogo aninhado é curto e fecha devolvendo o foco a "Pagar com cartão" |
| Página de retorno **sem botão** enquanto confere (até 30 s) e navegação automática no fim | a pessoa já pagou; não há decisão a tomar. Um botão "Continuar" ali seria só atrito |
| Spinner `LoaderCircle` na conferência, mesmo com a regra "sem spinner por minutos" da §15.0 | a espera tem teto de 30 s e a pessoa está olhando a tela; parado com `prefers-reduced-motion` |
| No assistente, a página de retorno usa o `SignupLayout` com o **passo 5 "Agora"** | o pagamento ainda não terminou do ponto de vista do cadastro; o passo 6 só aparece quando a conferência acaba |
| Fora do assistente, a página usa o `BareLayout` (barra com logo e "Minha conta") | é uma tela de passagem; o menu completo convidaria a sair antes da conferência |

### 18.1 PaymentInstructions — cartão (substitui o bloco "Cartão de crédito" da §15.4)

| Parte | Especificação |
|---|---|
| Valor | sem mudança (`captionCardMonthly`/`captionCardYearly`) |
| Aviso | `Notice info` `ShieldCheck`, **sem mudança de texto**: "**Você vai digitar o cartão no ambiente seguro do Asaas.** O Pontua não vê nem guarda os dados do cartão." |
| Botão | `primary` `w-full` `CreditCard` **"Pagar com cartão"**. Passa a ser **`button`** (não mais `a target="_blank"`), com `aria-haspopup="dialog"`. Sai o `ExternalLink` e sai o `sr-only` "(abre em nova aba)": o nome acessível é só "Pagar com cartão". Abre o `CardRedirectModal` (§18.2) |
| Dica (`caption text-muted`) | **texto novo**: "Ao concluir o pagamento, o Asaas traz você de volta ao Pontua. As renovações serão cobradas automaticamente neste cartão." |
| Sem `invoiceUrl` | botão omitido (como hoje) |
| Sem conexão | botão `aria-disabled` + `aria-describedby` → `caption` "Disponível com conexão" (padrão §0) |
| Estado vivo | `PaymentStatusLive` (§15.4) continua igual, abaixo das instruções: se a pessoa voltar pelo "voltar" do navegador sem pagar, a cobrança segue aguardando |

PIX, boleto e o caso "fatura genérica" (PIX/boleto sem instruções) **não mudam**: continuam em nova
aba com `ExternalLink` + "(abre em nova aba)". A chave `pagamento.instructions.newTab` continua em
uso por eles e por "Ver fatura" (§15.7).

| Chave | Texto |
|---|---|
| `pagamento.instructions.cardHint` (**alterada**) | Ao concluir o pagamento, o Asaas traz você de volta ao Pontua. As renovações serão cobradas automaticamente neste cartão. |
| `pagamento.instructions.cardPay` | Pagar com cartão (sem mudança) |
| `pagamento.instructions.cardNoticeStrong` / `cardNoticeText` | sem mudança |

### 18.2 CardRedirectModal (aviso antes de sair para o Asaas)

Composição: **`ConfirmModal`** (§8.2) com `variant="primary"`, `confirmIcon={Lock}`,
`cancelLabel` "Voltar", `confirmLoadingLabel` "Abrindo o Asaas…" e a lista abaixo em `children`.
Props sugeridas: `open`, `onOpenChange`, `payment: PaymentDetailInfo` (usa `invoiceUrl`,
`amountCents`, `paymentId`), `planLabel`, `origin: "signup" | "plan"`.

| Parte | Especificação |
|---|---|
| Título (`Dialog.Title`, `h2`) | **"Pagar no ambiente seguro do Asaas"** |
| Descrição (`Dialog.Description`, `body`) | "Você vai sair do Pontua por alguns instantes para pagar **{value}** ({plan})." — valor `tabular-nums` |
| Lista (`ul`, `gap-3`, sem marcador) | três `li` em grade `20px 1fr`, ícone 20 px `text-primary` `aria-hidden` + `body-sm text-text`: `ShieldCheck` "Você vai digitar o cartão no ambiente seguro do Asaas." · `Lock` "O Pontua não vê nem guarda os dados do cartão." · `ArrowLeftRight` "Ao concluir, você volta automaticamente ao Pontua." A lista fica numa caixa `surface-2` `rounded-md` padding 12/14 |
| Nota (`caption text-muted`) | "Se desistir, use o botão voltar do navegador. A cobrança continua em aberto." |
| Rodapé | `primary` `Lock` **"Ir para o pagamento seguro"** · `secondary` **"Voltar"**. < 1024: empilhados `w-full`, primária **em cima**; ≥ 1024: lado a lado à direita, primária à direita (regra §8.2) |
| Fechar | `X` 44 px "Fechar", `Esc` e toque no scrim fecham = "Voltar". Nada é gravado |
| Foco inicial | **"Ir para o pagamento seguro"** (`variant="primary"` da §8.2). Ao fechar, foco volta a "Pagar com cartão" |
| < 1024 | folha inferior (§8.1) com alça; altura do conteúdo (cabe sem rolagem em 360 × 640); rodapé com `padding-bottom` safe-area |
| ≥ 1024 | diálogo central 480 px |
| Aninhado (`/empresa/plano`, passo 4 do `PlanChangeModal`) | segundo `Modal` por cima da folha do passo 4: scrim próprio sobre a folha, `z` acima dela. `Esc` fecha **só** o diálogo de cima. No passo 5 do assistente (página) é um modal comum |

**Confirmar** ("Ir para o pagamento seguro"):
1. Grava o registro de retorno (§18.3) em `localStorage`.
2. Estado carregando: botão "Abrindo o Asaas…" com `LoaderCircle` (`aria-busy`), "Voltar", `X` e
   `Esc` desabilitados (como "Gerando cobrança…" da §15.5).
3. `window.location.assign(invoiceUrl)` — **mesma aba**. A promise do `onConfirm` não resolve (a
   página sai).
4. Voltando pelo "voltar" do navegador (página restaurada do *bfcache*, `pageshow` com
   `persisted=true`): fechar o diálogo e limpar o carregando; o registro de retorno fica (vale até
   expirar).

| Chave sugerida | Texto |
|---|---|
| `pagamento.cardRedirect.title` | Pagar no ambiente seguro do Asaas |
| `pagamento.cardRedirect.description` | Você vai sair do Pontua por alguns instantes para pagar <strong>{{value}}</strong> ({{plan}}). |
| `pagamento.cardRedirect.secure` | Você vai digitar o cartão no ambiente seguro do Asaas. |
| `pagamento.cardRedirect.privacy` | O Pontua não vê nem guarda os dados do cartão. |
| `pagamento.cardRedirect.comeBack` | Ao concluir, você volta automaticamente ao Pontua. |
| `pagamento.cardRedirect.giveUp` | Se desistir, use o botão voltar do navegador. A cobrança continua em aberto. |
| `pagamento.cardRedirect.confirm` | Ir para o pagamento seguro |
| `pagamento.cardRedirect.confirming` | Abrindo o Asaas… |
| `pagamento.cardRedirect.back` | Voltar |

### 18.3 Registro de retorno (sugestão para o `react-developer`)

O Asaas não devolve na URL de retorno nada que identifique a contratação; a página depende de um
registro local gravado ao confirmar o diálogo. Sugestão: `localStorage` **`pontua:paymentReturn`**
= `{ paymentId, companyId, origin: "signup" | "plan", planCode, billingPeriod, createdAt }`,
válido por **2 h**. É lido e **apagado** pela página de retorno em qualquer desfecho; registro
vencido ou de outra empresa sem acesso = "sem informação" (§18.4, estado E). Sem dados de cartão,
nada sensível (o `paymentId` já é visível na lista de cobranças).

`localStorage` e não `sessionStorage`: no PWA instalado, alguns sistemas abrem a volta do Asaas
numa aba do navegador e não na janela do app. Mesmo assim, em iOS o armazenamento do app instalado
e o do Safari são separados — por isso o estado E existe e não é tratado como erro.

### 18.4 PaymentReturnPage (`/pagamento/retorno`)

Rota autenticada (sem sessão → guarda atual leva a `/entrar` e volta para cá). Chunk fora do
precache, como as demais telas de pagamento. Layout pelo registro: `origin = "signup"` →
**`SignupLayout`** com `step={5}` (passo 5 "Agora", §17.1); `origin = "plan"` ou sem registro →
**`BareLayout`**. Conteúdo alinhado à esquerda, largura do `pub-card` (480 px) / `max-w-form`.

**Conferência**: `GET payments/{paymentId}` na hora e depois a cada **3 s**, por até **30 s** de
tela visível (pausa com `document.visibilityState = "hidden"` e sem conexão; retoma ao voltar).
Erro de rede/5xx numa consulta: ignora e tenta na próxima. Nenhuma consulta altera texto na tela.

| Situação da cobrança | Desfecho |
|---|---|
| `confirmed` | **Assistente**: `navigate("/cadastro/concluir", { replace: true })` com o selo **Confirmado** (§17.7). **Plano**: recarrega `PlanOverview` e a empresa ativa; `navigate("/empresa/plano", { replace: true })` + toast `success` (abaixo) |
| `pending` depois de 30 s (ou todas as consultas falharam) | **Assistente**: `/cadastro/concluir` com o selo **Aguardando pagamento** + `Notice warning` atual + linha de cartão (abaixo). **Plano**: `/empresa/plano` + toast `warning` (abaixo); o bloco "Cobrança pendente" (§15.6) mostra a cobrança |
| `declined` | estado **C — Não aprovado** nesta página |
| `canceled`, `overdue`, `refunded` | estado **D — Cobrança não vale mais** nesta página |
| `404`/`403` da cobrança, registro ausente ou vencido | estado **E — Sem informação** nesta página |

**Estados da página**

| Estado | Ícone (círculo 72 px, `aria-hidden`) | Título `h1` | Texto | Ações |
|---|---|---|---|---|
| **A. Conferindo** (0–12 s) | `primary-soft` + `LoaderCircle` 40 `primary` girando (`motion-reduce:animate-none`) | **"Confirmando seu pagamento…"** | `body`: "Estamos conferindo com o Asaas se o pagamento de **{plan}** foi aprovado." · `caption text-muted` (região viva, abaixo): "Isso leva só alguns segundos. Não feche esta tela." | nenhuma |
| **B. Conferindo, demorando** (12–30 s) | igual | igual | igual; a região viva troca **uma vez** para "Ainda estamos conferindo. Falta pouco." | nenhuma |
| **A/B sem conexão** | igual, ícone parado | igual | no lugar da região viva, `Notice offline` `CloudOff`: "Sem conexão. A confirmação continua quando a internet voltar." (o tempo pausa) | nenhuma |
| **C. Não aprovado** | `danger-soft` + `CircleX` 40 `danger` | **"O pagamento não foi aprovado"** | assistente: "O Asaas não aprovou o pagamento com este cartão. A empresa continua no plano Grátis." · plano: "O Asaas não aprovou o pagamento com este cartão. Seu plano não mudou." + `caption text-muted` "Confira os dados do cartão ou escolha PIX ou boleto." | assistente: `primary` `RefreshCw` **"Tentar de novo"** (→ `/cadastro/pagamento`, seção B) · `tertiary` **"Pagar depois"** (→ `/cadastro/concluir` com "Pendente"). Plano: `primary` `RefreshCw` **"Tentar de novo"** (→ `/empresa/plano`) |
| **D. Cobrança não vale mais** | `danger-soft` + `CircleX` 40 `danger` | **"Esta cobrança não vale mais"** | "Ela foi cancelada ou venceu antes da confirmação. Gere uma nova para continuar." | iguais ao estado C |
| **E. Sem informação** | `primary-soft` + `Receipt` 40 `primary` | **"Não encontramos este pagamento"** | "Não conseguimos ligar esta volta do Asaas a uma contratação feita neste aparelho. Se você pagou, a confirmação aparece na tela do plano em alguns minutos." + `caption text-muted` "O Asaas também envia o comprovante para o email de cobrança." | `primary` **"Ver meu plano"** (→ `/empresa/plano`). Se o usuário ainda está no assistente (onboarding pendente): **"Voltar ao cadastro"** (→ `/cadastro/pagamento`) no lugar |

Ordem no DOM e na tela: círculo → `h1` → texto → região viva/aviso → ações. Botões `w-full` < 1024;
≥ 1024 com largura do conteúdo, alinhados à esquerda.

**Toasts em `/empresa/plano`** (sonner, §8.3):

| Desfecho | Tipo | Título | Descrição |
|---|---|---|---|
| Confirmado | `success` (4 s) | Pagamento confirmado. (`pagamento.confirmed.announce`) | Plano alterado para {plan}. (`pagamento.confirmed.planChanged`, só o nome do plano) |
| Aguardando | `warning` (6 s) | Ainda não recebemos a confirmação do pagamento. | O plano muda assim que o Asaas confirmar. Acompanhe em Cobrança pendente. |

**`/cadastro/concluir` aguardando, vindo do cartão**: abaixo do `Notice warning` da §17.7, linha
`caption text-muted`: "Pagamentos com cartão costumam ser confirmados em poucos minutos."

| Chave sugerida | Texto |
|---|---|
| `pagamento.return.checkingTitle` | Confirmando seu pagamento… |
| `pagamento.return.checkingText` | Estamos conferindo com o Asaas se o pagamento de <strong>{{plan}}</strong> foi aprovado. |
| `pagamento.return.checkingHint` | Isso leva só alguns segundos. Não feche esta tela. |
| `pagamento.return.checkingSlow` | Ainda estamos conferindo. Falta pouco. |
| `pagamento.return.offline` | Sem conexão. A confirmação continua quando a internet voltar. |
| `pagamento.return.declinedTitle` | O pagamento não foi aprovado |
| `pagamento.return.declinedSignup` | O Asaas não aprovou o pagamento com este cartão. A empresa continua no plano Grátis. |
| `pagamento.return.declinedPlan` | O Asaas não aprovou o pagamento com este cartão. Seu plano não mudou. |
| `pagamento.return.declinedHint` | Confira os dados do cartão ou escolha PIX ou boleto. |
| `pagamento.return.invalidTitle` | Esta cobrança não vale mais |
| `pagamento.return.invalidText` | Ela foi cancelada ou venceu antes da confirmação. Gere uma nova para continuar. |
| `pagamento.return.retry` | Tentar de novo |
| `pagamento.return.unknownTitle` | Não encontramos este pagamento |
| `pagamento.return.unknownText` | Não conseguimos ligar esta volta do Asaas a uma contratação feita neste aparelho. Se você pagou, a confirmação aparece na tela do plano em alguns minutos. |
| `pagamento.return.unknownHint` | O Asaas também envia o comprovante para o email de cobrança. |
| `pagamento.return.seePlan` | Ver meu plano |
| `pagamento.return.backToSignup` | Voltar ao cadastro |
| `pagamento.return.pendingToastTitle` | Ainda não recebemos a confirmação do pagamento. |
| `pagamento.return.pendingToastText` | O plano muda assim que o Asaas confirmar. Acompanhe em Cobrança pendente. |
| `cadastro.done.cardPendingHint` | Pagamentos com cartão costumam ser confirmados em poucos minutos. |
| `cadastro.payment.payLater` | Pagar depois (já existe, reaproveitada no estado C) |

### 18.5 Acessibilidade (Princípio IX)

- **Mudança de contexto avisada** (WCAG 3.2.5): sair para o Asaas só acontece pela ação explícita
  "Ir para o pagamento seguro", depois de um diálogo que diz para onde vai e como volta.
- **Diálogo**: `Dialog.Title` e `Dialog.Description` ligados; lista com ícones `aria-hidden` (o texto
  diz tudo); foco preso; foco inicial na primária; `Esc`/`X`/scrim = "Voltar"; foco volta a
  "Pagar com cartão". Aninhado: `Esc` fecha só o de cima. Carregando: `aria-busy` no botão e
  fechamento desabilitado.
- **Página de retorno — anúncios sem repetição**: ao montar, foco no `h1` (`tabIndex=-1`), que já
  é lido ("Confirmando seu pagamento…"). A `caption` abaixo é `p role="status" aria-live="polite"
  aria-atomic="true"` **renderizada já com o texto inicial** (não é anunciada ao aparecer) e muda
  **no máximo uma vez** ("Ainda estamos conferindo. Falta pouco."). As consultas a cada 3 s nunca
  tocam no DOM. Sem contagem regressiva, sem barra de progresso.
- **Desfechos**: navegação → o destino se anuncia (assistente: foco no `h1` "Tudo pronto"; plano:
  toast na região `aria-live` do sonner e foco no título "Seu plano", como no fechamento do modal da
  §15.4). Estados C/D/E trocam o conteúdo e movem o foco para o novo `h1`; **sem** `role="alert"`
  (a pessoa está olhando a tela; o foco basta).
- **Nada só por cor**: cada estado tem título escrito + ícone de forma diferente (`LoaderCircle`,
  `CircleX`, `Receipt`).
- **Movimento**: `LoaderCircle` gira só sem `prefers-reduced-motion`; nada mais se move.
- **Alvos**: botões 48 px (`h-control`); `X` 44 px.
- **Contraste**: só combinações já validadas na §15.10/REVIEW (texto `text` sobre `surface-2`,
  `primary` sobre `primary-soft`, `danger` sobre `danger-soft`, `caption text-muted` sobre `bg`).

## 19. Pagamento — feature 008

Tarefa T004 da feature [`008-pagamento-padrao-skill`](../../specs/008-pagamento-padrao-skill/spec.md)
(US1, US2, US6, US7) · contrato de telas
[`ui-routes.md`](../../specs/008-pagamento-padrao-skill/contracts/ui-routes.md) (fonte da verdade dos
textos) e [`api.md`](../../specs/008-pagamento-padrao-skill/contracts/api.md) (códigos e mensagens fixas)
· mockup [`screens/payment-008.html`](./screens/payment-008.html) (360 e 1280 px, var. 1–23) ·
contraste e foco em [`REVIEW.md`](./REVIEW.md#feature-008--revisão-de-contraste-e-foco-t005).

O pagamento acontece **inteiro dentro do Pontua**: cartão digitado num formulário próprio, cartão
salvo, PIX (QR + copia e cola) e boleto (linha digitável + PDF baixado pela API do Pontua). **Nada abre
página externa, nada abre nova aba**, e nenhum texto, chave de i18n, nome de arquivo ou comentário cita
a instituição de pagamento — quando for preciso nomeá-la: "instituição de pagamento parceira".

A direção continua **Expediente**. **Nenhum token novo.** Um ícone novo do lucide: `ScanSearch` (selo
"Em revisão"); os demais já existem (`CreditCard`, `Lock`, `ShieldCheck`, `QrCode`, `Barcode`, `Copy`,
`Download`, `Hourglass`, `Clock`, `RefreshCw`, `Trash2`, `CalendarX`, `CircleX`, `CircleCheck`, `Info`,
`TriangleAlert`, `ArrowLeftRight`, `LoaderCircle`). Textos no namespace `pagamento`
(`pagamento.pt-BR.json` reescrito). A coluna "Chave sugerida" é sugestão: o `react-developer` pode
renomear chaves, nunca mudar textos.

### 19.0 O que esta seção substitui

| Antes | Agora |
|---|---|
| §15.4 bloco "Cartão de crédito" e §18.1 (botão "Pagar com cartão" que sai do app) | §19.5 `CreditCardForm` + §19.4 `SavedCardOption` |
| §18.2 `CardRedirectModal`, §18.3 registro de retorno, §18.4 `PaymentReturnPage` (`/pagamento/retorno`) | **removidos**. `/pagamento/retorno` só redireciona para `/empresa/plano` (links antigos) |
| §15.4 PIX/boleto (`PaymentInstructions`) com "Abrir boleto (PDF)" em nova aba | §19.6 `PixPanel` e §19.7 `BoletoPanel` ("Baixar boleto (PDF)" pela API, sem `ExternalLink`) |
| §15.7 "Ver fatura" (link externo) | §19.11.1 `PaymentsList` sem nenhum link externo |
| §15.2 nota de privacidade que nomeava a instituição | "Usados só para emitir as cobranças pela instituição de pagamento parceira. O documento aparece mascarado no Pontua." |
| §15.5 `422 payment_declined` / `503 payment_gateway_unavailable` | `402 payment_refused` / `503 payment_unavailable` (§19.9) |
| Consulta da espera a cada 5 s (§15.4) | a cada **3 s**, por até **30 min** com o passo aberto (§19.8) |
| §17.6 seção C com cartão que saía do app | o `StepPayment` usa os mesmos componentes desta seção (§19.13) |

Mockups antigos que mostram a saída do app ([`payment.html`](./screens/payment.html) var. 8 e os links
"Ver fatura"/"Abrir boleto", e toda a [`card-return.html`](./screens/card-return.html)) ficam como
histórico e estão marcados como substituídos no [índice](./screens/index.html).

### 19.1 Decisões visuais

| Decisão | Motivo |
|---|---|
| Bandeira = **selo `bg-brand`** (`surface-2` + `text`) com `CreditCard` 14 px + nome escrito ("Visa"); em linha, `CreditCard` 16 `text-muted` + "Visa •••• 4242" | Princípio IX: nunca só logo ou cor. Logos de bandeira são marcas de terceiros e mudam de cor; o nome escrito é lido por todos e pelo leitor de tela |
| Selo da bandeira **ao lado do rótulo** "Número do cartão", não dentro do campo | dentro do campo disputa espaço com o número em 360 px; ao lado do rótulo não desloca nada ao aparecer |
| Formulário em **dois grupos** (`fieldset` "Dados do cartão" / "Titular do cartão") | o titular vem pré-preenchido; separar mostra o que falta digitar e dá contexto ao leitor de tela |
| Validade num campo só (`MM/AA`, `autocomplete="cc-exp"`) | mais rápido no teclado numérico e é o que os gerenciadores de senha preenchem melhor; a API recebe mês e ano separados (o app divide) |
| Botão "Pagar R$ 73,30" com `Lock`, primário; "Voltar" terciário | o valor no botão evita surpresa; o cadeado reforça segurança sem texto extra |
| Crédito proporcional em `success` com sinal "−" (U+2212) | o sinal e o rótulo "Crédito de…" carregam o sentido; a cor só reforça (5,45:1 sobre `surface-2`) |
| Recusa no **topo do formulário**, não no rodapé | depois da recusa o foco vai para o número (limpo); o aviso precisa estar logo acima de onde a pessoa está |
| Recusas e "cartão salvo indisponível" = `danger`; "cartão não pôde ser salvo" = **neutro** (`neutral-soft` + `Info`) | a compra deu certo; um vermelho ali faria parecer que falhou |
| Pagamento desligado = `warning` (`TriangleAlert`), não `danger` | é temporário e não é culpa da pessoa |
| Remover cartão salvo com **confirmação em linha** (caixa `warning-soft` no próprio bloco), não modal | contrato; ação curta e reversível (basta salvar outro cartão) |
| "Em revisão" = `warning` + `ScanSearch`; "Expirada" = `neutral` + `CalendarX` | "em revisão" ainda pode virar paga (mesma família de "Aguardando"); "expirada" não pede ação (gera-se outra), então não é vermelho como "Vencida" |

Formatação: valores `Intl.NumberFormat("pt-BR", { style: "currency", currency: "BRL" })`; valor
negativo **sempre** "− R$ 26,60" (U+2212 + `&nbsp;`), nunca "-R$" nem "R$ -26,60"; `tabular-nums` em
todo valor. Final do cartão "•••• 4242" (4 × U+2022). Bandeira (`brand` em maiúsculas na API) → texto:

| `brand` | Texto |
|---|---|
| `VISA` | Visa |
| `MASTERCARD` | Mastercard |
| `ELO` | Elo |
| `AMEX` | American Express |
| `HIPERCARD` | Hipercard |
| `DINERS` | Diners |
| `DISCOVER` | Discover |
| `JCB` | JCB |
| outro / vazio | Cartão (no formulário o selo não aparece) |

Leitura acessível de "Visa •••• 4242": pontos em `aria-hidden` + `sr-only` "final" → lido "Visa final
4242". Valor negativo: `<span aria-hidden="true">−&nbsp;</span><span class="sr-only">menos </span>R$ 26,60`.

### 19.2 Estados comuns (todas as peças desta seção)

| Estado | Regra |
|---|---|
| **Padrão** | conforme cada peça |
| **Foco** | anel `focus` 3 px + recuo 2 px (§0). Sobre `surface` 5,18 · `surface-2` 4,51 · `primary-soft` 4,40 · `warning-soft` 4,64 · `danger-soft` 4,53 |
| **Erro de campo** | §7.1: borda 2 px `danger`, `CircleAlert` 16 + mensagem fixa (tabela de `api.md`) abaixo, `aria-invalid="true"`, `aria-describedby="{id-erro} {id-ajuda}"`. No envio, foco no primeiro campo com erro. Mensagens **nunca** repetem o valor |
| **Enviando** | primário em gerúndio + `LoaderCircle` (`aria-busy`), mesma largura; campos `readOnly`; "Voltar", `X` e `Esc` desabilitados; nenhum reenvio |
| **Recusado** | `Notice danger` `role="alert"` com `CircleX` (§19.5, §19.9) |
| **Em análise / aguardando** | caixa `warning-soft` + `Hourglass` estático em `role="status"` (§19.8) |
| **Confirmado** | estado confirmado da §15.4 (círculo 72 px `success-soft`) + linha do cartão quando houver |
| **Pagamento indisponível** | `Notice danger role="alert"` depois de uma ação; `Notice warning role="note"` quando já se sabe ao abrir (`paymentMode = disabled`) |
| **Sem conexão** | botões de pagar/baixar/remover `aria-disabled` + `aria-describedby` → "Disponível com conexão" (§0) |

Alvos: botões 48 px (`sm` 44); campos 48 px; caixa "Salvar este cartão…" — caixa visual 24 px, alvo =
linha inteira ≥ 48 px; links terciários ("Usar outro cartão") 44 px; opções do picker 72 px.

### 19.3 ProrationSummary

Props: `preview: PlanPreviewInfo`, `currentPlanName`, `targetPlanName`, `billingPeriod`. Usado no
**passo 1** (Resumo) do `PaymentSteps` — substitui o `dl` da §13.9/§15.5 quando há cobrança imediata.
Mockup var. 1.

| Parte | Especificação |
|---|---|
| Caixa | `dl` em grade `1fr auto`, `surface-2`, `rounded-md`, padding 12/14, 15 px; rótulos `text-muted` 600 à esquerda, valores 650 `tabular-nums` à direita |
| Linhas | **Plano** "Empresa" · **Periodicidade** "Mensal"/"Anual" · **Preço cheio** `listAmountCents` · **Crédito de {prorationDays} dias do plano {atual}** "− R$ 26,60" em `success` (só se `prorationCreditCents > 0`; sem crédito a linha some — contratação a partir do Grátis ou empresa bloqueada) · **Total agora** (borda superior `separator`, `title-sm` 750, `text`) `totalAmountCents` · **Próxima cobrança** `nextChargeAmountCents` + `caption` "em 10/01/2027" (`nextChargeDate`) |
| Mínimo | `minimumApplied = true`: `caption text-muted` logo abaixo da caixa: "Valor mínimo por cobrança: R$ 5,00." (`payments.minimumChargeCents`) |
| Legenda | `caption text-muted`: "O crédito vale pelos dias não usados do plano atual e só entra nesta cobrança. O plano muda assim que o pagamento for confirmado, com vigência de 1 mês a partir da confirmação." (anual: "de 12 meses"). Sem crédito: só a segunda frase |
| Carregando | skeleton da caixa (5 linhas) com `aria-busy`; "Continuar" `aria-disabled` até chegar |
| Erro da prévia | `ErrorState` compacto "Não foi possível calcular o valor. Tente de novo." + "Tentar de novo"; "Continuar" desabilitado |
| A11y | `dl`/`dt`/`dd` reais; "−" com `sr-only` "menos" (§19.1) |

| Chave sugerida | Texto |
|---|---|
| `pagamento.proration.plan` · `period` · `list` · `total` · `next` | Plano · Periodicidade · Preço cheio · Total agora · Próxima cobrança |
| `pagamento.proration.credit` | Crédito de {{days}} dias do plano {{plan}} |
| `pagamento.proration.nextDate` | em {{date}} |
| `pagamento.proration.minimum` | Valor mínimo por cobrança: {{value}}. |
| `pagamento.proration.hint` | O crédito vale pelos dias não usados do plano atual e só entra nesta cobrança. |

### 19.4 SavedCardOption

Props: `card: SavedCardInfo`, `amountCents`, `onPay()`, `onUseOther()`, `busy`. Aparece no passo de
pagamento com cartão quando `overview.savedCard` existe **e** `payments.savedCardEnabled`. Vem
**selecionado** (é o padrão para pagar com cartão). Mockup var. 3 e 23.

| Parte | Especificação |
|---|---|
| Caixa | mín. 72 px, borda 2 px `primary`, fundo `primary-soft`, `rounded-lg`; quadrado 40 px `surface` com `CreditCard` 24 `primary`; título `body` 700 "Visa •••• 4242"; descrição `body-sm text-muted` "Cartão salvo em 10/11/2026. Não precisa digitar nada."; `CircleCheck` 20 `primary` à direita + `sr-only` "selecionado". `role="group" aria-label="Cartão selecionado"` (não é rádio: não há o que alternar) |
| Botão | `primary` `w-full` `Lock` **"Pagar R$ 73,30 com Visa •••• 4242"** — sem código de segurança. Enviando: "Pagando…" (§19.2) |
| Outro cartão | `tertiary` `CreditCard` **"Usar outro cartão"** (44 px) → troca a área pelo `CreditCardForm`, que ganha no topo o link `ChevronLeft` "Usar o Visa •••• 4242 salvo". Foco: no número do cartão / no botão de pagar ao voltar |
| Nota | a mesma nota de segurança do formulário (§19.5) |
| `402 payment_refused` (cartão salvo) | abre o `CreditCardForm` com `Notice danger` "**O cartão salvo foi recusado. Use outro cartão.**" + "Seu plano continua {plano}."; o cartão **continua salvo** (o link de volta continua); foco no número |
| `400 saved_card_unavailable` | recarrega `PlanOverview` (sem cartão salvo) e abre o `CreditCardForm` com a mensagem da API em `Notice danger`; sem link de volta e sem a ajuda de substituição |

### 19.5 CreditCardForm

Props: `amountCents?` (ausente = troca do cartão das renovações), `holderDefaults` (nome, e-mail e,
quando houver, CPF/CNPJ completo), `savedCard?`, `savedCardEnabled`, `submitLabel`, `onSubmit(info)`,
`serverError?`, `fieldErrors?`. **Valores só em `useState` deste componente**; limpos após o envio
(sucesso ou recusa) e ao desmontar; nunca em Context, storage, URL ou `console` (contrato).
Mockup var. 4–11 e 22.

Estrutura: `form noValidate aria-label="Cartão de crédito"`; o botão de envio fica no rodapé do
modal/seção com `form="{id}"`.

| Grupo / campo | Especificação |
|---|---|
| `fieldset` **"Dados do cartão"** (`legend` `title-sm` 700) | — |
| Número do cartão | `inputMode="numeric"`, `autoComplete="cc-number"`, fonte mono, máscara em grupos de 4 (Amex 4-6-5), até 19 dígitos. Na linha do rótulo, à direita, o **selo da bandeira** (`bg-brand`: `CreditCard` 14 + nome) assim que o prefixo for reconhecido por `cardRules.ts`; o selo tem `id` e entra no `aria-describedby` do campo; **sem** `aria-live` (não anunciar a cada tecla). Erro: "Número do cartão inválido." |
| Nome impresso no cartão | `autoComplete="cc-name"`, `autoCapitalize="characters"`, `spellCheck={false}`. Erro: "Informe o nome impresso no cartão." |
| Validade · Código de segurança (lado a lado desde 360 px) | Validade: `inputMode="numeric"`, `autoComplete="cc-exp"`, `placeholder="MM/AA"`, barra inserida ao digitar; ajuda "Mês e ano (MM/AA)."; erro "Validade do cartão vencida." · Código: `inputMode="numeric"`, `autoComplete="cc-csc"`, 3–4 dígitos; ajuda "3 ou 4 dígitos."; erro "Código de segurança inválido." |
| `fieldset` **"Titular do cartão"** + `caption text-muted` "Preenchido com os dados de cobrança. Altere se o titular for outra pessoa." | — |
| Nome do titular | `autoComplete="name"`, pré-preenchido |
| E-mail | `type="email"`, `autoComplete="email"`, pré-preenchido |
| CPF ou CNPJ | máscara e ajuda dinâmica da §15.2 ("CPF." / "CNPJ."), `autoComplete="off"`. Pré-preenchido **só se o app tiver o valor completo** (digitado no passo de dados de cobrança do mesmo fluxo); a API devolve o documento mascarado, então nos demais casos o campo vem vazio com ajuda "Nos dados de cobrança: 12.\*\*\*.\*\*\*/0001-\*\*." (ver pendência no fim desta seção). Erro "CPF ou CNPJ inválido." |
| Telefone | `type="tel"`, `autoComplete="tel"`, máscara `(11) 3456-7890` / `(11) 91234-5678`; ajuda "Com DDD."; erro "Telefone inválido." |
| CEP · Número do endereço (lado a lado) | CEP: `inputMode="numeric"`, `autoComplete="postal-code"`, máscara `00000-000`, erro "CEP inválido." · Número: sem `autoComplete` (não há token), 1–10 caracteres, erro "Informe o número do endereço." |
| ≥ 1024 | o modal deste passo usa **640 px**; o titular vira grade de 2 colunas (Nome · E-mail / CPF ou CNPJ · Telefone / CEP · Número). < 1024 tudo em coluna, exceto Validade/Código e CEP/Número |
| Salvar cartão | caixa 24 px (borda 2 px `border`; marcada `primary` + `Check` branco), **desmarcada**, alvo = linha inteira ≥ 48 px: "Salvar este cartão para as próximas compras". Com cartão já salvo: ajuda abaixo do texto (`aria-describedby`) "Este cartão vai substituir o Visa •••• 4242 salvo.". **Oculta** com `savedCardEnabled = false` |
| Nota de segurança | `caption text-muted` com `ShieldCheck` 16 `primary`: "Pagamentos processados por instituição de pagamento parceira, com certificação PCI-DSS. Guardamos só uma referência segura do cartão, a bandeira e o final, e só se você pedir." |
| Botão | `primary` `Lock` **"Pagar R$ 73,30"**. Troca do cartão das renovações: **"Usar este cartão nas renovações"** + `caption` "Nada é cobrado agora. Vale a partir da próxima cobrança de renovação, inclusive a que estiver em aberto." |

Validação local (espelho de `PaymentCardRules`, só como ajuda): no `blur` depois da primeira digitação
e no envio; nunca a cada tecla. O erro some ao corrigir.

Estados e respostas (avisos em `Notice` no topo do formulário, logo abaixo do valor, `role="alert"`,
exceto onde indicado):

| Situação | Comportamento |
|---|---|
| Padrão | campos do cartão vazios, titular pré-preenchido; botão habilitado; foco no `h2` do passo (§15.5) |
| Foco | anel §0; ordem: número → nome → validade → código → titular… → salvar → Voltar → Pagar |
| Erro de campo (local ou `400` com `campo`) | §19.2; nenhum envio com erro local |
| Enviando | "Pagando…" (troca das renovações: "Salvando…"); campos `readOnly`; `X`/`Esc`/"Voltar" desabilitados |
| `402 payment_refused` (digitado) | `CircleX` "**O cartão foi recusado. Use outro cartão.**" + "Seu plano continua {plano}. Os dados do titular foram mantidos."; **limpa número, validade e código**; mantém nome impresso, titular e a caixa; foco no número |
| `400 card_invalid` | `CircleAlert` "**Não foi possível processar o cartão. Confira os dados.**" + "Nada foi cobrado. Digite o código de segurança de novo."; mantém tudo **exceto o código**; foco no número |
| `503 payment_unavailable` / `500` | aviso **acima do rodapé**: "**Pagamento temporariamente indisponível. Tente de novo mais tarde.**" (500: "Não foi possível concluir o pagamento agora. Tente de novo em instantes.") + "Nada foi cobrado e seu plano não mudou."; **mantém os campos** (nada foi recusado); primário vira `RefreshCw` "Tentar de novo" (reenvia) |
| `409 payment_pending` | mostra a espera/painel da cobrança devolvida com `Notice info` "Já existe um pagamento aguardando para esta contratação." |
| `202 pending` (em análise) | limpa os campos; passo vira a espera de cartão (§19.8) |
| `200 applied` | limpa os campos; estado confirmado (§19.8) |

| Chave sugerida | Texto |
|---|---|
| `pagamento.card.groupCard` · `groupHolder` | Dados do cartão · Titular do cartão |
| `pagamento.card.number` · `holderName` · `expiry` · `cvv` | Número do cartão · Nome impresso no cartão · Validade · Código de segurança |
| `pagamento.card.expiryHelp` · `cvvHelp` · `phoneHelp` | Mês e ano (MM/AA). · 3 ou 4 dígitos. · Com DDD. |
| `pagamento.card.holderHint` | Preenchido com os dados de cobrança. Altere se o titular for outra pessoa. |
| `pagamento.card.holder*` | Nome do titular · E-mail · CPF ou CNPJ · Telefone · CEP · Número do endereço |
| `pagamento.card.save` · `saveReplaces` | Salvar este cartão para as próximas compras · Este cartão vai substituir o {{card}} salvo. |
| `pagamento.card.security` | Pagamentos processados por instituição de pagamento parceira, com certificação PCI-DSS. Guardamos só uma referência segura do cartão, a bandeira e o final, e só se você pedir. |
| `pagamento.card.pay` · `paying` · `payWithSaved` | Pagar {{value}} · Pagando… · Pagar {{value}} com {{card}} |
| `pagamento.card.useOther` · `useSaved` | Usar outro cartão · Usar o {{card}} salvo |
| `pagamento.card.savedDesc` | Cartão salvo em {{date}}. Não precisa digitar nada. |
| `pagamento.card.refusedKeep` | Seu plano continua {{plan}}. Os dados do titular foram mantidos. |
| `pagamento.card.invalidHint` | Nada foi cobrado. Digite o código de segurança de novo. |
| `pagamento.card.renewalSubmit` · `renewalHint` | Usar este cartão nas renovações · Nada é cobrado agora. Vale a partir da próxima cobrança de renovação, inclusive a que estiver em aberto. |

**Pendência (contrato):** o `ui-routes.md` pede CPF/CNPJ do titular pré-preenchido, mas `GET
billing-profile` só devolve o documento mascarado. Opções: (a) a API aceita `creditCardHolder.cpfCnpj`
vazio = usar o dos dados de cobrança (o campo vira "opcional" com a ajuda "Deixe em branco para usar o
dos dados de cobrança: 12.\*\*\*…"), ou (b) o campo vem vazio (decisão acima). O design prefere (a).

### 19.6 PixPanel

Props: `payment: PaymentDetailInfo` (`pix.copyPaste`, `pix.qrCodeImage`, `pix.expiresAt`,
`amountCents`). Arranjo da §15.4 PIX, com as mudanças abaixo. Mockup var. 15.

- Valor `title-lg` + `caption` "{plano periodicidade}".
- Validade de 24 h: `Clock` 16 + "Válido até 11/12/2026 às 14:32." (`DD/MM/AAAA às HH:mm`, hora local).
- QR: `img` com `alt="QR code PIX para pagar {valor}"`; o código copiável é a alternativa textual.
  < 1024: valor → "Copiar código PIX" → código → QR (+ "Para pagar de outro aparelho, escaneie o QR
  code.") → validade; ≥ 1024: modal 640 px, QR à esquerda.
- "Copiar código PIX" (`primary`, `Copy`) → toast `success` "Código copiado."; falha: o código fica
  selecionado e toast `danger` "Não foi possível copiar. Selecione o código e copie." (mantido da 005:
  resposta direta a um toque).
- Rodapé: `secondary` "Fechar" · `tertiary` "Cancelar cobrança" (só `canCancel`) → `ConfirmModal`
  "Cancelar a cobrança de {plano}?" → toast "Cobrança cancelada." e volta ao passo da forma.

### 19.7 BoletoPanel

Props: `payment: PaymentDetailInfo` (`boleto.digitableLine`, `boleto.pdfUrl`, `dueDate`). Mockup var. 16.

| Parte | Especificação |
|---|---|
| Valor | `title-lg` + `caption` "{plano periodicidade}" |
| Linha digitável | rótulo "Linha digitável" + caixa mono `surface-2` (quebra em qualquer ponto) |
| Copiar | `primary` `Copy` "Copiar" (`aria-label` "Copiar linha digitável") → toast "Linha digitável copiada." |
| **Baixar boleto (PDF)** | `secondary` `Download` **"Baixar boleto (PDF)"** — é **`button`**, não link: `fetch(pdfUrl)` com o token → `Blob` → `URL.createObjectURL` → `a[download="boleto-{paymentId}.pdf"]` acionado e a URL revogada. **Sem** `ExternalLink`, sem nova aba. Baixando: "Baixando…" + `LoaderCircle` (`aria-busy`). Falha: texto `err` abaixo do botão, `role="alert"`: "Não foi possível baixar o boleto. Tente de novo." (botão volta ao normal). Sem conexão: `aria-disabled` + "Disponível com conexão" |
| Vencimento | `Calendar` 16 + "Vence em 13/12/2026." + `caption text-muted` "Depois de pago, o banco leva até 3 dias úteis para confirmar. O plano muda quando o pagamento for confirmado." |
| Rodapé | igual ao PIX ("Fechar" · "Cancelar cobrança") |

### 19.8 Espera e confirmação (`PaymentStatusLive`, alterado)

`usePaymentStatus`: `GET payments/{id}` a cada **3 s**, por até **30 min**, só com o passo aberto, a aba
visível e conexão; para em `confirmed`/`declined`/`canceled`/`overdue`. Um texto por mudança na região
`role="status" aria-live="polite"`; as consultas nunca mexem no DOM. Mockup var. 12–17.

| Estado | Visual | Texto |
|---|---|---|
| PIX/boleto aguardando | caixa `warning-soft` + `Hourglass` (§15.4) | "**Aguardando pagamento…**" + "Esta tela se atualiza sozinha. Pode fechar: a cobrança continua em Plano › Cobrança pendente." |
| Cartão em análise (`review` ou `202 pending`) | igual; a legenda do valor mostra "Empresa mensal · Visa •••• 4242" | "**Aguardando confirmação…**" + "O pagamento com cartão está em análise. Esta tela se atualiza sozinha. Pode fechar: o plano muda assim que a análise terminar." |
| Passou de 30 min | caixa igual com `Clock` | "**Ainda não recebemos a confirmação.**" + "Quando o pagamento for compensado, o plano muda sozinho." + `secondary sm` `RefreshCw` **"Verificar de novo"** (consulta já e reinicia os 30 min) |
| Confirmado | estado da §15.4 (título "Pagamento confirmado", círculo `success`, "Plano alterado para {nome}.", limites, vigência) + cartão: `body-sm` "R$ 73,30 pago com Visa •••• 4242." e `caption` "Vigência até 10/01/2027. Renovação de R$ 99,90 no mesmo cartão."; rodapé só `primary` "Concluir" (foco) | anúncio "Pagamento confirmado. Plano alterado para {nome}." + toast `success` (mantido da §18.4) |
| `cardSaved = true` | `Notice success` `CircleCheck` abaixo do confirmado | "Cartão salvo para as próximas compras." |
| `cardSaved = false` | `Notice` **neutro** (`neutral-soft`, `Info` `neutral`) | "Não foi possível salvar o cartão. A compra foi concluída normalmente." |
| Recusado durante a análise (`declined`) | volta ao `CreditCardForm` com o aviso de recusa (§19.5) | — |
| Vencida/cancelada enquanto aberta | `Notice danger` da §15.4 + "Gerar nova cobrança" | — |

### 19.9 Mensagens de erro (resumo)

| Código | Onde | Texto (fixo, da API) |
|---|---|---|
| `payment_refused` (digitado) | topo do formulário | O cartão foi recusado. Use outro cartão. |
| `payment_refused` (salvo) | topo do formulário aberto | O cartão salvo foi recusado. Use outro cartão. |
| `card_invalid` | topo do formulário | Não foi possível processar o cartão. Confira os dados. |
| `saved_card_unavailable` | topo do formulário aberto | Não há cartão salvo. Use outro cartão. · O cartão salvo não vale mais para estes dados de cobrança. Use outro cartão. |
| `payer_invalid` | passo de dados de cobrança, `Notice danger` | Não foi possível gerar a cobrança. Confira o CPF ou CNPJ e os dados de cobrança. |
| `payment_pending` | espera da cobrança devolvida, `Notice info` | Já existe um pagamento aguardando para esta contratação. |
| `payment_unavailable` | acima do rodapé + "Tentar de novo" | Pagamento temporariamente indisponível. Tente de novo mais tarde. |
| 500 | acima do rodapé + "Tentar de novo" | Não foi possível concluir o pagamento agora. Tente de novo em instantes. |

Sempre em linha com `role="alert"` (toast só para sucesso); o app nunca mostra a descrição original do
provedor.

### 19.10 PaymentMethodPicker e PaymentModeNotice — modo `disabled`

**`PaymentMethodPicker`** (§15.3, alterado; mockup var. 2 e 18):
- Mostra só os meios de `payments.methods`.
- Descrições: PIX "Confirmação em instantes." · Boleto "Confirmação em até 3 dias úteis." · Cartão de
  crédito "Aprovação na hora." (+ " Visa •••• 4242 salvo." com cartão salvo). No "Alterar" das
  renovações o cartão continua "Renovações cobradas automaticamente."
- **Desabilitado** (`paymentMode = "disabled"` ou `payments.enabled = false`): todas as opções `.off`
  (borda `separator`, texto `text-muted`, `aria-disabled`); grupo com `aria-disabled="true"` +
  `aria-describedby` → `Notice warning` `TriangleAlert` logo abaixo: "**Pagamento temporariamente
  indisponível. Tente de novo mais tarde.**"; "Continuar para pagamento" `aria-disabled` com o mesmo
  `aria-describedby`.

**`PaymentModeNotice`** (§15.1, alterado) — novo modo `disabled` (mockup var. 21):

| Modo | Visual | Texto |
|---|---|---|
| `simulated` / `sandbox` / `production` | §13.1 / §15.1 / nada | sem mudança |
| **`disabled`** | `Notice warning` `TriangleAlert`, `role="note"`, primeiro bloco de `/empresa/plano` (todos os papéis) e do `StepPayment` | "**Pagamento temporariamente indisponível.** Tente de novo mais tarde." |

Com `disabled` na página do plano (👑): botões de planos pagos ("Fazer upgrade"/"Contratar"), "Alterar"
(forma das renovações) e "Pagar" (cobrança pendente) ficam `aria-disabled` + `aria-describedby` → esse
aviso (padrão da §15.9, sem repetir o motivo em cada botão). Continuam habilitados: "Mudar para
Grátis", "Editar" dados de cobrança, "Remover cartão", "Cancelar cobrança".

### 19.11 PlanPage (👑) — blocos alterados

Ordem: `PageHeader` → `PaymentModeNotice` → aviso de renovação → **Seu plano** → Cobrança pendente →
grade **Dados de cobrança | Cartão salvo** (lado a lado ≥ 1024, empilhados < 1024) → "Escolha o plano"
→ **Cobranças** → Histórico de trocas. Mockup var. 19–23.

| Bloco | Especificação |
|---|---|
| Seu plano — forma das renovações | cartão: `CreditCard` 16 + "Renovação no **Cartão Visa •••• 4242**" (`subscription.card`; sem `card`: "Renovação no **Cartão de crédito**"); PIX/boleto como na §15.6. "Alterar" (`aria-label` "Alterar a forma de pagamento das renovações") abre o modal "Forma de pagamento das renovações": picker + (cartão) `SavedCardOption` com botão "Usar o Visa •••• 4242 nas renovações" ou `CreditCardForm` com "Usar este cartão nas renovações" (§19.5); PIX/boleto: "Salvar" (§15.3). Sucesso: toast "Forma de pagamento alterada.", foco em "Alterar" |
| Aviso de renovação no cartão | "Sua renovação de R$ 99,90 será cobrada no cartão Visa •••• 4242 em 10/01." (sem botão) |
| Cobrança pendente — "Pagar" | abre direto o passo de pagamento da **própria** cobrança: PIX/boleto → painéis da cobrança; renovação a pagar com cartão → título "Pagar a renovação", valor + `caption` "Renovação · Equipe mensal · venceu em 03/12/2026", `SavedCardOption`/`CreditCardForm` (`POST payments/{id}/pay`) e `tertiary` `ArrowLeftRight` "Pagar de outra forma" (→ picker). Permitido no bloqueio |
| **Cartão salvo** | §19.12 |
| Cobranças | §19.11.1 |

👤 continua vendo só a situação do plano: sem valores, sem cartão salvo, sem botões.

#### 19.11.1 PaymentsList (alterado)

| Parte | Especificação |
|---|---|
| Título | "{kind} · {plano} {periodicidade}" (sem mudança) |
| Legenda (`caption text-muted`) | "{data por situação} · {forma}" — forma: "PIX", "Boleto", "Cartão •••• 4242" (`card`; sem `card`: "Cartão de crédito"). Datas: aguardando "Vence em 13/12/2026" · paga "Paga em …" · recusada "Recusada em …" · expirada "Expirada em …" · vencida "Venceu em …" · em revisão "{data}" · cancelada "Cancelada" · estornada "Estornada" |
| Crédito | com `prorationCreditCents > 0`: segunda linha de legenda, à esquerda, "R$ 99,90 − R$ 26,60 de crédito" (não espreme o título em 360 px). Valor à direita = `amountCents` |
| Situação | `pending` [`Hourglass` Aguardando pagamento · warning] · `review` [`ScanSearch` Em revisão · warning] · `confirmed` [`CircleCheck` Paga · success] · `overdue` + `kind = renewal` [`CircleAlert` Vencida · danger] · `overdue` + `kind ∈ {contract, change}` [`CalendarX` Expirada · neutral] · `declined` [`CircleX` Recusada · danger] · `canceled` [`Ban` Cancelada · neutral] · `refunded` [`Undo2` Estornada · neutral] |
| Ações (só pendentes) | `secondary sm` "Ver PIX"/"Ver boleto" (abre o painel da cobrança) **ou** "Pagar" (`canPay`) · `tertiary sm` "Cancelar" (`canCancel`; `ConfirmModal` da §15.6). Nomes acessíveis com valor e data ("Ver boleto de R$ 73,30, vence em 13/12/2026"); botões sem quebra de linha. **Nenhum link externo, nenhum "Ver fatura"** |
| `failureReason` | se vier, `caption` em linha própria (texto fixo do Pontua) |

### 19.12 SavedCardPanel

`section.card` com `h2` "Cartão salvo" (`tabIndex=-1`). Só para 👑 e só com
`payments.savedCardEnabled = true` (sem chave de cifragem configurada o bloco **não aparece**).
Mockup var. 19–21.

| Estado | Especificação |
|---|---|
| Com cartão | quadrado 40 px `primary-soft` + `CreditCard` 24 `primary`; `body` 700 "Visa •••• 4242" + `body-sm text-muted` "Salvo em 10/12/2026" (lido "Visa final 4242, salvo em 10/12/2026"); `caption text-muted` "Usado nas próximas compras sem digitar o cartão de novo."; `danger-ghost sm` `Trash2` **"Remover cartão"** (`aria-label` "Remover cartão Visa final 4242") |
| Confirmação em linha | o botão é trocado por caixa `warning-soft` `rounded-md` (`role="group"`, `aria-labelledby` → pergunta): "**Remover o cartão salvo?** As assinaturas já ativas continuam cobrando no cartão delas." + `secondary sm` "Cancelar" · `danger sm` `Trash2` "Remover cartão". Foco na pergunta (`tabIndex=-1`); `Esc` ou "Cancelar" fecham e devolvem o foco a "Remover cartão" |
| Removendo | "Removendo…" + `LoaderCircle` (`aria-busy`); "Cancelar" desabilitado |
| Removido | toast `success` "Cartão removido." (mensagem da API); bloco vira o estado vazio; foco no `h2` |
| Vazio | `body-sm text-muted`: "Nenhum cartão salvo. Você pode salvar um cartão ao pagar com cartão de crédito." |
| Erro | `Notice danger role="alert"` dentro do bloco com a mensagem da API; a confirmação continua aberta |
| Sem conexão | "Remover cartão" `aria-disabled` + "Disponível com conexão" |
| Dados de cobrança salvos com outro CPF/CNPJ (`savedCardRemoved = true`) | toast `info` "Os dados de cobrança mudaram, então o cartão salvo foi removido."; bloco vazio |

### 19.13 Onde os componentes entram

| Lugar | Composição |
|---|---|
| `PlanChangeModal` → `PaymentSteps` | 1 Resumo (`ProrationSummary`) → 2 Dados de cobrança (só se faltarem) → 3 Forma (`PaymentMethodPicker`) → 4 Pagamento (`SavedCardOption` / `CreditCardForm` / `PixPanel` / `BoletoPanel`) → espera/confirmado (§19.8). "Passo X de Y" como na §15.5. Cartão: a cobrança é criada no envio do passo 4; PIX/boleto: no "Continuar para pagamento" do passo 3 (sem mudança). Modal 480 px; 640 px nos passos com `CreditCardForm` e `PixPanel` |
| `/cadastro/pagamento` (`StepPayment`, §17.6) | as mesmas peças em seções da página; `ProrationSummary` sem linha de crédito (empresa nova no Grátis); a seção C é o passo 4 acima; "Pagar depois" continua |
| `/empresa/plano` | §19.11 e §19.12 |
| `/pagamento/retorno` | **removida** → redireciona para `/empresa/plano` |

### 19.14 Acessibilidade (Princípio IX)

- **Contraste**: só combinações validadas (tabela em `REVIEW.md` › Feature 008); menor razão de texto
  5,45:1; bordas de controle ≥ 3,45:1; anel de foco ≥ 4,40:1 em todos os fundos usados.
- **Alvos ≥ 44 px**: botões 48 (`sm` 44), campos 48, linha "Salvar este cartão" ≥ 48, opções 72,
  "Usar outro cartão"/"Pagar de outra forma" 44.
- **Rótulos visíveis** em todos os campos (nunca só `placeholder`); `fieldset`/`legend` nos grupos;
  `autocomplete` de cartão e titular; `inputMode="numeric"` nos numéricos.
- **Erros ligados ao campo** (`aria-invalid` + `aria-describedby`); foco no primeiro campo com erro;
  avisos de resposta com `role="alert"`; nenhuma mensagem repete o valor digitado.
- **Foco visível** e ordem = ordem visual; ao trocar de passo, foco no `h2`; após recusa, foco no
  número; após confirmar, em "Concluir".
- **Nada só por cor**: bandeira com texto; situação escrita + ícone; crédito com "−" e rótulo;
  selecionado com borda + ícone + `sr-only`.
- **Valores negativos** com "−" (U+2212) e "menos" para leitor de tela.
- **Anúncios**: espera em `role="status"` (um texto por mudança, nunca a cada consulta); o selo da
  bandeira não é região viva.
- **Movimento**: nenhum spinner contínuo na espera; spinners só em botões, parados com
  `prefers-reduced-motion`.
- **Privacidade**: dados do cartão só no estado local do formulário; limpos no envio e ao desmontar;
  telas de pagamento fora do cache offline.

---

## 20. Formulários em página própria — feature 009

Tarefa T033 da feature [`009-rotas-por-pagina`](../../specs/009-rotas-por-pagina/spec.md) (US4,
FR-010–FR-018) · rotas finais em [`contracts/ui-routes.md`](../../specs/009-rotas-por-pagina/contracts/ui-routes.md)
e [`research.md`](../../specs/009-rotas-por-pagina/research.md) (R-06, R-07) · mockup
[`screens/form-pages-009.html`](./screens/form-pages-009.html) (360 e 1280 px, var. 1–15).

Os formulários que abriam em `Modal`/folha passam a ser **páginas** com endereço. A regra de ouro:
**o corpo é o mesmo** — campos, ordem, validações, mensagens de erro, avisos, textos dos botões de
envio, respostas da API e toasts de sucesso continuam exatamente como no modal (FR-011). Muda só a
**moldura**: a folha/diálogo vira o `FormPageLayout` descrito aqui. Confirmações simples (excluir,
arquivar, remover, cancelar cobrança, revogar, sair, "tem certeza?") **continuam** `ConfirmModal`
(§8.2), sem endereço (FR-014).

Direção **Expediente**, sem token novo, sem cor nova, sem ícone novo (todos os ícones citados já
estão no sprite). Nenhum texto, chave ou nome de arquivo cita a instituição de pagamento (regra da 008).

### 20.0 O que esta seção substitui

| Antes (modal) | Agora (página) | Rota |
|---|---|---|
| §3.5 `ManualPunchForm` em folha ("Incluir marcação" / "Corrigir horário") | `ManualPunchPage` | `/history/manual-punch?date=` · `/history/punches/:punchId/correct` |
| §12.11 `TeamFormModal` ("Nova equipe" / "Renomear equipe") | `TeamFormPage` | `/company/teams/new` · `/company/teams/:teamId/edit` |
| §12.7 `MemberPickerModal` (`multiple` e `single`) | `TeamMembersPickerPage` | `/company/teams/:teamId/members/add` · `/company/teams/:teamId/manager` |
| `NewInvitationModal` (§17.11, §12.11 item 3) e `ShareInvite` | `NewInvitationPage` (fases "formulário" e "criado") | `/company/invitations/new[?team=]` |
| `ChangePositionModal` (troca de cargo, §12.11 e detalhe do membro) | `ChangePositionPage` | `/company/members/:memberId/position` |
| §13.9 / §15.5 / §16.5 / §19.13 `PlanChangeModal` → `PaymentSteps` | `PlanChangePage` (§20.6) | `/company/plan/change?plan&period[&origin=signup]` |
| "Pagar" da cobrança pendente / da lista (§15.6, §19.11) abrindo o modal no passo de pagamento | `PlanPaymentPage` (§20.7) | `/company/plan/payments/:paymentId` (atalho `/company/plan/pay`) |
| §15.2 edição dos dados de cobrança em modal | `BillingProfilePage` (§20.8) | `/company/plan/billing` |
| §15.3 uso 2 / §19.11 "Forma de pagamento das renovações" em modal | `PaymentMethodPage` (§20.8) | `/company/plan/payment-method` |

Tudo o que as seções antigas dizem sobre **conteúdo** continua valendo; o que dizem sobre `X`, `Esc`,
scrim, "foco volta ao gatilho", largura 480/640 px e "o modal fecha" é substituído pela §20.1–§20.4.

### 20.1 FormPageLayout — estrutura

Componente de moldura (sem regra de negócio). Composição: `PageHeader` (§1.2, já faz o `h1`, o
`document.title` e o foco) + corpo + barra de ações.

```
<FormPageLayout>                       ← <div class="flex min-h-full flex-col">, dentro do <main> do AppShell
  ├─ header   PageHeader com backTo/backLabel (link "Voltar") + h1 (+ subtítulo opcional)
  ├─ [above]  slot opcional acima do corpo (StepIndicator, resumo do pedido no celular)
  ├─ body     <div> com o formulário (form id="…"), ou o estado (carregando, não encontrado…)
  └─ footer   barra de ações (botões com form="…")
</FormPageLayout>
```

Props sugeridas (o `react-developer` pode renomear, não mudar o comportamento):

| Prop | Tipo | Uso |
|---|---|---|
| `title` | `string` | `h1` e `document.title` "{título} · Pontua" |
| `subtitle?` | `ReactNode` | linha `body-sm text-muted` abaixo do `h1` (ex.: "Equipe Loja Centro") |
| `eyebrow?` | `ReactNode` | linha `caption` 650 acima do `h1` (ex.: "Conta e empresa criadas" no modo boas-vindas) |
| `back` | `{ label: string; onBack(): void } \| null` | link de volta; `null` esconde (só modo boas-vindas, §20.6) |
| `width` | `"form" \| "wide"` | `form` = `max-w-form` (560 px); `wide` = `max-w-content` com coluna lateral (só plano/pagamento) |
| `aside?` | `ReactNode` | coluna lateral ≥ 1024 em `wide` (resumo do pedido) |
| `above?` | `ReactNode` | entre o cabeçalho e o corpo (indicador de passos, resumo compacto) |
| `actions?` | `ReactNode` | botões da barra de ações; ausente = sem barra |
| `actionsNote?` | `ReactNode` | `caption` na barra (ex.: "Disponível com conexão"), com `id` para `aria-describedby` |
| `state?` | `"ready" \| "loading" \| "notFound" \| "unavailable" \| "offline"` | §20.3 |

#### Cabeçalho

- **Link de volta** acima do `h1`: `ChevronLeft` 20 + **nome da página de origem** ("Histórico",
  "Equipes", "Loja Centro", "Convites", "Bia Souza", "Plano") — o mesmo padrão "Voltar · Equipes" já
  usado em detalhes (§12.11). Nome acessível: `sr-only` "Voltar para " + nome → "Voltar para Plano".
  É um `<a href>` real (para abrir em nova aba e ser lido como link) com `onClick` que chama
  `close()` do `useFormPageOrigin` (`navigate(-1)` quando a entrada anterior é a origem; senão
  `navigate(origem, { replace: true })`). Sem `state.from` (link direto) → origem natural da tabela
  da R-06 e o rótulo é o nome da origem natural. Alvo 44 px.
- **Por que o nome da origem e não "Voltar"**: nos fluxos em passos (§20.6) o rodapé tem o botão
  "Voltar" do passo anterior; dois "Voltar" com destinos diferentes confundiriam. O nome da origem
  diz para onde vai.
- `h1` `title-lg` 700, `tabIndex=-1`, recebe o foco ao chegar (o `PageHeader` já faz isso a cada
  troca de rota — FR-018). Sem `X`: a página não "fecha", volta.
- **Título = título do modal** de hoje ("Incluir marcação", "Corrigir horário", "Nova equipe",
  "Renomear equipe", "Incluir colaboradores", "Designar gerente", "Novo convite", "Trocar cargo",
  "Dados de cobrança", "Forma de pagamento das renovações"). A descrição do modal
  (`ModalDescription`) vira o `subtitle`.

#### Corpo

- `form` com `id`, `noValidate`, campos exatamente como no modal. Em `width="form"`, o corpo fica
  dentro de um `card` (`surface`, borda `separator`, `rounded-lg`, padding 16 < 1024 / 24 ≥ 1024),
  para os campos `surface` não se perderem no fundo `bg`.
- Espaço vertical entre blocos 16 px (igual ao modal).

#### Barra de ações

| Faixa | Comportamento |
|---|---|
| `< 1024` | **fixa no rodapé da tela**: `sticky bottom-0`, largura total da coluna (sangra o padding do `main` com `-mx-4`), fundo `surface`, sombra `shadow-nav` (a mesma da BottomNav), padding 12 px 16 px + `env(safe-area-inset-bottom)`, `z-(--z-sticky)`. Como o layout é `flex-col min-h-full` e o corpo é `flex-1`, a barra fica sempre colada embaixo, mesmo em formulário curto, e **nunca cobre o fim do conteúdo** (ela é o último item do fluxo, não um `fixed` por cima) |
| `≥ 1024` | **em linha**, logo abaixo do card, sem fundo nem sombra, botões alinhados à direita (`justify-end`, `gap-3`, largura automática). O botão "Voltar" de passo (§20.6) fica à esquerda (`mr-auto`), como no rodapé dos modais |

- Ordem no DOM igual à do modal: ação secundária ("Cancelar", "Voltar") **antes** da primária;
  a primária é sempre a última (a mais à direita / a de cima quando quebra).
- `< 1024`: os botões ficam **lado a lado** (`flex flex-wrap-reverse gap-2`; primária
  `flex-[1_1_12rem]`, secundária `flex-[1_1_auto]`). Quando não cabem (rótulo longo, texto em 200 %),
  quebram e a primária fica **em cima**, largura total. Uma ação só → largura total.
- "Cancelar" (terciário) **continua** no rodapé dos formulários (o usuário procura ao lado de
  "Enviar"); faz o mesmo que o link de volta.
- `actionsNote` aparece acima dos botões, `caption text-muted`, ligado à primária por
  `aria-describedby` (padrão "Disponível com conexão" da §0).
- **Rolagem até o campo focado**: o contêiner de rolagem recebe
  `scroll-padding-bottom: calc(var(--pt-control-h) + 24px + env(safe-area-inset-bottom))` enquanto o
  layout estiver montado, para que o foco por `Tab` ou o "foco no primeiro campo com erro" nunca
  deixe o campo escondido atrás da barra (WCAG 2.4.11).

### 20.2 Encaixe no AppShell

| Parte | `< 1024` | `≥ 1024` |
|---|---|---|
| TopBar (símbolo, `CompanySwitcher`, "Minha conta") | **continua** (diz em qual empresa a ação acontece) | — |
| `OfflineBanner`, `CompanyBlockedBanner`, `UpdatePrompt` | continuam | continuam |
| **BottomNav** | **escondida** nas páginas de formulário: a barra de ações ocupa o mesmo lugar (zona do polegar). Duas barras fixas (64 + 72 px) mais a TopBar deixariam ~400 px para o formulário num celular de 640 px, e menos ainda com o teclado aberto. A saída é o link de volta, o "Cancelar" e o "voltar" do navegador | — |
| SideNav | — | **continua** visível, com o destino da origem marcado (`aria-current`): "Histórico" na marcação manual, "Equipes"/"Empresa" nas de equipe, "Empresa" no plano |
| `<main>` | sem o `padding-bottom` da BottomNav (a barra de ações já reserva o espaço) | igual às demais páginas |

Implementação sugerida: `AppShell` ganha `hideBottomNav` (ou um contexto `useShellChrome` que o
`FormPageLayout` liga ao montar e desliga ao desmontar). Não usar `useMatches`/`handle` (o roteador
não é de dados). O `UpdatePrompt` (§9.4) sobe para ficar **acima da barra de ações** em vez de acima
da BottomNav.

Largura (`≥ 1024`): `form` = coluna de **560 px** (`max-w-form`) **alinhada à esquerda** da área de
conteúdo, como o `PageHeader` das outras páginas — o link de volta e o título não "pulam" de lugar
ao vir da origem. `wide` = `max-w-content` (1120 px) em grade `minmax(0,1fr) 340px`, gap 24 px
(§20.6).

### 20.3 Estados do FormPageLayout

O cabeçalho (link de volta + `h1`) aparece **em todos os estados**, com o título fixo da rota
("Renomear equipe", mesmo antes de saber o nome), e o foco vai ao `h1` ao chegar.

| Estado | Corpo | Barra de ações |
|---|---|---|
| **Carregando** (a página busca pelo id da rota) | `LoadingState` (§10.1) com a forma do formulário (2–3 campos de 48 px em skeleton) depois de 300 ms; `aria-busy` no corpo | primária visível e `aria-disabled` (sem texto de motivo); "Cancelar" ativo |
| **Não encontrado** (id inexistente, de outra empresa, cobrança que não é da empresa) | `EmptyState` (§10.2) com `Search` 40 em círculo `primary-soft`, título **o mesmo texto que a página de origem usa hoje** para o caso ("Equipe não encontrada.", "Marcação não encontrada.", "Membro não encontrado.", "Cobrança não encontrada.") + botão `secondary` "Voltar para {origem}" | **sem barra** (a única ação está no corpo) |
| **Sem permissão** (papel) | não renderiza: a guarda da rota faz o que faz hoje — toast de falta de permissão + `/app` (FR-013, `ui-routes.md`) | — |
| **Ação indisponível** (permissão ou regra que só se sabe depois de carregar: período fechado, empresa bloqueada, limite do plano, gerente tentando trocar cargo de outro gerente, pagamento desligado, cobrança já paga/cancelada) | `Notice` com **o mesmo texto e a mesma variante** que a origem mostra hoje ao lado do botão desabilitado (`warning` para regra/limite, `danger` + `Lock` para bloqueio, `warning` `TriangleAlert` para pagamento desligado) + o que já existir de ajuda (ex.: `UpgradeLink`). O formulário **não** aparece | só `secondary` "Voltar para {origem}" |
| **Sem conexão** (formulário já carregado) | campos continuam editáveis (nada do que foi digitado se perde) | primária `aria-disabled` + `actionsNote` "Disponível com conexão" (`aria-describedby`); ao reconectar, volta sozinha |
| **Sem conexão sem dados** (abriu offline e não há cache) | `ErrorState` (§10.3) "Não foi possível carregar" + "Verifique sua conexão e tente de novo." + "Tentar de novo" | sem barra |
| **Página de pagamento offline** (fora do precache, FR-017) | o `PlanPageUnavailable` atual, dentro do `AppShell` | — |
| **Enviando** | campos `readOnly`, `aria-busy` no `form` | primária em gerúndio + `LoaderCircle` (estado do Button); "Cancelar" e o link de volta `aria-disabled` (o "voltar" do navegador não pode ser bloqueado: se a pessoa sair, o pedido termina sozinho e a origem mostra o resultado ao recarregar) |
| **Erro de envio** | `Notice danger role="alert"` no mesmo lugar do modal; erros de campo como §7.1 (foco no primeiro campo com erro) | primária volta ao normal ("Tentar de novo" onde o modal já fazia isso) |
| **Sucesso** | — | toast de sucesso **igual ao de hoje**, disparado antes de navegar; `close()` volta à origem; o foco vai ao `h1` da origem (padrão de troca de rota) |

Sem confirmação de "descartar alterações" ao sair (os modais também não tinham). Recarregar a página
mostra o formulário **vazio** de novo (ou carregado do servidor, em edição) — o que foi digitado não
é guardado (e cartão nunca é, FR-016).

### 20.4 O que muda em cada formulário

Só a moldura. A coluna "Muda" lista **tudo** o que é diferente do modal; o resto é igual.

| Página | `h1` · link de volta | Corpo | Barra de ações | Muda |
|---|---|---|---|---|
| **ManualPunchPage — incluir** (`/history/manual-punch?date=`) | "Incluir marcação" · "Histórico" | §3.5: Data (pré-preenchida com `?date=`), Horário, Justificativa, `Notice info` "O pedido fica pendente…" | "Cancelar" · "Enviar pedido" | `?date` inválido ou fora do intervalo → campo vazio (sem erro ao chegar). Período fechado → estado "ação indisponível" com o texto atual |
| **ManualPunchPage — corrigir** (`…/punches/:punchId/correct`) | "Corrigir horário" · "Histórico" (ou "Detalhe da marcação" quando `state.from` for o detalhe) | bloco somente leitura "Original: Saída · 17:04" + os mesmos campos | "Cancelar" · "Enviar pedido" | marcação inexistente → "não encontrado"; marcação que não pode ser corrigida → "ação indisponível" |
| **TeamFormPage** (`/company/teams/new`, `…/:teamId/edit`) | "Nova equipe" / "Renomear equipe" · "Equipes" / nome da equipe | campo "Nome da equipe" (contador /80) + ajuda "Depois de criar, inclua colaboradores e escolha os gerentes." | "Cancelar" · "Criar equipe" / "Salvar nome" | criar com sucesso → volta à origem (a lista; o detalhe da equipe nova **não** abre sozinho — igual a hoje). Limite de equipes → "ação indisponível" com `PlanLimitError` (§13.4) |
| **TeamMembersPickerPage — colaboradores** (`…/members/add`) | "Incluir colaboradores" · nome da equipe; `subtitle` "Equipe Loja Centro" | §12.7 inteiro: busca (foco **não** vai mais para a busca ao chegar — vai para o `h1`; a busca é o próximo `Tab`), chips de selecionados, lista, aviso dos 50, região viva "3 selecionadas" | "Cancelar" · "Incluir 3 pessoas" (0 → desabilitado + "Selecione ao menos uma pessoa." como `actionsNote`) | a lista **não tem rolagem interna**: rola a página inteira, e a barra fixa mostra sempre a contagem no botão. "Gerar convite" do vazio leva a `/company/invitations/new?team=` com `state.from` = esta página |
| **TeamMembersPickerPage — gerente** (`…/manager`) | "Designar gerente" · nome da equipe | §12.7 modo `single` (rádios) | "Cancelar" · "Designar gerente" | idem |
| **NewInvitationPage — formulário** (`/company/invitations/new[?team=]`) | "Novo convite" · "Convites" (ou o nome da equipe quando `?team=`); `subtitle` = descrição atual ("Quem abrir o link entra na empresa com o cargo escolhido.") | equipe (fixa e somente leitura com `?team=`), cargo, validade (dias), "Quantas pessoas podem usar este convite", "Email do convidado (opcional)", prévia da equipe | "Cancelar" · "Gerar link" / "Gerar e enviar convite" | `?team=` de equipe inexistente → ignora a equipe (formulário normal). Sem vagas → "ação indisponível" com o texto de limite atual |
| **NewInvitationPage — criado** (mesma rota; fase em estado local) | o `h1` **troca** para "Convite criado" e recebe o foco (anunciado); `document.title` acompanha; link de volta igual | `subtitle` = texto atual ("Quem abrir este link entra na Padaria Sol como Atendente, na equipe Loja Centro. Vale até 02/12/2026."); `Notice success` do email (quando houver); `ShareInvite` num cartão `primary-soft`: "Link do convite" (somente leitura, mono, seleciona tudo no foco), **"Compartilhar"** (`primary`, `Share2`, só com Web Share) e **"Copiar link"** (`secondary`, vira "Copiado" com `Check` por 2 s + `role="status"`; sem Web Share é o único botão e vira `primary`) — **os dois dentro do corpo**, logo abaixo do link | uma ação só: `secondary` **"Concluir"** (volta à origem; `secondary` porque "Compartilhar" já é a primária do corpo) | o modal fechava no `X`; a página precisa de uma saída explícita → botão **"Concluir"** (texto novo: `comum:done`, se não existir). Recarregar nesta fase mostra o formulário vazio (o convite já existe e aparece na lista) |
| **ChangePositionPage** (`/company/members/:memberId/position`) | "Trocar cargo" · nome do membro (ou nome da equipe quando `state.from` for a equipe) | igual ao `ChangePositionModal` (cargo atual somente leitura, `Select` de cargo, avisos de cargo sem ponto/arquivado) | "Cancelar" · botão de envio atual | trocar o próprio cargo, de outro gerente ou do responsável → "ação indisponível" com os textos da §12.11 |

Sucesso em todas: mesmo toast de hoje; a origem recarrega o que precisa (os contextos já atualizam).

### 20.5 StepIndicator (passos do fluxo de plano)

Generaliza o `SignupStepper` (§17.1) para fundo claro. `nav aria-label="Etapas da contratação"` >
`ol` com os passos **que se aplicam** (o de dados de cobrança só aparece quando faltam dados).
Props: `steps: { id, label }[]`, `current`, `variant: "compact" | "bar"` (o layout escolhe por
largura).

| Passo | Rótulo (chave sugerida `pagamento.steps.*`) |
|---|---|
| Resumo | Resumo |
| Dados de cobrança | Dados de cobrança |
| Forma | Forma de pagamento |
| Pagamento | Pagamento |

| Variante | Visual |
|---|---|
| `compact` (`< 1024`) | a `ol` fica `sr-only` (leitor de tela recebe a lista inteira) e aparece o resumo `aria-hidden`: `caption` 650 `text-muted` **"Passo 2 de 3"** + `title-sm` 700 nome do passo + barra de N segmentos (6 px, `rounded-full`, gap 4 px; concluídos e atual `primary`, a fazer `surface-3`) — a mesma peça `.wz-prog` do cadastro, sem a borda inferior (fica dentro da página, abaixo do `h1`) |
| `bar` (`≥ 1024`) | `ol` horizontal visível, um `li` por passo, `flex-1`: marcador 28 px + nome `body-sm` 650 + situação `caption`. Concluído: círculo `primary` com `Check` 16 branco, nome `text`, legenda "Concluído". Atual: círculo `primary-soft` com borda 2 px `primary` e número `primary` 800, nome `text` 750, legenda "Agora", `aria-current="step"`. A fazer: anel 2 px `border`, número e nome `text-muted`. Conector de 2 px entre marcadores (`separator`; `primary` depois de concluído; decorativo) |

Nada só por cor: situação sempre escrita (ou contada em "Passo X de Y"). Sem animação. Os passos
**não são links** (não se pula passo); voltar é o botão "Voltar" do rodapé.

No estado confirmado todos ficam "Concluído" e o resumo compacto mostra "Concluído" no lugar de
"Passo X de Y".

### 20.6 PlanChangePage (`/company/plan/change?plan&period[&origin=signup]`)

Corpo = `PaymentSteps` de hoje (§15.5, §19.3–§19.10, §16.5), com os passos em **estado local** (fora
da URL, R-07). `FormPageLayout width="wide"`.

| Parte | `< 1024` | `≥ 1024` |
|---|---|---|
| Cabeçalho | link "Plano" + `h1` = **título do fluxo** ("Fazer upgrade para o plano Empresa", "Mudar o plano Equipe para anual", "Contratar o plano Equipe" no modo boas-vindas) — fixo do começo ao fim | igual, sobre a grade inteira |
| Indicador | `StepIndicator compact` logo abaixo do `h1` | `StepIndicator bar` abaixo do `h1`, sobre a coluna principal |
| Título do passo | `h2` `title` 700 com o título do modal daquele passo ("Resumo" no passo 1; "Dados de cobrança"; "Como você quer pagar?"; "Pague com cartão de crédito"/"Pague com PIX"/"Pague com boleto"; "Pagamento confirmado"); `tabIndex=-1`; ao trocar de passo **o foco vai para o `h2`** (como no modal); o `h1` só recebe foco ao chegar | igual |
| **Resumo do pedido** | passo 1: `ProrationSummary` (§19.3) completo **no corpo**, no lugar de sempre. Passos 2+: **barra de resumo** (`OrderSummaryBar`) entre o indicador e o `h2`: `surface-2`, `rounded-md`, 48 px: "**Empresa mensal** · R$ 73,30 agora" + botão `tertiary sm` "Ver resumo" `ChevronDown` (`aria-expanded`, `aria-controls`) que abre o `ProrationSummary` logo abaixo (fechado por padrão) | coluna lateral de 340 px, `sticky top-6`: `section.card` com `h2` `title-sm` "Seu pedido" + `ProrationSummary` completo + linha de ganho ("Até 15 equipes, 100 colaboradores e 25 cargos") + legenda do crédito. **Presente em todos os passos**; no passo 1 o `ProrationSummary` **não** se repete no corpo (o corpo traz o título "Resumo", os avisos, o `TestEnvironmentNotice`) |
| Corpo | uma coluna, card `surface` padding 16 | coluna principal (`minmax(0,1fr)`, ~588 px a 1280), card padding 24. `CreditCardForm` com o titular em 2 colunas (como no modal de 640 px); `PixPanel` com QR à esquerda |
| Barra de ações | fixa (§20.1): passo 1 "Cancelar" · "Continuar"; passo 2 "Voltar" · "Continuar"; passo 3 "Voltar" · "Continuar para pagamento"; cartão "Voltar" · `Lock` "Pagar R$ 73,30"; confirmado só "Concluir" | em linha, à direita, "Voltar" à esquerda |

Regras do fluxo em página:

- **Cancelar / link "Plano" / voltar do navegador** antes de gerar a cobrança: volta a
  `/company/plan` sem efeito (antes: `X`/`Esc`). Os passos não estão no histórico, então o "voltar"
  do navegador **sai do fluxo** (não volta um passo) — por isso o botão "Voltar" de passo fica no
  rodapé, sempre visível.
- **Recarregar** no meio volta ao passo 1 (dados do cartão descartados, FR-016). Nada de cartão em
  `state`, query ou `sessionStorage`.
- **PIX/boleto gerados** no "Continuar para pagamento": `navigate("/company/plan/payments/{id}",
  { replace: true })` → a `PlanPaymentPage` (§20.7) assume. O indicador não acompanha (a página da
  cobrança não tem passos); a transição é: passo "Forma" → página "Pague com PIX" com o mesmo
  link "Plano".
- **Cartão**: o pagamento acontece nesta página (passo "Pagamento"); espera e confirmado (§19.8)
  ficam aqui. Durante "Pagando…" o link "Plano", "Voltar" e "Cancelar" ficam `aria-disabled`.
- **Confirmado**: `h2` "Pagamento confirmado" + corpo §15.4/§19.8; rodapé só `primary` "Concluir"
  (foco nele) → `/company/plan` com o toast de hoje. A coluna "Seu pedido" continua visível.
- **Downgrade / agendado / Grátis / bloqueado** (§13.9 B e C): sem indicador e sem coluna lateral
  (`width="form"`), um passo só com o conteúdo de hoje; rodapé "Cancelar" · "Confirmar" (B) ou só
  `secondary` "Voltar para Plano" (C — antes "Fechar"). Os links de C ("Ir para Equipes" etc.)
  navegam normalmente.
- **Modo boas-vindas** (`origin=signup`, §16.5): `back = null` (sem link de volta — não há para onde
  voltar); `eyebrow` com `CircleCheck` 16 `success` "Conta e empresa criadas" no passo 1;
  rodapé com `tertiary` "Pagar depois" no lugar de "Cancelar" (passos 1–3) e "Ir para o app" no
  lugar de "Fechar"; "Começar a usar" no confirmado. As saídas e focos da §16.5 continuam (vão para
  `/app`, com `replace`).
- **Pagamento desligado** ao abrir (`paymentMode = disabled`): estado "ação indisponível" com o
  `Notice warning` da §19.10 e "Voltar para Plano".
- Quem não é responsável abre a rota: vê o estado "ação indisponível" com a explicação da §13.8
  ("Só o responsável pode trocar o plano.") — a rota é `comp`, a ação é `owner`.

### 20.7 PlanPaymentPage (`/company/plan/payments/:paymentId`)

Página da **cobrança existente**: recarregar mostra a mesma cobrança e nunca cria outra (US4-7).
`FormPageLayout width="wide"`, sem indicador de passos.

| Parte | Especificação |
|---|---|
| Cabeçalho | link "Plano" + `eyebrow` `caption` 650 `text-muted` com o tipo e o plano ("Troca de plano · Empresa mensal" / "Renovação · Equipe mensal") + `h1` = título do painel de hoje: **"Pague com PIX"**, **"Pague com boleto"**, **"Pague com cartão de crédito"** ou **"Pagar a renovação"** (§19.11) |
| Corpo | `PixPanel` (§19.6) / `BoletoPanel` (§19.7) / `SavedCardOption` + `CreditCardForm` (§19.4, §19.5, com "Pagar de outra forma" → mostra o `PaymentMethodPicker` no mesmo corpo) + `PaymentStatusLive` (§19.8), sem mudança de conteúdo. A consulta a cada 3 s vale enquanto **esta página** estiver aberta e visível |
| Coluna lateral (`≥ 1024`) / bloco do topo (`< 1024`) | `section.card` "Cobrança": `dl` **Plano** "Empresa mensal" · **Valor** "R$ 73,30" · **Vencimento**/"Válido até" · **Forma** "PIX" — os dados que a `PaymentsList` já mostra. No celular este bloco **não** aparece separado: o valor + legenda do painel já fazem esse papel (evita repetir o valor duas vezes na primeira tela) |
| Barra de ações | PIX/boleto aguardando: `tertiary` "Cancelar cobrança" (só `canCancel`, abre o `ConfirmModal` de hoje; depois de cancelar → `/company/plan` com o toast "Cobrança cancelada.") · `secondary` **"Voltar para Plano"** (antes "Fechar"; sai sem cancelar, com o toast `info` de hoje "A cobrança continua pendente…"). Cartão: "Voltar para Plano" · `Lock` "Pagar R$ 39,90". Confirmado: só `primary` "Concluir" |
| Estados próprios | cobrança **paga** ao abrir → corpo do confirmado direto; **cancelada/vencida/expirada** → `Notice danger` da §15.4 "Esta cobrança não vale mais…" + "Gerar nova cobrança" (vai para `/company/plan/change?plan&period` da mesma troca) ou, em renovação, "Voltar para Plano"; **não é da empresa / não existe** → "não encontrado" (§20.3) |
| `/company/plan/pay` | sem UI própria: enquanto resolve, `LoadingState` dentro do `FormPageLayout` com `h1` "Pagar cobrança"; depois `replace` |

### 20.8 BillingProfilePage e PaymentMethodPage

| Página | `h1` · volta | Corpo | Barra de ações |
|---|---|---|---|
| **BillingProfilePage** (`/company/plan/billing`) | "Dados de cobrança" · "Plano" | `BillingProfileForm` (§15.2, nota de privacidade da §19.0) | "Cancelar" · "Salvar dados" ("Salvando…") |
| **PaymentMethodPage** (`/company/plan/payment-method`) | "Forma de pagamento das renovações" · "Plano" | `PaymentMethodPicker` (§15.3/§19.10) + `caption` "Vale a partir da próxima cobrança de renovação, inclusive a que estiver em aberto."; com "Cartão de crédito" marcado, logo abaixo do picker: `SavedCardOption` ou `CreditCardForm` em modo renovação (§19.5) | PIX/boleto: "Cancelar" · "Salvar"; cartão salvo: "Cancelar" · "Usar o Visa •••• 4242 nas renovações"; cartão novo: "Cancelar" · "Usar este cartão nas renovações" |

`width="form"` nas duas (sem coluna lateral). Sucesso: toasts de hoje ("Dados de cobrança salvos.",
"Forma de pagamento alterada.") e volta a `/company/plan`.

### 20.9 Chaves novas (sugestão)

| Chave | Texto |
|---|---|
| `comum:backTo` | Voltar para {{page}} (nome acessível do link e texto do botão nos estados) |
| `comum:done` | Concluir (se ainda não existir) |
| `pagamento.steps.label` | Etapas da contratação |
| `pagamento.steps.summary` · `billing` · `method` · `payment` | Resumo · Dados de cobrança · Forma de pagamento · Pagamento |
| `pagamento.steps.done` · `current` | Concluído · Agora |
| `pagamento.order.title` | Seu pedido |
| `pagamento.order.bar` | {{plan}} · {{value}} agora |
| `pagamento.order.show` · `hide` | Ver resumo · Ocultar resumo |
| `pagamento.charge.title` | Cobrança |
| `pagamento.charge.kindChange` · `kindRenewal` · `kindContract` | Troca de plano · Renovação · Contratação |
| `pagamento.payPending.title` | Pagar cobrança |

"Passo {{current}} de {{total}}" reaproveita a chave da 005.

### 20.10 Acessibilidade (Princípio IX)

- **Título e foco** (FR-018): `h1` focado ao chegar, `document.title` "{título} · Pontua"; troca de
  passo foca o `h2` do passo; fase "Convite criado" foca o novo `h1`; erro de envio foca o primeiro
  campo com erro; sucesso foca o `h1` da origem e o toast anuncia.
- **Landmarks**: o `FormPageLayout` fica dentro do `main#conteudo`; a barra de ações **não** é
  `footer` de página nem `nav` — é parte do `form` (botões com `form="id"`); o "Pular para o
  conteúdo" continua funcionando.
- **Alvos ≥ 44 px**: link de volta 44 px, botões 48 px, "Ver resumo" 44 px.
- **Foco não encoberto** (2.4.11): `scroll-padding-bottom` da §20.1; a TopBar já é `sticky`, então
  `scroll-padding-top: var(--pt-topbar-h)` também.
- **Teclado**: ordem = visual (link de volta → `h1` → indicador (só leitura) → campos → secundária →
  primária). Sem foco preso (é página, não diálogo); `Esc` não faz nada.
- **Zoom 200 %**: barra de ações quebra os botões em linhas; o resumo compacto do pedido quebra o
  texto; nada some.
- **Contraste**: só combinações já validadas (barra de ações = `surface` + `shadow-nav`, como a
  BottomNav; indicador `bar` usa `primary` sobre `surface` 5,18:1, `text-muted` sobre `surface`,
  anel `border` ≥ 3:1). Nenhuma cor nova.
- **Movimento**: troca de passo e de página sem animação; spinners só nos botões.
- **Privacidade**: nada de cartão em URL, `state`, histórico ou armazenamento; os passos ficam fora
  da URL.

---

## 21. Toque e logomarca-link — feature 010

Spec [`010-raiz-independente-mobile`](../../specs/010-raiz-independente-mobile/spec.md) (FR-005–FR-012,
SC-002–SC-004) · direção em [DESIGN_DIRECTION §10](./DESIGN_DIRECTION.md#10-feature-010--logomarca-link-e-app-feito-para-o-polegar) ·
mockup [`screens/touch-010.html`](./screens/touch-010.html). Sem dependência nova, sem cor de marca
nova, sem fonte nova. Ícones novos (todos `lucide-react`, já no projeto): `ArrowRight`.

**Faixas.** "Celular" = `< 1024 px` (sem prefixo no Tailwind). "Computador" = `≥ 1024 px` (`lg:`).
O mínimo de **44 × 44 vale nas duas faixas** (constituição, Princípio IX); o computador só compacta
na **horizontal** (largura automática, botões em linha, recuo menor). Nada aqui pode criar rolagem
horizontal a partir de 320 px.

### 21.0 Tokens de toque

Novos em `tokens.css` (§6) e mapeados em `tailwind-theme.css`. Os que já existiam continuam valendo.

| Token CSS | Valor | Classe Tailwind | Uso |
|---|---|---|---|
| `--pt-touch-min` *(existente)* | 44px | `min-h-touch` `min-w-touch` `size-touch` | alvo mínimo de **qualquer** elemento tocável |
| `--pt-control-h` *(existente)* | 48px | `min-h-control` | ações principais (botão `md`) e **todos os campos** (input, select, textarea mínima) |
| `--pt-control-h-sm` *(existente)* | 44px | `min-h-control-sm` | botão `sm` (ações secundárias em linhas/cartões) — nunca menor |
| `--pt-control-h-lg` **novo** | 56px | `min-h-control-lg` | botão `lg` (CTAs da landing, ação única de tela); substitui o `min-h-14` literal |
| `--pt-tabs-h` *(existente)* | 48px | `h-tabs` | abas |
| `--pt-tabbar-h` *(existente)* | 64px | — | BottomNav (+ safe-area) |
| `--pt-touch-gap` **novo** | 8px | `gap-touch-gap` (= `gap-2`) | espaço mínimo entre dois alvos vizinhos distintos |
| `--pt-action-bar-pad` **novo** | 12px | — | padding vertical da `FormActionBar` |
| `--pt-action-bar-h` **novo** | 72px | `h-action-bar` `pb-action-bar` | altura da `FormActionBar` sem safe-area (48 + 2 × 12) |
| `--pt-inline-link-pad` **novo** | 12px | (dentro de `inline-hit`) | alvo vertical de link dentro de frase |
| `--pt-pressed` **novo** | `var(--pt-surface-3)` | `active:bg-pressed` | fundo pressionado de linha, chip, ícone, link de bloco sobre `surface`/`bg` |
| `--pt-pressed-on-dark` **novo** | `rgb(255 255 255 / .16)` | `active:bg-pressed-on-dark` | pressionado sobre `brand-navy` (texto branco continua ≥ 8:1) |
| `--pt-pressed-scale` **novo** | 0.98 | `active:scale-[0.98]` (já no `Button`) | escala de botão ao pressionar; zera com `motion-reduce` |
| `--pt-radius-md` *(existente)* | 12px | `rounded-control` | botões, campos, links de bloco, logomarca-link |
| `--pt-radius-sm` *(existente)* | 8px | `rounded-sm` | chips de filtro de canto reto, fundo de `inline-hit` |

Utilitários novos (`@utility`, em `tailwind-theme.css`):

- **`touch-hit`** — área de toque estendida: o elemento mantém o tamanho visual (ex.: 32 px) e um
  `::before` invisível centrado de `max(100%, 44px)` em cada eixo recebe o toque. Só usar quando o
  desenho precisa ser menor que 44 **e** houver 8 px livres em volta; nos outros casos, `size-touch`.
- **`inline-hit`** — link dentro de frase: `padding-block: 12px` em elemento inline (não muda a
  altura da linha; a área de toque fica ≈ 44 px) + `active:bg-primary-soft` + `rounded-sm`.

Base nova (`@layer base`, em `tailwind-theme.css`):

- `html { -webkit-tap-highlight-color: transparent }` — o app desenha o próprio pressionado.
- `touch-action: manipulation` em `a, button, input, select, textarea, label, summary` e papéis
  interativos — tira o atraso de toque duplo; **não** bloqueia o zoom por pinça.
- `< 1024`: `html:has([data-action-bar]) { scroll-padding-bottom: calc(72px + safe-area + 8px) }` —
  foco por teclado e "foco no primeiro campo com erro" nunca param atrás da barra de ação.

### 21.1 Logomarca-link (`BrandHomeLink`) — FR-005, FR-006

Componente novo e **único** para toda logomarca que está num cabeçalho ou menu.

| Prop | Tipo | Padrão | Uso |
|---|---|---|---|
| `variant` | `"symbol" \| "wordmark"` | `"wordmark"` | `symbol` = `LOGO_SYMBOL_SRC` 28 × 28; `wordmark` = `LOGO_SRC` (altura pela `logoClassName`) |
| `logoClassName` | `string` | `"h-7 w-auto"` | altura da imagem (cada layout mantém a de hoje, tabela abaixo) |
| `tone` | `"light" \| "onDark"` | `"light"` | `onDark` = logo dentro do selo branco sobre o painel navy |
| `className` | `string` | — | posição (margens, `self-start`, `mr-auto`) |

**Destino.** `isAuthenticated` do `useAuth()` (sessão **guardada** no navegador, lida de
`localStorage` de forma síncrona — não há "carregando" nem troca de destino depois de montar):

| Sessão | `to` | Nome acessível (`aria-label` do `<Link>`) | chave i18n nova |
|---|---|---|---|
| guardada (mesmo expirada) | `paths.app()` | "Pontua — início do app" | `comum:brandHome.app` |
| nenhuma | `paths.home()` | "Pontua — página inicial" | `comum:brandHome.site` |

- Sessão expirada: vai a `/app`, e o guarda de rota manda ao login (comportamento existente).
- A `<img>` dentro do link tem **`alt=""`** — o nome vem do `aria-label` do link (não duplicar).
  A chave `landing:homeLink` deixa de ser usada (remover).
- `aria-current="page"` quando `pathname` já é exatamente o destino (`/app` ou `/`).
- Toque na logomarca **já estando no destino**: na landing (`/`) rola ao topo
  (`window.scrollTo({ top: 0, behavior: reduced-motion ? "auto" : "smooth" })`) e não navega; em
  `/app` navega normalmente (o roteador ignora a mesma rota). Sem recarregar a página.

**Medidas e estados (iguais nas duas faixas).**

| Parte | `tone="light"` | `tone="onDark"` (painel navy) |
|---|---|---|
| Caixa do link | `inline-flex items-center justify-center min-h-touch min-w-touch rounded-control px-1.5` (`symbol`: `size-touch px-0`) | o próprio selo branco é o link: `inline-flex rounded-lg bg-surface px-[18px] py-3.5` (≥ 72 px de altura) |
| Pressionado | `active:bg-pressed` (sem `scale`) | `active:bg-surface-2` |
| Hover (mouse) | `hover:bg-surface-2` | `hover:bg-surface-2` |
| Foco | anel global `focus` 3 px + recuo 2 px (base existente) | `focus-on-dark` (o pai já tem `.on-dark`) |
| Transição | `transition-colors duration-(--pt-duration-fast)` | idem |

Sem sublinhado, sem `title`, sem tooltip.

**Onde é link e onde é decorativa.**

| Layout / arquivo | Faixa | Hoje | Feature 010 |
|---|---|---|---|
| `AppShell.tsx` TopBar | celular | `<Link to=/app>` 44 × 44, `img alt="Pontua"` | `BrandHomeLink variant="symbol"` (vai a `/app`; nome "Pontua — início do app") |
| `SideNav.tsx` | computador | `<Link to=/app>` sem alvo mínimo, `img h-9 alt="Pontua"` | `BrandHomeLink logoClassName="h-9 w-auto" className="mx-2 mb-3 self-start"` |
| `BareLayout.tsx` (sem empresa) | ambas | `<Link to=/app>` sem alvo mínimo, `img h-7` | `BrandHomeLink logoClassName="h-7 w-auto"`; a barra passa de `pl-4` para `pl-2.5` para o texto da logo continuar alinhado a 16 px |
| `PublicLayout.tsx` logo do topo | celular | `img h-12` solta, `alt="Pontua"` | `BrandHomeLink logoClassName="h-12 w-auto" className="mb-2 self-center lg:hidden"` |
| `PublicLayout.tsx` painel navy | computador | `img alt=""` dentro do `aside aria-hidden` | `BrandHomeLink tone="onDark" logoClassName="block h-11 w-auto" className="self-start"`. **Tirar `aria-hidden` do `aside`** (não pode haver link focável dentro) e pôr `aria-hidden="true"` só no bloco de título/texto/lista (marketing repetido) e na folha decorativa |
| `SignupLayout.tsx` barra branca | celular | símbolo `alt=""` + texto "Pontua" soltos | `BrandHomeLink variant="symbol"` + o texto "Pontua" **dentro** do mesmo link (`gap-2 pr-2`, o link ganha `px-1.5` e deixa de ser `size-touch`); `flex-1` passa para um espaçador |
| `SignupLayout.tsx` painel navy | computador | selo com `img alt="Pontua"` | `BrandHomeLink tone="onDark"` (mesmo que o `PublicLayout`) |
| `LandingHeader.tsx` | ambas | `<Link to=/>` `rounded-sm`, `alt=landing:homeLink` | `BrandHomeLink logoClassName="h-7 w-auto lg:h-[34px]" className="mr-auto -ml-1.5"` (com sessão vai a `/app`) |
| `LandingFooter.tsx` | ambas | `img alt="Pontua"` | **decorativa**: `alt=""` (o cabeçalho já nomeia o site) — não é link |
| `ProductPreview.tsx` (landing) | ambas | ilustração | decorativa (sem mudança) |
| Mockups, e-mails, PWA | — | — | sem mudança |

### 21.2 Cabeçalho e chamadas da landing com sessão — US1 cenário 2

Com `isAuthenticated`, **toda** chamada "Entrar"/"Já tenho conta" da landing vira **"Abrir o app"**
→ `paths.app()`. "Criar conta" sai **só do cabeçalho** (no hero/planos continua: quem tem conta pode
querer outra empresa — FR-001 não muda o resto da página).

| Lugar | Sem sessão (hoje) | Com sessão |
|---|---|---|
| `LandingHeader` | "Entrar" (link de texto 44) + "Criar conta" (`primary sm`) | **um** botão `primary sm`: texto "Abrir o app" + `ArrowRight` 20 px **depois** do texto (`aria-hidden`), `gap-1.5`, `ml-1`. Chave `landing:nav.openApp`. "Planos" (≥ 600 px) continua |
| `LandingHero` CTA secundário | "Já tenho conta" (`secondary lg`) | "Abrir o app" (`secondary lg`, `ArrowRight` depois do texto). Chave `landing:hero.openApp` |
| `FinalCta` | "Entrar" (`outline-dark lg`) | "Abrir o app" (`outline-dark lg`). Chave `landing:final.openApp` |
| `LandingFooter` | link "Entrar" | link "Abrir o app". Chave `landing:footer.openApp` |

- Ícone **depois** do texto porque é "seguir em frente" (o `Button` só tem ícone à esquerda: usar
  `buttonClasses()` num `<Link>` e o `ArrowRight` como último filho).
- Em 320 px o cabeçalho com sessão fica: logo (≈ 104 px) + "Abrir o app" (≈ 148 px) — cabe com
  folga; sem sessão continua como hoje.
- Implementação: `landingLinks.ts` ganha um seletor (`useLandingAccess()` → `{ to, labelKey }`)
  para os quatro lugares usarem a mesma regra.

Textos novos (pt-BR):

```json
"comum": { "brandHome": { "app": "Pontua — início do app", "site": "Pontua — página inicial" } }
"landing": { "nav": { "openApp": "Abrir o app" }, "hero": { "openApp": "Abrir o app" },
             "final": { "openApp": "Abrir o app" }, "footer": { "openApp": "Abrir o app" } }
```

### 21.3 Estado pressionado e hover — FR-011

Regra: no Tailwind 4, `hover:` só gera CSS dentro de `@media (hover: hover)` — **no celular não
existe hover**. Portanto **toda classe com `hover:` precisa de um `active:` correspondente** no
mesmo elemento, e a resposta tem de aparecer em ≤ 100 ms (`duration-fast`).

| Tipo de alvo | Pressionado (`active:`) |
|---|---|
| Botão `primary` | `bg-primary-pressed` + `scale-[0.98]` (já existe) |
| `secondary`, `google` | `bg-surface-3` + escala (já existe) |
| `tertiary` | `bg-surface-2` + escala (já existe) |
| `danger` | **novo** `active:brightness-90` + escala (sem cor nova) |
| `danger-ghost` | `bg-danger-soft` (já existe) |
| `success` | **novo** `active:brightness-90` + escala |
| `reject` | **novo** `active:bg-danger-soft` + escala (o hover passa a ser `hover:bg-danger-soft/60`) |
| `light` (sobre navy) | **novo** `active:bg-primary-soft` + escala |
| `outline-dark` (sobre navy) | **novo** `active:bg-pressed-on-dark` + escala |
| `icon` | `bg-surface-3` (já existe) — sem escala visual perceptível, manter |
| Linha de lista / link de bloco / cartão-opção | `active:bg-pressed` (sem escala: escalar uma linha inteira "pula") |
| Chip de filtro, segmento, aba | `active:bg-pressed` no não selecionado; no selecionado `active:brightness-95` |
| Link de texto | `active:bg-primary-soft` (com `inline-hit` ou `min-h-touch`, `rounded-sm`) |
| Fechar do toast, olho da senha, limpar busca, fechar do modal | `active:bg-pressed` |

**Hover não revela nada.** Levantamento no código em 16/12/2026: **nenhuma** ação aparece só com
hover (`group-hover`, `opacity-0 … hover:`, `onMouseEnter`) e nenhuma informação essencial está em
`title`. A regra fica registrada para o futuro: ações de linha (editar, remover) são sempre visíveis
ou ficam num menu aberto por toque; tooltips são só complemento de algo já visível.

### 21.4 Especificação por componente

Medidas = **área de toque** (o desenho pode ser menor quando dito). Espaço entre alvos vizinhos
distintos ≥ 8 px (`gap-2`) em ambas as faixas, **exceto** peças de um mesmo controle (segmentos,
abas, itens da BottomNav) e linhas de lista empilhadas de largura total (cada linha é um alvo
inteiro, separadas por divisor).

| Componente | Celular (`< 1024`) | Computador (`≥ 1024`) |
|---|---|---|
| **Botão `primary`/`secondary`/`danger` `md`** (ações principais: salvar, confirmar, avançar, enviar, registrar) | altura **48**, largura total quando é a ação da tela/cartão (`fullWidth`) ou dentro da `FormActionBar`; padding 18 px; texto `button` 16/650 | altura 48, largura automática (mín. 120 px), em linha à direita |
| **Botão `sm`** (ações secundárias em linha/cartão: Incluir, Copiar, Reenviar, Compartilhar) | altura **44**, padding 14 px; **gap 8 px** entre botões vizinhos | igual |
| **Botão `lg`** | altura **56** (`min-h-control-lg`) | 56 |
| **Botão `tertiary`/`ghost`** | altura 44 (`sm`) ou 48 (`md`); fundo só no pressionado | sublinhado no hover |
| **Botão `icon`** | alvo **44 × 44** (`size-touch`), ícone **20 px** (24 na navegação/setas de período); vários lado a lado com **gap 8** | igual (não reduzir) |
| **Ícone com desenho < 44** (selo, avatar tocável, ícone num campo) | `touch-hit` (alvo 44 centrado) ou `size-touch` com o desenho no centro | igual |
| **Link de texto solto** (única ação de um bloco: "Ver cargos", "Ir para Membros") | link de bloco: `inline-flex min-h-touch items-center` + `active:bg-primary-soft rounded-sm px-1 -mx-1` | igual |
| **Link dentro de frase** (Trans: "Não tem conta? **Criar conta**", "Cadastre um cargo") | `inline-hit` (alvo ≈ 44 vertical, linha inalterada); nunca dois links na mesma frase a < 8 px | igual |
| **Item de lista clicável** (Membros, Cargos, Equipes, Empresa, Histórico) | linha inteira é o alvo: `min-h-16` (64), padding 16 px, `active:bg-pressed`; chevron 20 px à direita só indica | `min-h-14` (56) permitido; `hover:bg-surface-2` |
| **Linha com ação própria** (ex.: linha + botão "Remover") | a ação fica num `icon`/`sm` 44 à direita, com 8 px de folga até a área da linha; a linha não pode "engolir" o toque perto do botão | igual |
| **Abas (`HomeTabs`)** | altura **48** (`h-tabs`), largura igual por aba, sem gap (peça única) | 48, largura pelo texto |
| **Controle segmentado / `BillingPeriodToggle`** | segmento ≥ 44 de altura (contêiner 52 com `p-1`), largura igual; sem gap extra (peça única) | igual, largura do contêiner limitada |
| **Chips de filtro** (atalhos de período, dias da semana) | altura **44**, padding 14–16 px, **gap 8** (hoje 6 px nos dias da semana) | igual |
| **Filtro de situação do painel** (`SituationChips` → `SegmentedControl` variante `count`, §12.3) | trilho 52 px, partes iguais ≥ 44 px de altura, gap 4 | igual |
| **Chip removível** (selecionados no `MemberPickerModal`) | chip 44 de altura, `X` como `icon` 44 colado à direita dentro do chip; gap 8 entre chips | igual |
| **BottomNav** | 64 + safe-area; cada destino `flex-1` × 64; ícone 24, rótulo `caption`; `active:bg-pressed` **novo** (hoje sem resposta ao toque) | não existe |
| **SideNav** | não existe | itens 48 empilhados (gap 4 permitido: linhas de largura total); `hover:bg-surface-2` + `active:bg-pressed` |
| **TopBar** | 56 de altura; logomarca 44 · `CompanySwitcher` 44 (`flex-1`) · Conta 44; **gap 8** entre os três (hoje 4) | não existe |
| **`CompanySwitcher`** gatilho | altura 44, `active:bg-pressed` **novo** | igual |
| **`CompanySwitcher`** lista | cada empresa é uma linha `min-h-14` inteira (rádio 20 px dentro de `label`); ações do rodapé ("Criar empresa", "Entrar com convite") 48 | igual |
| **Campo de texto / `Select` / `SearchField`** | altura **48**, texto 16 px (evita zoom do iOS); botão interno (olho, limpar) `size-touch` 44 com `active:bg-pressed` | igual |
| **`TextArea`** | mínima 96 (2 linhas + padding), texto 16 | igual |
| **Checkbox / radio nativos** | caixa visual 20–24 px **dentro de um `label` de linha inteira** `min-h-12` (48), `gap-3`, texto clicável; nunca o quadradinho sozinho como alvo | `min-h-touch` (44) permitido |
| **Switch** (`RecordsPunchesSwitch`, dia de trabalho) | trilho 52 × 32 dentro de alvo `size-touch`; quando tiver rótulo, a linha inteira (`label`) é o alvo | igual |
| **`NumberStepper`** | botões 48 × 48 (já), gap 8 até o número | igual |
| **Modal (rodapé de ações)** | folha de baixo; botões **48**, empilhados em largura total com a primária **em cima** (`flex-col-reverse`, já é assim), gap 8; **novo:** o rodapé gruda no fim da folha quando o conteúdo rola (item 28 do inventário) | rodapé em linha à direita, gap 12, largura automática |
| **Modal (fechar)** | `X` `icon` 44 no canto, 8 px das bordas | 12 px das bordas |
| **Toast** | fechar 44 × 44 (já) + `active:bg-pressed` **novo**; **ação no toast** (quando existir): botão `sm` 44 `tertiary`, à direita do texto, gap 8 até o fechar; **toda ação de toast também tem outro caminho na tela** (o toast some sozinho) | igual |
| **`UpdatePrompt`** | botões `sm` 44 com gap 8 (já) | igual |
| **Paginação / "Carregar mais"** (não existe hoje; regra para quando existir) | "Carregar mais" = `secondary md` 48 de largura total no fim da lista; setas de página = `icon` 44 com gap 8 e rótulo "Página 2 de 5" entre elas | botão de largura automática centrado |
| **`PeriodFilter`** | setas `icon` 44 (ícone 24) com **gap 8** (hoje 4); no personalizado a data vira pílula `primary-soft` com borda + `X` 44 na mesma linha, sem `flex-wrap` (§4.1) | igual |
| **Botão de ponto (`PunchButton`)** | 184 (sem mudança) | 216 |
| **Cartão-opção** (`WelcomePage`, `ContractPlanPage`, `PaymentMethodPicker`, `SavedCardOption`) | cartão inteiro é o alvo, ≥ 72 px, `active:bg-pressed` **novo** | `hover:bg-surface-2` |

### 21.5 Ação principal ao alcance do polegar — `FormActionBar`

Peça compartilhada (a mesma barra que o `FormPageLayout` da §20.1 descreve; quando o
`FormPageLayout` for implementado, ele usa esta peça).

```
<FormActionBar note?={ReactNode} noteId?={string}>
  {botões — secundária ANTES da primária no DOM}
</FormActionBar>
```

| Faixa | Comportamento |
|---|---|
| `< 1024` | `data-action-bar` · `sticky bottom-0 z-(--z-sticky) -mx-4 mt-6 bg-surface shadow-nav px-4 pt-3 pb-[calc(12px+env(safe-area-inset-bottom))]` · botões `flex flex-wrap-reverse gap-2`; primária `flex-[1_1_12rem]` 48 de altura; secundária `flex-[1_1_auto]`; uma ação só = largura total. `note` em `caption text-muted` centrada acima dos botões, ligada à primária por `aria-describedby` |
| `≥ 1024` | em linha, sem fundo/sombra/padding: `lg:static lg:mx-0 lg:bg-transparent lg:p-0 lg:shadow-none lg:justify-end lg:gap-3`, largura automática |

- É o **último filho da coluna de conteúdo** (não `fixed`): nunca cobre o fim do formulário, e em
  formulário curto fica logo depois do último campo (não é preciso colar no rodapé da tela).
- **Com BottomNav** (rotas do `AppShell`): a barra fica **acima** da BottomNav, porque o `<main>` já
  reserva o espaço dela; `sticky bottom` deve então usar
  `bottom-[calc(var(--pt-tabbar-h)+env(safe-area-inset-bottom))]` e `pb-3` (sem safe-area,
  que já está na BottomNav). Fora do `AppShell` (cadastro, sem empresa): `bottom-0` + safe-area.
- **Teclado virtual.** Não mudar o `<meta viewport>` (sem `interactive-widget`). Enquanto o teclado
  estiver aberto (`window.visualViewport.height < window.innerHeight - 150`, observado no evento
  `resize` do `visualViewport`; hook novo `useVirtualKeyboardOpen()` sem dependência), a barra fica
  **escondida** (`hidden` só `< 1024`) e o formulário continua enviável pela tecla do teclado: todo
  formulário com a barra é um `<form onSubmit>` de verdade, e o último campo de texto tem
  `enterKeyHint="done"` (ou `"send"`/`"next"` conforme o caso). Ao fechar o teclado a barra volta.
  Sem `visualViewport` (navegador antigo): a barra fica sempre visível.
- **Foco.** `scroll-padding-bottom` da base (§21.0) mantém o campo focado visível acima da barra.
- **Carregando/desabilitado/sem conexão**: estados do `Button` (§0); "Disponível com conexão" vai
  no `note`.

**Onde usar (lista fechada para esta feature):**

| Tela | Botões na barra (`< 1024`) | `≥ 1024` |
|---|---|---|
| `PositionEditorPage` (novo e editar cargo) | "Salvar cargo" (primária, `form="…"`) | continua **no `aside` fixo** como hoje — renderizar um só botão e escolher o lugar com `useIsDesktop()` (não duplicar no DOM) |
| `NewCompanyPage` e `StepCompany` (via `CompanyForm`) | ação de envio do `CompanyForm` (prop nova `stickyActions`) e, no cadastro, "Voltar" à esquerda | em linha, como hoje |
| Páginas do `FormPageLayout` (§20, quando implementadas) | as da §20.1 | §20.1 |

**Quando NÃO usar:** telas públicas curtas e centradas (login, esqueci a senha, nova senha,
convite, conta do cadastro) — o botão já fica ao alcance logo abaixo de 2–3 campos e o teclado
cobriria a barra; páginas com **mais de um formulário/ação independente** (`AccountPage`,
`CompanySettingsPage`: cada seção mantém seu botão); modais (têm rodapé próprio, §21.4);
telas cuja ação principal já é o botão de ponto; listas (ação de criar fica no `PageHeader`).

### 21.6 Inventário de implementação (para o `react-developer`)

Arquivo/componente atual → o que muda. "Pressionado" = adicionar o `active:` da §21.3.

**Tokens e base**

1. `frontend/src/styles/tokens.css` — copiar de `docs/design/tokens.css` as 8 linhas novas do bloco
   "Toque — feature 010" (§6, depois de `--pt-checkbox`): `--pt-touch-gap`, `--pt-control-h-lg`,
   `--pt-action-bar-pad`, `--pt-action-bar-h`, `--pt-inline-link-pad`, `--pt-pressed`,
   `--pt-pressed-on-dark`, `--pt-pressed-scale`. Nada existente muda de valor.
2. `frontend/src/styles/theme.css` — copiar de `docs/design/tailwind-theme.css`: `--color-pressed`,
   `--color-pressed-on-dark`, `--spacing-control-lg`, `--spacing-touch-gap`, `--spacing-action-bar`,
   os `@utility touch-hit` e `inline-hit` e o `@layer base` da feature 010 (tap-highlight,
   `touch-action: manipulation`, `scroll-padding-bottom` com `[data-action-bar]`).

**Logomarca e landing**

3. **Novo** `components/BrandHomeLink.tsx` (§21.1) + chaves `comum:brandHome.app|site`.
4. `AppShell.tsx` — símbolo → `BrandHomeLink variant="symbol"`; `header` `gap-1` → `gap-2`.
5. `SideNav.tsx` — `<Link>` da logo → `BrandHomeLink` (ganha `min-h-touch` e pressionado); itens
   `NavLink` ganham `active:bg-pressed`.
6. `BareLayout.tsx` — `<Link className="rounded-control">` → `BrandHomeLink` (alvo 44); `pl-4` → `pl-2.5`.
7. `PublicLayout.tsx` — logo do celular vira `BrandHomeLink`; selo do painel navy vira
   `BrandHomeLink tone="onDark"`; `aria-hidden` sai do `aside` e vai para os blocos decorativos.
8. `pages/signup/SignupLayout.tsx` — barra do celular: símbolo + "Pontua" dentro de um
   `BrandHomeLink`; selo do painel navy → `BrandHomeLink tone="onDark"`.
9. `landing/LandingHeader.tsx` — logo → `BrandHomeLink` (com sessão vai a `/app`); com sessão
   "Entrar" + "Criar conta" → um botão `primary sm` "Abrir o app" + `ArrowRight`; `gap-1` → `gap-2`
   no contêiner e no `nav`.
10. `landing/landingLinks.ts` — seletor `useLandingAccess()`; `LANDING_LINK` ganha
    `active:bg-pressed`. `LandingHero`, `FinalCta`, `LandingFooter` usam o seletor ("Abrir o app"
    com sessão); `LandingFooter` logo `alt=""` e `nav` `gap-x-1` → `gap-x-2`.
11. i18n: `landing:nav.openApp`, `landing:hero.openApp`, `landing:final.openApp`,
    `landing:footer.openApp`; remover `landing:homeLink`.

**Botões**

12. `buttonStyles.ts` `VARIANTS` — pressionado nas variantes sem `active:`: `danger`
    (`active:brightness-90`), `success` (`active:brightness-90`), `reject` (`active:bg-danger-soft`,
    hover `hover:bg-danger-soft/60`), `light` (`active:bg-primary-soft`), `outline-dark`
    (`active:bg-pressed-on-dark`).
13. `buttonStyles.ts` `SIZES` — `lg: min-h-14` → `min-h-control-lg` (mesmo valor, 56, via token).
    `sm` continua `min-h-control-sm` (44) e `md` `min-h-control` (48): **já atendem**.
14. Grupos de `Button size="sm"` lado a lado com `gap-1`/`gap-x-0.5` → `gap-2`:
    `DayCard.tsx` (rodapé de ações, l. ~293), `InvitationRow.tsx` (l. ~154: `-mx-3 gap-x-0.5` → `-mx-3 gap-x-2`;
    cartão `gap-1` → `gap-2`).
15. Grupos de `Button variant="icon"` com `gap-1` → `gap-2`: `ScheduleEditor.tsx` (subir/descer/remover
    período, l. ~157), `PeriodFilter.tsx` (contêiner l. ~130; pílula "Personalizado" + `X` ganha
    `gap-2`).

**Links, linhas e opções (pressionado novo; hoje só têm `hover:`)**

16. `CompanySwitcher.tsx` — gatilho (l. ~56) e linhas da lista (l. ~88): `active:bg-pressed`.
17. `InstallAppButton.tsx` (l. ~81), `MemberPickerModal.tsx` (linhas l. ~261 e chip l. ~343),
    `PaymentsList.tsx` (l. ~271), `TeamsView.tsx` chips (l. ~118), `CompanyPage.tsx` (l. ~154),
    `MembersPage.tsx` (l. ~207/254), `PositionsPage.tsx` (l. ~148/304), `TeamsPage.tsx` (l. ~191),
    `PlanPage.tsx` (l. ~598), `WelcomePage.tsx` (`OPTION_CLASSES`), `ContractPlanPage.tsx` (l. ~175):
    `active:bg-pressed`.
18. `Modal.tsx` fechar (l. ~149), `TextField.tsx` olho (l. ~91), `SearchField.tsx` limpar (l. ~54):
    `active:bg-pressed`. `index.css` toast: regra `[data-close-button]:active { background: var(--pt-pressed) }`.
19. `PageHeader.tsx` link de volta (l. ~74): `active:bg-primary-soft`.
20. `BottomNav.tsx` itens (l. ~42): `active:bg-pressed` (hoje sem resposta ao toque).
21. Links em frase **sem alvo**: `LoginPage.tsx` "Criar conta" (l. ~229), `NoActivePositionsHelp.tsx`
    (link do Trans, l. ~19) → `inline-hit` (+ `active:`). `InvitePage.tsx` (l. ~282) já tem
    `min-h-touch`: só pressionado.
22. Links de bloco com `min-h-touch` sem pressionado (`STEP_LINK` em `PlanChangeModal.tsx`,
    `MEMBERS_LINK` em `PositionArchiveModals.tsx`, `UpgradeLink.tsx`, `PositionEditorPage.tsx` l. ~645,
    `ON_DARK_LINK` em `SignupLayout.tsx`) → `active:bg-primary-soft rounded-sm` (sobre navy:
    `active:bg-pressed-on-dark`).

**Chips e espaçamento**

23. `ScheduleEditor.tsx` dias da semana (l. ~474): `gap-1.5` → `gap-2`; lista de dias (l. ~546)
    `gap-1.5` → `gap-2`. `TeamsView.tsx` chips de situação já têm `gap-2` (sem mudança de espaço).
    `MemberPickerModal.tsx` chips selecionados (l. ~330): `gap-1.5` → `gap-2`.
24. `MemberDetailPage.tsx` chips de equipe (l. ~376, `h-7`): **não tocáveis** (são `li` de leitura) —
    sem mudança; não transformar em link sem dar 44 de altura.

**Formulários**

25. **Novo** `components/FormActionBar.tsx` (§21.5) + **novo** `hooks/useVirtualKeyboardOpen.ts`.
26. `PositionEditorPage.tsx` — no celular "Salvar cargo" sai do `aside` e vai para a
    `FormActionBar` (um só botão, lugar por `useIsDesktop()`); último campo de texto com `enterKeyHint`.
27. `CompanyForm.tsx` — prop `stickyActions` (usada por `NewCompanyPage` e `StepCompany`): botão
    de envio dentro da `FormActionBar` no celular.
28. `Modal.tsx` `ModalFooter` — empilhamento já está certo (`flex-col-reverse gap-2`, largura total).
    Acrescentar só no celular: `max-lg:sticky max-lg:bottom-0 max-lg:-mx-4 max-lg:px-4 max-lg:pt-3
    max-lg:-mb-[max(1rem,env(safe-area-inset-bottom))] max-lg:pb-[max(1rem,env(safe-area-inset-bottom))]
    max-lg:bg-surface max-lg:border-t max-lg:border-separator` — a folha (`Content`) é o contêiner de
    rolagem, então "Confirmar/Cancelar" ficam sempre visíveis no fim da folha.

**Testes** (Vitest + vitest-axe): logomarca com/sem sessão (destino e nome), landing com sessão
("Abrir o app", sem "Entrar"), `FormActionBar` escondida com teclado aberto (mock de
`visualViewport`), axe sem violação nos layouts alterados (o `aside` do `PublicLayout` sem link em
`aria-hidden`).

---

## 22. Justificativa de falta — feature 012

Spec [`012-justificativa-falta`](../../specs/012-justificativa-falta/spec.md) (FR-001–FR-013),
contrato [`contracts/api.md`](../../specs/012-justificativa-falta/contracts/api.md). Mockup
[`screens/justify-012.html`](screens/justify-012.html) (360 e 1280 px, 9 variantes).

**Direção visual**: a mesma do app (utilitário calmo, cartões claros, navy/primary). Nada de cor
nova: a justificativa usa **azul primary** para o *tipo* (é informação, não alerta) e as cores de
situação que já existem (`success` Aprovada, `warning` Aguardando, `danger` Recusado). Todo estado
tem **texto + ícone + cor** (nunca só cor).

### 22.0 Tokens, ícones e dependências

- **Nenhum token novo**, nenhuma dependência nova. Usa `primary`, `primary-soft`, `surface`,
  `surface-2`, `border`, `success(-soft)`, `warning(-soft)`, `danger(-soft)`, `neutral(-soft)`,
  `focus`, `touch` (44), `control-h-sm` (44).
- **Ícones lucide-react novos no app** (todos `aria-hidden`):

| Uso | Ícone |
|---|---|
| Tipo `dayOff` — Dispensa | `DoorOpen` |
| Tipo `holiday` — Feriado | `Flag` |
| Tipo `medical` — Justificativa médica | `Stethoscope` |
| Ação "Justificar" | `CalendarCheck` |
| Aprovada / Aguardando / Recusado | `CircleCheck` / `Hourglass` / `CircleX` (já usados) |
| Cancelar pedido / Remover | `Undo2` / `Trash2` (já usados) |

- Mapa único (sugestão `frontend/src/utils/justification.ts`, sem JSX):
  `JUSTIFICATION_TYPES = ["dayOff", "holiday", "medical"] as const` (ordem fixa da tela) e
  `JUSTIFICATION_ICON: Record<JustificationType, LucideIcon>`.

### 22.1 Quem vê o quê (modo do modal)

| Onde | Quem | Endpoint | Nasce | Modo do modal |
|---|---|---|---|---|
| Histórico (`HistoryPage`) | membro/gerente comum | `POST justifications/me` | `pending` | `request` |
| Histórico (`HistoryPage`) | **dono** da empresa (dia dele) | `POST justifications/me` | `approved` (R-04) | `direct` |
| Pontos do colaborador (`CollaboratorPunchesPage`) | responsável que supervisiona | `POST members/{id}/justifications` | `approved` | `direct` |

O modo só muda **textos** (descrição, aviso, botão principal, toast); o layout é o mesmo.

### 22.2 `JustifyDayModal` (novo, `components/JustifyDayModal.tsx`, carregado por `lazyModals`)

Composição: `Modal` + `ModalContent size="lg"` (folha no celular, centrado ≥ 640 px — o mesmo do
`ManualPunchModal`) + `ModalHeader`/`ModalTitle`/`ModalDescription` + `ModalBody` + `ModalFooter`
com `Button`. Formulário `<form noValidate>` com `onSubmit`.

**Props**

```ts
interface JustifyDayModalProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  date: string;                       // "YYYY-MM-DD"
  mode: "request" | "direct";         // §22.1
  memberName?: string;                // obrigatório em "direct" vindo de Pontos do colaborador
  submit: (input: { type: JustificationType; note: string | null }) => Promise<DayJustification>;
  onDone: (result: DayJustification) => void;   // a página recarrega o período e mostra o toast
  onConflict: () => void;             // 409: a página fecha, recarrega e mostra o toast de aviso
}
```

**Estrutura (de cima para baixo)**

1. `ModalTitle`: `historico:justify.title` → "Justificar {{date}}" com `formatYmdLong` sem o ano
   (ex.: "Justificar segunda, 15 de dezembro"). Botão fechar (X) padrão do `ModalHeader`.
2. `ModalDescription`:
   - `request`: "Escolha o motivo. O pedido vai para o responsável aprovar."
   - `direct` com `memberName`: "**{{name}}** · o dia fica justificado na hora, sem passar por
     aprovação." (nome em `font-semibold text-text`).
   - `direct` sem `memberName` (dono no próprio histórico): "Escolha o motivo. Como você é o
     responsável, o dia fica justificado na hora."
3. `Notice variant="danger" role="alert"` de erro do envio (§22.2.5), **só quando houver erro**,
   primeiro item do corpo.
4. **Grupo de tipo** (obrigatório, nenhum marcado ao abrir):
   - `<fieldset>` com `<legend>` visível "Tipo" (`text-label font-[650]`), `aria-describedby` do erro
     quando houver; `aria-invalid` no fieldset não existe — o erro vai em `<p id>` ligado por
     `aria-describedby` em cada `<input>` (§7.1).
   - 3 opções empilhadas (`flex flex-col gap-2`), ordem `dayOff`, `holiday`, `medical`. Cada uma é
     um `<label>` que envolve `<input type="radio" name="justification-type">` **nativo e visível**
     (`size-5 accent-primary mt-0.5 shrink-0`) — mesmo padrão do `CompanySwitcher`. Setas trocam a
     opção (comportamento nativo do radiogroup), `Tab` entra/sai do grupo.
   - Cartão da opção: `flex items-start gap-3 min-h-16 p-3 rounded-control border border-border
     bg-surface cursor-pointer`; marcado (`has-[:checked]:`) `border-primary bg-primary-soft
     shadow-[inset_0_0_0_1px_var(--pt-primary)]` (borda de 2 px sem pular o layout); foco
     `has-[:focus-visible]:outline-3 has-[:focus-visible]:outline-offset-2 has-[:focus-visible]:outline-focus` no cartão inteiro (padrão do `ScheduleEditor`). Pressionado
     `active:bg-pressed` (§21). **Sem estado só em hover**.
   - Dentro: rádio · ícone do tipo em círculo `size-9 rounded-full bg-surface-2 text-primary`
     (marcado: `bg-surface`) · texto: rótulo `font-[650] text-body` + descrição
     `text-caption text-muted` (2 linhas no máx. em 360 px).
   - Erro (enviar sem tipo): `<p id="justify-type-error" class="err">` com `CircleAlert` abaixo da
     legenda, borda `border-danger` nas 3 opções, foco vai para o **primeiro rádio**.
5. `TextArea` "Observação" `optional`, `maxLength={500}`, `showCounter`, 3 linhas, `help`:
   - `request`: "O responsável verá a observação ao analisar o pedido."
   - `direct` com nome: "{{firstName}} verá a observação no histórico."
   - `direct` sem nome: sem `help`.
   Envia `note: trimmed || null`.
6. `Notice variant="info"` (ícone `Info`):
   - `request`: "O pedido fica **aguardando aprovação**. Depois de aprovado, as horas previstas do
     dia são zeradas; as marcações feitas continuam contando."
   - `direct`: "As horas previstas do dia são zeradas; as marcações feitas continuam contando."
7. `ModalFooter`: `Button variant="secondary"` "Cancelar" (fecha) + `Button variant="primary"`
   `type="submit"`:
   - `request`: "Enviar pedido" / enviando "Enviando…"
   - `direct`: "Justificar dia" / enviando "Salvando…"
   No celular os botões ocupam a largura (padrão do `ModalFooter`: principal acima; ≥ 640 px lado a
   lado à direita). `loading` desabilita os dois, mantém o rótulo de carregamento e `aria-busy`.
   Durante o envio o modal não fecha (mesmo guard do `ManualPunchModal`).

**22.2.5 Erros do envio**

| Situação | O que acontece |
|---|---|
| Sem tipo | Erro no grupo (§22.2 item 4). Não chama a API. |
| Offline antes de enviar (`useOnlineStatus` false) | Botão principal fica habilitado; ao tocar, mostra o `Notice danger` "Sem conexão…" sem chamar a API. O botão "Justificar" que abre o modal já fica desabilitado offline (§22.3), então isso só ocorre se a rede cair com o modal aberto. |
| Falha de rede / 5xx | `Notice danger` (ícone `CloudOff`): "Sem conexão. Seus dados continuam aqui; tente de novo quando a internet voltar." Tipo e observação preservados; mesmo botão tenta de novo. Foco vai para o aviso (`tabIndex={-1}`). |
| 400 | `Notice danger` (ícone `CircleAlert`): "Não foi possível justificar este dia. Ele pode não ser um dia de trabalho ou estar fora do período do vínculo." Se a mensagem do servidor vier, usar a do servidor. |
| 403 | `Notice danger`: "Você não tem permissão para justificar este dia." |
| 409 | Fecha o modal, chama `onConflict` → a página recarrega o período e mostra `toast.warning` "Este dia já tem uma justificativa" / "Outra pessoa registrou antes. A lista foi atualizada." |
| 201 | Fecha, `onDone` → recarrega o período, `toast.success`: `request` "Pedido enviado" / "Justificativa médica · seg, 15 dez — aguardando aprovação."; `direct` "Dia justificado" / "Dispensa · seg, 15 dez". |

**Acessibilidade**: título obrigatório (`ModalTitle`), descrição ligada (`ModalDescription`), foco
inicial no **primeiro rádio** (`onOpenAutoFocus` → ref), devolução do foco ao botão "Justificar"
(já garantida pelo `ModalContent`, N-03), `Esc` fecha (exceto enviando), alvos ≥ 44 px (opções 64,
botões 48/44), contraste: `text-muted` sobre `primary-soft` ≥ 4,5:1 (mesmo par já usado no selo
"Manual"), axe sem violação.

### 22.3 `DayCard` — ação, etiquetas e bloco da justificativa

`day.justification` (contrato §4) é `null`, a **ativa** (`pending`/`approved`) ou, sem ativa, a
última `rejected`. `cancelled` nunca chega.

**a) Etiquetas no cabeçalho** (a linha `flex flex-wrap gap-1.5` logo abaixo da data, **antes** das
existentes):

| `justification` | Etiquetas (nesta ordem) |
|---|---|
| `pending` | Tipo (`primary-soft`/`primary` + ícone do tipo) · "Aguardando aprovação" (`warning-soft`/`warning` + `Hourglass`) |
| `approved` | Tipo · "Aprovada" (`success-soft`/`success` + `CircleCheck`) |
| `rejected` | Tipo **apagado** (`neutral-soft`/`neutral`) · "Recusado" (`danger-soft`/`danger` + `CircleX`) |
| `null` | nada |

- Estender o `Tag` interno do `DayCard` com os tons `success` e `neutral` (hoje `danger | warning |
  primary`). Altura 24 px (`--pt-badge-h`), `text-caption font-semibold`, ícone `size-3.5`.
- **Convivência com as etiquetas da 011**: com justificativa `approved` o servidor já não manda
  `issue` (sem "Sem marcação"/"Incompleto"), e as horas previstas vêm zeradas — só ficam as
  etiquetas da justificativa. Com `pending` o dia mantém a situação calculada (as horas não mudam até
  aprovar) e as etiquetas existentes aparecem **depois** das da justificativa ("Justificativa
  médica · Aguardando aprovação · Sem marcação"). Com `rejected` idem ("Feriado · Recusado · Sem
  marcação"). "N pendentes" (marcações) e "Hoje" continuam como estão. A faixa lateral
  vermelha/amarela segue `missing`/`incomplete` como hoje.
- `defaultExpanded`: incluir `justification?.status === "pending"` (abre no celular como dia com
  pendência).

**b) Bloco no corpo** (primeiro item do corpo expandido, antes de "Nenhuma marcação…"/períodos):

```
┌ ○ ícone ─ Tipo  [situação]                         ┐  bg-surface-2, rounded-control,
│          Pedida por você em 16/12 às 07:40          │  mx-4 mt-3 p-3, gap-3
│          “Observação…”         (bg-surface, só se houver)
│          Aprovada por Carlos Mendes em 11/12 às 08:15 · Motivo: “…”
└─────────────────────────────────────────────────────┘
```

- `<section aria-label="Justificativa">` com ícone do tipo em círculo `size-9 bg-surface
  text-primary` (rejeitada: `text-neutral`), título `font-[650]` + etiqueta de situação repetida
  (para leitores de tela o cabeçalho pode ser recolhido).
- Linha de autoria (`text-caption text-muted`):
  - `createdBy.memberId` = eu → "Pedida por você em {{date}} às {{time}}" (status `pending`/
    `rejected`/`approved` por outro) ou "Registrada por você em …" quando `approved` sem
    `reviewedBy` diferente (registro direto).
  - outro → "Pedida por {{name}} em …" (pedido) / "Registrada por {{name}} em …" (registro direto:
    `status approved` e `reviewedBy` null ou igual a `createdBy`).
- Observação: `<p class="mt-1.5 rounded-sm bg-surface px-2.5 py-2 text-body-sm">` com
  `<span class="sr-only">Observação: </span>“{{note}}”` (mesmo padrão da justificativa da marcação).
- Linha de decisão (`text-caption text-muted`), só quando `reviewedBy` ≠ `createdBy`:
  "Aprovada por {{name}} em {{date}} às {{time}}" / "Recusado por {{name}} em …" e, com
  `reviewNote`, " · Motivo: “{{note}}”".
- `pending`: linha extra — colaborador: "Aguardando a análise do responsável. Enquanto isso, as
  horas do dia não mudam."; responsável (Pontos do colaborador): "Para aprovar ou recusar, use o
  painel de Aprovações." + link `text-primary font-semibold min-h-touch inline-flex` "Abrir
  Aprovações" para `paths.approvals` com `?date=` do dia se o painel aceitar (senão sem query).
- Datas com `formatDateTimeShortInZone(..., timeZone)`.

**c) Ações no rodapé** (a mesma faixa `flex flex-wrap gap-2 border-t border-separator px-2 py-1.5`
do "Incluir marcação"; botões `Button size="sm"` = 44 px):

| Condição | Botão | Variante |
|---|---|---|
| `onJustify` presente, `!noPunchDay`, `day.isWorkDay`, sem justificativa ativa (`null` ou `rejected`), e dentro da janela da página | "Justificar" + `CalendarCheck`; `aria-label` "Justificar o dia {{date}}" | `secondary` (ao lado de "Incluir marcação", depois dele) |
| `onCancelJustification` presente, `pending` e `createdBy` = eu | "Cancelar pedido" + `Undo2`; `aria-label` "Cancelar o pedido de justificativa de {{date}}" | `danger-ghost` |
| `onRemoveJustification` presente, `pending` ou `approved` (responsável) | "Remover justificativa" + `Trash2`; `aria-label` "Remover a justificativa de {{date}}" | `danger-ghost` |

- Dia de folga (`!isWorkDay`), cargo sem ponto e dia futuro: **sem** "Justificar" (FR-010). O
  `DaysOffCard` não muda.
- Offline ou empresa bloqueada: os botões ficam `disabled` (mesmo `actionsDisabled` existente) — a
  explicação já aparece no topo da página (`OfflineBanner`/`BlockedReason`).
- Ordem no rodapé: "Incluir marcação" · "Justificar" · ação destrutiva por último. Em 360 px quebram
  em linhas (`flex-wrap`), nunca encolhem abaixo de 44 px.

**Novas props do `DayCard`** (todas opcionais; sem elas o cartão fica como hoje):

```ts
onJustify?: (date: string) => void;
onCancelJustification?: (justification: DayJustification) => void;
onRemoveJustification?: (justification: DayJustification) => void;
/** memberId de quem está vendo — para "você" e para saber se pode cancelar */
viewerMemberId?: number;
```

### 22.4 Confirmações (cancelar e remover)

`ConfirmModal variant="danger"` (foco inicial em "Voltar", padrão do `danger`):

| Ação | Título | Descrição | Confirmar / carregando | Voltar | Toast de sucesso |
|---|---|---|---|---|---|
| Cancelar (colaborador) | "Cancelar o pedido?" | "O pedido de {{type}} para {{date}} deixa de ser analisado. Você pode fazer outro depois." | "Cancelar pedido" / "Cancelando…" | "Voltar" | "Pedido cancelado" |
| Remover (responsável) | "Remover justificativa?" | "{{type}} de {{name}} em {{date}} deixa de valer. O dia volta à situação calculada e as horas previstas voltam a contar." | "Remover justificativa" / "Removendo…" | "Voltar" | "Justificativa removida" |

`confirmIcon`: `Undo2` / `Trash2`. Erros: 409/404 → fecha, recarrega, `toast.warning` "Esta
justificativa já mudou" / "A lista foi atualizada."; rede → `toast.error` padrão de rede (o
`ConfirmModal` já trata `loading`).

### 22.5 Painel de Aprovações (`ApprovalsPage`)

`PendingPanelMember.justification: DayJustification | null` (só `pending`).

- O pedido entra como **primeiro `<li>`** da lista `<ol>` do cartão do colaborador naquele dia,
  com o mesmo container de item pendente das marcações (`bg-warning-soft`, `px-4 py-3`,
  `flex flex-col gap-1.5`, `border-t border-separator first:border-t-0`). Um membro só com pedido
  (sem marcações pendentes) também aparece.
- Linha 1: ícone do tipo `size-4 text-primary` + `<strong class="font-[650]">{{type}}</strong>` +
  `PunchBadge`-like "Pendente" (o mesmo selo `bg-surface` + `Hourglass` dos itens de marcação).
- Linha 2 (`text-caption text-muted`): "Dia inteiro · pedida em {{date}} às {{time}}".
- Observação (se houver): mesmo `<p class="rounded-sm bg-surface px-2.5 py-2 text-body-sm">` com
  `sr-only` "Observação:".
- Ações: o mesmo grid `mt-1 grid grid-cols-2 gap-2 lg:flex lg:justify-end` com
  `Button variant="reject" size="sm"` "Recusar" (`X`) e `Button variant="success" size="sm"`
  "Aprovar" (`Check`). `aria-label`: "Recusar {{type}} de {{name}} em {{date}}" / "Aprovar …".
- Pedido do próprio usuário que não pode se aprovar: no lugar dos botões, o mesmo
  `aprovacoes:ownPunch` em texto (reaproveitar a regra das marcações).
- **Contador**: o selo "N pendências" do cartão, o total do cabeçalho da página e o
  `PendingCounter` do menu somam 1 por pedido de justificativa. Filtro "Pendências" inclui o membro
  com pedido.
- **Aprovar**: chama `approve`, `toast.success` "Justificativa aprovada" / "{{type}} de {{name}} ·
  {{date}}", recarrega.
- **Recusar**: abre o `ConfirmModal variant="danger"` existente da recusa com `TextArea` "Motivo"
  opcional (até 500, contador), título "Recusar justificativa?", descrição "{{name}} · {{type}} ·
  {{date}}. O dia volta à situação calculada.", help "{{firstName}} verá o motivo no histórico.",
  confirmar "Recusar justificativa" / "Recusando…"; sucesso `toast.success` "Justificativa
  recusada". Generalizar o `RejectTarget` para `{ kind: "punch" | "justification", ... }` em vez de
  duplicar o modal.
- 409 ao decidir: `toast.warning` "Este pedido já foi decidido" / "Outra pessoa analisou antes. A
  lista foi atualizada." e recarrega (mesmo fluxo de `ALREADY_REVIEWED_STATUS`).

### 22.6 Textos pt-BR (chaves sugeridas em `frontend/src/i18n/pt-BR.json`)

Namespace novo `justificativa` (compartilhado entre Histórico, Pontos do colaborador e Aprovações):

```json
"justificativa": {
  "types": {
    "dayOff": "Dispensa",
    "holiday": "Feriado",
    "medical": "Justificativa médica"
  },
  "typeHints": {
    "dayOff": "Folga combinada com o responsável.",
    "holiday": "Feriado local ou ponto facultativo.",
    "medical": "Consulta, exame ou atestado."
  },
  "status": {
    "pending": "Aguardando aprovação",
    "approved": "Aprovada",
    "rejected": "Recusado"
  },
  "blockLabel": "Justificativa",
  "noteLabel": "Observação",
  "requestedByYou": "Pedida por você em {{date}} às {{time}}",
  "requestedBy": "Pedida por {{name}} em {{date}} às {{time}}",
  "registeredByYou": "Registrada por você em {{date}} às {{time}}",
  "registeredBy": "Registrada por {{name}} em {{date}} às {{time}}",
  "approvedBy": "Aprovada por {{name}} em {{date}} às {{time}}",
  "rejectedBy": "Recusado por {{name}} em {{date}} às {{time}}",
  "reviewNote": "Motivo: “{{note}}”",
  "pendingHintMember": "Aguardando a análise do responsável. Enquanto isso, as horas do dia não mudam.",
  "pendingHintManager": "Para aprovar ou recusar, use o painel de Aprovações.",
  "openApprovals": "Abrir Aprovações",
  "actions": {
    "justify": "Justificar",
    "justifyOn": "Justificar o dia {{date}}",
    "cancel": "Cancelar pedido",
    "cancelOn": "Cancelar o pedido de justificativa de {{date}}",
    "remove": "Remover justificativa",
    "removeOn": "Remover a justificativa de {{date}}"
  },
  "modal": {
    "title": "Justificar {{date}}",
    "descriptionRequest": "Escolha o motivo. O pedido vai para o responsável aprovar.",
    "descriptionDirectMember": "<strong>{{name}}</strong> · o dia fica justificado na hora, sem passar por aprovação.",
    "descriptionDirectSelf": "Escolha o motivo. Como você é o responsável, o dia fica justificado na hora.",
    "typeLegend": "Tipo",
    "typeRequired": "Escolha o tipo da justificativa.",
    "note": "Observação",
    "noteHelpRequest": "O responsável verá a observação ao analisar o pedido.",
    "noteHelpDirect": "{{name}} verá a observação no histórico.",
    "infoRequest": "O pedido fica <strong>aguardando aprovação</strong>. Depois de aprovado, as horas previstas do dia são zeradas; as marcações feitas continuam contando.",
    "infoDirect": "As horas previstas do dia são zeradas; as marcações feitas continuam contando.",
    "submitRequest": "Enviar pedido",
    "submittingRequest": "Enviando…",
    "submitDirect": "Justificar dia",
    "submittingDirect": "Salvando…",
    "errorNetwork": "Sem conexão. Seus dados continuam aqui; tente de novo quando a internet voltar.",
    "errorInvalid": "Não foi possível justificar este dia. Ele pode não ser um dia de trabalho ou estar fora do período do vínculo.",
    "errorForbidden": "Você não tem permissão para justificar este dia."
  },
  "toast": {
    "requested": "Pedido enviado",
    "requestedText": "{{type}} · {{date}} — aguardando aprovação.",
    "justified": "Dia justificado",
    "justifiedText": "{{type}} · {{date}}",
    "conflict": "Este dia já tem uma justificativa",
    "conflictText": "Outra pessoa registrou antes. A lista foi atualizada.",
    "changed": "Esta justificativa já mudou",
    "changedText": "A lista foi atualizada.",
    "cancelled": "Pedido cancelado",
    "removed": "Justificativa removida",
    "approved": "Justificativa aprovada",
    "approvedText": "{{type}} de {{name}} · {{date}}",
    "rejected": "Justificativa recusada",
    "decidedConflict": "Este pedido já foi decidido",
    "decidedConflictText": "Outra pessoa analisou antes. A lista foi atualizada."
  },
  "cancelConfirm": {
    "title": "Cancelar o pedido?",
    "description": "O pedido de {{type}} para {{date}} deixa de ser analisado. Você pode fazer outro depois.",
    "confirm": "Cancelar pedido",
    "cancelling": "Cancelando…",
    "keep": "Voltar"
  },
  "removeConfirm": {
    "title": "Remover justificativa?",
    "description": "{{type}} de {{name}} em {{date}} deixa de valer. O dia volta à situação calculada e as horas previstas voltam a contar.",
    "confirm": "Remover justificativa",
    "removing": "Removendo…",
    "keep": "Voltar"
  },
  "panel": {
    "wholeDay": "Dia inteiro · pedida em {{date}} às {{time}}",
    "pending": "Pendente",
    "approveLabel": "Aprovar {{type}} de {{name}} em {{date}}",
    "rejectLabel": "Recusar {{type}} de {{name}} em {{date}}",
    "approve": "Aprovar",
    "reject": "Recusar",
    "rejectTitle": "Recusar justificativa?",
    "rejectDescription": "{{name}} · {{type}} · {{date}}. O dia volta à situação calculada.",
    "rejectConfirm": "Recusar justificativa",
    "rejecting": "Recusando…"
  }
}
```

- Textos com `<strong>` usam `Trans` do react-i18next (já disponível com i18next) ou dividir em duas
  chaves — não usar `dangerouslySetInnerHTML`.
- "Recusado" (masculino, concorda com "pedido") e "Aprovada" (feminino, concorda com
  "justificativa") são os textos pedidos pela spec; manter.
- `{{date}}` em ações e títulos: `formatYmdShort` ("seg, 15 dez"); no título do modal
  `formatYmdLong` sem ano.
- Motivo e help da recusa reaproveitam `aprovacoes:rejectReason`, `rejectReasonPlaceholder` e
  `rejectReasonHelp`.

### 22.7 Inventário de implementação (para o `react-developer`)

1. **Novo** `utils/justification.ts` — `JUSTIFICATION_TYPES`, `JUSTIFICATION_ICON`
   (`DoorOpen`/`Flag`/`Stethoscope`), `isActiveJustification(j)` (`pending|approved`),
   `canJustifyDay(day, today)` (`isWorkDay && !isNoPunchDay && date <= today && !active`).
2. **Novo** `components/JustifyDayModal.tsx` (§22.2) + `LazyJustifyDayModal` em
   `components/lazyModals.ts` (fora do precache, como os outros modais lazy).
3. `components/DayCard.tsx` — `Tag` ganha tons `success` e `neutral`; etiquetas de tipo/situação
   antes das existentes (§22.3a); `JustificationBlock` interno no corpo (§22.3b); rodapé com
   "Justificar"/"Cancelar pedido"/"Remover justificativa" (§22.3c); props novas; `defaultExpanded`
   inclui pedido pendente; o rodapé aparece se houver qualquer ação.
4. `pages/HistoryPage.tsx` — passa `onJustify` (mesma janela/guarda do `onInclude`:
   `!companyBlocked`, online), `onCancelJustification`, `viewerMemberId`; abre o modal em `request`
   (ou `direct` se dono); `ConfirmModal` de cancelar (§22.4); recarrega o período e o aviso de
   pendências (`PunchContext`).
5. `pages/CollaboratorPunchesPage.tsx` — `onJustify` (modo `direct`, `memberName`),
   `onRemoveJustification`, `viewerMemberId`; `ConfirmModal` de remover (§22.4); link "Abrir
   Aprovações" no bloco pendente.
6. `pages/ApprovalsPage.tsx` — item do pedido como primeiro `<li>` (§22.5); `RejectTarget`
   generalizado; aprovar/recusar; soma nos contadores. `Contexts/ApprovalContext.tsx` — contador do
   menu soma pedidos.
7. `i18n/pt-BR.json` — namespace `justificativa` (§22.6).
8. **Testes** (Vitest + vitest-axe): modal nos dois modos (textos, erro sem tipo com foco no 1º
   rádio, contador 500, 400/403/rede no `Notice`, 409 chama `onConflict`), `DayCard` (etiquetas por
   status e ordem com "Sem marcação", botões por condição e desabilitados offline), painel (item do
   pedido, aprovar/recusar, contador) e axe sem violação em cada um.

---

## 23. Justificar dia em página própria (substitui o `JustifyDayModal`)

Pedido do usuário: "não use modal, abra uma rota para isso". Segue a regra da §20 ("formulários
como páginas", feature 009): **o corpo é o mesmo** do `JustifyDayModal` (§22.2) — campos, ordem,
textos, validações, mensagens de erro e toasts; muda só a **moldura**. Como o `FormPageLayout` da
§20.1 ainda não existe no código, a moldura é a que as páginas de formulário **já usam hoje**
(`PositionEditorPage`, `PunchDetailPage`): `PageHeader` com `backTo`/`backLabel` + corpo em card +
`FormActionBar aboveTabBar` (§21.5); origem por `location.state.from` validada com
`isInternalPath` (padrão do `PunchDetailPage`). Direção **Expediente**, sem token, cor, ícone ou
dependência nova.

Fora do escopo: `RemoveJustificationModal` (cancelar pedido / remover justificativa) e
`RejectJustificationModal` continuam modais — são confirmações simples, que a §20 (FR-014) mantém
em `ConfirmModal`.

### 23.1 Rotas (`frontend/src/routes/paths.ts`)

| Origem | `ROUTE_PATTERNS` | Construtor `paths` | Quem | Modo (§22.1) |
|---|---|---|---|---|
| Histórico (`HistoryPage`) | `justifyDay: "/history/days/:date/justify"` | `justifyDay(date)` → `/history/days/2026-12-17/justify` | o próprio colaborador | `request` (dono: `direct`) |
| Pontos do colaborador (`CollaboratorPunchesPage`) | `collaboratorJustifyDay: "/teams/:teamId/members/:memberId/days/:date/justify"` | `collaboratorJustifyDay(teamId, memberId, date)` (`teamId` aceita `QUERY_VALUES.noTeam`, como `collaboratorPunches`) | responsável/gerente que supervisiona | `direct`, com `memberName` |

- `:date` é `yyyy-MM-dd` (o mesmo valor de `DayRecord.date`), escapado por `seg()`.
- As duas rotas ficam **abaixo** da tela de origem (`isPathUnder`), então a SideNav/BottomNav
  continuam marcando "Histórico" / "Equipes" sem regra nova.
- Mesma guarda de papel da rota de origem (a do `collaboratorPunches` para a segunda). Uma página
  só, `pages/JustifyDayPage.tsx`, carregada por `lazyPage`, registrada nas duas rotas; o modo sai
  da rota (+ `isOwner` no histórico).
- Sem endereço antigo a redirecionar (`legacy.ts` não muda).

### 23.2 Como se chega e como se volta

- **Ida.** O botão "Justificar" do `DayCard` continua o mesmo (rótulo, `aria-label`
  `actions.justifyOn`, desabilitado offline, mesmas condições de §22.3c). A página de origem troca
  `openJustify(date)` por
  `navigate(paths.justifyDay(date), { state: { from: location.pathname + location.search } })`
  (ou `collaboratorJustifyDay(...)`). O `search` leva **período, filtro de situação, mês/intervalo**
  (`period`, `filter`, `month`, `start`, `end`…) sem que a página de justificativa precise conhecê-los.
- **Volta (enviar com sucesso, "Cancelar", link de volta, 409).** Com `state.from` válido e
  entrada anterior no histórico (`location.key !== "default"`): `navigate(-1)` — a origem volta com
  os mesmos filtros e a mesma rolagem, e o botão "voltar" do navegador não reabre o formulário. Sem
  `state.from` (link direto, recarga): `navigate(origemNatural, { replace: true })`, onde
  `origemNatural` = `paths.history()` ou `paths.collaboratorPunches(teamId, memberId)`.
- O link de volta do `PageHeader` é `<a href={from ?? origemNatural}>` (abre em nova aba) com
  `onClick` que faz o mesmo que "Cancelar".
- **Dados na volta.** Antes de voltar, a página chama os mesmos refrescos de hoje
  (`refreshAfterJustification`): histórico → período + `loadPendingDays` (`PunchContext`);
  colaborador → período, `loadCollaborators` e `refreshCount` (`ApprovalContext`). Se esses
  recarregamentos forem estado local da origem, ela os refaz ao remontar (já acontece com a troca
  de rota) — não passar dados por `state`.

### 23.3 Layout

```
< 1024 (AppShell: TopBar + BottomNav continuam)      ≥ 1024 (SideNav à esquerda)
┌──────────────────────────────┐                     ┌──────────┬──────────────────────────────┐
│ ‹ Histórico                  │ ← link 44 px        │ SideNav  │ ‹ Bia Souza                  │
│ Justificar quarta, 17 de     │ ← h1 title-lg       │ Equipes● │ Justificar quarta, 17 de     │
│ dezembro                     │   (quebra livre)    │          │ dezembro                     │
│ Escolha o motivo. O pedido…  │ ← subtitle          │          │ Bia Souza · o dia fica…      │
│ ┌──────────────────────────┐ │                     │          │ ┌──────── card 560 px ─────┐ │
│ │ [Notice danger] (erro)   │ │                     │          │ │ Tipo                     │ │
│ │ Tipo                     │ │                     │          │ │ ( ) Dispensa      64 px  │ │
│ │ ( ) Dispensa        64 px │ │                     │          │ │ ( ) Feriado              │ │
│ │ ( ) Feriado              │ │                     │          │ │ ( ) Justificativa médica │ │
│ │ ( ) Justif. médica       │ │                     │          │ │ Observação (opcional)    │ │
│ │ Observação (opcional)    │ │                     │          │ │ [textarea 3 l.]   0/500  │ │
│ │ [textarea 3 linhas] 0/500│ │                     │          │ │ [Notice info] efeito     │ │
│ │ [Notice info] efeito     │ │                     │          │ └──────────────────────────┘ │
│ └──────────────────────────┘ │                     │          │        [Cancelar] [Justificar dia] │
├──────────────────────────────┤ ← FormActionBar     │          │   (em linha, à direita do card)    │
│ [Cancelar] [ Enviar pedido ] │   sticky, 48 px     └──────────┴──────────────────────────────┘
├──────────────────────────────┤
│ BottomNav                    │
└──────────────────────────────┘
```

- **Cabeçalho** (`PageHeader`): `backTo` = origem; `backLabel` = "Histórico" (`historico:title`) ou
  o **nome do colaborador** (origem do gestor). `title` = `justificativa:modal.title` com
  `formatYmdLong` em minúscula inicial (igual ao modal: "Justificar quarta, 17 de dezembro").
  `subtitle` = a descrição do modal (`descriptionRequest` / `descriptionDirectMember` com `<strong>`
  / `descriptionDirectSelf`). `documentTitle` = `justificativa:modal.title` com `formatYmdShort`
  → aba "Justificar 17/12 · Pontua".
- **Corpo**: coluna `max-w-form` (560 px) alinhada à esquerda, como o `PageHeader`; o `<form id="justify-day-form" noValidate>`
  dentro de um card (`surface`, borda `separator`, `rounded-lg`, padding 16 / 24 ≥ 1024), blocos
  com 16 px entre si. Conteúdo **idêntico** ao §22.2: `Notice` de erro no topo, `fieldset` "Tipo"
  com os 3 rádios grandes (`min-h-16`, ícone em círculo, nome + dica), `TextArea` "Observação"
  opcional (3 linhas, contador /500, placeholder e ajuda por modo), `Notice info` do efeito. No
  celular a `TextArea` ganha `enterKeyHint="done"` (a barra some com o teclado aberto, §21.5).
- **Barra de ações**: `FormActionBar aboveTabBar` (a BottomNav continua, como no
  `PositionEditorPage`; quando o `FormPageLayout` com `hideBottomNav` da §20.2 existir, esta página
  migra junto). Ordem no DOM: `secondary` "Cancelar" (`comum:cancel`) e depois a primária
  `type="submit" form="justify-day-form"` — "Enviar pedido" (`request`) ou "Justificar dia"
  (`direct`). `< 1024`: lado a lado, 48 px, primária em cima se quebrar. `≥ 1024`: em linha à direita,
  logo abaixo do card (mesma largura de 560 px).

### 23.4 Estados

O cabeçalho (link de volta + `h1`) aparece em todos os estados.

| Estado | Quando | Corpo | Barra |
|---|---|---|---|
| **Carregando** | só na rota do gestor, enquanto busca o colaborador (nome, `joinedAt`, permissão de análise) pela mesma fonte do `CollaboratorPunchesPage`; `h1` já com a data | `LoadingState` (§10.1) com a forma do formulário (3 linhas de 64 px + textarea) após 300 ms; `aria-busy` | "Cancelar" ativo; primária `aria-disabled` |
| **Data inválida** | `:date` não passa em `isValidYmd` | `EmptyState` (§10.2), ícone `CalendarX2` 40 em círculo `primary-soft`, título `justificativa:page.invalidDay` + botão `secondary` "Voltar para {origem}" | sem barra |
| **Colaborador não encontrado** | `memberId` inexistente/de outra empresa | `EmptyState` com o **mesmo texto** que o `CollaboratorPunchesPage` usa hoje para o caso + "Voltar para Equipes" | sem barra |
| **Ação indisponível** | regra conhecida no cliente: empresa bloqueada → `BlockedReason` (o mesmo da origem); histórico fora da janela (`!isInManualWindow`) ou futuro → `Notice warning` `page.outOfWindow`; gestor sem permissão de análise (`!canReview`, ex.: o próprio dia do gerente) → `Notice warning` com `modal.errorForbidden`; dia antes da entrada (`date < joinedYmd`) → `Notice warning` `page.beforeJoined` | Notice no lugar do formulário (o formulário **não** aparece) | só `secondary` "Voltar para {origem}" |
| **Pronto** | — | formulário vazio (nenhum rádio marcado) | "Cancelar" · primária |
| **Sem conexão** (formulário na tela) | `useConnectivity().isOnline === false` | campos editáveis; nada se perde | primária `aria-disabled` + `note` `comum:availableOnline` ("Disponível com conexão") ligado por `aria-describedby`; ao reconectar, volta sozinha. Se o envio começar e cair a rede: `Notice danger` `CloudOff` `modal.errorNetwork` (igual ao modal) |
| **Sem conexão sem dados** | rota do gestor aberta offline sem cache | `ErrorState` (§10.3) "Não foi possível carregar" + "Tentar de novo" | sem barra |
| **Enviando** | após `submit` válido | rádios e `TextArea` `readOnly`/`disabled`, `aria-busy` no `form` | primária em gerúndio ("Enviando…" / "Salvando…") com `LoaderCircle`; "Cancelar" e o link de volta `aria-disabled` |
| **Erro de validação** | sem tipo | `p` de erro sob a legenda, bordas `danger`, foco no 1º rádio (igual ao modal) | normal |
| **Erro do servidor** | 400 (campo → erro no campo e foco nele; sem campo → `Notice` `mensagem` ou `modal.errorInvalid`), 403 (`modal.errorForbidden`), rede/5xx (`modal.errorNetwork`) | `Notice danger role="alert"` no topo do card, recebe o foco | primária volta ao normal |
| **409 (já justificado)** | outra pessoa registrou antes | — | `notifyWarning(toast.conflict, toast.conflictText)`, refresca e volta à origem (§23.2) |
| **Sucesso** | 201 | — | toast **igual ao de hoje**, disparado antes de voltar: `pending` → "Pedido enviado" / "{tipo} · {dd/MM} — aguardando aprovação."; `approved` → "Dia justificado" / "{tipo} · {dd/MM}". Refresca e volta à origem |

Sem confirmação de "descartar alterações" (o modal também não tinha). Recarregar mostra o
formulário vazio.

### 23.5 Foco, título e acessibilidade

- **Foco inicial**: o `h1` (`tabIndex=-1`, o `PageHeader` já faz a cada troca de rota — padrão da
  §20.1). Muda em relação ao modal, que focava o 1º rádio: o leitor de tela ouve primeiro **qual
  dia** está sendo justificado; o 1º `Tab` (depois do link de volta) chega aos rádios.
- **`document.title`**: "Justificar 17/12 · Pontua" (§23.3).
- Ao voltar à origem, o foco vai ao `h1` da origem (padrão de rota). O toast (`sonner`, região
  viva) anuncia o resultado.
- Rádios nativos dentro de `fieldset/legend`; alvos ≥ 44 px (rádio 64 px, link de volta 44 px,
  botões 48 px); `scroll-padding-bottom` da §21.0 mantém o campo focado acima da barra; contraste
  e foco visível sem mudança.

### 23.6 Textos pt-BR (`frontend/src/i18n/justificativa.pt-BR.json`)

Todas as chaves de `modal.*`, `types.*`, `typeHints.*` e `toast.*` continuam **com o mesmo nome e o
mesmo texto** (o prefixo `modal` fica, para não mexer em testes e traduções; renomear é opcional e
não muda texto). Novas:

```json
"page": {
  "invalidDay": "Não encontramos este dia.",
  "outOfWindow": "Este dia está fora do período em que dá para justificar.",
  "beforeJoined": "{{name}} ainda não fazia parte da empresa neste dia."
}
```

Reaproveitadas de outros namespaces: `comum:cancel` ("Cancelar"), `comum:availableOnline`
("Disponível com conexão"), `historico:title` ("Histórico", rótulo do link de volta), `equipes:title`
(fallback "Equipes").

### 23.7 Inventário de implementação (para o `react-developer`)

1. `routes/paths.ts` — `ROUTE_PATTERNS.justifyDay` e `.collaboratorJustifyDay` + construtores
   `paths.justifyDay(date)` e `paths.collaboratorJustifyDay(teamId, memberId, date)`.
2. `routes.tsx` — as duas rotas com `page(JustifyDayPage)`, sob as mesmas guardas das origens.
3. **Novo** `pages/JustifyDayPage.tsx` — corpo extraído do `JustifyDayModal` (de preferência num
   `components/JustifyDayForm.tsx` sem moldura) + `PageHeader` + card + `FormActionBar aboveTabBar`;
   estados da §23.4; leitura de `state.from` com `isInternalPath`.
4. `pages/HistoryPage.tsx` e `pages/CollaboratorPunchesPage.tsx` — remover `justifyDate`,
   `justifyOpen`, `justifyKey` e o `<LazyJustifyDayModal>`; `onJustify` passa a navegar (§23.2).
5. `components/lazyModals.ts` — remover `LazyJustifyDayModal`; apagar `components/JustifyDayModal.tsx`
   depois da extração.
6. `i18n/justificativa.pt-BR.json` — bloco `page` (§23.6).
7. **Testes** (Vitest + vitest-axe): página nos dois modos (textos, `h1` com a data e foco nele,
   `document.title`), data inválida, fora da janela, antes da entrada, sem permissão, offline com
   "Disponível com conexão", erro sem tipo, 400/403/rede, 409 (toast + volta), sucesso (toast +
   volta preservando `?period&filter`), e os testes das duas origens trocando "abre o modal" por
   "navega para a rota". Axe sem violação.

## 24. Feriados e regiões — feature 014

Mockup: [`screens/holidays-014.html`](screens/holidays-014.html) (360 e 1280 px). Contrato:
`specs/014-feriados-empresa/contracts/api.md`. **Nenhum token novo, nenhuma cor nova.** Ícones
lucide novos: `MapPin` (região) e `CalendarPlus` (importar nacionais). Reusa
`Flag` (já usado pelo tipo "Feriado" da justificativa, §22) como ícone do feriado.

Regras gerais (valem para todas as telas desta seção):

- Gestão é **só do responsável** (`isOwner`). Rotas novas ficam sob `RequireRole owner` (como
  `/company/positions`); gerente/colaborador que abrir o endereço cai no mesmo "sem permissão" das
  demais telas do dono. O feriado aparece para **todos** no `DayCard` (§24.8).
- **Fora do precache** (`vite.config.ts`, `globIgnores`/regex como na §23): `HolidaysPage`,
  `HolidayFormPage`, `RegionsPage`, `RegionFormPage`, o service/context/hook de feriados e regiões e
  `i18n/feriados.pt-BR.json`. Chunk ausente sem rede → `FeriadosUnavailable` (cópia de
  `JustifyDayUnavailable`: `PageHeader` com o título da rota + `ErrorState` `erros:rede` + "Tentar
  de novo" recarrega). O que a casca precisa (etiqueta do `DayCard`, região no `TeamCard`, atalhos
  do hub) fica em `pt-BR.json`.
- Sem cache offline de leitura: essas telas só leem com conexão. Com a tela **já carregada** e a
  rede caindo, a lista continua visível e toda ação fica `aria-disabled` (focável) com a legenda
  `comum:availableOnline` ("Disponível com conexão") — mesmo padrão dos cargos.
- Alvos ≥ 44 px; nada depende de hover; textos de estado sempre visíveis (cor nunca sozinha).

### 24.1 Rotas (`routes/paths.ts`)

| Padrão | Construtor | Tela |
|---|---|---|
| `/company/holidays` | `paths.holidays(year?)` → `?year=2027` só quando ≠ ano corrente | `HolidaysPage` |
| `/company/holidays/new` | `paths.holidayNew({ year?, date?, regionId?, teamId? })` | `HolidayFormPage` (criar) |
| `/company/holidays/:holidayId/edit` | `paths.holidayEdit(id)` | `HolidayFormPage` (renomear) |
| `/company/regions` | `paths.regions()` | `RegionsPage` |
| `/company/regions/new` | `paths.regionNew({ returnTo? })` (`returnTo=holiday`) | `RegionFormPage` (criar) |
| `/company/regions/:regionId/edit` | `paths.regionEdit(id)` | `RegionFormPage` (renomear) |

`?year` inválido (não inteiro, fora de 2000–2100) → ano corrente, sem erro. "Ano corrente" é o ano
de hoje no **fuso da empresa** (`activeCompany.timeZone`).

### 24.2 Hub Empresa (`CompanyPage` — mockup 1)

Dois itens novos em `SHORTCUTS`, **logo depois de `teams`**, `role: "owner"`:

| key | to | ícone | título | texto |
|---|---|---|---|---|
| `holidays` | `paths.holidays()` | `Flag` | Feriados | Nacionais, regionais e por equipe |
| `regions` | `paths.regions()` | `MapPin` | Regiões | Cidades ou filiais das equipes |

Mesmo item visual dos atalhos atuais (quadrado `primary-soft` 40 px, título, texto, chevron).

### 24.3 `HolidaysPage` — lista do ano (mockups 2–9)

Estrutura de cima para baixo:

1. `PageHeader` title "Feriados", `backTo={paths.company()}` backLabel "Empresa", `actions` =
   `Button variant="primary" size="sm"` com `Plus` "Novo feriado" → `paths.holidayNew({ year })`.
   < 1024 px o botão fica no `actions` também (cabe; o título é curto).
2. **Seletor de ano** — mesma barra do `PeriodFilter` (§4.1), versão só ano (componente novo
   `components/YearStepper.tsx`, barra de 48 px com borda `separator` e fundo `surface`): `IconButton ChevronLeft` 44 px `aria-label="Ano anterior, {ano-1}"` · rótulo central
   `text-title-sm tnum` "2026" com `aria-live="polite"` · `ChevronRight` `aria-label="Próximo ano,
   {ano+1}"`. Sem limite de navegação além de 2000–2100 (botão `disabled` na borda). Troca de ano
   atualiza `?year` com `replace` e recarrega.
3. **Importar nacionais** (só quando a lista do ano tem ≥ 1 item; vazio usa o `EmptyState`):
   `Button variant="secondary" fullWidth` (≥ 1024: largura do conteúdo, alinhado à esquerda) com
   `CalendarPlus` "Adicionar feriados nacionais de {ano}". Durante o pedido: `loading` com
   "Adicionando…", `aria-disabled`. Resultado (sonner, `utils/notify`):
   - `added > 0` → `notifySuccess("{n} feriados adicionados" | "1 feriado adicionado",
     skipped > 0 ? "{skipped} já estavam na lista." : undefined)`;
   - `added = 0` → `notifyInfo("Nenhum feriado novo", "Os feriados nacionais de {ano} já estão na lista.")`;
   - erro → `notifyError(toErrorMessage(err))`. Sucesso recarrega a lista do ano.
4. **Lista** — card único `rounded-card border border-separator bg-surface shadow-sm` com `<ul
   aria-label="Feriados de {ano}">` e `divide-y divide-separator`. Ordem por `date` asc (empate:
   empresa, região, equipe, depois nome). Cada `<li>` (min-h 64 px, `px-4 py-3`, `flex gap-3`):
   - **Bloco da data** à esquerda, coluna de 56 px: "20 nov" `text-body font-bold tnum
     whitespace-nowrap` (= `formatYmdRange(date, date)`) sobre "sex" `text-caption text-muted` (dia
     da semana curto, sem ponto — a parte antes da vírgula de `formatYmdShort`).
   - **Texto** (`grow min-w-0`): nome `font-semibold` (quebra linha, sem truncar); linha de apoio
     `text-caption text-muted` com o **ícone da abrangência** 14 px + texto: `Building2` "Empresa
     inteira" · `MapPin` "Região {nome}" · `Users` "Equipe {nome}". Se `national`, depois de
     " · " o texto "Nacional" (mesma cor muted — marca discreta, sem badge colorido).
   - **Estado temporal**: data < hoje → bloco da data em `text-muted font-semibold` (não usa cor
     sozinha: a data já está escrita). O **próximo** feriado (primeiro com `date ≥ hoje`, só no ano corrente) ganha
     `Badge` `primary-soft` "Próximo" ao lado do nome.
   - **Ações**: `IconButton` 44 px `Ellipsis`, `aria-label="Ações de {nome}, {data curta}"` (`formatYmdShort`; o mockup mostra a data por extenso, vale o texto daqui)
     (sem rede: sufixo " (disponível com conexão)" e `aria-disabled`). Abre a folha de ações
     (`Modal` no padrão das ações da equipe em `TeamsPage`): título = nome do feriado, descrição =
     data longa + abrangência; itens "Renomear" (`Pencil`, com `ChevronRight`) → `paths.holidayEdit(id)` e "Remover"
     (`Trash2`, danger) → `ConfirmModal`.
   - Abaixo do card: `text-caption text-muted` "{n} feriados em {ano} · os removidos voltam se
     você adicionar os nacionais de novo." (`feriados:count` + `countHint`).
5. **Remover** — `ConfirmModal variant="danger"` title "Remover feriado?" description "**{nome}**
   ({data curta}) deixa de ser feriado para {alvo}. Se a data já passou, as horas desse dia são
   recalculadas." — {alvo} = `feriados:scopeTarget.*` ("a empresa inteira" / "a região X" / "a
   equipe Y"). confirm "Remover feriado" / loading "Removendo…" / cancel "Voltar".
   Sucesso: fecha, `notifySuccess("Feriado removido")`, recarrega. 404 → toast info "Esse feriado
   já tinha sido removido." + recarrega.

Estados:

| Estado | Quando | O que aparece |
|---|---|---|
| Carregando | 1ª carga do ano | `PageHeader` + seletor visíveis; `LoadingState lines={5} label="Carregando feriados"` após 300 ms, `aria-busy` |
| Erro | falha da carga | `ErrorState` + "Tentar de novo" (seletor continua ativo) |
| Vazio | ano sem feriados | `EmptyState` ícone `Flag`, título "Nenhum feriado em {ano}", descrição "Adicione os feriados nacionais de uma vez e depois cadastre os da sua cidade ou de cada equipe.", `action` = coluna (máx. 340 px) com `Button primary fullWidth` `CalendarPlus` "Adicionar feriados nacionais de {ano}" + `Button secondary fullWidth` `Plus` "Novo feriado"; `actionClassName="self-stretch lg:self-center"` |
| Sem rede | lista já carregada | lista visível; "Novo feriado", importar e "…" `aria-disabled` + legenda "Disponível com conexão" sob o botão de importar; toque mostra `notifyOffline` |
| Sem rede | sem lista | `ErrorState message={t("erros:rede")}` |

### 24.4 `HolidayFormPage` — criar e renomear (mockups 10–13)

Moldura igual à `JustifyDayPage` (§23): `PageHeader` (`backTo={paths.holidays(year)}`, backLabel
"Feriados") + card `rounded-card ... p-4 lg:p-6` com `<form noValidate>` + `FormActionBar
aboveTabBar` ("Cancelar" `tertiary` volta; primária "Cadastrar feriado" / "Salvar nome"). Largura
máx. `--pt-form-max`.

**Criar** (título "Novo feriado"):

1. **Data** — `TextField type="date"` obrigatório; valor inicial `?date` (ou o rascunho) ou vazio;
   sem `min`/`max`. Sem texto de ajuda.
2. **Nome** — `TextField` `maxLength={80}`, contador "n/80" alinhado à direita (`tnum`), obrigatório,
   `trim`.
3. **Vale para** — `fieldset` com `legend` "Vale para" + `SegmentedControl` (3 opções):
   `company` "Empresa" · `region` "Região" · `team` "Equipe". Padrão `company` (ou o que vier em
   `?regionId`/`?teamId`). Abaixo, ajuda dinâmica `text-caption text-muted`:
   - Empresa: "Vale para todos os colaboradores da empresa."
   - Região: `Select` "Região" (opções = regiões em ordem alfabética, primeira opção vazia
     "Escolha a região") + ajuda "Vale para quem estiver, na data, numa equipe desta região." Se a
     região escolhida tem `teamCount = 0` → `Notice variant="warning"` (`TriangleAlert`) "Nenhuma
     equipe está na região **{região}**. O feriado só vale depois que você definir a região de uma
     equipe." + link "Ir para Equipes" (`paths.teams()`).
   - Equipe: `Select` "Equipe" (equipes ativas em ordem alfabética, com o nome da região entre
     parênteses quando houver) + ajuda "Vale só para quem estiver nesta equipe na data."
   - **Sem regiões cadastradas** (opção Região escolhida, lista vazia): no lugar do `Select`,
     `Notice variant="info"` (ícone `MapPin`) "**Nenhuma região cadastrada.** Regiões agrupam as
     equipes de uma mesma cidade ou filial." + link-botão `secondary sm` `Plus` "Cadastrar região" →
     `paths.regionNew({ returnTo: "holiday" })`, guardando data, nome e "Região" em
     `sessionStorage` `pontua:holidayDraft` (lido e apagado na volta; a região criada já vem
     escolhida via `?regionId`). Primária fica `aria-disabled` com a nota do `FormActionBar`
     "Cadastre uma região ou escolha outra abrangência."
   - Sem equipes (opção Equipe, lista vazia): `Notice info` "Nenhuma equipe cadastrada." + link
     "Ir para Equipes".
4. Ao trocar de abrangência, o `Select` da outra some e seu valor é descartado.

Validação no envio (foco no primeiro inválido, erros sob o campo com `CircleAlert`):
data vazia "Informe a data."; nome vazio "Informe o nome do feriado."; região/equipe vazia
"Escolha a região." / "Escolha a equipe.".

Respostas da API:

| Resposta | Comportamento |
|---|---|
| 201 | `notifySuccess("Feriado cadastrado", "{nome} · {data curta}")`; volta para `paths.holidays(ano da data)` |
| 400 | mensagens por campo quando a API indicar o campo; senão `Notice danger role="alert"` no topo do card com a mensagem |
| 409 | erro **no campo Data**: "Já existe um feriado em {dd/mm/aaaa} para {alvo}." ({alvo} como em "Remover") + foco na data |
| 403 / rede | `Notice danger role="alert"` no topo do card ("Sem conexão. Seus dados continuam aqui; tente de novo."); dados preservados |

**Renomear** (título "Renomear feriado"; a API só renomeia): no topo do card um resumo só leitura
(`dl` em 2 linhas sobre `surface-2`: "Data" → `formatYmdLong` em minúscula + " de {ano}" ("quinta-feira, 19 de março de 2026"); "Vale para" → `feriados:scope.*`), depois só o campo
**Nome**. Ajuda abaixo do resumo: "Para mudar a data ou a abrangência, remova este feriado e
cadastre outro." Sucesso: `notifySuccess("Feriado renomeado")` e volta. 404 → `EmptyState`
"Feriado não encontrado" + "Voltar para Feriados". Carregando: `LoadingState lines={3}`.

### 24.5 `RegionsPage` e `RegionFormPage` (mockups 14–17)

**Decisão: criar/renomear em página própria**, não inline. Motivos: (1) é a regra da §20 ("formulários
como páginas", feature 009) e o padrão de cargos; (2) o fluxo "Cadastrar região" a partir do
formulário de feriado precisa de uma rota para ir e voltar com o rascunho; (3) edição inline numa
lista de toque cria alvos pequenos, perde o foco e complica erro 409 com leitor de tela.

`RegionsPage`:

- `PageHeader` "Regiões", subtítulo "Agrupe as equipes de uma cidade ou filial para os feriados
  regionais", `backTo` Empresa,
  `actions` = `Button primary sm` `Plus` "Nova região".
- Lista no mesmo card dos feriados; item: ícone `MapPin` em quadrado `primary-soft` 40 px, nome
  `font-semibold`, apoio `text-caption text-muted` "{n} equipes · {n} feriados" (plurais; zero =
  "Nenhuma equipe" / "nenhum feriado"), `IconButton Ellipsis` `aria-label="Ações da região {nome}"`.
- Folha de ações: "Renomear" → `paths.regionEdit(id)`; "Excluir" (danger).
  - **Em uso** (`teamCount > 0 || holidayCount > 0`): "Excluir" `aria-disabled` com o motivo
    **visível** logo abaixo do rótulo (mesmo `.why` das ações da equipe): "Em uso por {n} equipes e
    {n} feriados. Tire a região das equipes e remova os feriados dela antes de excluir."
    (omitindo a parte zerada).
  - Sem uso: `ConfirmModal danger` "Excluir região?" / "{nome} sai da lista de regiões." /
    "Excluir região". 409 (corrida) → `notifyWarning` com a mensagem da API + recarrega.
- Dica no fim (`text-caption text-muted`): "A região de cada equipe é definida em Equipes › equipe ›
  Editar equipe." com "Equipes" como link (`paths.teams()`).
- Vazio: `EmptyState` `MapPin` "Nenhuma região cadastrada", descrição "Regiões servem para feriados que valem
  só numa cidade ou filial. Depois de criar, defina a região de cada equipe.", ação `secondary` `Plus`
  "Nova região". Carregando/erro/sem rede: como §24.3.

`RegionFormPage` (título "Nova região" / "Renomear região"): um campo **"Nome da região"** (80,
contador, obrigatório; placeholder "Ex.: Curitiba, Filial Recife") e a ajuda "Depois, defina a
região das equipes em Equipes › Editar equipe." (só no criar). Primária "Criar região" / "Salvar nome"; com
`returnTo=holiday` a primária diz "Criar e voltar ao feriado" e o `backTo`/backLabel é "Novo feriado" (`paths.holidayNew()`). 409 → erro no campo "Já existe uma região com este nome." Sucesso: `notifySuccess("Região
criada" | "Região renomeada")` e volta (com `returnTo=holiday` → `paths.holidayNew({ regionId })`).

### 24.6 Região na equipe (mockups 18–19)

- **`TeamFormModal`, modo `rename`** passa a ser "Editar equipe" (título `equipes:form.editTitle`,
  descrição "O nome aparece para os colaboradores e gerentes. A região define os feriados regionais
  da equipe."), com um `Select` **"Região (opcional)"** abaixo do nome: primeira opção "Sem região"
  (`null`), depois as regiões em ordem alfabética; ajuda "Os feriados desta região passam a valer
  para os colaboradores da equipe." + link "Gerenciar regiões" (`paths.regions()`, fecha o modal).
  Regiões carregam ao abrir: carregando → select `disabled` com a opção "Carregando regiões…";
  erro → no lugar do select, `text-caption text-danger` "Não foi possível carregar as regiões." +
  `Button tertiary sm` "Tentar de novo" (salvar continua possível, sem mandar `regionId`); lista
  vazia → no lugar do select, `text-caption text-muted` "Nenhuma região cadastrada." + link
  "Cadastrar região" (`paths.regionNew()`). `onSubmit(name, regionId)`; o `PUT teams/{id}` envia
  `regionId` só se mudou (`null` tira). Primária "Salvar". O item "Renomear" das folhas de ações
  (`TeamsPage` e `TeamDetailPage`) vira **"Editar equipe"** (`Pencil`). Modo `create` não muda.
  Toast de sucesso: "Equipe atualizada".
- **`TeamsPage`** (lista do responsável, `<li>` atual): com `team.region`, a linha de apoio
  `text-body-sm text-muted` começa com `MapPin` 14 px + "{região}" + " · " antes de
  "{n} colaboradores · {gerentes}". Sem região, nada muda.
- **`TeamDetailPage`**: `PageHeader subtitle` vira `ReactNode`: o texto atual + " · " +
  `MapPin` 14 px inline + "Região {nome}" quando houver.
- `TeamCard`/`TeamsView` (visão de hoje) e painel: **sem região** (o `TeamOverview` não a traz).
- Nenhum outro lugar mostra região (painel, colaborador) — evita ruído.

### 24.7 Textos pt-BR (chaves sugeridas)

`i18n/pt-BR.json` (casca, precache):

```json
"empresa": { "hub": { "shortcuts": {
  "holidays": { "title": "Feriados", "text": "Nacionais, regionais e por equipe" },
  "regions": { "title": "Regiões", "text": "Cidades ou filiais das equipes" } } } },
"historico": { "day": { "holiday": "Feriado · {{name}}", "holidayAria": "Feriado: {{name}}" } },
"equipes": { "regionName": "Região {{name}}", "actions": { "edit": "Editar equipe" } }
```

`i18n/gestao.pt-BR.json` (já fora do precache com o `TeamFormModal`), dentro de `equipes`:

```json
"form": {
  "editTitle": "Editar equipe",
  "editDescription": "O nome aparece para os colaboradores e gerentes. A região define os feriados regionais da equipe.",
  "region": "Região", "regionOptional": "(opcional)", "noRegion": "Sem região",
  "regionsLoading": "Carregando regiões…",
  "regionHelp": "Os feriados desta região passam a valer para os colaboradores da equipe.",
  "manageRegions": "Gerenciar regiões",
  "regionsError": "Não foi possível carregar as regiões.", "retry": "Tentar de novo",
  "noRegions": "Nenhuma região cadastrada.", "createRegion": "Cadastrar região",
  "saveEdit": "Salvar"
},
"updated": "Equipe atualizada"
```

`i18n/feriados.pt-BR.json` (namespace `feriados`, fora do precache, registrado por
`i18n/feriados.ts` no molde de `justificativa.ts`):

```json
{
  "title": "Feriados",
  "subtitle": "Dias sem trabalho para toda a empresa, uma região ou uma equipe",
  "back": "Empresa",
  "new": "Novo feriado",
  "year": { "label": "Ano", "prev": "Ano anterior, {{year}}", "next": "Próximo ano, {{year}}", "list": "Feriados de {{year}}" },
  "import": {
    "button": "Adicionar feriados nacionais de {{year}}", "loading": "Adicionando…",
    "added_one": "1 feriado adicionado", "added_other": "{{count}} feriados adicionados",
    "skipped_one": "1 já estava na lista.", "skipped_other": "{{count}} já estavam na lista.",
    "none": "Nenhum feriado novo", "noneText": "Os feriados nacionais de {{year}} já estão na lista."
  },
  "scope": { "company": "Empresa inteira", "region": "Região {{name}}", "team": "Equipe {{name}}" },
  "scopeTarget": { "company": "a empresa inteira", "region": "a região {{name}}", "team": "a equipe {{name}}" },
  "national": "Nacional",
  "next": "Próximo",
  "count_one": "1 feriado em {{year}}", "count_other": "{{count}} feriados em {{year}}",
  "countHint": "os removidos voltam se você adicionar os nacionais de novo.",
  "actions": {
    "label": "Ações de {{name}}, {{date}}", "offline": "{{label}} (disponível com conexão)",
    "rename": "Renomear", "remove": "Remover"
  },
  "remove": {
    "title": "Remover feriado?",
    "text": "<strong>{{name}}</strong> ({{date}}) deixa de ser feriado para {{target}}. Se a data já passou, as horas desse dia são recalculadas.",
    "confirm": "Remover feriado", "loading": "Removendo…", "cancel": "Voltar",
    "done": "Feriado removido", "gone": "Esse feriado já tinha sido removido."
  },
  "loading": "Carregando feriados",
  "loadError": "Não foi possível carregar os feriados",
  "empty": {
    "title": "Nenhum feriado em {{year}}",
    "text": "Adicione os feriados nacionais de uma vez e depois cadastre os da sua cidade ou de cada equipe."
  },
  "unavailable": "Feriados e regiões só abrem com conexão.",
  "form": {
    "createTitle": "Novo feriado", "renameTitle": "Renomear feriado",
    "date": "Data", "name": "Nome", "namePlaceholder": "Ex.: Aniversário da cidade",
    "scope": "Vale para",
    "scopeOptions": { "company": "Empresa", "region": "Região", "team": "Equipe" },
    "scopeHelp": {
      "company": "Vale para todos os colaboradores da empresa.",
      "region": "Vale para quem estiver, na data, numa equipe desta região.",
      "team": "Vale só para quem estiver nesta equipe na data."
    },
    "region": "Região", "regionPlaceholder": "Escolha a região",
    "team": "Equipe", "teamPlaceholder": "Escolha a equipe", "teamWithRegion": "{{team}} ({{region}})",
    "regionNoTeams": "Nenhuma equipe está na região <strong>{{name}}</strong>. O feriado só vale depois que você definir a região de uma equipe.",
    "goTeams": "Ir para Equipes",
    "noRegions": "<strong>Nenhuma região cadastrada.</strong> Regiões agrupam as equipes de uma mesma cidade ou filial.",
    "createRegion": "Cadastrar região",
    "pickRegionNote": "Cadastre uma região ou escolha outra abrangência.",
    "noTeams": "Nenhuma equipe cadastrada.",
    "summaryDate": "Data", "summaryScope": "Vale para",
    "renameHint": "Para mudar a data ou a abrangência, remova este feriado e cadastre outro.",
    "submitCreate": "Cadastrar feriado", "submitRename": "Salvar nome", "saving": "Salvando…", "cancel": "Cancelar",
    "errors": {
      "date": "Informe a data.", "name": "Informe o nome do feriado.",
      "region": "Escolha a região.", "team": "Escolha a equipe.",
      "duplicate": "Já existe um feriado em {{date}} para {{target}}.",
      "network": "Sem conexão. Seus dados continuam aqui; tente de novo quando a internet voltar.",
      "forbidden": "Só o responsável pela empresa pode gerenciar feriados."
    },
    "created": "Feriado cadastrado", "createdText": "{{name}} · {{date}}", "renamed": "Feriado renomeado",
    "notFound": "Feriado não encontrado", "backToList": "Voltar para Feriados"
  },
  "regions": {
    "title": "Regiões",
    "subtitle": "Agrupe as equipes de uma cidade ou filial para os feriados regionais",
    "new": "Nova região", "list": "Regiões", "loading": "Carregando regiões",
    "loadError": "Não foi possível carregar as regiões",
    "teams_zero": "Nenhuma equipe", "teams_one": "1 equipe", "teams_other": "{{count}} equipes",
    "holidays_zero": "nenhum feriado", "holidays_one": "1 feriado", "holidays_other": "{{count}} feriados",
    "usageJoin": "{{teams}} · {{holidays}}",
    "actions": "Ações da região {{name}}", "rename": "Renomear", "delete": "Excluir",
    "inUse": "Em uso por {{usage}}. Tire a região das equipes e remova os feriados dela antes de excluir.",
    "inUseTeams_one": "1 equipe", "inUseTeams_other": "{{count}} equipes",
    "inUseHolidays_one": "1 feriado", "inUseHolidays_other": "{{count}} feriados",
    "and": "{{a}} e {{b}}",
    "deleteTitle": "Excluir região?", "deleteText": "<strong>{{name}}</strong> sai da lista de regiões.",
    "deleteConfirm": "Excluir região", "deleteLoading": "Excluindo…", "deleted": "Região excluída",
    "inUseConflict": "Região em uso",
    "hint": "A região de cada equipe é definida em <link>Equipes</link> › equipe › Editar equipe.",
    "empty": {
      "title": "Nenhuma região cadastrada",
      "text": "Regiões servem para feriados que valem só numa cidade ou filial. Depois de criar, defina a região de cada equipe."
    },
    "form": {
      "createTitle": "Nova região", "renameTitle": "Renomear região",
      "name": "Nome da região", "namePlaceholder": "Ex.: Curitiba, Filial Recife",
      "help": "Depois, defina a região das equipes em Equipes › Editar equipe.",
      "submitCreate": "Criar região", "submitReturn": "Criar e voltar ao feriado", "submitRename": "Salvar nome",
      "nameRequired": "Informe o nome da região.",
      "duplicate": "Já existe uma região com este nome.",
      "created": "Região criada", "renamed": "Região renomeada"
    }
  }
}
```

Textos com `<strong>`/`<link>` usam `Trans` (como as descrições da §22). `regions.inUse`: `usage` =
`inUseTeams_*` e/ou `inUseHolidays_*`, unidos por `and` quando os dois são > 0 ("2 equipes e 1
feriado"; só "1 feriado" quando não há equipe).

### 24.8 Feriado no `DayCard` e nas telas de dia (mockup 20)

`DayRecord.holiday: { name, scope } | null`. Com feriado o servidor já manda `isWorkDay=false`,
previsto 0 e sem `issue` "Sem marcação".

- **Etiqueta** `Tag tone="success"` com `Flag` 14 px: "Feriado · {nome}" (`historico:day.holiday`),
  quebra linha em nomes longos (não truncar). Posição: **primeira** etiqueta abaixo da data, antes
  das da justificativa (§22.3) e de "Incompleto"/"N pendentes"; "Hoje" continua ao lado da data.
  Contraste: `success` sobre `success-soft` já aprovado AA no §12.6.
- **Feriado sem marcação** (`isQuietDayOff(day)` true por causa do feriado): **não** entra no
  agrupamento de folgas do `groupDays`. Novo item `{ kind: "holiday", day }` (ou `off` com 1 dia e
  `holiday`) → `DaysOffCard`-like de 1 linha: "sex, 20 nov" + etiqueta "Feriado · {nome}" à
  abaixo da data, sem chevron, sem coluna de horas, sem "Incluir marcação" (cartão não
  expansível, `<article aria-label="{data}">` com `<h2>`). Data em `text-muted font-semibold`
  como as folgas.
- **Feriado com marcação** (alguém trabalhou): `DayCard` normal + etiqueta; as horas contam como
  extra conforme o servidor (o cartão só exibe o que vem).
- **Feriado + justificativa (012)** em dia sem trabalho: as duas etiquetas convivem (feriado
  primeiro). O botão "Justificar" não aparece (`canJustifyDay` já exige dia de trabalho).
- `aria-label` do cabeçalho do dia inclui "Feriado: {nome}" (`historico:day.holidayAria`).
- **Painel/equipes**: o servidor já traz `daySituation = "dayOff"` para quem está em feriado sem
  marcação; o `CollaboratorRow` mostra "Folga" como hoje. **Não** adicionar o nome do feriado no
  painel nesta feature (sem campo no contrato `CollaboratorStatus`).
- `CollaboratorPunchesPage` e `ArchivedPositionView` usam o mesmo `DayCard`/`groupDays` — recebem
  a mudança de graça.

### 24.9 Inventário para o `react-developer`

| Arquivo | Mudança |
|---|---|
| `types/holiday.ts` (novo) | `HolidayScope = "company"\|"region"\|"team"`; `Holiday { holidayId, date, name, scope, national, region: {id,name}\|null, team: {id,name}\|null }`; `Region { regionId, name, teamCount, holidayCount }`; `NationalImportResult { added, skipped }` (nomes do contrato) |
| `types/punch.ts` / `team.ts` | `DayRecord.holiday`; `TeamInfo.region`, `TeamDetail.region` |
| `Services/holidayService.ts`, `regionService.ts` + context/hook (react-architecture) | listar por ano, criar, renomear, remover, importar; regiões CRUD; fora do precache |
| `routes/paths.ts`, `routes.tsx` | §24.1; páginas `lazy` com fallback `FeriadosUnavailable`, `RequireRole owner` |
| `vite.config.ts` | ignorar no precache os arquivos da tabela "Fora do precache" (§24) |
| `pages/CompanyPage.tsx` | 2 `SHORTCUTS` (§24.2) |
| `pages/HolidaysPage.tsx` (novo) | §24.3 |
| `pages/HolidayFormPage.tsx` (novo) | §24.4 (rascunho em `sessionStorage` `pontua:holidayDraft`) |
| `pages/RegionsPage.tsx`, `pages/RegionFormPage.tsx` (novos) | §24.5 |
| `components/YearStepper.tsx` (novo) ou `PeriodFilter` modo ano | §24.3 item 2 |
| `components/FeriadosUnavailable.tsx` (novo) | cópia de `JustifyDayUnavailable` |
| `components/TeamFormModal.tsx` | modo `rename` → "Editar equipe" com `Select` Região (§24.6) |
| `pages/TeamsPage.tsx` | item "Editar equipe"; `onSubmit` com `regionId`; `MapPin` + região na linha de apoio |
| `pages/TeamDetailPage.tsx` | item "Editar equipe"; `onSubmit` com `regionId`; subtítulo com região |
| `components/DayCard.tsx` | `Tag success Flag` "Feriado · {nome}" primeiro; cartão de feriado sem marcação |
| `utils/dayRows.ts` | `groupDays` não agrupa feriado com folgas; item próprio |
| `i18n/pt-BR.json`, `i18n/feriados.pt-BR.json`, `i18n/feriados.ts` | §24.7 |
| Testes | lista (ordem, nacional, próximo), import (2 toasts), vazio, sem rede (aria-disabled), form (escopos, sem regiões, 409 no campo Data), regiões (bloqueio em uso), `TeamFormModal` região, `DayCard` etiqueta + `groupDays`; axe sem violação |
