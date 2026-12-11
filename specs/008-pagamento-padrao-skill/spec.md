# Feature Specification: Pagamento no padrão da skill pagamento-asaas

**Feature Branch**: `008-pagamento-padrao-skill`
**Created**: 2026-12-10
**Status**: Draft
**Input**: User description: "Ajuste a pagamento pelo asaas para ficar de acordo com a skill /pagamento-asaas"

## Contexto

As features 005 (pagamento real) e 006 (cadastro já contratando plano pago) colocaram a cobrança dos
planos no ar. A comparação com o padrão de pagamentos adotado pela emagine (skill `pagamento-asaas`)
mostrou estas diferenças no Pontua de hoje:

| Tema | Hoje | Padrão |
|---|---|---|
| Cartão de crédito | a pessoa sai do Pontua e digita o cartão numa página externa da instituição de pagamento, voltando por uma tela de retorno | formulário do cartão dentro do próprio Pontua, sem sair do site |
| Boleto | link para o documento hospedado pela instituição | linha digitável e PDF servidos pelo próprio Pontua |
| Nome da instituição de pagamento | aparece em telas, mensagens, e-mails, rota de avisos, nomes de secrets e colunas | invisível para o usuário e para quem inspeciona o sistema |
| Avisos perdidos | corrigidos só quando alguém abre a tela e o app consulta a situação | rotina em segundo plano relê as cobranças pendentes e corrige sozinha |
| Liberação do plano | conferida na instituição | conferida na instituição **e** com o valor igual ao cobrado; valor divergente vai para revisão |
| E-mails de cobrança | enviados pela instituição de pagamento | enviados pelo Pontua, com links só para páginas do Pontua |
| Falta de configuração | a API não sobe em produção | a API sobe com o pagamento desligado; só as ações que cobram ficam indisponíveis |
| Cartão salvo | não existe | um cartão salvo por empresa, por referência segura cifrada e só com consentimento |
| Upgrade no meio da vigência | cobra o preço cheio e recomeça a vigência (regra da 004) | primeira cobrança do novo plano com desconto do crédito proporcional aos dias não usados |

Esta feature leva o Pontua ao padrão, incluindo cartão salvo e crédito proporcional no upgrade, **sem
mudar** o catálogo, os preços, os limites, o agendamento de downgrade nem a regra de bloqueio por falta de pagamento das features 004, 005 e 006. Os dados de
cobrança continuam sendo **da empresa** (não da pessoa), porque é a empresa que contrata o plano.

## Clarifications

### Session 2026-12-10

- Q: Incluir cartão salvo? → A: Sim, conforme a skill (US6, FR-022 a FR-024).
- Q: Upgrade no meio da vigência cobra preço cheio (004) ou desconta crédito proporcional? → A: Crédito
  proporcional conforme a skill, substituindo a regra "sem pró-rata" da 004/005 (US7, FR-025 a FR-027).

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Pagar com cartão sem sair do Pontua (Priority: P1)

O responsável escolhe um plano pago (na página do plano ou no cadastro vindo da landing), escolhe
cartão de crédito e digita os dados do cartão e do titular num formulário do próprio Pontua. Ao
enviar, vê na mesma tela se o pagamento foi aprovado, recusado ou está em análise. Não existe mais
página externa nem tela de "voltando do pagamento".

**Why this priority**: o redirecionamento é a maior diferença em relação ao padrão, interrompe o
fluxo (sobretudo no celular, onde a volta ao PWA falha com frequência) e expõe a instituição de
pagamento.

**Independent Test**: no ambiente de testes, uma empresa no Grátis contrata o Equipe mensal com um
cartão de teste aprovado, sem sair do Pontua em nenhum momento, e consegue criar a primeira equipe.

**Acceptance Scenarios**:

1. **Given** o responsável na etapa de pagamento, **When** escolhe cartão de crédito, **Then** vê um
   formulário com número, nome impresso, validade, código de segurança e dados do titular (nome,
   e-mail, CPF/CNPJ, CEP, número do endereço e telefone), dentro do Pontua.
