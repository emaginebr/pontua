import { render, screen, waitFor } from "@testing-library/react";
import { MemoryRouter, useLocation } from "react-router-dom";
import { AppRoutes } from "../App";
import { Toaster } from "../components/Toaster";
import { paths } from "../routes/paths";
import { errorResponse, jsonResponse, mockFetch } from "../test/fetchMock";
import type { MockRoute } from "../test/fetchMock";
import { setMatchMedia } from "../test/matchMedia";
import {
  AppProviders,
  LocationDisplay,
  companyInfo,
  companySummary,
  memberInfo,
  myAccessInfo,
  seedSession,
} from "../test/renderWithProviders";
import { COMPANY_STEP_USER, newCompanyOverview } from "../test/signupFixtures";
import type { HoursSummary } from "../types/summary";

/**
 * Matriz perfil × rota (feature 009, T005, SC-007; contracts/ui-routes.md §1): com o app real
 * (rotas, guardas e layouts), cada perfil abre a página certa ou é levado ao destino certo —
 * `/login` com `state.from`, `/welcome`, `/app` com o aviso de falta de acesso ou o passo pendente
 * do cadastro. Fora daqui: formulários da US4 e `/app/teams` (abas, US3).
 */

const NO_ACCESS = "Você não tem acesso a esta área.";
const LANDING_H1 = "Registre o ponto em dois toques, até sem internet.";
const TEAM = { teamId: 5, name: "Cozinha" };

const emptySummary: HoursSummary = {
  start: "2026-11-23",
  end: "2026-11-29",
  totals: { workedMinutes: 0, expectedMinutes: 0, balanceMinutes: 0, pendingPunches: 0 },
  weeks: [],
  days: [],
};

/** Demais chamadas (listas, detalhes): erro genérico — as páginas mostram o título mesmo assim. */
const FALLBACK: MockRoute = { url: /./, response: errorResponse(500, "Erro inesperado.") };

/** Empresa 3 com o acesso informado (dados, membro, ponto, resumo, plano e contadores). */
const companyRoutes = (isOwner: boolean, managedTeams = myAccessInfo().managedTeams): MockRoute[] => [
  {
    url: "/api/companies",
    response: jsonResponse([companySummary({ isOwner, managesTeams: managedTeams.length > 0 })]),
  },
  { url: "/api/companies/3", response: jsonResponse(companyInfo({ myAccess: myAccessInfo({ isOwner, managedTeams }) })) },
  { url: "/api/companies/3/members/me", response: jsonResponse(memberInfo({ isOwner, managedTeams })) },
  { url: "/api/companies/3/punches/me", response: jsonResponse([]) },
  { url: "/api/companies/3/summary/me", response: jsonResponse(emptySummary) },
  { url: "/api/companies/3/approvals", response: jsonResponse([]) },
  { url: "/api/companies/3/teams/overview", response: jsonResponse([]) },
  { url: "/api/companies/3/plan", response: jsonResponse(newCompanyOverview({ canManage: isOwner })) },
];

type Profile = "visitante" | "visitante PWA" | "colaborador" | "gestor" | "responsável" | "sem empresa" | "cadastro pendente";

const PROFILES: Record<Profile, () => void> = {
  visitante: () => {
    mockFetch([FALLBACK]);
  },
  "visitante PWA": () => {
    setMatchMedia((query) => query === "(display-mode: standalone)");
    mockFetch([FALLBACK]);
  },
  // Registra ponto, não é responsável e não gerencia equipes
  colaborador: () => {
    seedSession();
    mockFetch([...companyRoutes(false), FALLBACK]);
  },
  // Gerente de uma equipe (supervisor), sem ser responsável
  gestor: () => {
    seedSession();
    mockFetch([...companyRoutes(false, [TEAM]), FALLBACK]);
  },
  "responsável": () => {
    seedSession();
    mockFetch([...companyRoutes(true), FALLBACK]);
  },
  "sem empresa": () => {
    seedSession();
    mockFetch([{ url: "/api/companies", response: jsonResponse([]) }, FALLBACK]);
  },
  // Assistente de cadastro parado no passo da empresa (feature 007)
  "cadastro pendente": () => {
    seedSession(COMPANY_STEP_USER);
    mockFetch([{ url: "/api/companies", response: jsonResponse([]) }, FALLBACK]);
  },
};

