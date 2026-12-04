# Feature Specification: Cadastro já contratando um plano pago

**Feature Branch**: `006-cadastro-plano-pago`
**Created**: 2026-12-03
**Status**: Draft
**Input**: User description: "Na página da home, quando clico nos planos simplemente leva para a tela
de cadastro, mas ai cadastrar não dá a opção de pagamento. O usuário deve ter a opção de já fazer o
cadastro, pagar e começar a usar em uma plano avançado"

## Contexto

Hoje a landing pública mostra os quatro planos (Grátis, Equipe, Empresa e Ilimitado, mensal ou
anual), mas todo botão de plano leva ao mesmo cadastro, que esquece a escolha: a pessoa cria a
conta, cria a empresa no Grátis e só depois, se encontrar a página do plano, consegue contratar. A
contratação, o pagamento (PIX, boleto e cartão) e as regras de confirmação já existem (features 004
e 005); esta feature **leva a escolha feita na landing até o pagamento**, num fluxo contínuo de
cadastro → empresa → pagamento → uso, sem mudar preços, limites nem regras de cobrança.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Cadastrar, pagar e começar no plano escolhido (Priority: P1)

Um visitante vê os planos na landing, escolhe "Empresa — anual" e clica no botão do plano. O
cadastro abre já mostrando o plano e a periodicidade escolhidos. Ele cria a conta, informa o nome da
empresa e, em seguida, chega à etapa de pagamento: informa os dados de cobrança, escolhe PIX, boleto
ou cartão e paga. Assim que o pagamento é confirmado, ele entra no app com a empresa já no plano
Empresa anual e pode cadastrar equipes e convidar colaboradores dentro dos limites do plano.

**Why this priority**: é o pedido central: hoje a intenção de compra se perde entre a landing e o
app; sem isso, quem quer um plano avançado precisa descobrir sozinho a página do plano.

**Independent Test**: na landing sem sessão, clicar no plano Equipe mensal, cadastrar uma conta nova,
criar a empresa, pagar com PIX (sandbox) e verificar que o app abre com a empresa no Equipe mensal,
sem passar pela página do plano.

**Acceptance Scenarios**:

1. **Given** o visitante na landing sem sessão, **When** clica no botão de um plano pago com a
   periodicidade "Anual" selecionada, **Then** o cadastro abre exibindo o plano, a periodicidade e o
   preço escolhidos, com opção de trocar o plano ou seguir no Grátis.
2. **Given** o cadastro com um plano pago escolhido, **When** a pessoa conclui o cadastro (e-mail e
   senha ou Google), **Then** segue direto para a criação da empresa com o plano ainda indicado, sem
   passar pela tela de boas-vindas genérica.
3. **Given** a empresa recém-criada, **When** a criação termina, **Then** a pessoa vê a etapa de
   pagamento do plano escolhido (dados de cobrança, meio de pagamento e valor), sem precisar navegar
   até a página do plano.
4. **Given** a etapa de pagamento, **When** a pessoa paga com cartão aprovado ou PIX confirmado,
   **Then** vê a confirmação e entra no app com a empresa no plano e periodicidade escolhidos.
5. **Given** o visitante clica no plano **Grátis** da landing, **When** conclui o cadastro e cria a
   empresa, **Then** entra no app no Grátis, sem etapa de pagamento (comportamento atual).

---

### User Story 2 - Pagamento que demora ou que fica para depois (Priority: P2)

A pessoa escolhe boleto, ou fecha a etapa de pagamento sem pagar, ou o cartão é recusado. Ela não
fica presa: entra no app usando o Grátis enquanto isso, vê com clareza que há um pagamento pendente
do plano escolhido e consegue retomá-lo (ver o boleto/PIX de novo, trocar o meio ou desistir) a
qualquer momento. Quando o pagamento for confirmado, a empresa passa ao plano escolhido sem nova
ação.

**Why this priority**: boleto leva dias para compensar e nem todos pagam na hora; sem esta história,
o fluxo da P1 vira um beco sem saída para parte dos clientes.

**Independent Test**: cadastrar com um plano pago, escolher boleto, entrar no app; verificar o aviso
de pagamento pendente, retomar a cobrança pelo aviso, confirmar o pagamento no painel do sandbox e
ver a empresa mudar de plano.

**Acceptance Scenarios**:

