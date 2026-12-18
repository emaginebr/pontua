import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import ApprovalsPage from "../ApprovalsPage";
import { AppShell } from "../../components/AppShell";
import { RequireRole } from "../../components/RouteGuards";
import { Toaster } from "../../components/Toaster";
import { ROUTE_PATTERNS, paths } from "../../routes/paths";
import { errorResponse, jsonResponse, mockFetch } from "../../test/fetchMock";
import type { MockRoute, RecordedRequest } from "../../test/fetchMock";
import { TODAY, YESTERDAY, dayJustification, dayRecord, panelDay, panelMember, punch } from "../../test/fixtures";
import {
  AppProviders,
  axeInAct,
  companyInfo,
  companySummary,
  memberInfo,
  myAccessInfo,
  renderRouteReady,
  seedSession,
  waitForAppReady,
} from "../../test/renderWithProviders";
import type { PendingPanelDay } from "../../types/approval";
import type { PunchInfo } from "../../types/punch";
import { addDays } from "../../utils/dateTime";

const original = punch({ punchId: 881, memberId: 15, localTime: "17:04", periodName: "Saída" });
const correction = punch({
  punchId: 990,
  memberId: 15,
  kind: "manual",
  status: "pending",
  pendingReason: "manual",
  localTime: "18:00",
  periodName: null,
  replacesPunchId: 881,
  countsAsWorked: false,
  justification: "Fiquei até as 18h fechando o caixa.",
});

const panel = (pending: PunchInfo = correction): PendingPanelDay[] => [
  panelDay([
    panelMember({ punches: [punch({ punchId: 880, memberId: 15 }), original, pending] }),
    panelMember({ memberId: 16, name: "João Lima", position: "Padeiro", situation: "missing", punches: [] }),
  ]),
];

const isCountRequest = (request: RecordedRequest) => request.path.includes("type=pending");

interface SetupOptions {
  routes?: MockRoute[];
  list?: () => PendingPanelDay[];
  manager?: boolean;
}

const setup = async ({ routes = [], list = () => panel(), manager = false }: SetupOptions = {}) => {
  seedSession();
  const access = manager
    ? myAccessInfo({ memberId: 15, isOwner: false, managedTeams: [{ teamId: 3, name: "Suporte" }] })
    : myAccessInfo();
  const api = mockFetch([
    ...routes,
    {
      method: "GET",
      url: "/api/companies",
      response: jsonResponse([companySummary({ isOwner: !manager, managesTeams: manager, memberId: access.memberId })]),
    },
    { method: "GET", url: "/api/companies/3", response: jsonResponse(companyInfo({ myAccess: access })) },
    { method: "GET", url: "/api/companies/3/members/me", response: jsonResponse(memberInfo({ memberId: access.memberId })) },
    {
      method: "GET",
      url: "/api/companies/3/positions",
      response: jsonResponse([
        { positionId: 4, name: "Atendente", activeMembers: 3, currentSchedule: null },
        { positionId: 6, name: "Padeiro", activeMembers: 2, currentSchedule: null },
      ]),
    },
    {
      method: "GET",
      url: "/api/companies/3/teams",
      response: jsonResponse([
        { teamId: 3, name: "Suporte", collaborators: 2, managers: [], createdAt: "2026-12-01T12:00:00Z" },
        { teamId: 7, name: "Vendas", collaborators: 1, managers: [], createdAt: "2026-12-01T12:00:00Z" },
      ]),
    },
    { method: "GET", url: "/api/companies/3/approvals", response: () => jsonResponse(list()) },
    // N-02: depois de cada análise o painel recarrega o dia do membro (mesmos dados do painel)
    {
      method: "GET",
      url: "/api/companies/3/members/15/punches",
      response: () => {
        const day = list()[0];
        const member = day?.members.find((item) => item.memberId === 15);
        return jsonResponse([dayRecord({ date: day?.date ?? YESTERDAY, punches: member?.punches ?? [] })]);
      },
    },
  ]);
  // Casca + painel: o contador da navegação aparece junto
  const view = await renderRouteReady(
    <AppShell>
      <ApprovalsPage />
    </AppShell>,
    { path: paths.approvals(), initialEntry: paths.approvals() },
  );
  await screen.findByText("Ana Souza");
  return { api, view, user: userEvent.setup() };
};

/** Barra inferior e menu lateral estão no DOM (o CSS escolhe qual aparece): usa o primeiro. */
const approvalsLink = () => screen.getAllByRole("link", { name: /^Aprovações/ })[0] as HTMLElement;

