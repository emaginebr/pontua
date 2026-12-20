# Research: Feriados da empresa (014)

## R-01 Onde o feriado entra: na resolução da jornada
- **Decision**: o feriado é aplicado pelo `ScheduleResolver` ao montar o `ResolvedSchedule` do membro no
  dia: `IsWorkDay = false`, `Holiday = { id, name, scope }`, mantendo `DailyMinutes` da jornada (carga
  que o dia teria). As versões vêm do mesmo lote `ScheduleVersions.LoadAsync`, que passa a carregar
  também um `HolidayCalendar` (feriados da empresa no intervalo + vínculos de equipe dos membros +
  região das equipes).
- **Rationale**: todo o sistema já decide "dia de trabalho" pelo `ResolvedSchedule` (`DayEvaluator`,
  marcação fora do dia útil no `PunchService`, painel, equipes, resumo, justificativa). Aplicar ali
  cumpre FR-003 e FR-010 em todos os caminhos sem duplicar regra.
- **Alternatives**: checar feriado no `DayEvaluator` — não cobriria a regra de marcação fora do dia
  útil nem a validação de justificativa (012) de "dia de trabalho".

## R-02 Saldo semanal
- **Decision**: no `DayEvaluator`, dia de feriado tem `ExpectedMinutes = 0` e `JustifiedMinutes =
  DailyMinutes` da jornada (o dia é abonado). O `WorkHoursCalculator` já desconta `JustifiedMinutes`
  da carga semanal (012), então SC-004 sai sem mudança nele.
- Se o dia tiver feriado e justificativa (012), conta uma vez só (feriado prevalece).

## R-03 Abrangência na data (FR-004)
- Empresa: todos. Região: membro com vínculo ativo na data (`team_members.added_at`/`removed_at`
  convertidos para o dia local da empresa) em equipe não excluída cuja **região atual** é a do
  feriado. Equipe: vínculo ativo na data naquela equipe.

## R-04 Modelo
- `regions` (id, company_id, name único por empresa entre ativas), `teams.region_id` (FK nula),
  `holidays` (id, company_id, date, name, scope `company|region|team`, region_id, team_id,
  `national_key` para a importação, created_by/at). Índices únicos: `(company_id, date)` para escopo
  empresa; `(company_id, date, region_id)`; `(company_id, date, team_id)`.
- Remoção física do feriado e da região (região só se não usada). Excluir equipe (lógica) não apaga
  feriados dela; eles deixam de ter efeito.

## R-05 Feriados nacionais
- **Decision**: cálculo no código (`BrazilNationalHolidays.For(year)`): fixos (01/01, 21/04, 01/05,
  07/09, 12/10, 02/11, 15/11, 20/11, 25/12) e móveis pela Páscoa (algoritmo de Meeus/Butcher):
  Carnaval segunda/terça (Páscoa −48/−47), Sexta-feira Santa (−2), Corpus Christi (+60).
  Importação idempotente pela chave `national_key` + data + escopo empresa (não duplica; cadastrados
  à mão na mesma data também não são duplicados).
- **Rationale**: sem dependência ou serviço externo (constituição); fácil de testar contra anos
  conhecidos.

## R-06 Permissão
- Só o dono (`access.IsOwner`) gerencia feriados e regiões e define a região de equipe; leitura da
  lista também só para o dono (os demais veem o efeito nos dias).

## R-07 UI e precache
- Telas novas: Feriados (lista por ano + importar), formulário de feriado e Regiões; campo Região no
  formulário de equipe. Passam pelo `ux-designer`. Todas só funcionam com rede: entram em
  `ONLINE_ONLY_PAGES` (folga atual ~24 KiB). No precache só a exibição "Feriado · {nome}" no
  `DayCard`/badges.
