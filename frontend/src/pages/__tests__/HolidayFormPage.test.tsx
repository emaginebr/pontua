import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import HolidayFormPage, { HOLIDAY_DRAFT_KEY } from "../HolidayFormPage";
import { QUERY_VALUES, ROUTE_PATTERNS, paths } from "../../routes/paths";
import { errorResponse, jsonResponse, mockFetch } from "../../test/fetchMock";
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
import type { Holiday, Region } from "../../types/holiday";
import type { TeamInfo } from "../../types/team";

const REGIONS: Region[] = [
  { regionId: 2, name: "Recife", teamCount: 0, holidayCount: 0 },
  { regionId: 1, name: "Curitiba", teamCount: 2, holidayCount: 1 },
];

const TEAMS: TeamInfo[] = [
  {
    teamId: 4,
    name: "Loja Centro",
    collaborators: 3,
    managers: [],
    createdAt: "2026-01-01T00:00:00Z",
    region: { regionId: 1, name: "Curitiba" },
  },
];

const created = (overrides: Partial<Holiday> = {}): Holiday => ({
  holidayId: 30,
  date: "2026-03-19",
  name: "Dia de São José",
  scope: "company",
  region: null,
  team: null,
  national: false,
  ...overrides,
});

const setup = async (
  { regions = REGIONS, routes = [], initialEntry = paths.holidayNew({ year: 2026 }), path = ROUTE_PATTERNS.holidayNew }: {
    regions?: Region[];
    routes?: MockRoute[];
    initialEntry?: string;
    path?: string;
  } = {},
) => {
  seedSession();
  const api = mockFetch([
    ...routes,
    { method: "GET", url: "/api/companies", response: jsonResponse([companySummary({ isOwner: true })]) },
    { method: "GET", url: "/api/companies/3", response: jsonResponse(companyInfo({ myAccess: myAccessInfo() })) },
    { method: "GET", url: "/api/companies/3/members/me", response: jsonResponse(memberInfo({ isOwner: true })) },
    { method: "GET", url: "/api/companies/3/regions", response: jsonResponse(regions) },
    { method: "GET", url: "/api/companies/3/teams", response: jsonResponse(TEAMS) },
  ]);
  const user = userEvent.setup();
  const view = await renderRouteReady(<HolidayFormPage />, {
    path,
    initialEntry,
    extraRoutes: [
      { path: ROUTE_PATTERNS.holidays, element: <p>Lista de feriados</p> },
      { path: ROUTE_PATTERNS.regionNew, element: <p>Tela nova região</p> },
    ],
  });
  return { api, user, view };
};

const fillBasics = async (user: ReturnType<typeof userEvent.setup>, date = "2026-03-19", name = "Dia de São José") => {
  fireEvent.change(await screen.findByLabelText("Data"), { target: { value: date } });
  await user.type(screen.getByLabelText("Nome"), name);
};

afterEach(() => sessionStorage.clear());

