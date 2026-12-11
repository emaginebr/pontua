import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import StepDone from "../StepDone";
import { AUTH_STORAGE_KEY } from "../../../Services/authSession";
import { emptyResponse, errorResponse, mockFetch } from "../../../test/fetchMock";
import type { MockRoute } from "../../../test/fetchMock";
import { axeInAct, companyInfo, planSummary, renderRouteReady, seedSession } from "../../../test/renderWithProviders";
import { NEW_COMPANY, PLAN_STEP_USER, companyRoutes } from "../../../test/signupFixtures";
import type { CompanyInfo } from "../../../types/company";
import { attachCompany, readPlanIntent, savePlanIntent } from "../../../utils/planIntent";
import { ROUTE_PATTERNS, paths } from "../../../routes/paths";

const COMPLETE_URL = "/api/auth/onboarding/complete";

const setup = async (state: unknown, routes: MockRoute[] = [], company: CompanyInfo = NEW_COMPANY) => {
  seedSession(PLAN_STEP_USER);
  const api = mockFetch([...routes, ...companyRoutes(company)]);
  const view = await renderRouteReady(<StepDone />, {
    path: ROUTE_PATTERNS.signupDone,
    initialEntry: { pathname: paths.signupDone(), state },
    extraRoutes: [{ path: ROUTE_PATTERNS.app, element: <p>Tela de ponto</p> }],
  });
  return { api, view, user: userEvent.setup() };
};

const summary = () => screen.getByText("Empresa", { selector: "dt" }).closest("dl") as HTMLElement;

describe("StepDone — passo 6 do assistente (§17.7)", () => {
  it("Grátis: resumo com \"Não se aplica\" e o passo 5 marcado no stepper, sem violações", async () => {
    const { view } = await setup({ payment: "free", plan: "free", period: null });

    expect(screen.getByRole("heading", { level: 1, name: "Tudo pronto" })).toBeInTheDocument();
    expect(screen.getByText("Sua conta e a empresa Padaria Sol estão criadas.")).toBeInTheDocument();
    expect(within(summary()).getByText("Padaria Sol")).toBeInTheDocument();
    expect(within(summary()).getByText("Grátis")).toBeInTheDocument();
    expect(within(summary()).getByText("Não se aplica")).toBeInTheDocument();
    expect(screen.queryByText(/Até a confirmação/)).not.toBeInTheDocument();
    expect(screen.getByRole("heading", { level: 2, name: "No app, comece por aqui" })).toBeInTheDocument();
    expect(screen.getByText("Não se aplica no plano Grátis")).toBeInTheDocument();
    expect(screen.getByText("Passo 6 de 6")).toBeInTheDocument();
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("pagamento confirmado: selo \"Confirmado\" e o plano com a periodicidade", async () => {
    await setup({ payment: "confirmed", plan: "business", period: "yearly" });

    expect(within(summary()).getByText("Empresa anual")).toBeInTheDocument();
    expect(within(summary()).getByText("Confirmado")).toBeInTheDocument();
  });

  it.each([
    ["waiting", "Aguardando pagamento"],
    ["deferred", "Pendente"],
  ] as const)("pagamento %s: selo e aviso de que a empresa usa o Grátis até a confirmação", async (payment, badge) => {
    const { view } = await setup({ payment, plan: "team", period: "monthly" });

    expect(within(summary()).getByText(badge)).toBeInTheDocument();
    expect(
      screen.getByText("Até a confirmação, a empresa usa o plano Grátis. O aviso na tela inicial leva você de volta à cobrança."),
    ).toBeInTheDocument();
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("aguardando, vindo do cartão (§18.4): linha de apoio sobre a confirmação em poucos minutos", async () => {
    const { view } = await setup({ payment: "waiting", plan: "business", period: "monthly", card: true });

    expect(within(summary()).getByText("Aguardando pagamento")).toBeInTheDocument();
    expect(screen.getByText("Pagamentos com cartão costumam ser confirmados em poucos minutos.")).toBeInTheDocument();
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("confirmado vindo do cartão: sem a linha do cartão", async () => {
    await setup({ payment: "confirmed", plan: "business", period: "monthly", card: true });
    expect(screen.queryByText(/Pagamentos com cartão/)).not.toBeInTheDocument();
  });

  it("sem o estado da navegação (recarregou), usa a cobrança pendente da empresa", async () => {
    await setup(
      null,
      [],
      companyInfo({
        plan: planSummary({
          code: "free",
          name: "Grátis",
          pendingPayment: { plan: "business", billingPeriod: "monthly", status: "pending" },
        }),
      }),
    );

    expect(within(summary()).getByText("Aguardando pagamento")).toBeInTheDocument();
  });

  it("\"Começar a usar\" encerra o assistente, remove a escolha da landing e abre o app", async () => {
    savePlanIntent({ plan: "team", period: "monthly" });
    attachCompany(3);
    const { api, user } = await setup({ payment: "waiting", plan: "team", period: "monthly" }, [
      { method: "POST", url: COMPLETE_URL, response: emptyResponse() },
    ]);

    await user.click(screen.getByRole("button", { name: "Começar a usar" }));

    expect(await screen.findByText("Tela de ponto")).toBeInTheDocument();
    expect(api.requestsTo(COMPLETE_URL, "POST")).toHaveLength(1);
    expect(readPlanIntent()).toBeNull();
    expect(JSON.parse(localStorage.getItem(AUTH_STORAGE_KEY) ?? "{}")).toMatchObject({
      user: { onboarding: { pending: false, step: "done" } },
    });
  });

  it("falha ao concluir: aviso e o botão continua", async () => {
    const { user } = await setup({ payment: "free" }, [
      { method: "POST", url: COMPLETE_URL, response: errorResponse(500, "Erro") },
    ]);

    await user.click(screen.getByRole("button", { name: "Começar a usar" }));

    expect(await screen.findByRole("alert")).toHaveTextContent("Não foi possível concluir agora. Tente de novo.");
    expect(screen.getByRole("button", { name: "Começar a usar" })).toBeInTheDocument();
  });
});
