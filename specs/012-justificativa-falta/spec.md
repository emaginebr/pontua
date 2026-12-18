# Feature Specification: Justificativa de falta (dispensa, feriado e justificativa médica)

**Feature Branch**: `012-justificativa-falta`
**Created**: 2026-12-17
**Status**: Draft
**Input**: User description: "Na tela de controle do time e para o colaborador, implemente uma forma de justificar uma falta, com as opções de marcar aquela data como Dispensa (como uma feriado mas apenas para aquela pessoa), Feriado e Justificativa médica. Quando o responsável marcar um colaborador com isso, já fica aprovado. Quando o colaborador marcar, deve aguardar aprovação do responsável"

## Contexto (comportamento atual)

- Hoje não existe forma de dizer que um dia de trabalho sem marcação tem motivo. O app não conhece
  feriados, dispensas nem atestados: todo dia de trabalho da jornada sem marcação vira **"Sem
  marcação"**, conta como dia com pendência (feature 011) e desconta as horas previstas do saldo.
- A única justificativa existente é o texto obrigatório da marcação manual, que serve para incluir um
  horário, não para explicar a ausência do dia inteiro.
- "Responsável" nesta especificação é quem hoje pode aprovar as marcações do colaborador: o dono da
  empresa e os gerentes das equipes de que o colaborador faz parte.

## Clarifications

### Session 2026-12-17

- Q: Feriado vale por pessoa ou para a empresa toda? → A: Por pessoa, como a dispensa; muda só o motivo exibido. Calendário da empresa fica fora desta versão.
- Q: A justificativa médica aceita anexo do atestado? → A: Não; só tipo e observação opcional.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Responsável justifica a falta de um colaborador (Priority: P1)

Na tela de acompanhamento da equipe (marcações do colaborador), o responsável escolhe um dia do
colaborador e o marca como **Dispensa**, **Feriado** ou **Justificativa médica**, com uma observação
opcional. A justificativa já nasce aprovada: o dia deixa de ser falta, não conta como pendência e não
desconta horas do saldo do colaborador.

**Why this priority**: é o caso mais frequente (o responsável já sabe do motivo) e resolve as faltas
que hoje ficam para sempre como pendência e como horas negativas.

**Independent Test**: com um colaborador que tem um dia de trabalho passado sem marcação, o
responsável marca o dia como "Justificativa médica" e confirma que o dia aparece como justificado, sai
da contagem de dias com pendência e o saldo do período deixa de descontar as horas daquele dia.

**Acceptance Scenarios**:

1. **Given** um dia de trabalho passado sem marcação de um colaborador da sua equipe, **When** o
   responsável o marca como "Dispensa", **Then** o dia aparece como "Dispensa" (aprovada), não é mais
   "Sem marcação", não conta como dia com pendência e as horas previstas do dia ficam zeradas.
2. **Given** o mesmo cenário, **When** o responsável escolhe "Feriado", **Then** o dia aparece como
   "Feriado" com o mesmo efeito sobre pendência e saldo.
3. **Given** o mesmo cenário, **When** o responsável escolhe "Justificativa médica", **Then** o dia
   aparece como "Justificativa médica" com o mesmo efeito sobre pendência e saldo.
4. **Given** um dia futuro (ex.: uma dispensa combinada para a próxima semana), **When** o responsável
   o marca, **Then** a justificativa fica registrada e, no dia, o colaborador não é cobrado pela
   marcação.
5. **Given** um colaborador que não é de uma equipe que ele gerencia, **When** um gerente tenta
   justificar um dia dele, **Then** a ação não está disponível e, se forçada, é recusada.
6. **Given** um dia já justificado, **When** o responsável remove a justificativa, **Then** o dia volta
   à situação calculada normalmente (ex.: "Sem marcação").

---

### User Story 2 - Colaborador pede a justificativa de uma falta (Priority: P1)

No próprio histórico, o colaborador escolhe um dia e pede para marcá-lo como Dispensa, Feriado ou
Justificativa médica, com observação opcional. O pedido fica **aguardando aprovação** até o responsável
decidir.