describe("ApprovalsPage", () => {
  it("mostra o painel por dia com pendências e sem marcação, e o contador acessível, sem violações", async () => {
    const { api, view } = await setup();

    expect(screen.getByText("Ana Souza")).toBeInTheDocument();
    expect(screen.getByText("João Lima")).toBeInTheDocument();
    expect(screen.getByText("Nenhuma marcação neste dia útil.")).toBeInTheDocument();
    expect(screen.getByText("Correção de 17:04")).toBeInTheDocument();
    expect(screen.getByText(/Fiquei até as 18h/)).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Aprovar Saída 18:00 de Ana Souza" })).toBeInTheDocument();
    await waitFor(() => expect(approvalsLink()).toHaveAccessibleName("Aprovações, 1 pendência"));
    // Contador: só pendências, dos últimos 31 dias
    const count = api.requestsTo("/api/companies/3/approvals", "GET").find(isCountRequest);
    expect(count?.path).toContain(`start=${addDays(TODAY, -30)}`);
    expect(count?.path).toContain(`end=${TODAY}`);
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("aprovar atualiza a linha na hora e o contador", async () => {
    let pendingLeft = true;
    const { api, user } = await setup({
      list: () => (pendingLeft ? panel() : panel({ ...correction, status: "approved" })),
      routes: [
        {
          method: "POST",
          url: "/api/companies/3/punches/990/approve",
          response: () => {
            pendingLeft = false;
            return jsonResponse({ ...correction, status: "approved", review: { by: "Ana Silva", at: new Date().toISOString(), note: null } });
          },
        },
      ],
    });
    await waitFor(() => expect(approvalsLink()).toHaveAccessibleName("Aprovações, 1 pendência"));

    await user.click(screen.getByRole("button", { name: "Aprovar Saída 18:00 de Ana Souza" }));

    expect(await screen.findByText("Marcação aprovada")).toBeInTheDocument();
    expect(screen.getByText("Aprovada")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Aprovar Saída 18:00 de Ana Souza" })).not.toBeInTheDocument();
    expect(api.requestsTo("/api/companies/3/punches/990/approve", "POST")[0]?.body).toEqual({ note: null });
    await waitFor(() => expect(approvalsLink()).toHaveAccessibleName("Aprovações"));
  });

  it("rejeitar abre o modal com motivo opcional", async () => {
    let rejected = false;
    const { api, user } = await setup({
      list: () => (rejected ? panel({ ...correction, status: "rejected" }) : panel()),
      routes: [
        {
          method: "POST",
          url: "/api/companies/3/punches/990/reject",
          response: () => {
            rejected = true;
            return jsonResponse({ ...correction, status: "rejected" });
          },
        },
      ],
    });

    const trigger = screen.getByRole("button", { name: "Rejeitar Saída 18:00 de Ana Souza" });
    await user.click(trigger);
    const dialog = await screen.findByRole("dialog", { name: "Rejeitar marcação?" });
    expect(within(dialog).getByRole("button", { name: "Cancelar" })).toHaveFocus();
    // N-03: "Cancelar" fecha e devolve o foco ao botão que abriu o modal
    await user.click(within(dialog).getByRole("button", { name: "Cancelar" }));
    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    await waitFor(() => expect(trigger).toHaveFocus());

    await user.click(trigger);
    const reopened = await screen.findByRole("dialog", { name: "Rejeitar marcação?" });
    expect(within(reopened).getByText(/A marcação original \(17:04\) continua valendo/)).toBeInTheDocument();
    await user.type(within(reopened).getByLabelText(/Motivo/), "O caixa fechou às 17:00.");
    await user.click(within(reopened).getByRole("button", { name: "Rejeitar marcação" }));

    expect(await screen.findByText("Marcação rejeitada")).toBeInTheDocument();
    expect(api.requestsTo("/api/companies/3/punches/990/reject", "POST")[0]?.body).toEqual({ note: "O caixa fechou às 17:00." });
    expect(screen.getByText("Rejeitada")).toBeInTheDocument();
  });

  it("depois de analisar, recarrega o dia do membro com os períodos recalculados pelo servidor (N-02)", async () => {
    // Inclusão pendente 07:30 "empurrava" as válidas: 20:00 aparecia como Pausa e 20:03 como Extra
    const inclusion = punch({
      punchId: 700,
      memberId: 15,
      kind: "manual",
      status: "pending",
      pendingReason: "manual",
      localTime: "07:30",
      periodName: "Entrada",
      countsAsWorked: false,
      justification: "Esqueci de marcar a entrada.",
    });
    const before = [inclusion, punch({ punchId: 701, memberId: 15, localTime: "20:00", periodName: "Pausa" })];
    const after = [
      { ...inclusion, status: "rejected" as const, periodName: null },
      punch({ punchId: 701, memberId: 15, localTime: "20:00", periodName: "Entrada" }),
    ];
    let rejected = false;
    const { api, user } = await setup({
      list: () => [panelDay([panelMember({ punches: rejected ? after : before })])],
      routes: [
        {
          method: "POST",
          url: "/api/companies/3/punches/700/reject",
          response: () => {
            rejected = true;
            return jsonResponse({ ...inclusion, status: "rejected", periodName: null });
          },
        },
      ],
    });
    const rowOf = (time: string) => screen.getByText(time).closest("li") as HTMLElement;
    expect(rowOf("20:00")).toHaveTextContent(/^Pausa/);

    await user.click(screen.getByRole("button", { name: "Rejeitar Entrada 07:30 de Ana Souza" }));
    const dialog = await screen.findByRole("dialog", { name: "Rejeitar marcação?" });
    await user.click(within(dialog).getByRole("button", { name: "Rejeitar marcação" }));

    // O estado do sonner é global: o toast do teste anterior pode ainda estar na lista
    expect((await screen.findAllByText("Marcação rejeitada")).length).toBeGreaterThan(0);
    await waitFor(() => expect(api.requestsTo("/api/companies/3/members/15/punches", "GET")).toHaveLength(1));
    expect(api.requestsTo("/api/companies/3/members/15/punches", "GET")[0]?.path).toContain(`start=${YESTERDAY}&end=${YESTERDAY}`);
    // Sem recarregar a página: a válida 20:00 passa a ser "Entrada"
    await waitFor(() => expect(rowOf("20:00")).toHaveTextContent(/^Entrada/));
  });

  it("409 (já analisada por outra pessoa): avisa, reverte e recarrega a lista", async () => {
    let reviewedElsewhere = false;
    const { api, user } = await setup({
      list: () =>
        reviewedElsewhere
          ? panel({ ...correction, status: "approved", review: { by: "Carlos", at: new Date().toISOString(), note: null } })
          : panel(),
      routes: [
        {
          method: "POST",
          url: "/api/companies/3/punches/990/approve",
          response: () => {
            reviewedElsewhere = true;
            return errorResponse(409, "Esta marcação já foi decidida.");
          },
        },
      ],
    });
    const panelLoads = () => api.requestsTo("/api/companies/3/approvals", "GET").filter((request) => !isCountRequest(request)).length;
    const before = panelLoads();

    await user.click(screen.getByRole("button", { name: "Aprovar Saída 18:00 de Ana Souza" }));

    expect(await screen.findByText("Esta marcação já foi decidida")).toBeInTheDocument();
    await waitFor(() => expect(panelLoads()).toBe(before + 1));
    expect(await screen.findByText(/Aprovada por Carlos/)).toBeInTheDocument();
    // A marcação já decidida não volta a oferecer Aprovar/Rejeitar
    expect(screen.queryByRole("button", { name: "Aprovar Saída 18:00 de Ana Souza" })).not.toBeInTheDocument();
  });

  it("legenda do cartão: cargo · equipes unidas por vírgula; sem o campo `teams`, só o cargo (A-10)", async () => {
    await setup({
      list: () => [
        panelDay([
          panelMember({
            teams: [
              { teamId: 3, name: "Suporte" },
              { teamId: 7, name: "Vendas" },
            ],
            punches: [correction],
          }),
          // Servidor anterior ao campo: `teams` ausente vale como `[]`
          panelMember({ memberId: 16, name: "João Lima", position: "Padeiro", situation: "missing", punches: [] }),
        ]),
      ],
    });

    expect(screen.getByText("Atendente · Suporte, Vendas")).toBeInTheDocument();
    // "Padeiro" também é opção do filtro "Cargo": confere a legenda (`p`) do cartão
    expect(screen.getAllByText("Padeiro").some((element) => element.tagName === "P")).toBe(true);
  });

  it("dia incompleto: etiqueta 'Incompleto' com as marcações do dia e filtro 'Incompleto' (feature 011), sem violações", async () => {
    const entry = punch({ punchId: 760, memberId: 17, localTime: "08:02", periodName: "Entrada" });
    const lunch = punch({ punchId: 761, memberId: 17, localTime: "12:01", periodName: "Pausa" });
    const back = punch({ punchId: 762, memberId: 17, localTime: "13:00", periodName: "Retorno" });
    const { api, view, user } = await setup({
      list: () => [
        panelDay([
          panelMember({ punches: [correction] }),
          panelMember({ memberId: 17, name: "Carla Dias", situation: "incomplete", punches: [entry, lunch, back] }),
        ]),
      ],
    });

    const card = screen.getByRole("article", { name: /Carla Dias/ });
    expect(within(card).getByText("Incompleto")).toBeInTheDocument();
    expect(within(card).getByText("08:02")).toBeInTheDocument();
    expect(within(card).getByText("12:01")).toBeInTheDocument();
    expect(within(card).getByText("13:00")).toBeInTheDocument();
    // Dia incompleto não tem o que aprovar
    expect(within(card).queryByRole("button", { name: /^Aprovar/ })).not.toBeInTheDocument();
    expect(screen.getByText(/1 dia incompleto/)).toBeInTheDocument();
    expect(await axeInAct(view.container)).toHaveNoViolations();

    const situation = screen.getByRole("radiogroup", { name: "Situação" });
    await user.click(within(situation).getByRole("radio", { name: "Incompleto" }));
    await waitFor(() =>
      expect(
        api.requestsTo("/api/companies/3/approvals", "GET").some((request) => request.path.includes("type=incomplete")),
      ).toBe(true),
    );
  });

  it("filtro \"Equipe\": responsável escolhe entre todas as equipes e a API recebe o teamId", async () => {
    const { api, user } = await setup();

    const select = await screen.findByLabelText("Equipe");
    await within(select).findByRole("option", { name: "Vendas" });
    await user.selectOptions(select, "7");

    await waitFor(() =>
      expect(
        api
          .requestsTo("/api/companies/3/approvals", "GET")
          .some((request) => !isCountRequest(request) && request.path.includes("teamId=7")),
      ).toBe(true),
    );
  });

  it("filtro \"Equipe\" do gerente lista só as equipes que ele gerencia, sem buscar todas", async () => {
    const { api } = await setup({ manager: true });

    const select = screen.getByLabelText("Equipe");
    expect(within(select).getAllByRole("option").map((option) => option.textContent)).toEqual(["Todas as equipes", "Suporte"]);
    expect(api.requestsTo("/api/companies/3/teams", "GET")).toHaveLength(0);
  });

  it("gerente não vê botões nas próprias marcações", async () => {
    await setup({ manager: true });

    expect(screen.getByText("Você não pode aprovar a própria marcação.")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /^Aprovar/ })).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /^Rejeitar/ })).not.toBeInTheDocument();
  });

  it("membro comum não acessa o painel nem busca pendências", async () => {
    seedSession();
    const api = mockFetch([
      { method: "GET", url: "/api/companies", response: jsonResponse([companySummary({ isOwner: false })]) },
      {
        method: "GET",
        url: "/api/companies/3",
        response: jsonResponse(companyInfo({ myAccess: myAccessInfo({ isOwner: false }) })),
      },
      { method: "GET", url: "/api/companies/3/members/me", response: jsonResponse(memberInfo({ isOwner: false })) },
    ]);
    render(
      <AppProviders>
        <MemoryRouter initialEntries={[paths.approvals()]}>
          <Routes>
            <Route element={<RequireRole role="supervisor" />}>
              <Route path={ROUTE_PATTERNS.approvals} element={<ApprovalsPage />} />
            </Route>
            <Route path={ROUTE_PATTERNS.app} element={<p>Tela de ponto</p>} />
          </Routes>
          <Toaster />
        </MemoryRouter>
      </AppProviders>,
    );
    await waitForAppReady();

    expect(await screen.findByText("Tela de ponto")).toBeInTheDocument();
    expect(await screen.findByText("Você não tem acesso a esta área.")).toBeInTheDocument();
    expect(api.requestsTo("/api/companies/3/approvals")).toHaveLength(0);
  });
});

