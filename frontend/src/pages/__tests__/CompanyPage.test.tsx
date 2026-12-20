import { screen } from "@testing-library/react";
import CompanyPage from "../CompanyPage";
import { jsonResponse, mockFetch } from "../../test/fetchMock";
import {
  axeInAct,
  companyInfo,
  companySummary,
  memberInfo,
  planSummary,
  renderRouteReady,
  seedSession,
} from "../../test/renderWithProviders";
import { paymentInfo, paymentsCapability } from "../../test/fixtures";
import type { CompanyPlanSummary, PlanOverview, SubscriptionInfo } from "../../types/plan";
import { ROUTE_PATTERNS, paths } from "../../routes/paths";

const TEAM_YEARLY: SubscriptionInfo = {
  plan: "team",
  billingPeriod: "yearly",
  currentPeriodStart: "2026-12-02",
  currentPeriodEnd: "2027-12-02",
  paymentMethod: "pix",
  card: null,
  renewalPaymentRequired: false,
  blocked: null,
  scheduledChange: null,
};

/** `GET plan` do responsável de plano pago (005: a página consulta a renovação a vencer). */
const planOverview = (overrides: Partial<PlanOverview> = {}): PlanOverview => ({
  paymentMode: "sandbox",
  payments: paymentsCapability(),
  plans: [],
  subscription: TEAM_YEARLY,
  usage: { members: 2, reservedSeats: 0, teams: 0 },
  limits: { maxTeams: 5, maxMembers: 30 },
  overLimit: false,
  canManage: true,
  pendingPayment: null,
  savedCard: null,
  billingProfileComplete: true,
  ...overrides,
});

const setup = async (plan: CompanyPlanSummary, overview: PlanOverview = planOverview()) => {
  seedSession();
  mockFetch([
    { method: "GET", url: "/api/companies/3/plan", response: jsonResponse(overview) },
    { method: "GET", url: "/api/companies", response: jsonResponse([companySummary()]) },
    { method: "GET", url: "/api/companies/3", response: jsonResponse(companyInfo({ plan })) },
    { method: "GET", url: "/api/companies/3/members/me", response: jsonResponse(memberInfo()) },
  ]);
  const view = await renderRouteReady(<CompanyPage />, { path: ROUTE_PATTERNS.company, initialEntry: paths.company() });
  const planLink = await screen.findByRole("link", { name: /^Plano/ });
  return { view, planLink };
};

const TEAM = { code: "team", name: "Equipe", limits: { maxTeams: 5, maxMembers: 30 } } as const;

describe("CompanyPage — item Plano", () => {
  it("plano pago mostra a periodicidade (\"Equipe · anual\"), sem violações", async () => {
    const { view, planLink } = await setup(planSummary({ ...TEAM, billingPeriod: "yearly" }));

    expect(planLink).toHaveAttribute("href", paths.plan());
    expect(planLink).toHaveTextContent("Equipe · anual");
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("Grátis (periodicidade nula) mostra só o nome", async () => {
    const { planLink } = await setup(
      planSummary({ code: "free", name: "Grátis", limits: { maxTeams: 0, maxMembers: 10 }, billingPeriod: null }),
    );

    expect(planLink).toHaveTextContent(/Grátis$/);
  });

  it("cache antigo sem `billingPeriod` é tratado como sem periodicidade", async () => {
    const { planLink } = await setup(planSummary({ ...TEAM }));

    expect(planLink).toHaveTextContent(/Equipe$/);
    expect(planLink).not.toHaveTextContent("·");
  });

  it("com troca agendada mantém o texto do agendamento", async () => {
    const { planLink } = await setup(
      planSummary({
        ...TEAM,
        billingPeriod: "yearly",
        scheduledChange: { plan: "free", billingPeriod: null, effectiveAt: "2027-12-02" },
      }),
    );

    expect(planLink).toHaveTextContent("Equipe · muda para Grátis em 02/12/2027");
    expect(planLink).not.toHaveTextContent("anual");
  });
});

describe("CompanyPage — empresa bloqueada (005, REVIEW T044 A-10)", () => {
  it("item Plano diz \"pagamento vencido\"", async () => {
    const { planLink } = await setup(planSummary({ ...TEAM, billingPeriod: "monthly", blocked: true }));

    expect(planLink).toHaveTextContent("Equipe · mensal · pagamento vencido");
  });
});

describe("CompanyPage — renovação a vencer (005, US2)", () => {
  it("responsável vê o aviso discreto com \"Pagar\" levando ao plano, sem violações", async () => {
    const renewal = paymentInfo({ kind: "renewal", plan: "team", amountCents: 3990, dueDate: "2026-12-10" });
    const { view } = await setup(planSummary({ ...TEAM, billingPeriod: "monthly" }), planOverview({ pendingPayment: renewal }));

    expect(await screen.findByText("Sua renovação de R$ 39,90 vence em 10/12.")).toBeInTheDocument();
    expect(screen.getByRole("link", { name: /^Pagar a renovação de R\$\s39,90$/ })).toHaveAttribute("href", paths.planPay());
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("cartão: avisa a cobrança automática, sem botão", async () => {
    const renewal = paymentInfo({ kind: "renewal", plan: "team", amountCents: 3990, dueDate: "2026-12-10", method: "creditCard" });
    await setup(planSummary({ ...TEAM, billingPeriod: "monthly" }), planOverview({ pendingPayment: renewal }));

    expect(await screen.findByText("Sua renovação de R$ 39,90 será cobrada no cartão em 10/12.")).toBeInTheDocument();
    expect(screen.queryByRole("link", { name: /^Pagar a renovação/ })).not.toBeInTheDocument();
  });
});

describe("CompanyPage — atalhos de feriados (014)", () => {
  it("responsável vê Feriados e Regiões logo depois de Equipes", async () => {
    await setup(planSummary({ ...TEAM, billingPeriod: "monthly" }));

    const holidays = screen.getByRole("link", { name: /^Feriados/ });
    const regions = screen.getByRole("link", { name: /^Regiões/ });
    expect(holidays).toHaveAttribute("href", paths.holidays());
    expect(holidays).toHaveTextContent("Nacionais, regionais e por equipe");
    expect(regions).toHaveAttribute("href", paths.regions());
    const names = screen.getAllByRole("link").map((link) => link.textContent ?? "");
    const teamsIndex = names.findIndex((name) => name.startsWith("Equipes"));
    expect(names[teamsIndex + 1]).toMatch(/^Feriados/);
    expect(names[teamsIndex + 2]).toMatch(/^Regiões/);
  });
});
