import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { axe } from "vitest-axe";
import LoginPage from "../LoginPage";
import { AUTH_STORAGE_KEY, PENDING_INVITE_STORAGE_KEY, RETURN_TO_STORAGE_KEY } from "../../Services/authSession";
import { errorResponse, jsonResponse, mockFetch } from "../../test/fetchMock";
import { TEST_USER, renderRoute } from "../../test/renderWithProviders";
import { readPlanIntent } from "../../utils/planIntent";
import { ROUTE_PATTERNS, paths } from "../../routes/paths";

const authResult = () => ({
  token: "jwt",
  expiresAt: new Date(Date.now() + 3_600_000).toISOString(),
  isNewUser: false,
  user: TEST_USER,
});

const DESTINATIONS = [
  { path: ROUTE_PATTERNS.app, element: <p>Tela de ponto</p> },
  { path: ROUTE_PATTERNS.history, element: <p>Tela de histórico</p> },
  { path: ROUTE_PATTERNS.invite, element: <p>Tela do convite</p> },
];

const renderLogin = (state?: { from: string }) => {
  // Sem empresas: a carga da empresa após o login não interfere nos testes
  const api = mockFetch([{ method: "GET", url: "/api/companies", response: jsonResponse([]) }]);
  const view = renderRoute(<LoginPage />, {
    path: ROUTE_PATTERNS.login,
    initialEntry: { pathname: paths.login(), state },
    extraRoutes: DESTINATIONS,
  });
  return { api, view };
};

const fillAndSubmit = async (email: string, password: string) => {
  const user = userEvent.setup();
  if (email) await user.type(screen.getByLabelText("E-mail"), email);
  if (password) await user.type(screen.getByLabelText("Senha"), password);
  await user.click(screen.getByRole("button", { name: "Entrar" }));
};

describe("LoginPage", () => {
  it("não tem violações de acessibilidade", async () => {
    const { view } = renderLogin();
    expect(screen.getByRole("heading", { level: 1, name: "Entrar" })).toBeInTheDocument();
    expect(await axe(view.container)).toHaveNoViolations();
  });

  it("mostra o erro ao lado de cada campo e foca o primeiro", async () => {
    const { api, view } = renderLogin();

    await fillAndSubmit("", "");

    const email = screen.getByLabelText("E-mail");
    expect(email).toHaveAttribute("aria-invalid", "true");
    expect(email).toHaveAccessibleDescription("Informe seu e-mail.");
    expect(screen.getByLabelText("Senha")).toHaveAccessibleDescription("Informe sua senha.");
    expect(email).toHaveFocus();
    expect(screen.getByText("Corrija 2 campos para continuar.")).toBeInTheDocument();
    expect(api.requestsTo("/api/auth/login")).toHaveLength(0);
    expect(await axe(view.container)).toHaveNoViolations();
  });

  it("valida o formato do e-mail", async () => {
    renderLogin();
    await fillAndSubmit("ana@padariasol", "segredo123");
    expect(screen.getByLabelText("E-mail")).toHaveAccessibleDescription("Informe um e-mail válido.");
  });

  it("liga os erros por campo da API aos campos", async () => {
    const { api } = renderLogin();
    api.use({
      method: "POST",
      url: "/api/auth/login",
      response: errorResponse(400, "Dados inválidos.", [{ campo: "Email", mensagem: "E-mail não aceito." }]),
    });

    await fillAndSubmit("ana@ex.com", "segredo123");

    await waitFor(() => expect(screen.getByLabelText("E-mail")).toHaveAccessibleDescription("E-mail não aceito."));
  });

  it("mostra a mensagem da API quando não há campo (401)", async () => {
    const { api } = renderLogin();
    api.use({ method: "POST", url: "/api/auth/login", response: errorResponse(401, "E-mail ou senha inválidos.") });

    await fillAndSubmit("ana@ex.com", "errada123");

    const alert = await screen.findByRole("alert");
    expect(alert).toHaveTextContent("E-mail ou senha inválidos.");
    expect(localStorage.getItem(AUTH_STORAGE_KEY)).toBeNull();
  });

  it("depois de entrar volta para a rota pedida (returnTo)", async () => {
    const { api } = renderLogin({ from: paths.history() });
    api.use({ method: "POST", url: "/api/auth/login", response: jsonResponse(authResult()) });

    await fillAndSubmit("ana@ex.com", "segredo123");

    expect(await screen.findByText("Tela de histórico")).toBeInTheDocument();
    expect(localStorage.getItem(AUTH_STORAGE_KEY)).not.toBeNull();
    expect(api.requestsTo("/api/auth/login")[0]?.body).toEqual({ email: "ana@ex.com", password: "segredo123" });
  });

  it("usa o returnTo guardado quando a sessão expirou", async () => {
    sessionStorage.setItem(RETURN_TO_STORAGE_KEY, paths.history({ month: "2026-10" }));
    const { api } = renderLogin();
    api.use({ method: "POST", url: "/api/auth/login", response: jsonResponse(authResult()) });

    await fillAndSubmit("ana@ex.com", "segredo123");

    await waitFor(() => expect(screen.getByTestId("location")).toHaveTextContent(paths.history({ month: "2026-10" })));
    expect(sessionStorage.getItem(RETURN_TO_STORAGE_KEY)).toBeNull();
  });

  it("com convite pendente, abre o convite depois de entrar", async () => {
    sessionStorage.setItem(PENDING_INVITE_STORAGE_KEY, "q3abcdefghijklmnopqrstu");
    const { api } = renderLogin({ from: paths.history() });
    api.use({ method: "POST", url: "/api/auth/login", response: jsonResponse(authResult()) });

    await fillAndSubmit("ana@ex.com", "segredo123");

    expect(await screen.findByText("Tela do convite")).toBeInTheDocument();
    expect(screen.getByTestId("location")).toHaveTextContent(paths.invite("q3abcdefghijklmnopqrstu"));
  });

  it("tem link para criar conta", () => {
    renderLogin();
    expect(screen.getByRole("link", { name: "Criar conta" })).toHaveAttribute("href", paths.signup());
  });
});

