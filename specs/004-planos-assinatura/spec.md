# Feature Specification: Planos de assinatura

**Feature Branch**: `004-planos-assinatura`
**Created**: 2026-12-02
**Status**: Draft
**Input**: User description (adendo 2026-12-02: "Adicione também um limite de cargos por plano:
Plano Grátis = 3 cargos, Plano Equipe = 10 cargos, Plano Empresa = 25 cargos, Plano Ilimitado =
cargos ilimitados"): "Planos de assinatura por empresa para monetizar o Pontua. Grátis:
R$ 0, não pode criar equipes, até 10 colaboradores. Equipe: R$ 39,90/mês ou R$ 399,00/ano, até 5
equipes e 30 colaboradores. Empresa: R$ 99,90/mês ou R$ 959,00/ano, até 15 equipes e 100
colaboradores. Ilimitado: R$ 249,90/mês ou R$ 2.249,00/ano, equipes e colaboradores ilimitados.
Quanto maior o plano, maior o desconto. O pagamento real fica para outra spec; nesta, o pagamento
é simulado. Ao atingir o limite, o sistema não deixa cadastrar e exibe link para upgrade. Para
baixar de plano, a empresa precisa antes desativar equipes e colaboradores. Empresas existentes
entram no plano Grátis."

## Contexto

Esta feature evolui o backend (001), o app PWA (002) e as equipes (003). Hoje qualquer empresa
cadastra quantos membros e equipes quiser, sem custo. Esta feature introduz:

1. **Plano da empresa**: toda empresa tem exatamente um plano vigente, com limites de equipes e
   de colaboradores.
2. **Bloqueio por limite**: cadastros que ultrapassariam o limite são recusados com um convite
   para trocar de plano.
3. **Troca de plano**: o responsável escolhe plano e periodicidade (mensal ou anual) e confirma
   um pagamento **simulado**. A cobrança real (meio de pagamento, recorrência, inadimplência) é
   outra feature e substituirá a simulação sem mudar as regras de plano desta.

## Catálogo de planos

| Plano | Equipes | Colaboradores | Cargos | Mensal | Anual | Desconto anual |
|---|---|---|---|---|---|---|
| **Grátis** | 0 (não cria equipes) | 10 | 3 | R$ 0 | R$ 0 | — |
| **Equipe** | 5 | 30 | 10 | R$ 39,90 | R$ 399,00 | 16,7% |
| **Empresa** | 15 | 100 | 25 | R$ 99,90 | R$ 959,00 | 20% |
| **Ilimitado** | ilimitado | ilimitado | ilimitado | R$ 249,90 | R$ 2.249,00 | 25% |

Ordem dos planos (do menor para o maior): Grátis < Equipe < Empresa < Ilimitado. O preço por
colaborador cai a cada plano (R$ 1,33 → R$ 1,00 → menor ainda no Ilimitado), e o desconto do
pagamento anual também cresce com o plano.

## Clarifications

### Session 2026-12-02

- Q: O que acontece com empresas existentes acima do limite do Grátis na migração? → A: Hoje a
  produção tem uma única empresa, sem equipes e com 2 colaboradores, que cabe no Grátis. A regra
  geral da US4 se mantém (o que existe continua funcionando; só novos cadastros são bloqueados),
  sem prazo de tolerância nem plano promocional.
- Q: O responsável conta no limite de colaboradores? → A: Sim. Contam todos os membros ativos,
  inclusive o responsável, os gerentes e os membros de cargo sem ponto (FR-005); no Grátis são o
  responsável + 9 pessoas.
- Q: Quando o downgrade passa a valer? → A: No fim do período já pago (agendado); até lá vale o
  plano atual com cadastros limitados ao plano de destino; o responsável pode cancelar, e um
  upgrade cancela o agendamento (FR-017, FR-017a, FR-017b, FR-019).
- Q: Convites pendentes ocupam vaga no limite? → A: Sim. Gerar convite e reativar membro exigem
  colaboradores + convites pendentes < limite; revogar ou expirar libera a vaga; o aceite confere
  o limite de novo (FR-008).
- Q: O pagamento simulado fica ativo em produção? → A: Sim. Aprova sempre em todos os ambientes,
  inclusive produção, até a feature de pagamento real; a tela avisa que não há cobrança (FR-023).
- Q: (adendo) Como a empresa reduz cargos para caber num plano menor, se cargos com histórico não
  podem ser excluídos? → A: Arquivar cargo sem membros ativos (não conta no limite, mantém o
  histórico; pode desarquivar se houver vaga) e excluir cargo que nunca teve colaborador, mesmo
  com convites (FR-006a, FR-006b, FR-006c).

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Limites do plano são respeitados (Priority: P1)

Toda empresa tem um plano. Quando o responsável ou um gerente tenta cadastrar algo que
ultrapassaria o limite (criar equipe, criar cargo, convidar colaborador, aceitar convite, reativar
membro), o
sistema recusa, explica qual limite foi atingido e mostra o link "Fazer upgrade".

**Why this priority**: sem limites não há o que vender; é a base da monetização e vale mesmo
antes de existir a tela de troca de plano (todas as empresas ficam no Grátis).

**Independent Test**: com uma empresa no plano Grátis e 10 membros ativos, tentar criar uma
equipe e gerar um convite; as duas ações são recusadas com a mensagem do limite e o link de
upgrade.

**Acceptance Scenarios**:

1. **Given** uma empresa no plano Grátis, **When** o responsável tenta criar uma equipe,
   **Then** a criação é recusada com "Seu plano não permite criar equipes" e o link "Fazer
   upgrade".
2. **Given** uma empresa no plano Equipe com 5 equipes, **When** o responsável tenta criar a
   6ª, **Then** a criação é recusada com "Seu plano permite até 5 equipes" e o link de upgrade.
3. **Given** uma empresa no plano Grátis com 10 colaboradores, ou com 8 colaboradores e 2
   convites pendentes, **When** o
   responsável ou um gerente tenta gerar um convite, **Then** o convite não é criado e a tela
   mostra o limite e o link de upgrade (para o gerente, a mensagem orienta a falar com o
   responsável).
4. **Given** um convite pendente e a empresa que depois ficou sem vaga por outro motivo (ex.:
   troca para baixo agendada),
   **When** a pessoa tenta aceitar, **Then** o aceite é recusado com uma mensagem que orienta a
   falar com o responsável da empresa, e o convite continua válido até expirar.
5. **Given** uma empresa no limite de colaboradores, **When** o responsável tenta reativar um
   membro desativado, **Then** a reativação é recusada com o limite e o link de upgrade.
6. **Given** uma empresa no plano Ilimitado, **When** cria equipes e convites, **Then** nenhum
   limite é aplicado.
7. **Given** a empresa abaixo do limite, **When** o responsável abre a gestão de membros ou de
   equipes, **Then** vê o uso atual (ex.: "8 de 10 colaboradores", "3 de 5 equipes").
8. **Given** uma empresa no plano Grátis com 3 cargos, **When** o responsável tenta criar o 4º,
   **Then** a criação é recusada com "Seu plano permite até 3 cargos" e o link "Fazer upgrade";
   a tela de cargos mostra "3 de 3 cargos".
9. **Given** a mesma empresa, **When** o responsável edita o nome ou a jornada de um cargo
   existente, **Then** a edição é aceita.

---

### User Story 2 - Fazer upgrade (Priority: P1)

O responsável abre "Plano" (pela área da empresa ou pelo link "Fazer upgrade"), vê os quatro
planos com limites e preços mensal e anual, escolhe um plano maior e a periodicidade, confirma o
pagamento simulado e passa a ter os novos limites na hora.

**Why this priority**: é a forma de a empresa sair do bloqueio e de o produto gerar receita.

**Independent Test**: no plano Grátis, escolher Equipe anual, confirmar o pagamento simulado e
criar uma equipe em seguida.

**Acceptance Scenarios**:

1. **Given** o responsável no plano Grátis, **When** abre "Plano", **Then** vê os 4 planos, com
   o atual destacado, os limites, o preço mensal, o preço anual e o desconto anual de cada um.
2. **Given** o responsável, **When** escolhe Equipe, periodicidade anual e confirma o pagamento
   simulado aprovado, **Then** o plano passa a ser Equipe anual imediatamente, com vigência de
   12 meses, e a criação de equipes fica liberada.
3. **Given** o pagamento simulado recusado, **When** o responsável confirma, **Then** o plano
   não muda e aparece "Pagamento não aprovado. Tente novamente.".
4. **Given** o responsável no plano Equipe mensal, **When** troca para Equipe anual, **Then** a
   troca é aceita como mudança de periodicidade e cobrada pelo pagamento simulado.
5. **Given** um membro que não é o responsável, **When** clica no link "Fazer upgrade" ou abre a
   página de plano, **Then** vê os planos sem poder trocar e uma orientação para falar com o
   responsável.

---

### User Story 3 - Baixar de plano (Priority: P2)

O responsável escolhe um plano menor. Se a empresa já cabe nos limites do plano de destino, a
troca é agendada para o fim do período já pago; até lá a empresa segue no plano atual. Se não cabe, o sistema recusa e mostra exatamente quanto falta reduzir (equipes e
colaboradores), com atalhos para a gestão de equipes e de membros.

**Why this priority**: necessário para que o cliente possa reduzir o custo sem perder dados por
surpresa; menos frequente que o upgrade.

**Independent Test**: no plano Empresa com 7 equipes e 40 colaboradores, tentar baixar para
Equipe; o sistema informa "Exclua 2 equipes e desative 10 colaboradores"; depois de reduzir, a
troca é agendada para o fim do período pago.

**Acceptance Scenarios**:

1. **Given** a empresa no plano Empresa com 7 equipes e 40 colaboradores, **When** o responsável
   escolhe Equipe, **Then** a troca é recusada e a tela mostra "Exclua 2 equipes e desative 10
   colaboradores para mudar para o plano Equipe", com links para Equipes e Membros.
2. **Given** a mesma empresa depois de ficar com 5 equipes e 30 colaboradores, **When** o
   responsável escolhe Equipe, **Then** a troca é agendada para o fim da vigência atual, a página
   "Plano" mostra "Muda para Equipe em DD/MM/AAAA" e, até essa data, o plano Empresa continua
   valendo.
5. **Given** uma troca para baixo agendada, **When** alguém tenta cadastrar algo que
   ultrapassaria o limite do plano de destino (ex.: a 6ª equipe para quem vai para Equipe),
   **Then** o cadastro é recusado com a explicação de que a troca agendada não permite.
6. **Given** uma troca para baixo agendada, **When** o responsável cancela o agendamento,
   **Then** a empresa segue no plano atual, renovando normalmente.
7. **Given** uma troca para baixo agendada, **When** chega o fim da vigência, **Then** o plano
   de destino passa a valer, sem pagamento simulado se for o Grátis e com o pagamento simulado do
   novo plano nos demais casos.
8. **Given** uma troca para baixo agendada, **When** o responsável faz um upgrade, **Then** o
   agendamento é cancelado e o upgrade vale na hora.
9. **Given** a empresa no plano Equipe com 0 equipes, 8 colaboradores e 6 cargos, **When** o
   responsável escolhe Grátis, **Then** a troca é recusada com "Exclua ou arquive 3 cargos para
   mudar para o plano Grátis" e um atalho para Cargos.
10. **Given** um cargo sem membros ativos que já teve colaboradores, **When** o responsável o
    arquiva, **Then** ele deixa de contar no limite, some da lista de cargos ativos e da escolha
    de cargo, e o histórico dos ex-membros continua mostrando o nome do cargo.
11. **Given** um cargo que nunca teve colaboradores, **When** o responsável o exclui, **Then** a
    exclusão é aceita mesmo que existam convites do cargo, que são revogados e removidos.
3. **Given** a empresa no plano Equipe com 1 equipe e 8 colaboradores, **When** escolhe Grátis,
   **Then** a troca é recusada até a equipe ser excluída.
4. **Given** uma troca para baixo efetivada, **When** termina, **Then** nenhuma equipe, membro ou
   marcação é desativado automaticamente pelo sistema.

---

### User Story 4 - Empresas existentes e novas começam no Grátis (Priority: P1)

Na entrada desta feature, toda empresa existente passa ao plano Grátis. Empresas criadas depois
também começam no Grátis. Quem já tem mais equipes ou colaboradores do que o Grátis permite
continua funcionando normalmente, mas não consegue cadastrar mais nada até fazer upgrade ou
reduzir.

**Why this priority**: define o estado inicial de todas as empresas e evita quebrar quem já usa o
produto.

**Independent Test**: uma empresa existente com 2 equipes e 15 membros, depois da migração,
continua marcando ponto e aprovando marcações nas equipes existentes, mas não cria equipe nem
convite, e vê um aviso de que está acima do limite do plano.

**Acceptance Scenarios**:

1. **Given** empresas existentes, **When** a feature entra em produção, **Then** todas ficam no
   plano Grátis, sem vencimento.
2. **Given** uma nova empresa criada, **When** é criada, **Then** começa no plano Grátis.
3. **Given** uma empresa no Grátis com 2 equipes e 15 membros ativos, **When** seus membros usam o
   app, **Then** marcação de ponto, aprovações, visão das equipes e gestão das equipes existentes
   (incluir/remover colaboradores já da empresa, trocar gerentes) continuam funcionando.
4. **Given** a mesma empresa, **When** o responsável abre a área da empresa, **Then** vê um aviso
   "Sua empresa está acima do limite do plano Grátis" com o uso atual e o link de upgrade.

---

### Edge Cases

- **Limite exato**: com 30 colaboradores no plano Equipe (limite 30), o 31º é recusado; com 29,
  um convite ainda pode ser gerado.
- **Convites pendentes ocupam vaga**: com 9 de 10 colaboradores, só 1 convite pode ser gerado.
  Revogar ou deixar expirar o convite libera a vaga. O aceite confere o limite de novo, por
  segurança.
- **Aceite concorrente**: duas pessoas aceitando convites ao mesmo tempo para a última vaga — só
  uma entra; a outra recebe a recusa por limite.
- **Membro desativado** não conta no limite; reativá-lo conta e pode ser recusado.
- **Equipe excluída** não conta no limite de equipes.
- **Cargos**: a empresa nasce com 1 cargo (o do responsável), então no Grátis cabem mais 2. Todo
  cargo existente conta, inclusive cargos sem membros e cargos que não registram ponto (003).
- **Cargo excluído ou arquivado** não conta no limite de cargos (FR-006b, FR-006c).
- **Cargo com ex-membros** (alguém já esteve nele, mesmo que hoje não esteja): não pode ser
  excluído, só arquivado, para não perder o histórico de marcações e jornadas.
- **Cargo com convites, mas sem nenhum membro**: pode ser excluído; os convites desse cargo são
  revogados e removidos junto.
- **Desarquivar no limite**: recusado com a mensagem do limite de cargos e o link de upgrade.
- **Responsável e gerentes contam** como colaboradores (são membros ativos da empresa).
- **Membro que não registra ponto** (cargo sem ponto, 003) também conta como colaborador.
- **Empresa acima do limite** (migração): nada é bloqueado além de
  novos cadastros; o aviso de limite excedido fica visível ao responsável.
- **Downgrade para o Grátis com equipes**: exige excluir todas as equipes.
- **Mesmo plano e mesma periodicidade**: a opção aparece como "Plano atual", sem ação.
- **Vencimento**: ao fim da vigência de um plano pago, a renovação é simulada como aprovada; o
  tratamento de falta de pagamento fica para a feature de pagamento.
- **Offline (PWA)**: a tela de plano exige conexão; cadastros bloqueados offline já não existiam.
- **Nova empresa pelo mesmo usuário**: cada empresa tem plano próprio, começando no Grátis.

## Requirements *(mandatory)*

### Functional Requirements

**Planos e vínculo com a empresa**

- **FR-001**: O sistema MUST oferecer exatamente os 4 planos do Catálogo de planos, com os
  limites, preços mensal e anual e a ordem definidos lá.
- **FR-002**: Toda empresa MUST ter exatamente um plano vigente, com periodicidade (mensal ou
  anual, exceto o Grátis, que não tem periodicidade), data de início e, nos planos pagos, data de
  fim da vigência.
- **FR-003**: Empresas existentes MUST passar ao plano Grátis na entrada da feature; empresas
  novas MUST começar no Grátis.
- **FR-004**: O sistema MUST guardar o histórico de trocas de plano da empresa (plano anterior,
  plano novo, periodicidade, quem trocou, quando e o resultado do pagamento simulado).

**Limites**

- **FR-005**: Colaboradores, para fins de limite, são todos os membros **ativos** da empresa,
  incluindo o responsável, os gerentes e os membros de cargo sem ponto (no Grátis: o responsável
  + 9 pessoas).
- **FR-006**: Equipes, para fins de limite, são as equipes não excluídas da empresa.
- **FR-006a**: Cargos, para fins de limite, são os cargos **não arquivados** da empresa (com ou
  sem membros, registrando ponto ou não).
- **FR-006b**: O responsável MUST poder **excluir** um cargo que nunca teve nenhum colaborador
  (nenhum membro, ativo ou desativado, esteve nele em nenhuma data). Convites desse cargo são
  revogados e removidos junto. Cargo que já teve colaborador MUST NOT ser excluído; a tela
  oferece arquivar.
- **FR-006c**: O responsável MUST poder **arquivar** um cargo sem membros ativos. O cargo
  arquivado não conta no limite, não aparece na lista de cargos ativos nem na escolha de cargo
  (convites, troca de cargo), e mantém todo o histórico (jornadas, marcações e vínculos
  passados continuam exibidos com o nome do cargo). Convites ativos do cargo são revogados ao
  arquivar. O responsável MUST poder **desarquivar**, o que conta no limite (recusado se não
  houver vaga).
- **FR-007a**: O sistema MUST recusar a criação de cargo quando o número de cargos for igual ou
  maior que o limite do plano. Editar nome, jornada ou a opção "não registra ponto" de um cargo
  existente MUST continuar permitido.
- **FR-007**: O sistema MUST recusar a criação de equipe quando o número de equipes for igual ou
  maior que o limite do plano (no Grátis, sempre).
- **FR-008**: Convites pendentes (não aceitos, não revogados, não expirados) MUST ocupar vaga.
  O sistema MUST recusar gerar convite e reativar membro quando colaboradores + convites
  pendentes for igual ou maior que o limite do plano, e MUST recusar aceitar convite quando os
  colaboradores, sem contar o próprio convite, já ocuparem o limite. O uso exibido ao responsável
  MUST mostrar os convites pendentes à parte (ex.: "8 de 10 colaboradores · 2 convites
  pendentes").
- **FR-009**: Toda recusa por limite MUST informar qual limite foi atingido (equipes, cargos ou
  colaboradores), o limite do plano atual e oferecer o link "Fazer upgrade" para quem pode trocar
  o plano; para os demais, a orientação de falar com o responsável.
- **FR-010**: O limite MUST ser checado no momento da ação, inclusive em ações concorrentes, de
  forma que a empresa nunca ultrapasse o limite por cadastros novos.
- **FR-011**: Ações que não aumentam equipes, cargos nem colaboradores (marcar ponto, editar ou
  excluir cargo, aprovar, incluir
  na equipe quem já é membro, remover, trocar gerente, trocar cargo, desativar) MUST continuar
  permitidas mesmo com a empresa acima do limite.
- **FR-012**: O responsável MUST ver o uso atual frente aos limites ("X de Y colaboradores",
  "X de Y equipes", "X de Y cargos"; "ilimitado" no plano Ilimitado) na página de plano e nas
  telas de membros, equipes e cargos da área da empresa.
- **FR-013**: Com a empresa acima de algum limite, o responsável MUST ver um aviso de limite
  excedido na área da empresa, com o uso atual e o link de upgrade.

**Troca de plano**

- **FR-014**: Só o responsável MUST poder trocar o plano. Os demais membros podem ver os planos.
- **FR-015**: A página "Plano" MUST mostrar os 4 planos com limites, preço mensal, preço anual,
  desconto anual e o plano/periodicidade atuais destacados.
- **FR-016**: Upgrade (plano maior) e troca de periodicidade no mesmo plano MUST passar pelo
  pagamento simulado; aprovado, a troca vale imediatamente e a vigência recomeça a partir da data
  da troca (1 mês ou 12 meses); recusado, nada muda.
- **FR-017**: Downgrade (plano menor) MUST ser aceito apenas se a empresa já estiver dentro dos
  limites do plano de destino e MUST ficar agendado para o fim da vigência atual; até lá vale o
  plano atual, e novos cadastros são limitados pelo menor dos dois limites (atual e destino).
  Troca de periodicidade de anual para mensal no mesmo plano também é agendada assim.
- **FR-017a**: O responsável MUST poder cancelar a troca agendada a qualquer momento antes da
  data; um upgrade feito nesse intervalo cancela o agendamento.
- **FR-017b**: Só pode existir uma troca agendada por empresa; escolher outro plano menor
  substitui a anterior.
- **FR-018**: Ao recusar um downgrade, o sistema MUST informar quantas equipes precisam ser
  excluídas, quantos cargos precisam ser excluídos ou arquivados e quantos colaboradores precisam ser desativados, com atalhos para as
  telas de equipes, cargos e membros. O sistema MUST NOT desativar nada automaticamente.
- **FR-019**: Downgrade para o Grátis MUST NOT passar pelo pagamento simulado; downgrade para
  um plano pago usa o pagamento simulado na data em que passa a valer (recusado, a empresa vai
  para o Grátis, desde que caiba; senão segue no plano atual por mais um período).

**Pagamento simulado**

- **FR-020**: O pagamento desta feature MUST ser simulado: recebe empresa, plano, periodicidade
  e valor e devolve aprovado ou recusado. Por padrão aprova; deve ser possível configurar a
  simulação para recusar, para testar o fluxo de falha.
- **FR-021**: A simulação MUST ficar isolada de forma que a feature de pagamento real a
  substitua sem mudar as regras de plano e limite desta feature.
- **FR-022**: Ao fim da vigência de um plano pago, a renovação MUST ser simulada como aprovada
  por mais um período da mesma periodicidade.
- **FR-023**: O pagamento simulado MUST ficar ativo em todos os ambientes, inclusive produção,
  aprovando por padrão até a feature de pagamento real substituí-lo; na prática, os planos pagos
  saem sem cobrança nesse intervalo. A página de plano e a confirmação MUST deixar claro que o
  pagamento é simulado e nenhuma cobrança é feita.

### Key Entities

- **Cargo** *(alterado)*: ganha a situação arquivado (quando e por quem), que o tira do limite e
  das escolhas sem apagar o histórico.
- **Plano**: catálogo fixo; nome, ordem, limite de equipes (0, número ou ilimitado), limite de
  colaboradores (número ou ilimitado), limite de cargos (número ou ilimitado), preço mensal, preço
  anual.
- **Assinatura da empresa**: plano vigente de uma empresa; periodicidade, início, fim da vigência
  (planos pagos), situação e a troca agendada, se houver (plano e periodicidade de destino, data
  em que vale, quem agendou).
- **Troca de plano**: histórico; empresa, plano anterior, plano novo, periodicidade, valor, quem
  trocou, quando, resultado do pagamento (aprovado, recusado, não se aplica).

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: 100% das tentativas de cadastro que ultrapassariam o limite são recusadas, inclusive
  com 10 aceites simultâneos disputando a última vaga.
- **SC-002**: Toda recusa por limite mostra o motivo e o caminho para o upgrade em uma única tela,
  sem o usuário precisar procurar onde trocar o plano.
- **SC-003**: O responsável completa um upgrade (abrir planos → escolher → confirmar) em até
  1 minuto e 3 toques a partir do link "Fazer upgrade".
- **SC-004**: Após a migração, 100% das empresas existentes estão no Grátis e nenhuma perde
  acesso a marcação, aprovações ou equipes que já tinha.
- **SC-005**: Um downgrade recusado informa exatamente quantas equipes, cargos e colaboradores
  reduzir, e
  depois da redução a mesma troca é agendada na primeira tentativa.
- **SC-006**: Trocar a simulação pelo pagamento real não exige alterar nenhuma regra de limite
  ou de troca de plano descrita nesta spec.

## Assumptions

- Até a feature de pagamento real, qualquer empresa pode contratar um plano pago em produção sem
  cobrança; é uma decisão consciente de produto (FR-023).
- Preços em reais, já com impostos; nota fiscal, cupom e período de teste ficam fora do escopo.
- O downgrade vale no fim do período já pago, então não há reembolso nem crédito proporcional.
- No upgrade a vigência recomeça na data da troca; não há cálculo proporcional nesta feature.
- Sem cobrança por colaborador acima do limite e sem uso justo no Ilimitado nesta versão.
- O dono da conta é o responsável da empresa (001); não há papel de "financeiro" separado.
- Empresas acima do limite após a migração não são forçadas a reduzir; só ficam impedidas de
  cadastrar mais. Na data desta spec, a produção tem uma única empresa (sem equipes, 2
  colaboradores), dentro do Grátis; a regra existe para ambientes de teste e casos futuros.
- A regra de 003 "empresa sem equipes = todos os colaboradores como uma equipe" é a experiência
  natural do plano Grátis.
- Mudanças de preço e limites do catálogo depois do lançamento ficam fora do escopo (catálogo
  fixo).