2. **Given** dados de cartão válidos e aprovados, **When** o responsável paga, **Then** a confirmação
   aparece na mesma tela e o plano muda na hora.
3. **Given** um cartão recusado, **When** o responsável paga, **Then** o plano não muda, aparece "O
   cartão foi recusado. Use outro cartão." e o formulário continua aberto para nova tentativa, com os
   campos do cartão limpos.
4. **Given** dados digitados com erro (número que não passa na verificação, validade vencida, código
   de segurança com tamanho errado, CEP ou telefone inválidos), **When** o responsável tenta pagar,
   **Then** o erro aparece no campo antes de qualquer cobrança.
5. **Given** um pagamento em análise de risco, **When** o responsável paga, **Then** vê "Aguardando
   confirmação" e a tela atualiza sozinha quando a análise termina.
6. **Given** o botão de pagar já clicado, **When** o responsável clica de novo ou abre a mesma
   contratação em outra aba, **Then** nenhuma segunda cobrança é criada; a segunda tentativa mostra a
   cobrança já existente.

---

### User Story 2 - PIX e boleto inteiramente no Pontua (Priority: P1)

Com PIX, o responsável vê o QR Code e o código copia e cola no Pontua. Com boleto, vê a linha
digitável e baixa o PDF por um link do próprio Pontua. A tela acompanha a situação sozinha e mostra a
confirmação assim que o pagamento é compensado.

**Why this priority**: completa a regra de "sem redirecionamento" e é o meio mais usado por pequenas
empresas.

**Independent Test**: no ambiente de testes, gerar um boleto, baixar o PDF pelo link do Pontua
(conferindo que o endereço é do Pontua), simular o pagamento e ver a tela mudar para "Pagamento
confirmado" sem recarregar.

**Acceptance Scenarios**:

1. **Given** PIX escolhido, **When** a cobrança é gerada, **Then** aparecem o QR Code, o botão
   "Copiar código PIX", o valor e a validade (24 horas).
2. **Given** boleto escolhido, **When** a cobrança é gerada, **Then** aparecem a linha digitável com
   "Copiar", o vencimento (hoje + 3 dias) e "Baixar boleto (PDF)", servido pelo Pontua apenas ao
   responsável da empresa.
3. **Given** uma cobrança aguardando pagamento com a tela aberta, **When** ela é paga, **Then** a tela
   mostra "Pagamento confirmado" em poucos segundos e atualiza o plano sem recarregar a página.
4. **Given** uma cobrança pendente, **When** o responsável escolhe "Cancelar", **Then** a cobrança é
   cancelada e ele pode gerar outra, com outro meio se quiser.

---

### User Story 3 - Plano liberado uma única vez, mesmo com avisos perdidos (Priority: P1)

O plano só muda depois que o pagamento é conferido na instituição de pagamento, com o valor igual ao
cobrado, e cada pagamento é aplicado uma única vez. Se o aviso de pagamento não chegar, uma rotina em
segundo plano descobre o pagamento e aplica o plano sem ninguém abrir o app.

**Why this priority**: protege a receita e a confiança: nem plano liberado sem pagamento, nem pagamento
sem plano.

**Independent Test**: no ambiente de testes, com o recebimento de avisos desligado, pagar uma cobrança
por PIX, fechar o app e verificar que o plano muda em até 15 minutos.

**Acceptance Scenarios**:

1. **Given** um pagamento confirmado cujo aviso não chegou, **When** a rotina de conciliação roda,
   **Then** o plano é aplicado e o histórico registra a troca uma única vez.
2. **Given** um pagamento confirmado com valor diferente do cobrado, **When** é conferido, **Then** o
   plano não muda e a cobrança fica "Em revisão" para a equipe do Pontua tratar.
3. **Given** o mesmo pagamento aplicado pela tela, pelo aviso e pela conciliação ao mesmo tempo,
   **When** os três terminam, **Then** o plano muda uma vez e há um único registro no histórico.
4. **Given** um aviso sem a credencial combinada, **When** chega, **Then** é recusado sem que o
   conteúdo seja lido.
