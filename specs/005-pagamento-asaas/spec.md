# Feature Specification: Pagamento real dos planos pelo Asaas

**Feature Branch**: `005-pagamento-asaas`
**Created**: 2026-12-03
**Status**: Draft
**Input**: User description: "implemente o pagamento pelo asaas usando o sandbox inicialmente, use a
skill /dotnet-asaas"

## Contexto

A feature 004 criou os planos (Grátis, Equipe, Empresa e Ilimitado), os limites e a troca de plano,
com um pagamento **simulado** que sempre aprova. Esta feature substitui a simulação por cobrança
real feita pelo **Asaas**, sem mudar as regras de plano, limites, agendamento de downgrade nem o
catálogo da 004 (SC-006 da 004).

1. **Contratar e trocar de plano** passa a gerar uma cobrança de verdade; o plano só muda quando o
   pagamento é confirmado.
2. **Renovação** ao fim da vigência passa a ser cobrada.
3. **Falta de pagamento** passa a ter consequência para o plano da empresa.
4. **Ambiente de testes primeiro**: a integração começa apontando para o ambiente de testes
   (sandbox) do Asaas em todos os ambientes do Pontua, inclusive produção; a troca para o ambiente
   real é uma mudança de configuração, sem nova versão do sistema.

Catálogo, preços e descontos continuam os da 004.

> **Atualização (feature 008-pagamento-padrao-skill, 2026-12-10)**: vários pontos desta spec foram
> substituídos pela [008](../008-pagamento-padrao-skill/spec.md): cartão digitado no próprio Pontua em
> vez da fatura externa (substitui FR-023: os dados do cartão passam pela API, sem persistência); boleto e
> PIX sem links externos; aviso de pagamento em `/api/webhooks/payments`; sem a chave a API sobe com o
> pagamento desligado (substitui o cenário 3 da US5 e parte do FR-020); e-mails de cobrança enviados pelo
> Pontua; upgrade com crédito proporcional (substitui a premissa "Sem pró-rata"); cartão salvo por empresa.

## Clarifications

### Session 2026-12-03

- Q: Quais meios de pagamento? → A: PIX, boleto e cartão de crédito (FR-004).
- Q: Como a renovação é cobrada? → A: Assinatura recorrente no Asaas: o cartão é cobrado
  automaticamente e, para PIX/boleto, o Asaas gera a cobrança antes do vencimento e envia ao
  e-mail de cobrança; downgrade para o Grátis encerra a assinatura (US2, FR-011).
- Q: O que acontece quando a renovação não é paga? → A: A empresa fica **bloqueada** até pagar:
  ninguém marca ponto nem cadastra nada novo; o responsável só pode pagar, desativar ou excluir
  (equipes, membros, cargos, convites) até caber no Grátis e então fazer o downgrade para o Grátis,
  que desbloqueia (US3, FR-012 a FR-013c).

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Contratar um plano pago com pagamento real (Priority: P1)

O responsável pela empresa escolhe um plano pago e a periodicidade, informa os dados de cobrança
(nome e CPF ou CNPJ, uma única vez) e paga pelo meio escolhido. Quando o pagamento é confirmado, a
empresa passa ao novo plano e os novos limites valem na hora.

**Why this priority**: é o que transforma os planos em receita; sem isso nada mais desta feature
tem valor.

**Independent Test**: no ambiente de testes, uma empresa no Grátis contrata o Equipe mensal, paga
pelo meio escolhido e, após a confirmação, consegue criar a primeira equipe.

**Acceptance Scenarios**:

1. **Given** uma empresa no Grátis sem dados de cobrança, **When** o responsável escolhe Equipe
   mensal, **Then** o sistema pede nome e CPF ou CNPJ de quem paga antes de cobrar e guarda esses
   dados para as próximas cobranças.
2. **Given** dados de cobrança informados, **When** o responsável confirma o pagamento por um meio
   de confirmação imediata e ele é aprovado, **Then** o plano muda na hora, a vigência começa no
   dia e aparece "Plano alterado para Equipe.".
3. **Given** um meio de pagamento que não confirma na hora, **When** o responsável confirma,
   **Then** o sistema mostra as instruções de pagamento (código para copiar e, quando houver,
   imagem ou documento) e a situação "Aguardando pagamento"; o plano continua o atual até a
   confirmação.
