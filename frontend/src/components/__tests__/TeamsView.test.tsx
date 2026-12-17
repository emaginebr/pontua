import type { ReactElement } from "react";
import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { TeamsView } from "../TeamsView";
import CollaboratorPunchesPage from "../../pages/CollaboratorPunchesPage";
import { QUERY, QUERY_VALUES, ROUTE_PATTERNS, paths } from "../../routes/paths";
import { emptyResponse, jsonResponse, mockFetch } from "../../test/fetchMock";
import type { MockRoute } from "../../test/fetchMock";
import { hoursSummary } from "../../test/fixtures";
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
import type { CollaboratorStatus, TeamOverview } from "../../types/team";
import { DEFAULT_TIME_ZONE, todayInZone } from "../../utils/dateTime";
import { pendingWindow } from "../../utils/pendingWindow";

const CENTRO: TeamOverview = {
  teamId: 3,
  name: "Loja Centro",
  collaborators: 12,
  missingToday: 2,
  pendingPunches: 5,
  managers: [{ memberId: 15, name: "Carla Mendes" }],
};
const NORTE: TeamOverview = { teamId: 4, name: "Loja Norte", collaborators: 7, missingToday: 0, pendingPunches: 0, managers: [] };
const UNASSIGNED: TeamOverview = { teamId: null, name: "Sem equipe", collaborators: 2, missingToday: 0, pendingPunches: 1, managers: [] };
const OVERVIEW: TeamOverview[] = [CENTRO, NORTE, UNASSIGNED];

/** Troca a resposta do resumo das equipes (rota na frente da padrão) */
const overviewRoute = (items: TeamOverview[]): MockRoute => ({
  method: "GET",
  url: "/api/companies/3/teams/overview",
  response: jsonResponse(items),
});

const status = (overrides: Partial<CollaboratorStatus> = {}): CollaboratorStatus => ({
  memberId: 21,
  name: "Bia Souza",
  position: "Atendente",
  recordsPunches: true,
  daySituation: "working",
  pendingPunches: 1,
  pendingDays: 0,
  isManager: false,
  punchesToday: 2,
  ...overrides,
});

const COLLABORATORS: CollaboratorStatus[] = [
  status(),
  status({ memberId: 15, name: "Carla Mendes", isManager: true, pendingPunches: 0 }),
  status({ memberId: 22, name: "Diego Ramos", position: "Padeiro", daySituation: "missing", pendingPunches: 0, punchesToday: 0 }),
  status({ memberId: 23, name: "João Lima", position: "Caixa", daySituation: "complete", pendingPunches: 0, punchesToday: 4 }),
  status({ memberId: 24, name: "Ricardo Campos", position: "Diretoria", recordsPunches: false, daySituation: "noPunch", pendingPunches: 0, punchesToday: 0 }),
];

const OWNER: Partial<MyAccessInfo> = {};
const SINGLE_MANAGER: Partial<MyAccessInfo> = {
  isOwner: false,
  memberId: 15,
  managedTeams: [{ teamId: 3, name: "Loja Centro" }],
};

const setup = async (
  access: Partial<MyAccessInfo> = OWNER,
  routes: MockRoute[] = [],
  initialEntry = paths.appTeams(),
  extraRoutes: Array<{ path: string; element: ReactElement }> = [],
) => {
  seedSession();
  const myAccess = myAccessInfo(access);
  const api = mockFetch([
    ...routes,
    {
      method: "GET",
      url: "/api/companies",
      response: jsonResponse([
        companySummary({ isOwner: myAccess.isOwner, managesTeams: myAccess.managedTeams.length > 0, memberId: myAccess.memberId }),
      ]),
    },
    { method: "GET", url: "/api/companies/3", response: jsonResponse(companyInfo({ myAccess })) },
    { method: "GET", url: "/api/companies/3/members/me", response: jsonResponse(memberInfo({ isOwner: myAccess.isOwner })) },
    { method: "GET", url: "/api/companies/3/teams/overview", response: jsonResponse(OVERVIEW) },
    { method: "GET", url: "/api/companies/3/teams/3/collaborators", response: jsonResponse(COLLABORATORS) },
    {
      method: "GET",
      url: "/api/companies/3/teams/unassigned/collaborators",
      response: jsonResponse([status({ memberId: 40, name: "Paula Dias", pendingPunches: 1 })]),
    },
  ]);
  const view = await renderRouteReady(<TeamsView />, { path: ROUTE_PATTERNS.app, initialEntry, extraRoutes });
  return { api, view, user: userEvent.setup() };
};

const location = () => screen.getByTestId("location").textContent ?? "";

