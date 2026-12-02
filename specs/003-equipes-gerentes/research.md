# Research: Equipes, gerentes de equipe e cargos sem ponto

**Feature**: `003-equipes-gerentes` · **Data**: 2026-12-02

A spec e as respostas do `/speckit.clarify` resolveram as dúvidas de negócio. Esta pesquisa
registra as decisões técnicas tomadas sobre o código existente (features 001 e 002).

---

## R-01 — Onde guardar "cargo não registra ponto" com vigência

- **Decision**: guardar a flag `records_punches` (boolean, padrão `true`) em cada **versão de
  jornada do cargo** (`schedules`). Uma versão com `records_punches = false` não tem dias nem
  períodos (carga semanal 0). Ativar ou desativar a opção = salvar uma nova versão de jornada
  com `effectiveFrom` (padrão hoje), pelo mesmo endpoint `PUT .../positions/{id}/schedule`.
  `PositionInfo.recordsPunches` expõe o valor vigente hoje.
- **Rationale**: a jornada já é versionada por vigência (R-08 da 001) e o `ScheduleResolver`
  já decide, para cada (membro, dia), qual versão vale. Basta o `ResolvedSchedule` carregar
  `RecordsPunches`; a troca de cargo (`member_positions`) também passa a "ligar/desligar" o
  ponto automaticamente pela vigência, sem regra nova (FR-004).
- **Regra de precedência**: se a versão vigente do **cargo** tem `records_punches = false`, a
  jornada própria do membro é ignorada nesse dia (o cargo manda). Jornada própria só existe
  para cargos que registram ponto.
- **Alternatives considered**:
  - Coluna `records_punches` em `positions` + tabela de histórico própria — duplica o
    mecanismo de vigência que já existe nas jornadas.
  - Coluna simples em `positions` sem vigência — contraria FR-004 (dias passados mudariam).

## R-02 — Efeito do cargo sem ponto no cálculo de dias

- **Decision**: `DayEvaluator` recebe `RecordsPunches` do `ResolvedSchedule`. Quando `false`:
  `isWorkDay = false`, `expectedMinutes = 0`, `missing = false`, e `DayRecord`/`DaySummary`
  ganham `recordsPunches: false`. Marcações já existentes daquele dia (anteriores à mudança,
  ou pendentes antigas) continuam listadas e aprováveis; horas trabalhadas de marcações válidas
  continuam somando (não se apaga histórico).
- **Rationale**: atende FR-003 e SC-004 reaproveitando o mesmo avaliador usado pelo painel,
  pelo resumo de horas e pela nova visão de equipes — uma regra, três consumidores.
- **Alternatives considered**: filtrar membros sem ponto só no painel — o resumo de horas
  continuaria mostrando saldo negativo.

## R-03 — Rejeição de marcações de quem não registra ponto

- **Decision**: em `PunchService`, depois de resolver a jornada do dia:
  - normal (`PunchAsync`) e manual (`CreateManualAsync`): `BusinessRuleException` → **422**
    "Seu cargo não registra ponto nesta data.";
  - offline (`SyncItemAsync`): novo resultado por item `not_allowed` (o lote não falha), usando
    a data do aparelho (`punchedAt`) para resolver o cargo vigente — atende o caso de borda
    "offline enviado depois da mudança de cargo".
  - aprovação de marcação pendente antiga continua permitida (o status evolui normalmente).
- **Alternatives considered**: 403 — não é falta de permissão, é regra de negócio (mesmo padrão
  dos demais 422 da 001).

## R-04 — Modelo de equipes (N:N) e auditoria

- **Decision**: três tabelas novas — `teams`, `team_members` (colaboradores) e
  `team_managers` (gerentes). Os vínculos usam **remoção lógica** (`removed_at`,
  `removed_by_user_id`) em vez de `DELETE`; vínculo ativo = `removed_at is null`, com índice
  único parcial `(team_id, member_id) where removed_at is null`. Equipes excluídas também são
  lógicas (`deleted_at`), com nome único entre as não excluídas.
- **Rationale**: FR-017 exige "quem fez e quando" para inclusão, remoção e designação; a
  constituição proíbe cascata e o histórico de ponto é auditável. Remoção lógica dá a trilha
  sem tabela de eventos genérica.
- **Escopo temporal**: a participação em equipe **não** é versionada por data. O escopo do
  gerente é avaliado pela participação **atual** (inclusive para consultar dias passados do
  colaborador). Quem sai da equipe deixa de ser visível ao gerente, mesmo no histórico.
- **Alternatives considered**:
  - Vínculo com vigência (`effective_from/to`) como `member_positions` — complexidade sem
    requisito na spec.
  - Coluna `team_id` em `members` — impede N:N (Clarification Q1).

## R-05 — Substituição do gestor por cargo (FR-027)

- **Decision**: uma migration única:
  1. marca `companies.teams_migration_notice = true` nas empresas que tinham linhas em
     `manager_positions`;
  2. remove a tabela `manager_positions` e a coluna `members.is_manager`;
  3. cria as tabelas de equipe.
  Código removido: `ManagerPosition`, `ManagerUpdateInfo` + validator,
  `PUT members/{id}/manager`, `ListManagedPositionIdsAsync`, `ReplaceManagedPositionsAsync`,
  campos `isManager/managedPositionIds` dos DTOs. O responsável vê um aviso (campo
  `myAccess.teamsMigrationNotice`) até dispensá-lo em
  `POST /companies/{id}/teams-migration-notice/dismiss`.
- **Rationale**: Clarification Q2 (substituir, sem conversão automática). O aviso por empresa é
  o mínimo para cumprir "o responsável MUST ser avisado".
