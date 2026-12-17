import { render, screen, within } from "@testing-library/react";
import { axe } from "vitest-axe";
import App from "./App";
import { jsonResponse, mockFetch } from "./test/fetchMock";
import {
  AppProviders,
  companyInfo,
  companySummary,
  memberInfo,
  myAccessInfo,
  seedSession,
} from "./test/renderWithProviders";
import { setMatchMedia } from "./test/matchMedia";
import { paths } from "./routes/paths";
import type { HoursSummary } from "./types/summary";

const emptySummary: HoursSummary = {
  start: "2026-11-23",
  end: "2026-11-29",
  totals: { workedMinutes: 0, expectedMinutes: 0, balanceMinutes: 0, pendingPunches: 0 },
  weeks: [],
  days: [],
};

const renderApp = (path: string) => {
  window.history.replaceState({}, "", path);
  return render(
    <AppProviders>
      <App withUpdatePrompt={false} />
    </AppProviders>,
  );
};

describe("App (rotas e guards)", () => {
  afterEach(() => {
    window.history.replaceState({}, "", "/");
  });

  it("sem sessão, leva para /login", async () => {
    const { container } = renderApp(paths.history());

    expect(await screen.findByRole("heading", { level: 1, name: "Entrar" })).toBeInTheDocument();
    expect(window.location.pathname).toBe(paths.login());
    expect(await axe(container)).toHaveNoViolations();
  });

  it("sem sessão, / mostra a landing pública no navegador", async () => {
    const { container } = renderApp("/");

    expect(
      await screen.findByRole("heading", { level: 1, name: "Registre o ponto em dois toques, até sem internet." }),
    ).toBeInTheDocument();
    expect(window.location.pathname).toBe("/");
    expect(screen.getAllByRole("link", { name: "Entrar" })[0]).toHaveAttribute("href", paths.login());
    expect(await axe(container)).toHaveNoViolations();
  });

  it("sem sessão no PWA instalado (standalone), / leva para /login", async () => {
    setMatchMedia((query) => query === "(display-mode: standalone)");

    renderApp("/");

    expect(await screen.findByRole("heading", { level: 1, name: "Entrar" })).toBeInTheDocument();
    expect(window.location.pathname).toBe(paths.login());
    expect(screen.queryByRole("heading", { name: /Registre o ponto/ })).not.toBeInTheDocument();
  });

  it("sem sessão no iOS instalado (navigator.standalone), / leva para /login", async () => {
    Object.defineProperty(navigator, "standalone", { configurable: true, value: true });
    try {
      renderApp("/");
      expect(await screen.findByRole("heading", { level: 1, name: "Entrar" })).toBeInTheDocument();
      expect(window.location.pathname).toBe(paths.login());
    } finally {
      Reflect.deleteProperty(navigator, "standalone");
    }
  });

  it("com sessão no navegador, / mostra a landing com \"Abrir o app\" (feature 010, FR-001)", async () => {
    seedSession();
    mockFetch([{ url: "/api/companies", response: jsonResponse([]) }]);

    const { container } = renderApp("/");

    expect(
      await screen.findByRole("heading", { level: 1, name: "Registre o ponto em dois toques, até sem internet." }),
    ).toBeInTheDocument();
    expect(window.location.pathname).toBe("/");
    const openApp = screen.getAllByRole("link", { name: "Abrir o app" });
    expect(openApp.length).toBeGreaterThan(0);
    openApp.forEach((link) => expect(link).toHaveAttribute("href", paths.app()));
    expect(screen.queryByRole("link", { name: "Entrar" })).not.toBeInTheDocument();
    // "Criar conta" sai só do cabeçalho (§21.2)
    expect(within(screen.getByRole("navigation", { name: "Principal" })).queryByRole("link", { name: "Criar conta" })).not.toBeInTheDocument();
    expect(screen.getAllByRole("link", { name: "Pontua — início do app" })[0]).toHaveAttribute("href", paths.app());
    expect(await axe(container)).toHaveNoViolations();
  });

  it("com sessão no PWA instalado (standalone), / leva para /app", async () => {
    setMatchMedia((query) => query === "(display-mode: standalone)");
    seedSession();
    mockFetch([{ url: "/api/companies", response: jsonResponse([]) }]);

    renderApp("/");

    // Sem empresa, `/app` segue para as boas-vindas
    expect(await screen.findByRole("heading", { level: 1, name: "Olá, Ana" })).toBeInTheDocument();
    expect(window.location.pathname).toBe(paths.welcome());
  });

  it("sem empresa, leva para /welcome", async () => {
    seedSession();
    mockFetch([{ url: "/api/companies", response: jsonResponse([]) }]);

    const { container } = renderApp(paths.app());

    expect(await screen.findByRole("heading", { level: 1, name: "Olá, Ana" })).toBeInTheDocument();
    expect(window.location.pathname).toBe(paths.welcome());
    // BareLayout: logomarca-link com sessão → `/app` (feature 010, FR-005)
    expect(screen.getByRole("link", { name: "Pontua — início do app" })).toHaveAttribute("href", paths.app());
    expect(await axe(container)).toHaveNoViolations();
  });

  it("com empresa, mostra a casca com o nome da empresa ativa sempre visível", async () => {
    seedSession();
    mockFetch([
      { url: "/api/companies", response: jsonResponse([companySummary(), companySummary({ companyId: 4, name: "Café Lua", isOwner: false })]) },
      { url: "/api/companies/3", response: jsonResponse(companyInfo()) },
      { url: "/api/companies/3/members/me", response: jsonResponse(memberInfo()) },
      { url: "/api/companies/3/punches/me", response: jsonResponse([]) },
      { url: "/api/companies/3/summary/me", response: jsonResponse(emptySummary) },
      { url: "/api/companies/3/teams/overview", response: jsonResponse([]) },
      {
        url: "/api/companies/3/approvals",
        response: jsonResponse([
          {
            date: "2026-11-24",
            members: [
              {
                memberId: 15,
                name: "João Lima",
                position: "Atendente",
                situation: "pending",
                isWorkDay: true,
                punches: [{ punchId: 1, status: "pending" }, { punchId: 2, status: "pending" }, { punchId: 3, status: "valid" }],
              },
            ],
          },
        ]),
      },
    ]);

    const { container } = renderApp(paths.app());

    // Responsável que registra ponto: tela principal com abas, `h1` "Início" e destino "Início" (§12.1)
    expect(await screen.findByRole("heading", { level: 1, name: "Início" })).toBeInTheDocument();
    expect(window.location.pathname).toBe(paths.app());
    expect(screen.queryByRole("heading", { name: /Registre o ponto/ })).not.toBeInTheDocument();
    expect(screen.getByRole("tab", { name: "Meu ponto" })).toHaveAttribute("aria-selected", "true");
    expect(screen.getAllByRole("link", { name: "Início" }).length).toBeGreaterThan(0);
    // Logomarca-link do AppShell/SideNav (feature 010, FR-005): com sessão vai ao início do app
    const brandLinks = screen.getAllByRole("link", { name: "Pontua — início do app" });
    expect(brandLinks.length).toBeGreaterThan(0);
    brandLinks.forEach((link) => {
      expect(link).toHaveAttribute("href", paths.app());
      expect(link).toHaveAttribute("aria-current", "page");
    });
    // Nome acessível = texto visível + complemento no fim, sem `aria-label` (WCAG 2.5.3, I-06)
    const switchers = screen.getAllByRole("button", { name: "Padaria Sol Responsável, trocar de empresa" });
    expect(switchers.length).toBeGreaterThan(0);
    switchers.forEach((element) => expect(element).not.toHaveAttribute("aria-label"));
    // Contador de pendências com texto acessível (últimos 31 dias): rótulo visível primeiro
    const approvals = await screen.findAllByRole("link", { name: "Aprovações, 2 pendências" });
    expect(approvals.length).toBeGreaterThan(0);
    approvals.forEach((element) => expect(element).not.toHaveAttribute("aria-label"));
    expect(await axe(container)).toHaveNoViolations();
  });

  it("membro comum não vê Aprovações e é barrado na rota do responsável", async () => {
    seedSession();
    const api = mockFetch([
      { url: "/api/companies", response: jsonResponse([companySummary({ isOwner: false })]) },
      {
        url: "/api/companies/3",
        response: jsonResponse(companyInfo({ myAccess: myAccessInfo({ isOwner: false }) })),
      },
      { url: "/api/companies/3/members/me", response: jsonResponse(memberInfo({ isOwner: false })) },
      { url: "/api/companies/3/punches/me", response: jsonResponse([]) },
      { url: "/api/companies/3/summary/me", response: jsonResponse(emptySummary) },
    ]);

    renderApp(paths.positions());

    expect(await screen.findByRole("heading", { level: 1, name: "Ponto" })).toBeInTheDocument();
    expect(window.location.pathname).toBe(paths.app());
    // Membro comum: sem abas, primeiro destino continua "Ponto"
    expect(screen.queryByRole("tablist")).not.toBeInTheDocument();
    expect(screen.getAllByRole("link", { name: "Ponto" }).length).toBeGreaterThan(0);
    expect(screen.queryByRole("link", { name: "Aprovações" })).not.toBeInTheDocument();
    expect(await screen.findByText("Você não tem acesso a esta área.")).toBeInTheDocument();
    // Quem não aprova não busca o contador
    expect(api.requestsTo("/api/companies/3/approvals")).toHaveLength(0);
  });

  it("lembra a última empresa usada", async () => {
    seedSession();
    localStorage.setItem("pontua:company", JSON.stringify({ userId: 7, companyId: 4 }));
    mockFetch([
      { url: "/api/companies", response: jsonResponse([companySummary(), companySummary({ companyId: 4, name: "Café Lua" })]) },
      { url: "/api/companies/4", response: jsonResponse(companyInfo({ companyId: 4, name: "Café Lua" })) },
      { url: "/api/companies/4/members/me", response: jsonResponse(memberInfo()) },
      { url: "/api/companies/4/punches/me", response: jsonResponse([]) },
      { url: "/api/companies/4/summary/me", response: jsonResponse(emptySummary) },
      { url: "/api/companies/4/approvals", response: jsonResponse([]) },
      { url: "/api/companies/4/teams/overview", response: jsonResponse([]) },
    ]);

    renderApp(paths.app());

    expect((await screen.findAllByRole("button", { name: /^Café Lua .*, trocar de empresa$/ })).length).toBeGreaterThan(0);
  });
});
