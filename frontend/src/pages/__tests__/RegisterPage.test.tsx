import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { axe } from "vitest-axe";
import RegisterPage from "../RegisterPage";
import { AUTH_STORAGE_KEY } from "../../Services/authSession";
import { errorResponse, jsonResponse, mockFetch } from "../../test/fetchMock";
import { TEST_USER, renderRoute } from "../../test/renderWithProviders";
import { readPlanIntent, savePlanIntent } from "../../utils/planIntent";

const renderRegister = (initialEntry = "/cadastro") => {
  const api = mockFetch([{ method: "GET", url: "/api/companies", response: jsonResponse([]) }]);
  const view = renderRoute(<RegisterPage />, {
    path: "/cadastro",
    initialEntry,
    extraRoutes: [
      { path: "/", element: <p>Tela de ponto</p> },
      { path: "/contratar", element: <p>Contratação</p> },
    ],
  });
  return { api, view };
};

const fill = async (name: string, email: string, password: string) => {
  const user = userEvent.setup();
  if (name) await user.type(screen.getByLabelText("Nome"), name);
  if (email) await user.type(screen.getByLabelText("E-mail"), email);
  if (password) await user.type(screen.getByLabelText("Senha"), password);
  await user.click(screen.getByRole("button", { name: "Criar conta" }));
};

describe("RegisterPage", () => {
  it("não tem violações de acessibilidade e mostra o requisito de senha", async () => {
    const { view } = renderRegister();
    expect(screen.getByRole("heading", { level: 1, name: "Criar conta" })).toBeInTheDocument();
    expect(screen.getByLabelText("Senha")).toHaveAccessibleDescription("Mínimo de 8 caracteres.");
    expect(await axe(view.container)).toHaveNoViolations();
  });

  it("aponta a senha curta no próprio campo", async () => {
    const { api, view } = renderRegister();

    await fill("Ana Souza", "ana@ex.com", "abc12");

    const password = screen.getByLabelText("Senha");
    expect(password).toHaveAttribute("aria-invalid", "true");
    expect(password).toHaveAccessibleDescription(
      "Mínimo de 8 caracteres. A senha precisa ter pelo menos 8 caracteres.",
    );
    expect(password).toHaveFocus();
    expect(api.requestsTo("/api/auth/register")).toHaveLength(0);
    expect(await axe(view.container)).toHaveNoViolations();
  });

  it("e-mail já em uso (409) aparece no campo de e-mail", async () => {
    const { api } = renderRegister();
    api.use({ method: "POST", url: "/api/auth/register", response: errorResponse(409, "Este e-mail já está em uso.") });

    await fill("Ana Souza", "ana@ex.com", "segredo123");

    expect(await screen.findByText("Este e-mail já está em uso.")).toBeInTheDocument();
    expect(screen.getByLabelText("E-mail")).toHaveAccessibleDescription("Este e-mail já está em uso.");
  });

  it("cria a conta e já entra no app", async () => {
    const { api } = renderRegister();
    api.use({
      method: "POST",
      url: "/api/auth/register",
      response: jsonResponse(
        { token: "jwt", expiresAt: new Date(Date.now() + 3_600_000).toISOString(), isNewUser: true, user: TEST_USER },
        { status: 201 },
      ),
    });

    await fill("Ana Silva", "ana@ex.com", "segredo123");

    expect(await screen.findByText("Tela de ponto")).toBeInTheDocument();
    expect(await screen.findByText("Conta criada. Bem-vindo ao Pontua.")).toBeInTheDocument();
    expect(localStorage.getItem(AUTH_STORAGE_KEY)).not.toBeNull();
    expect(api.requestsTo("/api/auth/register")[0]?.body).toEqual({
      name: "Ana Silva",
      email: "ana@ex.com",
      password: "segredo123",
    });
  });

  it("tem link para entrar", () => {
    renderRegister();
    expect(screen.getByRole("link", { name: "Entrar" })).toHaveAttribute("href", "/entrar");
  });
});

