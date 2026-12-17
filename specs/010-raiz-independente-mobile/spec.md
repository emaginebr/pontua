# Feature Specification: Página raiz independente, logomarca clicável e app pensado para o toque

**Feature Branch**: `010-raiz-independente-mobile`
**Created**: 2026-12-16
**Status**: Draft
**Input**: User description: "A página raiz deve ser independente do "/app". Atualmente quando vc acessar a raiz e está logado ele direciona para o "/app". A logomarca deve ser clicavel e levar para o "/app" se estiver logado e raiz se não. Use o ux-designer para fazer o app mais voltado para mobile, fazendo os botões mais adaptados para o tap. Depois manda para o react-developer, não precisa de aprovação"

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Ver a página inicial mesmo com sessão aberta (Priority: P1)

Quem já tem conta e está com a sessão aberta no navegador digita o endereço do site (a raiz) para
rever os planos, mostrar o produto a alguém ou ler a apresentação. Hoje é levado na hora para dentro
do app, sem conseguir ver a página inicial. Com a mudança, a raiz mostra a página inicial para todo
mundo; quem está logado vê, no cabeçalho, um atalho para entrar no app no lugar de "Entrar".

**Why this priority**: É o problema relatado: a raiz deixa de ser acessível para quem está logado.

**Independent Test**: Com sessão aberta no navegador, abrir a raiz e confirmar que a página inicial
aparece (sem redirecionamento) e que o cabeçalho oferece o atalho para o app.

**Acceptance Scenarios**:

1. **Given** um usuário com sessão aberta no navegador, **When** ele abre a raiz do site, **Then** vê
   a página inicial pública e o endereço continua sendo a raiz.
2. **Given** um usuário com sessão aberta na página inicial, **When** olha o cabeçalho, **Then** vê
   uma ação para abrir o app (em vez de "Entrar") que o leva a `/app`.
3. **Given** um visitante sem sessão, **When** abre a raiz, **Then** vê a página inicial como hoje, com
   "Entrar" no cabeçalho.
4. **Given** um usuário com sessão aberta, **When** abre um endereço antigo da raiz com parâmetros da
   tela inicial (ex.: o atalho de bater ponto de um app instalado antes da mudança de rotas), **Then**
   continua sendo levado ao destino equivalente dentro do app, como hoje.
5. **Given** o app instalado (aberto como aplicativo, fora do navegador), **When** ele abre na raiz,
   **Then** mantém o comportamento atual: com sessão vai para o app; sem sessão vai para o login.

---

### User Story 2 - Logomarca leva ao lugar certo (Priority: P1)

Em qualquer tela (página inicial, login, cadastro, convite, telas sem empresa e telas do app), a
pessoa toca na logomarca para "voltar ao início". Logada, o início é o app (`/app`); sem sessão, é
a página inicial (raiz).

**Why this priority**: É o caminho de volta mais intuitivo e complementa a raiz independente — sem
ele, quem está na página inicial logado não teria um jeito óbvio de voltar ao app.

**Independent Test**: Tocar na logomarca de cada layout com e sem sessão e conferir o destino.

**Acceptance Scenarios**:

1. **Given** um usuário com sessão aberta em qualquer tela, **When** toca na logomarca, **Then** vai
   para `/app`.
2. **Given** um visitante sem sessão em qualquer tela pública, **When** toca na logomarca, **Then** vai
   para a raiz.
3. **Given** um usuário logado com o cadastro ainda incompleto (email a validar ou empresa a criar),
   **When** toca na logomarca, **Then** é levado ao passo pendente do cadastro (a regra de acesso ao
   app que já existe).
4. **Given** um usuário que navega só pelo teclado ou leitor de tela, **When** chega à logomarca,
   **Then** ela é um link focável, com nome acessível que diz para onde leva (ex.: "Pontua — início").
5. **Given** o app sem conexão, **When** o usuário logado toca na logomarca, **Then** o app abre
   normalmente (o destino `/app` funciona sem conexão).

---

### User Story 3 - App confortável para usar com o dedo no celular (Priority: P2)

O colaborador bate ponto e consulta o histórico quase sempre pelo celular, muitas vezes com uma mão
só. Botões, links, abas, itens de lista, ícones de ação e campos de formulário passam a ter áreas de
toque generosas, espaçamento que evita toques errados e as ações principais ao alcance do polegar.

**Why this priority**: Melhora o uso diário, mas não bloqueia nenhum fluxo; depende de um passe de
design (direção visual e especificação) antes da implementação.

**Independent Test**: Numa tela de 360 px de largura, percorrer as telas principais (bater ponto,
histórico, aprovações, empresa, conta, login e cadastro) e medir a área de toque de cada elemento
interativo e a distância entre alvos vizinhos.

**Acceptance Scenarios**:

1. **Given** qualquer tela do app num celular, **When** se mede qualquer elemento tocável, **Then** a
   área de toque tem pelo menos 44 × 44 px, e as ações principais (bater ponto, salvar, confirmar,
   avançar) pelo menos 48 px de altura.
2. **Given** dois elementos tocáveis vizinhos, **When** se mede o espaço entre eles, **Then** há pelo
   menos 8 px, ou as áreas de toque não se sobrepõem.
3. **Given** um formulário num celular, **When** o usuário o preenche, **Then** a ação principal fica
   visível e alcançável no fim da tela (fixa no rodapé quando o formulário é maior que a tela) e os
   campos têm altura confortável para o toque.
