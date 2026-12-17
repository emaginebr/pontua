import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import HomePage from "../HomePage";
import { AppShell } from "../../components/AppShell";
import { QUERY, QUERY_VALUES, ROUTE_PATTERNS, paths } from "../../routes/paths";
import { panelDay, panelMember, punch } from "../../test/fixtures";
import { jsonResponse, mockFetch } from "../../test/fetchMock";
import type { MockRoute } from "../../test/fetchMock";
import {
  axeInAct,
  companyInfo,
  companySummary,
  memberInfo,
  myAccessInfo,
  renderRouteReady,
  seedSession,
} from "../../test/renderWithProviders";
import type { MyAccessInfo } from "../../types/company";
import type { HoursSummary } from "../../types/summary";
import type { CollaboratorStatus, TeamOverview } from "../../types/team";

const weekSummary: HoursSummary = {
  start: "2026-11-23",
  end: "2026-11-29",
  totals: { workedMinutes: 0, expectedMinutes: 0, balanceMinutes: 0, pendingPunches: 0 },
  weeks: [],
  days: [],
};

const OVERVIEW: TeamOverview[] = [
  { teamId: 3, name: "Loja Centro", collaborators: 2, missingToday: 1, pendingPunches: 5, managers: [] },
  { teamId: 4, name: "Loja Norte", collaborators: 1, missingToday: 0, pendingPunches: 1, managers: [] },
];

const COLLABORATORS: CollaboratorStatus[] = [
  {
    memberId: 21,
    name: "Bia Souza",
    position: "Atendente",
    recordsPunches: true,
    daySituation: "working",
    pendingPunches: 2,
    pendingDays: 0,
    isManager: false,
    punchesToday: 2,
  },
  {
    memberId: 22,
    name: "Diego Ramos",
    position: "Padeiro",
    recordsPunches: true,
    daySituation: "missing",
    pendingPunches: 1,
    pendingDays: 0,
    isManager: false,
    punchesToday: 0,
  },
];

/** Membro comum que registra ponto (variante 1) */
const MEMBER: Partial<MyAccessInfo> = { isOwner: false };
/** Responsável que registra ponto (variante 2, lista de equipes) */
const OWNER: Partial<MyAccessInfo> = {};
/** Gerente de uma equipe que registra ponto (variante 2, resumo direto) */
const SINGLE_MANAGER: Partial<MyAccessInfo> = { isOwner: false, managedTeams: [{ teamId: 3, name: "Loja Centro" }] };
/** Diretor (cargo sem ponto) que gerencia duas equipes (variante 3) */
const NO_CLOCK_MANAGER: Partial<MyAccessInfo> = {
  isOwner: false,
  recordsPunchesToday: false,
  managedTeams: [
    { teamId: 3, name: "Loja Centro" },
    { teamId: 4, name: "Loja Norte" },
  ],
};
/** Cargo sem ponto que não gerencia (variante 4) */
const NO_CLOCK_MEMBER: Partial<MyAccessInfo> = { isOwner: false, recordsPunchesToday: false };

const setup = async (access: Partial<MyAccessInfo>, initialEntry = paths.app(), routes: MockRoute[] = [], shell = false) => {
  seedSession();
  const myAccess = myAccessInfo(access);
  const api = mockFetch([
    ...routes,
    {
      method: "GET",
      url: "/api/companies",
      response: jsonResponse([
        companySummary({
          isOwner: myAccess.isOwner,
          managesTeams: myAccess.managedTeams.length > 0,
          positionName: myAccess.recordsPunchesToday ? "Atendente" : "Diretoria",
        }),
      ]),
    },
    { method: "GET", url: "/api/companies/3", response: jsonResponse(companyInfo({ myAccess })) },
    { method: "GET", url: "/api/companies/3/members/me", response: jsonResponse(memberInfo({ isOwner: myAccess.isOwner })) },
    { method: "GET", url: "/api/companies/3/punches/me", response: jsonResponse([]) },
    { method: "GET", url: "/api/companies/3/summary/me", response: jsonResponse(weekSummary) },
    { method: "GET", url: "/api/companies/3/teams/overview", response: jsonResponse(OVERVIEW) },
    { method: "GET", url: "/api/companies/3/teams/3/collaborators", response: jsonResponse(COLLABORATORS) },
    { method: "GET", url: "/api/companies/3/approvals", response: jsonResponse([]) },
  ]);
  const view = await renderRouteReady(
    shell ? (
      <AppShell>
        <HomePage />
      </AppShell>
    ) : (
      <HomePage />
    ),
    { path: ROUTE_PATTERNS.app, initialEntry },
  );
  return { api, view, user: userEvent.setup() };
};

