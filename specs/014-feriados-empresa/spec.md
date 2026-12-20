# Feature Specification: Feriados da empresa (nacionais, regionais e por equipe)

**Feature Branch**: `014-feriados-empresa`
**Created**: 2026-12-19
**Status**: Draft
**Input**: User description: "Implemente um cadastro geral para a empresa de feriados. Esses feriados não serão dias uteis para os colaboradores"

## Contexto (comportamento atual)

- Hoje um dia é de trabalho ou não só pela jornada do cargo (dias da semana). Não existe feriado da
  empresa: num feriado, quem não marca ponto fica com "Sem marcação", o dia vira pendência e as horas
  previstas são descontadas do saldo.
- A única saída hoje é justificar o dia de cada colaborador como "Feriado" (feature 012), um por um.
- Equipes existem (feature 003), mas não têm região.

## Clarifications

### Session 2026-12-19

- Q: Feriados que se repetem todo ano? → A: Só data específica; cada feriado vale para uma data e é
  cadastrado de novo a cada ano.
- Q: Importar feriados nacionais? → A: Sim, com um botão que preenche os feriados nacionais do ano.
- Q: Para quem valem os feriados? → A: Três abrangências: empresa inteira (nacional), regional (vale
  para as equipes daquela região) e de uma equipe só. A empresa cadastra suas regiões e define a
  região de cada equipe.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Responsável cadastra feriados da empresa inteira (Priority: P1)

O responsável abre a área de feriados da empresa, escolhe o ano e cadastra um feriado com data e
nome (ex.: 20/11 "Consciência Negra"). Nesse dia ninguém da empresa precisa marcar ponto: o dia não
é de trabalho, não fica "Sem marcação", não conta como pendência e não desconta horas.

**Why this priority**: É o pedido central: tirar o trabalho manual de justificar o feriado de cada
colaborador e acabar com faltas falsas em dias de feriado.

**Independent Test**: Cadastrar um feriado numa data passada em que colaboradores não marcaram ponto
e conferir que, para todos, o dia aparece como feriado, sem pendência e sem horas previstas.

**Acceptance Scenarios**:

1. **Given** um dia de trabalho pela jornada, **When** o responsável cadastra um feriado da empresa
   inteira nessa data, **Then** para todos os colaboradores o dia passa a não ser de trabalho, mostra
   o nome do feriado e tem zero horas previstas.
2. **Given** um feriado cadastrado, **When** o colaborador abre o histórico, **Then** o dia aparece
   como "Feriado · {nome}", sem "Sem marcação" e fora da contagem de dias com pendência.
3. **Given** um feriado cadastrado, **When** o responsável o remove, **Then** o dia volta a ser de
   trabalho conforme a jornada, com as mesmas regras de falta e pendência de antes.
4. **Given** a mesma data e a mesma abrangência, **When** o responsável tenta cadastrar outro
   feriado, **Then** o sistema recusa com mensagem clara.

---

### User Story 2 - Responsável importa os feriados nacionais do ano (Priority: P1)

Na lista do ano, o responsável toca em "Adicionar feriados nacionais de {ano}". O sistema inclui os
feriados nacionais do Brasil daquele ano (datas fixas e móveis, como Carnaval e Corpus Christi,
calculadas pelo próprio sistema) como feriados da empresa inteira. O responsável pode remover os que
a empresa não folga.

**Why this priority**: Evita digitar a mesma lista todo ano e erros nas datas móveis.

**Independent Test**: Importar os feriados de um ano e conferir a lista contra o calendário oficial
daquele ano; importar de novo e conferir que nada é duplicado.

**Acceptance Scenarios**:

1. **Given** um ano sem feriados, **When** o responsável importa os nacionais, **Then** a lista mostra
   os feriados nacionais daquele ano com nome e data corretos, como feriados da empresa inteira.
2. **Given** alguns nacionais já cadastrados ou removidos, **When** importa de novo, **Then** o sistema
   inclui só os que faltam e informa quantos foram adicionados, sem duplicar.
3. **Given** a lista importada, **When** o responsável remove um item, **Then** só aquele dia volta a
   ser de trabalho.

---

### User Story 3 - Feriados regionais e por equipe (Priority: P2)

A empresa cadastra suas regiões (ex.: "Curitiba", "Filial Recife") e define a região de cada equipe.
O responsável cadastra um feriado regional (vale para os colaboradores das equipes daquela região)
ou um feriado de uma equipe só (ex.: aniversário da filial).

**Why this priority**: Atende empresas com equipes em cidades diferentes; depende do cadastro de
feriados (US1).

**Independent Test**: Com duas equipes em regiões diferentes, cadastrar um feriado regional e
conferir que só os colaboradores da equipe daquela região têm o dia como feriado.

**Acceptance Scenarios**:

1. **Given** uma região cadastrada e uma equipe com essa região, **When** o responsável cadastra um
   feriado regional para ela, **Then** o dia é feriado só para quem estava nessa equipe na data.