4. **Given** uma cobrança aguardando pagamento, **When** o Asaas avisa que ela foi paga, **Then**
   o plano muda sozinho, sem o responsável precisar voltar ao app, e o histórico registra a troca.
5. **Given** um pagamento recusado, **When** o responsável confirma, **Then** o plano não muda e
   aparece o motivo em linguagem simples com a opção de tentar de novo.
6. **Given** um upgrade de Equipe para Empresa no meio da vigência, **When** o pagamento é
   confirmado, **Then** vale a regra da 004: troca imediata e vigência recomeçando na data da
   confirmação.

---

### User Story 2 - Renovação cobrada ao fim da vigência (Priority: P1)

Ao fim do período pago, a empresa é cobrada pelo próximo período do mesmo plano (ou do plano
agendado no downgrade) sem precisar contratar de novo.

**Why this priority**: sem renovação cobrada, cada contratação vale só um período, e a receita
recorrente não existe.

**Independent Test**: no ambiente de testes, uma empresa no Equipe mensal chega ao vencimento, a
cobrança do novo período é gerada, paga, e a vigência avança um mês.

**Acceptance Scenarios**:

1. **Given** uma empresa com plano pago, **When** se aproxima o fim da vigência, **Then** a
   cobrança do próximo período é gerada automaticamente pela assinatura recorrente: no cartão,
   cobrada sozinha no vencimento; em PIX ou boleto, gerada antes do vencimento, enviada ao e-mail
   de cobrança e também disponível no app.
2. **Given** a renovação paga, **When** a confirmação chega, **Then** a vigência avança um período
   e o histórico registra "Renovação".
3. **Given** um downgrade agendado para um plano pago, **When** chega a data, **Then** a cobrança
   gerada é a do plano de destino.
4. **Given** um downgrade agendado para o Grátis, **When** chega a data, **Then** nenhuma cobrança
   é gerada e as cobranças futuras param.

---

### User Story 3 - Bloqueio por falta de pagamento (Priority: P2)

Quando a renovação vence sem pagamento, a empresa fica bloqueada: ninguém marca ponto nem cadastra
nada novo. O responsável só pode pagar ou reduzir a empresa aos limites do Grátis e fazer o
downgrade para o Grátis, que desbloqueia.

**Why this priority**: sem consequência, a empresa usa o plano pago sem pagar; mas é menos
frequente que contratar e renovar.

**Independent Test**: no ambiente de testes, uma renovação vence sem pagamento; o colaborador não
consegue marcar ponto; o responsável paga e tudo volta a funcionar. Em outro teste, o responsável
exclui equipes e desativa pessoas até caber no Grátis, faz o downgrade e a empresa é desbloqueada.

**Acceptance Scenarios**:

1. **Given** a renovação de uma empresa vence sem pagamento, **When** qualquer membro abre o app,
   **Then** vê que a empresa está bloqueada por pagamento pendente; o responsável vê também o valor,
   o vencimento e o acesso para pagar, e os demais veem "Fale com o responsável pela empresa".
2. **Given** a empresa bloqueada, **When** um colaborador tenta marcar ponto, **Then** a marcação é
   recusada com a mensagem de bloqueio.
3. **Given** a empresa bloqueada, **When** alguém tenta criar equipe, cargo, convite, ajuste,
   solicitação ou qualquer outro registro novo, ou reativar um membro, **Then** a ação é recusada
   com a mensagem de bloqueio.
4. **Given** a empresa bloqueada, **When** o responsável desativa membros, exclui equipes, exclui ou
   arquiva cargos ou revoga convites, **Then** a ação é aceita.
5. **Given** a empresa bloqueada e dentro dos limites do Grátis, **When** o responsável escolhe o
   Grátis, **Then** o downgrade vale na hora (sem esperar o fim de vigência), a assinatura
   recorrente é encerrada, a cobrança vencida é cancelada e a empresa é desbloqueada.
6. **Given** a empresa bloqueada e acima dos limites do Grátis, **When** o responsável escolhe o
   Grátis, **Then** o downgrade é recusado informando o que falta remover (regra da 004).
7. **Given** a empresa bloqueada, **When** o pagamento vencido é confirmado, **Then** a empresa é
   desbloqueada na hora e o novo período conta a partir do fim da vigência anterior.

---

### User Story 4 - Acompanhar cobranças (Priority: P3)

O responsável vê as cobranças da empresa (pagas, pendentes, vencidas, estornadas) com valor,
vencimento, meio de pagamento e acesso ao comprovante ou às instruções de pagamento.