1. **Given** a etapa de pagamento, **When** a pessoa escolhe boleto e gera a cobrança, **Then** vê a
   linha digitável e o PDF e pode seguir para o app, que funciona no Grátis até a confirmação.
2. **Given** a etapa de pagamento, **When** a pessoa escolhe "Pagar depois", **Then** entra no app no
   Grátis, e o plano escolhido continua sugerido para contratação a partir de um aviso visível.
3. **Given** um pagamento pendente do cadastro, **When** a pessoa abre o aviso no app, **Then** vê a
   cobrança pendente com as instruções (PIX/boleto/fatura do cartão) e pode trocar o meio ou desistir.
4. **Given** um cartão recusado na etapa de pagamento, **When** a recusa acontece, **Then** a pessoa
   vê o motivo e pode tentar outro cartão ou outro meio, ou seguir no Grátis.
5. **Given** um pagamento pendente do cadastro, **When** o pagamento é confirmado (mesmo com o app
   fechado), **Then** na próxima abertura a empresa já está no plano escolhido e o aviso some.

---

### User Story 3 - Quem já tem conta escolhe um plano na landing (Priority: P3)

Uma pessoa que já tem conta, mas está deslogada, clica num plano pago da landing, vai ao cadastro e
escolhe "Já tenho conta". Depois de entrar, se for responsável por uma empresa, cai direto na
contratação do plano escolhido para essa empresa; se não tiver empresa, segue o fluxo da P1 a partir
da criação da empresa.

**Why this priority**: mantém a intenção de compra para clientes que voltam, mas é menos frequente
que o cadastro novo.

**Independent Test**: com uma conta responsável por uma empresa no Grátis, sair, clicar no plano
Equipe da landing, entrar pela opção "Já tenho conta" e verificar que a contratação do Equipe abre
para a empresa.

**Acceptance Scenarios**:

1. **Given** uma conta responsável por uma única empresa, **When** entra a partir de um plano pago
   escolhido na landing, **Then** abre a contratação desse plano para essa empresa.
2. **Given** uma conta responsável por mais de uma empresa, **When** entra a partir de um plano
   escolhido, **Then** escolhe primeiro a empresa e depois vê a contratação.
3. **Given** uma conta sem nenhuma empresa como responsável (só colaborador), **When** entra a partir
   de um plano escolhido, **Then** é convidada a criar a própria empresa já com o plano escolhido.
4. **Given** a empresa escolhida já está no plano escolhido ou num plano superior, **When** a
   contratação abriria, **Then** a pessoa vê a página do plano com a situação atual, sem cobrança.

---

### Edge Cases

- Visitante escolhe um plano e depois abre o link de um **convite** recebido: o convite tem
  prioridade; a escolha de plano é descartada (colaborador não paga).
- A escolha de plano é **esquecida** se a pessoa não concluir o cadastro na mesma visita ao app (no
  mesmo navegador) dentro de 24 horas.
- Plano ou periodicidade inválidos no link da landing (link adulterado ou antigo) → o cadastro abre
  sem plano escolhido (Grátis), sem erro.
- Pessoa troca de ideia no cadastro e escolhe outro plano ou o Grátis → o fluxo segue com a nova
  escolha.
- Pagamento indisponível (serviço de pagamento fora do ar) na etapa de pagamento → mensagem clara;
  a empresa fica no Grátis e o aviso de contratação pendente permite tentar depois.
- PWA instalado sem sessão continua abrindo o login (não a landing); a escolha de plano só existe a
  partir da landing no navegador.
- Pessoa já logada não vê a landing (comportamento atual); ela contrata pela página do plano.
- Cobrança do cadastro paga depois que a pessoa já contratou outro plano pela página do plano →
  vale a regra da 005: só uma tentativa pendente por empresa; a nova substitui a anterior.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: Cada botão de plano da landing MUST levar ao cadastro carregando o plano e a
  periodicidade selecionados no momento do clique.
- **FR-002**: O cadastro MUST exibir o plano escolhido (nome, periodicidade e preço) e permitir
  trocar de plano/periodicidade ou seguir no Grátis antes de concluir.
- **FR-003**: A escolha de plano MUST sobreviver ao cadastro por e-mail e senha e ao cadastro/entrada
  pelo Google, e à navegação para "Já tenho conta", no mesmo navegador, por até 24 horas.
- **FR-004**: Com um plano pago escolhido, ao concluir o cadastro, o sistema MUST levar a pessoa à
  criação da empresa indicando o plano escolhido, em vez da tela de boas-vindas genérica.
