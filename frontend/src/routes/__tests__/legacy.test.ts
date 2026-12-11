import { matchPath } from "react-router-dom";
import { LEGACY_RULES, translateLegacyPath } from "../legacy";
import { LEGACY_ROUTE_PATTERNS, translateLegacyRoot } from "../legacyEntry";
import { ROUTE_PATTERNS } from "../paths";

/** Tabela da seção 2 de contracts/ui-routes.md: antigo → novo. */
const CASES: Array<[string, string]> = [
  ["/entrar", "/login"],
  ["/esqueci-senha", "/forgot-password"],
  ["/redefinir-senha#token=abc.123", "/reset-password#token=abc.123"],
  ["/cadastro?plano=team&periodo=anual&convite=tok123", "/signup?plan=team&period=yearly&invite=tok123"],
  ["/cadastro?plano=business&periodo=mensal", "/signup?plan=business&period=monthly"],
  ["/cadastro", "/signup"],
  ["/cadastro/verificar", "/signup/verify"],
  ["/cadastro/empresa", "/signup/company"],
  ["/cadastro/plano?plano=team&periodo=anual", "/signup/plan?plan=team&period=yearly"],
  ["/cadastro/pagamento?plano=unlimited&periodo=mensal", "/signup/payment?plan=unlimited&period=monthly"],
  ["/cadastro/concluir", "/signup/done"],
  ["/convite/k7Qm2xR9vLp4abcd", "/invite/k7Qm2xR9vLp4abcd"],
  ["/pagamento/retorno", "/company/plan"],
  ["/bem-vindo", "/welcome"],
  ["/bem-vindo?convite=1", "/welcome?invite=1"],
  ["/empresas/nova", "/companies/new"],
  ["/contratar", "/subscribe"],
  ["/conta", "/account"],
  ["/?aba=equipes&equipe=3&busca=bia&situacao=com-pendencia&lista=1", "/app/teams?team=3&q=bia&status=pending&list=1"],
  ["/?aba=equipes&equipe=sem-equipe&situacao=sem-marcacao", "/app/teams?team=no-team&status=no-punch"],
  ["/?aba=ponto", "/app"],
  ["/?acao=registrar", "/app?action=punch"],
  ["/historico", "/history"],
  ["/historico?month=2026-11", "/history?month=2026-11"],
  ["/historico?start=2026-11-01&end=2026-11-15", "/history?start=2026-11-01&end=2026-11-15"],
  ["/historico/marcacao/42", "/history/punches/42"],
  ["/aprovacoes?tipo=pending&cargo=2&equipe=5&month=2026-11", "/approvals?type=pending&position=2&team=5&month=2026-11"],
  ["/empresa", "/company"],
  ["/empresa/plano", "/company/plan"],
  ["/empresa/plano?periodo=anual", "/company/plan?period=yearly"],
  ["/empresa/plano?pagar=1", "/company/plan/pay"],
  ["/empresa/plano?gratis=1", "/company/plan/change?plan=free"],
  ["/empresa/plano?contratar=team&periodo=anual", "/company/plan/change?plan=team&period=yearly"],
  [
    "/empresa/plano?contratar=business&periodo=mensal&origem=cadastro",
    "/company/plan/change?plan=business&period=monthly&origin=signup",
  ],
  ["/empresa/membros?situacao=inativos&cargo=2&equipe=sem-equipe", "/company/members?status=inactive&position=2&team=no-team"],
  ["/empresa/membros/15", "/company/members/15"],
  ["/empresa/equipes", "/company/teams"],
  ["/empresa/equipes/7", "/company/teams/7"],
  ["/equipes/7/colaboradores/15?filtro=pendentes", "/teams/7/members/15?filter=pending"],
  ["/equipes/sem-equipe/colaboradores/15?filtro=manuais", "/teams/no-team/members/15?filter=manual"],
  ["/equipes/7/colaboradores/15?filtro=todas&month=2026-10", "/teams/7/members/15?filter=all&month=2026-10"],
  ["/empresa/cargos", "/company/positions"],
  ["/empresa/cargos?situacao=arquivados", "/company/positions?status=archived"],
  ["/empresa/cargos/novo", "/company/positions/new"],
  ["/empresa/cargos/4", "/company/positions/4"],
  ["/empresa/convites?situacao=expired", "/company/invitations?status=expired"],
  ["/empresa/configuracoes", "/company/settings"],
];