**Why this priority**: dá transparência e reduz dúvidas, mas o plano funciona sem esta tela.

**Independent Test**: depois de contratar e renovar no ambiente de testes, a lista mostra as duas
cobranças com a situação correta.

**Acceptance Scenarios**:

1. **Given** cobranças existentes, **When** o responsável abre o histórico de cobranças, **Then**
   vê cada uma com valor, vencimento, meio, situação e link do comprovante ou instruções.
2. **Given** um membro que não é o responsável, **When** abre a página do plano, **Then** não vê
   valores, dados de cobrança nem cobranças.

---

### User Story 5 - Ambiente de testes e troca para produção (Priority: P2)

A equipe do Pontua opera a cobrança no ambiente de testes do Asaas e, quando decidir, aponta para
o ambiente real só mudando a configuração.

**Why this priority**: o pedido é começar no sandbox; a troca segura evita cobrar de verdade por
engano (ou deixar de cobrar).

**Independent Test**: com a configuração de testes, a página do plano mostra o aviso de ambiente de
testes e nenhuma cobrança real é criada; trocar para a configuração real remove o aviso.

**Acceptance Scenarios**:

1. **Given** a configuração de testes, **When** qualquer pessoa abre a página do plano, **Then**
   vê "Ambiente de testes: nenhuma cobrança real é feita." no lugar do aviso de pagamento
   simulado da 004.
2. **Given** uma chave de acesso do ambiente de testes com a configuração apontando para o
   ambiente real (ou o contrário), **When** o sistema sobe, **Then** ele recusa a configuração e
   informa o erro sem mostrar a chave.
3. **Given** a falta da configuração do Asaas, **When** o sistema sobe em produção, **Then** ele
   recusa a subida em vez de voltar silenciosamente ao pagamento simulado.

---

### Edge Cases

- **Aviso de pagamento repetido ou fora de ordem**: o mesmo aviso do Asaas recebido duas vezes
  não troca o plano duas vezes nem duplica o histórico; um aviso de cobrança já tratada é ignorado.
- **Aviso falso**: aviso sem a credencial combinada com o Asaas é recusado e não muda nada.
- **Asaas fora do ar** na hora de contratar: o plano não muda e aparece "Não foi possível falar com
  o serviço de pagamento. Tente de novo em instantes."; nenhuma cobrança fica pela metade sem
  registro.
- **Cobrança pendente e nova tentativa**: com uma cobrança de troca de plano aguardando pagamento,
  escolher outro plano cancela a pendente antes de gerar a nova; nunca há duas cobranças de troca
  pendentes para a mesma empresa.
- **Instruções expiradas**: o código de pagamento instantâneo ou o boleto vencido sem pagamento
  cancela a tentativa; o responsável pode gerar outra.
- **Pagamento confirmado depois que a empresa mudou de ideia** (ex.: pagou uma cobrança já
  cancelada): o valor é estornado e o plano não muda.
- **Estorno ou contestação** de uma cobrança já confirmada: tratado como falta de pagamento do
  período (US3).
- **Limites durante a cobrança pendente**: enquanto aguarda pagamento, valem os limites do plano
  atual; o upgrade só libera limites após a confirmação.
- **CPF/CNPJ inválido**: recusado antes de chamar o Asaas, com mensagem no campo.
- **Marcações offline durante o bloqueio**: marcações registradas no aparelho antes do início do
  bloqueio e enviadas depois são aceitas; as feitas depois do início do bloqueio são recusadas e o
  app informa o colaborador.
- **Empresa do Grátis** nunca é bloqueada.
- **Membro de várias empresas**: o bloqueio vale só para a empresa inadimplente; nas demais tudo
  funciona.
- **Cartão recusado na renovação**: o Asaas tenta de novo conforme as regras dele; o bloqueio só
  começa quando a cobrança vence sem pagamento.
- **Responsável transferido**: os dados de cobrança pertencem à empresa, não à pessoa; o novo
  responsável pode alterá-los.
- **Empresas que contrataram planos com o pagamento simulado da 004**: mantêm o plano até o fim da
  vigência atual; a renovação já é cobrada pelo Asaas.

## Requirements *(mandatory)*

### Functional Requirements

**Dados de cobrança**

