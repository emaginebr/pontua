# Emails transacionais — features 007 (T005) e 008 (T044)

Fonte visual e de texto dos emails do Pontua. O `dotnet-developer` copia estes arquivos **sem
alterar o texto** para `backend/Pontua.Infra/EmailTemplates/` (T007, R-04) e os embute como
`EmbeddedResource`. Direção visual: **Expediente** ([`../DESIGN_DIRECTION.md`](../DESIGN_DIRECTION.md)).

| Arquivo | Finalidade |
|---|---|
| `_layout.html` / `_layout.txt` | Moldura comum: wordmark "Pontua" em texto, cartão branco de 600 px com filete navy, rodapé, modo escuro, pré-cabeçalho |
| `<tipo>.html` / `<tipo>.txt` | Conteúdo de cada email (entra no lugar de `{{@content}}` do layout) |

## Regras do renderizador (contrato com T007)

1. **Assunto e pré-cabeçalho** ficam nas duas primeiras linhas do `<tipo>.html`:
   `<!-- subject: … -->` e `<!-- preheader: … -->`. Podem ter `{{chave}}` e seções. O renderizador
   remove as duas linhas do corpo, resolve os valores **sem** encode (texto puro) e:
   - envia o assunto à MailerSend como texto;
   - preenche `{{subject}}` e `{{preheader}}` do `_layout.html` (aí sim com HTML-encode, uma vez só).
   - O `.txt` não tem essas linhas; usa o mesmo assunto.
2. **`{{chave}}`** → valor. No `.html` sempre com HTML-encode (`&`, `<`, `>`, `"`, `'`), inclusive
   dentro de `href`. No `.txt` **sem** encode (texto puro; `&` continua `&`).
3. **Seções opcionais** (subconjunto do Mustache, sem aninhar a mesma chave):
   - `{{#chave}}…{{/chave}}` → o trecho só aparece quando a chave tem valor não vazio;
   - `{{^chave}}…{{/chave}}` → o trecho só aparece quando a chave está vazia ou ausente.
   Resolver as seções **antes** das chaves simples.
4. **Chaves obrigatórias** (todas, menos as marcadas "opcional" abaixo): faltar valor é erro
   (exceção no renderizador e teste falhando). Chave opcional ausente = vazia.
5. **`{{@content}}`** é reservado aos layouts: recebe o corpo já renderizado do tipo (HTML já
   codificado — não codificar de novo). Não é uma chave de valor.
6. **Chaves globais**, preenchidas pelo renderizador em todo email (e usáveis em qualquer template):

| Chave | Valor | Exemplo |
|---|---|---|
| `appUrl` | `App__FrontendBaseUrl` **sem barra final** | `https://pontua.app` |
| `recipientEmail` | email do destinatário | `ana.souza@gmail.com` |
| `subject` | só no layout; assunto resolvido | — |
| `preheader` | só no layout; pré-cabeçalho resolvido | — |

7. Nenhum `{{` pode sobrar no resultado (teste de T007). Não existe `{{{chave}}}`.

## Tipos e chaves

Formatos: datas `dd/MM/yyyy`; data e hora `dd/MM/yyyy 'às' HH:mm`; valores
`Intl`/`CultureInfo("pt-BR")` BRL com periodicidade (`R$ 99,90/mês`, `R$ 959,00/ano`, como na
§16 de `components.md`); nome de plano com periodicidade quando pago (`Empresa anual`,
`Equipe mensal`, `Grátis`). `firstName` = primeiro nome do `users.name` (primeira palavra; se vazio,
o nome inteiro).

