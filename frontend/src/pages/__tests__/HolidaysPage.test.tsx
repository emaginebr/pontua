import { act, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import HolidaysPage from "../HolidaysPage";
import { ROUTE_PATTERNS, paths } from "../../routes/paths";
import { emptyResponse, jsonResponse, mockFetch } from "../../test/fetchMock";
import type { FetchMock, MockRoute } from "../../test/fetchMock";
import {
  axeInAct,
  companyInfo,
  companySummary,
  memberInfo,
  myAccessInfo,
  renderRouteReady,
  seedSession,
} from "../../test/renderWithProviders";
import { TIME_ZONE } from "../../test/fixtures";
import type { Holiday } from "../../types/holiday";
import { addDays, todayInZone } from "../../utils/dateTime";

const TODAY = todayInZone(TIME_ZONE);
const YEAR = Number(TODAY.slice(0, 4));

const holiday = (overrides: Partial<Holiday> = {}): Holiday => ({
  holidayId: 1,
  date: `${YEAR}-01-01`,
  name: "Confraternização Universal",
  scope: "company",
  region: null,
  team: null,
  national: true,
  ...overrides,
});

const PAST = holiday({ holidayId: 1, date: addDays(TODAY, -10), name: "Feriado passado" });
const NEXT = holiday({ holidayId: 2, date: addDays(TODAY, 1), name: "Feriado seguinte", national: false });
const LATER = holiday({
  holidayId: 3,
  date: addDays(TODAY, 2),
  name: "Aniversário da cidade",
  scope: "region",
  region: { id: 7, name: "Curitiba" },
  national: false,
});
/** Datas fora do ano corrente seriam filtradas pelo servidor; aqui só valem as do ano. */
const sameYear = (list: Holiday[]) => list.filter((item) => item.date.startsWith(String(YEAR)));

const holidaysUrl = (year: number) => `/api/companies/3/holidays?year=${year}`;
/** GETs da lista de um ano (`requestsTo` compara só o caminho, sem a query). */
const yearGets = (api: FetchMock, year: number) =>
  api.requestsTo("/api/companies/3/holidays", "GET").filter((request) => request.path === holidaysUrl(year));

const setup = async (list: Holiday[], routes: MockRoute[] = [], initialEntry = paths.holidays()) => {
  seedSession();
  const api = mockFetch([
    ...routes,
    { method: "GET", url: "/api/companies", response: jsonResponse([companySummary({ isOwner: true })]) },
    { method: "GET", url: "/api/companies/3", response: jsonResponse(companyInfo({ myAccess: myAccessInfo() })) },
    { method: "GET", url: "/api/companies/3/members/me", response: jsonResponse(memberInfo({ isOwner: true })) },
    { method: "GET", url: holidaysUrl(YEAR), response: jsonResponse(list) },
    { method: "GET", url: holidaysUrl(YEAR + 1), response: jsonResponse([]) },
  ]);
  const user = userEvent.setup();
  const view = await renderRouteReady(<HolidaysPage />, { path: ROUTE_PATTERNS.holidays, initialEntry });
  return { api, user, view };
};

describe("HolidaysPage (feature 014, components.md §24.3)", () => {
  it("lista do ano em ordem, com abrangência, 'Nacional' e 'Próximo'; sem violações", async () => {
    const list = sameYear([PAST, NEXT, LATER]);
    const { view } = await setup(list);

    const ul = await screen.findByRole("list", { name: `Feriados de ${YEAR}` });
    const items = within(ul).getAllByRole("listitem");
    expect(items).toHaveLength(list.length);
    const names = items.map((item) => item.textContent ?? "");
    list.forEach((item, index) => expect(names[index]).toContain(item.name));

    const nextItem = items.find((item) => item.textContent?.includes(NEXT.name));
    if (nextItem) expect(within(nextItem).getByText("Próximo")).toBeInTheDocument();
    const pastItem = items.find((item) => item.textContent?.includes(PAST.name));
    if (pastItem) {
      expect(within(pastItem).queryByText("Próximo")).not.toBeInTheDocument();
      expect(within(pastItem).getByText(/Empresa inteira · Nacional/)).toBeInTheDocument();
    }
    const laterItem = items.find((item) => item.textContent?.includes(LATER.name));
    if (laterItem) expect(within(laterItem).getByText("Região Curitiba")).toBeInTheDocument();

    expect(screen.getByRole("link", { name: "Novo feriado" })).toHaveAttribute("href", paths.holidayNew({ year: YEAR }));
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("vazio: EmptyState com importar e 'Novo feriado'; sem violações", async () => {
    const { view } = await setup([]);
    expect(await screen.findByRole("heading", { name: `Nenhum feriado em ${YEAR}` })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: `Adicionar feriados nacionais de ${YEAR}` })).toBeInTheDocument();
    expect(screen.getAllByRole("link", { name: "Novo feriado" }).length).toBeGreaterThan(0);
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("importar: 'N feriados adicionados' + 'M já estavam na lista.' e recarrega o ano", async () => {
    const { api, user } = await setup([], [
      { method: "POST", url: `/api/companies/3/holidays/national?year=${YEAR}`, response: jsonResponse({ added: 12, skipped: 2 }) },
    ]);
    await user.click(await screen.findByRole("button", { name: `Adicionar feriados nacionais de ${YEAR}` }));

    expect(await screen.findByText("12 feriados adicionados")).toBeInTheDocument();
    expect(screen.getByText("2 já estavam na lista.")).toBeInTheDocument();
    await waitFor(() => expect(yearGets(api, YEAR).length).toBeGreaterThan(1));
  });

  it("importar de novo sem nada novo: 'Nenhum feriado novo'", async () => {
    const { user } = await setup([], [
      { method: "POST", url: `/api/companies/3/holidays/national?year=${YEAR}`, response: jsonResponse({ added: 0, skipped: 14 }) },
    ]);
    await user.click(await screen.findByRole("button", { name: `Adicionar feriados nacionais de ${YEAR}` }));
    expect(await screen.findByText("Nenhum feriado novo")).toBeInTheDocument();
    expect(screen.getByText(`Os feriados nacionais de ${YEAR} já estão na lista.`)).toBeInTheDocument();
  });

  it("seletor de ano troca a lista e o endereço", async () => {
    const { api, user } = await setup([]);
    await screen.findByRole("heading", { name: `Nenhum feriado em ${YEAR}` });
    await user.click(screen.getByRole("button", { name: `Próximo ano, ${YEAR + 1}` }));
    expect(await screen.findByRole("heading", { name: `Nenhum feriado em ${YEAR + 1}` })).toBeInTheDocument();
    expect(yearGets(api, YEAR + 1)).toHaveLength(1);
  });

  it("remover: confirmação com nome, data e alvo; DELETE e some da lista", async () => {
    const target = holiday({ holidayId: 5, date: `${YEAR}-12-25`, name: "Natal" });
    const { api, user } = await setup([target], [
      { method: "DELETE", url: "/api/companies/3/holidays/5", response: emptyResponse() },
    ]);
    await user.click(await screen.findByRole("button", { name: /^Ações de Natal,/ }));
    const sheet = await screen.findByRole("dialog");
    expect(within(sheet).getByRole("link", { name: "Renomear" })).toHaveAttribute("href", paths.holidayEdit(5));
    await user.click(within(sheet).getByRole("button", { name: "Remover" }));

    const confirm = await screen.findByRole("dialog", { name: "Remover feriado?" });
    expect(confirm).toHaveTextContent("deixa de ser feriado para a empresa inteira");
    await user.click(within(confirm).getByRole("button", { name: "Remover feriado" }));

    await waitFor(() => expect(api.requestsTo("/api/companies/3/holidays/5", "DELETE")).toHaveLength(1));
    expect(await screen.findByText("Feriado removido")).toBeInTheDocument();
    await waitFor(() => expect(screen.queryByRole("button", { name: /^Ações de Natal,/ })).not.toBeInTheDocument());
  });

  it("sem rede com a lista carregada: ações com aria-disabled e 'Disponível com conexão'", async () => {
    const target = holiday({ holidayId: 5, date: `${YEAR}-12-25`, name: "Natal" });
    await setup([target]);
    await screen.findByRole("list", { name: `Feriados de ${YEAR}` });
    act(() => {
      window.dispatchEvent(new Event("offline"));
    });

    const importButton = screen.getByRole("button", { name: `Adicionar feriados nacionais de ${YEAR}` });
    await waitFor(() => expect(importButton).toHaveAttribute("aria-disabled", "true"));
    expect(screen.getByText("Disponível com conexão")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: /^Novo feriado/ })).toHaveAttribute("aria-disabled", "true");
    expect(screen.getByRole("button", { name: /^Ações de Natal, .*\(disponível com conexão\)$/ })).toHaveAttribute(
      "aria-disabled",
      "true",
    );
  });
});