describe("ApprovalsPage — pedido de justificativa (feature 012)", () => {
  const request = dayJustification({ memberId: 16, note: "Consulta às 10h", createdBy: { memberId: 16, name: "João Lima" } });
  const withRequest = (pending = true): PendingPanelDay[] => [
    panelDay([
      panelMember({ punches: [punch({ punchId: 880, memberId: 15 }), original, correction] }),
      panelMember({
        memberId: 16,
        name: "João Lima",
        position: "Padeiro",
        situation: pending ? "pending" : "missing",
        punches: [],
        justification: pending ? request : null,
      }),
    ]),
  ];

  it("mostra o pedido como item pendente e o contador soma pedidos, sem violações", async () => {
    const { view } = await setup({ list: () => withRequest() });

    expect(screen.getByText(/Consulta às 10h/)).toBeInTheDocument();
    expect(screen.getByRole("button", { name: /^Aprovar Justificativa médica de João Lima/ })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: /^Recusar Justificativa médica de João Lima/ })).toBeInTheDocument();
    // 1 correção de marcação + 1 pedido de justificativa
    await waitFor(() => expect(approvalsLink()).toHaveAccessibleName("Aprovações, 2 pendências"));
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("pedido de parte do dia mostra tipo, horário e duração (feature 013, T014), sem violações", async () => {
    const partialRequest = { ...request, startTime: "08:00", endTime: "12:00", partialMinutes: 240 };
    const { view } = await setup({
      list: () => [
        panelDay([
          // `setup` espera o membro padrão (Ana Souza) no painel
          panelMember({ punches: [punch({ punchId: 880, memberId: 15 })] }),
          panelMember({
            memberId: 16,
            name: "João Lima",
            position: "Padeiro",
            situation: "pending",
            punches: [],
            justification: partialRequest,
          }),
        ]),
      ],
    });

    const item = await screen.findByText((_, element) =>
      element?.tagName === "STRONG" && element.textContent === "Justificativa médica · 08:00–12:00 (4 h)",
    );
    expect(item).toBeInTheDocument();
    expect(screen.getByText(/^Parte do dia · pedida em/)).toBeInTheDocument();
    expect(screen.queryByText(/^Dia inteiro · pedida em/)).not.toBeInTheDocument();
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("aprovar chama a API, avisa e recarrega o painel e o contador", async () => {
    let pending = true;
    const { api, user } = await setup({
      list: () => withRequest(pending),
      routes: [
        {
          method: "POST",
          url: "/api/companies/3/justifications/42/approve",
          response: () => {
            pending = false;
            return jsonResponse({ ...request, status: "approved" });
          },
        },
      ],
    });
    await waitFor(() => expect(approvalsLink()).toHaveAccessibleName("Aprovações, 2 pendências"));

    await user.click(screen.getByRole("button", { name: /^Aprovar Justificativa médica de João Lima/ }));

    expect(await screen.findByText("Justificativa aprovada")).toBeInTheDocument();
    expect(api.requestsTo("/api/companies/3/justifications/42/approve", "POST")).toHaveLength(1);
    await waitFor(() => expect(approvalsLink()).toHaveAccessibleName("Aprovações, 1 pendência"));
    await waitFor(() =>
      expect(screen.queryByRole("button", { name: /^Aprovar Justificativa médica de João Lima/ })).not.toBeInTheDocument(),
    );
  });

  it("recusar abre a confirmação com motivo e envia a nota", async () => {
    let pending = true;
    const { api, user } = await setup({
      list: () => withRequest(pending),
      routes: [
        {
          method: "POST",
          url: "/api/companies/3/justifications/42/reject",
          response: () => {
            pending = false;
            return jsonResponse({ ...request, status: "rejected" });
          },
        },
      ],
    });

    await user.click(screen.getByRole("button", { name: /^Recusar Justificativa médica de João Lima/ }));
    const dialog = await screen.findByRole("dialog", { name: "Recusar justificativa?" });
    await user.type(within(dialog).getByRole("textbox"), "Atestado não entregue");
    await user.click(within(dialog).getByRole("button", { name: "Recusar justificativa" }));

    expect(await screen.findByText("Justificativa recusada")).toBeInTheDocument();
    expect(api.requestsTo("/api/companies/3/justifications/42/reject", "POST")[0]?.body).toEqual({
      note: "Atestado não entregue",
    });
  });

  it("409 ao aprovar: avisa que já foi decidido e recarrega", async () => {
    const { api, user } = await setup({
      list: () => withRequest(),
      routes: [
        {
          method: "POST",
          url: "/api/companies/3/justifications/42/approve",
          response: errorResponse(409, "Pedido já decidido."),
        },
      ],
    });
    const before = api.requestsTo("/api/companies/3/approvals", "GET").length;

    await user.click(screen.getByRole("button", { name: /^Aprovar Justificativa médica de João Lima/ }));

    expect(await screen.findByText("Este pedido já foi decidido")).toBeInTheDocument();
    await waitFor(() => expect(api.requestsTo("/api/companies/3/approvals", "GET").length).toBeGreaterThan(before));
  });
});