- **FR-001**: Antes da primeira cobrança, o sistema MUST pedir ao responsável nome (ou razão
  social), CPF ou CNPJ e e-mail para cobrança da empresa, validar o CPF/CNPJ e guardá-los para as
  próximas cobranças; o responsável MUST poder alterá-los depois.
- **FR-002**: O sistema MUST manter a empresa cadastrada como cliente no Asaas uma única vez,
  reaproveitando o cadastro nas próximas cobranças.

**Contratação e troca**

- **FR-003**: Upgrade, troca de periodicidade e renovação MUST gerar cobrança real no Asaas com o
  valor do catálogo da 004 para o plano e a periodicidade escolhidos.
- **FR-004**: O responsável MUST poder pagar por PIX, boleto ou cartão de crédito, escolhendo o meio
  a cada contratação e podendo trocar o meio usado na renovação.
- **FR-005**: O plano MUST mudar somente quando o Asaas confirmar o pagamento, seja na resposta da
  cobrança (pagamento aprovado na hora) ou por aviso posterior do Asaas.
- **FR-006**: Para pagamento que não confirma na hora, o sistema MUST mostrar as instruções de
  pagamento e a situação "Aguardando pagamento" até a confirmação, o vencimento ou o cancelamento.
- **FR-007**: Cada empresa MUST ter no máximo uma cobrança de troca de plano pendente; nova
  escolha cancela a anterior no Asaas.
- **FR-008**: Pagamento recusado MUST manter o plano atual e mostrar o motivo em linguagem simples.
- **FR-009**: Downgrade para o Grátis MUST NOT gerar cobrança e MUST encerrar as cobranças futuras
  na data em que passa a valer.
- **FR-010**: As regras de troca da 004 (upgrade imediato, downgrade agendado para o fim da
  vigência, cancelamento do agendamento, bloqueio de downgrade acima dos limites) MUST continuar
  valendo sem alteração.

**Renovação e bloqueio**

- **FR-011**: Plano pago MUST ser renovado por assinatura recorrente no Asaas, no plano vigente ou
  no plano agendado no downgrade (US2); downgrade para o Grátis e downgrade para plano pago MUST
  encerrar ou ajustar a assinatura na data em que valem.
- **FR-012**: Quando a cobrança de renovação vence sem pagamento, a empresa MUST ficar
  **bloqueada** até o pagamento ser confirmado ou até o downgrade para o Grátis.
- **FR-013**: Com a empresa bloqueada, o sistema MUST recusar marcação de ponto e toda criação ou
  reativação (equipes, cargos, convites, aceite de convite, ajustes, solicitações, reativar membro,
  upgrade de plano pago enquanto houver cobrança vencida) com a mensagem de bloqueio.
- **FR-013a**: Com a empresa bloqueada, o sistema MUST permitir consultar dados já existentes,
  pagar a cobrança vencida, alterar os dados de cobrança, desativar membros, excluir equipes,
  excluir ou arquivar cargos e revogar convites.
- **FR-013b**: Com a empresa bloqueada e dentro dos limites do Grátis, o downgrade para o Grátis
  MUST valer imediatamente, encerrar a assinatura, cancelar a cobrança vencida e desbloquear a
  empresa.
- **FR-013c**: Dados, histórico de marcações e membros MUST ser preservados durante e depois do
  bloqueio; nada é apagado pelo bloqueio.

**Avisos do Asaas**

- **FR-014**: O sistema MUST receber os avisos de mudança de situação das cobranças enviados pelo
  Asaas, aceitando só os que trazem a credencial combinada.
- **FR-015**: O tratamento dos avisos MUST ser idempotente: o mesmo aviso processado mais de uma vez
  produz o mesmo resultado que uma vez.
- **FR-016**: Pagamento confirmado de cobrança já cancelada no Pontua MUST ser estornado
  automaticamente, sem mudar o plano.

**Histórico e cobranças**

- **FR-017**: O sistema MUST guardar cada cobrança da empresa (plano, periodicidade, valor, meio,
  vencimento, situação, identificador no Asaas, datas de criação e confirmação) e ligá-la ao
  histórico de trocas da 004.
- **FR-018**: Só o responsável MUST ver valores, dados de cobrança e a lista de cobranças.

**Ambiente**

- **FR-019**: O ambiente do Asaas (testes ou real) MUST ser escolhido por configuração; o padrão é
  o ambiente de testes, inclusive em produção, até decisão explícita de mudar.
