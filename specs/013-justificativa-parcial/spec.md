# Feature Specification: Justificativa parcial do dia

**Feature Branch**: `013-justificativa-parcial`
**Created**: 2026-12-18
**Status**: Draft
**Input**: User description: "Tem q dar a possibilidade de dar uma justificativa parcial, colocar um periodo parcial e marcar outro"

## Contexto (comportamento atual)

- A feature 012 permite justificar um dia de trabalho como **Dispensa**, **Feriado** ou
  **Justificativa médica**, sempre para o **dia inteiro**: a justificativa aprovada zera as horas
  previstas e tira o dia de "Sem marcação" e de "Incompleto".
- Não há como abonar só uma parte do dia. Quem foi ao médico de manhã e trabalhou à tarde fica com o
  saldo negativo das horas da manhã, ou recebe o dia inteiro abonado e as horas da tarde viram extra.
- A jornada guarda os horários previstos de cada marcação (entrada, saída para almoço…), mas não
  períodos com duração; por isso a parte justificada é informada por horário de início e fim.

## Clarifications

### Session 2026-12-18

- Q: Como a parte justificada do dia é informada? → A: Por horário de início e fim (ex.: 08:00 às
  12:00); abona a duração do intervalo e o restante do dia continua sendo marcado normalmente.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Responsável justifica parte do dia de um colaborador (Priority: P1)

O colaborador foi a uma consulta médica das 08:00 às 12:00 e trabalhou à tarde, com as marcações de
entrada e saída da tarde. O responsável abre as marcações do colaborador, escolhe "Justificar",
seleciona "Justificativa médica", marca "Parte do dia" e informa 08:00 às 12:00. A justificativa já
fica aprovada: as 4 horas deixam de ser cobradas no saldo, e as horas da tarde continuam contando
como trabalhadas.

**Why this priority**: É o caso que motivou o pedido e o que corrige o saldo do colaborador.

**Independent Test**: Num dia com jornada de 8 h e 4 h marcadas à tarde, registrar uma justificativa
parcial aprovada de 4 h e conferir saldo 0 no dia, sem pendência.

**Acceptance Scenarios**:

1. **Given** dia de 8 h previstas com 4 h trabalhadas, **When** o responsável registra justificativa
   parcial das 08:00 às 12:00, **Then** o dia fica com 4 h previstas, 4 h trabalhadas e saldo zero,
   e a justificativa aparece como aprovada com o horário.
2. **Given** a justificativa parcial aprovada, **When** o colaborador vê o histórico, **Then** o dia
   mostra o tipo, o horário justificado (ex.: "08:00–12:00") e a situação.
3. **Given** um dia ainda sem marcações e uma justificativa parcial aprovada, **When** o dia passa,
   **Then** ele continua como "Sem marcação" (a parte não justificada precisava ser marcada).
4. **Given** um dia futuro, **When** o responsável registra uma justificativa parcial combinada
   antes, **Then** ela fica aprovada e vale quando o dia chegar.

---

### User Story 2 - Colaborador pede a justificativa parcial (Priority: P1)

O próprio colaborador, no histórico, pede uma justificativa parcial informando tipo, horário de
início e fim e observação opcional. O pedido aguarda a aprovação do responsável, como na 012.

**Why this priority**: O pedido parte quase sempre do colaborador, que sabe o horário da ausência.

**Independent Test**: Como colaborador, pedir justificativa parcial e conferir que aparece
"Aguardando aprovação" com o horário e que o dia conta como pendência até a decisão.

**Acceptance Scenarios**:

1. **Given** o histórico do colaborador, **When** ele pede justificativa parcial das 14:00 às 16:00,
   **Then** o pedido fica aguardando aprovação com o horário visível.
2. **Given** o pedido aguardando, **When** o responsável aprova, **Then** as 2 h deixam de ser
   cobradas no saldo; **When** recusa, **Then** o saldo continua cobrando as 2 h e o colaborador vê
   "Recusado".

---

### User Story 3 - Responsável decide pedidos parciais no painel (Priority: P2)

No painel de pendências, o pedido parcial mostra o tipo, o horário justificado e a duração, além das
marcações do dia, para o responsável decidir com contexto.

**Why this priority**: Reaproveita o fluxo de aprovação da 012; só precisa mostrar o horário.

