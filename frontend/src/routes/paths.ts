/**
 * Fonte única dos endereços do app (feature 009, contracts/ui-routes.md §1, research R-01/R-03):
 * padrões do React Router (`ROUTE_PATTERNS`, usados só em `routes.tsx`), construtores tipados
 * (`paths.*`) e nomes/valores dos parâmetros de query (`QUERY`, `QUERY_VALUES`). Nenhum literal de
 * rota fica fora deste módulo. Sem dependências de outros módulos do app.
 */

/** Nomes dos parâmetros de query (data-model.md › QueryParam). */
export const QUERY = {
  period: "period",
  plan: "plan",
  origin: "origin",
  invite: "invite",
  action: "action",
  source: "source",
  type: "type",
  position: "position",
  team: "team",
  status: "status",
  filter: "filter",
  q: "q",
  list: "list",
  date: "date",
  month: "month",
  start: "start",
  end: "end",
  /** Feriados (feature 014): ano da lista, região/equipe pré-escolhidas e a volta da região */
  year: "year",
  regionId: "regionId",
  teamId: "teamId",
  returnTo: "returnTo",
} as const;

/** Valores fixos dos parâmetros de query. */
export const QUERY_VALUES = {
  /** `origin=signup`: troca de plano vinda do cadastro (modo boas-vindas) */
  originSignup: "signup",
  /** `action=punch`: atalho do PWA que abre a confirmação de ponto */
  actionPunch: "punch",
  /** `source=pwa`: `start_url` do manifesto */
  sourcePwa: "pwa",
  /** `invite=1` (boas-vindas) e `list=1` (aba Equipes) */
  on: "1",
  /** `status=inactive` (membros) */
  inactive: "inactive",
  /** `status=archived` (cargos) */
  archived: "archived",
  /** Equipe "sem equipe" (`team=no-team` e segmento de `/teams/:teamId/...`) */
  noTeam: "no-team",
  /** `returnTo=holiday`: "Nova região" aberta do formulário de feriado volta para ele */
  returnHoliday: "holiday",
} as const;

/** Segmento da aba "Equipes" em `/app/:tab?` (research R-04). */
export const APP_TAB_TEAMS = "teams";

/** Prefixo dos pontos do colaborador (`/teams/:teamId/members/:memberId`). */
export const COLLABORATOR_PUNCHES_PREFIX = "/teams";

/** Âncora da seção de planos da landing (`/#plans`). */
export const PLANS_ANCHOR = "plans";

/** Query de um endereço: valores vazios (`undefined`, `null`, `""`) são omitidos. */
export interface QueryParams {
  [name: string]: string | number | null | undefined;
}

/** Padrões do React Router (contracts/ui-routes.md §1); cada um tem construtor em `paths`. */
export const ROUTE_PATTERNS = {
  home: "/",
  login: "/login",
  forgotPassword: "/forgot-password",
  resetPassword: "/reset-password",
  signup: "/signup",
  signupVerify: "/signup/verify",
  signupCompany: "/signup/company",
  signupPlan: "/signup/plan",
  signupPayment: "/signup/payment",
  signupDone: "/signup/done",
  invite: "/invite/:code",
  welcome: "/welcome",
  companyNew: "/companies/new",
  subscribe: "/subscribe",
  account: "/account",
  app: "/app/:tab?",
  history: "/history",
  manualPunch: "/history/manual-punch",
  punchDetail: "/history/punches/:punchId",
  correctPunch: "/history/punches/:punchId/correct",
  justifyDay: "/history/days/:date/justify",
  approvals: "/approvals",
  company: "/company",
  plan: "/company/plan",
  planChange: "/company/plan/change",
  planPay: "/company/plan/pay",
  planPayment: "/company/plan/payments/:paymentId",
  planBilling: "/company/plan/billing",
  planPaymentMethod: "/company/plan/payment-method",
  members: "/company/members",
  member: "/company/members/:memberId",
  memberPosition: "/company/members/:memberId/position",
  teams: "/company/teams",
  teamNew: "/company/teams/new",
  team: "/company/teams/:teamId",
  teamEdit: "/company/teams/:teamId/edit",
  teamMembersAdd: "/company/teams/:teamId/members/add",
  teamManager: "/company/teams/:teamId/manager",
  collaboratorPunches: "/teams/:teamId/members/:memberId",
  collaboratorJustifyDay: "/teams/:teamId/members/:memberId/days/:date/justify",
  positions: "/company/positions",
  positionNew: "/company/positions/new",
  position: "/company/positions/:positionId",
  invitations: "/company/invitations",
  invitationNew: "/company/invitations/new",
  settings: "/company/settings",
  holidays: "/company/holidays",
  holidayNew: "/company/holidays/new",
  holidayEdit: "/company/holidays/:holidayId/edit",
  regions: "/company/regions",
  regionNew: "/company/regions/new",
  regionEdit: "/company/regions/:regionId/edit",
} as const;

