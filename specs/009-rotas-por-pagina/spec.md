# Feature Specification: Uma rota por página

**Feature Branch**: `009-rotas-por-pagina`
**Created**: 2026-12-10
**Status**: Draft
**Input**: User description: "Restruture todas as rotas no react. Cada página deve ter uma rota. Alguns exemplos: https://pontua.site/login - Login; https://pontua.site/app - App depois de logado; e assim vai. Várias já existem, mantenha do mesmo jeito, mas cada rota deve ter sua página."

## Clarifications

### Session 2026-12-10

- Q: Com `/app` como entrada do app, o que fazer com as demais páginas logadas? → A: Só a tela inicial logada vai para `/app`; as demais páginas ficam na raiz do site (sem o prefixo `/app`).
- Q: Como nomear as rotas (hoje em português: `/entrar`, `/cadastro`, `/conta`…)? → A: Todas em inglês (`/login`, `/signup`, `/account`, `/history`…), com redirecionamento dos endereços antigos.
- Q: Quais telas sem endereço próprio ganham uma rota? → A: As abas da tela inicial e os formulários/fluxos que hoje abrem em janela sobreposta (troca de plano e pagamento, forma de pagamento, nova/editar equipe, novo convite, marcação manual, trocar cargo, adicionar membros à equipe). Confirmações simples (excluir, arquivar, "tem certeza?") continuam como janela sobreposta.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Endereços claros e estáveis para cada página (Priority: P1)

Qualquer pessoa que usa o Pontua (visitante, colaborador, gestor ou responsável) encontra cada página em
um endereço próprio, previsível e em inglês: `/login` para entrar, `/app` para a tela inicial depois de
entrar, `/history` para o histórico, `/company/plan` para o plano e assim por diante. Ela pode salvar o
endereço, compartilhá-lo com um colega da empresa ou recarregar a página e volta sempre à mesma tela.

**Why this priority**: É o núcleo do pedido. Sem o mapa novo de endereços, nada do resto faz sentido, e
ele já entrega valor sozinho (endereços previsíveis, `/login` e `/app`).

**Independent Test**: Para cada página do mapa de rotas (FR-001), abrir o endereço direto no navegador
(com e sem sessão, com o perfil adequado) e conferir que a tela certa aparece; recarregar e conferir
que continua nela.

**Acceptance Scenarios**:

1. **Given** um visitante sem sessão, **When** abre `pontua.site/login`, **Then** vê a tela de entrada.
2. **Given** uma pessoa com sessão e empresa ativa, **When** entra ou abre `pontua.site/app`, **Then**
   vê a tela inicial do app (ponto e/ou equipes, conforme o perfil).
3. **Given** uma pessoa com sessão, **When** abre `pontua.site/` (a raiz), **Then** é levada para `/app`;
   **Given** um visitante sem sessão no navegador, **When** abre a raiz, **Then** vê a página de
   apresentação (landing), como hoje.
4. **Given** uma pessoa sem sessão, **When** abre uma página protegida (ex.: `/history`), **Then** vai
   para `/login` e, depois de entrar, volta para a página pedida.
5. **Given** um colaborador sem permissão de gestor, **When** abre `/approvals`, **Then** recebe o mesmo
   tratamento de falta de permissão que recebe hoje na página equivalente.
6. **Given** qualquer página do mapa, **When** a pessoa recarrega o navegador, **Then** continua na
   mesma página, com os mesmos filtros e seleção indicados no endereço.

---

### User Story 2 - Links e favoritos antigos continuam funcionando (Priority: P1)

Quem tem um endereço antigo — e-mails já enviados (convite, redefinição de senha, avisos de cobrança),
favoritos, o app instalado no celular, links compartilhados — continua chegando à página certa, agora
no endereço novo.

**Why this priority**: Trocar todos os endereços sem isso quebra convites pendentes, links de senha e
avisos de cobrança já entregues, e o app instalado no celular. É tão crítico quanto o mapa novo.

**Independent Test**: Para cada endereço antigo da tabela de equivalência (FR-006), abrir o endereço e
conferir que o navegador termina no endereço novo correspondente, com os mesmos parâmetros.

**Acceptance Scenarios**:

1. **Given** um convite enviado antes da mudança (`/convite/<código>`), **When** a pessoa abre o link,
   **Then** chega a `/invite/<código>` e consegue aceitar o convite.