**Independent Test**: Com um pedido parcial aguardando, abrir o painel e conferir tipo, horário,
duração e marcações do dia, e aprovar.

**Acceptance Scenarios**:

1. **Given** um pedido parcial aguardando, **When** o responsável abre o painel, **Then** vê
   "Justificativa médica · 08:00–12:00 (4 h)" e as marcações do dia.

---

### Edge Cases

- **Horário inválido**: fim igual ou anterior ao início é recusado com mensagem clara; o intervalo
  fica dentro do mesmo dia (sem atravessar a meia-noite).
- **Intervalo maior que a carga do dia**: o abono nunca deixa o previsto negativo (fica em zero).
  Para abonar o dia inteiro, o certo é escolher "Dia inteiro".
- **Intervalo sobreposto a marcações**: permitido; as horas trabalhadas vêm só das marcações e o
  abono só reduz o previsto, então o colaborador pode ficar com saldo positivo. O responsável vê as
  marcações ao aprovar.
- **Marcações ímpares**: a parcial não tira o "Incompleto"; quem trabalhou parte do dia precisa ter
  as marcações dessa parte completas.
- **Uma justificativa ativa por dia**: como na 012, o dia tem no máximo uma justificativa aprovada ou
  aguardando, seja do dia inteiro ou parcial. Para trocar, cancela ou remove a atual e registra outra.
- **Justificativas da 012**: as existentes continuam valendo como dia inteiro.
- **Dia que não é de trabalho**: não oferece justificativa, parcial ou inteira (igual à 012).

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: Ao justificar um dia, o usuário DEVE poder escolher entre "Dia inteiro" (padrão,
  comportamento da 012) e "Parte do dia"; em "Parte do dia" DEVE informar horário de início e fim.
- **FR-002**: O fim DEVE ser posterior ao início, ambos no mesmo dia; caso contrário o registro é
  recusado com mensagem de erro clara.
- **FR-003**: Uma justificativa parcial aprovada DEVE reduzir as horas previstas do dia pela duração
  do intervalo, sem deixá-las abaixo de zero; as horas trabalhadas continuam vindo só das marcações.
- **FR-004**: Uma justificativa parcial NÃO DEVE tirar o dia de "Sem marcação" nem de "Incompleto";
  a parte não justificada continua exigindo marcações. Justificativa do dia inteiro mantém o
  comportamento da 012.
- **FR-005**: As regras de aprovação, recusa, cancelamento, remoção, permissões, pendência e limite
  de uma justificativa ativa por dia DEVEM ser as mesmas da 012 para a justificativa parcial.
- **FR-006**: O dia com justificativa parcial DEVE mostrar, no histórico, nas marcações do
  colaborador e no painel de pendências, o tipo, o horário (início–fim), a duração e a situação.
- **FR-007**: Os totais de horas (previsto, trabalhado, saldo) do dia, da semana e do período DEVEM
  refletir o abono parcial aprovado.
- **FR-008**: Justificativas já registradas antes desta mudança DEVEM continuar valendo como dia
  inteiro.

### Key Entities

- **Justificativa do dia** (existente, da 012): ganha a abrangência — dia inteiro ou parte do dia —
  e, quando parcial, o horário de início e de fim (horário local da empresa).

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Num dia de 8 h com 4 h marcadas e 4 h justificadas parcialmente e aprovadas, o saldo do
  dia é zero em 100% dos casos de teste.
- **SC-002**: Registrar uma justificativa parcial leva no máximo 1 passo a mais que a do dia inteiro
  (escolher "Parte do dia" e informar dois horários).
- **SC-003**: O horário justificado aparece igual para o colaborador e para o responsável em todas as
  telas onde a justificativa é exibida.
- **SC-004**: Nenhuma justificativa existente muda de efeito após a mudança.

## Assumptions

- A parcial vale só para um intervalo contínuo por dia; dois intervalos no mesmo dia (ex.: consulta
  de manhã e outra à tarde) ficam fora desta versão — dá para registrar um intervalo que cubra os
  dois, ou ajustar com o responsável.
- O abono é a duração do intervalo informado, sem cruzar com os horários previstos da jornada (a
  jornada não guarda intervalos com duração).
- Os três tipos (Dispensa, Feriado, Justificativa médica) aceitam parcial.
- Sem anexo e sem aviso por e-mail, como na 012.
