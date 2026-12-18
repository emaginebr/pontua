import { act, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { ReactElement, ReactNode } from "react";
import { Link, useLocation } from "react-router-dom";
import CollaboratorPunchesPage from "../CollaboratorPunchesPage";
import { AppShell } from "../../components/AppShell";
import { FooterToaster } from "../../components/Toaster";
import { DESKTOP_QUERY } from "../../hooks/useMediaQuery";
import { setMatchMedia } from "../../test/matchMedia";
import { QUERY, QUERY_VALUES, ROUTE_PATTERNS, paths } from "../../routes/paths";
import { errorResponse, jsonResponse, mockFetch } from "../../test/fetchMock";
import type { MockRoute, RecordedRequest } from "../../test/fetchMock";
import { YESTERDAY, dayJustification, dayRecord, hoursSummary, punch } from "../../test/fixtures";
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
import type { DayJustification } from "../../types/justification";
import type { MemberInfo } from "../../types/member";
import type { DayRecord, PunchInfo } from "../../types/punch";
import type { CollaboratorStatus } from "../../types/team";
import { formatYmdShort } from "../../utils/dateTime";

const ROUTE = ROUTE_PATTERNS.collaboratorPunches;

/** Gerente da Loja Centro (memberId 30), não responsável. */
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
    positionHistory: [{ positionId: 4, name: "Atendente", effectiveFrom: "2026-11-03" }],
    scheduleHistory: [],
    ...overrides,
  });

const collaborator = (overrides: Partial<CollaboratorStatus> = {}): CollaboratorStatus => ({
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

const pendingExit = (overrides: Partial<PunchInfo> = {}): PunchInfo =>
  punch({
    punchId: 901,
    memberId: 21,
    kind: "manual",
    status: "pending",
    pendingReason: "manual",
    periodName: "Saída",
    localTime: "18:00",
    justification: "Fechei o caixa e esqueci de marcar.",
    countsAsWorked: false,
    workDate: YESTERDAY,
    ...overrides,
  });

const dayWith = (exit: PunchInfo): DayRecord =>
  dayRecord({
    date: YESTERDAY,
    hasPending: exit.status === "pending",
    periods: [
      { sequence: 1, name: "Entrada", expectedTime: "08:00", punchId: 900 },
      { sequence: 2, name: "Saída", expectedTime: "18:00", punchId: exit.punchId },
    ],
    punches: [punch({ punchId: 900, memberId: 21, periodName: "Entrada", localTime: "08:00" }), exit],
  });

const filterOf = (request: RecordedRequest): string | null =>
  new URL(request.path, "http://localhost").searchParams.get("filter");

interface SetupOptions {
  access?: Partial<MyAccessInfo>;
  member?: MemberInfo;
  collaborators?: CollaboratorStatus[];
  initialEntry?: string;
  routes?: MockRoute[];
  /** Dias devolvidos por filtro (`all`, `pending`, `manual`) */
  daysFor?: (filter: string, request: RecordedRequest) => DayRecord[];
  /** Renderiza dentro da casca (navegação) */
  shell?: boolean;
  /** Monta o Toaster do rodapé (celular) e um conteúdo extra antes da tela */
  footer?: boolean;
  before?: ReactNode;
  /** Rotas de destino (ex.: a página de justificativa) */
  extraRoutes?: Array<{ path: string; element: ReactElement }>;
}

/** Destino de navegação: mostra a origem recebida em `state.from`. */
const StateProbe = () => {
  const { state } = useLocation();
  const from = typeof state === "object" && state !== null && "from" in state ? String(state.from) : "";
  return <span data-testid="state-from">{from}</span>;
};

const setup = async ({
  access = MANAGER,
  member = bia(),
  collaborators = [collaborator()],
  initialEntry = paths.collaboratorPunches(3, member.memberId),
  routes = [],
  daysFor = (filter) => (filter === "manual" ? [] : [dayWith(pendingExit())]),
  shell = false,
  footer = false,
  before = null,
  extraRoutes,
}: SetupOptions = {}) => {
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
    { method: "GET", url: "/api/companies/3/members/me", response: jsonResponse(memberInfo({ memberId: myAccess.memberId, isOwner: myAccess.isOwner })) },
    { method: "GET", url: `/api/companies/3/members/${member.memberId}`, response: jsonResponse(member) },
    {
      method: "GET",
      url: `/api/companies/3/members/${member.memberId}/punches`,
      response: (request) => jsonResponse(daysFor(filterOf(request) ?? "all", request)),
    },
    { method: "GET", url: `/api/companies/3/members/${member.memberId}/summary`, response: jsonResponse(hoursSummary()) },
    { method: "GET", url: "/api/companies/3/teams/3/collaborators", response: jsonResponse(collaborators) },
    { method: "GET", url: "/api/companies/3/approvals", response: jsonResponse([]) },
  ]);
  const page = shell ? (
    <AppShell>
      <CollaboratorPunchesPage />
    </AppShell>
  ) : footer ? (
    <>
      <FooterToaster />
      {before}
      <CollaboratorPunchesPage />
    </>
  ) : (
    <CollaboratorPunchesPage />
  );
  const view = await renderRouteReady(page, { path: ROUTE, initialEntry, extraRoutes });
  await screen.findByRole("heading", { level: 1, name: new RegExp(`^${member.name}`) });
  return { api, view, user: userEvent.setup() };
};

