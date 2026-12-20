import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import TeamsPage from "../TeamsPage";
import { paths } from "../../routes/paths";
import { codedErrorResponse, emptyResponse, errorResponse, jsonResponse, mockFetch } from "../../test/fetchMock";
import type { MockRoute } from "../../test/fetchMock";
import {
  axeInAct,
  companyInfo,
  companySummary,
  memberInfo,
  myAccessInfo,
  planSummary,
  renderRouteReady,
  seedSession,
} from "../../test/renderWithProviders";
import type { MyAccessInfo } from "../../types/company";
import type { CompanyPlanSummary } from "../../types/plan";
import type { TeamInfo } from "../../types/team";

const team = (overrides: Partial<TeamInfo> = {}): TeamInfo => ({
  teamId: 3,
  name: "Loja Centro",
  collaborators: 12,
  managers: [
    { memberId: 15, name: "Carla Mendes" },
    { memberId: 16, name: "Roberto Alves" },
  ],
  createdAt: "2026-11-30T12:00:00Z",
  ...overrides,
});

const TEAMS: TeamInfo[] = [team(), team({ teamId: 8, name: "Eventos", collaborators: 0, managers: [] })];

const setup = async (
  routes: MockRoute[] = [],
  access: Partial<MyAccessInfo> = {},
  list: TeamInfo[] = TEAMS,
  plan: CompanyPlanSummary = planSummary(),
) => {
  seedSession();
  const isOwner = access.isOwner ?? true;
  const api = mockFetch([
    ...routes,
    { method: "GET", url: "/api/companies", response: jsonResponse([companySummary({ isOwner, managesTeams: !isOwner })]) },
    { method: "GET", url: "/api/companies/3", response: jsonResponse(companyInfo({ myAccess: myAccessInfo(access), plan })) },
    { method: "GET", url: "/api/companies/3/members/me", response: jsonResponse(memberInfo({ isOwner })) },
    { method: "GET", url: "/api/companies/3/teams", response: jsonResponse(list) },
  ]);
  const user = userEvent.setup();
  const view = await renderRouteReady(<TeamsPage />, { path: paths.teams(), initialEntry: paths.teams() });
  return { api, user, view };
};

const rowOf = (name: string): HTMLElement =>
  screen.getByRole("link", { name: new RegExp(`^${name}`) }).closest("li") as HTMLElement;

