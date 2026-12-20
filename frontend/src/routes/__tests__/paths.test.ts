import { matchPath } from "react-router-dom";
import { APP_TAB_TEAMS, PLANS_ANCHOR, QUERY, QUERY_VALUES, ROUTE_PATTERNS, isPathUnder, paths } from "../paths";

describe("paths (contracts/ui-routes.md §1)", () => {
  it("monta as rotas sem parâmetros", () => {
    expect(paths.home()).toBe("/");
    expect(paths.login()).toBe("/login");
    expect(paths.forgotPassword()).toBe("/forgot-password");
    expect(paths.resetPassword()).toBe("/reset-password");
    expect(paths.signup()).toBe("/signup");
    expect(paths.signupVerify()).toBe("/signup/verify");
    expect(paths.signupCompany()).toBe("/signup/company");
    expect(paths.signupPlan()).toBe("/signup/plan");
    expect(paths.signupPayment()).toBe("/signup/payment");
    expect(paths.signupDone()).toBe("/signup/done");
    expect(paths.welcome()).toBe("/welcome");
    expect(paths.companyNew()).toBe("/companies/new");
    expect(paths.subscribe()).toBe("/subscribe");
    expect(paths.account()).toBe("/account");
    expect(paths.app()).toBe("/app");
    expect(paths.appTeams()).toBe("/app/teams");
    expect(paths.history()).toBe("/history");
    expect(paths.manualPunch()).toBe("/history/manual-punch");
    expect(paths.approvals()).toBe("/approvals");
    expect(paths.company()).toBe("/company");
    expect(paths.plan()).toBe("/company/plan");
    expect(paths.planPay()).toBe("/company/plan/pay");
    expect(paths.planBilling()).toBe("/company/plan/billing");
    expect(paths.planPaymentMethod()).toBe("/company/plan/payment-method");
    expect(paths.members()).toBe("/company/members");
    expect(paths.teams()).toBe("/company/teams");
    expect(paths.teamNew()).toBe("/company/teams/new");
    expect(paths.positions()).toBe("/company/positions");
    expect(paths.positionNew()).toBe("/company/positions/new");
    expect(paths.invitations()).toBe("/company/invitations");
    expect(paths.invitationNew()).toBe("/company/invitations/new");
    expect(paths.settings()).toBe("/company/settings");
  });

  it("monta as rotas com id", () => {
    expect(paths.invite("k7Qm2xR9")).toBe("/invite/k7Qm2xR9");
    expect(paths.punchDetail(42)).toBe("/history/punches/42");
    expect(paths.correctPunch(42)).toBe("/history/punches/42/correct");
    expect(paths.planPayment("pay_1")).toBe("/company/plan/payments/pay_1");
    expect(paths.member(7)).toBe("/company/members/7");
    expect(paths.memberPosition(7)).toBe("/company/members/7/position");
    expect(paths.team(3)).toBe("/company/teams/3");
    expect(paths.teamEdit(3)).toBe("/company/teams/3/edit");
    expect(paths.teamMembersAdd(3)).toBe("/company/teams/3/members/add");
    expect(paths.teamManager(3)).toBe("/company/teams/3/manager");
    expect(paths.collaboratorPunches(3, 9)).toBe("/teams/3/members/9");
    expect(paths.collaboratorPunches(QUERY_VALUES.noTeam, 9)).toBe("/teams/no-team/members/9");
    expect(paths.position(5)).toBe("/company/positions/5");
    expect(paths.justifyDay("2026-12-17")).toBe("/history/days/2026-12-17/justify");
    expect(paths.collaboratorJustifyDay(3, 9, "2026-12-17")).toBe("/teams/3/members/9/days/2026-12-17/justify");
    expect(paths.collaboratorJustifyDay(QUERY_VALUES.noTeam, 9, "2026-12-17")).toBe(
      "/teams/no-team/members/9/days/2026-12-17/justify",
    );
  });

  it("escapa ids com caracteres especiais", () => {
    expect(paths.invite("a b/c?d#e")).toBe("/invite/a%20b%2Fc%3Fd%23e");
    expect(paths.planPayment("x/y")).toBe("/company/plan/payments/x%2Fy");
    expect(paths.team("1&2")).toBe("/company/teams/1%262");
  });

  it("monta a query e omite valores vazios", () => {
    expect(paths.app({ [QUERY.action]: QUERY_VALUES.actionPunch })).toBe("/app?action=punch");
    expect(paths.appTeams({ team: 3, q: "ana maria", status: "pending", list: undefined })).toBe(
      "/app/teams?team=3&q=ana+maria&status=pending",
    );
    expect(paths.history({ month: "2026-05" })).toBe("/history?month=2026-05");
    expect(paths.history({ month: undefined, start: null, end: "" })).toBe("/history");
    expect(paths.plan({ period: "yearly" })).toBe("/company/plan?period=yearly");
    expect(paths.planChange({ plan: "free" })).toBe("/company/plan/change?plan=free");
    expect(paths.planChange({ plan: "team", period: "yearly", origin: QUERY_VALUES.originSignup })).toBe(
      "/company/plan/change?plan=team&period=yearly&origin=signup",
    );
    expect(paths.members({ status: QUERY_VALUES.inactive, position: 2, team: 3 })).toBe(
      "/company/members?status=inactive&position=2&team=3",
    );
    expect(paths.member(7, { month: "2026-05" })).toBe("/company/members/7?month=2026-05");
    expect(paths.collaboratorPunches(3, 9, { filter: "manual" })).toBe("/teams/3/members/9?filter=manual");
    expect(paths.positions({ status: QUERY_VALUES.archived })).toBe("/company/positions?status=archived");
    expect(paths.invitations({ status: "used" })).toBe("/company/invitations?status=used");
    expect(paths.invitationNew({ team: 3 })).toBe("/company/invitations/new?team=3");
    expect(paths.approvals({ type: "pending", position: 1, team: 2 })).toBe("/approvals?type=pending&position=1&team=2");
    expect(paths.welcome({ invite: QUERY_VALUES.on })).toBe("/welcome?invite=1");
    expect(paths.signup({ plan: "team", period: "monthly", invite: "abc" })).toBe(
      "/signup?plan=team&period=monthly&invite=abc",
    );
    expect(paths.signupPlan({ plan: "business", period: "yearly" })).toBe("/signup/plan?plan=business&period=yearly");
    expect(paths.signupPayment({ plan: "team", period: "monthly" })).toBe("/signup/payment?plan=team&period=monthly");
    expect(paths.manualPunch({ date: "2026-05-04" })).toBe("/history/manual-punch?date=2026-05-04");
    expect(paths.home({ period: "yearly" }, PLANS_ANCHOR)).toBe("/?period=yearly#plans");
  });

  it("todo padrão de ROUTE_PATTERNS tem construtor e o endereço construído casa com ele", () => {
    const sample: Record<keyof typeof ROUTE_PATTERNS, string> = {
      home: paths.home(),
      login: paths.login(),
      forgotPassword: paths.forgotPassword(),
      resetPassword: paths.resetPassword(),
      signup: paths.signup(),
      signupVerify: paths.signupVerify(),
      signupCompany: paths.signupCompany(),
      signupPlan: paths.signupPlan(),
      signupPayment: paths.signupPayment(),
      signupDone: paths.signupDone(),
      invite: paths.invite("abc"),
      welcome: paths.welcome(),
      companyNew: paths.companyNew(),
      subscribe: paths.subscribe(),
      account: paths.account(),
      app: paths.appTeams(),
      history: paths.history(),
      manualPunch: paths.manualPunch(),
      punchDetail: paths.punchDetail(1),
      correctPunch: paths.correctPunch(1),
      justifyDay: paths.justifyDay("2026-12-17"),
      approvals: paths.approvals(),
      company: paths.company(),
      plan: paths.plan(),
      planChange: paths.planChange({ plan: "team" }),
      planPay: paths.planPay(),
      planPayment: paths.planPayment(1),
      planBilling: paths.planBilling(),
      planPaymentMethod: paths.planPaymentMethod(),
      members: paths.members(),
      member: paths.member(1),
      memberPosition: paths.memberPosition(1),
      teams: paths.teams(),
      teamNew: paths.teamNew(),
      team: paths.team(1),
      teamEdit: paths.teamEdit(1),
      teamMembersAdd: paths.teamMembersAdd(1),
      teamManager: paths.teamManager(1),
      collaboratorPunches: paths.collaboratorPunches(QUERY_VALUES.noTeam, 1),
      collaboratorJustifyDay: paths.collaboratorJustifyDay(QUERY_VALUES.noTeam, 1, "2026-12-17"),
      positions: paths.positions(),
      positionNew: paths.positionNew(),
      position: paths.position(1),
      invitations: paths.invitations(),
      invitationNew: paths.invitationNew(),
      settings: paths.settings(),
      holidays: paths.holidays(2027),
      holidayNew: paths.holidayNew({ year: 2027, regionId: 2 }),
      holidayEdit: paths.holidayEdit(9),
      regions: paths.regions(),
      regionNew: paths.regionNew({ returnTo: QUERY_VALUES.returnHoliday }),
      regionEdit: paths.regionEdit(1),
    };
    for (const key of Object.keys(ROUTE_PATTERNS) as Array<keyof typeof ROUTE_PATTERNS>) {
      expect(typeof (paths as Record<string, unknown>)[key]).toBe("function");
      const pathname = (sample[key].split("?")[0] ?? "").split("#")[0] ?? "";
      expect(matchPath(ROUTE_PATTERNS[key], pathname), `${key}: ${pathname}`).not.toBeNull();
    }
    // `/app/:tab?` também casa com a tela inicial sem aba
    expect(matchPath(ROUTE_PATTERNS.app, paths.app())?.params.tab).toBeUndefined();
    expect(matchPath(ROUTE_PATTERNS.app, paths.appTeams())?.params.tab).toBe(APP_TAB_TEAMS);
  });

  it("feriados e regiões (014): ano só quando informado; pré-preenchimento e volta", () => {
    expect(paths.holidays()).toBe("/company/holidays");
    expect(paths.holidays(2027)).toBe("/company/holidays?year=2027");
    expect(paths.holidayNew({ year: 2026, date: "2026-03-19", teamId: 4 })).toBe(
      "/company/holidays/new?year=2026&date=2026-03-19&teamId=4",
    );
    expect(paths.holidayEdit(9)).toBe("/company/holidays/9/edit");
    expect(paths.holidayEdit(9, 2027)).toBe("/company/holidays/9/edit?year=2027");
    expect(paths.regionNew()).toBe("/company/regions/new");
    expect(paths.regionNew({ returnTo: QUERY_VALUES.returnHoliday })).toBe("/company/regions/new?returnTo=holiday");
    expect(paths.regionEdit(3)).toBe("/company/regions/3/edit");
  });

  it("isPathUnder confere o prefixo por segmento", () => {
    expect(isPathUnder("/company/plan", paths.plan())).toBe(true);
    expect(isPathUnder("/company/plan/pay", paths.plan())).toBe(true);
    expect(isPathUnder("/company/planned", paths.plan())).toBe(false);
  });
});
