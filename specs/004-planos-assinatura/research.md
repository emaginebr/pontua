# Research: Planos de assinatura

**Feature**: `004-planos-assinatura` · Fase 0 do [plan.md](./plan.md)

Nenhum NEEDS CLARIFICATION ficou na spec. As decisões abaixo resolvem o "como" das regras
fechadas no `/speckit.clarify`.

## R-01 — Catálogo de planos no código, não em tabela

- **Decisão**: o catálogo (Grátis, Equipe, Empresa, Ilimitado) é uma classe estática do Domain
  (`PlanCatalog`) com código, ordem, limites e preços. O banco guarda só o código do plano
  (`smallint`, enum `PlanCode`) na assinatura e o valor efetivamente cobrado no histórico.
- **Por quê**: a spec fixa o catálogo (mudança de preço fora do escopo); evita seed, tela de
  administração e inconsistência entre ambientes. O histórico guarda o valor cobrado, então uma
  futura mudança de preço não altera o passado.
- **Alternativas**: tabela `plans` com seed (mais flexível, mas sem quem a administre agora);
  appsettings (permitiria preços diferentes por ambiente — indesejado).

## R-02 — Uma assinatura por empresa (`company_subscriptions`, 1:1)

- **Decisão**: tabela `company_subscriptions` com uma linha por empresa (`company_id` único):
  plano, periodicidade, início e fim do período atual e a troca agendada (plano, periodicidade,
  quem, quando). Histórico de trocas em `plan_changes`.
- **Por quê**: a linha única é também o ponto de **trava** da empresa para os limites (R-04) e
  mantém `companies` intocada além da relação. A troca agendada é no máximo uma (FR-017b), então
  cabe em colunas da própria assinatura.
- **Alternativas**: colunas em `companies` (mistura responsabilidades e infla a entidade);
  tabela de trocas agendadas separada (desnecessária com no máximo uma).

## R-03 — Virada de período "preguiçosa", sem job

- **Decisão**: não há agendador. Toda leitura ou checagem de limite chama
  `SubscriptionService.EnsureCurrentAsync(companyId)`, que, se `agora >= current_period_end`,
  aplica a troca agendada (com pagamento simulado se o destino for pago; FR-019) ou renova pela
  mesma periodicidade (pagamento simulado aprovado; FR-022), em laço até cobrir a data atual, e
  grava cada passo em `plan_changes`. O Grátis não tem fim de período.
- **Por quê**: o projeto não tem hosted services nem fila; o efeito só importa quando alguém usa
  a empresa. É idempotente sob a trava de R-04.
- **Alternativas**: `BackgroundService` diário (mais uma peça para operar no cluster com várias
  réplicas, exigiria lock distribuído); cron no Kubernetes (idem).

## R-04 — Concorrência: trava pela linha da assinatura

- **Decisão**: as ações que aumentam uso (criar equipe, gerar convite, aceitar convite, reativar
  membro) e as trocas de plano rodam numa transação que começa com
  `SELECT … FROM company_subscriptions WHERE company_id = @id FOR UPDATE`, conta o uso e só então
  grava. Mesmo padrão transacional do `NsrAllocator` (001, R-05).
- **Por quê**: garante SC-001 (10 aceites simultâneos pela última vaga → só um entra) sem
  `Serializable` nem retry. A trava é por empresa, de curta duração.
- **Alternativas**: isolamento `Serializable` (retry em todo serviço); contador desnormalizado
  com `UPDATE … WHERE used < limit` (dois contadores a manter em sincronia com desativação,
  exclusão de equipe e expiração de convites).

## R-05 — Convite com número de vagas (`max_uses`)

- **Contexto**: o convite da 001 é um **link reutilizável** sem limite de aceites (R-13 da 001).
  A clarificação "convite pendente ocupa vaga" (FR-008) não tem como valer para um link infinito.
- **Decisão**: o convite ganha `max_uses` (1–500; padrão 1). Um convite ativo (não revogado, não
  expirado) reserva `max_uses − accepted_count` vagas. Gerar convite exige
  `colaboradores + vagas reservadas + max_uses <= limite`. Ao atingir `max_uses`, o convite
  passa ao status `used` (esgotado) e não aceita mais ninguém. No Ilimitado, `max_uses` continua
  obrigatório (padrão 1) para manter um único comportamento.
- **Migração**: convites ativos existentes recebem `max_uses = accepted_count + 1` (reservam 1
  vaga e continuam funcionando para mais uma pessoa); revogados/expirados recebem
  `max_uses = accepted_count`. A produção tem uma única empresa com 2 colaboradores — impacto
  nulo na prática.
- **Por quê**: é a forma mais simples de tornar a reserva calculável e mostrar ao responsável
  "8 de 10 colaboradores · 2 vagas em convites".
- **Alternativas**: cada convite ativo reserva exatamente 1 vaga (o link continuaria aceitando
  várias pessoas e o aceite falharia na hora — o problema que a clarificação quis evitar);
  convites de uso único (quebra o fluxo atual de mandar um link para um grupo).

## R-06 — Contagem do uso

- **Decisão**: `UsageCounter` (Domain) com três números da empresa, calculados por consulta
  indexada a cada checagem:
  - `members` = membros com `status = Active` (inclui responsável, gerentes e cargo sem ponto);
  - `reservedSeats` = soma de `max_uses − accepted_count` dos convites ativos;
  - `teams` = equipes com `deleted_at is null`.
  Limite efetivo durante uma troca para baixo agendada = mínimo entre o plano atual e o de
  destino (FR-017).