describe("translateLegacyPath (contracts/ui-routes.md §2)", () => {
  it.each(CASES)("%s → %s", (legacy, expected) => {
    expect(translateLegacyPath(legacy)).toBe(expected);
  });

  it("valores já em inglês passam sem tradução", () => {
    expect(translateLegacyPath("/empresa/plano?periodo=yearly")).toBe("/company/plan?period=yearly");
    expect(translateLegacyPath("/empresa/membros?situacao=inactive")).toBe("/company/members?status=inactive");
    expect(translateLegacyPath("/equipes/7/colaboradores/15?filtro=manual")).toBe("/teams/7/members/15?filter=manual");
    expect(translateLegacyPath("/?aba=equipes&situacao=no-punch")).toBe("/app/teams?status=no-punch");
  });

  it("valores desconhecidos e parâmetros não listados são descartados", () => {
    expect(translateLegacyPath("/empresa/plano?periodo=semestral")).toBe("/company/plan");
    expect(translateLegacyPath("/empresa/membros?situacao=talvez&xyz=1")).toBe("/company/members");
    expect(translateLegacyPath("/equipes/7/colaboradores/15?filtro=constructor")).toBe("/teams/7/members/15");
    expect(translateLegacyPath("/aprovacoes?tipo=qualquer")).toBe("/approvals");
    expect(translateLegacyPath("/bem-vindo?convite=sim")).toBe("/welcome");
    expect(translateLegacyPath("/?aba=equipes&lista=0")).toBe("/app/teams");
  });

  it("preserva o fragmento e troca a âncora antiga dos planos", () => {
    expect(translateLegacyPath("/conta#topo")).toBe("/account#topo");
    expect(translateLegacyPath("/cadastro?plano=team#planos")).toBe("/signup?plan=team#plans");
  });

  it("escapa os segmentos dinâmicos", () => {
    expect(translateLegacyPath("/convite/a%2Fb")).toBe("/invite/a%2Fb");
    expect(translateLegacyPath("/empresa/membros/%E0")).toBeNull();
  });

  it("endereços novos, raiz sem parâmetros antigos e caminhos desconhecidos não são legado", () => {
    expect(translateLegacyPath("/login")).toBeNull();
    expect(translateLegacyPath("/company/plan?period=yearly")).toBeNull();
    expect(translateLegacyPath("/")).toBeNull();
    expect(translateLegacyPath("/?period=yearly")).toBeNull();
    expect(translateLegacyPath("/empresa/nada")).toBeNull();
    expect(translateLegacyPath("/equipes/7")).toBeNull();
  });

  it("todo destino existe em ROUTE_PATTERNS", () => {
    const patterns = Object.values(ROUTE_PATTERNS);
    for (const [legacy] of CASES) {
      const target = translateLegacyPath(legacy);
      expect(target).not.toBeNull();
      const pathname = new URL(target ?? "", "http://x").pathname;
      expect(patterns.some((pattern) => matchPath(pattern, pathname) !== null)).toBe(true);
    }
  });

  it("toda regra é alcançável por um padrão registrado em routes.tsx", () => {
    for (const rule of LEGACY_RULES) {
      const sample = rule.pattern.replace(/:[a-zA-Z]+/g, "1");
      expect(LEGACY_ROUTE_PATTERNS.some((pattern) => matchPath(pattern, sample) !== null)).toBe(true);
    }
  });

  it("translateLegacyRoot: só com `aba` ou `acao`", () => {
    expect(translateLegacyRoot("")).toBeNull();
    expect(translateLegacyRoot("?period=yearly")).toBeNull();
    expect(translateLegacyRoot("?aba=qualquer")).toBe("/app");
  });
});
