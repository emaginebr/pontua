# Feature Specification: Emails transacionais, validação de email e assistente de cadastro

**Feature Branch**: `007-emails-cadastro-assistente`
**Created**: 2026-12-04
**Status**: Draft
**Input**: User description: "Implementar envio de email usando MailerSend: skill dotnet-mailersend; secrets no .env e em produção nos secrets do repositório no GitHub; opção de lembrar senha por email; confirmar senha no cadastro; código numérico enviado por email para validar o cadastro logo depois da criação da conta; criação de conta como assistente com os passos Dados básicos (Nome, Email e Senha), Validação do Email, Dados da empresa, Plano, Pagamento (se não for o Grátis) e Concluir; cadastro de colaborador por convite continua igual; email no convite de colaborador informando quem convidou e de qual empresa (além do link atual); email de confirmação de criação de conta; email a cada upgrade ou downgrade de plano confirmando a ação; pasta no backend com todos os templates de email."

## Clarifications

### Session 2026-12-04

- Q: Contas criadas antes desta feature devem ser obrigadas a validar o email? → A: Não; continuam
  entrando normalmente, e o email só passa a validado se usarem a recuperação de senha.
- Q: O email do convidado no convite é opcional ou obrigatório? → A: Opcional; com email o Pontua
  envia o convite, sem email continua só o link copiável (inclusive convites de vários usos).
- Q: Quando sai o email de upgrade de plano pago? → A: Só uma vez, quando o pagamento é confirmado e
  o novo plano passa a valer (o aviso de cobrança continua sendo do Asaas).
- Q: Quem se cadastra sem convite e não vai criar empresa? → A: O passo Empresa oferece "Tenho um
  convite" (colar link/código), que encerra o assistente e leva ao convite; sem convite, cria a
  empresa.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Criar conta em um assistente com validação de email (Priority: P1)

Quem chega ao Pontua para cadastrar a própria empresa percorre um assistente com os passos visíveis
(1 Dados básicos → 2 Validação do email → 3 Empresa → 4 Plano → 5 Pagamento → 6 Concluir). No
passo 1 informa nome, email, senha e a confirmação da senha. Ao avançar, a conta é criada e um
código numérico é enviado ao email; no passo 2 a pessoa digita o código e só então segue para os
dados da empresa, a escolha do plano, o pagamento (pulado no plano Grátis) e a conclusão, que leva
ao app já com a empresa no plano escolhido (ou no Grátis aguardando a confirmação do pagamento).

**Why this priority**: é a porta de entrada de toda empresa nova; garante que o email do
responsável é real (necessário para recuperação de senha, cobranças e avisos) e junta num só fluxo
o que hoje está espalhado (cadastro → empresa → plano → pagamento).

**Independent Test**: em uma aba anônima, iniciar o cadastro, preencher os dados com senha e
confirmação, receber o código no email, validá-lo, criar a empresa, escolher o plano Grátis e
concluir: o app abre com a empresa criada. Repetir escolhendo um plano pago e pagando por PIX no
ambiente de testes.

**Acceptance Scenarios**:

1. **Given** uma pessoa sem conta, **When** abre o cadastro, **Then** vê o assistente com os 6
   passos nomeados e o passo atual destacado.
2. **Given** o passo 1, **When** a senha e a confirmação são diferentes, **Then** o assistente não
   avança e mostra o erro no campo de confirmação.
3. **Given** o passo 1 preenchido corretamente, **When** a pessoa avança, **Then** a conta é criada,
   um código numérico de 6 dígitos é enviado ao email informado e o assistente mostra o passo 2
   indicando para qual email o código foi enviado.
4. **Given** o passo 2, **When** a pessoa digita o código correto dentro da validade, **Then** o email
   fica validado e o assistente avança para os dados da empresa.
5. **Given** o passo 2, **When** o código está errado ou expirado, **Then** é exibida uma mensagem
   clara e a pessoa pode tentar de novo ou pedir um novo código.
