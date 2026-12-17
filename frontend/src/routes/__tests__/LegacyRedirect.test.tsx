import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter, Route, Routes, useLocation, useNavigate } from "react-router-dom";
import type { ComponentProps } from "react";
import { AppRoutes } from "../../App";
import { LandingUnavailable, RootRoute } from "../../components/RouteGuards";
import { jsonResponse, mockFetch } from "../../test/fetchMock";
import { AppProviders, seedSession } from "../../test/renderWithProviders";

/** Endereço completo (caminho, query, fragmento) e `state` atuais, e um "voltar". */
const Probe = () => {
  const location = useLocation();
  const navigate = useNavigate();
  return (
    <>
      <span hidden data-testid="where">{`${location.pathname}${location.search}${location.hash}`}</span>
      <span hidden data-testid="state">{JSON.stringify(location.state ?? null)}</span>
      <button type="button" onClick={() => navigate(-1)}>
        voltar-teste
      </button>
    </>
  );
};

type InitialEntries = NonNullable<ComponentProps<typeof MemoryRouter>["initialEntries"]>;

const renderApp = (entries: InitialEntries, withSession = false) => {
  if (withSession) seedSession();
  mockFetch([{ method: "GET", url: "/api/companies", response: jsonResponse([]) }]);
  return render(
    <AppProviders>
      <MemoryRouter initialEntries={entries} initialIndex={entries.length - 1}>
        <AppRoutes />
        <Probe />
      </MemoryRouter>
    </AppProviders>,
  );
};

const where = () => screen.getByTestId("where");
const state = () => JSON.parse(screen.getByTestId("state").textContent ?? "null") as unknown;

describe("LegacyRedirect (contracts/ui-routes.md §2, R-02)", () => {
  it("sem sessão: endereço antigo público vai ao novo, preservando o fragmento", async () => {
    renderApp(["/redefinir-senha#token=abc.123"]);

    await waitFor(() => expect(where()).toHaveTextContent(/^\/reset-password#token=abc\.123$/));
  });

  it("preserva o `state` (ex.: /entrar com `state.from`)", async () => {
    renderApp([{ pathname: "/entrar", state: { from: "/history" } }]);

    expect(await screen.findByRole("heading", { level: 1, name: "Entrar" })).toBeInTheDocument();
    expect(where()).toHaveTextContent(/^\/login$/);
    expect(state()).toEqual({ from: "/history" });
  });

  it("antigo protegido sem sessão → novo → /login com `state.from` novo", async () => {
    renderApp(["/empresa/cargos?situacao=arquivados"]);

    await waitFor(() => expect(where()).toHaveTextContent(/^\/login$/));
    expect(state()).toEqual({ from: "/company/positions?status=archived" });
  });

  it("com sessão: abre o endereço novo e o antigo não fica no histórico (replace)", async () => {
    const user = userEvent.setup();
    renderApp(["/start", "/conta"], true);

    await waitFor(() => expect(where()).toHaveTextContent(/^\/account$/));
    await user.click(screen.getByRole("button", { name: "voltar-teste" }));
    await waitFor(() => expect(where()).toHaveTextContent(/^\/start$/));
  });

  it("caminho antigo sem regra mostra a página não encontrada", async () => {
    renderApp(["/empresa/nada"]);

    expect((await screen.findAllByRole("heading", { name: "Página não encontrada" })).length).toBeGreaterThan(0);
    expect(where()).toHaveTextContent(/^\/empresa\/nada$/);
  });
});

describe("Raiz com parâmetros antigos (R-05)", () => {
  const renderRoot = (entry: string, withSession: boolean) => {
    if (withSession) seedSession();
    mockFetch([{ method: "GET", url: "/api/companies", response: jsonResponse([]) }]);
    return render(
      <AppProviders>
        <MemoryRouter initialEntries={[entry]}>
          <Routes>
            <Route path="/" element={<RootRoute visitorHome={<p>landing</p>} />} />
            <Route path="/app/:tab?" element={<p>app</p>} />
          </Routes>
          <Probe />
        </MemoryRouter>
      </AppProviders>,
    );
  };

  it.each([
    ["/?acao=registrar", "/app?action=punch"],
    ["/?aba=ponto", "/app"],
    ["/?aba=equipes&equipe=3&busca=bia&situacao=com-pendencia&lista=1", "/app/teams?team=3&q=bia&status=pending&list=1"],
  ])("com sessão, %s → %s", async (entry, expected) => {
    renderRoot(entry, true);

    expect(await screen.findByText("app")).toBeInTheDocument();
    expect(where().textContent).toBe(expected);
  });

  it("com sessão e sem parâmetro antigo, a raiz mostra a landing (feature 010, FR-001)", async () => {
    renderRoot("/?utm_source=x", true);

    expect(await screen.findByText("landing")).toBeInTheDocument();
    expect(where().textContent).toBe("/?utm_source=x");
  });

  it("sem sessão no navegador, segue a regra da raiz (landing)", async () => {
    renderRoot("/?acao=registrar", false);

    expect(await screen.findByText("landing")).toBeInTheDocument();
  });
});

describe("Landing indisponível sem conexão (feature 010)", () => {
  const renderUnavailable = (withSession: boolean) => {
    if (withSession) seedSession();
    mockFetch([{ method: "GET", url: "/api/companies", response: jsonResponse([]) }]);
    return render(
      <AppProviders>
        <MemoryRouter initialEntries={["/"]}>
          <Routes>
            <Route path="/" element={<RootRoute visitorHome={<LandingUnavailable />} />} />
            <Route path="/app/:tab?" element={<p>app</p>} />
            <Route path="/login" element={<p>login</p>} />
          </Routes>
          <Probe />
        </MemoryRouter>
      </AppProviders>,
    );
  };

  it("com sessão vai para /app", async () => {
    renderUnavailable(true);

    expect(await screen.findByText("app")).toBeInTheDocument();
    expect(where().textContent).toBe("/app");
  });

  it("sem sessão vai para /login", async () => {
    renderUnavailable(false);

    expect(await screen.findByText("login")).toBeInTheDocument();
    expect(where().textContent).toBe("/login");
  });
});
