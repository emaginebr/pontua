# UI Routes: Emails, validação de email e assistente de cadastro

**Feature**: `007-emails-cadastro-assistente`

| Rota | Acesso | Conteúdo |
|---|---|---|
| `/cadastro` | público | Assistente passo 1 (Dados básicos: nome, email, senha, confirmação; Google). Mantém `?plano&periodo` (006) e `?convite=<token>` (vindo do convite: assistente reduzido) |
| `/cadastro/verificar` | autenticado, email não validado | Passo 2: campo de código (6 dígitos, `inputmode="numeric"`, `autocomplete="one-time-code"`), "Reenviar código" com contagem de 60 s, "Alterar email" |
| `/cadastro/empresa` | autenticado, onboarding pendente | Passo 3: formulário atual de nova empresa + "Tenho um convite" (colar link/código) |
| `/cadastro/plano` | idem | Passo 4: planos (mensal/anual), pré-selecionado pela intenção da 006; Grátis pula o passo 5 |
| `/cadastro/pagamento` | idem | Passo 5: dados de cobrança + PIX/boleto/cartão (fluxo da 005) + "Pagar depois" |
| `/cadastro/concluir` | idem | Passo 6: resumo (empresa, plano, situação do pagamento) + "Começar a usar" |
| `/entrar` | público | ganha link "Esqueci minha senha" |
| `/esqueci-senha` | público | email → mensagem genérica de envio |
| `/redefinir-senha#token=…` | público | nova senha + confirmação; token lido do fragmento e removido da URL |
| `/empresa/convites` (modal Novo convite) | responsável/gestor | campo opcional "Email do convidado"; lista mostra "Email enviado" e ação "Reenviar email" |
| `/convite/:token` | público | sem mudança de fluxo; cadastro a partir daqui usa `/cadastro?convite=<token>` (só passos 1–2 quando o email difere do convite) |

**Guardas**

- Usuário autenticado com `emailVerificationRequired && !emailVerified` → qualquer rota interna
  redireciona para `/cadastro/verificar`.
- `onboarding.pending` → redireciona para o passo de `onboarding.step`.
- `resolvePostLoginPath`: convite pendente > onboarding pendente > intenção da 006 (`/contratar`,
  só para contas sem onboarding pendente) > comportamento atual.
- `/bem-vindo` continua para contas antigas sem empresa.

**Stepper**: lista ordenada com os 6 passos, `aria-current="step"` no atual, passos concluídos com
ícone + texto ("concluído"), passo 5 marcado "não se aplica" no Grátis; no celular, "Passo X de 6 —
Nome" + barra.
