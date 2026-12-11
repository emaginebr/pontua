/**
 * Equivalência dos endereços antigos (feature 009, contracts/ui-routes.md §2, research R-02/R-03):
 * tabela declarativa (padrão antigo → construtor de `paths`) e tradução dos parâmetros e valores.
 * Carregado sob demanda e **fora do precache** (`vite.config.ts`): só o `LegacyRedirect` e a leitura
 * de `pontua:returnTo` no login o importam. Função pura, sem React.
 */
import { legacyTeam, legacyValue, legacyValues, translateLegacyRoot } from "./legacyEntry";
import { PLANS_ANCHOR, QUERY, QUERY_VALUES, paths } from "./paths";
import type { QueryParams } from "./paths";

/** Regra: padrão antigo (`:nome` = segmento) → endereço novo (sem fragmento). */
export interface LegacyRule {
  pattern: string;
  to: (params: Readonly<Record<string, string>>, query: URLSearchParams) => string;
}

const PERIOD_VALUES = legacyValues({ mensal: "monthly", anual: "yearly" }, "monthly", "yearly");
const MEMBER_STATUS_VALUES = legacyValues({ inativos: "inactive" }, "inactive");
const POSITION_STATUS_VALUES = legacyValues({ arquivados: "archived" }, "archived");
const INVITATION_STATUS_VALUES = legacyValues({}, "active", "used", "expired", "revoked");
const APPROVAL_TYPE_VALUES = legacyValues({}, "all", "pending", "missing");
const FILTER_VALUES = legacyValues({ todas: "all", pendentes: "pending", manuais: "manual" }, "all", "pending", "manual");
const ORIGIN_VALUES = legacyValues({ cadastro: QUERY_VALUES.originSignup }, QUERY_VALUES.originSignup);

/** Parâmetro que passa como está (vazio = omitido pelo construtor). */
const keep = (query: URLSearchParams, name: string): string | undefined => query.get(name) ?? undefined;

/** Filtros de período (`month`, `start`, `end`): já estavam em inglês. */
const range = (query: URLSearchParams): QueryParams => ({
  [QUERY.month]: keep(query, QUERY.month),
  [QUERY.start]: keep(query, QUERY.start),
  [QUERY.end]: keep(query, QUERY.end),
});

const period = (query: URLSearchParams): string | undefined => legacyValue(query, "periodo", PERIOD_VALUES);

/** `?plano&periodo` do cadastro → `?plan&period`. */
const planChoice = (query: URLSearchParams): QueryParams => ({
  [QUERY.plan]: keep(query, "plano"),
  [QUERY.period]: period(query),
});

/** `/empresa/plano` e seus parâmetros de ação (`pagar`, `gratis`, `contratar`). */
const companyPlan = (query: URLSearchParams): string => {
  if (query.get("pagar") === "1") return paths.planPay();
  if (query.get("gratis") === "1") return paths.planChange({ plan: "free" });
  const contract = query.get("contratar");
  if (contract) {
    return paths.planChange({
      plan: contract,
      period: period(query),
      origin: legacyValue(query, "origem", ORIGIN_VALUES),
    });
  }
  return paths.plan({ [QUERY.period]: period(query) });
};

