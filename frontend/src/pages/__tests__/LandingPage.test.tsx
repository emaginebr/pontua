import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import i18n, { DEFAULT_LANGUAGE } from "../../i18n";
// Texto cru do arquivo: o objeto importado é o mesmo que o i18next recebe e ganha `landing`
// quando a landing registra o namespace (addResourceBundle muta os recursos)
import ptBRRaw from "../../i18n/pt-BR.json?raw";
import LandingPage from "../LandingPage";
import { axeInAct, renderRouteReady } from "../../test/renderWithProviders";

const renderLanding = () =>
  renderRouteReady(<LandingPage />, {
    path: "/",
    extraRoutes: [
      { path: "/entrar", element: <h1>Tela de login</h1> },
      { path: "/cadastro", element: <h1>Tela de cadastro</h1> },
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

  it("leva para /entrar e /cadastro", async () => {
    await renderLanding();
    const user = userEvent.setup();

    screen.getAllByRole("link", { name: "Entrar" }).forEach((link) => expect(link).toHaveAttribute("href", "/entrar"));
    screen.getAllByRole("link", { name: "Já tenho conta" }).forEach((link) => expect(link).toHaveAttribute("href", "/entrar"));
    screen.getAllByRole("link", { name: "Criar conta grátis" }).forEach((link) => expect(link).toHaveAttribute("href", "/cadastro"));
    expect(screen.getAllByRole("link", { name: "Criar conta" }).length).toBeGreaterThan(0);
    // CTAs dos cartões: texto visível primeiro no nome acessível (WCAG 2.5.3)
    for (const name of [
      "Criar conta grátis — plano Grátis",
      "Criar conta — plano Equipe",
      "Criar conta — plano Empresa",
      "Criar conta — plano Ilimitado",
    ]) {
      expect(screen.getByRole("link", { name })).toHaveAttribute("href", "/cadastro");
    }

    await user.click(within(screen.getByRole("navigation", { name: "Principal" })).getByRole("link", { name: "Criar conta" }));
    expect(await screen.findByRole("heading", { name: "Tela de cadastro" })).toBeInTheDocument();
    expect(screen.getByTestId("location")).toHaveTextContent("/cadastro");
  });

  it("o link Planos leva o foco para a seção de planos", async () => {
    await renderLanding();
    const user = userEvent.setup();

    await user.click(within(screen.getByRole("navigation", { name: "Principal" })).getByRole("link", { name: "Planos" }));

    expect(screen.getByRole("region", { name: "Comece grátis e cresça quando precisar" })).toHaveFocus();
  });
});