- **FR-020**: O sistema MUST recusar subir com chave de acesso incompatível com o ambiente
  escolhido ou sem a configuração do Asaas em produção, sem expor a chave em mensagens ou registros.
- **FR-021**: Com o ambiente de testes ativo, a página do plano MUST mostrar "Ambiente de testes:
  nenhuma cobrança real é feita."; com o ambiente real, nenhum aviso.
- **FR-022**: O pagamento simulado da 004 MUST continuar disponível só para desenvolvimento local e
  testes automatizados, nunca como volta automática quando o Asaas falha.

**Segurança**

- **FR-023**: Dados de cartão MUST NOT ser gravados nem registrados em log pelo Pontua; trafegam
  apenas para o Asaas.
- **FR-024**: CPF/CNPJ e chave de acesso MUST NOT aparecer em logs; CPF/CNPJ aparece na tela
  parcialmente mascarado depois de salvo.

### Key Entities

- **Dados de cobrança da empresa**: nome ou razão social, CPF ou CNPJ, e-mail de cobrança e o
  identificador do cliente no Asaas; um por empresa.
- **Cobrança**: empresa, motivo (contratação, troca de periodicidade, renovação), plano e
  periodicidade cobrados, valor, meio de pagamento, vencimento, situação (aguardando, confirmada,
  recusada, vencida, cancelada, estornada), identificador no Asaas, instruções de pagamento e datas.
- **Assinatura recorrente no Asaas**: identificador, plano, periodicidade, valor, meio de pagamento
  e próximo vencimento; uma ativa por empresa em plano pago.
- **Aviso do Asaas recebido**: identificador do aviso, tipo, cobrança relacionada, quando chegou e
  se já foi tratado (para idempotência).
- **Assinatura da empresa (004)**: ganha a ligação com a assinatura recorrente e com a cobrança
  que a ativou ou renovou, e o estado de bloqueio (desde quando, por qual cobrança).

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: No ambiente de testes, um responsável contrata um plano pago do início ao fim
  (dados de cobrança, pagamento e plano ativo) em menos de 3 minutos.
- **SC-002**: Após a confirmação do pagamento pelo Asaas, o novo plano vale em até 1 minuto, sem
  ação do responsável.
- **SC-003**: 100% dos avisos repetidos do Asaas não geram troca de plano nem registro duplicado.
- **SC-004**: Nenhuma empresa com renovação vencida e não paga consegue marcar ponto ou cadastrar
  algo novo, e o desbloqueio acontece em até 1 minuto após a confirmação do pagamento ou do
  downgrade para o Grátis.
- **SC-005**: Zero ocorrências de dados de cartão, chave de acesso ou CPF/CNPJ completo em logs.
- **SC-006**: Trocar do ambiente de testes para o real exige só mudar configuração, sem nova versão.
- **SC-007**: Todas as regras de limite e troca da 004 continuam passando nos testes existentes sem
  alteração de comportamento.

## Assumptions

- **Sem pró-rata**: upgrade no meio da vigência cobra o valor cheio do novo plano e recomeça a
  vigência (regra da 004); não há crédito do período anterior nem reembolso de downgrade.
- **Quem paga é a empresa**: os dados de cobrança são da empresa; o titular pode ser pessoa física
  (CPF) ou jurídica (CNPJ).
- **Nota fiscal** fica fora do escopo desta feature.
- **Cupons, períodos de teste grátis e mudança de preços** ficam fora do escopo.
- **Prazos de vencimento**: cobranças de contratação vencem no próprio dia (código instantâneo) ou
  em até 3 dias úteis (boleto); a cobrança de renovação vence no último dia da vigência e é gerada
  pelo Asaas com antecedência (padrão do Asaas para assinaturas).
- **Sem tolerância extra**: o bloqueio começa assim que o Asaas informa a renovação como vencida
  (o dia seguinte ao vencimento); o aviso de "Pagamento pendente" aparece para o responsável desde
  a geração da cobrança de renovação.
- **Pagamento atrasado não estende a vigência**: o novo período conta do fim da vigência anterior.
- **Contas do Asaas** (testes e real) são criadas e configuradas pela equipe do Pontua fora do
  sistema; a URL de avisos é cadastrada no painel do Asaas.
- **Avisos ao responsável** são exibidos no app; e-mails de cobrança são os enviados pelo próprio
  Asaas.
- **Produção** fica no ambiente de testes do Asaas até decisão explícita; até lá, ninguém paga de
  verdade, como já acontecia com o simulado.