const location = () => screen.getByTestId("location").textContent ?? "";
const punchRequests = (api: { requestsTo: (path: string, method?: string) => RecordedRequest[] }) =>
  api.requestsTo("/api/companies/3/members/21/punches", "GET");

describe("CollaboratorPunchesPage", () => {
  it("mostra cabeçalho, situação de hoje, totais, filtros e a pendência com aprovar/rejeitar, sem violações", async () => {
    const { view } = await setup();

    expect(screen.getByRole("link", { name: "Loja Centro" })).toHaveAttribute("href", paths.appTeams({ [QUERY.team]: 3 }));
    expect(screen.getByText("Atendente · Loja Centro")).toBeInTheDocument();
    expect(await screen.findByText("Em jornada")).toBeInTheDocument();
    // A-3: selo de pendências ao lado da situação de hoje (ícone + texto)
    expect(screen.getByText("1 pendência")).toBeInTheDocument();
    expect(screen.getByRole("radiogroup", { name: "Situação" })).toBeInTheDocument();
    expect(screen.getByRole("radio", { name: "Todas" })).toBeChecked();
    expect(await screen.findByRole("region", { name: "Totais do período" })).toBeInTheDocument();
    expect(await screen.findByRole("button", { name: "Aprovar Saída 18:00 de Bia Souza" })).toBeEnabled();
    expect(screen.getByRole("button", { name: "Rejeitar Saída 18:00 de Bia Souza" })).toBeEnabled();
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("navegação: \"Início\" fica ativo (aria-current) no menu lateral e na barra inferior, sem violações (A-1)", async () => {
    const { view } = await setup({ shell: true });

    // Menu lateral e barra inferior estão no DOM (o CSS escolhe qual aparece)
    const home = screen.getAllByRole("link", { name: "Início" });
    expect(home).toHaveLength(2);
    home.forEach((link) => {
      expect(link).toHaveAttribute("href", paths.app());
      expect(link).toHaveAttribute("aria-current", "page");
    });
    screen.getAllByRole("link", { name: /^(Histórico|Aprovações|Equipes|Empresa)/ }).forEach((link) => {
      expect(link).not.toHaveAttribute("aria-current");
    });
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("filtros alteram a URL e a chamada; vazio por filtro volta para \"Todas\"", async () => {
    const { api, user } = await setup();
    await screen.findByRole("button", { name: "Aprovar Saída 18:00 de Bia Souza" });
    expect(filterOf(punchRequests(api)[0] as RecordedRequest)).toBeNull();

    await user.click(screen.getByRole("radio", { name: "Aguardando aprovação" }));
    expect(location()).toContain(`${QUERY.filter}=pending`);
    await waitFor(() => expect(punchRequests(api).some((request) => filterOf(request) === "pending")).toBe(true));

    // Feature 011: "Com pendência" = `issues`
    await user.click(screen.getByRole("radio", { name: "Com pendência" }));
    expect(location()).toContain(`${QUERY.filter}=issues`);
    await waitFor(() => expect(punchRequests(api).some((request) => filterOf(request) === "issues")).toBe(true));

    await user.click(screen.getByRole("radio", { name: "Manuais" }));
    expect(location()).toContain(`${QUERY.filter}=manual`);
    expect(await screen.findByRole("heading", { name: "Nenhuma marcação manual neste período." })).toBeInTheDocument();
    expect(punchRequests(api).some((request) => filterOf(request) === "manual")).toBe(true);

    await user.click(screen.getByRole("button", { name: "Ver todas" }));
    expect(location()).not.toContain(`${QUERY.filter}=`);
    expect(screen.getByRole("radio", { name: "Todas" })).toBeChecked();
    expect(await screen.findByRole("button", { name: "Aprovar Saída 18:00 de Bia Souza" })).toBeInTheDocument();
  });

  it("filtro avançado \"Um dia\" envia start = end", async () => {
    const { api, user } = await setup();
    await screen.findByRole("button", { name: "Aprovar Saída 18:00 de Bia Souza" });

    await user.click(screen.getByRole("button", { name: "Filtro avançado" }));
    const dialog = await screen.findByRole("dialog", { name: "Filtro avançado" });
    await user.click(within(dialog).getByRole("radio", { name: "Um dia" }));
    expect(within(dialog).getByLabelText("Data")).toBeInTheDocument();
    expect(within(dialog).queryByLabelText("Data final")).not.toBeInTheDocument();
    await user.click(within(dialog).getByRole("button", { name: "Ontem" }));
    await user.click(within(dialog).getByRole("button", { name: "Aplicar" }));

    expect(location()).toContain(`start=${YESTERDAY}&end=${YESTERDAY}`);
    await waitFor(() =>
      expect(punchRequests(api).some((request) => request.path.includes(`start=${YESTERDAY}&end=${YESTERDAY}`))).toBe(true),
    );
  });

  it("aprovar atualiza a lista e recarrega o dia", async () => {
    let approved = false;
    const { api, user } = await setup({
      daysFor: () => [dayWith(pendingExit(approved ? { status: "approved", countsAsWorked: true } : {}))],
      routes: [
        {
          method: "POST",
          url: "/api/companies/3/punches/901/approve",
          response: () => {
            approved = true;
            return jsonResponse(pendingExit({ status: "approved", countsAsWorked: true, review: { by: "Carla", at: new Date().toISOString(), note: null } }));
          },
        },
      ],
    });

    expect(await screen.findByText("1 pendência")).toBeInTheDocument();
    await user.click(await screen.findByRole("button", { name: "Aprovar Saída 18:00 de Bia Souza" }));

    expect(await screen.findByText("Marcação aprovada")).toBeInTheDocument();
    expect(api.requestsTo("/api/companies/3/punches/901/approve", "POST")).toHaveLength(1);
    // A-3: a análise feita aqui desconta do selo (sem pendências, o selo some)
    await waitFor(() => expect(screen.queryByText("1 pendência")).not.toBeInTheDocument());
    await waitFor(() => expect(screen.queryByRole("button", { name: /^Aprovar Saída/ })).not.toBeInTheDocument());
    expect(screen.getAllByText("Aprovada").length).toBeGreaterThan(0);
    // Recarga do dia (start = end) depois de decidir (N-02)
    await waitFor(() =>
      expect(punchRequests(api).some((request) => request.path.includes(`start=${YESTERDAY}&end=${YESTERDAY}`))).toBe(true),
    );
  });

  it("dia sem pendência com até 4 horários: fichas estáticas numa linha (components.md §3.3a), sem violações", async () => {
    const exit = punch({ punchId: 901, memberId: 21, periodName: "Saída", localTime: "18:02", workDate: YESTERDAY });
    const { view, user } = await setup({ daysFor: (filter) => (filter === "manual" ? [] : [dayWith(exit)]) });

    const day = await screen.findByRole("article", { name: formatYmdShort(YESTERDAY) });
    const header = within(day).queryByRole("button", { expanded: false });
    if (header) await user.click(header);
    const list = within(day).getByRole("list", { name: "Marcações do dia" });
    expect(within(list).getAllByRole("listitem")).toHaveLength(2);
    expect(within(list).queryByRole("button")).not.toBeInTheDocument();
    expect(within(list).queryByRole("link")).not.toBeInTheDocument();
    expect(within(list).getByText("Saída, previsto 18:00, marcado às 18:02")).toHaveClass("sr-only");
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("409 ao aprovar: avisa que já foi decidida e recarrega a lista", async () => {
    const { api, user } = await setup({
      routes: [
        { method: "POST", url: "/api/companies/3/punches/901/approve", response: errorResponse(409, "Esta marcação já foi decidida.") },
      ],
    });
    const before = (await screen.findAllByRole("button", { name: "Aprovar Saída 18:00 de Bia Souza" })).length;
    const requestsBefore = punchRequests(api).length;

    await user.click(screen.getByRole("button", { name: "Aprovar Saída 18:00 de Bia Souza" }));

    expect(await screen.findByText("Esta marcação já foi decidida")).toBeInTheDocument();
    await waitFor(() => expect(punchRequests(api).length).toBeGreaterThan(requestsBefore));
    expect(before).toBe(1);
  });

  it("rejeitar com motivo opcional envia a observação", async () => {
    const { api, user } = await setup({
      routes: [
        {
          method: "POST",
          url: "/api/companies/3/punches/901/reject",
          response: jsonResponse(pendingExit({ status: "rejected", review: { by: "Carla", at: new Date().toISOString(), note: "Saiu às 17h." } })),
        },
      ],
    });

    await user.click(await screen.findByRole("button", { name: "Rejeitar Saída 18:00 de Bia Souza" }));
    const dialog = await screen.findByRole("dialog", { name: "Rejeitar marcação?" });
    await user.type(within(dialog).getByLabelText(/Motivo/), "Saiu às 17h.");
    await user.click(within(dialog).getByRole("button", { name: "Rejeitar marcação" }));

    expect(await screen.findByText("Marcação rejeitada")).toBeInTheDocument();
    expect(api.requestsTo("/api/companies/3/punches/901/reject", "POST")[0]?.body).toEqual({ note: "Saiu às 17h." });
  });

  it("gerente vendo os próprios pontos não pode aprovar", async () => {
    await setup({
      access: { ...MANAGER, memberId: 21 },
      collaborators: [collaborator({ isManager: true })],
    });

    expect(await screen.findByRole("heading", { level: 1, name: "Bia Souza (você)" })).toBeInTheDocument();
    expect(
      await screen.findByText("Você não pode aprovar a própria marcação. Outro gerente da equipe ou o responsável aprova."),
    ).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /^Aprovar/ })).not.toBeInTheDocument();
  });

  describe("não registra ponto: toast no rodapé (components.md §13.3.2)", () => {
    const HINT_KEY = `pontua:hint:memberNoPunch:3:21:${YESTERDAY}`;
    const TITLE = /^Bia não registra ponto desde \d{2}\/\d{2}\/\d{4}$/;
    const DESCRIPTION = "Cargo Diretoria. As marcações de antes disso continuam abaixo.";

    // O sonner chama `setPointerCapture` no pointerdown do toast; o jsdom não implementa
    const hadPointerCapture = "setPointerCapture" in Element.prototype;
    beforeEach(() => {
      if (!hadPointerCapture) {
        Object.defineProperty(Element.prototype, "setPointerCapture", { configurable: true, writable: true, value: () => undefined });
      }
    });
    afterEach(() => {
      if (!hadPointerCapture) Reflect.deleteProperty(Element.prototype, "setPointerCapture");
    });

    const exemptBia = () =>
      bia({
        position: { positionId: 9, name: "Diretoria" },
        positionHistory: [
          { positionId: 4, name: "Atendente", effectiveFrom: "2026-11-03" },
          { positionId: 9, name: "Diretoria", effectiveFrom: YESTERDAY },
        ],
        currentSchedule: { scheduleId: 5, mode: "weekly", effectiveFrom: "2026-01-01", recordsPunches: false, weeklyMinutes: 0, days: [] },
      });
    const exemptStatus = collaborator({ recordsPunches: false, daySituation: "noPunch", pendingPunches: 0 });

    const setupNoPunch = (options: SetupOptions = {}) =>
      setup({ member: exemptBia(), collaborators: [exemptStatus], footer: true, ...options });

    const footerRegion = () => screen.getByRole("region", { name: /^Avisos/ });
    const findToast = async (title: RegExp = TITLE) =>
      (await screen.findByText(title)).closest("[data-sonner-toast]") as HTMLElement;
    const root = () => screen.getByRole("heading", { level: 1, name: "Bia Souza" }).closest(".pb-24");

    it("celular: toast exempt no Toaster do rodapé com a data e o cargo, sem o aviso no topo, sem violações", async () => {
      const { view } = await setupNoPunch();

      const item = await findToast();
      expect(footerRegion()).toContainElement(item);
      expect(item).toHaveClass("pt-toast-exempt");
      expect(item).not.toHaveAttribute("data-type", "info");
      expect(within(item).getByText(DESCRIPTION)).toBeInTheDocument();
      expect(within(item).getByRole("button", { name: "Fechar aviso" })).toBeInTheDocument();
      expect(item.querySelector("[data-button]")).toBeNull();
      expect(screen.queryByRole("note")).not.toBeInTheDocument();
      // O selo do cabeçalho continua
      expect(screen.getAllByText("Não registra ponto").length).toBeGreaterThan(0);
      // Folga no fim da página para a lista não ficar atrás do toast
      expect(root()).not.toBeNull();
      expect(sessionStorage.getItem(HINT_KEY)).toBeNull();
      expect(await axeInAct(view.container)).toHaveNoViolations();
    });

    it("desktop: toast no Toaster global, não no do rodapé", async () => {
      setMatchMedia((query) => query === DESKTOP_QUERY);
      await setupNoPunch();

      const item = await findToast();
      expect(screen.getByRole("region", { name: /^Notificações/ })).toContainElement(item);
      expect(footerRegion()).not.toContainElement(item);
    });

    it("fechar no X grava a marca da sessão e o toast some", async () => {
      const { user } = await setupNoPunch();

      const item = await findToast();
      await user.click(within(item).getByRole("button", { name: "Fechar aviso" }));

      await waitFor(() => expect(screen.queryByText(TITLE)).not.toBeInTheDocument());
      expect(sessionStorage.getItem(HINT_KEY)).toBe("1");
      expect(root()).toBeNull();
    });

    it("não volta quando já foi fechado na sessão para o colaborador e a data", async () => {
      sessionStorage.setItem(HINT_KEY, "1");
      await setupNoPunch();

      expect(await screen.findByRole("button", { name: /^Aprovar Saída/ })).toBeInTheDocument();
      expect(screen.queryByText(TITLE)).not.toBeInTheDocument();
      expect(root()).toBeNull();
    });

    it("trocar de colaborador na mesma rota dispensa e reemite (sem gravar a marca)", async () => {
      const caio = memberInfo({
        memberId: 22,
        userId: 41,
        name: "Caio Lima",
        email: "caio@ex.com",
        isOwner: false,
        teams: [{ teamId: 3, name: "Loja Centro" }],
        position: { positionId: 9, name: "Diretoria" },
        positionHistory: [],
        scheduleHistory: [],
        currentSchedule: { scheduleId: 5, mode: "weekly", effectiveFrom: "2026-01-01", recordsPunches: false, weeklyMinutes: 0, days: [] },
      });
      const { user } = await setupNoPunch({
        collaborators: [exemptStatus, collaborator({ ...exemptStatus, memberId: 22, name: "Caio Lima" })],
        before: <Link to={paths.collaboratorPunches(3, 22)}>Abrir Caio</Link>,
        routes: [
          { method: "GET", url: "/api/companies/3/members/22", response: jsonResponse(caio) },
          { method: "GET", url: "/api/companies/3/members/22/punches", response: jsonResponse([]) },
          { method: "GET", url: "/api/companies/3/members/22/summary", response: jsonResponse(hoursSummary()) },
        ],
      });

      await findToast();
      await user.click(screen.getByRole("link", { name: "Abrir Caio" }));

      const item = await findToast(/^Caio não registra ponto desde 01\/01\/2026$/);
      expect(footerRegion()).toContainElement(item);
      await waitFor(() => expect(screen.queryByText(TITLE)).not.toBeInTheDocument());
      expect(sessionStorage.getItem(HINT_KEY)).toBeNull();
    });

    it("quem registra ponto não vê o toast", async () => {
      await setup({ footer: true });

      expect(await screen.findByRole("button", { name: /^Aprovar Saída/ })).toBeInTheDocument();
      expect(screen.queryByText(/não registra ponto/)).not.toBeInTheDocument();
    });
  });

  it.each([
    { label: "sem nenhuma equipe, \"Colaboradores\"", overview: [], expected: "Colaboradores" },
    {
      label: "com equipes, \"Sem equipe\"",
      overview: [{ teamId: 3, name: "Loja Centro", collaborators: 1, missingToday: 0, pendingPunches: 0, managers: [] }],
      expected: "Sem equipe",
    },
  ])("responsável abrindo pela URL um colaborador sem equipe: empresa $label no cabeçalho e no voltar", async ({ overview, expected }) => {
    const { api } = await setup({
      access: {},
      member: bia({ teams: [] }),
      initialEntry: paths.collaboratorPunches(QUERY_VALUES.noTeam, 21),
      routes: [
        {
          method: "GET",
          url: "/api/companies/3/teams/overview",
          response: jsonResponse([
            ...overview,
            { teamId: null, name: "Sem equipe", collaborators: 1, missingToday: 0, pendingPunches: 1, managers: [] },
          ]),
        },
        { method: "GET", url: "/api/companies/3/teams/unassigned/collaborators", response: jsonResponse([collaborator()]) },
      ],
    });

    const back = await screen.findByRole("link", { name: expected });
    expect(back).toHaveAttribute("href", paths.appTeams({ [QUERY.team]: QUERY_VALUES.noTeam }));
    expect(screen.getByText(`Atendente · ${expected}`)).toBeInTheDocument();
    expect(api.requestsTo("/api/companies/3/teams/overview", "GET")).toHaveLength(1);
  });

  it("\"no-team\" na rota só vale para o responsável", async () => {
    seedSession();
    mockFetch([
      {
        method: "GET",
        url: "/api/companies",
        response: jsonResponse([companySummary({ isOwner: false, managesTeams: true, memberId: 30 })]),
      },
      { method: "GET", url: "/api/companies/3", response: jsonResponse(companyInfo({ myAccess: myAccessInfo(MANAGER) })) },
      { method: "GET", url: "/api/companies/3/members/me", response: jsonResponse(memberInfo({ memberId: 30, isOwner: false })) },
    ]);
    await renderRouteReady(<CollaboratorPunchesPage />, { path: ROUTE, initialEntry: paths.collaboratorPunches(QUERY_VALUES.noTeam, 21) });

    expect(await screen.findByText("Colaborador não encontrado")).toBeInTheDocument();
  });
});

describe("CollaboratorPunchesPage — justificativa (feature 012)", () => {
  const missingDay = (justification: DayJustification | null = null): DayRecord =>
    dayRecord({ date: YESTERDAY, issue: justification?.status === "approved" ? null : "missing", justification });

  it("'Justificar' navega para a página própria levando a origem com os filtros em state.from (§23.2)", async () => {
    const origin = paths.collaboratorPunches(3, 21, { [QUERY.filter]: "issues" });
    const { view, user } = await setup({
      initialEntry: origin,
      daysFor: () => [missingDay()],
      extraRoutes: [{ path: ROUTE_PATTERNS.collaboratorJustifyDay, element: <StateProbe /> }],
    });

    const justify = await screen.findByRole("button", { name: /^Justificar o dia/ });
    expect(justify).toBeEnabled();
    expect(await axeInAct(view.container)).toHaveNoViolations();

    await user.click(justify);

    await waitFor(() => expect(location()).toBe(paths.collaboratorJustifyDay(3, 21, YESTERDAY)));
    expect(screen.getByTestId("state-from")).toHaveTextContent(origin);
    // Sem modal: o formulário é uma rota
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
  });

  it("remover justificativa aprovada pede confirmação e chama DELETE", async () => {
    const approved = dayJustification({ memberId: 21, type: "dayOff", status: "approved", createdBy: { memberId: 30, name: "Carlos" } });
    const { api, user } = await setup({
      daysFor: () => [missingDay(approved)],
      routes: [
        {
          method: "DELETE",
          url: "/api/companies/3/justifications/42",
          response: jsonResponse({ ...approved, status: "cancelled" }),
        },
      ],
    });

    // Dia aprovado começa recolhido no celular: abre para ver as ações
    await user.click(await screen.findByRole("button", { expanded: false, name: new RegExp(formatYmdShort(YESTERDAY)) }));
    await user.click(await screen.findByRole("button", { name: /Remover a justificativa de/ }));
    const dialog = await screen.findByRole("dialog", { name: "Remover justificativa?" });
    expect(within(dialog).getByText(/Dispensa de Bia Souza em/)).toBeInTheDocument();
    await user.click(within(dialog).getByRole("button", { name: "Remover justificativa" }));

    expect(await screen.findByText("Justificativa removida")).toBeInTheDocument();
    expect(api.requestsTo("/api/companies/3/justifications/42", "DELETE")).toHaveLength(1);
  });

  it("sem rede, 'Justificar' fica desabilitado", async () => {
    await setup({ daysFor: () => [missingDay()] });
    const justify = await screen.findByRole("button", { name: /^Justificar o dia/ });
    act(() => {
      window.dispatchEvent(new Event("offline"));
    });
    await waitFor(() => expect(justify).toBeDisabled());
  });

  it("gerente vendo os próprios pontos não tem 'Justificar'", async () => {
    await setup({
      access: { ...MANAGER, memberId: 21 },
      collaborators: [collaborator({ isManager: true })],
      daysFor: () => [missingDay()],
    });
    expect(await screen.findByText("Sem marcação")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /^Justificar o dia/ })).not.toBeInTheDocument();
  });
});
