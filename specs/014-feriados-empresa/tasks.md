# Tasks: Feriados da empresa (nacionais, regionais e por equipe)

**Input**: `specs/014-feriados-empresa/` (plan.md, spec.md, research.md, data-model.md, contracts/api.md, quickstart.md)
**Tests**: incluídos (xUnit e Vitest + vitest-axe são padrão do projeto).
**Agentes**: backend `dotnet-developer`; design `ux-designer`; frontend `react-developer`.

## Phase 1: Setup

- [X] T001 [P] Especificação visual (ux-designer): tela Feriados (lista por ano com seletor de ano, abrangência de cada item, ação "Adicionar feriados nacionais de {ano}" com resultado, vazio), formulário de feriado (data, nome, abrangência empresa/região/equipe), tela Regiões (lista, criar, renomear, excluir com bloqueio quando em uso), campo Região no formulário/detalhe de equipe, entrada no menu da Empresa e exibição "Feriado · {nome}" no `DayCard` em `docs/design/components.md` (nova seção) e mockup `docs/design/screens/holidays-014.html`

## Phase 2: Foundational (bloqueia as histórias)

- [X] T002 Entidades `Region`, `Holiday`, enum `HolidayScope` e `Team.RegionId` em `backend/Pontua.Domain/Models/` e `Enums/`, com validações de escopo (data-model)
- [X] T003 `PontuaContext` + migration `AddCompanyHolidays` (tabelas, FK, check de escopo, índices únicos parciais) em `backend/Pontua.Infra/`
- [X] T004 Repositórios `IRegionRepository`/`RegionRepository` e `IHolidayRepository`/`HolidayRepository` (listar por empresa e intervalo) em `backend/Pontua.Infra.Interfaces/Repository/` e `backend/Pontua.Infra/Repository/`
- [X] T005 `HolidayCalendar` carregado em `backend/Pontua.Domain/Services/ScheduleVersions.cs` (feriados da empresa no intervalo, vínculos de equipe dos membros, região das equipes) e aplicado no `ScheduleResolver` (`ResolvedSchedule.Holiday`, `IsWorkDay=false`, `DailyMinutes` preservado) — R-01/R-03; ajustar todos os chamadores de `ScheduleVersions.LoadAsync`/`ResolveRange`
- [X] T006 `DayEvaluator`: feriado ⇒ previsto 0 e `JustifiedMinutes = DailyMinutes` (sem dupla contagem com justificativa 012) e `DayRecord.holiday` em `backend/Pontua.Domain/Services/DayEvaluator.cs`, `PunchMapper.cs`, `backend/Pontua.DTO/Punches/DayRecord.cs`
- [X] T007 [P] Testes do resolver/avaliador com feriado (empresa, região, equipe, vínculo na data, sem equipe, semana abonada, marcação em feriado fica pendente) em `backend/Pontua.Tests/Domain/`
- [X] T008 [P] Tipos `Holiday`, `Region`, `DayRecord.holiday`, `TeamInfo.region` em `frontend/src/types/`

**Checkpoint**: dias já respeitam feriados vindos do banco.

## Phase 3: User Story 1 - Feriados da empresa inteira (P1) 🎯 MVP

- [X] T009 [US1] `HolidayService` (listar por ano, criar, renomear, remover; só dono; 409 duplicado) + validator em `backend/Pontua.Domain/Services/` e `Validators/`
- [X] T010 [US1] `HolidaysController` (`GET/POST holidays`, `PUT/DELETE holidays/{id}`) em `backend/Pontua.API/Controllers/`
- [X] T011 [P] [US1] Testes do `HolidayService` (permissão, duplicado, efeito no histórico e em `pendingDays`) em `backend/Pontua.Tests/Domain/`
- [X] T012 [US1] Service/context/hook de feriados (react-architecture), `HolidaysPage` e `HolidayFormPage` (fora do precache), rota em `paths.ts`, entrada na área da Empresa em `frontend/src/`
- [X] T013 [US1] "Feriado · {nome}" no `DayCard` e nas telas que mostram o dia em `frontend/src/components/DayCard.tsx` e `utils/dayRows.ts`
- [X] T014 [P] [US1] Testes Vitest + axe das telas e do `DayCard` com feriado em `frontend/src/**/__tests__/`

## Phase 4: User Story 2 - Importar nacionais (P1)

- [X] T015 [US2] `BrazilNationalHolidays.For(year)` (fixos + móveis pela Páscoa) e `POST holidays/national?year=` idempotente em `backend/Pontua.Domain/Services/` e `HolidaysController`
- [X] T016 [P] [US2] Testes: datas de 2025, 2026 e 2027 contra o calendário oficial; importação repetida não duplica em `backend/Pontua.Tests/Domain/`
- [X] T017 [US2] Botão de importação com resultado ("12 adicionados") na `HolidaysPage` e teste em `frontend/src/`

## Phase 5: User Story 3 - Regionais e por equipe (P2)

- [X] T018 [US3] `RegionService` + `RegionsController` (CRUD, 409 em uso, nome único) e `regionId` em `PUT teams/{id}` + `TeamInfo.region` em `backend/`
- [X] T019 [P] [US3] Testes de regiões e de feriado regional/equipe ponta a ponta em `backend/Pontua.Tests/Domain/`
- [X] T020 [US3] `RegionsPage`, escopo região/equipe no `HolidayFormPage` e campo Região na equipe em `frontend/src/`
- [X] T021 [P] [US3] Testes Vitest + axe em `frontend/src/**/__tests__/`

## Phase 6: Polish

- [X] T022 `dotnet build` + `dotnet test`; `npx tsc -b`, `npm run lint`, `npx vitest run`, `npm run build && npm run check:pwa`
- [X] T023 Conferir `quickstart.md`

## Dependencies & Execution Order

- T001 (design) em paralelo com T002–T007 (backend). Frontend (T008, T012–T014, T017, T020, T021) depois do T001.
- Phase 2 → US1 → US2; US3 depende de US1 (formulário de feriado).
- Contrato fixo em `contracts/api.md` permite backend e frontend em paralelo.

## Implementation Strategy

MVP = Phase 2 + US1 (feriado da empresa inteira já tira faltas falsas). Depois US2 (importação) e US3.