2. **Given** um e-mail de redefinição de senha antigo (`/redefinir-senha#token=…`), **When** a pessoa
   abre o link, **Then** chega a `/reset-password` com o mesmo código e consegue trocar a senha.
3. **Given** um aviso de cobrança antigo apontando para `/empresa/plano`, **When** a pessoa abre o link,
   **Then** chega a `/company/plan`.
4. **Given** o app instalado no celular antes da mudança, **When** a pessoa o abre, **Then** chega à tela
   inicial (`/app`) ou ao login, sem página de erro.
5. **Given** um endereço antigo com parâmetros (ex.: `/cadastro?plano=pro&periodo=anual`), **When** é
   aberto, **Then** os parâmetros chegam ao endereço novo com o mesmo efeito (plano e período
   pré-selecionados).
6. **Given** um endereço que nunca existiu, **When** é aberto, **Then** aparece a página "não
   encontrada", como hoje.

---

### User Story 3 - Abas da tela inicial com endereço próprio (Priority: P2)

Quem tem as abas "Meu ponto" e "Equipes" na tela inicial vê cada aba num endereço próprio. Ao recarregar
ou voltar no navegador, a aba aberta é a mesma de antes, e um gestor pode salvar o atalho direto para a
aba de equipes.

**Why this priority**: Hoje recarregar a tela volta sempre para a aba padrão; é a primeira "página sem
rota" que todos os gestores encontram.

**Independent Test**: Com um gestor que tem ponto, trocar para a aba "Equipes", recarregar e conferir que
ela continua aberta; usar "voltar" e conferir que volta para "Meu ponto".

**Acceptance Scenarios**:

1. **Given** um gestor com ponto e equipes, **When** escolhe a aba "Equipes", **Then** o endereço muda
   para o da aba e, ao recarregar, a aba continua aberta.
2. **Given** a aba "Equipes" aberta, **When** a pessoa usa o "voltar" do navegador, **Then** retorna à aba
   anterior.
3. **Given** uma pessoa que não tem a aba "Equipes" (ex.: colaborador sem equipe gerida), **When** abre o
   endereço dessa aba, **Then** vê a tela inicial que corresponde ao seu perfil, sem erro.
4. **Given** as abas, **When** a pessoa navega com o teclado, **Then** as abas continuam acessíveis como
   hoje (setas, foco visível, anúncio da aba ativa).

---

### User Story 4 - Formulários e fluxos em página própria (Priority: P2)

Os formulários e fluxos que hoje abrem numa janela sobreposta passam a ter página e endereço próprios:
troca de plano e pagamento, forma de pagamento da empresa, nova equipe e edição de equipe, adicionar
membros a uma equipe, novo convite, marcação manual e troca de cargo de um membro. A pessoa pode
recarregar no meio do preenchimento sem cair numa tela diferente, usar o "voltar" do navegador para
sair do formulário e abrir o formulário direto por um link.

**Why this priority**: Completa o pedido "cada página deve ter sua rota". Depende do mapa novo (US1),
mas cada formulário pode ser entregue separadamente.

**Independent Test**: Para cada formulário da lista (FR-010), abrir a página de origem, iniciar o
formulário, conferir que o endereço mudou, recarregar (a mesma tela de formulário reaparece), usar
"voltar" (retorna à página de origem) e concluir o formulário (resultado igual ao de hoje).

**Acceptance Scenarios**:

1. **Given** um responsável na página do plano, **When** escolhe trocar de plano, **Then** o fluxo de
   troca abre em página própria com endereço próprio e, ao concluir ou cancelar, volta à página do plano
   com o resultado que tem hoje (aviso de sucesso, situação atualizada).
2. **Given** um gestor no histórico, **When** escolhe registrar uma marcação manual, **Then** o formulário
   abre em página própria; ao enviar, volta ao histórico com a marcação na lista, como hoje.
3. **Given** um responsável na página de uma equipe, **When** escolhe convidar alguém para ela, **Then** o
   formulário de convite abre já com a equipe escolhida, como hoje.
4. **Given** um formulário aberto pelo endereço direto (sem passar pela página de origem), **When** a
   pessoa conclui ou cancela, **Then** vai para a página de origem natural daquele formulário.