2. **Given** um feriado de uma equipe, **When** o colaborador dessa equipe vê o histórico, **Then** vê
   o feriado; um colaborador de outra equipe não vê.
3. **Given** um colaborador em duas equipes, **When** qualquer uma delas tem feriado na data (por
   região ou por equipe), **Then** o dia é feriado para ele.
4. **Given** um colaborador sem equipe, **When** existe só feriado regional ou de equipe na data,
   **Then** o dia continua de trabalho para ele.
5. **Given** uma região usada por equipes ou feriados, **When** o responsável tenta excluí-la,
   **Then** o sistema recusa e informa onde ela está em uso.

---

### Edge Cases

- **Marcação num feriado**: segue a regra que já existe para dias que não são de trabalho — a
  marcação fica aguardando aprovação do responsável.
- **Feriado com justificativa já registrada** (012) no mesmo dia: o dia é feriado; a justificativa
  continua registrada, mas não muda as horas (o previsto já é zero).
- **Feriado em dia que já não era de trabalho** (fim de semana pela jornada): aparece o nome do
  feriado, sem efeito nas horas.
- **Cadastro retroativo**: incluir ou remover feriado de data passada recalcula esses dias (saldo e
  pendências) para todos os afetados.
- **Equipe trocou de região**: vale a região atual da equipe para todas as datas (não há histórico
  de região).
- **Colaborador entrou ou saiu da equipe**: vale o vínculo com a equipe na data do feriado.
- **Importação repetida**: não duplica; feriado nacional removido volta se o responsável importar de
  novo.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: O responsável DEVE poder cadastrar, editar o nome e remover feriados da empresa, cada um
  com data, nome (obrigatório, até 80 caracteres) e abrangência: empresa inteira, uma região ou uma
  equipe.
- **FR-002**: O sistema NÃO DEVE permitir dois feriados com a mesma data e a mesma abrangência.
- **FR-003**: Um dia que é feriado para o colaborador DEVE ser tratado como dia que não é de trabalho
  em todo o sistema: zero horas previstas, nunca "Sem marcação" nem "Incompleto", fora da contagem de
  dias com pendência (011), sem desconto no saldo do dia nem no da semana.
- **FR-004**: Feriado da empresa inteira vale para todos os colaboradores; regional vale para quem, na
  data, está numa equipe daquela região; de equipe vale para quem, na data, está naquela equipe.
- **FR-005**: O responsável DEVE poder adicionar de uma vez os feriados nacionais do Brasil de um ano
  escolhido, com datas móveis calculadas, sem duplicar os já cadastrados.
- **FR-006**: O responsável DEVE poder cadastrar, renomear e excluir regiões da empresa e definir ou
  tirar a região de cada equipe. Uma região em uso não pode ser excluída.
- **FR-007**: O histórico do colaborador, as marcações vistas pelo responsável, o painel de
  pendências e a visão de equipes DEVEM mostrar o dia como feriado, com o nome.
- **FR-008**: A lista de feriados DEVE ser vista por ano, em ordem de data, mostrando a abrangência de
  cada um.
- **FR-009**: Só o responsável (dono da empresa) DEVE poder gerenciar feriados e regiões; gerentes e
  colaboradores só veem o efeito nos dias.
- **FR-010**: Marcações em feriado DEVEM seguir a regra atual de dia que não é de trabalho (aguardam
  aprovação).

### Key Entities

- **Feriado**: data, nome, abrangência (empresa, região ou equipe), quem cadastrou e quando.
- **Região**: nome definido pela empresa; uma equipe tem zero ou uma região.
- **Equipe** (existente): ganha a região opcional.

## Success Criteria *(mandatory)*

- **SC-001**: Num feriado cadastrado, nenhum colaborador abrangido aparece com "Sem marcação" ou com
  pendência daquele dia.
- **SC-002**: O responsável cadastra os feriados nacionais do ano em menos de 1 minuto.
- **SC-003**: Os feriados nacionais importados batem 100% com o calendário oficial do ano, inclusive
  os móveis.
- **SC-004**: O saldo de horas de um colaborador numa semana com feriado é igual ao de uma semana sem
  aquele dia de trabalho.

## Assumptions

- Feriados nacionais incluídos: Confraternização Universal, Carnaval (segunda e terça), Sexta-feira
  Santa, Tiradentes, Dia do Trabalho, Corpus Christi, Independência, Nossa Senhora Aparecida,
  Finados, Proclamação da República, Dia Nacional de Zumbi e da Consciência Negra e Natal. Carnaval e
  Corpus Christi são pontos facultativos na lei, mas entram por serem comuns; o responsável remove se
  não folgar.
- Feriados estaduais e municipais não são importados automaticamente; entram como regionais à mão.
- Feriado vale o dia inteiro (sem meio expediente).
- Feriados de empresa inteira já existentes como justificativa "Feriado" (012) não são convertidos.
- Não há aviso por e-mail ao cadastrar feriado.