describe("LoginPage com plano escolhido na landing (feature 006, §16.2)", () => {
  const renderLoginAt = (search: string) => {
    const api = mockFetch([{ method: "GET", url: "/api/companies", response: jsonResponse([]) }]);
    const view = renderRoute(<LoginPage />, {
      path: ROUTE_PATTERNS.login,
      initialEntry: { pathname: paths.login(), search },
      extraRoutes: [...DESTINATIONS, { path: ROUTE_PATTERNS.subscribe, element: <p>Contratação</p> }],
    });
    return { api, view };
  };

  it("?plan&period grava a intenção, mostra o plano e o texto de contratar; \"Criar conta\" preserva a query", async () => {
    const { view } = renderLoginAt("?plan=business&period=yearly");

    const card = await screen.findByRole("region", { name: "Plano escolhido" });
    expect(screen.getByText("Entre para contratar o plano escolhido.")).toBeInTheDocument();
    expect(within(card).getByText("Anual · R$ 959,00/ano")).toBeInTheDocument();
    expect(within(card).getByText("Depois de entrar, você escolhe a empresa e como pagar.")).toBeInTheDocument();
    await waitFor(() => expect(readPlanIntent()).toMatchObject({ plan: "business", period: "yearly" }));
    expect(screen.getByRole("link", { name: "Criar conta" })).toHaveAttribute("href", "/signup?plan=business&period=yearly");
    expect(await axe(view.container)).toHaveNoViolations();
  });

  it("\"Seguir no Grátis\" remove a escolha e volta ao texto padrão", async () => {
    renderLoginAt("?plan=team&period=monthly");
    const user = userEvent.setup();

    await user.click(within(await screen.findByRole("region", { name: "Plano escolhido" })).getByRole("button", { name: "Seguir no Grátis" }));

    expect(readPlanIntent()).toBeNull();
    expect(screen.queryByRole("region", { name: "Plano escolhido" })).not.toBeInTheDocument();
    expect(screen.getByText("Use sua conta para registrar o ponto.")).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Criar conta" })).toHaveAttribute("href", paths.signup());
  });

  it("parâmetro inválido é ignorado", () => {
    renderLoginAt("?plan=free&period=yearly");
    expect(screen.queryByRole("region", { name: "Plano escolhido" })).not.toBeInTheDocument();
    expect(readPlanIntent()).toBeNull();
  });

  it("depois de entrar com um plano escolhido, segue para /subscribe", async () => {
    const { api } = renderLoginAt("?plan=team&period=monthly");
    api.use({ method: "POST", url: "/api/auth/login", response: jsonResponse(authResult()) });
    await screen.findByRole("region", { name: "Plano escolhido" });

    await fillAndSubmit("ana@ex.com", "segredo123");

    expect(await screen.findByText("Contratação")).toBeInTheDocument();
  });

  it("convite pendente vence a escolha de plano e a descarta", async () => {
    sessionStorage.setItem(PENDING_INVITE_STORAGE_KEY, "q3abcdefghijklmnopqrstu");
    const { api } = renderLoginAt("?plan=team&period=monthly");
    api.use({ method: "POST", url: "/api/auth/login", response: jsonResponse(authResult()) });
    await waitFor(() => expect(readPlanIntent()).not.toBeNull());

    await fillAndSubmit("ana@ex.com", "segredo123");

    expect(await screen.findByText("Tela do convite")).toBeInTheDocument();
    expect(readPlanIntent()).toBeNull();
  });
});