describe("RegisterPage com plano escolhido na landing (feature 006, §16.2)", () => {
  it("?plano=business&periodo=anual grava a intenção e mostra o plano com o preço do catálogo, sem violações", async () => {
    const { view } = renderRegister("/cadastro?plano=business&periodo=anual");

    const card = await screen.findByRole("region", { name: "Plano escolhido" });
    expect(within(card).getByText("Empresa")).toBeInTheDocument();
    expect(within(card).getByText("Anual · R$ 959,00/ano")).toBeInTheDocument();
    expect(within(card).getByText("equivale a R$ 79,92/mês")).toBeInTheDocument();
    expect(
      within(card).getByText(
        "Depois de criar a conta, você cria a empresa e escolhe como pagar. O plano vale assim que o pagamento for confirmado.",
      ),
    ).toBeInTheDocument();
    expect(within(card).getByRole("link", { name: "Trocar plano (volta para a lista de planos)" })).toHaveAttribute(
      "href",
      "/?periodo=anual#planos",
    );
    await waitFor(() => expect(readPlanIntent()).toMatchObject({ plan: "business", period: "yearly" }));
    // "Já tem conta? Entrar" preserva a escolha
    expect(screen.getByRole("link", { name: "Entrar" })).toHaveAttribute("href", "/entrar?plano=business&periodo=anual");
    expect(await axe(view.container)).toHaveNoViolations();
  });

  it("mostra o plano também quando a escolha vem só do armazenamento", async () => {
    savePlanIntent({ plan: "team", period: "monthly" });
    renderRegister();

    const card = await screen.findByRole("region", { name: "Plano escolhido" });
    expect(within(card).getByText("Equipe")).toBeInTheDocument();
    expect(within(card).getByText("Mensal · R$ 39,90/mês")).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Entrar" })).toHaveAttribute("href", "/entrar?plano=team&periodo=mensal");
  });

  it("\"Seguir no Grátis\" remove a escolha, anuncia e leva o foco ao título", async () => {
    renderRegister("/cadastro?plano=team&periodo=mensal");
    const user = userEvent.setup();

    const card = await screen.findByRole("region", { name: "Plano escolhido" });
    await user.click(within(card).getByRole("button", { name: "Seguir no Grátis" }));

    expect(screen.queryByRole("region", { name: "Plano escolhido" })).not.toBeInTheDocument();
    expect(readPlanIntent()).toBeNull();
    expect(screen.getByText("Plano Grátis selecionado. Você pode contratar outro plano depois, em Empresa › Plano.")).toHaveAttribute(
      "role",
      "status",
    );
    await waitFor(() => expect(screen.getByRole("heading", { level: 1, name: "Criar conta" })).toHaveFocus());
    expect(screen.getByTestId("location")).toHaveTextContent(/^\/cadastro$/);
    expect(screen.getByRole("link", { name: "Entrar" })).toHaveAttribute("href", "/entrar");
  });

  it("plano ou periodicidade inválidos são ignorados sem erro", async () => {
    renderRegister("/cadastro?plano=gold&periodo=anual");

    expect(screen.getByRole("heading", { level: 1, name: "Criar conta" })).toBeInTheDocument();
    expect(screen.queryByRole("region", { name: "Plano escolhido" })).not.toBeInTheDocument();
    expect(readPlanIntent()).toBeNull();
    expect(screen.getByRole("link", { name: "Entrar" })).toHaveAttribute("href", "/entrar");
  });

  it("depois de criar a conta, segue para a contratação", async () => {
    const { api } = renderRegister("/cadastro?plano=business&periodo=mensal");
    api.use({
      method: "POST",
      url: "/api/auth/register",
      response: jsonResponse(
        { token: "jwt", expiresAt: new Date(Date.now() + 3_600_000).toISOString(), isNewUser: true, user: TEST_USER },
        { status: 201 },
      ),
    });
    await screen.findByRole("region", { name: "Plano escolhido" });

    await fill("Ana Silva", "ana@ex.com", "segredo123");

    expect(await screen.findByText("Contratação")).toBeInTheDocument();
    expect(screen.getByTestId("location")).toHaveTextContent("/contratar");
  });
});
