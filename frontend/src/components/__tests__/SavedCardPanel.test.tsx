import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import PlanPage from "../../pages/PlanPage";
import { paths } from "../../routes/paths";
import { errorResponse, jsonResponse, mockFetch } from "../../test/fetchMock";
import type { MockRoute } from "../../test/fetchMock";
import { paymentsCapability, savedCard } from "../../test/fixtures";
import {
  axeInAct,
  companyInfo,
  companySummary,
  memberInfo,
  planSummary,
  renderRouteReady,
  seedSession,
} from "../../test/renderWithProviders";
import type { PlanCatalogItem, PlanOverview } from "../../types/plan";

const PLANS: PlanCatalogItem[] = [
  { code: "free", name: "Grátis", order: 0, maxTeams: 0, maxMembers: 10, monthlyCents: 0, yearlyCents: 0, yearlyDiscountPercent: 0 },
  { code: "team", name: "Equipe", order: 1, maxTeams: 5, maxMembers: 30, monthlyCents: 3990, yearlyCents: 39900, yearlyDiscountPercent: 16.7 },
  { code: "business", name: "Empresa", order: 2, maxTeams: 15, maxMembers: 100, monthlyCents: 9990, yearlyCents: 95900, yearlyDiscountPercent: 20 },
];

const PLAN_URL = "/api/companies/3/plan";
const SAVED_CARD_URL = "/api/companies/3/saved-card";

const overview = (overrides: Partial<PlanOverview> = {}): PlanOverview => ({
  paymentMode: "sandbox",
  payments: paymentsCapability(),
  plans: PLANS,
  subscription: {
    plan: "team",
    billingPeriod: "monthly",
    currentPeriodStart: "2026-11-10",
    currentPeriodEnd: "2026-12-10",
    paymentMethod: "pix",
    card: null,
    renewalPaymentRequired: false,
    blocked: null,
    scheduledChange: null,
  },
  usage: { members: 12, reservedSeats: 0, teams: 3 },
  limits: { maxTeams: 5, maxMembers: 30 },
  overLimit: false,
  canManage: true,
  pendingPayment: null,
  savedCard: savedCard(),
  billingProfileComplete: true,
  ...overrides,
});

const setup = async (data: PlanOverview, routes: MockRoute[] = []) => {
  seedSession();
  const api = mockFetch([
    ...routes,
    { method: "GET", url: "/api/companies", response: jsonResponse([companySummary()]) },
    { method: "GET", url: "/api/companies/3", response: jsonResponse(companyInfo({ plan: planSummary({ code: "team", name: "Equipe" }) })) },
    { method: "GET", url: "/api/companies/3/members/me", response: jsonResponse(memberInfo()) },
    {
      method: "GET",
      url: "/api/companies/3/billing-profile",
      response: jsonResponse({
        name: "Padaria Sol Ltda",
        cpfCnpjMasked: "12.***.***/0001-**",
        personType: "company",
        email: "financeiro@padariasol.com.br",
        updatedAt: "2026-12-03",
      }),
    },
    { method: "GET", url: PLAN_URL, response: jsonResponse(data) },
  ]);
  const user = userEvent.setup();
  const view = await renderRouteReady(<PlanPage />, { path: paths.plan() });
  await screen.findByRole("heading", { level: 2, name: "Seu plano" });
  return { api, user, view };
};

describe("SavedCardPanel (008, US6, §19.12)", () => {
  it("mostra bandeira, final e data; remover pede confirmação em linha e Esc devolve o foco", async () => {
    const { user, view } = await setup(overview());

    const panel = screen.getByRole("region", { name: "Cartão salvo" });
    expect(panel).toHaveTextContent("Visa");
    expect(panel).toHaveTextContent("4242");
    expect(within(panel).getByText("Salvo em 10/12/2026")).toBeInTheDocument();
    expect(panel).toHaveTextContent("Usado nas próximas compras sem digitar o cartão de novo.");
    expect(await axeInAct(view.container)).toHaveNoViolations();

    const remove = within(panel).getByRole("button", { name: "Remover cartão Visa final 4242" });
    await user.click(remove);

    // Confirmação em linha (não modal), com foco na pergunta
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    const confirm = within(panel).getByRole("group", { name: /^Remover o cartão salvo\?/ });
    expect(confirm).toHaveTextContent("As assinaturas já ativas continuam cobrando no cartão delas.");
    await waitFor(() => expect(within(confirm).getByText("Remover o cartão salvo?").closest("p")).toHaveFocus());
    expect(await axeInAct(view.container)).toHaveNoViolations();

    await user.keyboard("{Escape}");
    expect(within(panel).queryByRole("group", { name: /^Remover o cartão salvo\?/ })).not.toBeInTheDocument();
    await waitFor(() => expect(within(panel).getByRole("button", { name: "Remover cartão Visa final 4242" })).toHaveFocus());
  });

  it("confirma a remoção: DELETE, aviso da API, recarrega o plano, estado vazio e foco no título", async () => {
    const { api, user } = await setup(overview(), []);
    api.use(
      { method: "DELETE", url: SAVED_CARD_URL, response: jsonResponse({ sucesso: true, mensagem: "Cartão removido." }) },
      { method: "GET", url: PLAN_URL, response: jsonResponse(overview({ savedCard: null })) },
    );

    const panel = screen.getByRole("region", { name: "Cartão salvo" });
    await user.click(within(panel).getByRole("button", { name: "Remover cartão Visa final 4242" }));
    const confirm = within(panel).getByRole("group", { name: /^Remover o cartão salvo\?/ });
    await user.click(within(confirm).getByRole("button", { name: "Remover cartão" }));

    expect(await screen.findByText("Cartão removido.")).toBeInTheDocument();
    expect(api.requestsTo(SAVED_CARD_URL, "DELETE")).toHaveLength(1);
    expect(
      await within(panel).findByText("Nenhum cartão salvo. Você pode salvar um cartão ao pagar com cartão de crédito."),
    ).toBeInTheDocument();
    await waitFor(() => expect(within(panel).getByRole("heading", { name: "Cartão salvo" })).toHaveFocus());
  });

  it("erro ao remover: aviso dentro da confirmação, o cartão continua", async () => {
    const { api, user } = await setup(overview(), [
      { method: "DELETE", url: SAVED_CARD_URL, response: errorResponse(503, "Pagamento temporariamente indisponível. Tente de novo mais tarde.") },
    ]);

    const panel = screen.getByRole("region", { name: "Cartão salvo" });
    await user.click(within(panel).getByRole("button", { name: "Remover cartão Visa final 4242" }));
    const confirm = within(panel).getByRole("group", { name: /^Remover o cartão salvo\?/ });
    await user.click(within(confirm).getByRole("button", { name: "Remover cartão" }));

    expect(await within(confirm).findByRole("alert")).toHaveTextContent("Pagamento temporariamente indisponível.");
    expect(api.requestsTo(SAVED_CARD_URL, "DELETE")).toHaveLength(1);
    expect(panel).toHaveTextContent("4242");
  });

  it("sem cartão salvo: estado vazio", async () => {
    await setup(overview({ savedCard: null }));
    expect(
      within(screen.getByRole("region", { name: "Cartão salvo" })).getByText(
        "Nenhum cartão salvo. Você pode salvar um cartão ao pagar com cartão de crédito.",
      ),
    ).toBeInTheDocument();
  });

  it("cartão salvo desligado no ambiente: sem o bloco", async () => {
    await setup(overview({ payments: paymentsCapability({ savedCardEnabled: false }) }));
    expect(screen.queryByRole("region", { name: "Cartão salvo" })).not.toBeInTheDocument();
  });
});