describe("TeamsPage", () => {
  it("lista as equipes com colaboradores, gerentes e o selo 'Sem gerente', sem violações", async () => {
    const { view } = await setup();

    const list = await screen.findByRole("list", { name: "Equipes da empresa" });
    expect(within(list).getAllByRole("listitem")).toHaveLength(2);
    expect(within(rowOf("Loja Centro")).getByText("12 colaboradores · Gerentes: Carla Mendes e Roberto Alves")).toBeInTheDocument();
    expect(within(rowOf("Eventos")).getByText("Sem gerente")).toBeInTheDocument();
    expect(screen.getByRole("link", { name: /^Loja Centro/ })).toHaveAttribute("href", paths.team(3));
    expect(screen.getByRole("button", { name: "Ações da equipe Loja Centro" })).toBeInTheDocument();
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("cria equipe: nome duplicado (409) aparece no campo; depois cria e mostra na lista", async () => {
    const { api, user } = await setup([
      {
        method: "POST",
        url: "/api/companies/3/teams",
        once: true,
        response: errorResponse(409, "Já existe uma equipe com este nome."),
      },
      {
        method: "POST",
        url: "/api/companies/3/teams",
        response: jsonResponse(team({ teamId: 9, name: "Produção", collaborators: 0, managers: [] }), { status: 201 }),
      },
    ]);
    await screen.findByRole("list", { name: "Equipes da empresa" });

    await user.click(screen.getByRole("button", { name: "Nova equipe" }));
    const dialog = await screen.findByRole("dialog", { name: "Nova equipe" });
    const field = within(dialog).getByLabelText("Nome da equipe");
    await waitFor(() => expect(field).toHaveFocus());

    // Vazio: valida no cliente
    await user.click(within(dialog).getByRole("button", { name: "Criar equipe" }));
    expect(field).toHaveAccessibleDescription(expect.stringContaining("Dê um nome à equipe."));
    expect(api.requestsTo("/api/companies/3/teams", "POST")).toHaveLength(0);

    await user.type(field, "Loja centro");
    await user.click(within(dialog).getByRole("button", { name: "Criar equipe" }));
    await waitFor(() => expect(field).toHaveAccessibleDescription(expect.stringContaining("Já existe uma equipe com este nome.")));
    expect(field).toHaveAttribute("aria-invalid", "true");
    expect(field).toHaveFocus();
    expect(screen.getByRole("dialog", { name: "Nova equipe" })).toBeInTheDocument();
    expect(await axeInAct(dialog)).toHaveNoViolations();

    await user.clear(field);
    await user.type(field, "  Produção ");
    await user.click(within(dialog).getByRole("button", { name: "Criar equipe" }));

    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(api.requestsTo("/api/companies/3/teams", "POST").map((request) => request.body)).toEqual([
      { name: "Loja centro" },
      { name: "Produção" },
    ]);
    expect(await screen.findByText("Equipe Produção criada")).toBeInTheDocument();
    expect(screen.getByRole("link", { name: /^Produção/ })).toHaveAttribute("href", paths.team(9));
  });

  it("exclui pela confirmação destrutiva (foco em Cancelar) e tira a equipe da lista", async () => {
    const { api, user } = await setup([{ method: "DELETE", url: "/api/companies/3/teams/3", response: emptyResponse() }]);
    await screen.findByRole("list", { name: "Equipes da empresa" });

    await user.click(screen.getByRole("button", { name: "Ações da equipe Loja Centro" }));
    const sheet = await screen.findByRole("dialog", { name: "Ações da equipe Loja Centro" });
    await user.click(within(sheet).getByRole("button", { name: "Excluir equipe" }));

    const confirm = await screen.findByRole("dialog", { name: "Excluir a equipe Loja Centro?" });
    expect(within(confirm).getByText(/Os 12 colaboradores saem desta equipe/)).toBeInTheDocument();
    expect(within(confirm).getByText("Os 2 gerentes perdem os poderes sobre ela.")).toBeInTheDocument();
    expect(within(confirm).getByText("Os convites ativos da equipe são revogados.")).toBeInTheDocument();
    await waitFor(() => expect(within(confirm).getByRole("button", { name: "Cancelar" })).toHaveFocus());

    await user.click(within(confirm).getByRole("button", { name: "Excluir equipe" }));

    await waitFor(() => expect(api.requestsTo("/api/companies/3/teams/3", "DELETE")).toHaveLength(1));
    expect(await screen.findByText("Equipe Loja Centro excluída")).toBeInTheDocument();
    await waitFor(() => expect(screen.queryByRole("link", { name: /^Loja Centro/ })).not.toBeInTheDocument());
    expect(screen.getByRole("link", { name: /^Eventos/ })).toBeInTheDocument();
  });

  it("no Grátis, sem 'Nova equipe': estado vazio do plano com o link de upgrade, sem violações", async () => {
    const free = planSummary({
      code: "free",
      name: "Grátis",
      limits: { maxTeams: 0, maxMembers: 10 },
      usage: { members: 4, reservedSeats: 0, teams: 0 },
    });
    const { view } = await setup([], {}, [], free);

    expect(await screen.findByRole("heading", { name: "Seu plano não permite criar equipes" })).toBeInTheDocument();
    expect(screen.getByText(/No plano Grátis, todos os colaboradores formam uma equipe só/)).toBeInTheDocument();
    const upgrade = screen.getByRole("link", { name: "Fazer upgrade" });
    expect(upgrade).toHaveAttribute("href", paths.plan());
    // De ponta a ponta < 1024 px (o invólucro estica no estado vazio) e automático ≥ 1024 (REVIEW T050, A-1)
    expect(upgrade).toHaveClass("w-full", "lg:w-auto");
    expect(upgrade.parentElement).toHaveClass("self-stretch", "lg:self-center");
    expect(screen.queryByRole("button", { name: "Nova equipe" })).not.toBeInTheDocument();
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("no limite: 'Nova equipe' visível mas indisponível, com o motivo e o upgrade", async () => {
    const limited = planSummary({
      code: "team",
      name: "Equipe",
      limits: { maxTeams: 2, maxMembers: 30 },
      usage: { members: 12, reservedSeats: 0, teams: 2 },
    });
    const { api, user } = await setup([], {}, TEAMS, limited);
    await screen.findByRole("list", { name: "Equipes da empresa" });

    expect(screen.getByRole("group", { name: "Equipes: 2 de 2 usadas, limite atingido" })).toBeInTheDocument();
    const button = screen.getByRole("button", { name: "Nova equipe" });
    expect(button).toHaveAttribute("aria-disabled", "true");
    expect(button).toHaveAccessibleDescription("Seu plano permite até 2 equipes.");
    // Upgrade alinhado ao botão e ao motivo no desktop (A-4)
    expect(screen.getByRole("link", { name: "Fazer upgrade" })).toHaveClass("lg:self-end");

    await user.click(button);
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    expect(api.requestsTo("/api/companies/3/teams", "POST")).toHaveLength(0);
  });

  it("recusa por limite (422 plan_limit_teams) aparece em linha no modal", async () => {
    const { user } = await setup([
      {
        method: "POST",
        url: "/api/companies/3/teams",
        response: codedErrorResponse(422, "Seu plano permite até 5 equipes.", "plan_limit_teams"),
      },
    ]);
    await screen.findByRole("list", { name: "Equipes da empresa" });

    await user.click(screen.getByRole("button", { name: "Nova equipe" }));
    const dialog = await screen.findByRole("dialog", { name: "Nova equipe" });
    await user.type(within(dialog).getByLabelText("Nome da equipe"), "Produção");
    await user.click(within(dialog).getByRole("button", { name: "Criar equipe" }));

    expect(await within(dialog).findByRole("alert")).toHaveTextContent("Seu plano permite até 5 equipes.");
    expect(within(dialog).getByRole("link", { name: "Fazer upgrade" })).toHaveAttribute("href", paths.plan());
    expect(await axeInAct(dialog)).toHaveNoViolations();
  });

  it("gerente vê só as suas equipes, sem criar, renomear nem excluir", async () => {
    await setup([], { isOwner: false, managedTeams: [{ teamId: 3, name: "Loja Centro" }] }, [team()]);

    expect(await screen.findByRole("link", { name: /^Loja Centro/ })).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Nova equipe" })).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /^Ações da equipe/ })).not.toBeInTheDocument();
  });
});

describe("TeamsPage — região da equipe (014, components.md §24.6)", () => {
  const REGIONS = [
    { regionId: 2, name: "Recife", teamCount: 0, holidayCount: 0 },
    { regionId: 1, name: "Curitiba", teamCount: 1, holidayCount: 1 },
  ];

  it("linha de apoio mostra a região antes dos colaboradores", async () => {
    await setup([], {}, [team({ region: { regionId: 1, name: "Curitiba" } })]);
    const link = await screen.findByRole("link", { name: /^Loja Centro/ });
    expect(link).toHaveTextContent(/Curitiba · /);
  });

  it("'Editar equipe' troca a região e manda só o regionId alterado; sem violações", async () => {
    const { api, user } = await setup([
      { method: "GET", url: "/api/companies/3/regions", response: jsonResponse(REGIONS) },
      {
        method: "PUT",
        url: "/api/companies/3/teams/3",
        response: jsonResponse(team({ region: { regionId: 1, name: "Curitiba" } })),
      },
    ]);
    await user.click(await screen.findByRole("button", { name: "Ações da equipe Loja Centro" }));
    const sheet = await screen.findByRole("dialog", { name: "Ações da equipe Loja Centro" });
    await user.click(within(sheet).getByRole("button", { name: /Editar equipe/ }));

    const dialog = await screen.findByRole("dialog", { name: "Editar equipe" });
    const select = await within(dialog).findByRole("combobox", { name: /Região/ });
    await waitFor(() => expect(select).not.toBeDisabled());
    const options = within(select)
      .getAllByRole("option")
      .map((option) => option.textContent);
    expect(options).toEqual(["Sem região", "Curitiba", "Recife"]);
    expect(await axeInAct(dialog)).toHaveNoViolations();

    await user.selectOptions(select, "1");
    await user.click(within(dialog).getByRole("button", { name: "Salvar" }));

    await waitFor(() => expect(api.requestsTo("/api/companies/3/teams/3", "PUT")).toHaveLength(1));
    expect(api.requestsTo("/api/companies/3/teams/3", "PUT")[0]?.body).toEqual({ name: "Loja Centro", regionId: 1 });
    expect(await screen.findByText("Equipe atualizada")).toBeInTheDocument();
  });

  it("sem mudar a região, o PUT não leva regionId", async () => {
    const { api, user } = await setup([
      { method: "GET", url: "/api/companies/3/regions", response: jsonResponse(REGIONS) },
      { method: "PUT", url: "/api/companies/3/teams/3", response: jsonResponse(team({ name: "Loja Sul" })) },
    ]);
    await user.click(await screen.findByRole("button", { name: "Ações da equipe Loja Centro" }));
    const sheet = await screen.findByRole("dialog", { name: "Ações da equipe Loja Centro" });
    await user.click(within(sheet).getByRole("button", { name: /Editar equipe/ }));
    const dialog = await screen.findByRole("dialog", { name: "Editar equipe" });
    const field = within(dialog).getByLabelText("Nome da equipe");
    await user.clear(field);
    await user.type(field, "Loja Sul");
    await user.click(within(dialog).getByRole("button", { name: "Salvar" }));

    await waitFor(() => expect(api.requestsTo("/api/companies/3/teams/3", "PUT")).toHaveLength(1));
    expect(api.requestsTo("/api/companies/3/teams/3", "PUT")[0]?.body).toEqual({ name: "Loja Sul" });
  });
});