- **Alternatives considered**: manter as colunas obsoletas sem uso — deixa código e contrato
  ambíguos; converter automaticamente — rejeitado na clarificação.

## R-06 — Política de acesso por equipe

- **Decision**: `AccessContext` troca `IsManager/ManagedPositionIds` por
  `ManagedTeamIds` (equipes ativas que o membro gerencia) e `TeamIds` (equipes de que é
  colaborador). Regras centralizadas em `CompanyAccessPolicy`:
  - `CanSuperviseAsync(ctx, targetMemberId)`: responsável → sim; senão, o alvo é colaborador
    ativo de alguma equipe em `ManagedTeamIds`.
  - `RequireManagesTeam(ctx, teamId)`: responsável ou gerente ativo da equipe.
  - Revisão de marcação: além de `CanSupervise`, não-responsável não revisa a própria (já
    existe).
  - Troca de cargo por gerente (`CanChangePositionAsync`): alvo supervisionável **e** alvo ≠
    chamador **e** alvo ≠ responsável **e** alvo não é gerente de nenhuma equipe que o chamador
    gerencia e que o alvo integra como colaborador ou gerente (FR-014).
  - Painel de aprovações e listagem de membros: escopo = colaboradores das equipes
    gerenciadas (o gerente não aparece para si mesmo como pendência a aprovar).
- **Concorrência** (decisão simultânea por gerentes de equipes diferentes): a transição de
  status já valida `Pending →` dentro da transação; adicionar verificação otimista
  (`UPDATE punches SET status=… WHERE punch_id=… AND status=pending`, 0 linhas → 409
  "Esta marcação já foi decidida.").
- **Alternatives considered**: policies do ASP.NET por atributo — o escopo depende de dados
  (equipe do alvo), então continua no domínio como hoje.

## R-07 — Convites vinculados a equipe

- **Decision**: `invitations.team_id` (nullable). Responsável cria com ou sem equipe; gerente
  só com uma equipe que gerencia (obrigatório). Listagem: responsável vê todos (filtro
  `teamId` opcional); gerente vê os das suas equipes. Aceite: cria/reativa o membro como hoje
  e insere `team_members` se `team_id` não for nulo e a equipe não estiver excluída. Exclusão
  de equipe revoga os convites ativos dela (FR-009). Convite continua válido se o gerente
  autor perder a gerência (caso de borda).
- **Rationale**: menor mudança no fluxo de convite existente.

## R-08 — Visão de gerente na tela principal (dados)

- **Decision**: dois endpoints de leitura agregada, calculados com o mesmo padrão em lote do
  painel (consultas por empresa + avaliação em memória):
  - `GET teams/overview` → por equipe: colaboradores ativos, sem marcação hoje, marcações
    pendentes (qualquer data). Para o responsável, inclui o grupo "Sem equipe".
  - `GET teams/{teamId}/collaborators` (e `teams/unassigned/collaborators` para o
    responsável) → por colaborador: nome, cargo, `daySituation`
    (`working|missing|complete|dayOff|noPunch`) e pendências.
  - A lista de pontos do colaborador reaproveita `GET members/{id}/punches` +
    `GET members/{id}/summary`, acrescentando `filter=all|pending|manual`.
- **daySituation** (hoje, fuso da empresa): `noPunch` se o cargo não registra ponto; `dayOff`
  se não é dia útil; `missing` se dia útil sem marcações efetivas; `complete` se não
  `incomplete`; senão `working`.
- **Rationale**: SC-001/SC-006 — o resumo deve sair numa chamada só, sem N chamadas por
  colaborador. 100 colaboradores × 1 dia é trivial para o avaliador em memória.
- **Alternatives considered**: reaproveitar `GET approvals` — retorna só quem tem pendência ou
  falta, não o time inteiro, e não agrega por equipe.

## R-09 — Papel no frontend e tela principal

- **Decision**: `GET /companies/{id}` → `myAccess` passa a trazer `isOwner`,
  `managedTeams: [{ teamId, name }]`, `teamIds`, `recordsPunchesToday` e
  `teamsMigrationNotice`. `useRole` deriva: `hasClock = recordsPunchesToday`,
  `hasTeamsView = isOwner || managedTeams.length > 0`, `canSupervise = hasTeamsView`. A rota
  `/` vira `HomePage`, que escolhe entre: só relógio, só visão de equipes, abas
  ("Meu ponto"/"Equipes", estado em `?aba=`), ou aviso "seu cargo não registra ponto".
  O conteúdo atual de `ClockPage` é extraído para um componente reaproveitado pela aba.
- **Preservação de estado entre abas** (US6-5): ambas as abas permanecem montadas (oculta a
  inativa) e filtros/equipe aberta ficam na URL (`?aba=equipes&equipe=…`).
- **Offline**: overview e colaboradores usam `cache: "network-first"` (padrão
  `pontua-cache`), exibindo `StaleDataNotice`.

## R-10 — Execução por agente (Princípio VIII)

- **Decision**: contrato definido neste plano antes da implementação; tarefas separadas:
  - `dotnet-developer`: migration, entidades `Team`/`TeamMember`/`TeamManager`, services,
    policy, endpoints, remoção do gestor por cargo, testes xUnit.
  - `ux-designer`: tela principal com abas, visão de equipes (lista de equipes e resumo de
    colaboradores), lista de pontos do colaborador com filtro, gestão de equipe (membros,
    gerentes, convites), opção "Não registra ponto" no editor de cargo, aviso de migração.
  - `react-developer`: entidade `team` (skill `react-architecture`), `HomePage`, novas rotas,
    ajustes em `useRole`, cargos, convites, membros, i18n e testes Vitest/axe — **depois** do
    `ux-designer`.