**Why this priority**: o colaborador é quem primeiro percebe a falta no aviso de pendências (011) e
precisa de um caminho para resolvê-la sem depender de lembrar o responsável por fora do app.

**Independent Test**: o colaborador pede "Justificativa médica" para um dia sem marcação e confirma que
o dia aparece como "aguardando aprovação"; o responsável vê o pedido no painel de pendências.

**Acceptance Scenarios**:

1. **Given** um dia de trabalho sem marcação no histórico do colaborador, **When** ele pede a
   justificativa, **Then** o dia mostra o tipo pedido com a indicação "Aguardando aprovação".
2. **Given** um pedido aguardando aprovação, **When** o colaborador olha o aviso de pendências, **Then**
   o dia continua contando como pendência (motivo "aguardando aprovação") até a decisão.
3. **Given** um pedido aguardando aprovação, **When** o colaborador o cancela antes da decisão,
   **Then** o pedido some e o dia volta à situação anterior.
4. **Given** um dia que já tem justificativa aprovada ou pedido aguardando, **When** o colaborador
   tenta pedir outra, **Then** o app não permite um segundo pedido para o mesmo dia.

---

### User Story 3 - Responsável aprova ou recusa o pedido do colaborador (Priority: P1)

O pedido aparece no painel de pendências junto com as marcações aguardando aprovação. O responsável
aprova ou recusa; ao aprovar, o dia passa a justificado; ao recusar, o dia volta à situação calculada
normalmente e o colaborador vê que o pedido foi recusado.

**Why this priority**: sem a decisão o pedido do colaborador não tem efeito; completa o fluxo da US2.

**Independent Test**: com um pedido aguardando, o responsável aprova no painel e confirma que o dia
passa a justificado para os dois lados; com outro pedido, recusa e confirma que o dia volta a "Sem
marcação" e o colaborador vê "Recusada".

**Acceptance Scenarios**:

1. **Given** um pedido aguardando, **When** o responsável aprova, **Then** o dia passa a justificado e
   deixa de contar como pendência e de descontar horas.
2. **Given** um pedido aguardando, **When** o responsável recusa, **Then** o dia volta à situação
   calculada, o colaborador vê o pedido como "Recusado" e pode fazer um novo pedido.
3. **Given** um pedido aguardando, **When** o responsável consulta o contador de itens para aprovar,
   **Then** o pedido entra nessa contagem.

---

### Edge Cases

- **Dia com marcações**: justificar um dia com marcações é permitido (ex.: saiu cedo para o médico). A
  justificativa vale para o dia inteiro: o dia deixa de ser incompleto/falta, o previsto fica zerado e
  as horas registradas continuam contando como trabalhadas.
- **Dia que não é de trabalho** (folga da jornada, cargo que não registra ponto): justificar não é
  oferecido, porque não há falta a justificar.
- **Dia fora do vínculo**: não é possível justificar dias anteriores à entrada ou posteriores à saída
  do colaborador.
- **Período**: cada justificativa cobre um único dia; para vários dias, o responsável ou o colaborador
  repete a ação (escopo desta versão).
- **Colaborador inativo**: o responsável ainda pode justificar dias do período em que ele estava ativo;
  o colaborador inativo não acessa o app.
- **Responsável que também registra ponto**: ao pedir justificativa para si mesmo, segue o fluxo do
  colaborador (aguarda aprovação de outro responsável); só o dono aprova o próprio pedido de forma
  automática, como já acontece com as marcações dele.
- **Sem conexão**: pedir, aprovar ou justificar exige conexão; sem rede a ação fica indisponível com a
  explicação já usada em outras ações online.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: O sistema DEVE permitir justificar um dia de trabalho de um colaborador com um de três
  tipos: **Dispensa**, **Feriado** ou **Justificativa médica**, com observação opcional de até 500
  caracteres.
- **FR-002**: Quando o responsável justifica um dia de um colaborador que ele pode acompanhar, a
  justificativa DEVE ser registrada já aprovada, identificando quem a registrou e quando.
