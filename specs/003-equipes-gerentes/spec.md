# Feature Specification: Equipes, gerentes de equipe e cargos sem ponto

**Feature Branch**: `003-equipes-gerentes`
**Created**: 2026-12-02
**Status**: Draft
**Input**: User description: "Melhorias: implemente uma opção no cargo que não precisa bater
ponto; implemente a opção de criar equipes dentro de uma empresa; a equipe poderá ter mais de um
gerente; os gerentes da equipe podem incluir e remover pessoas, convidar, aprovar marcações e
alterar cargos, mas apenas dentro daquela equipe; na tela principal, não deve aparecer o ponto
para cargos que não precisam bater ponto; na tela principal deve aparecer um resumo das equipes
que o usuário gerencia; na tela principal, caso o usuário gerencie apenas uma equipe, já aparece
o resumo dos colaboradores daquela equipe; clicando no colaborador, deve aparecer sua lista de
pontos, com filtro; tendo ponto e sendo gerente, deve aparecer uma tab com as duas opções na
tela principal."

## Contexto

Esta feature evolui o backend (001-pontua-backend-core) e o app PWA (002-pontua-frontend-pwa).
Hoje a empresa tem um **responsável** (papel administrativo único) e **gestores por cargo**
(supervisionam e aprovam marcações dos membros dos cargos atribuídos). Todo membro marca ponto e a
tela principal é sempre a tela de marcação.

Esta feature introduz:

1. **Cargo sem ponto**: cargos cujos membros não registram marcações (ex.: diretoria, sócios).
2. **Equipes**: agrupamentos de membros dentro de uma empresa, cada uma com um ou mais
   **gerentes de equipe**, que administram a própria equipe.
3. **Tela principal por papel**: marcação de ponto, visão de gerente ou as duas em abas.

## Clarifications

### Session 2026-12-02

- Q: O responsável com uma única equipe também abre direto nos colaboradores? → A: Sim. O grupo "Sem equipe" não conta como equipe e continua acessível por "Todas as equipes" (FR-022).
- Q: E quando a empresa não tem nenhuma equipe? → A: Todos os colaboradores são tratados como uma equipe só. O responsável abre direto no resumo de todos, com o título "Colaboradores" (FR-022).
- Q: Um membro pode pertencer a mais de uma equipe (FR-006)? → A: Sim. Um membro pode ser
  colaborador de várias equipes e gerente de várias equipes ao mesmo tempo, em qualquer
  combinação (ex.: gerente em uma e colaborador em outra; gerente e colaborador de várias).
- Q: O que acontece com os gestores por cargo da feature 001 (FR-027)? → A: Equipes substituem
  o modelo; as designações de gestor por cargo são descontinuadas e o responsável recria a
  supervisão por meio de equipes (sem conversão automática).

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Cargo que não bate ponto (Priority: P1)

O responsável marca, ao criar ou editar um cargo, a opção "Não registra ponto". Membros desse
cargo não marcam ponto, não aparecem como "sem marcação" nos painéis e não têm saldo de horas.
Na tela principal eles não veem a área de marcação.

**Why this priority**: é a mudança mais simples e independente e resolve um problema imediato:
sócios e diretores hoje aparecem como faltantes todos os dias.

**Independent Test**: criar o cargo "Diretoria" com "Não registra ponto", colocar um membro
nele e verificar que ele não consegue marcar ponto, não aparece como "sem marcação" no painel e
não vê a área de marcação na tela principal.

**Acceptance Scenarios**:

1. **Given** o responsável, **When** cria o cargo "Diretoria" com a opção "Não registra ponto",
   **Then** o cargo é salvo sem exigir jornada (períodos, dias e cargas horárias).
2. **Given** um membro de cargo sem ponto, **When** abre a tela principal, **Then** não vê a
   área de marcação de ponto (relógio, botão de marcar, jornada do dia).
3. **Given** um membro de cargo sem ponto, **When** tenta registrar uma marcação normal, manual
   ou offline por qualquer meio, **Then** a operação é recusada com mensagem clara.
4. **Given** um dia útil sem marcações, **When** o responsável ou um gerente consulta o painel
   de pendências, **Then** membros de cargo sem ponto não aparecem como "sem marcação".
5. **Given** um membro que muda de um cargo com ponto para um cargo sem ponto a partir de uma
   data, **When** se consulta seu histórico, **Then** as marcações anteriores continuam
   consultáveis e os dias a partir da data de vigência não geram horas previstas nem saldo.
