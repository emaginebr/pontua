import { screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import StepCompany from "../StepCompany";
import { AUTH_STORAGE_KEY, PENDING_INVITE_STORAGE_KEY } from "../../../Services/authSession";
import { emptyResponse, errorResponse, jsonResponse, mockFetch } from "../../../test/fetchMock";
import type { MockRoute } from "../../../test/fetchMock";
import { axeInAct, renderRouteReady, seedSession } from "../../../test/renderWithProviders";
import { COMPANY_STEP_USER, NEW_COMPANY, PLAN_STEP_USER, companyRoutes } from "../../../test/signupFixtures";
import { readPlanIntent, savePlanIntent } from "../../../utils/planIntent";
import { ROUTE_PATTERNS, paths } from "../../../routes/paths";

const TOKEN = "k7Qm2xR9vLp4abcdEFGH_ijkl-mnop";

const setup = async (routes: MockRoute[] = []) => {
  seedSession(COMPANY_STEP_USER);
  const api = mockFetch([...routes, { method: "GET", url: "/api/companies", response: jsonResponse([]) }]);
  const view = await renderRouteReady(<StepCompany />, {
    path: ROUTE_PATTERNS.signupCompany,
    extraRoutes: [
      { path: ROUTE_PATTERNS.signupPlan, element: <p>Passo 4</p> },
      { path: ROUTE_PATTERNS.invite, element: <p>Tela do convite</p> },
    ],
  });
  return { api, view, user: userEvent.setup() };
};

const invite = (status: "active" | "expired" | "revoked" | "used" = "active") => ({
  companyName: "Café Lua",
  positionName: "Atendente",
  status,
  expiresAt: "2026-12-10T15:00:00Z",
});

const openInvite = async (user: ReturnType<typeof userEvent.setup>) => {
  const trigger = screen.getByRole("button", { name: "Tenho um convite" });
  expect(trigger).toHaveAttribute("aria-expanded", "false");
  await user.click(trigger);
  expect(trigger).toHaveAttribute("aria-expanded", "true");
  const field = screen.getByLabelText("Link ou código do convite");
  await waitFor(() => expect(field).toHaveFocus());
  return field;
};

describe("StepCompany — passo 3 do assistente (§17.4)", () => {
  it("formulário da nova empresa no passo 3 de 6, sem violações", async () => {
    const { view } = await setup();

    expect(screen.getByRole("heading", { level: 1, name: "Dados da empresa" })).toBeInTheDocument();
    expect(screen.getByLabelText("Nome da empresa")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Criar empresa e continuar" })).toBeInTheDocument();
    expect(screen.getByText("Passo 3 de 6")).toBeInTheDocument();
    expect(screen.queryByRole("link", { name: "Voltar" })).not.toBeInTheDocument();
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("cria a empresa e segue para o plano, com a escolha da landing vinculada à empresa", async () => {
    savePlanIntent({ plan: "business", period: "yearly" });
    const { api, user } = await setup();
    api.use(
      { method: "POST", url: "/api/companies", response: jsonResponse(NEW_COMPANY, { status: 201 }) },
      { method: "GET", url: "/api/auth/me", response: jsonResponse(PLAN_STEP_USER) },
      ...companyRoutes(),
    );

    await user.type(screen.getByLabelText("Nome da empresa"), "Padaria Sol");
    await user.click(screen.getByRole("button", { name: "Criar empresa e continuar" }));

    expect(await screen.findByText("Passo 4")).toBeInTheDocument();
    expect(api.requestsTo("/api/companies", "POST")[0]?.body).toMatchObject({ name: "Padaria Sol" });
    expect(readPlanIntent()).toMatchObject({ plan: "business", companyId: 3 });
    expect(JSON.parse(localStorage.getItem(AUTH_STORAGE_KEY) ?? "{}")).toMatchObject({
      user: { onboarding: { pending: true, step: "plan", companyId: 3 } },
    });
  });

  it("\"Tenho um convite\" com o link inteiro: confere o convite, encerra o assistente e abre o convite", async () => {
    const { api, user, view } = await setup([
      { method: "GET", url: `/api/invitations/${TOKEN}`, response: jsonResponse(invite()) },
      { method: "POST", url: "/api/auth/onboarding/complete", response: emptyResponse() },
    ]);

    const field = await openInvite(user);
    expect(screen.getByRole("heading", { level: 2, name: "Entrar por um convite" })).toBeInTheDocument();
    expect(await axeInAct(view.container)).toHaveNoViolations();
    await user.type(field, `https://pontua.app/convite/${TOKEN}`);
    await user.click(screen.getByRole("button", { name: "Usar convite" }));

    expect(await screen.findByText("Tela do convite")).toBeInTheDocument();
    expect(screen.getByTestId("location")).toHaveTextContent(paths.invite(TOKEN));
    expect(api.requestsTo("/api/auth/onboarding/complete", "POST")).toHaveLength(1);
    expect(sessionStorage.getItem(PENDING_INVITE_STORAGE_KEY)).toBe(TOKEN);
  });

  it("aceita também só o código do convite", async () => {
    const { user } = await setup([
      { method: "GET", url: `/api/invitations/${TOKEN}`, response: jsonResponse(invite()) },
      { method: "POST", url: "/api/auth/onboarding/complete", response: emptyResponse() },
    ]);

    await user.type(await openInvite(user), TOKEN);
    await user.click(screen.getByRole("button", { name: "Usar convite" }));

    expect(await screen.findByText("Tela do convite")).toBeInTheDocument();
  });

  it("link que não é de convite: erro de formato, sem chamar a API", async () => {
    const { api, user } = await setup();

    await user.type(await openInvite(user), "https://pontua.app/empresa");
    await user.click(screen.getByRole("button", { name: "Usar convite" }));

    expect(screen.getByLabelText("Link ou código do convite")).toHaveAccessibleDescription(
      "Cole o link inteiro, como pontua.app/invite/k7Qm2xR9vLp4, ou só o código. Não reconhecemos este link. Confira se copiou o link inteiro.",
    );
    expect(api.requests.filter((request) => request.path.startsWith("/api/invitations"))).toHaveLength(0);
  });

  it("convite expirado: avisa e a pessoa continua no passo 3", async () => {
    const { api, user } = await setup([
      { method: "GET", url: `/api/invitations/${TOKEN}`, response: jsonResponse(invite("expired")) },
    ]);

    await user.type(await openInvite(user), TOKEN);
    await user.click(screen.getByRole("button", { name: "Usar convite" }));

    expect(
      await screen.findByText(
        "Este convite não vale mais. Peça um novo link a quem convidou você ou crie sua empresa acima.",
      ),
    ).toBeInTheDocument();
    expect(screen.getByTestId("location")).toHaveTextContent(paths.signupCompany());
    expect(api.requestsTo("/api/auth/onboarding/complete")).toHaveLength(0);
  });

  it("convite inexistente (404): mesmo aviso", async () => {
    const { user } = await setup([
      { method: "GET", url: `/api/invitations/${TOKEN}`, response: errorResponse(404, "Convite não encontrado.") },
    ]);

    await user.type(await openInvite(user), TOKEN);
    await user.click(screen.getByRole("button", { name: "Usar convite" }));

    expect(
      await screen.findByText(
        "Este convite não vale mais. Peça um novo link a quem convidou você ou crie sua empresa acima.",
      ),
    ).toBeInTheDocument();
  });
});
