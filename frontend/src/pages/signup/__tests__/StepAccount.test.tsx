import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { vi } from "vitest";
import { axe } from "vitest-axe";
import StepAccount from "../StepAccount";
import { AUTH_STORAGE_KEY, PENDING_INVITE_STORAGE_KEY } from "../../../Services/authSession";
import { errorResponse, jsonResponse, mockFetch } from "../../../test/fetchMock";
import type { MockRoute } from "../../../test/fetchMock";
import { TEST_USER, UNVERIFIED_USER, renderRoute } from "../../../test/renderWithProviders";
import { COMPANY_STEP_USER, StateProbe } from "../../../test/signupFixtures";
import type { UserInfo } from "../../../types/auth";
import { readPlanIntent, savePlanIntent } from "../../../utils/planIntent";
import { ROUTE_PATTERNS, paths } from "../../../routes/paths";

// Login Google ligado, com o botão oficial trocado por um botão simples
vi.mock("../../../utils/google", async (importOriginal) => ({
  ...(await importOriginal<typeof import("../../../utils/google")>()),
  isGoogleSignInEnabled: () => true,
}));
vi.mock("../../../components/GoogleSignInButton", () => ({
  GoogleSignInButton: ({ onCredential }: { onCredential: (idToken: string) => void }) => (
    <button type="button" onClick={() => onCredential("google-id-token")}>
      Continuar com Google
    </button>
  ),
}));

const TOKEN = "q3Xy_8-abcdefghijklmnopqrstuvwxyz0123456789";

const authResult = (user: UserInfo, isNewUser = true) => ({
  token: "jwt",
  expiresAt: new Date(Date.now() + 3_600_000).toISOString(),
  isNewUser,
  user,
});

const renderAccount = (initialEntry: string = paths.signup(), routes: MockRoute[] = []) => {
  const api = mockFetch([...routes, { method: "GET", url: "/api/companies", response: jsonResponse([]) }]);
  const view = renderRoute(<StepAccount />, {
    path: ROUTE_PATTERNS.signup,
    initialEntry,
    extraRoutes: [
      { path: ROUTE_PATTERNS.signupVerify, element: <StateProbe label="Passo 2" /> },
      { path: ROUTE_PATTERNS.signupCompany, element: <p>Passo 3</p> },
      { path: ROUTE_PATTERNS.subscribe, element: <p>Contratação</p> },
      { path: ROUTE_PATTERNS.invite, element: <p>Tela do convite</p> },
      { path: ROUTE_PATTERNS.app, element: <p>Tela de ponto</p> },
    ],
  });
  return { api, view, user: userEvent.setup() };
};

const fill = async (
  user: ReturnType<typeof userEvent.setup>,
  { name = "Ana Souza", email = "ana@ex.com", password = "padaria2026", confirmation = "padaria2026" } = {},
) => {
  if (name) await user.type(screen.getByLabelText("Nome"), name);
  if (email) await user.type(screen.getByLabelText("Email"), email);
  if (password) await user.type(screen.getByLabelText("Senha"), password);
  if (confirmation) await user.type(screen.getByLabelText("Confirme a senha"), confirmation);
};

