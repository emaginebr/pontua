/**
 * Parte dos endereços antigos que precisa estar na casca (feature 009, contracts/ui-routes.md §2,
 * research R-02/R-05): os padrões registrados em `routes.tsx` (que apontam para o `LegacyRedirect`,
 * fora do precache) e a tradução da raiz `/?aba=…`/`/?acao=…`. A raiz fica aqui, e não no chunk do
 * redirecionamento, porque o PWA instalado antes da mudança guarda o atalho antigo
 * (`/?acao=registrar`) e precisa abrir o ponto também sem conexão. O resto da tabela fica em
 * `legacy.ts`, baixado sob demanda.
 */
import { APP_TAB_TEAMS, QUERY, QUERY_VALUES, paths } from "./paths";
import type { QueryParams } from "./paths";

/** Padrões antigos (React Router), fora das guardas e antes do `*`. */
export const LEGACY_ROUTE_PATTERNS: readonly string[] = [
  "/entrar",
  "/esqueci-senha",
  "/redefinir-senha",
  "/cadastro/*",
  "/convite/:token",
  "/pagamento/retorno",
  "/bem-vindo",
  "/empresas/nova",
  "/contratar",
  "/conta",
  "/historico/*",
  "/aprovacoes",
  "/empresa/*",
  "/equipes/*",
];

const TAB_PARAM = "aba";
const ACTION_PARAM = "acao";

/** Valor antigo → novo; valor fora do mapa é descartado. */
export type LegacyValueMap = ReadonlyMap<string, string>;

/** Monta o mapa: pares antigos e valores já no formato novo (passam sem tradução). */
export const legacyValues = (legacy: Record<string, string>, ...current: string[]): LegacyValueMap =>
  new Map([...Object.entries(legacy), ...current.map((value): [string, string] => [value, value])]);

/** Situação da aba Equipes (`situacao` → `status`). */
export const TEAMS_STATUS_VALUES = legacyValues(
  { todos: "all", "sem-marcacao": "no-punch", "com-pendencia": "pending" },
  "all",
  "no-punch",
  "pending",
);

/** Equipe "sem equipe" (`sem-equipe` → `no-team`); ids passam como estão. */
export const legacyTeam = (value: string | null): string | undefined =>
  value === "sem-equipe" ? QUERY_VALUES.noTeam : (value ?? undefined);

/** Lê um parâmetro antigo traduzindo o valor (desconhecido = descartado). */
export const legacyValue = (query: URLSearchParams, name: string, map: LegacyValueMap): string | undefined => {
  const value = query.get(name);
  return value === null ? undefined : map.get(value);
};

/**
 * Raiz com parâmetros antigos (`/?aba=equipes&equipe&busca&situacao&lista`, `/?aba=ponto`,
 * `/?acao=registrar`) → endereço novo; `null` quando a query não traz `aba` nem `acao`.
 */
export const translateLegacyRoot = (search: string): string | null => {
  const query = new URLSearchParams(search);
  const tab = query.get(TAB_PARAM);
  const action = query.get(ACTION_PARAM);
  if (tab === null && action === null) return null;
  if (action === "registrar") return paths.app({ [QUERY.action]: QUERY_VALUES.actionPunch });
  if (tab !== APP_TAB_TEAMS && tab !== "equipes") return paths.app();
  const teamsQuery: QueryParams = {
    [QUERY.team]: legacyTeam(query.get("equipe")),
    [QUERY.q]: query.get("busca"),
    [QUERY.status]: legacyValue(query, "situacao", TEAMS_STATUS_VALUES),
    [QUERY.list]: query.get("lista") === QUERY_VALUES.on ? QUERY_VALUES.on : undefined,
  };
  return paths.appTeams(teamsQuery);
};
