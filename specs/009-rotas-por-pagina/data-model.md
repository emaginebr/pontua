# Data Model: Uma rota por página

Sem mudanças no banco de dados, na API ou em DTOs. Os "modelos" desta feature são estruturas do
frontend que descrevem rotas; o contrato completo está em [contracts/ui-routes.md](./contracts/ui-routes.md).

## RoutePath (frontend, `routes/paths.ts`)

Construtor tipado de um endereço novo.

| Campo | Tipo | Regra |
|---|---|---|
| `pattern` | `string` | padrão do React Router (ex.: `/company/teams/:teamId/edit`), usado só em `routes.tsx` |
| `build(params, query?)` | `(…) => string` | monta o endereço; ids passam por `encodeURIComponent`; query vazia/indefinida é omitida |
| `access` | `"pub" \| "auth" \| "nocomp" \| "comp" \| "sup" \| "owner" \| "step"` | documental; a guarda real é a árvore de `routes.tsx` (testada pela matriz de acesso) |
| `onlineOnly` | `boolean` | página fora do precache (plano, pagamento, cadastro, landing, recuperação de senha) |

## QueryParam (frontend, `routes/paths.ts`)

Nomes e valores aceitos dos parâmetros de query (R-03 da pesquisa).

| Nome | Valores | Páginas |
|---|---|---|
| `period` | `monthly`, `yearly` | landing, cadastro, plano, troca de plano |
| `plan` | código do plano (da API) ou `free` | landing, cadastro, troca de plano |
| `origin` | `signup` | troca de plano (modo boas-vindas) |
| `invite` | token/link ou `1` | cadastro, boas-vindas |
| `action` | `punch` | `/app` |
| `type` | `all`, `pending`, `missing` | aprovações |
| `position`, `team` | id | aprovações, membros, convite novo |
| `status` | por página (`inactive`; `archived`; `active`/`used`/`expired`/`revoked`; `all`/`no-punch`/`pending`) | membros, cargos, convites, aba Equipes |
| `filter` | `all`, `pending`, `manual` | pontos do colaborador |
| `q`, `list` | texto; `1` | aba Equipes |
| `date` | `YYYY-MM-DD` | marcação manual |
| `month`, `start`, `end` | inalterados | filtros de período |

## LegacyRule (frontend, `routes/legacy.ts`)

Uma linha da tabela de equivalência (seção 2 do contrato).

| Campo | Tipo | Regra |
|---|---|---|
| `from` | padrão antigo (ex.: `/equipes/:teamId/colaboradores/:memberId`) | casado com `matchPath` |
| `to(params, search)` | `string` | endereço novo, já com query traduzida |
| `queryMap` | `Record<antigo, {name, values?}>` | renomeia parâmetros e traduz valores; desconhecidos são descartados |

Invariantes:
- Toda rota antiga da FR-001 tem exatamente uma regra; todo `to` produz uma rota que existe no
  `paths.ts` (teste).
- O fragmento (`#…`) é sempre preservado; `state` é preservado.
- `translateLegacyPath(path)` é pura e também é usada ao ler `pontua:returnTo` e `pontua:planIntent`.

## FormPageOrigin (frontend)

Origem de uma página de formulário.

| Campo | Tipo | Regra |
|---|---|---|
| `state.from` | `string` (caminho + query interno) | definido por quem abre o formulário; só caminhos internos começando com `/` (nunca URL externa) |
| origem natural | `RoutePath` | da tabela da R-06; usada quando não há `state.from` |

## Backend

Sem entidades novas. Muda só o texto de constantes e templates (contrato, seção 4):
`InvitationService.INVITE_PATH`, `PasswordResetService.RESET_PATH` e 9 templates de e-mail (html/txt).