5. **Given** uma pessoa sem permissão para o formulário (ex.: colaborador abrindo o endereço de nova
   equipe), **When** abre o endereço, **Then** recebe o mesmo tratamento de falta de permissão da página
   de origem.
6. **Given** uma confirmação simples (ex.: excluir equipe, arquivar cargo, cancelar cobrança), **When** é
   acionada, **Then** continua aparecendo como janela sobreposta, sem endereço próprio.
7. **Given** o fluxo de pagamento em andamento (PIX aguardando, boleto gerado), **When** a pessoa
   recarrega a página, **Then** volta à situação daquela cobrança (sem gerar outra cobrança).

---

### Edge Cases

- **Dados de cartão**: recarregar ou voltar no meio do formulário de cartão descarta o que foi digitado
  (número, validade, código); nada disso pode ficar no endereço, no histórico do navegador nem no
  aparelho.
- **Endereço com identificador inexistente ou de outra empresa** (ex.: `/company/teams/<id>/edit` de uma
  equipe removida): mesmo tratamento de hoje para a página da equipe (não encontrada/sem permissão).
- **Formulário de algo que não pode mais ser feito** (ex.: troca de plano quando o pagamento está
  desligado; marcação manual em período fechado): a página do formulário mostra o mesmo aviso que a
  página de origem mostra hoje, em vez de um formulário que falha ao enviar.
- **Sem conexão**: páginas que hoje funcionam sem conexão continuam funcionando nos endereços novos;
  formulários que exigem conexão mostram o aviso de "sem conexão" já usado no app.
- **Endereço antigo de uma rota protegida sem sessão**: primeiro leva ao endereço novo, depois ao
  `/login`, e após entrar volta ao endereço novo (não ao antigo).
- **Assistente de cadastro**: a guarda do passo pendente continua valendo nos endereços novos (quem abre
  `/signup/payment` antes de criar a empresa volta ao passo pendente).
- **Pessoa sem empresa** abrindo `/app`: vai para a tela de boas-vindas, como hoje acontece com a raiz.
- **Mesma página com origens diferentes** (ex.: novo convite a partir de "Convites" ou de uma equipe):
  ao concluir, volta para a página de onde saiu.

## Requirements *(mandatory)*

### Functional Requirements

**Mapa de rotas**

- **FR-001**: Cada página do app MUST ter um endereço próprio, em inglês, conforme o mapa abaixo. Os
  textos das telas continuam em português; só os endereços mudam.

  | Página | Endereço novo | Endereço atual |
  |---|---|---|
  | Apresentação (visitante) | `/` | `/` |
  | Entrar | `/login` | `/entrar` |
  | Esqueci a senha | `/forgot-password` | `/esqueci-senha` |
  | Redefinir senha | `/reset-password` | `/redefinir-senha` |
  | Cadastro — conta | `/signup` | `/cadastro` |
  | Cadastro — verificar e-mail | `/signup/verify` | `/cadastro/verificar` |
  | Cadastro — empresa | `/signup/company` | `/cadastro/empresa` |
  | Cadastro — plano | `/signup/plan` | `/cadastro/plano` |
  | Cadastro — pagamento | `/signup/payment` | `/cadastro/pagamento` |
  | Cadastro — concluir | `/signup/done` | `/cadastro/concluir` |
  | Aceitar convite | `/invite/:code` | `/convite/:token` |
  | Boas-vindas (sem empresa) | `/welcome` | `/bem-vindo` |
  | Nova empresa | `/companies/new` | `/empresas/nova` |
  | Contratar plano escolhido na apresentação | `/subscribe` | `/contratar` |
  | Minha conta | `/account` | `/conta` |
  | Tela inicial do app | `/app` | `/` (com sessão) |
  | Histórico | `/history` | `/historico` |
  | Detalhe da marcação | `/history/punches/:punchId` | `/historico/marcacao/:punchId` |
  | Aprovações | `/approvals` | `/aprovacoes` |
  | Empresa | `/company` | `/empresa` |
  | Plano da empresa | `/company/plan` | `/empresa/plano` |
  | Membros | `/company/members` | `/empresa/membros` |
  | Detalhe do membro | `/company/members/:memberId` | `/empresa/membros/:memberId` |
  | Equipes | `/company/teams` | `/empresa/equipes` |
  | Detalhe da equipe | `/company/teams/:teamId` | `/empresa/equipes/:teamId` |
  | Pontos do colaborador | `/teams/:teamId/members/:memberId` | `/equipes/:teamId/colaboradores/:memberId` |
  | Cargos | `/company/positions` | `/empresa/cargos` |
  | Novo cargo | `/company/positions/new` | `/empresa/cargos/novo` |
  | Editar cargo | `/company/positions/:positionId` | `/empresa/cargos/:positionId` |
  | Convites | `/company/invitations` | `/empresa/convites` |
  | Configurações da empresa | `/company/settings` | `/empresa/configuracoes` |
  | Página não encontrada | qualquer outro endereço | idem |

