# Feature Specification: Aviso de dias com pendência para o colaborador e pendências visíveis ao responsável

**Feature Branch**: `011-pendencias-colaborador`
**Created**: 2026-12-17
**Status**: Draft
**Input**: User description: "Deve criar uma mensagem de pendencia (ex: 03 dias com pendência) na primeira tela que o colaborador abre. Essas pendencias parecem não estar funcionando bem. Em prod tem vários dias marcados como incompletos, mas na tela do do responsável não está aparecendo nada no colaborador"

## Contexto do problema (levantamento do comportamento atual)

- Para o colaborador, um dia aparece como **"Incompleto"** no histórico quando é dia de trabalho já
  passado e tem número ímpar de marcações válidas (ex.: entrada, saída para o almoço e volta, sem a
  saída final).
- As telas de acompanhamento do responsável só reconhecem dois tipos de problema: **dia sem
  nenhuma marcação** e **marcação aguardando aprovação**. A visão de equipes ainda olha só o dia de
  hoje. Um dia incompleto sem marcação aguardando aprovação não aparece em nenhum resumo do
  responsável; só é visto abrindo o histórico do colaborador e procurando dia a dia.
- A primeira tela do colaborador (registrar ponto) não avisa de nenhuma pendência de dias anteriores.

Esta feature cria um conceito único de **"dia com pendência"**, usado da mesma forma pelo
colaborador e pelo responsável.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Colaborador é avisado dos dias com pendência ao abrir o app (Priority: P1)

O colaborador abre o app para bater o ponto. Na primeira tela, antes de qualquer navegação, vê um
aviso como "3 dias com pendência". Ao tocar no aviso, vai para o histórico mostrando apenas esses
dias, onde pode ver o que falta em cada um e pedir a inclusão da marcação esquecida.

**Why this priority**: É o pedido principal: o colaborador hoje só descobre o problema se abrir o
histórico por conta própria, e as pendências se acumulam até o fechamento.

**Independent Test**: Com um colaborador que tem 3 dias passados incompletos ou sem marcação no
período, abrir o app e confirmar o aviso "3 dias com pendência"; tocar e confirmar que o histórico
lista exatamente esses 3 dias.

**Acceptance Scenarios**:

1. **Given** um colaborador com 3 dias com pendência no período, **When** ele abre o app,
   **Then** a primeira tela mostra "3 dias com pendência" sem precisar de nenhuma ação.
2. **Given** um colaborador com 1 dia com pendência, **When** abre o app, **Then** o texto fica no
   singular ("1 dia com pendência").
3. **Given** um colaborador sem nenhum dia com pendência, **When** abre o app, **Then** nenhum
   aviso aparece.
4. **Given** o aviso visível, **When** o colaborador toca nele, **Then** vai ao histórico filtrado
   apenas pelos dias com pendência do mesmo período, com o motivo de cada dia identificado.
5. **Given** o colaborador regulariza um dia (o pedido de inclusão é aprovado e o dia fica
   completo), **When** volta à primeira tela, **Then** a contagem diminui.

---

### User Story 2 - Responsável vê os dias incompletos dos colaboradores (Priority: P1)

O responsável pela empresa (ou o gerente da equipe) abre o painel de pendências e vê, além dos dias
sem marcação e das marcações aguardando aprovação, os dias **incompletos** de cada colaborador, com
a mesma contagem que o colaborador vê no aviso.

**Why this priority**: É o defeito relatado em produção: há dias incompletos e o responsável não vê
nada sobre o colaborador.

**Independent Test**: Com um colaborador que tem um dia passado com número ímpar de marcações e
nenhuma marcação aguardando aprovação, abrir o painel de pendências como responsável e confirmar que
esse dia aparece, identificado como "Incompleto".

**Acceptance Scenarios**:

1. **Given** um colaborador com um dia passado incompleto e nenhuma marcação aguardando aprovação,
   **When** o responsável abre o painel de pendências, **Then** o colaborador aparece com esse dia
   marcado como "Incompleto" e com as marcações já feitas nesse dia.