/** Resultado esperado: a página no próprio endereço, ou um destino (com `state.from`/aviso). */
type Outcome =
  | { kind: "page"; heading: string }
  | { kind: "redirect"; to: string; heading: string; from?: string; denied?: boolean };

const page = (heading: string): Outcome => ({ kind: "page", heading });
/** Sem sessão: `/login`, com a rota pedida em `state.from` (quando a guarda a leva). */
const toLogin = (from?: string): Outcome => ({ kind: "redirect", to: paths.login(), heading: "Entrar", from });
const toApp = (heading: string, denied = false): Outcome => ({ kind: "redirect", to: paths.app(), heading, denied });
const toWelcome: Outcome = { kind: "redirect", to: paths.welcome(), heading: "Olá, Ana" };
const toSignupStep: Outcome = { kind: "redirect", to: paths.signupCompany(), heading: "Dados da empresa" };

/** Título da tela inicial: só ponto ("Ponto") ou com a visão de equipes ("Início"). */
const HOME = { colaborador: "Ponto", gestor: "Início", "responsável": "Início" } as const;

/** Rota de empresa (comp): visitantes → login; sem empresa → boas-vindas; pendente → passo. */
const companyRoute = (
  path: string,
  outcomes: Pick<Record<Profile, Outcome>, "colaborador" | "gestor" | "responsável">,
): [string, Record<Profile, Outcome>] => [
  path,
  {
    visitante: toLogin(path),
    "visitante PWA": toLogin(path),
    ...outcomes,
    "sem empresa": toWelcome,
    "cadastro pendente": toSignupStep,
  },
];

/** Rota de supervisor (gestor ou responsável): colaborador volta para `/app` com o aviso. */
const supervisorRoute = (path: string, heading: string) =>
  companyRoute(path, { colaborador: toApp(HOME.colaborador, true), gestor: page(heading), "responsável": page(heading) });

/** Rota só do responsável: colaborador e gestor voltam para `/app` com o aviso. */
const ownerRoute = (path: string, heading: string) =>
  companyRoute(path, {
    colaborador: toApp(HOME.colaborador, true),
    gestor: toApp(HOME.gestor, true),
    "responsável": page(heading),
  });

/** Rota de qualquer membro da empresa. */
const memberRoute = (path: string, heading: string) =>
  companyRoute(path, { colaborador: page(heading), gestor: page(heading), "responsável": page(heading) });

/** Rota sem empresa (nocomp/auth): com sessão abre para todos, menos o cadastro pendente. */
const noCompanyRoute = (path: string, heading: string): [string, Record<Profile, Outcome>] => [
  path,
  {
    visitante: toLogin(path),
    "visitante PWA": toLogin(path),
    colaborador: page(heading),
    gestor: page(heading),
    "responsável": page(heading),
    "sem empresa": page(heading),
    "cadastro pendente": toSignupStep,
  },
];

/** Com sessão e assistente encerrado, o destino é a tela inicial (ou as boas-vindas, sem empresa). */
const loggedInHome = {
  colaborador: toApp(HOME.colaborador),
  gestor: toApp(HOME.gestor),
  "responsável": toApp(HOME.responsável),
  "sem empresa": toWelcome,
  "cadastro pendente": toSignupStep,
};