describe("HolidayFormPage — criar (feature 014, components.md §24.4)", () => {
  it("valida no cliente (data e nome) sem chamar a API; sem violações", async () => {
    const { api, user, view } = await setup();
    await screen.findByRole("heading", { name: "Novo feriado" });
    await user.click(screen.getByRole("button", { name: "Cadastrar feriado" }));

    expect(screen.getByLabelText("Data")).toHaveAccessibleDescription(expect.stringContaining("Informe a data."));
    expect(screen.getByLabelText("Nome")).toHaveAccessibleDescription(expect.stringContaining("Informe o nome do feriado."));
    expect(screen.getByLabelText("Data")).toHaveFocus();
    expect(api.requestsTo("/api/companies/3/holidays", "POST")).toHaveLength(0);
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("empresa inteira: POST com scope company e volta para a lista com o toast", async () => {
    const { api, user } = await setup({
      routes: [{ method: "POST", url: "/api/companies/3/holidays", response: jsonResponse(created(), { status: 201 }) }],
    });
    await fillBasics(user);
    await user.click(screen.getByRole("button", { name: "Cadastrar feriado" }));

    expect(await screen.findByText("Lista de feriados")).toBeInTheDocument();
    expect(api.requestsTo("/api/companies/3/holidays", "POST")[0]?.body).toEqual({
      date: "2026-03-19",
      name: "Dia de São José",
      scope: "company",
      regionId: null,
      teamId: null,
    });
    expect(await screen.findByText("Feriado cadastrado")).toBeInTheDocument();
  });

  it("região: select em ordem alfabética; região sem equipes avisa; manda regionId", async () => {
    const { api, user } = await setup({
      routes: [
        {
          method: "POST",
          url: "/api/companies/3/holidays",
          response: jsonResponse(created({ scope: "region", region: { id: 2, name: "Recife" } }), { status: 201 }),
        },
      ],
    });
    await fillBasics(user);
    await user.click(screen.getByRole("radio", { name: "Região" }));

    // Escolher a abrangência sem escolher a região: erro no campo
    await user.click(screen.getByRole("button", { name: "Cadastrar feriado" }));
    const select = await screen.findByRole("combobox", { name: "Região" });
    expect(select).toHaveAccessibleDescription(expect.stringContaining("Escolha a região."));

    await waitFor(() => expect(select).toBeEnabled());
    const options = within(select)
      .getAllByRole("option")
      .map((option) => option.textContent);
    expect(options).toEqual(["Escolha a região", "Curitiba", "Recife"]);

    await user.selectOptions(select, "2");
    expect(screen.getByText(/O feriado só vale depois que você definir a região de uma equipe/)).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Cadastrar feriado" }));

    await screen.findByText("Lista de feriados");
    expect(api.requestsTo("/api/companies/3/holidays", "POST")[0]?.body).toMatchObject({ scope: "region", regionId: 2, teamId: null });
  });

  it("equipe: opções com a região entre parênteses e manda teamId", async () => {
    const { api, user } = await setup({
      routes: [
        {
          method: "POST",
          url: "/api/companies/3/holidays",
          response: jsonResponse(created({ scope: "team", team: { id: 4, name: "Loja Centro" } }), { status: 201 }),
        },
      ],
    });
    await fillBasics(user);
    await user.click(screen.getByRole("radio", { name: "Equipe" }));
    const select = await screen.findByRole("combobox", { name: "Equipe" });
    expect(within(select).getByRole("option", { name: "Loja Centro (Curitiba)" })).toBeInTheDocument();
    await user.selectOptions(select, "4");
    await user.click(screen.getByRole("button", { name: "Cadastrar feriado" }));

    await screen.findByText("Lista de feriados");
    expect(api.requestsTo("/api/companies/3/holidays", "POST")[0]?.body).toMatchObject({ scope: "team", teamId: 4, regionId: null });
  });

  it("sem regiões cadastradas: aviso com 'Cadastrar região' que guarda o rascunho; envio bloqueado", async () => {
    const { api, user } = await setup({ regions: [] });
    await fillBasics(user, "2026-06-13", "Santo Antônio");
    await user.click(screen.getByRole("radio", { name: "Região" }));

    expect(await screen.findByText("Nenhuma região cadastrada.")).toBeInTheDocument();
    expect(screen.queryByRole("combobox", { name: "Região" })).not.toBeInTheDocument();
    const submit = screen.getByRole("button", { name: "Cadastrar feriado" });
    expect(submit).toHaveAttribute("aria-disabled", "true");
    await user.click(submit);
    expect(api.requestsTo("/api/companies/3/holidays", "POST")).toHaveLength(0);

    const link = screen.getByRole("link", { name: "Cadastrar região" });
    expect(link).toHaveAttribute("href", paths.regionNew({ returnTo: QUERY_VALUES.returnHoliday }));
    await user.click(link);
    expect(await screen.findByText("Tela nova região")).toBeInTheDocument();
    expect(JSON.parse(sessionStorage.getItem(HOLIDAY_DRAFT_KEY) ?? "{}")).toEqual({
      date: "2026-06-13",
      name: "Santo Antônio",
      scope: "region",
    });
  });

  it("409: erro no campo Data com a data e o alvo, foco na data", async () => {
    const { user } = await setup({
      routes: [
        {
          method: "POST",
          url: "/api/companies/3/holidays",
          response: errorResponse(409, "Já existe um feriado nesta data."),
        },
      ],
    });
    await fillBasics(user);
    await user.click(screen.getByRole("button", { name: "Cadastrar feriado" }));

    const dateField = screen.getByLabelText("Data");
    await waitFor(() =>
      expect(dateField).toHaveAccessibleDescription(expect.stringContaining("Já existe um feriado em 19/03/2026 para a empresa inteira.")),
    );
    expect(dateField).toHaveFocus();
    expect(screen.queryByText("Lista de feriados")).not.toBeInTheDocument();
  });

  it("volta da 'Nova região' com regionId: recupera o rascunho e pré-escolhe a região", async () => {
    sessionStorage.setItem(HOLIDAY_DRAFT_KEY, JSON.stringify({ date: "2026-06-13", name: "Santo Antônio", scope: "region" }));
    await setup({ initialEntry: paths.holidayNew({ regionId: 1 }) });

    expect(await screen.findByLabelText("Data")).toHaveValue("2026-06-13");
    expect(screen.getByLabelText("Nome")).toHaveValue("Santo Antônio");
    expect(screen.getByRole("radio", { name: "Região" })).toBeChecked();
    const select = await screen.findByRole("combobox", { name: "Região" });
    await waitFor(() => expect(select).toHaveValue("1"));
    expect(sessionStorage.getItem(HOLIDAY_DRAFT_KEY)).toBeNull();
  });
});

describe("HolidayFormPage — renomear", () => {
  const EXISTING = created({ holidayId: 30, date: "2026-03-19", scope: "region", region: { id: 1, name: "Curitiba" } });

  it("resumo só leitura (data e abrangência) + nome; PUT só com o nome", async () => {
    const { api, user, view } = await setup({
      path: ROUTE_PATTERNS.holidayEdit,
      initialEntry: paths.holidayEdit(30, 2026),
      routes: [
        { method: "GET", url: "/api/companies/3/holidays?year=2026", response: jsonResponse([EXISTING]) },
        { method: "PUT", url: "/api/companies/3/holidays/30", response: jsonResponse({ ...EXISTING, name: "São José" }) },
      ],
    });
    await screen.findByRole("heading", { name: "Renomear feriado" });
    const field = await screen.findByLabelText("Nome");
    expect(field).toHaveValue("Dia de São José");
    expect(screen.getByText(/quinta-feira, 19 de março de 2026/)).toBeInTheDocument();
    expect(screen.getByText("Região Curitiba")).toBeInTheDocument();
    expect(screen.queryByLabelText("Data")).not.toBeInTheDocument();
    expect(await axeInAct(view.container)).toHaveNoViolations();

    await user.clear(field);
    await user.type(field, "São José");
    await user.click(screen.getByRole("button", { name: "Salvar nome" }));

    await screen.findByText("Lista de feriados");
    expect(api.requestsTo("/api/companies/3/holidays/30", "PUT")[0]?.body).toEqual({ name: "São José" });
  });

  it("feriado que não está na lista do ano: 'Feriado não encontrado'", async () => {
    await setup({
      path: ROUTE_PATTERNS.holidayEdit,
      initialEntry: paths.holidayEdit(99, 2026),
      routes: [{ method: "GET", url: "/api/companies/3/holidays?year=2026", response: jsonResponse([EXISTING]) }],
    });
    expect(await screen.findByRole("heading", { name: "Feriado não encontrado" })).toBeInTheDocument();
  });
});