6. **Given** um cargo com ponto e membros ativos, **When** o responsável ativa "Não registra
   ponto", **Then** a mudança vale a partir da data de vigência informada (padrão: hoje).

---

### User Story 2 - Criar equipes e designar gerentes (Priority: P1)

O responsável cria equipes na empresa (ex.: "Loja Centro", "Suporte"), dá um nome a cada uma,
inclui membros e designa um ou mais gerentes. Ele pode renomear, editar a composição e
excluir equipes.

**Why this priority**: é a base de toda a delegação; sem equipes não há gerentes nem a visão de
gerente na tela principal.

**Independent Test**: criar a equipe "Suporte", incluir três membros, designar dois deles como
gerentes e consultar a equipe com seus membros e gerentes.

**Acceptance Scenarios**:

1. **Given** o responsável, **When** cria a equipe "Suporte", **Then** ela aparece na lista de
   equipes da empresa, sem membros e sem gerentes.
2. **Given** a equipe "Suporte", **When** o responsável inclui membros ativos e designa dois
   deles como gerentes, **Then** a equipe mostra os membros e identifica os dois gerentes.
3. **Given** uma equipe com gerentes, **When** o responsável remove a designação de um gerente,
   **Then** ele perde imediatamente os poderes sobre a equipe.
4. **Given** uma equipe com membros, **When** o responsável a exclui, **Then** os membros
   saem dela e continuam na empresa e nas demais equipes, e os gerentes perdem os poderes
   sobre ela.
5. **Given** um membro que não é responsável, **When** tenta criar ou excluir uma equipe,
   **Then** a operação é negada.
6. **Given** um gerente, **When** consulta suas equipes, **Then** vê apenas as equipes que
   gerencia.

---

### User Story 3 - Gerente administra a própria equipe (Priority: P1)

O gerente de equipe inclui e remove pessoas da equipe, gera convites que colocam o convidado
diretamente na equipe, aprova e rejeita marcações dos colaboradores e altera o cargo deles —
sempre restrito à equipe que gerencia.

**Why this priority**: é o objetivo central da feature: tirar do responsável o trabalho do dia a
dia de cada equipe.

**Independent Test**: com um gerente da equipe "Suporte", incluir um membro da empresa sem
equipe, gerar um convite, aprovar uma marcação manual de um colaborador da equipe e trocar o
cargo de outro; em seguida tentar as mesmas ações em um membro de outra equipe e verificar que
são negadas.

**Acceptance Scenarios**:

1. **Given** um gerente da equipe "Suporte", **When** inclui na equipe um membro ativo da
   empresa, **Then** ele passa a fazer parte da equipe.
2. **Given** um gerente, **When** inclui um membro que já pertence a outra equipe, **Then** ele
   passa a fazer parte das duas equipes, sem sair da anterior.
3. **Given** um gerente, **When** remove um colaborador da sua equipe, **Then** o colaborador
   sai apenas dessa equipe e continua membro ativo da empresa e das demais equipes de que
   participa.
4. **Given** um gerente, **When** gera um convite escolhendo um cargo, **Then** quem aceita vira
   membro ativo da empresa já na equipe do gerente, com o cargo do convite.
5. **Given** um gerente, **When** lista os convites, **Then** vê e pode revogar apenas os
   convites da sua equipe.
6. **Given** uma marcação pendente de um colaborador da equipe, **When** o gerente a aprova ou
   rejeita, **Then** o status muda e a ação fica registrada com autor e data.
7. **Given** um gerente, **When** tenta aprovar uma marcação própria ou de um membro que não é
   colaborador de nenhuma equipe que ele gerencia, **Then** a operação é negada.
7a. **Given** um colaborador das equipes "Suporte" e "Vendas", **When** ele tem uma marcação
    pendente, **Then** ela aparece nos resumos das duas equipes e pode ser aprovada por
    qualquer gerente de qualquer uma delas; após a primeira decisão, some como pendente em
    ambas.
8. **Given** um colaborador da equipe, **When** o gerente troca seu cargo por outro cargo
   existente da empresa, informando a data de vigência, **Then** o novo cargo e sua jornada
   valem a partir dessa data.
