import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import NewCompanyPage from "../NewCompanyPage";
import { jsonResponse, mockFetch } from "../../test/fetchMock";
import {
  axeInAct,
  companyInfo,
  companySummary,
  memberInfo,
  renderRouteReady,
  seedSession,
} from "../../test/renderWithProviders";
import { readPlanIntent, savePlanIntent } from "../../utils/planIntent";
import { ROUTE_PATTERNS, paths } from "../../routes/paths";

const CREATED = companyInfo({ companyId: 9, name: "Padaria Sol" });

const setup = async () => {
  seedSession();
  const api = mockFetch([{ method: "GET", url: "/api/companies", response: jsonResponse([]) }]);
  const view = await renderRouteReady(<NewCompanyPage />, {
    path: ROUTE_PATTERNS.companyNew,
    extraRoutes: [
      { path: ROUTE_PATTERNS.app, element: <p>Tela de ponto</p> },
      { path: ROUTE_PATTERNS.welcome, element: <p>Bem-vindo</p> },
      { path: ROUTE_PATTERNS.planChange, element: <p>Página do plano</p> },
    ],
  });
  api.use(
    { method: "POST", url: "/api/companies", response: jsonResponse(CREATED, { status: 201 }) },
    { method: "GET", url: "/api/companies", response: jsonResponse([companySummary({ companyId: 9 })]) },
    { method: "GET", url: "/api/companies/9", response: jsonResponse(CREATED) },
    { method: "GET", url: "/api/companies/9/members/me", response: jsonResponse(memberInfo()) },
  );
  return { api, view, user: userEvent.setup() };
};

describe("NewCompanyPage", () => {
  it("sem plano escolhido: cria a empresa e abre o app (comportamento atual)", async () => {
    const { user } = await setup();

    expect(screen.getByRole("link", { name: "Voltar" })).toHaveAttribute("href", paths.welcome());
    await user.type(screen.getByLabelText("Nome da empresa"), "Padaria Sol");
    await user.click(screen.getByRole("button", { name: "Criar empresa" }));

    expect(await screen.findByText("Tela de ponto")).toBeInTheDocument();
    expect(await screen.findByText("Padaria Sol criada. Você é o responsável.")).toBeInTheDocument();
  });

  describe("com plano escolhido na landing (feature 006, §16.3)", () => {
    it("mostra o plano, sem \"Voltar\", e o botão \"Criar empresa e continuar\", sem violações", async () => {
      savePlanIntent({ plan: "business", period: "yearly" });
      const { view } = await setup();

      const card = await screen.findByRole("region", { name: "Plano escolhido" });
      expect(within(card).getByText("Empresa")).toBeInTheDocument();
      expect(
        within(card).getByText("Depois de criar a empresa, você escolhe como pagar. Até a confirmação, ela usa o plano Grátis."),
      ).toBeInTheDocument();
      // Sem "Trocar plano" (a landing não existe para quem está logado)
      expect(within(card).queryByRole("link")).not.toBeInTheDocument();
      expect(screen.queryByRole("link", { name: "Voltar" })).not.toBeInTheDocument();
      expect(screen.getByRole("button", { name: "Criar empresa e continuar" })).toBeInTheDocument();
      expect(await axeInAct(view.container)).toHaveNoViolations();
    });

    it("depois de criar, vincula a empresa à intenção e segue para o pagamento", async () => {
      savePlanIntent({ plan: "team", period: "monthly" });
      const { api, user } = await setup();

      await user.type(screen.getByLabelText("Nome da empresa"), "Padaria Sol");
      await user.click(screen.getByRole("button", { name: "Criar empresa e continuar" }));

      expect(await screen.findByText("Página do plano")).toBeInTheDocument();
      expect(screen.getByTestId("location")).toHaveTextContent("/company/plan/change?plan=team&period=monthly&origin=signup");
      expect(readPlanIntent()).toMatchObject({ plan: "team", period: "monthly", companyId: 9 });
      expect(api.requestsTo("/api/companies", "POST")).toHaveLength(1);
    });

    it("\"Seguir no Grátis\" remove a escolha, anuncia e volta ao formulário de sempre", async () => {
      savePlanIntent({ plan: "team", period: "monthly" });
      const { user } = await setup();

      await user.click(within(await screen.findByRole("region", { name: "Plano escolhido" })).getByRole("button", { name: "Seguir no Grátis" }));

      expect(readPlanIntent()).toBeNull();
      expect(screen.queryByRole("region", { name: "Plano escolhido" })).not.toBeInTheDocument();
      expect(screen.getByRole("button", { name: "Criar empresa" })).toBeInTheDocument();
      expect(screen.getByRole("link", { name: "Voltar" })).toBeInTheDocument();
      expect(
        screen.getByText("Plano Grátis selecionado. Você pode contratar outro plano depois, em Empresa › Plano."),
      ).toBeInTheDocument();
      await waitFor(() => expect(screen.getByRole("heading", { level: 1, name: "Criar empresa" })).toHaveFocus());
    });
  });
});
