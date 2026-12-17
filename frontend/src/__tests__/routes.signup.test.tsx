import { render, screen, waitFor } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { AppRoutes } from "../App";
import { jsonResponse, mockFetch } from "../test/fetchMock";
import type { MockRoute } from "../test/fetchMock";
import { AppProviders, LocationDisplay, TEST_USER, UNVERIFIED_USER, seedSession } from "../test/renderWithProviders";
import { paths } from "../routes/paths";
import { COMPANY_STEP_USER, PLAN_STEP_USER, companyRoutes, newCompanyOverview } from "../test/signupFixtures";
import type { UserInfo } from "../types/auth";

/** App inteiro (rotas e guardas reais) numa rota inicial. */
const renderApp = (path: string, user: UserInfo | null, routes: MockRoute[] = []) => {
  if (user) seedSession(user);
  mockFetch([...routes, { method: "GET", url: "/api/companies", response: jsonResponse([]) }]);
  return render(
    <AppProviders>
      <MemoryRouter initialEntries={[path]}>
        <AppRoutes />
        <LocationDisplay />
      </MemoryRouter>
    </AppProviders>,
  );
};

const location = () => screen.getByTestId("location");

/** A rota atual é exatamente `path` (caminho + query). */
const expectLocation = (path: string) => expect(location().textContent).toBe(path);

describe("Guardas do assistente de cadastro (contracts/ui-routes.md, feature 007)", () => {
  it("email não validado: qualquer rota interna leva a /signup/verify", async () => {
    renderApp(paths.history(), UNVERIFIED_USER);

    expect(await screen.findByRole("heading", { level: 1, name: "Confirme seu email" })).toBeInTheDocument();
    expectLocation(paths.signupVerify());
  });

  it("email não validado não pula para a empresa", async () => {
    renderApp(paths.signupCompany(), UNVERIFIED_USER);

    await waitFor(() => expectLocation(paths.signupVerify()));
  });

  // A raiz no navegador mostra a landing com sessão (feature 010, FR-001); o guarda age ao abrir o app
  it.each([paths.welcome(), paths.companyNew(), paths.app()])(
    "assistente pendente no passo da empresa: %s leva a /signup/company",
    async (path) => {
      renderApp(path, COMPANY_STEP_USER);

      expect(await screen.findByRole("heading", { level: 1, name: "Dados da empresa" })).toBeInTheDocument();
      expectLocation(paths.signupCompany());
    },
  );

  it("email já validado não volta ao passo 2", async () => {
    renderApp(paths.signupVerify(), COMPANY_STEP_USER);

    await waitFor(() => expectLocation(paths.signupCompany()));
  });

  it("com a empresa criada, retoma no plano e não volta à empresa", async () => {
    renderApp(paths.signupCompany(), PLAN_STEP_USER, [
      ...companyRoutes(),
      { method: "GET", url: "/api/companies/3/plan", response: jsonResponse(newCompanyOverview()) },
    ]);

    expect(await screen.findByRole("heading", { level: 1, name: "Escolha o plano" })).toBeInTheDocument();
    expectLocation(paths.signupPlan());
  });

  it("passos 4–6 são navegáveis entre si", async () => {
    renderApp(paths.signupDone(), PLAN_STEP_USER, companyRoutes());

    expect(await screen.findByRole("heading", { level: 1, name: "Tudo pronto" })).toBeInTheDocument();
    expectLocation(paths.signupDone());
  });

  it("assistente encerrado: as rotas do assistente levam ao app", async () => {
    renderApp(paths.signupPlan(), TEST_USER);

    await waitFor(() => expectLocation(paths.welcome()));
  });

  it("sem sessão: os passos 2–6 levam à entrada", async () => {
    renderApp(paths.signupPlan(), null);

    await waitFor(() => expectLocation(paths.login()));
  });

  // 008 (T026) / 009: o pagamento é todo no Pontua; o antigo link de retorno equivale a
  // `/company/plan` (o redirecionamento dos endereços antigos é a US2) e segue as guardas dessa rota
  it("/company/plan com o assistente pendente: vai ao passo pendente", async () => {
    renderApp(paths.plan(), PLAN_STEP_USER, [
      ...companyRoutes(),
      { method: "GET", url: "/api/companies/3/plan", response: jsonResponse(newCompanyOverview()) },
    ]);

    await waitFor(() => expectLocation(paths.signupPlan()));
  });

  it("/company/plan sem empresa: segue a guarda da empresa (boas-vindas)", async () => {
    renderApp(paths.plan(), TEST_USER);

    await waitFor(() => expectLocation(paths.welcome()));
  });

  it("/company/plan antes de criar a empresa: segue a guarda do passo pendente", async () => {
    renderApp(paths.plan(), COMPANY_STEP_USER);

    await waitFor(() => expectLocation(paths.signupCompany()));
  });

  it("/company/plan sem sessão: vai para a entrada", async () => {
    renderApp(paths.plan(), null);

    await waitFor(() => expectLocation(paths.login()));
  });

  it("sem sessão: /signup abre o passo 1", async () => {
    renderApp(paths.signup(), null);

    expect(await screen.findByRole("heading", { level: 1, name: "Crie sua conta" })).toBeInTheDocument();
  });
});