describe("StepAccount — passo 1 do assistente (§17.2)", () => {
  it("mostra o passo 1 de 6 com título, campos e ajuda da senha, sem violações", async () => {
    const { view } = renderAccount();

    expect(screen.getByRole("heading", { level: 1, name: "Crie sua conta" })).toBeInTheDocument();
    const nav = screen.getByRole("navigation", { name: "Etapas do cadastro" });
    expect(within(nav).getAllByRole("listitem")[0]).toHaveAttribute("aria-current", "step");
    expect(screen.getByText("Passo 1 de 6")).toBeInTheDocument();
    expect(screen.getByLabelText("Email")).toHaveAttribute("autocomplete", "email");
    expect(screen.getByLabelText("Senha")).toHaveAccessibleDescription("Mínimo de 8 caracteres.");
    expect(screen.getByLabelText("Confirme a senha")).toHaveAttribute("autocomplete", "new-password");
    expect(screen.getByRole("button", { name: "Continuar com Google" })).toBeInTheDocument();
    expect(await axe(view.container)).toHaveNoViolations();
  });

  it("senhas diferentes: erro no campo de confirmação, sem chamar a API", async () => {
    const { api, user, view } = renderAccount();

    await fill(user, { confirmation: "padaria2025" });
    await user.click(screen.getByRole("button", { name: "Criar conta e continuar" }));

    const confirmation = screen.getByLabelText("Confirme a senha");
    expect(confirmation).toHaveAttribute("aria-invalid", "true");
    expect(confirmation).toHaveAccessibleDescription("As senhas não são iguais.");
    expect(confirmation).toHaveFocus();
    expect(api.requestsTo("/api/auth/register")).toHaveLength(0);
    expect(await axe(view.container)).toHaveNoViolations();
  });

  it("confirmação diferente é apontada ao sair do campo; vazia, não", async () => {
    const { user } = renderAccount();

    await user.click(screen.getByLabelText("Confirme a senha"));
    await user.tab();
    expect(screen.getByLabelText("Confirme a senha")).not.toHaveAttribute("aria-invalid");

    await user.type(screen.getByLabelText("Senha"), "padaria2026");
    await user.type(screen.getByLabelText("Confirme a senha"), "outra");
    await user.tab();
    expect(screen.getByLabelText("Confirme a senha")).toHaveAccessibleDescription("As senhas não são iguais.");
  });

  it("email em uso (409): erro no email e atalhos \"Entrar\" e \"Esqueci minha senha\"", async () => {
    const { api, user, view } = renderAccount();
    api.use({ method: "POST", url: "/api/auth/register", response: errorResponse(409, "Este e-mail já está em uso.") });

    await fill(user);
    await user.click(screen.getByRole("button", { name: "Criar conta e continuar" }));

    const email = await screen.findByLabelText("Email");
    await waitFor(() => expect(email).toHaveAccessibleDescription("Já existe uma conta com este email."));
    expect(email).toHaveFocus();
    expect(screen.getByRole("link", { name: "Esqueci minha senha" })).toHaveAttribute("href", paths.forgotPassword());
    const signInLinks = screen.getAllByRole("link", { name: "Entrar" });
    expect(signInLinks.length).toBeGreaterThanOrEqual(2);
    signInLinks.forEach((link) => expect(link).toHaveAttribute("href", paths.login()));
    expect(await axe(view.container)).toHaveNoViolations();
  });

  it("cria a conta com a confirmação e segue para a validação do email", async () => {
    const { api, user } = renderAccount();
    api.use({
      method: "POST",
      url: "/api/auth/register",
      response: jsonResponse(authResult({ ...UNVERIFIED_USER, verificationEmailSent: true }), { status: 201 }),
    });

    await fill(user, { name: "Ana Silva" });
    await user.click(screen.getByRole("button", { name: "Criar conta e continuar" }));

    expect(await screen.findByText("Passo 2 null")).toBeInTheDocument();
    expect(screen.getByTestId("location")).toHaveTextContent(/^\/signup\/verify$/);
    expect(localStorage.getItem(AUTH_STORAGE_KEY)).not.toBeNull();
    expect(api.requestsTo("/api/auth/register")[0]?.body).toEqual({
      name: "Ana Silva",
      email: "ana@ex.com",
      password: "padaria2026",
      passwordConfirmation: "padaria2026",
    });
  });

  it("falha no envio do código (verificationEmailSent=false): o passo 2 recebe o aviso", async () => {
    const { api, user } = renderAccount();
    api.use({
      method: "POST",
      url: "/api/auth/register",
      response: jsonResponse(authResult({ ...UNVERIFIED_USER, verificationEmailSent: false }), { status: 201 }),
    });

    await fill(user);
    await user.click(screen.getByRole("button", { name: "Criar conta e continuar" }));

    expect(await screen.findByText('Passo 2 {"sendFailed":true}')).toBeInTheDocument();
  });

  it("Google com conta nova pula a validação e segue para a empresa (FR-016)", async () => {
    const { api, user } = renderAccount();
    api.use({ method: "POST", url: "/api/auth/google", response: jsonResponse(authResult(COMPANY_STEP_USER)) });

    await user.click(screen.getByRole("button", { name: "Continuar com Google" }));

    expect(await screen.findByText("Passo 3")).toBeInTheDocument();
    expect(api.requestsTo("/api/auth/google")[0]?.body).toEqual({ idToken: "google-id-token" });
  });
});