- **FR-002**: Cada página MUST manter as regras de acesso que tem hoje (pública; com sessão sem empresa;
  com empresa; gestor; responsável) e o mesmo comportamento quando a pessoa não tem acesso.
- **FR-003**: A raiz `/` MUST mostrar a apresentação para visitantes no navegador, levar para `/login`
  quem abre o app instalado sem sessão (como hoje) e levar para `/app` quem tem sessão.
- **FR-004**: Depois de entrar, cadastrar-se ou escolher uma empresa, a pessoa MUST ir para `/app` (ou
  para a página protegida que tinha pedido antes de entrar). O app instalado no celular MUST abrir em
  `/app`.
- **FR-005**: Parâmetros de endereço que hoje mudam o comportamento de uma página (plano e período
  pré-escolhidos no cadastro, código do convite, abrir o pagamento pendente, plano escolhido na
  apresentação, filtros do histórico etc.) MUST passar a ter nomes em inglês, com o mesmo efeito.

**Endereços antigos**

- **FR-006**: Todo endereço antigo da tabela da FR-001 MUST levar ao endereço novo correspondente,
  preservando identificadores, parâmetros (traduzidos para os nomes novos) e o fragmento (ex.: o código
  de redefinição de senha), sem passar por uma página de erro e sem deixar o endereço antigo no
  histórico do navegador.
- **FR-007**: Os endereços antigos MUST continuar aceitos por tempo indeterminado (ao menos enquanto
  houver convites, links de senha e avisos de cobrança antigos válidos).
- **FR-008**: Os links enviados pelo Pontua a partir da mudança (convites, redefinição de senha,
  avisos de cobrança e demais e-mails) MUST usar os endereços novos.
- **FR-009**: Endereços que já levavam a outra página hoje (ex.: o antigo retorno de pagamento) MUST
  continuar levando ao destino equivalente no endereço novo (`/company/plan`).

**Abas e formulários com endereço próprio**

- **FR-010**: Passam a ter página e endereço próprios (nomes finais confirmados no planejamento, seguindo
  o mesmo padrão em inglês):

  | Formulário/fluxo | Endereço | Página de origem |
  |---|---|---|
  | Aba "Meu ponto" da tela inicial | `/app` (aba padrão) | — |
  | Aba "Equipes" da tela inicial | `/app/teams` | `/app` |
  | Trocar de plano (escolha, resumo, pagamento) | `/company/plan/change` | `/company/plan` |
  | Pagar uma cobrança pendente | `/company/plan/payments/:paymentId` | `/company/plan` |
  | Forma e dados de pagamento da empresa | `/company/plan/billing` | `/company/plan` |
  | Nova equipe | `/company/teams/new` | `/company/teams` |
  | Editar equipe | `/company/teams/:teamId/edit` | `/company/teams/:teamId` |
  | Adicionar membros à equipe | `/company/teams/:teamId/members/add` | `/company/teams/:teamId` |
  | Novo convite | `/company/invitations/new` (equipe opcional pré-escolhida) | `/company/invitations` ou a equipe |
  | Marcação manual | `/history/manual-punch` | `/history` |
  | Trocar cargo do membro | `/company/members/:memberId/position` | detalhe do membro ou da equipe |

- **FR-011**: Cada página de formulário MUST oferecer o mesmo conteúdo, validações, mensagens e resultado
  que o formulário tem hoje; ao concluir, MUST voltar à página de origem com o mesmo aviso de sucesso e a
  informação atualizada.
- **FR-012**: Cancelar o formulário ou usar o "voltar" do navegador MUST levar à página de origem sem
  efeitos colaterais; aberto por link direto, o formulário MUST voltar à sua página de origem natural.
