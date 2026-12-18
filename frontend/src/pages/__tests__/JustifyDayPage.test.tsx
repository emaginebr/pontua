import { act, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import JustifyDayPage from "../JustifyDayPage";
import { PageHeader } from "../../components/PageHeader";
import { Toaster } from "../../components/Toaster";
import { QUERY, ROUTE_PATTERNS, paths } from "../../routes/paths";
import { errorResponse, jsonResponse, mockFetch } from "../../test/fetchMock";
import type { MockRoute } from "../../test/fetchMock";
import { TODAY, YESTERDAY, dayJustification, hoursSummary } from "../../test/fixtures";
import {
  AppProviders,
  LocationDisplay,
  axeInAct,
  companyInfo,
  companySummary,
  memberInfo,
  myAccessInfo,
  seedSession,
  waitForAppReady,
} from "../../test/renderWithProviders";
import type { MyAccessInfo } from "../../types/company";
import type { MemberInfo } from "../../types/member";
import { addDays, formatYmdLong, formatYmdShort } from "../../utils/dateTime";

const lowerFirst = (text: string): string => text.charAt(0).toLocaleLowerCase("pt-BR") + text.slice(1);
const titleOf = (date: string) => `Justificar ${lowerFirst(formatYmdLong(date))}`;

/** Colaborador comum (memberId 12), não responsável: pede justificativa. */
const MEMBER: Partial<MyAccessInfo> = { memberId: 12, isOwner: false, managedTeams: [] };
/** Gerente da Loja Centro (memberId 30). */
const MANAGER: Partial<MyAccessInfo> = { memberId: 30, isOwner: false, managedTeams: [{ teamId: 3, name: "Loja Centro" }] };

const bia = (overrides: Partial<MemberInfo> = {}): MemberInfo =>
  memberInfo({
    memberId: 21,
    userId: 40,
    name: "Bia Souza",
    email: "bia@ex.com",
    isOwner: false,
    teams: [{ teamId: 3, name: "Loja Centro" }],
    position: { positionId: 4, name: "Atendente" },
    joinedAt: `${addDays(TODAY, -60)}T12:00:00Z`,
    ...overrides,
  });

/** Origem fictícia: só o `h1` e o endereço (com a query) para conferir a volta. */
const Origin = () => <h1>Origem</h1>;

interface SetupOptions {
  access?: Partial<MyAccessInfo>;
  member?: MemberInfo;
  routes?: MockRoute[];
  /** Endereço da página de justificativa */
  target: string;
  /** Tela de origem (`state.from`); ausente = link direto (sem histórico) */
  from?: string;
}

const setup = async ({ access = MEMBER, member = bia(), routes = [], target, from }: SetupOptions) => {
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
    { method: "GET", url: "/api/companies/3", response: jsonResponse(companyInfo({ manualRetroDays: 30, myAccess })) },
    {
      method: "GET",
      url: "/api/companies/3/members/me",
      response: jsonResponse(
        memberInfo({ memberId: myAccess.memberId, isOwner: myAccess.isOwner, joinedAt: `${addDays(TODAY, -90)}T12:00:00Z` }),
      ),
    },
    { method: "GET", url: `/api/companies/3/members/${member.memberId}`, response: jsonResponse(member) },
    { method: "GET", url: "/api/companies/3/punches/me", response: jsonResponse([]) },
    { method: "GET", url: "/api/companies/3/summary/me", response: jsonResponse(hoursSummary()) },
    { method: "GET", url: "/api/companies/3/teams/3/collaborators", response: jsonResponse([]) },
    { method: "GET", url: "/api/companies/3/approvals", response: jsonResponse([]) },
  ]);
  const entries = from ? [from, { pathname: target, state: { from } }] : [target];
  const view = render(
    <AppProviders>
      <MemoryRouter initialEntries={entries} initialIndex={entries.length - 1}>
        <Routes>
          <Route path={ROUTE_PATTERNS.history} element={<Origin />} />
          <Route path={ROUTE_PATTERNS.collaboratorPunches} element={<Origin />} />
          <Route path={ROUTE_PATTERNS.justifyDay} element={<JustifyDayPage />} />
          <Route path={ROUTE_PATTERNS.collaboratorJustifyDay} element={<JustifyDayPage />} />
        </Routes>
        <LocationDisplay />
        <Toaster />
      </MemoryRouter>
    </AppProviders>,
  );
  await waitForAppReady();
  return { api, view, user: userEvent.setup() };
};

