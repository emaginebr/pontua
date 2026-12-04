# UI Routes: Cadastro já contratando um plano pago

**Feature**: `006-cadastro-plano-pago`

| Rota | Acesso | Mudança |
|---|---|---|
| `/` (landing, sem sessão) | público | botões dos planos pagos → `/cadastro?plano=<code>&periodo=<mensal\|anual>`; Grátis → `/cadastro` |
| `/cadastro?plano&periodo` | público | grava a intenção (R-02); mostra o cartão "Plano escolhido" com "Trocar plano" (`/#planos`) e "Seguir no Grátis"; link "Já tenho conta" preserva a query |
| `/entrar?plano&periodo` | público | idem cadastro (resumo + intenção); "Criar conta" preserva a query |
| **`/contratar`** *(nova)* | autenticado, sem empresa obrigatória | resolve o destino (R-03): sem empresa própria → `/empresas/nova`; uma → `/empresa/plano?contratar…&origem=cadastro`; várias → lista para escolher; sem intenção → `/` |
| `/bem-vindo` | autenticado | com intenção válida, redireciona para `/contratar` |
| `/empresas/nova` | autenticado | com intenção paga: mostra o plano escolhido; após criar → `/empresa/plano?contratar=<code>&periodo=<p>&origem=cadastro` |
| `/empresa/plano?contratar=<code>&periodo=<p>[&origem=cadastro]` | responsável | abre o `PlanChangeModal` no plano/periodicidade (se superior ao atual); `origem=cadastro` ativa o modo boas-vindas: "Pagar depois" e, ao confirmar, "Começar a usar" → `/`; parâmetros removidos da URL depois de lidos |
| `/convite/:token` | público | remove a intenção |
| `/` (Home) e `/empresa` | membro | `PlanIntentNotice` para o responsável (R-05): pagamento pendente → `/empresa/plano?pagar=1`; contratação adiada → `/empresa/plano?contratar…`, com "Dispensar" |

Valores de `periodo`: os mesmos de `PERIOD_VALUES` da `PlanPage` (`mensal`/`anual`). Valores de
`plano`/`contratar`: `team`, `business`, `unlimited`; qualquer outro é ignorado.

> **Feature 007**: para contas novas, o cadastro com plano escolhido na landing passa pelo assistente
> (`/cadastro` → `/cadastro/verificar` → `/cadastro/empresa` → `/cadastro/plano` (pré-selecionado
> pela intenção) → `/cadastro/pagamento` → `/cadastro/concluir`). `/contratar` continua valendo para
> contas existentes (US3 desta feature). Ver `specs/007-emails-cadastro-assistente/contracts/ui-routes.md`.
