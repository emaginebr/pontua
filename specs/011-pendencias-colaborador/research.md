# Research: 011-pendencias-colaborador

## R-01 — Causa do defeito relatado

- **Decision**: o defeito é de regra, não de dados. `DayEvaluator` já calcula `Incomplete` (marcações
  `Valid`/`Approved` em número ímpar), mas só o `DayCard` do histórico o exibe. O painel de pendências
  (`ApprovalService.GetPanelAsync`) só cria entradas para `HasPending` ou `Missing`, e a visão de equipes
  (`TeamOverviewService`) avalia só hoje. Um dia incompleto sem marcação pendente é descartado.
- **Rationale**: confirmado no código (`ApprovalService.cs` situação `pending ? : missing ? : null`).
- **Alternatives considered**: problema de fuso/UTC — sem indício no código; filtro de equipe/gerente —
  pode esconder colaboradores, mas não explica o responsável (dono) não ver nada.

## R-02 — Regra única de "dia com pendência"

- **Decision**: função de domínio pura `DayIssues.Classify(DayEvaluation day, DateOnly today)` que
  devolve o motivo principal ou `null`, com prioridade:
  1. `pending` — `day.HasPending` (qualquer dia até hoje, inclusive hoje);
  2. `incomplete` — `day.Date < today && day.CountsExpected && day.Incomplete`;
  3. `missing` — `day.Date < today && day.Missing`.
  Constantes dos motivos em `Pontua.DTO` (`DayIssues.PENDING|INCOMPLETE|MISSING`).
- **Rationale**: um só lugar para a regra (FR-002), reusando a avaliação que todas as telas já fazem.
  Fica fora do `DayEvaluator` porque depende de "hoje", que o avaliador não recebe.
- **Alternatives considered**: campo calculado no frontend (duplicaria a regra em telas que não têm a
  avaliação completa); coluna persistida (dados derivados que ficariam desatualizados a cada aprovação).

## R-03 — Hoje no painel de pendências

- **Decision**: hoje continua aparecendo no painel só como `pending` (há marcação para aprovar). Hoje deixa
  de aparecer como `missing`.
- **Rationale**: spec, edge case "Hoje nunca é pendência por falta ou incompleto"; o responsável não perde
  as marcações de hoje que precisam de aprovação (FR-011).
- **Alternatives considered**: manter `missing` de hoje — contradiz a contagem do colaborador (SC-001).

## R-04 — Janela de 30 dias e contagem do colaborador

- **Decision**: janela = `[hoje − 30, hoje − 1]` no fuso da empresa. O aviso do colaborador reusa
  `GET punches/me?filter=issues&start=…&end=…` e conta os dias devolvidos; sem endpoint novo.
  As datas vêm do utilitário de datas locais já usado pelo histórico.
- **Rationale**: reaproveita endpoint, cache de leitura offline e a tela de histórico (o toque no aviso abre
  `/history?filter=issues&start=…&end=…` com a mesma consulta). No máximo 30 dias de dados.
- **Alternatives considered**: endpoint de resumo dedicado (mais superfície para o mesmo número);
  `summary/me` (só cobre a semana e não traz motivo).

## R-05 — Filtro do histórico

- **Decision**: novo valor `issues` em `DayFilters` (dias com `Classify != null`). `pending` mantém o
  significado (dias com marcação aguardando aprovação) e passa a ser rotulado "Aguardando aprovação";
  "Com pendência" usa `issues`.
- **Rationale**: `pending` é usado pelo gestor nas marcações do colaborador; mudar o significado quebraria
  links e testes. Os dois filtros convivem com nomes claros.

## R-06 — Motivo exposto por dia

- **Decision**: `DayRecord.issue` (`"pending" | "incomplete" | "missing" | null`). O `DayCard` passa a usar
  esse campo para as etiquetas "Sem marcação"/"Incompleto", em vez de recalcular no cliente.
- **Rationale**: uma só regra (FR-002). O cálculo atual do cliente (`isMissingDay` + `incomplete &&
  isWorkDay && date < today`) difere do backend em dia não útil.

## R-07 — Visão de equipes

- **Decision**: `CollaboratorStatus.pendingDays` = quantidade de dias com `Classify != null` na janela do
  R-04, avaliados em lote como no painel (uma consulta de marcações do período para os membros, jornadas
  via `ScheduleVersions`). O filtro "Com pendência" usa `pendingDays > 0 || pendingPunches > 0` (não perde
  marcações de hoje aguardando aprovação). Tocar na indicação abre as marcações do colaborador
  (`collaboratorPunches`) com `filter=issues` e a janela.
- **Rationale**: mesmo custo do painel (31 dias × membros da equipe), sem tabela nova.
- **Alternatives considered**: link para o painel com filtro por membro (exigiria novo filtro no painel).

## R-08 — Design

- **Decision**: sem tela nova; o aviso usa o componente `Notice` existente (variante de aviso) com link, e as
  etiquetas usam o `Badge` já usado no `DayCard`. Sem passe do `ux-designer`; o `react-developer` segue
  `docs/design/components.md` (inclusive §21 de toque).