| Tipo | Assunto | Chaves (além das globais) | Observações |
|---|---|---|---|
| `email-verification-code` | Confirme seu email no Pontua | `firstName`, `code` | `code` = 6 dígitos sem espaço. O código **não** vai no assunto nem no pré-cabeçalho (assunto pode ir para log e aparece na tela bloqueada). Validade "15 minutos" fixa no texto |
| `password-reset` | Redefina sua senha do Pontua | `firstName`, `resetUrl` | `resetUrl` = `{appUrl}/redefinir-senha#token=…` (token no fragmento, R-06). Validade "1 hora" fixa no texto |
| `password-reset-google` | Sua conta do Pontua entra com o Google | `firstName` | Botão para `{{appUrl}}/entrar`; cita `{{recipientEmail}}` |
| `password-changed` | Sua senha do Pontua foi alterada | `firstName`, `changedAt` | `changedAt` em **America/Sao_Paulo** (o texto diz "horário de Brasília"; usuário não tem fuso próprio). Link "Criar uma nova senha" → `{{appUrl}}/esqueci-senha`. Serve também para a troca em "Minha conta", se o backend quiser |
| `account-created` | Boas-vindas ao Pontua | `firstName` | Texto genérico para os dois caminhos (cadastro da empresa e convite) e para conta Google |
| `invitation` | {{inviterName}} convidou você para {{companyName}} no Pontua | `inviterName`, `companyName`, `positionName`, `teamName` (opcional), `inviteUrl`, `expiresAt` | Sem `firstName` (o convidado ainda não tem nome). `inviteUrl` = o link atual `{appUrl}/convite/<token>`. `expiresAt` = data no fuso da empresa |
| `plan-upgraded` | {{companyName}} agora está no plano {{newPlan}} | `firstName`, `companyName`, `previousPlan`, `newPlan`, `amount`, `validUntil` | Para `Upgrade` e `PeriodChange` (R-10): periodicidade vai no nome do plano (`Equipe mensal` → `Equipe anual`). `amount` com periodicidade. `validUntil` no fuso da empresa |
| `plan-downgrade-scheduled` | Mudança para o plano {{newPlan}} confirmada | `firstName`, `companyName`, `currentPlan`, `newPlan`, `effectiveDate` (opcional) | `effectiveDate` vazio = mudança imediata (Grátis com empresa bloqueada, R-10): o texto diz "agora" |
| `plan-downgrade-canceled` | Mudança de plano cancelada: {{companyName}} continua no plano {{currentPlan}} | `firstName`, `companyName`, `currentPlan`, `canceledPlan` | `canceledPlan` = plano do downgrade que foi cancelado |
| `payment-created` | Nova cobrança do plano {{planName}}: {{companyName}} | `firstName` (opcional), `companyName`, `planName`, `amount`, `methodLabel`, `dueDate` | 008 (R-06). Só renovação por PIX/boleto (cartão não recebe). `methodLabel` em minúscula: `PIX` ou `boleto` ("Pague pelo boleto"). Botão "Pagar no Pontua" → `{{appUrl}}/empresa/plano` |
| `payment-confirmed` | Pagamento confirmado: plano {{planName}} de {{companyName}} | `firstName` (opcional), `companyName`, `planName`, `amount`, `validUntil` (opcional) | 008 (R-06). `validUntil` no fuso da empresa; sem valor, a linha "Vigência até" some |
| `payment-overdue` | Cobrança vencida: {{companyName}} está com o uso suspenso | `firstName` (opcional), `companyName`, `planName`, `amount`, `dueDate` | 008 (R-06). Uma vez por cobrança. Botão "Pagar agora no Pontua" |
| `payment-refused` | Cartão recusado na renovação do plano {{planName}}: {{companyName}} | `firstName` (opcional), `companyName`, `planName`, `amount` | 008 (R-06). Botão "Atualizar o pagamento" |

Avisos de cobrança (`payment-*`, feature 008): vão ao responsável **e** ao email de cobrança da empresa
(sem repetir); só o responsável recebe `firstName` — o email de cobrança é saudado com "Olá." (seção
`{{^firstName}}`). `planName` com periodicidade; `amount` **sem** periodicidade (valor da cobrança).
**Nenhum** texto, assunto ou link cita a instituição de pagamento: a ação é sempre a página do plano
do próprio Pontua (`{{appUrl}}/empresa/plano`) — o teste do backend reprova qualquer menção.

## Decisões de design

- **Tabela + CSS inline**, largura máxima 600 px, fluido abaixo disso (≥ 360 px sem rolagem
  horizontal); `<style>` só para melhorias progressivas (celular, modo escuro, Outlook.com).
  Fantasma `mso` de 600 px para o Outlook desktop.
- **Fonte**: pilha `Plus Jakarta Sans, Segoe UI, Roboto, Helvetica Neue, Arial` — **sem** carregar
  Google Fonts (privacidade e peso). Outlook desktop usa Arial.