const location = () => screen.getByTestId("location").textContent ?? "";
const panel = (id: "painel-ponto" | "painel-equipes") => document.getElementById(id);

describe("HomePage", () => {
  it("variante 1 — registra ponto e não gerencia: tela de ponto sem abas", async () => {
    const { view } = await setup(MEMBER);

    expect(await screen.findByRole("button", { name: /^Registrar ponto/ })).toBeInTheDocument();
    expect(screen.getByRole("heading", { level: 1, name: "Ponto" })).toBeInTheDocument();
    expect(screen.queryByRole("tablist")).not.toBeInTheDocument();
    expect(screen.queryByRole("heading", { name: "Equipes" })).not.toBeInTheDocument();
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("variante 2 — registra ponto e gerencia: abas com \"Meu ponto\" por padrão, painéis montados e contador, sem violações", async () => {
    const { view } = await setup(OWNER);

    expect(await screen.findByRole("heading", { level: 1, name: "Início" })).toBeInTheDocument();
    const tablist = screen.getByRole("tablist", { name: "Tela principal" });
    const clockTab = within(tablist).getByRole("tab", { name: "Meu ponto" });
    expect(clockTab).toHaveAttribute("aria-selected", "true");
    expect(clockTab).toHaveAttribute("tabindex", "0");
    expect(clockTab).toHaveAttribute("aria-controls", "painel-ponto");
    // Contador = soma das pendências das equipes, com texto oculto na própria aba
    const teamsTab = await within(tablist).findByRole("tab", { name: "Equipes, 6 pendências" });
    expect(teamsTab).toHaveAttribute("aria-selected", "false");
    expect(teamsTab).toHaveAttribute("tabindex", "-1");

    expect(screen.getByRole("tabpanel", { name: "Meu ponto" })).toBeVisible();
    expect(await screen.findByRole("button", { name: /^Registrar ponto/ })).toBeInTheDocument();
    // O painel inativo está montado (já carregou as equipes) e oculto
    expect(panel("painel-equipes")).toHaveAttribute("hidden");
    expect(await screen.findByRole("heading", { level: 2, name: "Equipes", hidden: true })).not.toBeVisible();
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("teclado nas abas: setas (circular), Home e End trocam e já selecionam, sem mudar a URL", async () => {
    const { user } = await setup(OWNER);
    const clockTab = await screen.findByRole("tab", { name: "Meu ponto" });
    const teamsTab = await screen.findByRole("tab", { name: /^Equipes/ });

    await user.click(clockTab);
    await user.keyboard("{ArrowRight}");
    expect(teamsTab).toHaveFocus();
    expect(teamsTab).toHaveAttribute("aria-selected", "true");
    expect(clockTab).toHaveAttribute("aria-selected", "false");
    // Feature 009 (US1): a aba é estado local; trocar não grava nada na URL
    expect(location()).toBe(paths.app());
    expect(panel("painel-ponto")).toHaveAttribute("hidden");
    expect(panel("painel-equipes")).not.toHaveAttribute("hidden");

    await user.keyboard("{ArrowRight}");
    expect(clockTab).toHaveFocus();
    expect(clockTab).toHaveAttribute("aria-selected", "true");
    expect(teamsTab).toHaveAttribute("aria-selected", "false");
    expect(panel("painel-ponto")).not.toHaveAttribute("hidden");
    expect(panel("painel-equipes")).toHaveAttribute("hidden");
    expect(location()).toBe(paths.app());

    await user.keyboard("{ArrowLeft}");
    expect(teamsTab).toHaveFocus();
    await user.keyboard("{Home}");
    expect(clockTab).toHaveFocus();
    await user.keyboard("{End}");
    expect(teamsTab).toHaveFocus();
    expect(teamsTab).toHaveAttribute("aria-selected", "true");
    expect(location()).toBe(paths.app());
  });

  it("trocar de aba preserva a equipe aberta e a busca", async () => {
    const { user } = await setup(OWNER, paths.appTeams({ [QUERY.team]: 3, [QUERY.q]: "bia" }));

    expect(await screen.findByRole("heading", { level: 2, name: "Loja Centro" })).toBeInTheDocument();
    expect(screen.getByLabelText("Buscar colaborador")).toHaveValue("bia");

    await user.click(screen.getByRole("tab", { name: "Meu ponto" }));
    expect(panel("painel-equipes")).toHaveAttribute("hidden");
    await user.click(screen.getByRole("tab", { name: /^Equipes/ }));

    expect(screen.getByRole("heading", { level: 2, name: "Loja Centro" })).toBeVisible();
    expect(screen.getByLabelText("Buscar colaborador")).toHaveValue("bia");
    expect(location()).toBe(paths.appTeams({ [QUERY.team]: 3, [QUERY.q]: "bia" }));
  });

  it("responsável com uma equipe e \"Sem equipe\": aba abre direto no resumo com \"Todas as equipes\", contador do resumo, sem violações", async () => {
    const single: TeamOverview[] = [
      { teamId: 3, name: "Loja Centro", collaborators: 2, missingToday: 1, pendingPunches: 5, managers: [] },
      { teamId: null, name: "Sem equipe", collaborators: 1, missingToday: 0, pendingPunches: 2, managers: [] },
    ];
    const { view, user } = await setup(OWNER, paths.appTeams(), [
      { method: "GET", url: "/api/companies/3/teams/overview", response: jsonResponse(single) },
    ]);

    expect(await screen.findByRole("heading", { level: 2, name: "Loja Centro" })).toBeVisible();
    // Contador = soma do resumo das equipes, com "Sem equipe"
    expect(await screen.findByRole("tab", { name: "Equipes, 7 pendências" })).toBeInTheDocument();
    const allTeams = screen.getByRole("link", { name: "Todas as equipes" });
    expect(allTeams).toHaveAttribute("href", paths.appTeams({ [QUERY.list]: QUERY_VALUES.on }));
    expect(await axeInAct(view.container)).toHaveNoViolations();

    // A lista aberta pelo botão sobrevive à troca de aba
    await user.click(allTeams);
    expect(await screen.findByRole("link", { name: /^Sem equipe:/ })).toBeVisible();
    await user.click(screen.getByRole("tab", { name: "Meu ponto" }));
    await user.click(screen.getByRole("tab", { name: /^Equipes/ }));
    expect(screen.getByRole("heading", { level: 2, name: "Equipes" })).toBeVisible();
    expect(screen.getByRole("link", { name: /^Loja Centro:/ })).toBeVisible();
    expect(location()).toBe(paths.appTeams({ [QUERY.list]: QUERY_VALUES.on }));
  });

  it("responsável com uma equipe e sem \"Sem equipe\": aba abre direto no resumo, sem \"Todas as equipes\"", async () => {
    await setup(OWNER, paths.appTeams(), [
      { method: "GET", url: "/api/companies/3/teams/overview", response: jsonResponse(OVERVIEW.slice(0, 1)) },
    ]);

    expect(await screen.findByRole("heading", { level: 2, name: "Loja Centro" })).toBeVisible();
    expect(await screen.findByRole("tab", { name: "Equipes, 5 pendências" })).toBeInTheDocument();
    expect(screen.queryByRole("link", { name: "Todas as equipes" })).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Equipes" })).not.toBeInTheDocument();
  });

  it("responsável com duas equipes: aba mostra a lista de equipes", async () => {
    await setup(OWNER, paths.appTeams());

    expect(await screen.findByRole("heading", { level: 2, name: "Equipes" })).toBeVisible();
    // `/app/teams` abre já na aba "Equipes"
    expect(screen.getByRole("tab", { name: /^Equipes/ })).toHaveAttribute("aria-selected", "true");
    expect(panel("painel-ponto")).toHaveAttribute("hidden");
    expect(await screen.findByRole("link", { name: /^Loja Centro:/ })).toBeVisible();
    expect(screen.getByRole("link", { name: /^Loja Norte:/ })).toBeVisible();
    expect(screen.queryByRole("link", { name: "Todas as equipes" })).not.toBeInTheDocument();
  });

  it("gerente de uma equipe só: contador da aba vem dos colaboradores da equipe", async () => {
    const { api } = await setup(SINGLE_MANAGER);

    expect(await screen.findByRole("tab", { name: "Equipes, 3 pendências" })).toBeInTheDocument();
    expect(api.requestsTo("/api/companies/3/teams/overview", "GET")).toHaveLength(0);
  });

  it("contador da navegação e o da aba \"Equipes\" mostram o mesmo número (soma do resumo das equipes) (A-2)", async () => {
    // Nos últimos 31 dias só há 1 pendente; o resumo das equipes (qualquer data) soma 6
    const recent = panelDay([panelMember({ punches: [punch({ memberId: 15, status: "pending", pendingReason: "manual" })] })]);
    await setup(OWNER, paths.app(), [{ method: "GET", url: "/api/companies/3/approvals", response: jsonResponse([recent]) }], true);

    expect(await screen.findByRole("tab", { name: "Equipes, 6 pendências" })).toBeInTheDocument();
    // Barra inferior e menu lateral: os dois com o mesmo total da aba
    await waitFor(() =>
      screen.getAllByRole("link", { name: /^Aprovações/ }).forEach((link) => {
        expect(link).toHaveAccessibleName("Aprovações, 6 pendências");
      }),
    );
    // Na tela principal, "Início" é o destino ativo
    screen.getAllByRole("link", { name: "Início" }).forEach((link) => expect(link).toHaveAttribute("aria-current", "page"));
  });

  it("?action=punch com ponto abre a confirmação", async () => {
    await setup(OWNER, paths.app({ [QUERY.action]: QUERY_VALUES.actionPunch }));

    expect(await screen.findByRole("dialog", { name: "Registrar ponto?" })).toBeInTheDocument();
    await waitFor(() => expect(location()).not.toContain(`${QUERY.action}=`));
  });

  it("variante 3 — não registra ponto e gerencia: só \"Equipes\", sem abas; ?action=punch é ignorado, sem violações", async () => {
    const { api, view } = await setup(NO_CLOCK_MANAGER, paths.app({ [QUERY.action]: QUERY_VALUES.actionPunch }));

    expect(await screen.findByRole("heading", { level: 2, name: "Equipes" })).toBeVisible();
    expect(screen.getByRole("heading", { level: 1, name: "Início" })).toBeInTheDocument();
    expect(screen.queryByRole("tablist")).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /^Registrar ponto/ })).not.toBeInTheDocument();
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    expect(api.requestsTo("/api/companies/3/punches", "POST")).toHaveLength(0);
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("variante 4 — não registra ponto e não gerencia: aviso com atalhos", async () => {
    await setup(NO_CLOCK_MEMBER);

    expect(await screen.findByRole("heading", { level: 1, name: "Seu cargo não registra ponto" })).toBeInTheDocument();
    expect(screen.queryByRole("tablist")).not.toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Ver histórico" })).toHaveAttribute("href", paths.history());
  });
});
