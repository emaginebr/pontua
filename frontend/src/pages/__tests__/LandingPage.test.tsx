import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import i18n, { DEFAULT_LANGUAGE } from "../../i18n";
// Texto cru do arquivo: o objeto importado é o mesmo que o i18next recebe e ganha `landing`
// quando a landing registra o namespace (addResourceBundle muta os recursos)
import ptBRRaw from "../../i18n/pt-BR.json?raw";
import LandingPage from "../LandingPage";
import { vi } from "vitest";
import { jsonResponse, mockFetch } from "../../test/fetchMock";
import { axeInAct, renderRouteReady, seedSession } from "../../test/renderWithProviders";
import { PLANS_ANCHOR, ROUTE_PATTERNS, paths } from "../../routes/paths";

const renderLanding = () =>
  renderRouteReady(<LandingPage />, {
    path: ROUTE_PATTERNS.home,
    extraRoutes: [
      { path: ROUTE_PATTERNS.login, element: <h1>Tela de login</h1> },
      { path: ROUTE_PATTERNS.signup, element: <h1>Tela de cadastro</h1> },
    ],
  });

const plansSection = () => within(screen.getByRole("region", { name: "Comece grátis e cresça quando precisar" }));

describe("LandingPage (components.md §14)", () => {
  it("textos ficam no chunk da landing, fora do pt-BR.json principal, e já registrados ao importar", () => {
    expect(Object.keys(JSON.parse(ptBRRaw) as Record<string, unknown>)).not.toContain("landing");
    expect(i18n.hasResourceBundle(DEFAULT_LANGUAGE, "landing")).toBe(true);
    expect(i18n.t("landing:documentTitle")).toBe("Pontua — ponto eletrônico no celular");
  });

  it("renderiza sem sessão, com título da aba e sem violações", async () => {
    const view = await renderLanding();

    expect(
      screen.getByRole("heading", { level: 1, name: "Registre o ponto em dois toques, até sem internet." }),
    ).toBeInTheDocument();
    expect(document.title).toBe("Pontua — ponto eletrônico no celular");
    expect(screen.getByRole("heading", { level: 2, name: "O ponto do dia a dia, sem papel" })).toBeInTheDocument();
    expect(screen.getByRole("heading", { level: 2, name: "Comece hoje, no plano Grátis" })).toBeInTheDocument();
    // Prévia do produto é decorativa: nada dela é exposto nem focável
    expect(screen.queryByText("Registrar ponto")?.closest('[aria-hidden="true"]')).not.toBeNull();
    expect(screen.queryByRole("button", { name: /Registrar ponto/ })).not.toBeInTheDocument();
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("mostra os quatro planos no mensal, com o anual e a economia visíveis", async () => {
    await renderLanding();
    const plans = plansSection();

    expect(plans.getByRole("radio", { name: /^Mensal/ })).toHaveAttribute("aria-checked", "true");
    expect(plans.getAllByRole("article")).toHaveLength(4);
    expect(plans.getByText("R$ 39,90")).toBeInTheDocument();
    expect(plans.getByText("R$ 99,90")).toBeInTheDocument();
    expect(plans.getByText("R$ 249,90")).toBeInTheDocument();
    expect(plans.getByText("ou R$ 399,00 no anual")).toBeInTheDocument();
    expect(plans.getByText("economize 16,7%")).toBeInTheDocument();
    expect(plans.getByText("Sem vencimento")).toBeInTheDocument();
    // Preço por extenso para leitores de tela
    expect(plans.getByText("R$ 39,90 por mês, ou R$ 399,00 no anual, economia de 16,7%")).toBeInTheDocument();
    expect(plans.getByText("Até 10 colaboradores")).toBeInTheDocument();
    expect(plans.getByText("Até 3 cargos")).toBeInTheDocument();
    expect(plans.getByText("Equipes ilimitadas")).toBeInTheDocument();
    // Público: sem "Plano atual" e sem ações do app
    expect(plans.queryByText("Plano atual")).not.toBeInTheDocument();
    expect(plans.queryByRole("button", { name: /upgrade/i })).not.toBeInTheDocument();
  });

  it("a alternância mensal/anual muda os preços e anuncia uma vez", async () => {
    await renderLanding();
    const user = userEvent.setup();
    const plans = plansSection();
    const live = screen.getByText((_, element) => element?.getAttribute("aria-live") === "polite" && element.tagName === "P");

    expect(live).toHaveTextContent("");
    expect(plans.queryByText("R$ 399,00")).not.toBeInTheDocument();

    await user.click(plans.getByRole("radio", { name: /^Anual/ }));

    expect(plans.getByRole("radio", { name: /^Anual/ })).toHaveAttribute("aria-checked", "true");
    expect(plans.getByText("R$ 399,00")).toBeInTheDocument();
    expect(plans.getByText("R$ 959,00")).toBeInTheDocument();
    expect(plans.getByText("R$ 2.249,00")).toBeInTheDocument();
    expect(plans.getByText("equivale a R$ 33,25/mês")).toBeInTheDocument();
    expect(plans.getByText("equivale a R$ 79,92/mês")).toBeInTheDocument();
    expect(plans.getByText("equivale a R$ 187,42/mês")).toBeInTheDocument();
    expect(plans.queryByText("R$ 39,90")).not.toBeInTheDocument();
    // Grátis não muda
    expect(plans.getByText("R$ 0")).toBeInTheDocument();
    expect(live).toHaveTextContent("Mostrando preços anuais.");

    // Setas movem e selecionam (roving tabindex)
    await user.keyboard("{ArrowLeft}");
    expect(plans.getByRole("radio", { name: /^Mensal/ })).toHaveAttribute("aria-checked", "true");
    expect(plans.getByText("R$ 39,90")).toBeInTheDocument();
    expect(live).toHaveTextContent("Mostrando preços mensais.");
  });

  it("leva para /login e /signup", async () => {
    await renderLanding();
    const user = userEvent.setup();

    screen.getAllByRole("link", { name: "Entrar" }).forEach((link) => expect(link).toHaveAttribute("href", paths.login()));
    screen.getAllByRole("link", { name: "Já tenho conta" }).forEach((link) => expect(link).toHaveAttribute("href", paths.login()));
    screen.getAllByRole("link", { name: "Criar conta grátis" }).forEach((link) => expect(link).toHaveAttribute("href", paths.signup()));
    expect(screen.getAllByRole("link", { name: "Criar conta" }).length).toBeGreaterThan(0);
    // CTAs dos cartões: texto visível primeiro no nome acessível (WCAG 2.5.3); pagos dizem
    // "Contratar" e levam a escolha na query (006, R-01, §16.1), o Grátis não
    const expectCardLinks = (label: "mensal" | "anual", period: "monthly" | "yearly") => {
      expect(screen.getByRole("link", { name: "Criar conta grátis — plano Grátis" })).toHaveAttribute("href", paths.signup());
      for (const [name, code] of [
        ["Equipe", "team"],
        ["Empresa", "business"],
        ["Ilimitado", "unlimited"],
      ] as const) {
        const link = screen.getByRole("link", { name: `Contratar o plano ${name}, ${label}` });
        expect(link).toHaveTextContent("Contratar");
        expect(link).toHaveAttribute("href", `/signup?plan=${code}&period=${period}`);
      }
    };
    expectCardLinks("mensal", "monthly");
    await user.click(plansSection().getByRole("radio", { name: /^Anual/ }));
    expectCardLinks("anual", "yearly");
    expect(
      plansSection().getByText(
        "Toda empresa começa no plano Grátis. Ao escolher um plano pago, você cria a conta e a empresa e paga em seguida; o plano vale assim que o pagamento for confirmado.",
      ),
    ).toBeInTheDocument();

    await user.click(screen.getByRole("link", { name: "Contratar o plano Empresa, anual" }));
    expect(await screen.findByRole("heading", { name: "Tela de cadastro" })).toBeInTheDocument();
    expect(screen.getByTestId("location").textContent).toBe("/signup?plan=business&period=yearly");
  });

  it("o CTA do cabeçalho leva para /signup sem plano", async () => {
    await renderLanding();
    const user = userEvent.setup();

    await user.click(within(screen.getByRole("navigation", { name: "Principal" })).getByRole("link", { name: "Criar conta" }));
    expect(await screen.findByRole("heading", { name: "Tela de cadastro" })).toBeInTheDocument();
    expect(screen.getByTestId("location").textContent).toBe(paths.signup());
  });

  it("\"Trocar plano\" do cadastro volta na periodicidade escolhida e com o foco nos planos (006)", async () => {
    await renderRouteReady(<LandingPage />, { path: ROUTE_PATTERNS.home, initialEntry: paths.home({ period: "yearly" }, PLANS_ANCHOR) });

    expect(plansSection().getByRole("radio", { name: /^Anual/ })).toHaveAttribute("aria-checked", "true");
    expect(screen.getByRole("link", { name: "Contratar o plano Equipe, anual" })).toBeInTheDocument();
    expect(screen.getByRole("region", { name: "Comece grátis e cresça quando precisar" })).toHaveFocus();
  });

  it("com sessão: \"Abrir o app\" no lugar de \"Entrar\"/\"Já tenho conta\" e logomarca vai a /app (feature 010, §21.2)", async () => {
    seedSession();
    mockFetch([{ url: "/api/companies", response: jsonResponse([]) }]);
    const view = await renderLanding();
    const nav = within(screen.getByRole("navigation", { name: "Principal" }));

    // Cabeçalho: um só botão "Abrir o app" (sai "Entrar" e "Criar conta"); "Planos" continua
    expect(nav.getByRole("link", { name: "Abrir o app" })).toHaveAttribute("href", paths.app());
    expect(nav.queryByRole("link", { name: "Entrar" })).not.toBeInTheDocument();
    expect(nav.queryByRole("link", { name: "Criar conta" })).not.toBeInTheDocument();
    expect(nav.getByRole("link", { name: "Planos" })).toBeInTheDocument();
    // Hero, chamada final e rodapé usam a mesma regra
    const openApp = screen.getAllByRole("link", { name: "Abrir o app" });
    expect(openApp).toHaveLength(4);
    openApp.forEach((link) => expect(link).toHaveAttribute("href", paths.app()));
    expect(screen.queryByRole("link", { name: "Entrar" })).not.toBeInTheDocument();
    expect(screen.queryByRole("link", { name: "Já tenho conta" })).not.toBeInTheDocument();
    // Criar conta continua no hero/planos (quem tem conta pode querer outra empresa)
    expect(screen.getAllByRole("link", { name: "Criar conta grátis" }).length).toBeGreaterThan(0);
    expect(screen.getByRole("link", { name: "Pontua — início do app" })).toHaveAttribute("href", paths.app());
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("sem sessão a logomarca do cabeçalho é a página inicial (rola ao topo, sem navegar)", async () => {
    await renderLanding();
    const user = userEvent.setup();
    const scrollTo = vi.spyOn(window, "scrollTo").mockImplementation(() => undefined);

    const logo = screen.getByRole("link", { name: "Pontua — página inicial" });
    expect(logo).toHaveAttribute("href", paths.home());
    expect(logo).toHaveAttribute("aria-current", "page");
    await user.click(logo);

    expect(scrollTo).toHaveBeenCalled();
    expect(screen.getByTestId("location").textContent).toBe("/");
    scrollTo.mockRestore();
  });

  it("o link Planos leva o foco para a seção de planos", async () => {
    await renderLanding();
    const user = userEvent.setup();

    await user.click(within(screen.getByRole("navigation", { name: "Principal" })).getByRole("link", { name: "Planos" }));

    expect(screen.getByRole("region", { name: "Comece grátis e cresça quando precisar" })).toHaveFocus();
  });
});