const location = () => screen.getByTestId("location").textContent ?? "";
const HISTORY_ORIGIN = paths.history({ [QUERY.filter]: "issues", [QUERY.month]: TODAY.slice(0, 7) });

// O `PageHeader` só leva o foco ao `h1` depois da primeira tela (como numa troca de rota real)
beforeAll(() => {
  const { unmount } = render(<PageHeader title="Primeira tela" />);
  unmount();
});

describe("JustifyDayPage — histórico (`/history/days/:date/justify`)", () => {
  it("modo pedido: h1 com a data e foco nele, título da aba, link de volta, formulário e ações, sem violações", async () => {
    const { view } = await setup({ target: paths.justifyDay(YESTERDAY), from: HISTORY_ORIGIN });

    const heading = await screen.findByRole("heading", { level: 1, name: titleOf(YESTERDAY) });
    await waitFor(() => expect(heading).toHaveFocus());
    expect(document.title).toBe(`Justificar ${formatYmdShort(YESTERDAY)} · Pontua`);
    expect(screen.getByText("Escolha o motivo. O pedido vai para o responsável aprovar.")).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Histórico" })).toHaveAttribute("href", HISTORY_ORIGIN);
    expect(within(screen.getByRole("group", { name: "Tipo" })).getAllByRole("radio")).toHaveLength(3);
    expect(screen.getByRole("button", { name: "Cancelar" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Enviar pedido" })).toHaveAttribute("form", "justify-day-form");
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("envia o pedido: POST me, toast e volta para a origem com período e situação", async () => {
    const created = dayJustification({ date: YESTERDAY, type: "medical", status: "pending" });
    const { api, user } = await setup({
      target: paths.justifyDay(YESTERDAY),
      from: HISTORY_ORIGIN,
      routes: [{ method: "POST", url: "/api/companies/3/justifications/me", response: jsonResponse(created, { status: 201 }) }],
    });

    await user.click(await screen.findByRole("radio", { name: /Justificativa médica/ }));
    await user.type(screen.getByLabelText(/Observação/), "Consulta às 10h");
    await user.click(screen.getByRole("button", { name: "Enviar pedido" }));

    expect(await screen.findByText("Pedido enviado")).toBeInTheDocument();
    expect(api.requestsTo("/api/companies/3/justifications/me", "POST")[0]?.body).toEqual({
      date: YESTERDAY,
      type: "medical",
      note: "Consulta às 10h",
    });
    await waitFor(() => expect(location()).toBe(HISTORY_ORIGIN));
    expect(screen.getByRole("heading", { level: 1, name: "Origem" })).toBeInTheDocument();
    // Aviso de pendências da tela de ponto (011) recarregado
    expect(api.requestsTo("/api/companies/3/punches/me", "GET").length).toBeGreaterThan(0);
  });

  it("'Cancelar' e o link de volta retornam à origem sem enviar", async () => {
    const { api, user } = await setup({ target: paths.justifyDay(YESTERDAY), from: HISTORY_ORIGIN });
    await user.click(await screen.findByRole("button", { name: "Cancelar" }));
    await waitFor(() => expect(location()).toBe(HISTORY_ORIGIN));
    expect(api.requestsTo("/api/companies/3/justifications/me", "POST")).toHaveLength(0);
  });

  it("link direto (sem origem): o link de volta vai para o Histórico", async () => {
    const { user } = await setup({ target: paths.justifyDay(YESTERDAY) });
    const back = await screen.findByRole("link", { name: "Histórico" });
    expect(back).toHaveAttribute("href", paths.history());
    await user.click(back);
    await waitFor(() => expect(location()).toBe(paths.history()));
  });

  it("dono justifica o próprio dia direto (R-04)", async () => {
    await setup({ access: myAccessInfo(), target: paths.justifyDay(YESTERDAY), from: HISTORY_ORIGIN });
    expect(await screen.findByText(/Como você é o responsável/)).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Justificar dia" })).toBeInTheDocument();
  });

  it("data inválida: aviso e 'Voltar para Histórico', sem formulário nem barra", async () => {
    const { view, user } = await setup({ target: paths.justifyDay("2026-02-31"), from: HISTORY_ORIGIN });
    expect(await screen.findByRole("heading", { level: 2, name: "Não encontramos este dia." })).toBeInTheDocument();
    expect(screen.queryByRole("radio")).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Enviar pedido" })).not.toBeInTheDocument();
    expect(await axeInAct(view.container)).toHaveNoViolations();
    await user.click(screen.getByRole("button", { name: "Voltar para Histórico" }));
    await waitFor(() => expect(location()).toBe(HISTORY_ORIGIN));
  });

  it("dia fora da janela: aviso no lugar do formulário", async () => {
    await setup({ target: paths.justifyDay(addDays(TODAY, -45)), from: HISTORY_ORIGIN });
    expect(await screen.findByText("Este dia está fora do período em que dá para justificar.")).toBeInTheDocument();
    expect(screen.queryByRole("radio")).not.toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Voltar para Histórico" })).toBeInTheDocument();
  });

  it("sem conexão: campos continuam, ação primária indisponível com 'Disponível com conexão'", async () => {
    const { api, user } = await setup({ target: paths.justifyDay(YESTERDAY), from: HISTORY_ORIGIN });
    await screen.findByRole("radio", { name: /Feriado/ });
    act(() => {
      window.dispatchEvent(new Event("offline"));
    });

    const submit = screen.getByRole("button", { name: "Enviar pedido" });
    await waitFor(() => expect(submit).toHaveAttribute("aria-disabled", "true"));
    expect(screen.getByText("Disponível com conexão")).toBeInTheDocument();
    expect(submit).toHaveAccessibleDescription("Disponível com conexão");
    await user.click(screen.getByRole("radio", { name: /Feriado/ }));
    expect(screen.getByRole("radio", { name: /Feriado/ })).toBeChecked();
    await user.click(submit);
    expect(api.requestsTo("/api/companies/3/justifications/me", "POST")).toHaveLength(0);
  });

  it("enviar sem tipo mostra o erro e não sai da tela", async () => {
    const { api, user } = await setup({ target: paths.justifyDay(YESTERDAY), from: HISTORY_ORIGIN });
    await user.click(await screen.findByRole("button", { name: "Enviar pedido" }));
    expect(await screen.findByText("Escolha o tipo da justificativa.")).toBeInTheDocument();
    expect(screen.getAllByRole("radio")[0]).toHaveFocus();
    expect(api.requestsTo("/api/companies/3/justifications/me", "POST")).toHaveLength(0);
    expect(location()).toBe(paths.justifyDay(YESTERDAY));
  });

  it("403 mostra o aviso no topo do card e continua na página", async () => {
    const { user } = await setup({
      target: paths.justifyDay(YESTERDAY),
      from: HISTORY_ORIGIN,
      routes: [{ method: "POST", url: "/api/companies/3/justifications/me", response: errorResponse(403, "") }],
    });
    await user.click(await screen.findByRole("radio", { name: /Dispensa/ }));
    await user.click(screen.getByRole("button", { name: "Enviar pedido" }));
    expect(await screen.findByRole("alert")).toHaveTextContent("Você não tem permissão para justificar este dia.");
    expect(location()).toBe(paths.justifyDay(YESTERDAY));
  });

  it("409: avisa em toast e volta para a origem", async () => {
    const { user } = await setup({
      target: paths.justifyDay(YESTERDAY),
      from: HISTORY_ORIGIN,
      routes: [
        { method: "POST", url: "/api/companies/3/justifications/me", response: errorResponse(409, "Já existe justificativa.") },
      ],
    });
    await user.click(await screen.findByRole("radio", { name: /Feriado/ }));
    await user.click(screen.getByRole("button", { name: "Enviar pedido" }));
    expect(await screen.findByText("Este dia já tem uma justificativa")).toBeInTheDocument();
    await waitFor(() => expect(location()).toBe(HISTORY_ORIGIN));
  });
});

describe("JustifyDayPage — colaborador (`/teams/:teamId/members/:memberId/days/:date/justify`)", () => {
  const ORIGIN = paths.collaboratorPunches(3, 21, { [QUERY.filter]: "issues" });

  it("gerente registra direto: nome no link e na descrição, POST do membro, toast e volta", async () => {
    const created = dayJustification({ memberId: 21, date: YESTERDAY, type: "dayOff", status: "approved" });
    const { api, view, user } = await setup({
      access: MANAGER,
      target: paths.collaboratorJustifyDay(3, 21, YESTERDAY),
      from: ORIGIN,
      routes: [{ method: "POST", url: "/api/companies/3/members/21/justifications", response: jsonResponse(created, { status: 201 }) }],
    });

    expect(await screen.findByRole("link", { name: "Bia Souza" })).toHaveAttribute("href", ORIGIN);
    expect(screen.getByRole("heading", { level: 1, name: titleOf(YESTERDAY) })).toBeInTheDocument();
    expect(screen.getByText(/fica justificado na hora/)).toBeInTheDocument();
    expect(await axeInAct(view.container)).toHaveNoViolations();

    await user.click(screen.getByRole("radio", { name: /Dispensa/ }));
    await user.click(screen.getByRole("button", { name: "Justificar dia" }));

    expect(await screen.findByText("Dia justificado")).toBeInTheDocument();
    expect(api.requestsTo("/api/companies/3/members/21/justifications", "POST")[0]?.body).toEqual({
      date: YESTERDAY,
      type: "dayOff",
      note: null,
    });
    await waitFor(() => expect(location()).toBe(ORIGIN));
  });

  it("link direto: volta para Pontos do colaborador", async () => {
    const { user } = await setup({ access: MANAGER, target: paths.collaboratorJustifyDay(3, 21, YESTERDAY) });
    await user.click(await screen.findByRole("button", { name: "Cancelar" }));
    await screen.findByRole("heading", { level: 1, name: "Origem" });
    expect(location()).toBe(paths.collaboratorPunches(3, 21));
  });

  it("dia antes da entrada do colaborador: aviso no lugar do formulário", async () => {
    await setup({ access: MANAGER, target: paths.collaboratorJustifyDay(3, 21, addDays(TODAY, -61)), from: ORIGIN });
    expect(await screen.findByText("Bia Souza ainda não fazia parte da empresa neste dia.")).toBeInTheDocument();
    expect(screen.queryByRole("radio")).not.toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Voltar para Bia Souza" })).toBeInTheDocument();
  });

  it("gerente no próprio dia: sem permissão", async () => {
    await setup({
      access: { ...MANAGER, memberId: 21 },
      target: paths.collaboratorJustifyDay(3, 21, YESTERDAY),
      from: ORIGIN,
    });
    expect(await screen.findByText("Você não tem permissão para justificar este dia.")).toBeInTheDocument();
    expect(screen.queryByRole("radio")).not.toBeInTheDocument();
  });

  it("colaborador inválido: 'Colaborador não encontrado'", async () => {
    await setup({ access: MANAGER, target: paths.collaboratorJustifyDay(3, "abc", YESTERDAY) });
    expect(await screen.findByText("Colaborador não encontrado")).toBeInTheDocument();
    expect(screen.queryByRole("radio")).not.toBeInTheDocument();
  });
});