/** Aba "Equipes" com a equipe aberta (`/app/teams?team=…`). */
const teamHref = (team: string | number) => paths.appTeams({ [QUERY.team]: team });
/** Aba "Equipes" com a lista pedida pelo responsável (`?list=1`). */
const LIST_HREF = paths.appTeams({ [QUERY.list]: QUERY_VALUES.on });

describe("TeamsView", () => {
  it("responsável vê a lista de equipes com os contadores e \"Sem equipe\" por último, sem violações", async () => {
    const { api, view } = await setup();

    const list = await screen.findByRole("list", { name: "Equipes" });
    const cards = within(list).getAllByRole("link");
    expect(cards.map((card) => card.getAttribute("aria-label"))).toEqual([
      "Loja Centro: 12 colaboradores, 2 sem marcação hoje, 5 pendências",
      "Loja Norte: 7 colaboradores, 0 sem marcação hoje, 0 pendências",
      "Sem equipe: 2 membros ativos que não estão em nenhuma equipe, 0 sem marcação hoje, 1 pendência",
    ]);
    expect(cards[2]).toHaveAttribute("href", teamHref(QUERY_VALUES.noTeam));
    expect(screen.getByRole("link", { name: "Gerenciar equipes" })).toHaveAttribute("href", paths.teams());
    expect(api.requestsTo("/api/companies/3/teams/overview", "GET")).toHaveLength(1);
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("abre uma equipe pelo cartão (foco no título) e volta para a lista", async () => {
    const { user } = await setup();

    await user.click(await screen.findByRole("link", { name: /^Loja Centro:/ }));

    const heading = await screen.findByRole("heading", { level: 2, name: "Loja Centro" });
    await waitFor(() => expect(heading).toHaveFocus());
    expect(location()).toBe(teamHref(3));
    expect(await screen.findByText("5 colaboradores · 1 sem marcação hoje · 1 pendência")).toBeInTheDocument();

    await user.click(screen.getByRole("button", { name: "Equipes" }));
    const card = await screen.findByRole("link", { name: /^Loja Centro:/ });
    expect(location()).toBe(paths.appTeams());
    await waitFor(() => expect(card).toHaveFocus());
  });

  it("gerente de uma equipe só vê direto o resumo dela, sem lista e sem \"voltar\"", async () => {
    const { api, view } = await setup(SINGLE_MANAGER);

    expect(await screen.findByRole("heading", { level: 2, name: "Loja Centro" })).toBeInTheDocument();
    const list = await screen.findByRole("list", { name: "Loja Centro" });
    const rows = within(list).getAllByRole("link");
    expect(rows).toHaveLength(5);
    expect(rows[0]).toHaveAccessibleName("Bia Souza, Atendente, Em jornada, 2 marcações hoje, 1 pendência");
    expect(rows[0]).toHaveAttribute("href", paths.collaboratorPunches(3, 21));
    expect(rows[1]).toHaveAccessibleName("Carla Mendes, você, Atendente, gerente, Em jornada, 2 marcações hoje");
    expect(rows[4]).toHaveAccessibleName("Ricardo Campos, Diretoria, Não registra ponto");
    expect(screen.queryByRole("button", { name: "Equipes" })).not.toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Gerenciar equipe" })).toHaveAttribute("href", paths.team(3));
    expect(api.requestsTo("/api/companies/3/teams/overview", "GET")).toHaveLength(0);
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("responsável numa empresa com uma equipe e sem \"Sem equipe\" abre direto no resumo, sem \"Todas as equipes\", sem violações", async () => {
    const { api, view } = await setup(OWNER, [overviewRoute([CENTRO])]);

    const heading = await screen.findByRole("heading", { level: 2, name: "Loja Centro" });
    const list = await screen.findByRole("list", { name: "Loja Centro" });
    expect(within(list).getAllByRole("link")).toHaveLength(5);
    // Abrir direto não rouba o foco
    expect(heading).not.toHaveFocus();
    expect(screen.queryByRole("link", { name: "Todas as equipes" })).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Equipes" })).not.toBeInTheDocument();
    expect(screen.queryByRole("list", { name: "Equipes" })).not.toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Gerenciar equipe" })).toHaveAttribute("href", paths.team(3));
    expect(location()).toBe(paths.appTeams());
    expect(api.requestsTo("/api/companies/3/teams/3/collaborators", "GET")).toHaveLength(1);
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("responsável com uma equipe e \"Sem equipe\": direto no resumo com \"Todas as equipes\", que leva aos cartões e não volta sozinho", async () => {
    const { view, user } = await setup(OWNER, [overviewRoute([CENTRO, UNASSIGNED])]);

    expect(await screen.findByRole("heading", { level: 2, name: "Loja Centro" })).toBeInTheDocument();
    await screen.findByRole("list", { name: "Loja Centro" });
    const allTeams = screen.getByRole("link", { name: "Todas as equipes" });
    expect(allTeams).toHaveAttribute("href", LIST_HREF);
    expect(screen.queryByRole("button", { name: "Equipes" })).not.toBeInTheDocument();
    expect(await axeInAct(view.container)).toHaveNoViolations();

    await user.click(allTeams);
    const list = await screen.findByRole("list", { name: "Equipes" });
    const cards = within(list).getAllByRole("link");
    expect(cards.map((card) => card.getAttribute("aria-label"))).toEqual([
      "Loja Centro: 12 colaboradores, 2 sem marcação hoje, 5 pendências",
      "Sem equipe: 2 membros ativos que não estão em nenhuma equipe, 0 sem marcação hoje, 1 pendência",
    ]);
    expect(location()).toBe(LIST_HREF);
    // A lista pedida fica: não volta sozinha ao resumo direto
    await waitFor(() => expect(screen.getByRole("heading", { level: 2, name: "Equipes" })).toBeInTheDocument());
    expect(screen.queryByRole("heading", { level: 2, name: "Loja Centro" })).not.toBeInTheDocument();

    // Abrir "Sem equipe" e voltar mantém a lista
    await user.click(cards[1] as HTMLElement);
    expect(await screen.findByRole("heading", { level: 2, name: "Sem equipe" })).toBeInTheDocument();
    expect(location()).toBe(`${LIST_HREF}&${QUERY.team}=${QUERY_VALUES.noTeam}`);
    await user.click(screen.getByRole("button", { name: "Equipes" }));
    expect(await screen.findByRole("list", { name: "Equipes" })).toBeInTheDocument();
    expect(location()).toBe(LIST_HREF);
  });

  it("responsável numa empresa sem equipes abre direto no resumo \"Colaboradores\", sem cartões e sem \"Todas as equipes\", sem violações", async () => {
    const { api, view } = await setup(OWNER, [overviewRoute([UNASSIGNED])]);

    const heading = await screen.findByRole("heading", { level: 2, name: "Colaboradores" });
    const list = await screen.findByRole("list", { name: "Colaboradores" });
    const rows = within(list).getAllByRole("link");
    expect(rows).toHaveLength(1);
    expect(rows[0]).toHaveAttribute("href", paths.collaboratorPunches(QUERY_VALUES.noTeam, 40));
    expect(await screen.findByText("1 colaborador · 0 sem marcação hoje · 1 pendência")).toBeInTheDocument();
    // Abrir direto não rouba o foco
    expect(heading).not.toHaveFocus();
    expect(screen.queryByRole("heading", { level: 2, name: "Sem equipe" })).not.toBeInTheDocument();
    expect(screen.queryByRole("list", { name: "Equipes" })).not.toBeInTheDocument();
    expect(screen.queryByRole("link", { name: /^Sem equipe:/ })).not.toBeInTheDocument();
    expect(screen.queryByRole("link", { name: "Todas as equipes" })).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Equipes" })).not.toBeInTheDocument();
    expect(screen.queryByRole("link", { name: "Gerenciar equipe" })).not.toBeInTheDocument();
    // Atalho discreto para criar a primeira equipe
    expect(screen.getByRole("link", { name: "Criar equipes" })).toHaveAttribute("href", paths.teams());
    expect(location()).toBe(paths.appTeams());
    expect(api.requestsTo("/api/companies/3/teams/unassigned/collaborators", "GET")).toHaveLength(1);
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("responsável sem equipes: abrir um colaborador e voltar leva de novo ao resumo \"Colaboradores\"", async () => {
    const { user } = await setup(
      OWNER,
      [
        overviewRoute([UNASSIGNED]),
        {
          method: "GET",
          url: "/api/companies/3/members/40",
          response: jsonResponse(memberInfo({ memberId: 40, name: "Paula Dias", isOwner: false, teams: [] })),
        },
        { method: "GET", url: "/api/companies/3/members/40/punches", response: jsonResponse([]) },
        { method: "GET", url: "/api/companies/3/members/40/summary", response: jsonResponse(hoursSummary()) },
        { method: "GET", url: "/api/companies/3/approvals", response: jsonResponse([]) },
      ],
      paths.appTeams(),
      [{ path: ROUTE_PATTERNS.collaboratorPunches, element: <CollaboratorPunchesPage /> }],
    );

    const list = await screen.findByRole("list", { name: "Colaboradores" });
    await user.click(within(list).getByRole("link", { name: /^Paula Dias/ }));

    expect(await screen.findByRole("heading", { level: 1, name: /^Paula Dias/ })).toBeInTheDocument();
    expect(location()).toBe(paths.collaboratorPunches(QUERY_VALUES.noTeam, 40));
    // O "voltar" não fala em "Sem equipe" quando a empresa não tem equipes
    const back = screen.getByRole("link", { name: "Colaboradores" });
    expect(back).toHaveAttribute("href", teamHref(QUERY_VALUES.noTeam));
    expect(screen.queryByText(/Sem equipe/)).not.toBeInTheDocument();

    await user.click(back);
    expect(await screen.findByRole("heading", { level: 2, name: "Colaboradores" })).toBeInTheDocument();
    expect(await screen.findByRole("list", { name: "Colaboradores" })).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Equipes" })).not.toBeInTheDocument();
    expect(screen.queryByRole("link", { name: "Todas as equipes" })).not.toBeInTheDocument();
  });

  it("responsável sem equipes e sem membros mantém o estado vazio da lista", async () => {
    await setup(OWNER, [overviewRoute([])]);

    expect(await screen.findByText("Nenhuma equipe ainda")).toBeInTheDocument();
    expect(screen.getByRole("heading", { level: 2, name: "Equipes" })).toBeInTheDocument();
    expect(screen.queryByRole("heading", { level: 2, name: "Colaboradores" })).not.toBeInTheDocument();
  });

  it("responsável que também é gerente de uma equipe vê a lista quando a empresa tem duas equipes", async () => {
    await setup({ managedTeams: [{ teamId: 3, name: "Loja Centro" }] }, [overviewRoute([CENTRO, NORTE])]);

    const list = await screen.findByRole("list", { name: "Equipes" });
    expect(within(list).getAllByRole("link")).toHaveLength(2);
    expect(screen.queryByRole("heading", { level: 2, name: "Loja Centro" })).not.toBeInTheDocument();
    expect(screen.queryByRole("link", { name: "Todas as equipes" })).not.toBeInTheDocument();
  });

  it("busca por nome sem acento e filtra pela situação (chips)", async () => {
    const { user } = await setup(SINGLE_MANAGER);
    const list = await screen.findByRole("list", { name: "Loja Centro" });

    await user.type(screen.getByLabelText("Buscar colaborador"), "joao");
    await waitFor(() => expect(within(list).getAllByRole("link")).toHaveLength(1));
    expect(within(list).getByText("João Lima")).toBeInTheDocument();
    expect(screen.getByText("1 colaborador encontrado com “joao”")).toBeInTheDocument();
    expect(location()).toContain(`${QUERY.q}=joao`);

    await user.click(screen.getByRole("button", { name: "Limpar busca" }));
    const missing = screen.getByRole("radio", { name: "Sem marcação (1)" });
    expect(screen.getByRole("radio", { name: "Todos (5)" })).toHaveAttribute("aria-checked", "true");
    await user.click(missing);
    expect(missing).toHaveAttribute("aria-checked", "true");
    expect(location()).toContain(`${QUERY.status}=no-punch`);
    await waitFor(() => expect(within(list).getAllByRole("link")).toHaveLength(1));
    expect(within(list).getByText("Diego Ramos")).toBeInTheDocument();

    // Setas do teclado mudam a opção
    await user.keyboard("{ArrowRight}");
    expect(screen.getByRole("radio", { name: "Com pendência (1)" })).toHaveFocus();
    await waitFor(() => expect(within(list).getByText("Bia Souza")).toBeInTheDocument());
  });

  it("dias com pendência: indicação na linha, filtro \"Com pendência\" e link filtrado para as marcações (feature 011), sem violações", async () => {
    const range = pendingWindow(todayInZone(DEFAULT_TIME_ZONE));
    const withDays = [
      status(),
      status({ memberId: 15, name: "Carla Mendes", isManager: true, pendingPunches: 0 }),
      status({ memberId: 22, name: "Diego Ramos", position: "Padeiro", daySituation: "complete", pendingPunches: 0, pendingDays: 2 }),
      status({ memberId: 23, name: "João Lima", position: "Caixa", daySituation: "complete", pendingPunches: 0, punchesToday: 4 }),
    ];
    const { api, view, user } = await setup(
      SINGLE_MANAGER,
      [
        { method: "GET", url: "/api/companies/3/teams/3/collaborators", response: jsonResponse(withDays) },
        {
          method: "GET",
          url: "/api/companies/3/members/22",
          response: jsonResponse(memberInfo({ memberId: 22, name: "Diego Ramos", isOwner: false })),
        },
        { method: "GET", url: "/api/companies/3/members/22/punches", response: jsonResponse([]) },
        { method: "GET", url: "/api/companies/3/members/22/summary", response: jsonResponse(hoursSummary()) },
        { method: "GET", url: "/api/companies/3/approvals", response: jsonResponse([]) },
      ],
      paths.appTeams(),
      [{ path: ROUTE_PATTERNS.collaboratorPunches, element: <CollaboratorPunchesPage /> }],
    );
    const list = await screen.findByRole("list", { name: "Loja Centro" });

    const diego = within(list).getByRole("link", { name: /^Diego Ramos/ });
    expect(diego).toHaveAccessibleName(expect.stringContaining("2 dias com pendência"));
    expect(within(diego).getByText("2 dias com pendência")).toBeInTheDocument();
    const href = paths.collaboratorPunches(3, 22, {
      [QUERY.filter]: "issues",
      [QUERY.start]: range.start,
      [QUERY.end]: range.end,
    });
    expect(diego).toHaveAttribute("href", href);
    // Sem dias com pendência, o link continua sem filtro
    expect(within(list).getByRole("link", { name: /^João Lima/ })).toHaveAttribute("href", paths.collaboratorPunches(3, 23));
    expect(await axeInAct(view.container)).toHaveNoViolations();

    // "Com pendência" = dias com pendência OU marcações aguardando aprovação (Bia + Diego)
    const pending = screen.getByRole("radio", { name: "Com pendência (2)" });
    await user.click(pending);
    await waitFor(() => expect(within(list).getAllByRole("link")).toHaveLength(2));
    expect(within(list).getByText("Diego Ramos")).toBeInTheDocument();
    expect(within(list).getByText("Bia Souza")).toBeInTheDocument();

    // A página do colaborador lê filtro e janela da URL
    await user.click(within(list).getByRole("link", { name: /^Diego Ramos/ }));
    expect(await screen.findByRole("heading", { level: 1, name: /^Diego Ramos/ })).toBeInTheDocument();
    expect(screen.getByRole("radio", { name: "Com pendência" })).toBeChecked();
    await waitFor(() => {
      const request = api.requestsTo("/api/companies/3/members/22/punches", "GET")[0]?.path ?? "";
      expect(request).toContain("filter=issues");
      expect(request).toContain(`start=${range.start}`);
      expect(request).toContain(`end=${range.end}`);
    });
    expect(await screen.findByText("Nenhum dia com pendência neste período.")).toBeInTheDocument();
  });

  it("responsável abre \"Sem equipe\" pela URL", async () => {
    await setup(OWNER, [], teamHref(QUERY_VALUES.noTeam));

    expect(await screen.findByRole("heading", { level: 2, name: "Sem equipe" })).toBeInTheDocument();
    const list = await screen.findByRole("list", { name: "Sem equipe" });
    expect(within(list).getByRole("link")).toHaveAttribute("href", paths.collaboratorPunches(QUERY_VALUES.noTeam, 40));
    expect(screen.queryByRole("link", { name: "Gerenciar equipe" })).not.toBeInTheDocument();
  });

  it("aviso de migração para o responsável: dispensar chama a API e o aviso some", async () => {
    const { api, user } = await setup({ teamsMigrationNotice: true }, [
      { method: "POST", url: "/api/companies/3/teams-migration-notice/dismiss", response: emptyResponse() },
    ]);

    const notice = await screen.findByRole("region", { name: "Os gestores por cargo foram substituídos por equipes." });
    expect(within(notice).getByRole("link", { name: "Criar equipes" })).toHaveAttribute("href", paths.teams());
    await user.click(within(notice).getByRole("button", { name: "Dispensar aviso" }));

    expect(await screen.findByText("Aviso dispensado")).toBeInTheDocument();
    expect(api.requestsTo("/api/companies/3/teams-migration-notice/dismiss", "POST")).toHaveLength(1);
    expect(screen.queryByRole("region", { name: /gestores por cargo/ })).not.toBeInTheDocument();
  });

  it("erro ao carregar mostra \"Tentar de novo\"", async () => {
    const { api, user } = await setup(OWNER, [
      { method: "GET", url: "/api/companies/3/teams/overview", response: jsonResponse({ sucesso: false, mensagem: "Falhou.", erros: [] }, { status: 500 }), once: true },
    ]);

    const retry = await screen.findByRole("button", { name: "Tentar de novo" });
    await user.click(retry);
    expect(await screen.findByRole("link", { name: /^Loja Centro:/ })).toBeInTheDocument();
    expect(api.requestsTo("/api/companies/3/teams/overview", "GET")).toHaveLength(2);
  });
});