5. **Given** um aviso autenticado com conteúdo inválido, de cobrança desconhecida ou que gera erro de
   negócio, **When** chega, **Then** é registrado com o resultado e respondido como recebido, para não
   travar a fila de avisos.
6. **Given** uma renovação gerada pela assinatura recorrente, **When** o aviso de criação não chega,
   **Then** a rotina diária registra a cobrança no Pontua e envia o e-mail ao responsável.

---

### User Story 4 - Instituição de pagamento invisível (Priority: P2)

Quem usa o Pontua ou inspeciona o site, os e-mails e as respostas da API não descobre, pelo próprio
Pontua, qual instituição de pagamento está por trás. Os textos falam em "instituição de pagamento
parceira, com certificação PCI-DSS".

**Why this priority**: uma falha divulgada na instituição de pagamento não deve apontar o Pontua como
alvo; é redução de superfície, não bloqueia a cobrança.

**Independent Test**: buscar o nome da instituição de pagamento no site publicado (código e textos), nos
e-mails de cobrança, nas respostas da API e nos endereços públicos: nenhuma ocorrência.

**Acceptance Scenarios**:

1. **Given** qualquer tela de plano, cadastro ou pagamento, **When** o usuário a lê, **Then** não vê o
   nome da instituição; vê "Pagamentos processados por instituição de pagamento parceira, com
   certificação PCI-DSS.".
2. **Given** um erro vindo da instituição de pagamento, **When** chega ao usuário, **Then** é uma
   mensagem fixa do Pontua, nunca a mensagem original.
3. **Given** qualquer resposta da API, **When** inspecionada, **Then** não contém identificadores,
   endereços nem nomes de campo da instituição.
4. **Given** as cobranças de renovação, **When** geradas, **Then** quem avisa o responsável é o
   Pontua (e-mail com link para a página do plano), e a instituição não envia e-mails nem SMS ao
   pagador.

---

### User Story 5 - Pagamento desligável e secrets padronizados (Priority: P2)

A equipe do Pontua configura o pagamento por secrets com nomes neutros e padronizados, validados na
pipeline. Sem a chave, o sistema sobe com o pagamento desligado: quem tenta contratar vê que o
pagamento está temporariamente indisponível, e todo o resto (marcar ponto, consultar plano, downgrade,
cancelamento) funciona.

**Why this priority**: evita que uma configuração faltando derrube o ponto eletrônico inteiro e
padroniza a operação entre os projetos.

**Independent Test**: subir a API em homologação sem a chave: o ponto funciona, a página do plano mostra
as opções de pagamento desabilitadas com a dica, e contratar responde "Pagamento temporariamente
indisponível.".

**Acceptance Scenarios**:

1. **Given** a chave ausente, **When** a API sobe, **Then** sobe normalmente com o pagamento desligado.
2. **Given** o pagamento desligado, **When** alguém tenta contratar ou trocar para plano pago, **Then**
   recebe "Pagamento temporariamente indisponível. Tente de novo mais tarde." e nada é cobrado.
3. **Given** uma chave de testes no deploy de produção (ou de produção no de homologação), **When** a
   pipeline roda, **Then** ela falha citando o nome do secret, sem mostrar o valor.
4. **Given** a chave presente sem o token de avisos, **When** a pipeline roda, **Then** falha.

---

### User Story 6 - Cartão salvo para as próximas cobranças (Priority: P3)

