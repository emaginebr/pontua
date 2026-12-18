# Research: Justificativa de falta (012)

## R-01 — Onde a justificativa entra no cálculo do dia

- **Decision**: a justificativa ativa do dia (aguardando ou aprovada) entra como parâmetro opcional de
  `DayEvaluator.Evaluate` e fica exposta em `DayEvaluation.Justification`. Com justificativa
  **aprovada**: `ExpectedMinutes = 0`, `Missing = false`, `Incomplete = false` (`WorkedMinutes` não
  muda). Com justificativa **aguardando**: `HasPending = true` (além das marcações pendentes); previsto,
  falta e incompleto seguem a regra normal.
- **Rationale**: `DayEvaluator` já é a fonte única do dia; todas as leituras (histórico, resumo, painel,
  equipes e a regra da 011 `DayIssueClassifier`) passam por ele. Colocar a regra ali faz FR-004, FR-005
  e FR-013 valerem em todas as telas sem duplicar lógica. A prioridade da 011 (pending > incomplete >
  missing) já produz o motivo "aguardando aprovação" para o pedido.
- **Alternatives**: zerar a jornada resolvida (`ResolvedSchedule`) para o dia — rejeitado: esconderia
  que era dia de trabalho e mudaria `IsWorkDay`, que as telas usam para oferecer a ação.

## R-02 — Carregamento

- **Decision**: os chamadores de `DayEvaluator.Evaluate` (`MemberDays.EvaluateAsync`/`Evaluate`,
  `ApprovalService.GetPanelAsync`, `TeamOverviewService`, `PunchService` no registro do dia) carregam as
  justificativas ativas do intervalo em lote (`IDayJustificationRepository.ListActiveAsync(companyId,
  start, end, memberIds)`), como já fazem com marcações e jornadas.
- **Rationale**: mesmo padrão de lote existente; uma consulta por leitura.

## R-03 — Modelo e unicidade

- **Decision**: tabela nova `day_justifications`; status `pending | approved | rejected | cancelled`;
  índice único parcial `(member_id, work_date) WHERE status IN ('pending','approved')`.
- **Rationale**: FR-007 garantido pelo banco também sob concorrência; recusadas/canceladas ficam como
  histórico.

## R-04 — Quem aprova automaticamente

- **Decision**: a justificativa nasce `approved` quando quem registra pode supervisionar o colaborador
  pela política existente (`ICompanyAccessPolicy`): dono para todos (inclusive ele mesmo — mesma regra
  de `ApprovalService.ReviewAsync`), gerente para colaboradores atuais das equipes que gerencia, nunca
  para si. Nos demais casos (colaborador para si) nasce `pending`.
- **Rationale**: reaproveita a regra de revisão de marcações (FR-009).

## R-05 — Rotas

- **Decision**: espelhar as rotas de marcações: `justifications/me` (próprio) e
  `members/{memberId}/justifications` (responsável); aprovar/recusar em
  `justifications/{id}/approve|reject` com o mesmo corpo `ReviewInsertInfo` das marcações; cancelar ou
  remover em `DELETE justifications/{id}`.
- **Rationale**: consistência com `punches/me`, `members/{id}/punches` e `punches/{id}/approve`.

## R-06 — Exibição

- **Decision**: `DayRecord.justification` traz a justificativa ativa ou, se não houver, a última
  recusada do dia (para o colaborador ver "Recusado"). Painel: `PendingPanelMember.justification` no dia
  com pedido aguardando (situação `pending`).
- **Rationale**: uma leitura só por tela; nada de endpoint de listagem separado.

## R-07 — Contador de itens para aprovar

- **Decision**: o contador do menu passa a somar os pedidos de justificativa aguardando, a partir dos
  dados do painel que o frontend já consulta.

## R-08 — Tipos

- **Decision**: `dayOff` (Dispensa), `holiday` (Feriado), `medical` (Justificativa médica); mesmo efeito
  (spec, Assumptions). Observação até 500 caracteres, opcional; sem anexo, sem diagnóstico.

## R-09 — UX

- **Decision**: há telas novas (escolha do tipo, situação do pedido, aprovação no painel) → passe do
  `ux-designer` antes do `react-developer` (Princípio VIII).