9. **Given** um gerente, **When** tenta criar, editar ou excluir cargos, alterar a empresa,
   desativar membros, designar gerentes ou transferir a responsabilidade, **Then** a operação
   é negada.
10. **Given** um gerente, **When** tenta alterar o cargo do responsável da empresa ou de outro
    gerente da mesma equipe, **Then** a operação é negada.

---

### User Story 4 - Tela principal do gerente com resumo das equipes (Priority: P2)

Ao abrir o app, quem gerencia equipes vê um resumo das equipes que gerencia: por equipe, a
quantidade de colaboradores, quantos estão sem marcação no dia útil e quantas marcações estão
pendentes de aprovação. Ao tocar numa equipe, vê o resumo dos colaboradores dela. Se gerencia
apenas uma equipe, a tela já abre direto no resumo dos colaboradores.

**Why this priority**: dá ao gerente a visão do dia sem navegar, mas depende das equipes (US2)
e dos poderes do gerente (US3).

**Independent Test**: com um usuário gerente de duas equipes, abrir o app e ver os cartões das
duas equipes com os contadores; tocar numa delas e ver os colaboradores. Depois remover uma das
equipes do gerente e verificar que o app abre direto nos colaboradores da equipe restante.

**Acceptance Scenarios**:

1. **Given** um gerente de duas ou mais equipes, **When** abre a tela principal, **Then** vê um
   resumo por equipe com nome, total de colaboradores, colaboradores sem marcação hoje e
   marcações pendentes.
2. **Given** um gerente de duas ou mais equipes, **When** toca numa equipe, **Then** vê o
   resumo dos colaboradores dessa equipe.
3. **Given** um gerente de exatamente uma equipe, ou o responsável de uma empresa com exatamente
   uma equipe, **When** abre a tela principal, **Then** vê diretamente o resumo dos
   colaboradores dessa equipe, sem passar pela lista de equipes.
