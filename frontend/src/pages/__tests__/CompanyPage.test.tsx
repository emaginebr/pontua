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
import type { CompanyPlanSummary } from "../../types/plan";

const setup = async (plan: CompanyPlanSummary) => {
  seedSession();
  mockFetch([
    { method: "GET", url: "/api/companies", response: jsonResponse([companySummary()]) },
    { method: "GET", url: "/api/companies/3", response: jsonResponse(companyInfo({ plan })) },
    { method: "GET", url: "/api/companies/3/members/me", response: jsonResponse(memberInfo()) },
  ]);
  const view = await renderRouteReady(<CompanyPage />, { path: "/empresa", initialEntry: "/empresa" });
  const planLink = await screen.findByRole("link", { name: /^Plano/ });
  return { view, planLink };
};

const TEAM = { code: "team", name: "Equipe", limits: { maxTeams: 5, maxMembers: 30 } } as const;

describe("CompanyPage — item Plano", () => {
  it("plano pago mostra a periodicidade (\"Equipe · anual\"), sem violações", async () => {
    const { view, planLink } = await setup(planSummary({ ...TEAM, billingPeriod: "yearly" }));

    expect(planLink).toHaveAttribute("href", "/empresa/plano");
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
