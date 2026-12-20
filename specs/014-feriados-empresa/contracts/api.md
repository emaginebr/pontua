# Contrato: Feriados da empresa (014)

Base: `api/companies/{companyId}`. Gestão: só o dono (403 para os demais). Erros no `ErrorResult`.

## Regiões
- `GET regions` → `[{ "regionId": 1, "name": "Curitiba", "teamCount": 2, "holidayCount": 1 }]`
- `POST regions` `{ "name": "Curitiba" }` → 201 região. 409 nome duplicado.
- `PUT regions/{regionId}` `{ "name": "..." }` → 200.
- `DELETE regions/{regionId}` → 204; 409 se usada por equipe ou feriado (mensagem com as contagens).

## Equipe
- `TeamInfo`/`TeamDetail` ganham `"region": { "regionId": 1, "name": "Curitiba" } | null`.
- `PUT teams/{teamId}` aceita `"regionId": 1 | null` (opcional; ausente = não muda). 400 se a região é
  de outra empresa.

## Feriados
- `GET holidays?year=2026` → ordenados por data:
  ```json
  [{ "holidayId": 9, "date": "2026-11-20", "name": "Dia Nacional de Zumbi e da Consciência Negra",
     "scope": "company", "region": null, "team": null, "national": true }]
  ```
  `scope`: `company|region|team`; `region`/`team`: `{ id, name }` conforme o escopo.
- `POST holidays` `{ "date": "2026-03-19", "name": "São José", "scope": "region", "regionId": 1 }` →
  201. 400 campos (nome 1..80; regionId/teamId conforme o escopo); 409 mesma data e abrangência.
- `PUT holidays/{holidayId}` `{ "name": "..." }` → 200 (só renomeia; data e abrangência: remover e
  cadastrar de novo).
- `DELETE holidays/{holidayId}` → 204.
- `POST holidays/national?year=2026` → 200 `{ "added": 12, "skipped": 2 }`.

## Efeito nos dias
- `DayRecord.holiday`: `{ "name": "Natal", "scope": "company" } | null`. Com feriado:
  `isWorkDay=false`, `expectedMinutes=0`, `issue=null` (salvo marcação aguardando aprovação).
- `PendingPanelMember` e `CollaboratorStatus` (hoje): dia de feriado sem marcação não aparece como
  `missing`; `CollaboratorStatus.daySituation` = `dayOff`.