const MATRIX: Array<[string, Record<Profile, Outcome>]> = [
  // Raiz no navegador (feature 010): landing para todos, com ou sem sessão; PWA sem sessão → login
  [
    "/",
    {
      visitante: page(LANDING_H1),
      "visitante PWA": toLogin(),
      colaborador: page(LANDING_H1),
      gestor: page(LANDING_H1),
      "responsável": page(LANDING_H1),
      "sem empresa": page(LANDING_H1),
      "cadastro pendente": page(LANDING_H1),
    },
  ],
  // Pública de entrada: com sessão segue para o destino de depois de entrar
  [paths.login(), { visitante: page("Entrar"), "visitante PWA": page("Entrar"), ...loggedInHome }],
  [paths.signup(), { visitante: page("Crie sua conta"), "visitante PWA": page("Crie sua conta"), ...loggedInHome }],
  // Passo do assistente: só o cadastro pendente fica; sem sessão → login (sem `from`)
  [
    paths.signupCompany(),
    { visitante: toLogin(), "visitante PWA": toLogin(), ...loggedInHome, "cadastro pendente": page("Dados da empresa") },
  ],
  // Tela inicial: só o ponto ("Ponto") ou com a visão de equipes ("Início")
  companyRoute(paths.app(), {
    colaborador: page(HOME.colaborador),
    gestor: page(HOME.gestor),
    "responsável": page(HOME.responsável),
  }),
  memberRoute(paths.history(), "Histórico"),
  memberRoute(paths.punchDetail(1), "Detalhe da marcação"),
  memberRoute(paths.company(), "Empresa"),
  supervisorRoute(paths.approvals(), "Aprovações"),
  supervisorRoute(paths.members(), "Membros"),
  supervisorRoute(paths.teams(), "Equipes"),
  supervisorRoute(paths.collaboratorPunches(TEAM.teamId, 12), "Pontos do colaborador"),
  ownerRoute(paths.positions(), "Cargos"),
  ownerRoute(paths.invitations(), "Convites"),
  ownerRoute(paths.settings(), "Configurações"),
  noCompanyRoute(paths.account(), "Minha conta"),
  noCompanyRoute(paths.welcome(), "Olá, Ana"),
  noCompanyRoute(paths.companyNew(), "Criar empresa"),
  // Sem plano escolhido na landing, `/subscribe` não tem o que contratar: segue para `/app`
  [paths.subscribe(), { visitante: toLogin(paths.subscribe()), "visitante PWA": toLogin(paths.subscribe()), ...loggedInHome }],
];

const CASES = MATRIX.flatMap(([path, outcomes]) =>
  (Object.keys(PROFILES) as Profile[]).map((profile) => ({ profile, path, outcome: outcomes[profile] })),
);

/** Expõe o `state.from` recebido pela rota atual. */
const FromDisplay = () => {
  const { state } = useLocation();
  const from = (state as { from?: unknown } | null)?.from;
  return (
    <span hidden data-testid="from">
      {typeof from === "string" ? from : ""}
    </span>
  );
};

const renderApp = (path: string) =>
  render(
    <AppProviders>
      <MemoryRouter initialEntries={[path]}>
        <AppRoutes />
        <LocationDisplay />
        <FromDisplay />
        <Toaster />
      </MemoryRouter>
    </AppProviders>,
  );

const location = () => screen.getByTestId("location").textContent;

describe("Acesso às rotas por perfil (contracts/ui-routes.md §1, SC-007)", () => {
  it.each(CASES)("$profile em $path", async ({ profile, path, outcome }) => {
    PROFILES[profile]();
    renderApp(path);

    const heading = await screen.findByRole("heading", { level: 1, name: outcome.heading });
    expect(heading).toBeInTheDocument();
    if (outcome.kind === "page") {
      expect(location()).toBe(path);
      expect(screen.queryByText(NO_ACCESS)).not.toBeInTheDocument();
      return;
    }
    await waitFor(() => expect(location()).toBe(outcome.to));
    expect(screen.getByTestId("from").textContent).toBe(outcome.from ?? "");
    if (outcome.denied) expect(await screen.findByText(NO_ACCESS)).toBeInTheDocument();
    else expect(screen.queryByText(NO_ACCESS)).not.toBeInTheDocument();
  });
});