4. **Given** um toque em qualquer botão ou item, **When** o dedo encosta, **Then** há resposta visual
   imediata (estado pressionado) e o elemento não depende de passar o mouse por cima para revelar
   ações.
5. **Given** o computador (≥ 1024 px), **When** o usuário usa o app, **Then** o layout continua
   adequado ao mouse e teclado, sem elementos desproporcionais.

---

### Edge Cases

- Sessão expirada guardada no navegador: a logomarca leva a `/app`, que por sua vez manda ao login
  (regra existente); na raiz, a página inicial aparece normalmente.
- Página inicial indisponível sem conexão (ela não fica guardada para uso offline): o comportamento
  atual de seguir para o login continua para quem não tem sessão; quem tem sessão e abre a raiz sem
  conexão segue para o app.
- Logomarca na própria página de destino (ex.: tocar nela já estando em `/app`): permanece na
  página, sem erro.
- Logomarca com a pessoa no meio de um formulário com dados não salvos: mesmo comportamento de
  qualquer outro link de saída da tela hoje.
- Telas com a logomarca puramente decorativa (painel navy das telas públicas no computador): só uma
  logomarca por tela é link, para não repetir o mesmo destino para quem usa leitor de tela.
- Celulares pequenos (320 px) e textos ampliados pelo sistema: alvos maiores não podem cortar
  rótulos nem criar rolagem horizontal.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: A raiz do site MUST mostrar a página inicial pública no navegador, com ou sem sessão
  aberta, sem redirecionar para o app.
- **FR-002**: O cabeçalho da página inicial MUST trocar "Entrar" por uma ação de abrir o app quando
  houver sessão aberta; as demais chamadas da página (ex.: contratar plano) seguem como hoje.
- **FR-003**: Endereços antigos da raiz com parâmetros da tela inicial anterior à mudança de rotas
  MUST continuar levando, para quem tem sessão, ao destino equivalente no app.
- **FR-004**: Aberto como aplicativo instalado, a raiz MUST manter o comportamento atual (com sessão →
  app; sem sessão → login).
- **FR-005**: A logomarca MUST ser um link em todos os cabeçalhos e menus em que aparece: página
  inicial, telas públicas (login, recuperação de senha, convite), cadastro, telas sem empresa e app
  (barra do celular e menu lateral do computador).
- **FR-006**: O destino da logomarca MUST ser `/app` com sessão aberta e a raiz sem sessão.
- **FR-007**: A logomarca-link MUST ter nome acessível que indique o destino, foco visível e área de
  toque mínima de 44 × 44 px; logomarcas repetidas na mesma tela que não sejam o link principal
  ficam decorativas (ocultas do leitor de tela).
- **FR-008**: Todo elemento interativo do app MUST ter área de toque mínima de 44 × 44 px no celular,
  e as ações principais MUST ter no mínimo 48 px de altura.
- **FR-009**: Elementos tocáveis vizinhos MUST ter pelo menos 8 px de espaço entre si (ou áreas de
  toque que não se sobreponham).
- **FR-010**: Nos formulários e telas com uma ação principal, essa ação MUST ficar ao alcance do
  polegar no celular (no fim da tela, fixa quando o conteúdo rola).
- **FR-011**: Todo elemento tocável MUST dar resposta visual ao toque e nenhuma ação pode depender
  de passar o mouse por cima.
- **FR-012**: A direção visual e a especificação dos ajustes de toque MUST ser definidas pelo
  design antes da implementação, atualizando os tokens e a especificação de componentes existentes,
  e aplicadas de forma consistente a todas as telas (não tela a tela).
- **FR-013**: As mudanças MUST manter os requisitos de acessibilidade vigentes (contraste, rótulos,
  teclado e foco visível) e não podem criar rolagem horizontal a partir de 320 px.

### Key Entities

Nenhuma entidade de dados nova; a mudança é de navegação e apresentação.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: 100% das aberturas da raiz no navegador com sessão aberta mostram a página inicial
  (zero redirecionamentos automáticos, exceto endereços antigos com parâmetros).
- **SC-002**: A logomarca leva ao destino correto em 100% dos layouts testados, com e sem sessão.
- **SC-003**: 100% dos elementos interativos das telas principais, medidos a 360 px de largura, têm
  área de toque ≥ 44 × 44 px; 100% das ações principais têm altura ≥ 48 px.
- **SC-004**: Nenhuma tela apresenta rolagem horizontal a 320 px de largura.
- **SC-005**: Em teste com usuários no celular, bater ponto a partir da abertura do app leva no
  máximo 2 toques, sem toques errados em alvos vizinhos.
- **SC-006**: As verificações automáticas de acessibilidade existentes continuam sem violações.

## Assumptions

- "App" é a área logada em `/app`; a regra existente de acesso (cadastro pendente → passo pendente;
  sem empresa → boas-vindas) continua decidindo o que o usuário vê ao chegar lá.
- O app instalado continua abrindo em `/app` (início definido na feature 009), então a mudança da raiz
  vale para o navegador; o comportamento do app instalado na raiz é mantido por segurança.
- Alvos de 44 px já são exigidos pela constituição (Princípio IX); esta feature garante o mínimo em
  todas as telas e eleva as ações principais para 48 px.
- Não há mudança de backend nem de dados; a feature é só do frontend.
- Fluxo de trabalho: o design (`ux-designer`) produz direção, tokens e especificação; depois a
  implementação (`react-developer`) aplica, sem etapa de aprovação intermediária, conforme pedido.
