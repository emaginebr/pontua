import { screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { axe } from "vitest-axe";
import InvitePage from "../InvitePage";
import StepAccount from "../signup/StepAccount";
import { PENDING_INVITE_STORAGE_KEY } from "../../Services/authSession";
import { codedErrorResponse, errorResponse, jsonResponse, mockFetch } from "../../test/fetchMock";
import type { MockRoute } from "../../test/fetchMock";
import {
  TEST_USER,
  companyInfo,
  companySummary,
  memberInfo,
  renderRoute,
  seedSession,
} from "../../test/renderWithProviders";
import type { InvitationPublicInfo } from "../../types/invitation";
import { readPlanIntent, savePlanIntent } from "../../utils/planIntent";
import { ROUTE_PATTERNS, paths } from "../../routes/paths";

const TOKEN = "q3Xy_8-abcdefghijklmnopqrstuvwxyz0123456789";

const publicInfo = (overrides: Partial<InvitationPublicInfo> = {}): InvitationPublicInfo => ({
  companyName: "Padaria Sol",
  positionName: "Atendente",
  status: "active",
  expiresAt: "2026-12-02T15:00:00Z",
  ...overrides,
});

const companyRoutes = (list: () => unknown[]): MockRoute[] => [
  { method: "GET", url: "/api/companies", response: () => jsonResponse(list()) },
  { method: "GET", url: "/api/companies/3", response: jsonResponse(companyInfo()) },
  { method: "GET", url: "/api/companies/3/members/me", response: jsonResponse(memberInfo({ isOwner: false })) },
];

const extraRoutes = [
  { path: ROUTE_PATTERNS.app, element: <p>Tela de ponto</p> },
  { path: ROUTE_PATTERNS.signup, element: <p>Tela de cadastro</p> },
  { path: ROUTE_PATTERNS.login, element: <p>Tela de entrada</p> },
];

describe("InvitePage", () => {
  it("sem sessão mostra empresa e cargo, guarda o convite e oferece criar conta ou entrar, sem violações", async () => {
    mockFetch([{ method: "GET", url: `/api/invitations/${TOKEN}`, response: jsonResponse(publicInfo()) }]);
    const view = renderRoute(<InvitePage />, { path: ROUTE_PATTERNS.invite, initialEntry: paths.invite(TOKEN), extraRoutes });

    expect(
      await screen.findByRole("heading", { level: 1, name: "Você foi convidado para Padaria Sol como Atendente" }),
    ).toBeInTheDocument();
    // Feature 007 (R-09): assistente em modo convite
    expect(screen.getByRole("link", { name: "Criar conta e aceitar" })).toHaveAttribute(
      "href",
      `/signup?invite=${TOKEN}`,
    );
    expect(screen.getByRole("link", { name: "Entrar e aceitar" })).toHaveAttribute("href", paths.login());
    await waitFor(() => expect(sessionStorage.getItem(PENDING_INVITE_STORAGE_KEY)).toBe(TOKEN));
    expect(await axe(view.container)).toHaveNoViolations();
  });

  it("convite de equipe mostra o nome da equipe, sem violações", async () => {
    mockFetch([{ method: "GET", url: `/api/invitations/${TOKEN}`, response: jsonResponse(publicInfo({ teamName: "Loja Centro" })) }]);
    const view = renderRoute(<InvitePage />, { path: ROUTE_PATTERNS.invite, initialEntry: paths.invite(TOKEN), extraRoutes });

    expect(await screen.findByText("Equipe: Loja Centro")).toBeInTheDocument();
    expect(await axe(view.container)).toHaveNoViolations();
  });

  it("abrir o convite descarta o plano escolhido na landing (feature 006, FR-013)", async () => {
    savePlanIntent({ plan: "business", period: "yearly" });
    mockFetch([{ method: "GET", url: `/api/invitations/${TOKEN}`, response: jsonResponse(publicInfo()) }]);
    renderRoute(<InvitePage />, { path: ROUTE_PATTERNS.invite, initialEntry: paths.invite(TOKEN), extraRoutes });

    await screen.findByRole("heading", { level: 1, name: "Você foi convidado para Padaria Sol como Atendente" });
    expect(readPlanIntent()).toBeNull();
  });

  it("convite sem equipe não mostra a linha de equipe", async () => {
    mockFetch([{ method: "GET", url: `/api/invitations/${TOKEN}`, response: jsonResponse(publicInfo({ teamName: null })) }]);
    renderRoute(<InvitePage />, { path: ROUTE_PATTERNS.invite, initialEntry: paths.invite(TOKEN), extraRoutes });

    await screen.findByRole("heading", { level: 1, name: "Você foi convidado para Padaria Sol como Atendente" });
    expect(screen.queryByText(/^Equipe:/)).not.toBeInTheDocument();
  });

  it.each([
    ["expired" as const, "Este convite expirou", /venceu em 02\/12\/2026\. Peça um novo link/],
    ["revoked" as const, "Este convite foi revogado", /não vale mais\. Peça um novo link/],
  ])("convite %s mostra mensagem clara e não fica pendente", async (status, title, text) => {
    sessionStorage.setItem(PENDING_INVITE_STORAGE_KEY, TOKEN);
    mockFetch([{ method: "GET", url: `/api/invitations/${TOKEN}`, response: jsonResponse(publicInfo({ status })) }]);
    const view = renderRoute(<InvitePage />, { path: ROUTE_PATTERNS.invite, initialEntry: paths.invite(TOKEN), extraRoutes });

    expect(await screen.findByRole("heading", { level: 1, name: title })).toBeInTheDocument();
    expect(screen.getByText(text)).toBeInTheDocument();
    expect(screen.queryByRole("link", { name: "Criar conta e aceitar" })).not.toBeInTheDocument();
    await waitFor(() => expect(sessionStorage.getItem(PENDING_INVITE_STORAGE_KEY)).toBeNull());
    expect(await axe(view.container)).toHaveNoViolations();
  });

  it("convite inexistente (404)", async () => {
    mockFetch([{ method: "GET", url: `/api/invitations/${TOKEN}`, response: errorResponse(404, "Convite não encontrado.") }]);
    renderRoute(<InvitePage />, { path: ROUTE_PATTERNS.invite, initialEntry: paths.invite(TOKEN), extraRoutes });

    expect(await screen.findByRole("heading", { level: 1, name: "Convite não encontrado" })).toBeInTheDocument();
  });

  it("depois de criar a conta com convite pendente, aceita sozinho e abre o ponto da empresa", async () => {
    sessionStorage.setItem(PENDING_INVITE_STORAGE_KEY, TOKEN);
    let accepted = false;
    const api = mockFetch([
      { method: "GET", url: `/api/invitations/${TOKEN}`, response: jsonResponse(publicInfo()) },
      {
        method: "POST",
        url: "/api/auth/register",
        response: jsonResponse(
          {
            token: "jwt",
            expiresAt: new Date(Date.now() + 3_600_000).toISOString(),
            isNewUser: true,
            user: { ...TEST_USER, name: "João Lima", email: "joao@ex.com" },
          },
          { status: 201 },
        ),
      },
      {
        method: "POST",
        url: `/api/invitations/${TOKEN}/accept`,
        response: () => {
          accepted = true;
          return jsonResponse(companySummary({ isOwner: false, positionName: "Atendente" }));
        },
      },
      ...companyRoutes(() => (accepted ? [companySummary({ isOwner: false })] : [])),
    ]);
    // Feature 007: o cadastro (passo 1 do assistente) em modo convite leva o token junto
    renderRoute(<StepAccount />, {
      path: ROUTE_PATTERNS.signup,
      extraRoutes: [
        { path: ROUTE_PATTERNS.invite, element: <InvitePage /> },
        { path: ROUTE_PATTERNS.app, element: <p>Tela de ponto</p> },
      ],
    });
    const user = userEvent.setup();

    await user.type(screen.getByLabelText("Nome"), "João Lima");
    await user.type(screen.getByLabelText("Email"), "joao@ex.com");
    await user.type(screen.getByLabelText("Senha"), "senha-forte-123");
    await user.type(screen.getByLabelText("Confirme a senha"), "senha-forte-123");
    await user.click(screen.getByRole("button", { name: "Criar conta e aceitar" }));

    expect(await screen.findByText("Tela de ponto")).toBeInTheDocument();
    expect(api.requestsTo("/api/auth/register", "POST")[0]?.body).toMatchObject({ invitationToken: TOKEN });
    expect(api.requestsTo(`/api/invitations/${TOKEN}/accept`, "POST")).toHaveLength(1);
    expect(sessionStorage.getItem(PENDING_INVITE_STORAGE_KEY)).toBeNull();
    expect(JSON.parse(localStorage.getItem("pontua:company") ?? "null")).toEqual({ userId: 7, companyId: 3 });
    expect(await screen.findByText("Bem-vindo à Padaria Sol. Você já pode registrar o ponto.")).toBeInTheDocument();
  });

  it("409 (já é membro): informa e abre a empresa do convite", async () => {
    seedSession();
    sessionStorage.setItem(PENDING_INVITE_STORAGE_KEY, TOKEN);
    const api = mockFetch([
      { method: "GET", url: `/api/invitations/${TOKEN}`, response: jsonResponse(publicInfo()) },
      {
        method: "POST",
        url: `/api/invitations/${TOKEN}/accept`,
        response: errorResponse(409, "Você já é membro ativo desta empresa."),
      },
      { method: "GET", url: "/api/companies/4", response: jsonResponse(companyInfo({ companyId: 4, name: "Café Lua" })) },
      { method: "GET", url: "/api/companies/4/members/me", response: jsonResponse(memberInfo()) },
      ...companyRoutes(() => [companySummary({ companyId: 4, name: "Café Lua" }), companySummary()]),
    ]);
    localStorage.setItem("pontua:company", JSON.stringify({ userId: 7, companyId: 4 }));
    renderRoute(<InvitePage />, { path: ROUTE_PATTERNS.invite, initialEntry: paths.invite(TOKEN), extraRoutes });

    expect(await screen.findByText("Tela de ponto")).toBeInTheDocument();
    expect(api.requestsTo(`/api/invitations/${TOKEN}/accept`, "POST")).toHaveLength(1);
    expect(await screen.findByText("Você já faz parte de Padaria Sol.")).toBeInTheDocument();
    await waitFor(() =>
      expect(JSON.parse(localStorage.getItem("pontua:company") ?? "null")).toEqual({ userId: 7, companyId: 3 }),
    );
    expect(sessionStorage.getItem(PENDING_INVITE_STORAGE_KEY)).toBeNull();
  });

  it("com sessão e sem convite pendente, pede confirmação antes de aceitar", async () => {
    seedSession();
    const api = mockFetch([
      { method: "GET", url: `/api/invitations/${TOKEN}`, response: jsonResponse(publicInfo()) },
      {
        method: "POST",
        url: `/api/invitations/${TOKEN}/accept`,
        response: errorResponse(422, "Este convite expirou. Peça um novo link ao responsável pela empresa."),
      },
      ...companyRoutes(() => []),
    ]);
    renderRoute(<InvitePage />, { path: ROUTE_PATTERNS.invite, initialEntry: paths.invite(TOKEN), extraRoutes });

    const button = await screen.findByRole("button", { name: "Aceitar convite" });
    expect(screen.getByText("Você está entrando como ana@ex.com.")).toBeInTheDocument();
    expect(api.requestsTo(`/api/invitations/${TOKEN}/accept`, "POST")).toHaveLength(0);

    // Expirou entre abrir e aceitar: a tela passa a mostrar o estado atual
    api.use({ method: "GET", url: `/api/invitations/${TOKEN}`, response: jsonResponse(publicInfo({ status: "expired" })) });
    await userEvent.setup().click(button);
    expect(await screen.findByRole("heading", { level: 1, name: "Este convite expirou" })).toBeInTheDocument();
  });

  it("'Criar conta e aceitar' abre o cadastro em modo convite com a sugestão do email, sem violações", async () => {
    mockFetch([
      { method: "GET", url: `/api/invitations/${TOKEN}`, response: jsonResponse(publicInfo({ inviteeEmailHint: "b***@ex.com" })) },
    ]);
    const view = renderRoute(<InvitePage />, {
      path: ROUTE_PATTERNS.invite,
      initialEntry: paths.invite(TOKEN),
      extraRoutes: [{ path: ROUTE_PATTERNS.signup, element: <StepAccount /> }],
    });

    await userEvent.setup().click(await screen.findByRole("link", { name: "Criar conta e aceitar" }));

    expect(await screen.findByRole("heading", { level: 1, name: "Crie sua conta para aceitar" })).toBeInTheDocument();
    expect(screen.getByTestId("location")).toHaveTextContent(`/signup?invite=${TOKEN}`);
    await waitFor(() =>
      expect(screen.getByLabelText("Email")).toHaveAccessibleDescription(
        "O convite foi enviado para b***@ex.com. Use esse email para entrar direto, sem código.",
      ),
    );
    expect(screen.getByText("Você foi convidado para Padaria Sol como Atendente")).toBeInTheDocument();
    expect(await axe(view.container)).toHaveNoViolations();
  });

  it("aceite que valida o email devolve `auth`: aplica o token novo antes de abrir a empresa", async () => {
    // Conta criada com o email do convite ainda com a restrição no token antigo
    seedSession({ emailVerified: false, emailVerificationRequired: true });
    sessionStorage.setItem(PENDING_INVITE_STORAGE_KEY, TOKEN);
    let accepted = false;
    const api = mockFetch([
      { method: "GET", url: `/api/invitations/${TOKEN}`, response: jsonResponse(publicInfo()) },
      {
        method: "POST",
        url: `/api/invitations/${TOKEN}/accept`,
        response: () => {
          accepted = true;
          return jsonResponse({
            ...companySummary({ isOwner: false, positionName: "Atendente" }),
            auth: {
              token: "token-validado",
              expiresAt: new Date(Date.now() + 3_600_000).toISOString(),
              isNewUser: false,
              user: { ...TEST_USER, emailVerified: true, emailVerificationRequired: true },
            },
          });
        },
      },
      ...companyRoutes(() => (accepted ? [companySummary({ isOwner: false })] : [])),
    ]);
    renderRoute(<InvitePage />, { path: ROUTE_PATTERNS.invite, initialEntry: paths.invite(TOKEN), extraRoutes });

    expect(await screen.findByText("Tela de ponto")).toBeInTheDocument();
    const stored = JSON.parse(localStorage.getItem("pontua:auth") ?? "{}") as {
      token?: string;
      user?: { emailVerified?: boolean };
    };
    expect(stored.token).toBe("token-validado");
    expect(stored.user?.emailVerified).toBe(true);
    // A empresa é aberta (`selectCompany` depois do aceite) já com o token novo
    await waitFor(() => expect(api.requestsTo("/api/companies/3", "GET").length).toBeGreaterThan(0));
    expect(api.requestsTo("/api/companies/3", "GET").at(-1)?.headers.get("Authorization")).toBe("Bearer token-validado");
    expect(api.requestsTo(`/api/invitations/${TOKEN}/accept`, "POST")[0]?.headers.get("Authorization")).toBe(
      "Bearer token-de-teste",
    );
  });

  it("convite esgotado (used) explica que já foi usado por todos, sem violações", async () => {
    sessionStorage.setItem(PENDING_INVITE_STORAGE_KEY, TOKEN);
    mockFetch([{ method: "GET", url: `/api/invitations/${TOKEN}`, response: jsonResponse(publicInfo({ status: "used" })) }]);
    const view = renderRoute(<InvitePage />, { path: ROUTE_PATTERNS.invite, initialEntry: paths.invite(TOKEN), extraRoutes });

    expect(await screen.findByRole("heading", { level: 1, name: "Este convite já foi usado" })).toBeInTheDocument();
    expect(screen.getByText(/já foi usado por todas as pessoas previstas\. Peça um novo link/)).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Aceitar convite" })).not.toBeInTheDocument();
    await waitFor(() => expect(sessionStorage.getItem(PENDING_INVITE_STORAGE_KEY)).toBeNull());
    expect(await axe(view.container)).toHaveNoViolations();
  });

  it("aceite recusado por limite do plano mostra a mensagem do convidado, sem link de upgrade", async () => {
    seedSession();
    const message = "Esta empresa atingiu o limite de colaboradores do plano. Fale com o responsável da empresa.";
    mockFetch([
      { method: "GET", url: `/api/invitations/${TOKEN}`, response: jsonResponse(publicInfo({ expiresAt: "2026-12-09T15:00:00Z" })) },
      { method: "POST", url: `/api/invitations/${TOKEN}/accept`, response: codedErrorResponse(422, message, "plan_limit_members") },
      ...companyRoutes(() => []),
    ]);
    const view = renderRoute(<InvitePage />, { path: ROUTE_PATTERNS.invite, initialEntry: paths.invite(TOKEN), extraRoutes });

    await userEvent.setup().click(await screen.findByRole("button", { name: "Aceitar convite" }));

    expect(await screen.findByRole("heading", { level: 1, name: "Não foi possível entrar na Padaria Sol" })).toBeInTheDocument();
    expect(screen.getByText(message)).toBeInTheDocument();
    expect(screen.getByText("O convite continua valendo até 09/12/2026.")).toBeInTheDocument();
    expect(screen.queryByRole("link", { name: "Fazer upgrade" })).not.toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Ir para o Pontua" })).toBeInTheDocument();
    expect(await axe(view.container)).toHaveNoViolations();
  });
});