describe("StepAccount com plano escolhido na landing (feature 006 no assistente)", () => {
  it("?plan=business&period=yearly grava a intenção, mostra o plano e o texto do assistente, sem violações", async () => {
    const { view } = renderAccount("/signup?plan=business&period=yearly");

    const card = await screen.findByRole("region", { name: "Plano escolhido" });
    expect(within(card).getByText("Empresa")).toBeInTheDocument();
    expect(within(card).getByText("Anual · R$ 959,00/ano")).toBeInTheDocument();
    expect(
      within(card).getByText(
        "Depois de confirmar o email, você cria a empresa e escolhe como pagar. O plano vale assim que o pagamento for confirmado.",
      ),
    ).toBeInTheDocument();
    await waitFor(() => expect(readPlanIntent()).toMatchObject({ plan: "business", period: "yearly" }));
    // "Entrar" (barra superior e rodapé) preserva a escolha
    screen
      .getAllByRole("link", { name: "Entrar" })
      .forEach((link) => expect(link).toHaveAttribute("href", "/login?plan=business&period=yearly"));
    expect(await axe(view.container)).toHaveNoViolations();
  });

  it("\"Seguir no Grátis\" remove a escolha e anuncia", async () => {
    const { user } = renderAccount("/signup?plan=team&period=monthly");

    const card = await screen.findByRole("region", { name: "Plano escolhido" });
    await user.click(within(card).getByRole("button", { name: "Seguir no Grátis" }));

    expect(screen.queryByRole("region", { name: "Plano escolhido" })).not.toBeInTheDocument();
    expect(readPlanIntent()).toBeNull();
    expect(
      screen.getByText("Plano Grátis selecionado. Você pode contratar outro plano depois, em Empresa › Plano."),
    ).toHaveAttribute("role", "status");
  });

  it("conta já existente (sem assistente) com a escolha segue para a contratação, como na 006", async () => {
    savePlanIntent({ plan: "team", period: "monthly" });
    const { api, user } = renderAccount();
    api.use({ method: "POST", url: "/api/auth/register", response: jsonResponse(authResult(TEST_USER), { status: 201 }) });

    await fill(user);
    await user.click(screen.getByRole("button", { name: "Criar conta e continuar" }));

    expect(await screen.findByText("Contratação")).toBeInTheDocument();
  });

  it("conta nova com a escolha vai para a validação do email (a escolha fica para o passo 4)", async () => {
    savePlanIntent({ plan: "team", period: "monthly" });
    const { api, user } = renderAccount();
    api.use({ method: "POST", url: "/api/auth/register", response: jsonResponse(authResult(UNVERIFIED_USER), { status: 201 }) });

    await fill(user);
    await user.click(screen.getByRole("button", { name: "Criar conta e continuar" }));

    expect(await screen.findByText(/^Passo 2/)).toBeInTheDocument();
    expect(readPlanIntent()).toMatchObject({ plan: "team" });
  });
});

describe("StepAccount em modo convite (?invite=, R-09)", () => {
  it("sem stepper, com o cartão do convite, a dica do email e \"Criar conta e aceitar\", sem violações", async () => {
    const { api, user, view } = renderAccount(`/signup?invite=${TOKEN}`, [
      {
        method: "GET",
        url: `/api/invitations/${TOKEN}`,
        response: jsonResponse({
          companyName: "Padaria Sol",
          positionName: "Atendente",
          status: "active",
          expiresAt: "2026-12-10T15:00:00Z",
          inviteeEmailHint: "b***@ex.com",
        }),
      },
      { method: "POST", url: "/api/auth/register", response: jsonResponse(authResult(TEST_USER), { status: 201 }) },
    ]);

    expect(screen.getByRole("heading", { level: 1, name: "Crie sua conta para aceitar" })).toBeInTheDocument();
    expect(await screen.findByText("Você foi convidado para Padaria Sol como Atendente")).toBeInTheDocument();
    expect(screen.queryByRole("navigation", { name: "Etapas do cadastro" })).not.toBeInTheDocument();
    expect(screen.getByLabelText("Email")).toHaveAccessibleDescription(
      "O convite foi enviado para b***@ex.com. Use esse email para entrar direto, sem código.",
    );
    expect(sessionStorage.getItem(PENDING_INVITE_STORAGE_KEY)).toBe(TOKEN);
    expect(await axe(view.container)).toHaveNoViolations();

    await fill(user);
    await user.click(screen.getByRole("button", { name: "Criar conta e aceitar" }));

    expect(await screen.findByText("Tela do convite")).toBeInTheDocument();
    expect(api.requestsTo("/api/auth/register")[0]?.body).toMatchObject({ invitationToken: TOKEN });
  });
});