2. **Given** o painel de pendências, **When** o responsável filtra pelo tipo de pendência, **Then**
   pode escolher entre todos, sem marcação, incompleto e aguardando aprovação.
3. **Given** um dia que é incompleto e também tem marcação aguardando aprovação, **When** aparece no
   painel, **Then** é listado uma única vez, como "aguardando aprovação" (a ação do responsável vem
   primeiro), e ainda conta como um dia com pendência.
4. **Given** o mesmo colaborador e o mesmo período, **When** se compara o número de dias com
   pendência que o colaborador vê com o que o responsável vê para ele, **Then** os números são
   iguais.
5. **Given** um gerente de equipe, **When** abre o painel, **Then** vê os dias incompletos apenas
   dos colaboradores atuais das equipes que gerencia (mesma regra de acesso já usada no painel).

---

### User Story 3 - Responsável identifica quem tem pendência na visão de equipes (Priority: P2)

Na visão de equipes, o responsável vê ao lado de cada colaborador quantos dias com pendência ele
tem no período, e o filtro "Com pendência" passa a incluir quem tem dias incompletos ou sem
marcação em dias anteriores, não só quem tem marcação aguardando aprovação.

**Why this priority**: Complementa a US2 na tela de acompanhamento do dia a dia, mas o painel de
pendências já resolve o defeito relatado.

**Independent Test**: Com um colaborador sem marcações aguardando aprovação e com 2 dias passados
incompletos, abrir a visão de equipes e confirmar que ele aparece no filtro "Com pendência" com
a indicação de 2 dias.

**Acceptance Scenarios**:

1. **Given** um colaborador com 2 dias com pendência no período, **When** o responsável abre a
   visão de equipes, **Then** a linha do colaborador indica "2 dias com pendência".
2. **Given** o filtro "Com pendência", **When** aplicado, **Then** lista quem tem ao menos um dia
   com pendência no período.
3. **Given** a indicação na linha do colaborador, **When** o responsável toca nela, **Then** vai às
   marcações desse colaborador filtradas pelos dias com pendência do mesmo período.

---

### Edge Cases

- **Hoje nunca é pendência por falta ou incompleto**: o dia em andamento não conta (o colaborador ainda pode completar as
  marcações).
- **Dias que não são de trabalho** (folga, fim de semana pela jornada, cargo que não registra ponto)
  não contam como sem marcação. Se houver marcação aguardando aprovação num desses dias, conta como
  pendência por esse motivo.
- **Dias antes da entrada ou depois da saída** do colaborador na empresa não contam.
- **Marcação aguardando aprovação** num dia com número ímpar de marcações válidas: o dia conta uma
  única vez.
- **Marcação rejeitada**: deixa de contar; se o dia ficar ímpar ou vazio, passa a ser incompleto ou
  sem marcação.
- **Sem conexão**: o aviso usa o último dado conhecido, sem inventar contagem; se não houver dado,
  não aparece.
- **Muitos dias**: o aviso mostra o número real (ex.: "18 dias com pendência"), sem limite.
- **Colaborador que também gerencia**: o aviso dele aparece na aba "Meu ponto" (que é a aba
  inicial); o gerente continua sem ver a si mesmo no painel de pendências.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: O sistema DEVE considerar um **dia com pendência** todo dia anterior a hoje, dentro do
  vínculo ativo do colaborador com a empresa, que se encaixe em ao menos um motivo:
  (a) **sem marcação** — dia de trabalho sem nenhuma marcação válida ou aguardando aprovação;
  (b) **incompleto** — número ímpar de marcações válidas/aprovadas;
  (c) **aguardando aprovação** — ao menos uma marcação aguardando aprovação.
- **FR-002**: A regra do FR-001 DEVE ser uma só, usada igualmente no aviso do colaborador, no
  histórico, no painel de pendências e na visão de equipes, de modo que a contagem para o mesmo
  colaborador e período seja idêntica em todas as telas.