- **FR-013**: Cada página de formulário MUST ter as mesmas regras de acesso da ação que ela realiza.
- **FR-014**: Confirmações simples (excluir, arquivar, remover, cancelar cobrança, sair, "tem certeza?")
  MUST continuar como janelas sobrepostas, sem endereço próprio.
- **FR-015**: As abas da tela inicial MUST refletir a aba ativa no endereço, aparecer só para quem as tem
  hoje e manter o comportamento de acessibilidade atual.

**Restrições que continuam valendo**

- **FR-016**: Dados de cartão MUST nunca aparecer no endereço nem sobreviver a recarga ou "voltar"; as
  regras de pagamento da feature 008 (sem redirecionamento, sem nome da instituição de pagamento, uma
  cobrança ativa por vez) MUST continuar valendo nas páginas novas, e recarregar uma página de pagamento
  em andamento MUST mostrar a cobrança existente, sem criar outra.
- **FR-017**: As páginas de plano e pagamento MUST continuar fora do armazenamento para uso sem conexão,
  e o tamanho total do que o app guarda para uso sem conexão MUST continuar dentro do limite atual do
  projeto.
- **FR-018**: Cada página nova MUST ter título e foco iniciais adequados (a pessoa que usa leitor de tela
  sabe em que página chegou), como as demais páginas do app.
- **FR-019**: Os links internos do app (menus, botões, avisos, e-mails, atalhos) MUST apontar direto para
  os endereços novos, sem depender do redirecionamento dos antigos.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: 100% das páginas da FR-001 e das telas da FR-010 abrem pelo endereço direto e, ao
  recarregar, continuam na mesma tela.
- **SC-002**: 100% dos endereços antigos da FR-001 (incluindo os com identificador, parâmetros e
  fragmento) terminam no endereço novo correspondente, sem página de erro.
- **SC-003**: 0 links quebrados nos e-mails enviados pelo Pontua após a mudança, e 100% dos links de
  e-mails anteriores (convite, senha, cobrança) continuam funcionando.
- **SC-004**: Em 100% dos formulários da FR-010, o "voltar" do navegador retorna à página de origem e
  concluir o formulário produz o mesmo resultado que hoje.
- **SC-005**: 0 ocorrências de dados de cartão no endereço ou no histórico do navegador durante o fluxo
  de pagamento.
- **SC-006**: As páginas continuam abrindo tão rápido quanto hoje (sem piora perceptível na abertura do
  app instalado), e o app continua funcionando sem conexão nas mesmas páginas de hoje.
- **SC-007**: Nenhuma regressão de acesso: para cada perfil (visitante, colaborador, gestor, responsável,
  sem empresa), as páginas permitidas e negadas são exatamente as de hoje.

## Assumptions

- "Mantenha do mesmo jeito" foi entendido como manter as mesmas páginas, regras de acesso e
  comportamento; os endereços passam a ser todos em inglês (escolha do usuário), com redirecionamento
  dos antigos.
- O identificador do convite no endereço passa a se chamar `code`, mas é o mesmo valor de hoje.
- A tela inicial em `/app` mostra "Meu ponto" como aba padrão para quem tem as duas abas; quem só tem
  equipes ou só ponto vê a sua tela de hoje em `/app`.
- Os endereços da API (`/api/...`) e o endereço de aviso de pagamento não mudam; só as páginas do app.
- A mudança dos links dos e-mails é feita no servidor que gera esses links, junto com esta feature; as
  telas e textos dos e-mails não mudam, só o endereço.
- Não há página nova de conteúdo: só páginas existentes ganham endereço novo, e formulários existentes
  ganham página própria (com aparência definida pelo design antes da implementação, seguindo o padrão
  visual atual de páginas de formulário).
- O prazo de aceitação dos endereços antigos é indefinido; removê-los seria outra feature.

## Dependencies

- Feature 008 (pagamento): regras de checkout, cartão e neutralidade continuam valendo nas páginas
  novas de plano e pagamento.
- Feature 007 (cadastro e e-mails): links de verificação, redefinição de senha e convites gerados pelo
  servidor.
- Feature 002 (PWA): endereço de abertura do app instalado e limite do armazenamento para uso sem
  conexão.
