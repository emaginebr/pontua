import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import ContractPlanPage from "../ContractPlanPage";
import { errorResponse, jsonResponse, mockFetch } from "../../test/fetchMock";
import type { MockRoute } from "../../test/fetchMock";
import {
  axeInAct,
  companyInfo,
  companySummary,
  memberInfo,
  myAccessInfo,
  renderRoute,
  seedSession,
} from "../../test/renderWithProviders";
import type { CompanySummary } from "../../types/company";
import { attachCompany, readPlanIntent, savePlanIntent } from "../../utils/planIntent";
import { ROUTE_PATTERNS, paths } from "../../routes/paths";

/** Rotas de uma empresa da lista (dados + membro). */
const companyRoutes = (summary: CompanySummary): MockRoute[] => [
  {
    method: "GET",
    url: `/api/companies/${summary.companyId}`,
    response: jsonResponse(
      companyInfo({
        companyId: summary.companyId,
        name: summary.name,
        myAccess: myAccessInfo({ memberId: summary.memberId, isOwner: summary.isOwner }),
      }),
    ),
  },
  {
    method: "GET",
    url: `/api/companies/${summary.companyId}/members/me`,
    response: jsonResponse(memberInfo({ memberId: summary.memberId, isOwner: summary.isOwner })),
  },
];

const setup = (companies: CompanySummary[]) => {
  seedSession();
  const api = mockFetch([
    { method: "GET", url: "/api/companies", response: jsonResponse(companies) },
    ...companies.flatMap(companyRoutes),
  ]);
  const view = renderRoute(<ContractPlanPage />, {
    path: ROUTE_PATTERNS.subscribe,
    extraRoutes: [
      { path: ROUTE_PATTERNS.app, element: <p>Tela de ponto</p> },
      { path: ROUTE_PATTERNS.companyNew, element: <p>Criar empresa</p> },
      { path: ROUTE_PATTERNS.planChange, element: <p>Página do plano</p> },
    ],
  });
  return { api, view, user: userEvent.setup() };
};

