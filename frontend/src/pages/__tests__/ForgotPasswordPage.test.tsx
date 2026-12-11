import { screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { axe } from "vitest-axe";
import ForgotPasswordPage from "../ForgotPasswordPage";
import LoginPage from "../LoginPage";
import { emptyResponse, jsonResponse, mockFetch } from "../../test/fetchMock";
import { renderRoute } from "../../test/renderWithProviders";
import { ROUTE_PATTERNS, paths } from "../../routes/paths";

const FORGOT_URL = "/api/auth/password/forgot";

const extraRoutes = [{ path: ROUTE_PATTERNS.login, element: <p>Tela de entrada</p> }];

const renderForgot = (state?: { email?: string }) =>
  renderRoute(<ForgotPasswordPage />, {
    path: ROUTE_PATTERNS.forgotPassword,
    initialEntry: { pathname: paths.forgotPassword(), state },
    extraRoutes,
  });

describe("ForgotPasswordPage", () => {
  it("foca o campo, envia o pedido e mostra a mensagem genérica com o email, sem violações", async () => {
    const api = mockFetch([{ method: "POST", url: FORGOT_URL, response: emptyResponse({ status: 202 }) }]);
    const view = renderForgot();
    const user = userEvent.setup();

    expect(screen.getByRole("heading", { level: 1, name: "Esqueci minha senha" })).toBeInTheDocument();
    const field = screen.getByLabelText("Email");
    expect(field).toHaveFocus();
    expect(field).toHaveAttribute("autocomplete", "email");
    expect(await axe(view.container)).toHaveNoViolations();

    await user.type(field, "bia@ex.com");
    await user.click(screen.getByRole("button", { name: "Enviar instruções" }));

    const heading = await screen.findByRole("heading", { level: 1, name: "Confira seu email" });
    await waitFor(() => expect(heading).toHaveFocus());
    expect(api.requestsTo(FORGOT_URL, "POST")[0]?.body).toEqual({ email: "bia@ex.com" });
    // FR-017: a mesma mensagem exista ou não a conta
    expect(screen.getByText(/Se houver uma conta com/)).toHaveTextContent(
      "Se houver uma conta com bia@ex.com, enviamos as instruções. O link vale por 1 hora.",
    );
    expect(screen.getByText("Não chegou? Confira a caixa de spam ou lixo eletrônico.")).toBeInTheDocument();
    // "Enviar de novo" espera 60 s no cliente; o rótulo diz o motivo
    const resend = screen.getByRole("button", { name: /^Enviar de novo, disponível em \d+ segundos$/ });
    expect(resend).toHaveAttribute("aria-disabled", "true");
    expect(resend).toHaveTextContent(/Enviar de novo em [01]:\d{2}/);
    await user.click(resend);
    expect(api.requestsTo(FORGOT_URL, "POST")).toHaveLength(1);
    expect(screen.getByRole("link", { name: "Voltar para entrar" })).toHaveAttribute("href", paths.login());
    expect(await axe(view.container)).toHaveNoViolations();
  });

  it("preenche o email vindo de /login e valida o formato sem chamar a API", async () => {
    const api = mockFetch([{ method: "POST", url: FORGOT_URL, response: emptyResponse({ status: 202 }) }]);
    renderForgot({ email: "bia@" });
    const user = userEvent.setup();

    const field = screen.getByLabelText("Email");
    expect(field).toHaveValue("bia@");
    await user.click(screen.getByRole("button", { name: "Enviar instruções" }));

    expect(field).toHaveAccessibleDescription("Informe um email válido.");
    expect(field).toHaveAttribute("aria-invalid", "true");
    expect(field).toHaveFocus();
    expect(api.requestsTo(FORGOT_URL, "POST")).toHaveLength(0);
  });

  it("429 (limite por IP) mostra 'Muitas tentativas' com o tempo em minutos", async () => {
    mockFetch([
      {
        method: "POST",
        url: FORGOT_URL,
        response: jsonResponse(
          { sucesso: false, mensagem: "Muitas requisições.", erros: [], retryAfterSeconds: 120 },
          { status: 429 },
        ),
      },
    ]);
    const view = renderForgot({ email: "bia@ex.com" });

    await userEvent.setup().click(screen.getByRole("button", { name: "Enviar instruções" }));

    expect(await screen.findByText("Muitas tentativas.")).toBeInTheDocument();
    expect(screen.getByText(/Tente de novo em 2 min\./)).toBeInTheDocument();
    // Continua no formulário
    expect(screen.getByRole("heading", { level: 1, name: "Esqueci minha senha" })).toBeInTheDocument();
    expect(await axe(view.container)).toHaveNoViolations();
  });

  it("'Voltar para entrar' leva a /login", async () => {
    mockFetch([]);
    renderForgot();

    await userEvent.setup().click(screen.getByRole("link", { name: "Voltar para entrar" }));

    expect(await screen.findByText("Tela de entrada")).toBeInTheDocument();
  });
});

describe("LoginPage › Esqueci minha senha", () => {
  it("o link fica depois do campo Senha e leva o email digitado para /forgot-password", async () => {
    mockFetch([{ method: "GET", url: "/api/companies", response: jsonResponse([]) }]);
    const view = renderRoute(<LoginPage />, {
      path: ROUTE_PATTERNS.login,
      extraRoutes: [{ path: ROUTE_PATTERNS.forgotPassword, element: <ForgotPasswordPage /> }],
    });
    const user = userEvent.setup();

    const link = screen.getByRole("link", { name: "Esqueci minha senha" });
    expect(link).toHaveAttribute("href", paths.forgotPassword());
    // Ordem de foco: depois do campo (não entre o rótulo e o campo)
    const password = screen.getByLabelText("Senha");
    expect(password.compareDocumentPosition(link) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    expect(await axe(view.container)).toHaveNoViolations();

    await user.type(screen.getByLabelText("E-mail"), "ana@ex.com");
    await user.click(link);

    expect(await screen.findByRole("heading", { level: 1, name: "Esqueci minha senha" })).toBeInTheDocument();
    expect(screen.getByLabelText("Email")).toHaveValue("ana@ex.com");
  });
});
