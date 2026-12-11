import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import StepPlan from "../StepPlan";
import { jsonResponse, mockFetch } from "../../../test/fetchMock";
import { axeInAct, renderRouteReady, seedSession } from "../../../test/renderWithProviders";
import { PLAN_STEP_USER, StateProbe, companyRoutes, newCompanyOverview } from "../../../test/signupFixtures";
import { attachCompany, savePlanIntent } from "../../../utils/planIntent";
import { ROUTE_PATTERNS, paths } from "../../../routes/paths";

const setup = async (initialEntry: string = paths.signupPlan()) => {
  seedSession(PLAN_STEP_USER);
  const api = mockFetch([
    ...companyRoutes(),
    { method: "GET", url: "/api/companies/3/plan", response: jsonResponse(newCompanyOverview()) },
  ]);
  const view = await renderRouteReady(<StepPlan />, {
    path: ROUTE_PATTERNS.signupPlan,
    initialEntry,
    extraRoutes: [
      { path: ROUTE_PATTERNS.signupPayment, element: <p>Passo 5</p> },
      { path: ROUTE_PATTERNS.signupDone, element: <StateProbe label="Passo 6" /> },
    ],
  });
  await screen.findByRole("radio", { name: /^Grátis/ });
  return { api, view, user: userEvent.setup() };
};

const stepItem = (index: number) =>
  within(screen.getByRole("navigation", { name: "Etapas do cadastro" })).getAllByRole("listitem")[index];

describe("StepPlan — passo 4 do assistente (§17.5)", () => {
  it("sem escolha na landing, o Grátis vem marcado e o pagamento \"Não se aplica\", sem violações", async () => {
    const { view } = await setup();

    expect(screen.getByRole("heading", { level: 1, name: "Escolha o plano" })).toBeInTheDocument();
    const group = screen.getByRole("group", { name: "Plano da empresa" });
    expect(within(group).getAllByRole("radio")).toHaveLength(4);
    expect(within(group).getByRole("radio", { name: /^Grátis/ })).toBeChecked();
    expect(within(group).getByText("R$ 0 · sem cobrança")).toBeInTheDocument();
    expect(within(group).getByText("Até 10 colaboradores · Sem equipes · Até 3 cargos")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Continuar no Grátis" })).toBeInTheDocument();
    expect(screen.getByText("No Grátis não há pagamento: você vai direto para a conclusão.")).toBeInTheDocument();
    expect(stepItem(4)).toHaveTextContent(/Não se aplica no plano Grátis/);
    expect(stepItem(3)).toHaveAttribute("aria-current", "step");
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("Grátis pula o pagamento e vai direto à conclusão", async () => {
    const { api, user } = await setup();

    await user.click(screen.getByRole("button", { name: "Continuar no Grátis" }));

    expect(await screen.findByText('Passo 6 {"payment":"free","plan":"free","period":null}')).toBeInTheDocument();
    expect(api.requestsTo("/api/companies/3/plan/change")).toHaveLength(0);
  });

  it("pré-seleciona a escolha da landing (Empresa anual) e segue para o pagamento", async () => {
    savePlanIntent({ plan: "business", period: "yearly" });
    attachCompany(3);
    const { user, view } = await setup();

    const business = screen.getByRole("radio", { name: /^Empresa/ });
    expect(business).toBeChecked();
    expect(screen.getByRole("radio", { name: /^Anual/ })).toHaveAttribute("aria-checked", "true");
    const card = business.closest("label");
    expect(card).not.toBeNull();
    expect(within(card as HTMLElement).getByText("R$ 959,00/ano")).toBeInTheDocument();
    expect(within(card as HTMLElement).getByText("equivale a R$ 79,92/mês")).toBeInTheDocument();
    expect(within(card as HTMLElement).getByText("Selecionado")).toBeInTheDocument();
    expect(stepItem(4)).not.toHaveTextContent(/Não se aplica/);
    expect(await axeInAct(view.container)).toHaveNoViolations();

    await user.click(screen.getByRole("button", { name: "Continuar para pagamento" }));

    expect(await screen.findByText("Passo 5")).toBeInTheDocument();
    expect(screen.getByTestId("location")).toHaveTextContent("/signup/payment?plan=business&period=yearly");
  });

  it("trocar para o Grátis muda o passo 5 e o botão na hora", async () => {
    savePlanIntent({ plan: "team", period: "monthly" });
    const { user } = await setup();

    expect(screen.getByRole("button", { name: "Continuar para pagamento" })).toBeInTheDocument();
    await user.click(screen.getByRole("radio", { name: /^Grátis/ }));

    expect(screen.getByRole("button", { name: "Continuar no Grátis" })).toBeInTheDocument();
    expect(stepItem(4)).toHaveTextContent(/Não se aplica no plano Grátis/);
  });

  it("volta do pagamento (\"Trocar plano\") com a escolha anterior marcada", async () => {
    await setup("/signup/plan?plan=team&period=monthly");

    expect(screen.getByRole("radio", { name: /^Equipe/ })).toBeChecked();
    expect(screen.getByRole("radio", { name: /^Mensal/ })).toHaveAttribute("aria-checked", "true");
    expect(screen.getByText("R$ 39,90/mês")).toBeInTheDocument();
  });
});