- **Por quê**: empresas têm até centenas de membros; `COUNT` indexado é barato e sempre correto.

## R-07 — Erro de limite com código legível pelo app

- **Decisão**: o envelope de erro ganha o campo opcional `codigo` (string). Recusas por limite
  respondem **422** com `codigo` `plan_limit_teams` ou `plan_limit_members` e `mensagem` já
  pronta ("Seu plano permite até 5 equipes."). O app usa o código para mostrar o link "Fazer
  upgrade" (responsável) ou "Fale com o responsável" (demais). O aceite de convite sem vaga usa
  `plan_limit_members` com a mensagem para o convidado.
- **Por quê**: mudança aditiva no envelope (consumidores atuais ignoram o campo) e evita o app
  depender do texto da mensagem.
- **Alternativas**: status 402 Payment Required (semântica confusa para o aceite do convidado);
  usar `erros[].campo = "plan"` (gambiarra sobre o significado de campo).

## R-08 — Pagamento simulado como AppService substituível

- **Decisão**: `IPaymentGatewayAppService` em `Pontua.Infra.Interfaces/AppServices`
  (`ChargeAsync(PaymentRequest) → PaymentResult { approved, reference, message }`) e
  `SimulatedPaymentGatewayAppService` em `Pontua.Infra/AppServices`, registrada no `Startup`.
  Configuração `Payment__SimulatedResult` = `approve` (padrão) | `decline`, lida via
  `IOptions<PaymentSettings>`; o modo vai na resposta (`paymentMode: "simulated"`) para a tela
  exibir o aviso de FR-023 em todos os ambientes.
- **Por quê**: mesmo padrão do `GoogleTokenAppService` (integração externa atrás de interface);
  a feature de pagamento real troca só o registro de DI e a implementação (SC-006).
- **Alternativas**: simular dentro do `SubscriptionService` (acopla a regra ao mock).

## R-09 — Vigência e datas

- **Decisão**: `current_period_start/end` em UTC (`timestamp without time zone`, como o resto do
  banco). Mensal = +1 mês calendário, anual = +12 meses, a partir do instante da troca
  (`AddMonths`). Datas exibidas no fuso da empresa.
- **Por quê**: regra simples e previsível; a cobrança real pode refinar (dia de corte) depois.

## R-10 — Quem vê o quê no app

- **Decisão**: `CompanyInfo` ganha `plan` (resumo: código, nome, limites, uso, se está acima do
  limite, troca agendada) para todos os membros — o app esconde ou desabilita "Nova equipe" e
  "Gerar convite" sem chamada extra. A página `/empresa/plano` usa `GET plan` (catálogo +
  assinatura + uso). Só o responsável troca, cancela agendamento e vê o aviso de limite excedido.
- **Por quê**: o gerente também gera convites e precisa saber do limite antes de tentar (US1-3).

---

## Adendo 2026-12-02 — limite de cargos

### R-11 — Cargo arquivado como estado do próprio cargo

- **Decisão**: `positions` ganha `archived_at` e `archived_by_user_id` (nulos = ativo). Arquivar exige
  zero membros com o cargo vigente **hoje ou em data futura** (vínculo agendado). Ao arquivar, os
  convites ativos do cargo são revogados. O cargo arquivado é **somente leitura**: renomear, mudar
  jornada, convidar e atribuir a membros respondem 422 "Este cargo está arquivado."; o histórico
  (jornadas, vínculos passados, marcações) continua lendo o cargo normalmente.
- **Por quê**: mantém as FKs e o histórico sem tabela nova; a leitura do histórico não muda.
- **Alternativas**: tabela de cargos arquivados (duplicação); exclusão lógica com `deleted_at` (o
  cargo continuaria precisando aparecer no histórico — "arquivado" descreve melhor).

### R-12 — Exclusão de cargo sem colaboradores

- **Decisão**: `DELETE positions/{id}` passa a ser permitido quando **não existe nenhum vínculo
  `member_positions`** para o cargo (nunca teve colaborador). Convites do cargo (de qualquer status)
  e as versões de jornada do cargo são removidos na mesma transação. Com vínculo passado e sem
  membros ativos → 409 "Este cargo já teve colaboradores e não pode ser excluído. Arquive-o para
  tirá-lo do limite." (o app oferece "Arquivar"). Com membros ativos → 422 (inalterado).
- **Por quê**: cumpre "excluir cargos que não tenham nenhum colaborador"; convite sem aceite não gera
  histórico de pessoa (o aceite é que cria `member_positions`).
- **Alternativas**: manter a regra antiga (convite bloqueia a exclusão) — contraria o pedido.

### R-13 — Limite de cargos no mesmo guard

- **Decisão**: `PlanCatalog` ganha `MaxPositions` (3, 10, 25, `null`). `PlanLimitGuard` ganha
  `EnsureCanAddPositionAsync` (criar e desarquivar), sob a mesma trava `FOR UPDATE` da assinatura;
  uso `positions` = cargos com `archived_at is null`. Código de erro `plan_limit_positions`. O gap do
  downgrade ganha `positionsToRemove`; `overLimit` passa a considerar cargos.
- **Migração**: empresas existentes acima de 3 cargos ficam acima do limite (só não criam novos),
  como já vale para equipes e colaboradores.