describe("ContractPlanPage (/subscribe, feature 006 R-03)", () => {
  it("sem plano escolhido, volta para /app", async () => {
    setup([companySummary()]);
    expect(await screen.findByText("Tela de ponto")).toBeInTheDocument();
  });

  it("sem empresa como responsável (só colaborador), vai criar a própria empresa com o plano", async () => {
    savePlanIntent({ plan: "team", period: "monthly" });
    setup([companySummary({ isOwner: false })]);

    expect(await screen.findByText("Criar empresa")).toBeInTheDocument();
    expect(readPlanIntent()?.plan).toBe("team");
  });

  it("sem nenhuma empresa, vai criar a empresa", async () => {
    savePlanIntent({ plan: "team", period: "monthly" });
    setup([]);
    expect(await screen.findByText("Criar empresa")).toBeInTheDocument();
  });

  it("uma empresa: seleciona, vincula a intenção e abre a contratação do plano", async () => {
    savePlanIntent({ plan: "business", period: "yearly" });
    setup([companySummary()]);

    expect(await screen.findByText("Página do plano")).toBeInTheDocument();
    expect(screen.getByTestId("location")).toHaveTextContent(
      "/company/plan/change?plan=business&period=yearly&origin=signup",
    );
    expect(readPlanIntent()).toMatchObject({ plan: "business", period: "yearly", companyId: 3 });
  });

  it("várias empresas: lista só as de responsável, em ordem alfabética; a escolhida segue para a contratação", async () => {
    savePlanIntent({ plan: "team", period: "monthly" });
    const { api, user, view } = setup([
      companySummary({ companyId: 3, name: "Padaria Sol", memberId: 12 }),
      companySummary({ companyId: 8, name: "Mercado Bom", memberId: 30, isOwner: false }),
      companySummary({ companyId: 5, name: "Café Lua", memberId: 20 }),
    ]);

    const heading = await screen.findByRole("heading", { level: 1, name: "Para qual empresa?" });
    expect(screen.getByText("Escolha a empresa que vai contratar o plano Equipe mensal.")).toBeInTheDocument();
    expect(within(screen.getByRole("region", { name: "Plano escolhido" })).getByText("Você escolhe como pagar no próximo passo.")).toBeInTheDocument();
    // Sem ações no resumo da lista
    expect(screen.queryByRole("button", { name: "Trocar plano" })).not.toBeInTheDocument();
    const list = screen.getByRole("list", { name: "Empresas de que você é responsável" });
    const options = within(list).getAllByRole("button");
    expect(options.map((option) => option.textContent)).toEqual(["Café Lua", "Padaria Sol"]);
    expect(within(list).queryByText("Mercado Bom")).not.toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Criar outra empresa com este plano" })).toHaveAttribute("href", paths.companyNew());
    await waitFor(() => expect(heading).toHaveFocus());
    expect(await axeInAct(view.container)).toHaveNoViolations();

    // Teclado: Tab até a empresa e Enter
    options[0]?.focus();
    await user.keyboard("{Enter}");

    expect(await screen.findByText("Página do plano")).toBeInTheDocument();
    expect(screen.getByTestId("location")).toHaveTextContent("/company/plan/change?plan=team&period=monthly&origin=signup");
    expect(readPlanIntent()?.companyId).toBe(5);
    await waitFor(() => expect(api.requestsTo("/api/companies/5", "GET").length).toBeGreaterThan(0));
  });

  it("várias empresas: intenção já vinculada a uma delas segue direto para ela", async () => {
    savePlanIntent({ plan: "team", period: "monthly" });
    attachCompany(5);
    setup([
      companySummary({ companyId: 3, name: "Padaria Sol", memberId: 12 }),
      companySummary({ companyId: 5, name: "Café Lua", memberId: 20 }),
    ]);

    expect(await screen.findByText("Página do plano")).toBeInTheDocument();
  });

  it("\"Seguir no Grátis\" remove a escolha e vai para o app com aviso", async () => {
    savePlanIntent({ plan: "team", period: "monthly" });
    const { user } = setup([
      companySummary({ companyId: 3, name: "Padaria Sol", memberId: 12 }),
      companySummary({ companyId: 5, name: "Café Lua", memberId: 20 }),
    ]);

    await user.click(await screen.findByRole("button", { name: "Seguir no Grátis" }));

    expect(await screen.findByText("Tela de ponto")).toBeInTheDocument();
    expect(readPlanIntent()).toBeNull();
    expect(
      await screen.findByText("Plano Grátis mantido. Você pode contratar quando quiser em Empresa › Plano."),
    ).toBeInTheDocument();
  });

  // Por último: o toast do sonner fica no store global entre testes e duplicaria o texto acima
  it("falha ao selecionar a empresa: mensagem própria, \"Tentar de novo\" e \"Seguir no Grátis\"", async () => {
    savePlanIntent({ plan: "team", period: "monthly" });
    seedSession();
    mockFetch([
      {
        method: "GET",
        url: "/api/companies",
        response: jsonResponse([
          companySummary({ companyId: 3, name: "Padaria Sol", memberId: 12 }),
          companySummary({ companyId: 5, name: "Café Lua", memberId: 20 }),
        ]),
      },
      ...companyRoutes(companySummary({ companyId: 3, name: "Padaria Sol", memberId: 12 })),
      { method: "GET", url: "/api/companies/5", response: errorResponse(500, "Erro inesperado.") },
    ]);
    renderRoute(<ContractPlanPage />, {
      path: ROUTE_PATTERNS.subscribe,
      extraRoutes: [{ path: ROUTE_PATTERNS.app, element: <p>Tela de ponto</p> }],
    });
    const user = userEvent.setup();

    await user.click(await screen.findByRole("button", { name: "Café Lua" }));

    const alert = await screen.findByRole("alert");
    expect(within(alert).getByRole("heading", { name: "Não foi possível abrir a contratação nesta empresa." })).toBeInTheDocument();
    expect(within(alert).getByRole("button", { name: "Tentar de novo" })).toBeInTheDocument();

    await user.click(screen.getByRole("button", { name: "Seguir no Grátis" }));
    expect(await screen.findByText("Tela de ponto")).toBeInTheDocument();
    expect(readPlanIntent()).toBeNull();
  });
});