6. **Given** o passo 2, **When** a pessoa pede reenvio, **Then** um novo código é enviado (o anterior
   deixa de valer) e o botão de reenvio fica indisponível por 60 segundos.
7. **Given** os passos 3 e 4 concluídos com o plano Grátis, **When** a pessoa avança, **Then** o passo
   de pagamento é pulado e o assistente mostra a conclusão.
8. **Given** um plano pago escolhido no passo 4, **When** a pessoa paga no passo 5 (PIX, boleto ou
   cartão) ou escolhe pagar depois, **Then** o assistente mostra a conclusão com a situação do
   pagamento (confirmado ou aguardando) e o botão para começar a usar.
9. **Given** a pessoa veio da landing com um plano escolhido (feature 006), **When** chega ao passo 4,
   **Then** o plano e a periodicidade já vêm selecionados.
10. **Given** a pessoa fechou o navegador depois de criar a conta mas antes de validar o email,
    **When** entra de novo com email e senha, **Then** volta ao passo 2 do assistente (não acessa o
    app sem validar).
11. **Given** a pessoa validou o email mas não terminou o assistente, **When** entra de novo, **Then**
    retoma no primeiro passo pendente (empresa ou plano).
12. **Given** o passo Empresa, **When** a pessoa escolhe "Tenho um convite" e cola um link/código
    válido, **Then** o assistente termina e ela segue para o aceite do convite, sem plano nem
    pagamento.

---

### User Story 2 - Recuperar a senha por email (Priority: P1)

Quem esqueceu a senha clica em "Esqueci minha senha" na tela de entrada, informa o email e recebe
um link para criar uma nova senha (com confirmação). Depois de trocar, entra normalmente.

**Why this priority**: sem recuperação, quem esquece a senha perde o acesso à empresa e ao ponto;
hoje não há alternativa além do suporte.

**Independent Test**: com uma conta existente, pedir a recuperação, abrir o link recebido, definir
nova senha + confirmação e entrar com ela; a senha antiga deixa de funcionar.

**Acceptance Scenarios**:

1. **Given** a tela de entrada, **When** a pessoa clica em "Esqueci minha senha" e informa um email,
   **Then** vê sempre a mesma mensagem ("Se houver uma conta com este email, enviamos as
   instruções"), exista ou não a conta.
2. **Given** uma conta com o email informado, **When** a recuperação é pedida, **Then** chega um email
   com link de redefinição válido por 1 hora.
3. **Given** um link válido, **When** a pessoa define nova senha e confirmação iguais, **Then** a senha
   é trocada, o link deixa de valer e a pessoa pode entrar com a nova senha.
4. **Given** um link expirado ou já usado, **When** é aberto, **Then** a tela informa que o link não é
   mais válido e oferece pedir outro.
5. **Given** a senha foi redefinida, **When** a troca é concluída, **Then** a pessoa recebe um email
   avisando que a senha foi alterada.
6. **Given** a recuperação por um email que ainda não tinha sido validado, **When** a pessoa usa o
   link, **Then** o email passa a contar como validado (o link prova a posse da caixa).

---

### User Story 3 - Emails de confirmação de conta e de mudança de plano (Priority: P2)

Depois de validar o email, a pessoa recebe um email de boas-vindas confirmando a criação da conta.
Sempre que o responsável faz upgrade ou downgrade do plano da empresa, recebe um email confirmando a
ação: o plano anterior, o novo plano, a periodicidade e quando a mudança vale.

**Why this priority**: dá segurança e registro ao cliente sobre ações com impacto financeiro; não
bloqueia o uso do app.

**Independent Test**: concluir o passo 2 do assistente e verificar o email de boas-vindas; em uma
empresa no Grátis, contratar o Equipe e confirmar o pagamento → email de upgrade; agendar a volta
para o Grátis → email de downgrade com a data em que passa a valer.

**Acceptance Scenarios**:

1. **Given** uma conta que acabou de validar o email, **When** a validação é concluída, **Then** chega
   um email de confirmação de criação da conta, uma única vez.
2. **Given** uma conta criada com Google (email já verificado pelo Google), **When** a conta é criada,
   **Then** o mesmo email de confirmação é enviado.
3. **Given** um upgrade pago, **When** o pagamento é confirmado e o novo plano passa a valer, **Then** o
   responsável recebe o email de upgrade com o plano anterior, o novo plano, a periodicidade e o
   valor.
4. **Given** um downgrade (inclusive para o Grátis), **When** o responsável o confirma, **Then** recebe
   o email de downgrade informando a data em que a mudança passa a valer.
5. **Given** um downgrade agendado, **When** ele é cancelado pelo responsável, **Then** recebe um email
   informando que o plano atual foi mantido.
6. **Given** uma mudança de plano feita pelo sistema (ex.: bloqueio por inadimplência), **When**
   ocorre, **Then** nenhum email de upgrade/downgrade é enviado por esta feature (os avisos de
   cobrança continuam como na 005).

---

### User Story 4 - Email do convite de colaborador (Priority: P2)

Ao criar um convite informando o email do colaborador, o gestor faz o Pontua enviar um email dizendo
quem convidou e para qual empresa, com o mesmo link de convite usado hoje. O cadastro do
colaborador pelo link continua exatamente como hoje (sem o assistente da empresa).

**Why this priority**: hoje o link precisa ser repassado manualmente; o email reduz atrito, mas o
convite já funciona sem ele.

**Independent Test**: criar um convite com email, abrir o email recebido, conferir o nome de quem
convidou e da empresa, clicar no link e concluir o cadastro do colaborador como hoje.

**Acceptance Scenarios**:

1. **Given** a tela de convite, **When** o gestor informa o email do colaborador e cria o convite,
   **Then** o colaborador recebe um email com o nome de quem convidou, o nome da empresa, o cargo
   (quando houver) e o botão/link do convite.
2. **Given** um convite criado sem email (só link, como hoje), **When** é criado, **Then** nenhum email
   é enviado e o link continua disponível para copiar/compartilhar.
3. **Given** um convite com email, **When** o gestor pede para reenviar, **Then** o email é enviado
   novamente com o mesmo link.
4. **Given** o colaborador abre o link do email, **When** cria a conta, **Then** o fluxo é o mesmo de
   hoje (sem os passos de empresa, plano e pagamento) e o email dele é considerado validado, pois
   recebeu o convite naquela caixa — desde que cadastre com o mesmo email do convite.
5. **Given** o colaborador cadastra com um email diferente do convite, **When** conclui, **Then**
   precisa validar o email por código (passo de validação) antes de entrar na empresa.

---

### Edge Cases

- Envio de email falha (serviço indisponível ou cota esgotada): ações do usuário (convite, mudança
  de plano, redefinição) não são desfeitas; o envio é tentado de novo automaticamente; no passo 2 a
  pessoa vê "Não foi possível enviar o código agora" e pode pedir reenvio.
- Email já cadastrado no passo 1: mensagem informando que já existe conta, com atalhos para entrar e
  para recuperar a senha.
- Muitas tentativas de código errado: após 5 tentativas o código é invalidado e é preciso pedir outro.
- Abuso de reenvio: no máximo 5 códigos por conta por hora e 5 pedidos de recuperação por email por
  hora; além disso, a tela mostra quando poderá tentar de novo.
- Pessoa quer corrigir o email digitado errado no passo 2: pode voltar e alterar o email; o código é
  reenviado para o novo endereço.
- Conta antiga (criada antes desta feature) sem email validado: continua entrando normalmente; não é
  obrigada a validar. Ao pedir recuperação de senha, o email passa a constar como validado.
- Conta Google: pula o passo 2 (email já verificado pelo Google) e não tem senha para recuperar; se
  pedir recuperação, recebe as mesmas instruções genéricas e um email orientando a entrar com Google.
- Cadastro iniciado a partir de um link de convite: não vê o assistente de empresa (US4).
- Link/código colado em "Tenho um convite" inválido ou expirado: mensagem clara e a pessoa continua
  no passo Empresa, podendo criar a empresa.
- Pessoa que já tem conta e quer criar outra empresa: usa o fluxo atual de "nova empresa" seguido da
  escolha de plano, sem repetir dados básicos e validação.
- Dados pessoais e de pagamento não aparecem nos emails além do necessário (sem CPF/CNPJ, sem dados
  de cartão); links de redefinição não aparecem em logs.

## Requirements *(mandatory)*

### Functional Requirements

**Envio de emails**

- **FR-001**: O sistema DEVE enviar emails transacionais por um provedor de email (MailerSend),
  com remetente e nome do Pontua, em português.
- **FR-002**: As credenciais do provedor DEVEM ficar no `.env` local e, em produção, nos secrets do
  repositório no GitHub, seguindo o padrão de nomes já usado (`PONTUA_*`); nunca no código.
- **FR-003**: Todos os modelos de email DEVEM ficar reunidos em uma única pasta de templates no
  backend, um arquivo por email, com versão HTML e texto simples.
- **FR-004**: Falha no envio NÃO DEVE desfazer a ação do usuário; o sistema DEVE tentar reenviar e
  registrar a falha sem expor dados pessoais, códigos ou links.
- **FR-005**: Em desenvolvimento e homologação o sistema DEVE permitir um modo sem envio real
  (registro do email em vez de envio), configurável.

**Assistente de cadastro**

- **FR-006**: O cadastro de quem não veio por convite DEVE ser um assistente com os passos
  visíveis: Dados básicos, Validação do email, Empresa, Plano, Pagamento e Concluir.
- **FR-007**: O passo Dados básicos DEVE pedir nome, email, senha e confirmação de senha; senha e
  confirmação DEVEM ser iguais para avançar.
- **FR-008**: Ao concluir o passo Dados básicos a conta DEVE ser criada e um código numérico de 6
  dígitos DEVE ser enviado ao email, válido por 15 minutos.
- **FR-009**: O código DEVE ser de uso único, aceitar no máximo 5 tentativas erradas e ser
  substituído a cada reenvio; reenvio só após 60 segundos e no máximo 5 por hora por conta.
- **FR-010**: Conta com email não validado (criada por esta feature) NÃO DEVE acessar o app; ao
  entrar, DEVE voltar ao passo de validação.
- **FR-011**: O assistente DEVE retomar no primeiro passo pendente quando a pessoa sai e volta
  (empresa não criada, plano não escolhido).
- **FR-012**: O passo Plano DEVE listar os planos com preços e periodicidade e vir pré-selecionado
  com a intenção de compra da landing (006), quando houver.
- **FR-013**: O passo Pagamento DEVE ser pulado no plano Grátis e, nos planos pagos, reaproveitar a
  contratação existente (PIX, boleto, cartão, "Pagar depois"); o plano só vale após a confirmação.
- **FR-014**: O passo Concluir DEVE resumir empresa, plano e situação do pagamento e levar ao app.
- **FR-014a**: O passo Empresa DEVE oferecer "Tenho um convite", em que a pessoa cola o link ou o
  código do convite; isso encerra o assistente e segue o fluxo de aceite do convite (sem plano e
  pagamento).
- **FR-015**: A pessoa DEVE poder corrigir o email a partir do passo de validação,
  gerando novo código para o novo endereço (enquanto o email não estiver validado).
- **FR-016**: Contas criadas com Google DEVEM pular o passo de validação e seguir o mesmo assistente
  a partir do passo Empresa.

**Recuperação de senha**

- **FR-017**: A tela de entrada DEVE ter "Esqueci minha senha", que pede o email e responde sempre
  com a mesma mensagem, exista ou não a conta.
- **FR-018**: O email de recuperação DEVE conter um link de uso único válido por 1 hora; pedir de
  novo invalida links anteriores; no máximo 5 pedidos por email por hora.
- **FR-019**: A tela do link DEVE pedir nova senha e confirmação (iguais) e, ao concluir, invalidar o
  link, encerrar as sessões existentes da conta e enviar email avisando da troca.
- **FR-020**: Usar o link de recuperação DEVE marcar o email como validado.

**Emails de eventos**

- **FR-021**: O sistema DEVE enviar o email de confirmação de criação de conta uma única vez, logo
  após a validação do email (ou na criação, para contas Google).
- **FR-022**: O sistema DEVE enviar ao responsável um email de upgrade quando o novo plano passa a
  valer, com plano anterior, novo plano, periodicidade e valor.
- **FR-023**: O sistema DEVE enviar ao responsável um email de downgrade quando ele confirma a
  mudança, com a data em que passa a valer, e um email quando um downgrade agendado é cancelado.
- **FR-024**: Mudanças de plano feitas pelo sistema (bloqueio/inadimplência) NÃO DEVEM gerar emails de
  upgrade/downgrade desta feature.

**Convite de colaborador**

- **FR-025**: A criação de convite DEVE aceitar, opcionalmente, o email do colaborador; com email,
  o sistema DEVE enviar o convite com o nome de quem convidou, o nome da empresa, o cargo (se houver)
  e o link atual do convite.
- **FR-026**: O gestor DEVE poder reenviar o email de um convite ainda válido.
- **FR-027**: O cadastro do colaborador pelo link DEVE continuar igual ao atual (sem os passos
  Empresa, Plano e Pagamento); quando o email cadastrado for o mesmo do convite, DEVE ser considerado
  validado; quando for diferente, DEVE passar pelo passo de validação por código.

**Segurança e privacidade**

- **FR-028**: Códigos e links de redefinição DEVEM ser guardados de forma que não possam ser lidos
  de volta (somente comparação) e NÃO DEVEM aparecer em logs.
- **FR-029**: Emails NÃO DEVEM conter CPF/CNPJ, dados de cartão ou senhas.

### Key Entities

- **Verificação de email**: código pendente de uma conta — código (protegido), validade, tentativas,
  momento do último envio; uma ativa por conta.
- **Redefinição de senha**: pedido de troca de senha — token (protegido), validade, usado em,
  conta.
- **Conta (usuário)**: ganha a informação de email validado (quando) e a indicação de que a
  confirmação de criação já foi enviada.
- **Convite**: ganha o email opcional do convidado e o momento do último envio do email.
- **Email enviado (registro)**: tipo do email, destinatário, situação (enviado, falhou, tentando de
  novo), tentativas e data, sem o conteúdo sensível.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Uma pessoa nova conclui o assistente (dados → validação → empresa → plano Grátis →
  concluir) em até 3 minutos, contando o recebimento do código.
- **SC-002**: 95% dos emails de código e de recuperação chegam à caixa de entrada em até 1 minuto.
- **SC-003**: 100% das contas novas criadas com email e senha têm o email validado antes do primeiro
  acesso ao app.
- **SC-004**: Quem esqueceu a senha recupera o acesso sozinho em até 5 minutos, sem suporte.
- **SC-005**: Todo upgrade, downgrade e convite com email gera exatamente um email correspondente
  (verificável no registro de emails).
- **SC-006**: Nenhum código, link de redefinição, CPF/CNPJ ou dado de cartão aparece nos logs.

## Assumptions

- "Envio de imagem" na descrição original foi entendido como envio de **email**.
- O provedor é o MailerSend, integrado seguindo a skill `dotnet-mailersend`; domínio remetente e
  token de API são providos pelo responsável pelo projeto.
- As regras de senha atuais (tamanho mínimo etc.) continuam valendo; a confirmação é só uma checagem
  de digitação.
- Contas existentes antes desta feature não são obrigadas a validar o email.
- O assistente reaproveita a criação de empresa, a escolha de plano e a contratação já existentes
  (004/005/006); não há regra de cobrança nova.
- O destinatário dos emails de mudança de plano é o responsável pela empresa (quem pode contratar).
- O email do convite é opcional: o link copiável de hoje continua existindo.
- Emails só em português (pt-BR), mesmo idioma do app.
- Notificações por outros canais (push, SMS) estão fora do escopo.
