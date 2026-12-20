import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import RegionsPage from "../RegionsPage";
import RegionFormPage from "../RegionFormPage";
import { QUERY_VALUES, ROUTE_PATTERNS, paths } from "../../routes/paths";
import { emptyResponse, errorResponse, jsonResponse, mockFetch } from "../../test/fetchMock";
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
import type { Region } from "../../types/holiday";

const REGIONS: Region[] = [
  { regionId: 1, name: "Curitiba", teamCount: 2, holidayCount: 1 },
  { regionId: 2, name: "Recife", teamCount: 0, holidayCount: 0 },
];

const baseRoutes = (regions: Region[]): MockRoute[] => [
  { method: "GET", url: "/api/companies", response: jsonResponse([companySummary({ isOwner: true })]) },
  { method: "GET", url: "/api/companies/3", response: jsonResponse(companyInfo({ myAccess: myAccessInfo() })) },
  { method: "GET", url: "/api/companies/3/members/me", response: jsonResponse(memberInfo({ isOwner: true })) },
  { method: "GET", url: "/api/companies/3/regions", response: jsonResponse(regions) },
];

const setupList = async (routes: MockRoute[] = [], regions: Region[] = REGIONS) => {
  seedSession();
  const api = mockFetch([...routes, ...baseRoutes(regions)]);
  const user = userEvent.setup();
  const view = await renderRouteReady(<RegionsPage />, {
    path: ROUTE_PATTERNS.regions,
    initialEntry: paths.regions(),
  });
  return { api, user, view };
};

describe("RegionsPage (feature 014, components.md §24.5)", () => {
  it("lista com as contagens de uso; sem violações", async () => {
    const { view } = await setupList();
    const list = await screen.findByRole("list", { name: "Regiões" });
    const items = within(list).getAllByRole("listitem");
    expect(items[0]).toHaveTextContent("Curitiba");
    expect(items[0]).toHaveTextContent("2 equipes · 1 feriado");
    expect(items[1]).toHaveTextContent("Nenhuma equipe · nenhum feriado");
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("região em uso: 'Excluir' bloqueado com o motivo visível", async () => {
    const { api, user } = await setupList();
    await user.click(await screen.findByRole("button", { name: "Ações da região Curitiba" }));
    const sheet = await screen.findByRole("dialog", { name: "Curitiba" });
    const remove = within(sheet).getByRole("button", { name: "Excluir" });
    expect(remove).toHaveAttribute("aria-disabled", "true");
    expect(remove).toHaveAccessibleDescription(
      "Em uso por 2 equipes e 1 feriado. Tire a região das equipes e remova os feriados dela antes de excluir.",
    );
    await user.click(remove);
    expect(screen.queryByRole("dialog", { name: "Excluir região?" })).not.toBeInTheDocument();
    expect(api.requestsTo("/api/companies/3/regions/1", "DELETE")).toHaveLength(0);
  });

  it("região sem uso: confirma e exclui", async () => {
    const { api, user } = await setupList([
      { method: "DELETE", url: "/api/companies/3/regions/2", response: emptyResponse() },
    ]);
    await user.click(await screen.findByRole("button", { name: "Ações da região Recife" }));
    const sheet = await screen.findByRole("dialog", { name: "Recife" });
    await user.click(within(sheet).getByRole("button", { name: "Excluir" }));
    const confirm = await screen.findByRole("dialog", { name: "Excluir região?" });
    await user.click(within(confirm).getByRole("button", { name: "Excluir região" }));

    await waitFor(() => expect(api.requestsTo("/api/companies/3/regions/2", "DELETE")).toHaveLength(1));
    expect(await screen.findByText("Região excluída")).toBeInTheDocument();
    await waitFor(() => expect(screen.queryByRole("button", { name: "Ações da região Recife" })).not.toBeInTheDocument());
  });

  it("vazio: 'Nenhuma região cadastrada' com 'Nova região'", async () => {
    await setupList([], []);
    expect(await screen.findByRole("heading", { name: "Nenhuma região cadastrada" })).toBeInTheDocument();
    expect(screen.getAllByRole("link", { name: "Nova região" })[0]).toHaveAttribute("href", paths.regionNew());
  });
});

describe("RegionFormPage", () => {
  const setupForm = async (initialEntry: string, path: string, routes: MockRoute[] = []) => {
    seedSession();
    const api = mockFetch([...routes, ...baseRoutes(REGIONS)]);
    const user = userEvent.setup();
    const view = await renderRouteReady(<RegionFormPage />, {
      path,
      initialEntry,
      extraRoutes: [
        { path: ROUTE_PATTERNS.regions, element: <p>Lista de regiões</p> },
        { path: ROUTE_PATTERNS.holidayNew, element: <p>Novo feriado (destino)</p> },
      ],
    });
    return { api, user, view };
  };

  it("409: 'Já existe uma região com este nome.' no campo", async () => {
    const { user, view } = await setupForm(paths.regionNew(), ROUTE_PATTERNS.regionNew, [
      { method: "POST", url: "/api/companies/3/regions", response: errorResponse(409, "Nome duplicado") },
    ]);
    const field = await screen.findByLabelText("Nome da região");
    expect(await axeInAct(view.container)).toHaveNoViolations();
    await user.type(field, "Curitiba");
    await user.click(screen.getByRole("button", { name: "Criar região" }));
    await waitFor(() => expect(field).toHaveAccessibleDescription(expect.stringContaining("Já existe uma região com este nome.")));
    expect(field).toHaveFocus();
  });

  it("returnTo=holiday: 'Criar e voltar ao feriado' volta ao Novo feriado com a região", async () => {
    const { api, user } = await setupForm(
      paths.regionNew({ returnTo: QUERY_VALUES.returnHoliday }),
      ROUTE_PATTERNS.regionNew,
      [
        {
          method: "POST",
          url: "/api/companies/3/regions",
          response: jsonResponse({ regionId: 7, name: "Recife", teamCount: 0, holidayCount: 0 }, { status: 201 }),
        },
      ],
    );
    await user.type(await screen.findByLabelText("Nome da região"), "Recife");
    await user.click(screen.getByRole("button", { name: "Criar e voltar ao feriado" }));

    expect(await screen.findByText("Novo feriado (destino)")).toBeInTheDocument();
    expect(screen.getByTestId("location")).toHaveTextContent(paths.holidayNew({ regionId: 7 }));
    expect(api.requestsTo("/api/companies/3/regions", "POST")[0]?.body).toEqual({ name: "Recife" });
  });
});