- **FR-003**: Quando o colaborador justifica um dia próprio, a justificativa DEVE ficar aguardando
  aprovação, sem efeito sobre o saldo até ser aprovada.
- **FR-004**: Um dia com justificativa aprovada NÃO DEVE ser classificado como "Sem marcação" nem
  "Incompleto", NÃO DEVE contar como dia com pendência e DEVE ter as horas previstas zeradas (horas
  registradas continuam contando como trabalhadas).
- **FR-005**: Um dia com justificativa aguardando aprovação DEVE contar como dia com pendência pelo
  motivo "aguardando aprovação" (regra da 011), e DEVE aparecer no painel de pendências e no contador
  de itens para aprovar do responsável.
- **FR-006**: O responsável DEVE poder aprovar ou recusar o pedido no painel de pendências; recusado,
  o dia volta à situação calculada e o colaborador vê o pedido como "Recusado".
- **FR-007**: Cada dia DEVE ter no máximo uma justificativa aprovada ou aguardando; justificativas
  recusadas ou removidas ficam no histórico do dia, mas não têm efeito.
- **FR-008**: O colaborador DEVE poder cancelar o próprio pedido enquanto aguarda; o responsável DEVE
  poder remover uma justificativa aprovada de um colaborador que acompanha.
- **FR-009**: As permissões DEVEM seguir as da aprovação de marcações: dono da empresa para todos;
  gerente apenas para colaboradores atuais das equipes que gerencia, nunca para si mesmo.
- **FR-010**: A justificativa DEVE ser oferecida apenas para dias de trabalho do colaborador dentro do
  período em que ele esteve ativo; dias futuros são permitidos.
- **FR-011**: O dia justificado DEVE mostrar o tipo, a situação (aprovada, aguardando, recusada), a
  observação e quem decidiu, no histórico do colaborador, nas marcações do colaborador vistas pelo
  responsável e no painel de pendências.
- **FR-012**: A ação de justificar DEVE estar disponível na tela de marcações do colaborador acessada
  pela visão de equipes (responsável) e no histórico (colaborador), a partir do dia escolhido.
- **FR-013**: Os totais de horas (previsto, trabalhado, saldo) dos resumos semanal e do período DEVEM
  refletir as justificativas aprovadas.

### Key Entities

- **Justificativa de dia**: colaborador, data, tipo (dispensa, feriado, justificativa médica),
  observação, situação (aguardando, aprovada, recusada, cancelada/removida), quem registrou e quando,
  quem decidiu e quando. No máximo uma aprovada ou aguardando por colaborador e dia.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: O responsável justifica a falta de um colaborador em no máximo 3 toques a partir das
  marcações do colaborador.
- **SC-002**: 100% dos dias com justificativa aprovada deixam de aparecer como falta ou pendência e não
  descontam horas, em todas as telas (colaborador, equipes, painel, resumos).
- **SC-003**: 100% dos pedidos do colaborador aparecem para o responsável no painel de pendências na
  próxima vez que ele o abre.
- **SC-004**: Nenhum gerente consegue justificar, aprovar ou recusar dias de colaboradores fora das
  suas equipes.

## Assumptions

- **Os três tipos têm o mesmo efeito sobre horas e pendências**: zeram o previsto do dia (abono) e
  retiram a falta. A diferença é a identificação do motivo para o responsável e para relatórios.
- **Feriado é registrado por colaborador e por dia**, pela mesma ação da dispensa. Um calendário de
  feriados da empresa, aplicado a todos de uma vez, fica fora desta versão.
- **Sem anexo de atestado nesta versão**: a justificativa médica é registrada com observação opcional;
  o documento físico continua sendo entregue pelos canais da empresa. Não se pede nem se guarda
  diagnóstico (dado sensível).
- **Dia inteiro**: não há justificativa de parte do dia (ex.: duas horas); o dia justificado tem
  previsto zerado.
- **Sem notificação por e-mail**: o responsável vê os pedidos pelo painel e pelo contador já existentes.