4. **Given** o resumo de colaboradores, **When** é exibido, **Then** cada colaborador mostra
   nome, cargo, situação do dia (em jornada, sem marcação, completo, folga ou "não registra
   ponto") e quantidade de marcações pendentes.
5. **Given** o responsável da empresa, **When** abre a tela principal, **Then** vê o resumo de
   todas as equipes da empresa, mais um grupo "Sem equipe" quando houver membros sem equipe.

---

### User Story 5 - Lista de pontos do colaborador com filtro (Priority: P2)

No resumo da equipe, o gerente toca num colaborador e vê a lista de marcações dele, dia a dia,
com status e horas, podendo filtrar por mês, por data específica ou por intervalo de datas e
por situação (todas, pendentes, manuais). A partir dessa lista ele aprova ou rejeita as
marcações pendentes.

**Why this priority**: completa a visão do gerente; sem ela o resumo só aponta problemas, sem
permitir agir.

**Independent Test**: tocar num colaborador com uma marcação manual pendente, filtrar pelo mês
anterior e depois por pendentes, aprovar a marcação e ver a lista atualizar.

**Acceptance Scenarios**:

1. **Given** o resumo da equipe, **When** o gerente toca num colaborador, **Then** vê a lista de
   marcações do mês corrente, agrupada por dia, com período, horário, tipo, status, horas
   trabalhadas, previstas e saldo.
2. **Given** a lista do colaborador, **When** o gerente filtra por mês, data específica ou
   intervalo, **Then** a lista e os totais refletem o período escolhido.
3. **Given** a lista do colaborador, **When** o gerente filtra por "pendentes", **Then** vê só
   os dias com marcações pendentes.
4. **Given** uma marcação pendente na lista, **When** o gerente a aprova ou rejeita (com motivo
   opcional), **Then** a lista e o resumo da equipe atualizam.
5. **Given** um colaborador de cargo sem ponto, **When** o gerente toca nele, **Then** vê a
   indicação "não registra ponto" e, se houver, as marcações de períodos anteriores à mudança de
   cargo.

---

### User Story 6 - Abas "Meu ponto" e "Equipes" (Priority: P2)

Quem marca ponto e também gerencia equipes (ou é o responsável) vê na tela principal duas abas:
"Meu ponto", com a marcação de ponto de sempre, e "Equipes", com a visão de gerente. Quem só
marca ponto vê apenas a marcação; quem só gerencia (cargo sem ponto) vê apenas a visão de
gerente.

**Why this priority**: organiza a tela principal para quem acumula os dois papéis; depende de
US1 e US4.

**Independent Test**: com um gerente de cargo com ponto, abrir o app, ver as duas abas, marcar
ponto em "Meu ponto" e ver o resumo em "Equipes"; trocar o cargo dele para um cargo sem ponto e
ver só a visão de gerente, sem abas.

**Acceptance Scenarios**:

1. **Given** um usuário de cargo com ponto que gerencia ao menos uma equipe, **When** abre a
   tela principal, **Then** vê as abas "Meu ponto" e "Equipes", com "Meu ponto" selecionada.
2. **Given** um usuário de cargo com ponto que não gerencia equipes, **When** abre a tela
   principal, **Then** vê apenas a marcação de ponto, sem abas.
3. **Given** um usuário de cargo sem ponto que gerencia equipes, **When** abre a tela principal,
   **Then** vê apenas a visão de gerente, sem abas.
4. **Given** um usuário de cargo sem ponto que não gerencia nenhuma equipe nem é o responsável,
   **When** abre a tela principal, **Then** vê uma mensagem informando que seu cargo não
   registra ponto e o acesso às demais áreas permitidas.
5. **Given** um usuário com as duas abas, **When** troca de aba e volta, **Then** o estado de
   cada aba (filtros, equipe aberta) é preservado durante a sessão.

---

### Edge Cases

- Gerente que também é colaborador da equipe que gerencia: suas próprias marcações são
  aprovadas pelo responsável ou por outro gerente da mesma equipe, nunca por ele mesmo.
- Equipe com um único gerente que é removido, desativado ou transferido: a equipe fica sem
  gerente e só o responsável administra até nova designação.
- Membro desativado: sai automaticamente da equipe e perde qualquer designação de gerente.
- Gerente que é colaborador de outra equipe: gerencia uma equipe e é colaborador de outra; as
  marcações dele são aprovadas pelos gerentes das equipes de que é colaborador (nunca por ele
  mesmo) ou pelo responsável.
- Gerente e colaborador da mesma equipe: pode ver as próprias marcações no resumo, mas não as
  aprova; outro gerente da equipe ou o responsável aprova.
- Membro em várias equipes com gerentes diferentes: qualquer gerente de uma dessas equipes pode
  trocar o cargo dele; vale a última alteração, e o histórico de cargos registra autor e data.
- Duas decisões simultâneas sobre a mesma marcação (gerentes de equipes diferentes): vale a
  primeira; a segunda recebe a informação de que a marcação já foi decidida.
- Convite gerado por gerente que depois perde a gerência: o convite continua válido até expirar
  ou ser revogado, e o convidado entra na equipe do convite.
- Convite de equipe excluída: o convite é revogado automaticamente com a exclusão da equipe.
- Membro que aceita convite de equipe e já é membro ativo da empresa: a operação é recusada
  como hoje; se estiver inativo, é reativado no cargo e na equipe do convite.
- Cargo sem ponto com marcações manuais pendentes de antes da mudança: continuam aprováveis.
- Marcação offline enviada depois que o cargo virou "sem ponto": é aceita se o horário do
  aparelho for anterior à data de vigência da mudança; caso contrário, é recusada.
- Transferência de responsabilidade para um gerente: ele mantém as gerências (o responsável já
  administra todas as equipes).
- Resumo de equipe com muitos colaboradores (ex.: 100): a lista continua fluida e permite busca
  por nome.

## Requirements *(mandatory)*

### Functional Requirements

**Cargo sem ponto**

- **FR-001**: O cargo MUST ter a opção "Não registra ponto"; quando ativa, a jornada (dias,
  períodos e cargas horárias) deixa de ser obrigatória.
- **FR-002**: O sistema MUST recusar marcações normais, manuais e offline de membros cujo cargo
  vigente na data da marcação não registra ponto.
- **FR-003**: Membros de cargo sem ponto MUST NOT aparecer como "sem marcação" nos painéis e
  MUST NOT gerar horas previstas nem saldo nos resumos, nos dias em que esse cargo estiver
  vigente.
- **FR-004**: A ativação ou desativação de "Não registra ponto" num cargo, e a troca de um
  membro para um cargo com essa opção, MUST valer a partir da data de vigência informada
  (padrão: hoje), preservando os dias anteriores.

**Equipes**

- **FR-005**: O responsável MUST poder criar, renomear, listar e excluir equipes da empresa; o
  nome da equipe MUST ser único dentro da empresa.
- **FR-006**: Um membro ativo MUST poder ser colaborador de zero, uma ou várias equipes e,
  independentemente disso, gerente de zero, uma ou várias equipes; pode ser gerente e
  colaborador da mesma equipe.
- **FR-007**: O responsável MUST poder incluir e remover membros de qualquer equipe.
- **FR-008**: O responsável MUST poder designar um ou mais membros ativos como gerentes de cada
  equipe e remover essas designações; um membro pode gerenciar várias equipes, e o gerente não
  precisa ser colaborador da equipe que gerencia.
- **FR-009**: A exclusão de uma equipe MUST desfazer os vínculos de colaborador dela (os membros
  continuam na empresa e nas demais equipes), remover as
  designações de gerente dela e revogar os convites ativos vinculados a ela.
- **FR-010**: A desativação de um membro MUST removê-lo de todas as equipes e de todas as
  gerências.

**Poderes do gerente de equipe**

- **FR-011**: O gerente MUST poder incluir na sua equipe qualquer membro ativo da empresa
  (inclusive quem já pertence a outras equipes) e remover colaboradores da sua equipe; a
  remoção vale apenas para essa equipe.
- **FR-012**: O gerente MUST poder gerar convites vinculados à sua equipe e a um cargo existente
  da empresa, e listar e revogar apenas os convites da sua equipe; quem aceita entra na empresa
  já na equipe e no cargo do convite.
- **FR-013**: O gerente MUST poder aprovar e rejeitar marcações pendentes de qualquer
  colaborador de qualquer equipe que ele gerencia, exceto as próprias; uma marcação de quem
  está em várias equipes pode ser decidida por qualquer gerente dessas equipes, e a primeira
  decisão é a que vale.
- **FR-014**: O gerente MUST poder alterar o cargo dos colaboradores da sua equipe para
  qualquer cargo existente da empresa, com data de vigência; MUST NOT alterar o próprio cargo,
  o do responsável nem o de quem também é gerente da mesma equipe.
- **FR-015**: O gerente MUST poder consultar o histórico de marcações e o resumo de horas dos
  colaboradores da sua equipe, e o painel de pendências restrito à sua equipe.
- **FR-016**: O gerente MUST NOT acessar dados nem executar ações sobre membros fora das equipes
  que gerencia, nem operações administrativas da empresa (dados da empresa, cargos e jornadas,
  desativação de membros, designação de gerentes, criação/exclusão de equipes e
  transferência de responsabilidade).
- **FR-017**: Toda ação do gerente (inclusão, remoção, convite, aprovação, rejeição, troca de
  cargo) MUST registrar quem fez e quando.

**Tela principal**

- **FR-018**: A tela principal MUST mostrar a área de marcação de ponto apenas para membros cujo
  cargo vigente registra ponto.
- **FR-019**: A tela principal MUST mostrar a visão de gerente para quem gerencia ao menos uma
  equipe e para o responsável.
- **FR-020**: Quando o usuário tem marcação de ponto e visão de gerente, a tela principal MUST
  apresentar as duas em abas ("Meu ponto" e "Equipes"), com "Meu ponto" selecionada ao abrir.
- **FR-021**: A visão de gerente MUST listar as equipes gerenciadas com nome, total de
  colaboradores, colaboradores sem marcação no dia e marcações pendentes; para o responsável,
  MUST listar todas as equipes e um grupo "Sem equipe" quando houver.
- **FR-022**: Quando há exatamente uma equipe visível para o usuário, a visão de equipes MUST
  abrir diretamente no resumo dos colaboradores dessa equipe. Para o gerente, essa é a equipe
  que ele gerencia. Para o responsável, é a única equipe da empresa.
  O grupo "Sem equipe" não conta. O responsável continua chegando a ele pelo botão "Todas as
  equipes" no topo do resumo, que só aparece quando o grupo existe.
  Quando a empresa não tem nenhuma equipe cadastrada, a visão de equipes do responsável MUST
  tratar todos os membros ativos como uma única equipe. Ela abre direto no resumo de todos os
  colaboradores, com o título "Colaboradores", sem lista de cartões e sem o botão "Todas as
  equipes".
- **FR-023**: O resumo de colaboradores MUST mostrar, por colaborador, nome, cargo, situação do
  dia (em jornada, sem marcação, completo, folga ou "não registra ponto") e quantidade de
  marcações pendentes, com busca por nome.
- **FR-024**: Ao selecionar um colaborador, o sistema MUST exibir sua lista de marcações agrupada
  por dia, com período, horário, tipo, status, horas trabalhadas, previstas e saldo, e os totais
  do período.
- **FR-025**: A lista de marcações do colaborador MUST aceitar filtro por mês, data específica e
  intervalo de datas (padrão: mês corrente) e por situação (todas, pendentes, manuais), e
  permitir aprovar ou rejeitar marcações pendentes diretamente nela.
- **FR-026**: Membros de cargo sem ponto que não gerenciam equipes nem são o responsável MUST ver
  na tela principal uma mensagem informando que seu cargo não registra ponto.

**Modelo de supervisão**

- **FR-027**: As equipes com gerentes MUST substituir o modelo atual de gestor por cargo: a
  supervisão e a aprovação de marcações passam a ser feitas pelo responsável e pelos gerentes de
  equipe. As designações de gestor por cargo existentes MUST ser descontinuadas, e o
  responsável MUST ser avisado para recriar a supervisão por meio de equipes; não há conversão
  automática de gestores em gerentes.

### Key Entities

- **Cargo** *(alterado)*: ganha a indicação "registra ponto" (sim/não), com vigência; quando
  "não", a jornada é opcional.
- **Equipe**: agrupamento de membros dentro de uma empresa, com nome único na empresa, data de
  criação e autor.
- **Gerente de equipe**: vínculo entre um membro ativo e uma equipe que ele gerencia, com data e
  autor da designação. Uma equipe pode ter vários gerentes; um membro pode gerenciar várias
  equipes.
- **Membro** *(alterado)*: pode ser colaborador de várias equipes e gerente de várias equipes;
  perde a indicação de gestor por cargo.
- **Colaborador de equipe**: vínculo entre um membro ativo e uma equipe da qual ele faz parte,
  com data e autor da inclusão. Um membro pode ter vários vínculos (um por equipe).
- **Convite** *(alterado)*: passa a poder ser vinculado a uma equipe, além do cargo; registra se
  foi gerado pelo responsável ou por um gerente.
- **Atribuição de gestor por cargo** *(removida)*: substituída por gerente de equipe.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Um gerente consegue, a partir da tela principal, identificar quem da sua equipe
  está sem marcação hoje em até 5 segundos, sem navegar para outra tela (equipe única) ou com
  um toque (várias equipes).
- **SC-002**: Um gerente consegue abrir a lista de pontos de um colaborador, filtrar o mês
  anterior e aprovar uma marcação pendente em menos de 1 minuto.
- **SC-003**: 100% das tentativas de um gerente de agir sobre membros fora das equipes que
  gerencia, ou sobre as próprias marcações, são negadas.
- **SC-004**: 0 membros de cargo sem ponto aparecem como "sem marcação" ou com saldo negativo
  nos painéis e resumos.
- **SC-005**: Membros de cargo sem ponto nunca veem a área de marcação na tela principal.
- **SC-006**: O resumo de uma equipe com 100 colaboradores aparece em menos de 2 segundos numa
  conexão móvel comum.
- **SC-007**: O volume de aprovações feitas pelo responsável cai, porque a maioria passa a ser
  feita pelos gerentes de equipe nas empresas que adotarem equipes.

## Assumptions

- Esta feature altera as features 001 (backend) e 002 (app PWA) já existentes; as regras não
  citadas aqui continuam valendo.
- O responsável continua sendo o único papel administrativo da empresa e tem todos os poderes de
  gerente sobre todas as equipes.
- "Incluir pessoas" significa colocar na equipe um membro já existente da empresa; pessoas de
  fora entram por convite.
- "Remover pessoas" tira o colaborador da equipe, mas não o desativa da empresa; desativar
  continua exclusivo do responsável.
- "Alterar cargos" significa trocar o cargo de um colaborador entre os cargos já existentes; o
  gerente não cria nem edita cargos e jornadas.
- O gerente não define jornada individual de colaboradores; isso continua com o responsável.
- O status do dia no resumo usa o dia corrente no fuso da empresa.
- A visão de gerente funciona apenas online; sem conexão, mostra os últimos dados em cache com a
  indicação de desatualizado, seguindo o padrão de leitura offline do app.
- Notificações de pendências para gerentes continuam fora de escopo.
