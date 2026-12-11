import { act, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { axe } from "vitest-axe";
import WelcomePage from "../WelcomePage";
import { jsonResponse, mockFetch } from "../../test/fetchMock";
import { renderRoute, seedSession } from "../../test/renderWithProviders";
import { attachCompany, markDeferred, savePlanIntent } from "../../utils/planIntent";
import { ROUTE_PATTERNS, paths } from "../../routes/paths";

const TOKEN = "q3Xy_8-abcdefghijklmnopqrstuvwxyz0123456789";

const renderWelcome = (initialEntry = paths.welcome()) => {
  seedSession({ name: "Mariana Costa" });
  mockFetch([{ method: "GET", url: "/api/companies", response: jsonResponse([]) }]);
  return renderRoute(<WelcomePage />, {
    path: ROUTE_PATTERNS.welcome,
    initialEntry,
    extraRoutes: [
      { path: ROUTE_PATTERNS.invite, element: <p>Tela do convite</p> },
      { path: ROUTE_PATTERNS.companyNew, element: <p>Criar empresa</p> },
    ],
  });
};

describe("WelcomePage", () => {
  it("cumprimenta pelo primeiro nome e oferece os dois caminhos, sem violações", async () => {
    const view = renderWelcome();
    // Deixa a carga das empresas (CompanyProvider) terminar dentro do act
    await act(() => new Promise((resolve) => setTimeout(resolve, 20)));

    expect(screen.getByRole("heading", { level: 1, name: "Olá, Mariana" })).toBeInTheDocument();
    expect(screen.getByRole("link", { name: /Criar empresa/ })).toHaveAttribute("href", paths.companyNew());
    expect(screen.getByRole("button", { name: /Tenho um convite/ })).toHaveAttribute("aria-expanded", "false");
    expect(await axe(view.container)).toHaveNoViolations();
  });

  it("recusa um link que não é convite, com o erro no campo", async () => {
    const view = renderWelcome();
    const user = userEvent.setup();

    await user.click(screen.getByRole("button", { name: /Tenho um convite/ }));
    await user.type(screen.getByLabelText("Link ou código do convite"), "https://pontua.app/convit");
    await user.click(screen.getByRole("button", { name: "Abrir convite" }));

    const field = screen.getByLabelText("Link ou código do convite");
    expect(field).toHaveAttribute("aria-invalid", "true");
    expect(field).toHaveAccessibleDescription(
      "Este link não é um convite do Pontua. Confira se copiou o link inteiro.",
    );
    expect(field).toHaveFocus();
    expect(await axe(view.container)).toHaveNoViolations();
  });

  it("extrai o token do link colado e abre o convite", async () => {
    renderWelcome();
    const user = userEvent.setup();

    await user.click(screen.getByRole("button", { name: /Tenho um convite/ }));
    await user.type(screen.getByLabelText("Link ou código do convite"), `https://pontua.site/convite/${TOKEN}`);
    await user.click(screen.getByRole("button", { name: "Abrir convite" }));

    expect(await screen.findByText("Tela do convite")).toBeInTheDocument();
    expect(screen.getByTestId("location")).toHaveTextContent(paths.invite(TOKEN));
  });

  it("com plano escolhido na landing, segue para /subscribe (feature 006)", async () => {
    savePlanIntent({ plan: "team", period: "monthly" });
    seedSession({ name: "Mariana Costa" });
    mockFetch([{ method: "GET", url: "/api/companies", response: jsonResponse([]) }]);
    renderRoute(<WelcomePage />, {
      path: ROUTE_PATTERNS.welcome,
      extraRoutes: [{ path: ROUTE_PATTERNS.subscribe, element: <p>Contratação</p> }],
    });

    expect(await screen.findByText("Contratação")).toBeInTheDocument();
    await act(() => new Promise((resolve) => setTimeout(resolve, 20)));
  });

  it("intenção adiada (\"Pagar depois\") não desvia as boas-vindas", async () => {
    savePlanIntent({ plan: "team", period: "monthly" });
    attachCompany(3);
    markDeferred();
    renderWelcome();
    await act(() => new Promise((resolve) => setTimeout(resolve, 20)));

    expect(screen.getByRole("heading", { level: 1, name: "Olá, Mariana" })).toBeInTheDocument();
  });

  it("aceita só o código e abre já expandido com ?invite=1", async () => {
    renderWelcome("/welcome?invite=1");
    const user = userEvent.setup();

    await user.type(screen.getByLabelText("Link ou código do convite"), TOKEN);
    await user.click(screen.getByRole("button", { name: "Abrir convite" }));

    expect(await screen.findByText("Tela do convite")).toBeInTheDocument();
  });
});