Ao pagar com cartão, o responsável pode marcar "Salvar este cartão para as próximas compras"
(desmarcada por padrão). Nas próximas contratações, o cartão salvo aparece selecionado ("Visa ••••
4242") e o pagamento é feito sem redigitar o cartão nem o código de segurança. O responsável vê e
remove o cartão salvo na página do plano.

**Why this priority**: conveniência para renovações e novas contratações; não bloqueia o pagamento.

**Independent Test**: pagar com a caixa marcada, contratar outra troca de plano usando o cartão salvo
sem digitar nada, depois removê-lo.

**Acceptance Scenarios**:

1. **Given** a caixa desmarcada, **When** o pagamento é feito, **Then** nada do cartão fica guardado
   além da bandeira e do final na cobrança.
2. **Given** a caixa marcada e o pagamento aceito, **When** termina, **Then** o cartão fica salvo para a
   empresa; se não for possível salvá-lo, a compra segue e aparece "Não foi possível salvar o cartão.
   A compra foi concluída normalmente.".
3. **Given** um cartão salvo recusado, **When** o responsável paga, **Then** aparece "O cartão salvo foi
   recusado. Use outro cartão.", o cartão continua salvo e o formulário de outro cartão abre.
4. **Given** o responsável remove o cartão, **When** confirma "Remover o cartão salvo? As assinaturas já
   ativas continuam cobrando no cartão delas.", **Then** o cartão é apagado.
5. **Given** o CPF/CNPJ de cobrança da empresa alterado, **When** salvo, **Then** o cartão salvo é
   apagado.

---

### User Story 7 - Upgrade com crédito proporcional (Priority: P3)

Ao subir de plano ou trocar de mensal para anual no meio da vigência, o responsável vê uma prévia com o
preço cheio, o crédito pelos dias não usados do plano atual e o total a pagar, e paga só a diferença
na primeira cobrança do novo plano.

**Why this priority**: torna o upgrade justo e estimula a troca; o upgrade já funciona sem ele.

**Independent Test**: no 10º dia de um Equipe mensal pago, simular upgrade para Empresa mensal e
conferir que o total é o preço do Empresa menos 20/30 do valor pago no Equipe, respeitando o mínimo.

**Acceptance Scenarios**:

1. **Given** um plano pago em vigor, **When** o responsável escolhe um plano maior, **Then** vê preço
   cheio, crédito, dias restantes, total e data da próxima cobrança antes de pagar.
2. **Given** crédito maior que o preço cheio menos o mínimo, **When** calculado, **Then** o total é o
   valor mínimo por cobrança (R$ 5,00) e o excedente não vira saldo.
3. **Given** a empresa bloqueada por falta de pagamento, **When** escolhe um plano maior, **Then** o
   crédito é zero.
4. **Given** a primeira cobrança do novo plano paga, **When** chega a renovação, **Then** ela vem com o
   preço cheio do novo plano.

---

### Edge Cases

- **Cobranças pendentes criadas antes desta versão** (com página externa): continuam válidas; o Pontua
  mostra para elas o PIX ou boleto gerado e, se for cartão pendente, permite cancelar e pagar de novo no
  formulário próprio. Nenhum link externo é exibido.
- **Assinaturas em cartão criadas antes desta versão**: continuam renovando no cartão já cadastrado
  nelas; nenhum cartão é considerado "salvo" por isso.
- **Aviso enviado para o endereço antigo** durante a troca do cadastro de avisos: perdido sem prejuízo,
  porque a conciliação aplica o pagamento.
- **Instituição fora do ar ou lenta** ao pagar com cartão: "Pagamento temporariamente indisponível.
  Tente de novo mais tarde."; a tentativa é cancelada e nada fica pela metade.
- **Erro de dados do cartão que não é recusa** (ex.: dado rejeitado pela instituição): "Não foi possível
  processar o cartão. Confira os dados."; nunca há reenvio automático.
- **Cobrança vence sem pagamento (PIX ou boleto)**: fica "Expirada"; o responsável gera outra.
- **Estorno ou contestação** de cobrança paga: tratado como falta de pagamento do período (regra da 005).
- **Pagamento confirmado de cobrança já cancelada no Pontua**: estornado sem mudar o plano (regra da 005).
- **Empresa com assinatura pendente** (upgrade aguardando pagamento) que tenta outro upgrade: o Pontua
  relê a pendente; se ela já terminou, segue; senão informa que já há uma contratação aguardando
  pagamento, com opção de cancelá-la.
- **Membro que não é o responsável**: vê a situação do plano, sem valores, botões de pagar, cartão salvo
  nem boleto.
- **Vários servidores da API** rodando ao mesmo tempo: a trava contra cobrança duplicada e a aplicação
  única valem entre servidores, não só dentro de um.
- **Dados do cartão no aparelho**: nunca ficam guardados no navegador (nem após recarregar a página ou
  fechar o formulário).

## Requirements *(mandatory)*

### Functional Requirements

**Sem redirecionamento**

- **FR-001**: PIX, boleto e cartão de crédito MUST ser pagos inteiramente dentro do Pontua; nenhuma
  página da instituição de pagamento é aberta, nem em nova aba nem embutida.
- **FR-002**: O pagamento com cartão MUST usar um formulário do Pontua que envia os dados do cartão e do
  titular numa única requisição, validados (verificação do número, validade não vencida, código de
  segurança de 3 ou 4 dígitos, CPF/CNPJ pelo dígito verificador, CEP de 8 dígitos, telefone de 10 ou 11)
  antes de qualquer cobrança. Pagamento à vista, sem parcelamento; cartão de débito não é oferecido.
- **FR-003**: O PDF do boleto MUST ser servido pelo próprio Pontua, só ao responsável da empresa.
- **FR-004**: A tela de retorno da página externa e o aviso "você vai sair do Pontua" MUST deixar de
  existir; endereços antigos de retorno levam à página do plano.
- **FR-005**: Enquanto a cobrança está pendente com a tela aberta, o Pontua MUST atualizar a situação a
  cada 3 segundos por até 30 minutos e mostrar a confirmação sem recarregar a página.

**Liberação conferida e única**

- **FR-006**: O plano MUST mudar só depois que a cobrança for relida na instituição de pagamento com
  situação confirmada ou recebida **e** valor igual ao registrado na cobrança; valor divergente deixa a
  cobrança "Em revisão" sem liberar nada.
- **FR-007**: Cada pagamento MUST ser aplicado uma única vez, ainda que confirmado ao mesmo tempo pela
  tela, pelo aviso e pela conciliação, e mesmo com vários servidores.
- **FR-008**: Cada empresa MUST ter no máximo uma cobrança de contratação pendente; nova tentativa igual
  devolve a pendente existente em vez de criar outra.
- **FR-009**: O valor de cada cobrança MUST ser calculado pelo servidor e gravado na cobrança; mudança de
  preço posterior não altera cobranças já criadas.

**Avisos e conciliação**

- **FR-010**: Os avisos da instituição de pagamento MUST ser recebidos num endereço neutro, autenticados
  por credencial comparada em tempo constante antes de ler o conteúdo, registrados uma única vez por
  identificador e sempre respondidos como recebidos depois de autenticados.
- **FR-011**: O conteúdo dos avisos MUST NOT ser gravado nem registrado em log; guarda-se só
  identificador, tipo, cobrança relacionada, resultado e datas.
- **FR-012**: Uma rotina em segundo plano MUST, a cada 10 minutos (primeira rodada 1 minuto após subir),
  reler as cobranças pendentes há mais de 5 minutos e aplicar o resultado; e, uma vez por dia a partir
  das 06:00 UTC, registrar renovações geradas sem aviso, conferir e corrigir valor e vencimento das
  assinaturas recorrentes e aplicar downgrades e cancelamentos com data vencida.
- **FR-013**: A rotina MUST tratar cada cobrança isoladamente (um erro não interrompe as demais) e, com
  o pagamento desligado, executar só as partes que não falam com a instituição.

**Instituição invisível**

- **FR-014**: O nome da instituição de pagamento MUST NOT aparecer em telas, textos legais exibidos,
  e-mails, mensagens de erro, endereços públicos, respostas da API, nomes de campos de resposta,
  cabeçalhos, código publicado do site, nomes de secrets nem nomes de colunas do banco; pode aparecer
  só na camada de integração do servidor, na sua configuração e em logs internos.
- **FR-015**: Respostas da API MUST NOT conter identificadores nem endereços da instituição; as
  cobranças são identificadas pelo id do Pontua.
- **FR-016**: Erros da instituição MUST virar mensagens fixas do Pontua por tipo de erro (recusa, dado
  rejeitado, indisponibilidade, cartão salvo indisponível).
- **FR-017**: O cadastro do pagador na instituição MUST ter as notificações da instituição desligadas;
  os avisos de cobrança, renovação, atraso e confirmação MUST ser e-mails do Pontua, com links só para
  páginas do Pontua.

**Dados sensíveis**

- **FR-018**: Número do cartão, código de segurança, validade e dados do titular (CEP, número do
  endereço, telefone) MUST ser repassados à instituição na mesma requisição e descartados; nunca
  gravados em banco, arquivo, cache, fila, exceção, log, resposta, armazenamento do navegador ou estado
  global do site. Isso substitui o FR-023 da 005 ("dados de cartão trafegam apenas para o Asaas").
- **FR-019**: Do cartão, o Pontua MUST guardar e exibir apenas bandeira e quatro últimos dígitos.
- **FR-020**: Erros de leitura de requisições com cartão ou CPF/CNPJ MUST responder mensagem fixa, sem
  repetir os valores enviados.
- **FR-021**: CPF/CNPJ MUST aparecer sempre mascarado em telas, respostas e logs depois de salvo.

**Cartão salvo**

- **FR-022**: Com consentimento explícito (caixa desmarcada por padrão), o Pontua MUST guardar só uma
  referência segura do cartão, cifrada, mais bandeira e final; um cartão salvo por empresa; salvar outro
  substitui.
- **FR-023**: O cartão salvo MUST poder ser usado em contratações e na troca do cartão da assinatura sem
  pedir o código de segurança, e removido pelo responsável a qualquer momento.
- **FR-024**: O cartão salvo MUST ser apagado quando: o responsável remove; o CPF/CNPJ de cobrança muda;
  ele deixa de corresponder ao cadastro do pagador; ou a cobrança que o salvou termina sem pagamento.
  Remover o cartão não altera assinaturas em andamento.

**Upgrade com crédito**

- **FR-025**: Upgrade e troca de mensal para anual MUST cobrar na primeira cobrança o preço cheio menos o
  crédito proporcional aos dias não usados do período pago (dias em data de Brasília; o dia do início e
  o da troca contam como usados), com mínimo de R$ 5,00 e sem saldo do excedente; crédito zero com a
  empresa bloqueada. Substitui a premissa "sem pró-rata" da 005.
- **FR-026**: Antes de pagar, o responsável MUST ver a prévia (preço cheio, crédito, dias restantes,
  total, mínimo aplicado e próxima cobrança), recalculada pelo servidor no momento da cobrança.
- **FR-027**: A partir da segunda cobrança do novo plano, o valor MUST ser o preço cheio.

**Pagamento desligável e configuração**

- **FR-028**: Sem a chave da instituição, a API MUST subir com o pagamento desligado: ações que cobram
  respondem "Pagamento temporariamente indisponível. Tente de novo mais tarde."; consulta, downgrade,
  cancelamento, bloqueio e marcação de ponto continuam funcionando; a interface desabilita os meios de
  pagamento com essa dica. Isso substitui o cenário 3 da US5 da 005 (recusar a subida).
- **FR-029**: Os secrets MUST seguir os nomes padronizados e neutros (`PONTUA_PAYMENT_API_KEY`,
  `PONTUA_PAYMENT_WEBHOOK_TOKEN` e, se houver cartão salvo, `PONTUA_SECRET_ENCRYPTION_KEY`; em
  homologação, os mesmos com `PONTUA_HOMOLOG_`), opcionais, e a pipeline MUST recusar chave do ambiente
  errado, chave sem token de avisos e, em homologação, valores iguais aos de produção.
- **FR-030**: O endereço de avisos MUST ser cadastrado na instituição em cada ambiente com o novo
  endereço neutro e a credencial do respectivo secret.

**Continuidade**

- **FR-031**: Catálogo, preços, limites, agendamento de downgrade, bloqueio por falta de pagamento,
  fluxo de cadastro com plano pago (006) e regras de vigência (salvo FR-025 a FR-027) MUST continuar
  como estão.
- **FR-032**: Cobranças, assinaturas e dados de cobrança existentes MUST ser preservados na migração,
  com as colunas renomeadas para nomes neutros.

### Key Entities

- **Dados de cobrança da empresa**: nome, CPF/CNPJ (mascarado), e-mail de cobrança e a referência do
  pagador na instituição (só servidor). Um por empresa.
- **Cobrança**: empresa, motivo (contratação, troca de periodicidade, renovação), plano, periodicidade,
  valor gravado, crédito aplicado, meio, bandeira e final do cartão, vencimento, situação (aguardando,
  paga, recusada, expirada, cancelada, estornada, em revisão), quando foi aplicada, quando foi
  conferida pela última vez e a referência na instituição (só servidor).
- **Aviso recebido**: identificador único, tipo, cobrança relacionada, resultado (aplicado, duplicado,
  ignorado, cobrança desconhecida, erro) e datas; sem o conteúdo.
- **Cartão salvo**: empresa, referência segura cifrada, bandeira, final, data em que foi
  salvo e cobrança que o salvou.
- **Assinatura da empresa (004/005)**: ganha o valor cheio da renovação (distinto do valor da primeira
  cobrança com crédito) e mantém o estado de bloqueio.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: 100% dos pagamentos (PIX, boleto e cartão) concluídos sem que o usuário saia do Pontua.
- **SC-002**: Um responsável contrata um plano pago com cartão, do início ao plano ativo, em menos de 2
  minutos.
- **SC-003**: Com o recebimento de avisos desligado, 100% dos pagamentos confirmados são aplicados em até
  15 minutos sem ação do usuário.
- **SC-004**: Zero planos liberados com valor divergente ou sem conferência; zero pagamentos aplicados
  duas vezes em testes de concorrência.
- **SC-005**: Zero ocorrências do nome da instituição de pagamento, de seus identificadores ou endereços
  no site publicado, nos e-mails, nas respostas da API e nos endereços públicos.
- **SC-006**: Zero ocorrências de número do cartão, código de segurança ou referência do cartão em claro
  em logs, banco e respostas, verificado por teste automatizado.
- **SC-007**: Sem a chave configurada, 100% das marcações de ponto e consultas continuam funcionando.
- **SC-008**: Todos os testes de regras de plano, limite, bloqueio e cadastro com plano pago das features
  004 a 006 continuam passando.

## Assumptions

- **Pagador é a empresa**: o padrão prevê um pagador por usuário; no Pontua continua sendo a empresa
  (dados de cobrança da 005), e "só o dono paga" equivale a "só o responsável da empresa paga".
- **Bloqueio da 005 = conta congelada do padrão**: mantém-se a regra de bloqueio da 005 (marcação e
  criação recusadas, dados preservados, downgrade para o Grátis desbloqueia), que já atende ao padrão.
- **Vigência**: mantém-se a regra de vigência da 004/005 (mensal e anual a partir da confirmação; renovação
  paga em dia não perde dias); a adoção do período fixo de 30 dias do padrão fica fora desta feature.
- **Prazos**: PIX válido por 24 horas; boleto vence em hoje + 3 dias corridos; datas de negócio em
  horário de Brasília.
- **Valor mínimo** por cobrança: R$ 5,00.
- **Produção já usa o ambiente real** da instituição; os testes automatizados nunca usam a conta real, e
  o roteiro manual é executado em homologação, no ambiente de testes.
- **Exposição residual aceita**: o PIX, o boleto e a fatura do cartão identificam o recebedor; isso é do
  arranjo de pagamento e não é alterado.
- **Textos legais** citam "instituição de pagamento parceira, certificada PCI-DSS"; se o jurídico exigir
  nomear o operador, isso será tratado à parte.
- **Criação dos secrets e recadastro do endereço de avisos** na instituição são feitos pela equipe do
  Pontua, com autorização do responsável pela conta, como passo de implantação.
- **Nota fiscal, cupons e parcelamento** ficam fora do escopo.
