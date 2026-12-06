import { render, screen, waitFor } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { AppRoutes } from "../App";
import { jsonResponse, mockFetch } from "../test/fetchMock";
import type { MockRoute } from "../test/fetchMock";
import { AppProviders, LocationDisplay, TEST_USER, UNVERIFIED_USER, seedSession } from "../test/renderWithProviders";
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

describe("Guardas do assistente de cadastro (contracts/ui-routes.md, feature 007)", () => {
  it("email não validado: qualquer rota interna leva a /cadastro/verificar", async () => {
    renderApp("/historico", UNVERIFIED_USER);

    expect(await screen.findByRole("heading", { level: 1, name: "Confirme seu email" })).toBeInTheDocument();
    expect(location()).toHaveTextContent(/^\/cadastro\/verificar$/);
  });

  it("email não validado não pula para a empresa", async () => {
    renderApp("/cadastro/empresa", UNVERIFIED_USER);

    await waitFor(() => expect(location()).toHaveTextContent(/^\/cadastro\/verificar$/));
  });

  it.each(["/bem-vindo", "/empresas/nova", "/"])(
    "assistente pendente no passo da empresa: %s leva a /cadastro/empresa",
    async (path) => {
      renderApp(path, COMPANY_STEP_USER);

      expect(await screen.findByRole("heading", { level: 1, name: "Dados da empresa" })).toBeInTheDocument();
      expect(location()).toHaveTextContent(/^\/cadastro\/empresa$/);
    },
  );

  it("email já validado não volta ao passo 2", async () => {
    renderApp("/cadastro/verificar", COMPANY_STEP_USER);

    await waitFor(() => expect(location()).toHaveTextContent(/^\/cadastro\/empresa$/));
  });

  it("com a empresa criada, retoma no plano e não volta à empresa", async () => {
    renderApp("/cadastro/empresa", PLAN_STEP_USER, [
      ...companyRoutes(),
      { method: "GET", url: "/api/companies/3/plan", response: jsonResponse(newCompanyOverview()) },
    ]);

    expect(await screen.findByRole("heading", { level: 1, name: "Escolha o plano" })).toBeInTheDocument();
    expect(location()).toHaveTextContent(/^\/cadastro\/plano$/);
  });

  it("passos 4–6 são navegáveis entre si", async () => {
    renderApp("/cadastro/concluir", PLAN_STEP_USER, companyRoutes());

    expect(await screen.findByRole("heading", { level: 1, name: "Tudo pronto" })).toBeInTheDocument();
    expect(location()).toHaveTextContent(/^\/cadastro\/concluir$/);
  });

  it("assistente encerrado: as rotas do assistente levam ao app", async () => {
    renderApp("/cadastro/plano", TEST_USER);

    await waitFor(() => expect(location()).toHaveTextContent(/^\/bem-vindo$/));
  });

  it("sem sessão: os passos 2–6 levam à entrada", async () => {
    renderApp("/cadastro/plano", null);

    await waitFor(() => expect(location()).toHaveTextContent(/^\/entrar$/));
  });

  it("volta do Asaas (§18.4) com o assistente pendente: /pagamento/retorno não leva ao passo pendente", async () => {
    renderApp("/pagamento/retorno", PLAN_STEP_USER, companyRoutes());

    // Sem registro local: estado "sem informação", com a saída de volta ao cadastro
    expect(await screen.findByRole("heading", { level: 1, name: "Não encontramos este pagamento" })).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Voltar ao cadastro" })).toHaveAttribute("href", "/cadastro/pagamento");
    expect(location()).toHaveTextContent(/^\/pagamento\/retorno$/);
  });

  it("volta do Asaas com o assistente encerrado também abre a página", async () => {
    renderApp("/pagamento/retorno", TEST_USER, companyRoutes());

    expect(await screen.findByRole("heading", { level: 1, name: "Não encontramos este pagamento" })).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Ver meu plano" })).toHaveAttribute("href", "/empresa/plano");
  });

  it("volta do Asaas antes de criar a empresa: segue a guarda do passo pendente", async () => {
    renderApp("/pagamento/retorno", COMPANY_STEP_USER);

    await waitFor(() => expect(location()).toHaveTextContent(/^\/cadastro\/empresa$/));
  });

  it("volta do Asaas sem sessão: vai para a entrada", async () => {
    renderApp("/pagamento/retorno", null);

    await waitFor(() => expect(location()).toHaveTextContent(/^\/entrar$/));
  });

  it("sem sessão: /cadastro abre o passo 1", async () => {
    renderApp("/cadastro", null);

    expect(await screen.findByRole("heading", { level: 1, name: "Crie sua conta" })).toBeInTheDocument();
  });
});