- **FR-003**: O período padrão da contagem DEVE ser os últimos 30 dias anteriores a hoje (no fuso da
  empresa).
- **FR-004**: A primeira tela do colaborador DEVE mostrar, sem ação dele, o aviso "N dias com
  pendência" (singular para 1) quando N ≥ 1, e nenhum aviso quando N = 0.
- **FR-005**: Tocar no aviso DEVE levar ao histórico do colaborador filtrado pelos dias com pendência
  do mesmo período, indicando em cada dia o motivo (sem marcação, incompleto, aguardando
  aprovação).
- **FR-006**: O histórico do colaborador DEVE oferecer o filtro "Com pendência" segundo o FR-001
  (substitui o filtro atual que só considera marcações aguardando aprovação).
- **FR-007**: O painel de pendências do responsável DEVE listar os dias incompletos além dos dias sem
  marcação e com marcação aguardando aprovação, com o tipo de cada dia identificado e o filtro por
  tipo incluindo "incompleto".
- **FR-008**: Um dia que se encaixa em mais de um motivo DEVE aparecer uma única vez em cada lista,
  priorizando "aguardando aprovação", depois "incompleto", depois "sem marcação".
- **FR-009**: A visão de equipes DEVE mostrar por colaborador a quantidade de dias com pendência no
  período do FR-003, e o filtro "Com pendência" DEVE usar essa quantidade.
- **FR-010**: As regras de acesso existentes DEVEM ser mantidas: o colaborador vê só os próprios
  dias; o gerente vê só os colaboradores atuais das equipes que gerencia e não vê a si mesmo; o
  responsável pela empresa vê todos.
- **FR-011**: O contador de itens que exigem ação do responsável (marcações aguardando aprovação) NÃO
  DEVE mudar de significado: dias incompletos ou sem marcação não aumentam esse contador.
- **FR-012**: O aviso, as etiquetas de motivo e os filtros DEVEM seguir os padrões de acessibilidade
  do projeto (texto legível por leitor de tela, contraste, alvo de toque de 44 px).

### Key Entities

- **Dia com pendência**: um dia do colaborador que se encaixa em ao menos um motivo do FR-001; tem
  data, colaborador, motivo principal (FR-008) e as marcações do dia.
- **Resumo de pendências**: a quantidade de dias com pendência de um colaborador num período,
  mostrada no aviso do colaborador e na visão de equipes.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Em 100% dos casos de teste, a contagem de dias com pendência de um colaborador é
  igual no aviso, no histórico filtrado, no painel de pendências e na visão de equipes, para o mesmo
  período.
- **SC-002**: Todo dia que aparece como "Incompleto" no histórico do colaborador aparece também no
  painel de pendências do responsável (0 casos como o relatado em produção).
- **SC-003**: O colaborador vê o aviso em até 2 segundos depois de a primeira tela carregar, sem
  tocar em nada.
- **SC-004**: Do aviso até a lista dos dias com pendência: 1 toque.
- **SC-005**: Com os dados de produção que motivaram o relato, o responsável passa a ver os dias
  incompletos dos colaboradores afetados no painel de pendências.

## Assumptions

- "Pendência" para o colaborador inclui os três motivos (sem marcação, incompleto, aguardando
  aprovação), porque todos exigem que ele faça algo (pedir inclusão ou aguardar a aprovação).
- Janela de 30 dias para o aviso: evita que pendências do fim do mês anterior sumam no dia 1º.
  O painel de pendências mantém a escolha de período que já tem; só o padrão do aviso e da visão de
  equipes usa os 30 dias.
- A regra de "incompleto" continua sendo a atual (número ímpar de marcações válidas/aprovadas); esta
  feature não muda o cálculo de horas.
- Não há notificação por e-mail ou push nesta feature; o aviso é só dentro do app.
- O colaborador continua regularizando o dia pelo pedido de inclusão de marcação já existente.
- Fora do escopo: alterar a regra de quem é gerente de quem, criar novos tipos de ajuste e mudar o
  significado do contador de aprovações do menu.