/** Tabela da seção 2 do contrato (a raiz `/` com `aba`/`acao` é tratada à parte). */
export const LEGACY_RULES: readonly LegacyRule[] = [
  { pattern: "/entrar", to: () => paths.login() },
  { pattern: "/esqueci-senha", to: () => paths.forgotPassword() },
  { pattern: "/redefinir-senha", to: () => paths.resetPassword() },
  {
    pattern: "/cadastro",
    to: (_, q) => paths.signup({ ...planChoice(q), [QUERY.invite]: keep(q, "convite") }),
  },
  { pattern: "/cadastro/verificar", to: () => paths.signupVerify() },
  { pattern: "/cadastro/empresa", to: () => paths.signupCompany() },
  { pattern: "/cadastro/plano", to: (_, q) => paths.signupPlan(planChoice(q)) },
  { pattern: "/cadastro/pagamento", to: (_, q) => paths.signupPayment(planChoice(q)) },
  { pattern: "/cadastro/concluir", to: () => paths.signupDone() },
  { pattern: "/convite/:token", to: ({ token = "" }) => paths.invite(token) },
  { pattern: "/pagamento/retorno", to: () => paths.plan() },
  {
    pattern: "/bem-vindo",
    to: (_, q) =>
      paths.welcome({ [QUERY.invite]: q.get("convite") === QUERY_VALUES.on ? QUERY_VALUES.on : undefined }),
  },
  { pattern: "/empresas/nova", to: () => paths.companyNew() },
  { pattern: "/contratar", to: () => paths.subscribe() },
  { pattern: "/conta", to: () => paths.account() },
  { pattern: "/historico", to: (_, q) => paths.history(range(q)) },
  { pattern: "/historico/marcacao/:punchId", to: ({ punchId = "" }) => paths.punchDetail(punchId) },
  {
    pattern: "/aprovacoes",
    to: (_, q) =>
      paths.approvals({
        [QUERY.type]: legacyValue(q, "tipo", APPROVAL_TYPE_VALUES),
        [QUERY.position]: keep(q, "cargo"),
        [QUERY.team]: legacyTeam(q.get("equipe")),
        ...range(q),
      }),
  },
  { pattern: "/empresa", to: () => paths.company() },
  { pattern: "/empresa/plano", to: (_, q) => companyPlan(q) },
  {
    pattern: "/empresa/membros",
    to: (_, q) =>
      paths.members({
        [QUERY.status]: legacyValue(q, "situacao", MEMBER_STATUS_VALUES),
        [QUERY.position]: keep(q, "cargo"),
        [QUERY.team]: legacyTeam(q.get("equipe")),
      }),
  },
  { pattern: "/empresa/membros/:memberId", to: ({ memberId = "" }, q) => paths.member(memberId, range(q)) },
  { pattern: "/empresa/equipes", to: () => paths.teams() },
  { pattern: "/empresa/equipes/:teamId", to: ({ teamId = "" }) => paths.team(teamId) },
  {
    pattern: "/equipes/:teamId/colaboradores/:memberId",
    to: ({ teamId = "", memberId = "" }, q) =>
      paths.collaboratorPunches(legacyTeam(teamId) ?? teamId, memberId, {
        [QUERY.filter]: legacyValue(q, "filtro", FILTER_VALUES),
        ...range(q),
      }),
  },
  {
    pattern: "/empresa/cargos",
    to: (_, q) => paths.positions({ [QUERY.status]: legacyValue(q, "situacao", POSITION_STATUS_VALUES) }),
  },
  { pattern: "/empresa/cargos/novo", to: () => paths.positionNew() },
  { pattern: "/empresa/cargos/:positionId", to: ({ positionId = "" }) => paths.position(positionId) },
  {
    pattern: "/empresa/convites",
    to: (_, q) =>
      paths.invitations({ [QUERY.status]: legacyValue(q, "situacao", INVITATION_STATUS_VALUES), ...range(q) }),
  },
  { pattern: "/empresa/configuracoes", to: () => paths.settings() },
];

const segments = (path: string): string[] => path.split("/").filter((part) => part.length > 0);

/** Casa `pathname` com o padrão; devolve os segmentos dinâmicos ou `null`. */
const matchRule = (pattern: string, pathname: string): Record<string, string> | null => {
  const expected = segments(pattern);
  const actual = segments(pathname);
  if (expected.length !== actual.length) return null;
  const params: Record<string, string> = {};
  for (const [index, part] of expected.entries()) {
    const value = actual[index] ?? "";
    if (part.startsWith(":")) {
      try {
        params[part.slice(1)] = decodeURIComponent(value);
      } catch {
        return null;
      }
    } else if (part !== value) {
      return null;
    }
  }
  return params;
};

/** Fragmento preservado; a âncora antiga dos planos vira a nova. */
const translateHash = (hash: string): string => (hash === "#planos" ? `#${PLANS_ANCHOR}` : hash);

/**
 * Endereço antigo (`pathname?search#hash`) → endereço novo, com o fragmento preservado; `null`
 * quando não é um endereço antigo conhecido (inclui os endereços novos).
 */
export const translateLegacyPath = (path: string): string | null => {
  let url: URL;
  try {
    url = new URL(path, "http://pontua.invalid");
  } catch {
    return null;
  }
  const hash = translateHash(url.hash);
  if (segments(url.pathname).length === 0) {
    const root = translateLegacyRoot(url.search);
    return root === null ? null : `${root}${hash}`;
  }
  for (const rule of LEGACY_RULES) {
    const params = matchRule(rule.pattern, url.pathname);
    if (params) return `${rule.to(params, url.searchParams)}${hash}`;
  }
  return null;
};
