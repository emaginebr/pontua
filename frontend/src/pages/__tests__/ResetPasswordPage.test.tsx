import { screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { axe } from "vitest-axe";
import ResetPasswordPage from "../ResetPasswordPage";
import { codedErrorResponse, emptyResponse, mockFetch } from "../../test/fetchMock";
import { renderRoute } from "../../test/renderWithProviders";
import { ROUTE_PATTERNS, paths } from "../../routes/paths";

const RESET_URL = "/api/auth/password/reset";
const TOKEN = "Zt7_k2mQ-reset-token-0123456789";

const extraRoutes = [
  { path: ROUTE_PATTERNS.login, element: <p>Tela de entrada</p> },
  { path: ROUTE_PATTERNS.forgotPassword, element: <p>Tela de esqueci a senha</p> },
];

/** Abre a página como pelo link do email (o fragmento fica no `window.location`). */
const openFromEmail = (hash: string) => {
  window.history.replaceState(null, "", `${paths.resetPassword()}${hash}`);
  return renderRoute(<ResetPasswordPage />, { path: ROUTE_PATTERNS.resetPassword, extraRoutes });
};

const fillPasswords = async (password: string, confirmation: string) => {
  const user = userEvent.setup();
  await user.type(screen.getByLabelText("Nova senha"), password);
  await user.type(screen.getByLabelText("Confirme a nova senha"), confirmation);
  await user.click(screen.getByRole("button", { name: "Salvar nova senha" }));
  return user;
};

describe("ResetPasswordPage", () => {
  afterEach(() => {
    window.history.replaceState(null, "", "/");
  });

  it("lê o token do fragmento, tira da URL e envia no corpo; sucesso leva a /login, sem violações", async () => {
    const api = mockFetch([{ method: "POST", url: RESET_URL, response: emptyResponse() }]);
    const view = openFromEmail(`#token=${TOKEN}`);

    expect(screen.getByRole("heading", { level: 1, name: "Crie uma nova senha" })).toBeInTheDocument();
    // Privacidade (R-06): o token sai da barra de endereço ao montar
    await waitFor(() => expect(window.location.hash).toBe(""));
    expect(window.location.pathname).toBe(paths.resetPassword());
    const password = screen.getByLabelText("Nova senha");
    expect(password).toHaveFocus();
    expect(password).toHaveAttribute("autocomplete", "new-password");
    expect(password).toHaveAccessibleDescription("Mínimo de 8 caracteres.");
    expect(
      screen.getByText("Depois de salvar, as sessões abertas com a senha antiga são encerradas em todos os aparelhos."),
    ).toBeInTheDocument();
    expect(await axe(view.container)).toHaveNoViolations();

    const user = await fillPasswords("nova-senha-1", "nova-senha-1");

    const heading = await screen.findByRole("heading", { level: 1, name: "Senha alterada" });
    await waitFor(() => expect(heading).toHaveFocus());
    expect(api.requestsTo(RESET_URL, "POST")[0]?.body).toEqual({
      token: TOKEN,
      password: "nova-senha-1",
      passwordConfirmation: "nova-senha-1",
    });
    expect(api.requestsTo(RESET_URL, "POST")[0]?.path).not.toContain(TOKEN);
    expect(screen.getByText("Agora é só entrar com a nova senha.")).toBeInTheDocument();
    expect(await axe(view.container)).toHaveNoViolations();

    await user.click(screen.getByRole("link", { name: "Entrar" }));
    expect(await screen.findByText("Tela de entrada")).toBeInTheDocument();
  });

  it("confirmação diferente e senha curta mostram erros sem chamar a API", async () => {
    const api = mockFetch([{ method: "POST", url: RESET_URL, response: emptyResponse() }]);
    openFromEmail(`#token=${TOKEN}`);

    await fillPasswords("curta", "outra");

    expect(screen.getByLabelText("Nova senha")).toHaveAccessibleDescription(
      expect.stringContaining("A senha precisa ter pelo menos 8 caracteres."),
    );
    expect(screen.getByLabelText("Confirme a nova senha")).toHaveAccessibleDescription(
      expect.stringContaining("As senhas não são iguais."),
    );
    expect(screen.getByLabelText("Nova senha")).toHaveFocus();
    expect(api.requestsTo(RESET_URL, "POST")).toHaveLength(0);
  });

  it("link inválido (400 password_reset_invalid) oferece pedir outro, sem violações", async () => {
    mockFetch([
      {
        method: "POST",
        url: RESET_URL,
        response: codedErrorResponse(400, "Este link não vale mais.", "password_reset_invalid"),
      },
    ]);
    const view = openFromEmail(`#token=${TOKEN}`);

    const user = await fillPasswords("nova-senha-1", "nova-senha-1");

    const heading = await screen.findByRole("heading", { level: 1, name: "Este link não vale mais" });
    await waitFor(() => expect(heading).toHaveFocus());
    expect(
      screen.getByText("O link para criar uma nova senha expirou ou já foi usado. Peça outro: ele vale por 1 hora."),
    ).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Voltar para entrar" })).toHaveAttribute("href", paths.login());
    expect(await axe(view.container)).toHaveNoViolations();

    await user.click(screen.getByRole("link", { name: "Pedir um novo link" }));
    expect(await screen.findByText("Tela de esqueci a senha")).toBeInTheDocument();
  });

  it("sem token no fragmento vai direto ao estado de link inválido", () => {
    const api = mockFetch([]);
    openFromEmail("");

    expect(screen.getByRole("heading", { level: 1, name: "Este link não vale mais" })).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Pedir um novo link" })).toHaveAttribute("href", paths.forgotPassword());
    expect(screen.queryByLabelText("Nova senha")).not.toBeInTheDocument();
    expect(api.requestsTo(RESET_URL, "POST")).toHaveLength(0);
  });
});