- **FR-005**: Logo após criar a empresa com um plano pago escolhido, o sistema MUST apresentar a
  etapa de pagamento do plano escolhido, reaproveitando as mesmas regras, dados de cobrança, meios
  de pagamento e confirmações da contratação já existente (features 004/005).
- **FR-006**: A empresa MUST nascer no Grátis e só passar ao plano escolhido quando o pagamento for
  confirmado (mesma regra da 005); nenhum acesso pago é liberado antes da confirmação.
- **FR-007**: A etapa de pagamento MUST oferecer "Pagar depois", que leva ao app no Grátis.
- **FR-008**: Enquanto houver pagamento pendente do plano escolhido, o responsável MUST ver no app
  um aviso persistente que leva à cobrança pendente (instruções, troca de meio, desistência).
- **FR-009**: Se a pessoa saiu da etapa de pagamento sem gerar cobrança ("Pagar depois" ou fechou),
  o responsável MUST ver no app um aviso que retoma a contratação do plano escolhido, até contratar,
  dispensar o aviso ou escolher outro plano.
- **FR-010**: Com o pagamento confirmado durante o fluxo (cartão aprovado, PIX pago), a pessoa MUST
  ver a confirmação e entrar no app com a empresa no plano escolhido, sem passos adicionais.
- **FR-011**: Ao entrar com conta existente a partir de um plano escolhido, o sistema MUST abrir a
  contratação desse plano para a empresa de que a pessoa é responsável (escolhendo a empresa quando
  houver mais de uma) ou, sem empresa como responsável, seguir para a criação da empresa (FR-004).
- **FR-012**: Se a empresa já estiver no plano escolhido ou acima dele, o sistema MUST mostrar a
  página do plano com a situação atual, sem gerar cobrança nem agendar downgrade.
- **FR-013**: A escolha de plano MUST ser descartada ao abrir um convite, ao concluir a contratação,
  ao dispensar o aviso ou ao expirar (24 h); escolha inválida MUST ser ignorada sem erro.
- **FR-014**: Plano Grátis escolhido na landing MUST manter o fluxo atual (sem etapa de pagamento).
- **FR-015**: Os preços exibidos no cadastro e na etapa de pagamento MUST ser os mesmos do catálogo
  usado na landing e na página do plano.
- **FR-016**: Todo o fluxo MUST atender aos mesmos requisitos de acessibilidade e de uso em celular
  das demais telas (navegação por teclado, leitor de tela, alvos de toque).

### Key Entities

- **Escolha de plano (intenção de compra)**: plano e periodicidade escolhidos na landing, com
  momento da escolha; vive só no navegador da pessoa até ser usada, dispensada ou expirar.
- **Empresa / assinatura / cobrança**: as mesmas das features 004 e 005; esta feature não cria dados
  novos de cobrança, só encadeia a contratação existente ao cadastro.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Um visitante consegue ir do clique num plano pago da landing até a empresa ativa no
  plano pago (pagando com cartão ou PIX) em até 5 minutos, sem visitar a página do plano.
- **SC-002**: 100% dos cadastros iniciados por um plano pago chegam à etapa de pagamento com o
  plano e a periodicidade escolhidos já preenchidos.
- **SC-003**: Nenhuma empresa recebe acesso de plano pago sem pagamento confirmado.
- **SC-004**: 100% das pessoas que deixam o pagamento para depois encontram, na primeira tela do
  app, o caminho para concluir a contratação em no máximo 1 toque.
- **SC-005**: O fluxo do plano Grátis e o fluxo de convite continuam com o mesmo número de passos de
  hoje.

## Assumptions

- O plano só é liberado após a confirmação do pagamento (regra da 005); boleto implica uso no Grátis
  até a compensação. Não há período de teste gratuito do plano pago nesta feature.
- A empresa é criada antes do pagamento porque a cobrança pertence à empresa; o nome da empresa e o
  fuso continuam pedidos como hoje.
- A escolha de plano fica guardada apenas no navegador (não exige conta) e expira em 24 h.
- Contas que entram já logadas não veem a landing; a contratação delas continua pela página do plano.
- Os textos seguem o padrão do app (pt-BR) e as telas novas passam pelo design antes da implementação.
- Catálogo, preços, descontos anuais, limites, meios de pagamento e regras de bloqueio continuam os
  das features 004 e 005.