- **Cores** (tokens de `tokens.css`): fundo `bg #F3F6F9`, cartão `surface #FFFFFF` com borda
  `separator` e filete superior `brand-navy #022B4D`, texto `text #0A2540`, apoio `text-muted
  #44586C`, caixas `surface-2 #EAF0F5`, aviso `warning-soft #FFF1D6`, botão/link `primary #0A5394`.
  Verde não aparece (é "deu certo" no app; aqui não há estado a reforçar).
- **Modo escuro tolerante**: `color-scheme: light dark`; em clientes com `prefers-color-scheme`
  (Apple Mail, iOS, Outlook macOS) as classes `pt-*` trocam para fundo `#0B1826`, cartão `#12263A`,
  texto `#E6EDF3`, apoio `#B4C2D0`, link `#8CC4F5`; `[data-ogsc]` cobre o Outlook.com. Clientes que
  invertem sozinhos (Gmail app) continuam legíveis porque os emails não têm imagem, não há texto
  sobre imagem nem cor transparente.
- **Botão**: tabela "à prova de bala" (`td` com `bgcolor` + `a`), 48 px de altura, texto branco
  sobre `primary` (7,84:1), largura total no celular. Todo botão tem o link também em texto
  ("Se o botão não funcionar, copie e cole…") quando o link é único (reset, convite); nos demais o
  destino é o próprio app.
- **HTML semântico**: `lang="pt-BR"`, um `h1` por email, parágrafos `p`, wrapper
  `role="article"` com `aria-label` = assunto, tabelas de layout com `role="presentation"` e
  tabelas de dados (resumo do convite/plano) com `th scope="row"`.
- **Nada só por cor**: avisos começam com texto em negrito ("Não foi você?", "Não pediu este
  código?").
- **Privacidade (FR-029)**: nenhum CPF/CNPJ, cartão, senha ou dado de cobrança. O código e o link
  de redefinição aparecem só no corpo. Assuntos podem ter nome de pessoa/empresa/plano
  (`invitation`, `plan-*`): se o `LogEmailAppService` registrar algo, que registre **o tipo**, não o
  assunto.
- **Sem imagens**: o cabeçalho é só o wordmark "Pontua" em texto (link para `{{appUrl}}`, Plus
  Jakarta Sans 22/44 px, peso 700, `brand-navy #022B4D`; classe `pt-text` para o modo escuro). A
  logo em PNG (`{{appUrl}}/email-logo.png`) foi retirada porque aparecia quebrada no Gmail e em
  outros clientes que bloqueiam ou não alcançam imagens remotas. Não reintroduzir `<img>` nos
  templates.

## Contraste (WCAG 2.1, luminância relativa)

| Combinação | Claro | Escuro |
|---|---|---|
| Texto principal / cartão | `#0A2540` / `#FFFFFF` 15,54 | `#E6EDF3` / `#12263A` 13,03 |
| Texto de apoio / cartão | `#44586C` / `#FFFFFF` 7,35 | `#B4C2D0` / `#12263A` 8,48 |
| Texto de apoio / caixa | `#44586C` / `#EAF0F5` 6,40 | `#B4C2D0` / `#1B3550` 6,92 |
| Texto / caixa | `#0A2540` / `#EAF0F5` 13,53 | `#E6EDF3` / `#1B3550` 10,63 |
| Código / caixa | `#0A2540` / `#EAF0F5` 13,53 | `#FFFFFF` / `#1B3550` 12,56 |
| Texto / aviso | `#0A2540` / `#FFF1D6` 13,91 | `#E6EDF3` / `#2A2410` 13,08 |
| Link | `#0A5394` / `#FFFFFF` 7,84 | `#8CC4F5` / `#12263A` 8,31 |
| Botão | `#FFFFFF` / `#0A5394` 7,84 | igual (borda `#8CC4F5` marca o limite) |
| Rodapé / fundo | `#44586C` / `#F3F6F9` 6,77 | `#B4C2D0` / `#0B1826` 9,86 |

Menor texto: 13 px (rodapé), como no app.

## Verificação feita

Amostras renderizadas com as regras acima (chaves preenchidas, seções com e sem valor opcional,
`&`/`<b>` no nome da empresa para conferir o encode) e capturadas no Chrome headless em 360 px e
760 px, claro e escuro: sem rolagem horizontal, nenhum `{{` restante. Teste em clientes reais
(Gmail web/app, Outlook, Apple Mail) fica para T035 com os emails do MailerSend em homologação.
