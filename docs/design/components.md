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

#### BottomNav (< 1024 px)

- Até 4 destinos, largura igual, 64 px de altura; ícone 24 px sobre rótulo `caption`.
- Destinos: **Ponto** (`Clock`, `/`) · **Histórico** (`History`) · **Aprovações**
  (`ClipboardCheck`, só responsável/gestor) · **Empresa** (`Building2`). Membro comum vê 3 destinos.
- Ativo: ícone e texto `primary`, "pílula" `primary-soft` de 56 × 32 px atrás do ícone, peso 700;
  `aria-current="page"`. Inativo: `text-muted`.
- `padding-bottom: env(safe-area-inset-bottom)`; o `<main>` recebe `padding-bottom` igual à altura
  da barra para nada ficar escondido.

#### SideNav (≥ 1024 px)

Ordem: `logo.png` (altura 36 px, link para `/`) → `CompanySwitcher` (largura total) → destinos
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
`aria-label="Filtro avançado"`, para o rótulo do mês caber em uma linha). Com intervalo ativo, o botão vira chip `primary-soft` "Período personalizado" com `X`
(`aria-label="Limpar filtro avançado"`) que volta ao mês corrente. O rótulo central é
`aria-live="polite"` para anunciar a troca.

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
| Gerente de 1 equipe (não responsável) | direto o **resumo** da equipe: cabeçalho com nome da equipe (`h2 title`), subtítulo "12 colaboradores · 2 sem marcação hoje · 5 pendências", link secundário "Gerenciar equipe" (`Settings2`) → `/empresa/equipes/:id`; depois `SearchField` e lista de `CollaboratorRow` |
| Gerente de ≥ 2 equipes, ou responsável | `h2` "Equipes" + subtítulo "Hoje, ter 25 nov"; grade de `TeamCard` (1 coluna < 1024; `auto-fill minmax(300px,1fr)` ≥ 1024); responsável vê o cartão "Sem equipe" por último (só se a API o devolver) |
| Equipe aberta a partir da lista | botão "Voltar" (`ChevronLeft` + "Equipes") acima do cabeçalho do resumo; o foco vai para o `h2` da equipe; voltar devolve o foco ao cartão de origem |
| Aviso de migração (responsável, `teamsMigrationNotice`) | `TeamsMigrationNotice` (§12.9) no topo, acima de tudo |

**SearchField** (busca por nome): rótulo **visível** "Buscar colaborador" acima do campo
(`TextField` §7.1), `input type="search"` com placeholder "Nome", ícone `Search` 20 px à
esquerda (padding 44 px), botão `X` 44 px "Limpar busca" à direita quando houver texto. Filtra no
cliente (lista já carregada), sem acento e sem caixa ("joao" acha "João"); `?busca=` na URL.
Resultado num parágrafo `aria-live="polite"` ("4 colaboradores encontrados com “ca”"; visível
quando há busca, oculto sem busca). Sem resultado: `EmptyState` compacto "Ninguém encontrado com
“xyz”." + "Limpar busca".

**Filtro rápido** (recomendado para SC-001, também no cliente): rótulo "Situação" + grupo de
chips (§4.2 `chip`) `role="radiogroup"` com `role="radio"`/`aria-checked` e setas do teclado:
"Todos (12)" · "Sem marcação (2)" · "Com pendência (3)". Selecionado = `primary-soft` + borda
`primary` + ícone `Check` 16 px (forma além da cor). Chips e não `SegmentedControl` porque os
rótulos com número não cabem em 3 colunas a 360 px — os chips quebram em linha. `?situacao=` na
URL. Opção com 0 continua visível com "(0)". < 1024: busca e chips empilhados; ≥ 1024: lado a
lado (50/50).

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
                     [Selo situação] [Hourglass 1 pendência]
≥ 1024   [Avatar] Nome / Cargo · Gerente | Situação de hoje | Pendências | ›
         (cabeçalho visual "Colaborador · Situação de hoje · Pendências" aria-hidden)
```

- Nome `body` 650; cargo `caption text-muted`; "Gerente" (quando `isManager`) vem depois do
  cargo como texto `caption` com `ShieldCheck` 14 px `success` — não é um terceiro selo.
- Situação: `DaySituationBadge` (§12.6). Pendências: selo [`Hourglass` N pendência(s) ·
  `warning`] só quando > 0; com 0, ≥ 1024 mostra "—" `text-subtle` com texto oculto
  "sem pendências"; < 1024 não mostra nada.
- `punchesToday` vai na legenda em `working`/`complete`: "Atendente · 2 marcações hoje".
- Nome acessível: "Bia Souza, Atendente, Em jornada, 1 pendência" (`aria-label` no link).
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