/** Monta `path?query`, omitindo valores vazios (e o `?` quando não sobra nada). */
const withQuery = (path: string, query?: QueryParams): string => {
  const params = new URLSearchParams();
  for (const [name, value] of Object.entries(query ?? {})) {
    if (value !== undefined && value !== null && value !== "") params.set(name, String(value));
  }
  const search = params.toString();
  return search ? `${path}?${search}` : path;
};

/** Segmento dinâmico (id, código) escapado. */
const seg = (value: string | number): string => encodeURIComponent(String(value));

const P = ROUTE_PATTERNS;
const COMPANY = P.company;
const PLAN = P.plan;
const MEMBERS = P.members;
const TEAMS = P.teams;
const POSITIONS = P.positions;
const INVITATIONS = P.invitations;

/** Pré-preenchimento do "Novo feriado" (components.md §24.1). */
export interface HolidayNewQuery extends QueryParams {
  year?: number | null;
  date?: string | null;
  regionId?: number | null;
  teamId?: number | null;
}

export interface PlanChangeQuery extends QueryParams {
  plan: string;
  period?: string | null;
  origin?: string | null;
}

/** Construtores dos endereços novos (contracts/ui-routes.md §1). */
export const paths = {
  /** Landing (`/?period=…`), com âncora opcional (ex.: `PLANS_ANCHOR`) */
  home: (query?: QueryParams, anchor?: string): string => `${withQuery(P.home, query)}${anchor ? `#${anchor}` : ""}`,
  login: (): string => P.login,
  forgotPassword: (): string => P.forgotPassword,
  resetPassword: (): string => P.resetPassword,
  signup: (query?: QueryParams): string => withQuery(P.signup, query),
  signupVerify: (): string => P.signupVerify,
  signupCompany: (): string => P.signupCompany,
  signupPlan: (query?: QueryParams): string => withQuery(P.signupPlan, query),
  signupPayment: (query?: QueryParams): string => withQuery(P.signupPayment, query),
  signupDone: (): string => P.signupDone,
  invite: (code: string): string => `/invite/${seg(code)}`,
  welcome: (query?: QueryParams): string => withQuery(P.welcome, query),
  companyNew: (): string => P.companyNew,
  subscribe: (): string => P.subscribe,
  account: (): string => P.account,
  /** Tela inicial ("Meu ponto" ou visão única) */
  app: (query?: QueryParams): string => withQuery("/app", query),
  /** Aba "Equipes" da tela inicial */
  appTeams: (query?: QueryParams): string => withQuery(`/app/${APP_TAB_TEAMS}`, query),
  history: (query?: QueryParams): string => withQuery(P.history, query),
  manualPunch: (query?: QueryParams): string => withQuery(P.manualPunch, query),
  punchDetail: (punchId: string | number): string => `/history/punches/${seg(punchId)}`,
  correctPunch: (punchId: string | number): string => `/history/punches/${seg(punchId)}/correct`,
  /** Justificar o próprio dia (`date` = `yyyy-MM-dd`; feature 012, components.md §23) */
  justifyDay: (date: string): string => `${P.history}/days/${seg(date)}/justify`,
  approvals: (query?: QueryParams): string => withQuery(P.approvals, query),
  company: (): string => COMPANY,
  plan: (query?: QueryParams): string => withQuery(PLAN, query),
  planChange: (query: PlanChangeQuery): string => withQuery(P.planChange, query),
  planPay: (): string => P.planPay,
  planPayment: (paymentId: string | number): string => `${PLAN}/payments/${seg(paymentId)}`,
  planBilling: (): string => P.planBilling,
  planPaymentMethod: (): string => P.planPaymentMethod,
  members: (query?: QueryParams): string => withQuery(MEMBERS, query),
  member: (memberId: string | number, query?: QueryParams): string => withQuery(`${MEMBERS}/${seg(memberId)}`, query),
  memberPosition: (memberId: string | number): string => `${MEMBERS}/${seg(memberId)}/position`,
  teams: (): string => TEAMS,
  teamNew: (): string => P.teamNew,
  team: (teamId: string | number): string => `${TEAMS}/${seg(teamId)}`,
  teamEdit: (teamId: string | number): string => `${TEAMS}/${seg(teamId)}/edit`,
  teamMembersAdd: (teamId: string | number): string => `${TEAMS}/${seg(teamId)}/members/add`,
  teamManager: (teamId: string | number): string => `${TEAMS}/${seg(teamId)}/manager`,
  /** Pontos do colaborador; `teamId` = id ou `QUERY_VALUES.noTeam` */
  collaboratorPunches: (teamId: string | number, memberId: string | number, query?: QueryParams): string =>
    withQuery(`${COLLABORATOR_PUNCHES_PREFIX}/${seg(teamId)}/members/${seg(memberId)}`, query),
  /** Justificar um dia do colaborador (registro direto do gestor; components.md §23) */
  collaboratorJustifyDay: (teamId: string | number, memberId: string | number, date: string): string =>
    `${COLLABORATOR_PUNCHES_PREFIX}/${seg(teamId)}/members/${seg(memberId)}/days/${seg(date)}/justify`,
  positions: (query?: QueryParams): string => withQuery(POSITIONS, query),
  positionNew: (): string => P.positionNew,
  position: (positionId: string | number): string => `${POSITIONS}/${seg(positionId)}`,
  invitations: (query?: QueryParams): string => withQuery(INVITATIONS, query),
  invitationNew: (query?: QueryParams): string => withQuery(P.invitationNew, query),
  settings: (): string => P.settings,
  /**
   * Feriados do ano (feature 014, components.md §24.1). Passe `year` só quando ≠ ano corrente da
   * empresa (`?year=` fica fora do endereço do ano atual).
   */
  holidays: (year?: number | null): string => withQuery(P.holidays, { [QUERY.year]: year }),
  holidayNew: (query?: HolidayNewQuery): string => withQuery(P.holidayNew, query),
  /**
   * Renomear feriado. A API não tem `GET holidays/{id}`: a tela acha o feriado na lista do ano, por
   * isso o `year` da lista de origem vai junto (`?year=`; ausente = ano corrente).
   */
  holidayEdit: (holidayId: string | number, year?: number | null): string =>
    withQuery(`${P.holidays}/${seg(holidayId)}/edit`, { [QUERY.year]: year }),
  regions: (): string => P.regions,
  /** `returnTo=holiday` (`QUERY_VALUES.returnHoliday`): volta ao "Novo feriado" com a região criada */
  regionNew: (query?: { returnTo?: string | null }): string =>
    withQuery(P.regionNew, { [QUERY.returnTo]: query?.returnTo }),
  regionEdit: (regionId: string | number): string => `${P.regions}/${seg(regionId)}/edit`,
} as const;

/** `pathname` é `base` ou fica abaixo dele (`base/...`). */
export const isPathUnder = (pathname: string, base: string): boolean =>
  pathname === base || pathname.startsWith(`${base}/`);
