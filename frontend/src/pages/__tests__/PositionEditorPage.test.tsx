import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { axe } from "vitest-axe";
import PositionEditorPage from "../PositionEditorPage";
import { codedErrorResponse, emptyResponse, errorResponse, jsonResponse, mockFetch } from "../../test/fetchMock";
import type { MockRoute } from "../../test/fetchMock";
import {
  axeInAct,
  companyInfo,
  companySummary,
  memberInfo,
  planSummary,
  renderRoute,
  seedSession,
  waitForAppReady,
} from "../../test/renderWithProviders";
import type { CompanyPlanSummary } from "../../types/plan";
import type { PositionInfo } from "../../types/position";
import { addDays, formatYmdNumeric, todayInZone } from "../../utils/dateTime";
import { QUERY, QUERY_VALUES, ROUTE_PATTERNS, paths } from "../../routes/paths";

const position: PositionInfo = {
  positionId: 4,
  name: "Atendente",
  activeMembers: 6,
  archivedAt: null,
  hasMemberHistory: true,
  recordsPunches: true,
  currentSchedule: {
    scheduleId: 9,
    mode: "weekly",
    effectiveFrom: "2026-01-01",
    recordsPunches: true,
    weeklyMinutes: 2640,
    days: [1, 2, 3, 4, 5].map((dayOfWeek) => ({
      dayOfWeek,
      dailyMinutes: 528,
      periods: [
        { sequence: 1, name: "Entrada", expectedTime: "08:00" },
        { sequence: 2, name: "Saída", expectedTime: "17:48" },
      ],
    })),
  },
  scheduleHistory: [],
};

const companyRoutes: MockRoute[] = [
  { method: "GET", url: "/api/companies", response: jsonResponse([companySummary()]) },
  { method: "GET", url: "/api/companies/3", response: jsonResponse(companyInfo()) },
  { method: "GET", url: "/api/companies/3/members/me", response: jsonResponse(memberInfo()) },
];

/** Empresa ativa carregada (primeira carga dos provedores concluída), sem depender de atraso fixo. */
const waitForCompany = async (api: ReturnType<typeof mockFetch>) => {
  await waitForAppReady();
  expect(api.requestsTo("/api/companies/3/members/me")).toHaveLength(1);
};

const renderNew = (routes: MockRoute[] = [], plan?: CompanyPlanSummary) => {
  seedSession();
  const api = mockFetch([
    ...routes,
    ...(plan ? [{ method: "GET", url: "/api/companies/3", response: jsonResponse(companyInfo({ plan })) }] : []),
    ...companyRoutes,
  ]);
  const view = renderRoute(<PositionEditorPage />, {
    path: ROUTE_PATTERNS.positionNew,
    extraRoutes: [{ path: ROUTE_PATTERNS.positions, element: <p>Lista de cargos</p> }],
  });
  return { api, view, user: userEvent.setup() };
};

const renderEdit = (routes: MockRoute[] = [], info: PositionInfo = position, plan?: CompanyPlanSummary) => {
  seedSession();
  const api = mockFetch([
    ...routes,
    { method: "GET", url: "/api/companies/3/positions/4", response: jsonResponse(info) },
    ...(plan ? [{ method: "GET", url: "/api/companies/3", response: jsonResponse(companyInfo({ plan })) }] : []),
    ...companyRoutes,
  ]);
  const view = renderRoute(<PositionEditorPage />, {
    path: ROUTE_PATTERNS.position,
    initialEntry: paths.position(4),
    extraRoutes: [{ path: ROUTE_PATTERNS.positions, element: <p>Lista de cargos</p> }],
  });
  return { api, view, user: userEvent.setup() };
};

describe("PositionEditorPage", () => {
  it("cria o cargo semanal enviando ScheduleInput e volta para a lista, sem violações", async () => {
    const { api, view, user } = renderNew([
      {
        method: "POST",
        url: "/api/companies/3/positions",
        response: jsonResponse({ ...position, positionId: 5 }, { status: 201 }),
      },
    ]);
    await waitForCompany(api);
    expect(await axe(view.container)).toHaveNoViolations();

    await user.type(screen.getByLabelText("Nome do cargo"), "Atendente");
    await user.click(screen.getByRole("button", { name: "Salvar cargo" }));

    expect(await screen.findByText("Lista de cargos")).toBeInTheDocument();
    expect(api.requestsTo("/api/companies/3/positions", "POST")[0]?.body).toEqual({
      name: "Atendente",
      schedule: {
        mode: "weekly",
        effectiveFrom: null,
        weeklyMinutes: 2400,
        workDays: [1, 2, 3, 4, 5],
        dailyMinutes: 480,
        periods: [
          { name: "Entrada", expectedTime: "08:00" },
          { name: "Pausa", expectedTime: "12:00" },
          { name: "Retorno", expectedTime: "13:00" },
          { name: "Saída", expectedTime: "17:00" },
        ],
      },
    });
  });

  it("valida o nome antes de enviar e liga os erros da API aos campos", async () => {
    const { api, user } = renderNew([
      {
        method: "POST",
        url: "/api/companies/3/positions",
        response: errorResponse(400, "Dados inválidos.", [
          { campo: "schedule.periods[1].name", mensagem: "O nome do período é obrigatório." },
        ]),
      },
    ]);
    await waitForCompany(api);

    await user.click(screen.getByRole("button", { name: "Salvar cargo" }));
    const name = screen.getByLabelText("Nome do cargo");
    expect(name).toHaveAccessibleDescription("Informe o nome do cargo.");
    expect(name).toHaveFocus();
    expect(api.requestsTo("/api/companies/3/positions", "POST")).toHaveLength(0);

    await user.type(name, "Atendente");
    await user.click(screen.getByRole("button", { name: "Salvar cargo" }));

    const periodName = screen.getAllByLabelText("Nome do período")[1];
    await waitFor(() => expect(periodName).toHaveAccessibleDescription("O nome do período é obrigatório."));
    expect(periodName).toHaveAttribute("aria-invalid", "true");
  });

  it("cargo com membros: 'Arquivar' e 'Excluir' ficam aria-disabled com o motivo e o atalho para Membros", async () => {
    const { api, view, user } = renderEdit();
    expect(await screen.findByRole("heading", { level: 1, name: "Atendente" })).toBeInTheDocument();
    expect(screen.getByLabelText("Nome do cargo")).toHaveValue("Atendente");
    expect(screen.getByText("Seg–Sex · 2 marcações · 44 h/semana")).toBeInTheDocument();

    const block = screen.getByRole("region", { name: "Arquivar ou excluir" });
    const archive = within(block).getByRole("button", { name: "Arquivar cargo" });
    const remove = within(block).getByRole("button", { name: "Excluir cargo" });
    const reason = "6 membros têm este cargo. Troque o cargo deles para poder arquivar ou excluir.";
    expect(archive).toHaveAttribute("aria-disabled", "true");
    expect(archive).toHaveAccessibleDescription(reason);
    expect(remove).toHaveAttribute("aria-disabled", "true");
    expect(within(block).getByRole("link", { name: "Ir para Membros" })).toHaveAttribute("href", paths.members());

    await user.click(remove);
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    expect(api.requestsTo("/api/companies/3/positions/4", "DELETE")).toHaveLength(0);
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("excluir: foco em Cancelar; o 409 mantém o modal e troca o botão por 'Arquivar cargo', que arquiva direto", async () => {
    const message = "Este cargo já teve colaboradores e não pode ser excluído. Arquive-o para tirá-lo do limite.";
    const { api, user } = renderEdit(
      [
        { method: "DELETE", url: "/api/companies/3/positions/4", response: errorResponse(409, message) },
        { method: "POST", url: "/api/companies/3/positions/4/archive", response: emptyResponse() },
      ],
      { ...position, name: "Caixa", activeMembers: 0, hasMemberHistory: false },
    );
    expect(await screen.findByRole("heading", { level: 1, name: "Caixa" })).toBeInTheDocument();
    const block = screen.getByRole("region", { name: "Arquivar ou excluir" });
    expect(within(block).getByText("Apaga o cargo e os convites dele. Não dá para desfazer.")).toBeInTheDocument();

    await user.click(within(block).getByRole("button", { name: "Excluir cargo" }));
    const dialog = await screen.findByRole("dialog", { name: "Excluir o cargo Caixa?" });
    expect(within(dialog).getByText("O cargo e a jornada dele são apagados.")).toBeInTheDocument();
    await waitFor(() => expect(within(dialog).getByRole("button", { name: "Cancelar" })).toHaveFocus());
    await user.click(within(dialog).getByRole("button", { name: "Excluir cargo" }));

    const blocked = await screen.findByRole("dialog", { name: "Não dá para excluir o cargo Caixa" });
    expect(within(blocked).getByRole("alert")).toHaveTextContent(message);
    expect(within(blocked).getByText("Ao arquivar:")).toBeInTheDocument();
    expect(within(blocked).queryByRole("button", { name: "Excluir cargo" })).not.toBeInTheDocument();
    const archive = within(blocked).getByRole("button", { name: "Arquivar cargo" });
    await waitFor(() => expect(archive).toHaveFocus());
    expect(await axeInAct(blocked)).toHaveNoViolations();

    await user.click(archive);
    expect(await screen.findByText("Lista de cargos")).toBeInTheDocument();
    expect(await screen.findByText("Cargo Caixa arquivado.")).toBeInTheDocument();
    expect(api.requestsTo("/api/companies/3/positions/4/archive", "POST")).toHaveLength(1);
  });

  it("arquivar: confirmação primária com o uso antes → depois; 422 fica no modal com o atalho para Membros", async () => {
    const message = "Este cargo tem colaboradores. Troque o cargo deles antes de arquivar.";
    const { api, user } = renderEdit(
      [{ method: "POST", url: "/api/companies/3/positions/4/archive", response: errorResponse(422, message) }],
      { ...position, name: "Caixa", activeMembers: 0, hasMemberHistory: true },
      planSummary({ code: "free", name: "Grátis", limits: { maxTeams: 0, maxMembers: 10, maxPositions: 3 }, usage: { members: 2, reservedSeats: 0, teams: 0, positions: 3 } }),
    );
    expect(await screen.findByRole("heading", { level: 1, name: "Caixa" })).toBeInTheDocument();
    const block = screen.getByRole("region", { name: "Arquivar ou excluir" });
    // Já teve colaborador: só arquivar
    expect(within(block).queryByRole("button", { name: "Excluir cargo" })).not.toBeInTheDocument();
    expect(within(block).getByText("Já teve colaboradores: não pode ser excluído, só arquivado.")).toBeInTheDocument();

    await user.click(within(block).getByRole("button", { name: "Arquivar cargo" }));
    const dialog = await screen.findByRole("dialog", { name: "Arquivar o cargo Caixa?" });
    expect(within(dialog).getByText(/Deixa de contar no limite do plano/)).toHaveTextContent(
      "Deixa de contar no limite do plano: de 3 de 3 para 2 de 3 cargos.",
    );
    expect(within(dialog).getByText("Os convites ativos deste cargo serão revogados.")).toBeInTheDocument();
    const confirm = within(dialog).getByRole("button", { name: "Arquivar cargo" });
    await waitFor(() => expect(confirm).toHaveFocus());
    expect(await axeInAct(dialog)).toHaveNoViolations();

    await user.click(confirm);
    expect(await within(dialog).findByRole("alert")).toHaveTextContent(message);
    expect(within(dialog).getByRole("link", { name: "Ir para Membros" })).toHaveAttribute("href", paths.members());
    expect(screen.getByRole("dialog", { name: "Arquivar o cargo Caixa?" })).toBeInTheDocument();
    expect(api.requestsTo("/api/companies/3/positions/4/archive", "POST")).toHaveLength(1);
  });

  it("cargo arquivado abre só leitura; desarquivar recusado mostra o limite em linha e, com vaga, volta ao modo normal", async () => {
    const archived: PositionInfo = { ...position, name: "Padeiro", activeMembers: 0, archivedAt: "2026-11-15", hasMemberHistory: true };
    let unarchived = false;
    seedSession();
    const api = mockFetch([
      {
        method: "POST",
        url: "/api/companies/3/positions/4/unarchive",
        once: true,
        response: codedErrorResponse(422, "Seu plano permite até 3 cargos.", "plan_limit_positions"),
      },
      {
        method: "POST",
        url: "/api/companies/3/positions/4/unarchive",
        response: () => {
          unarchived = true;
          return emptyResponse();
        },
      },
      {
        method: "GET",
        url: "/api/companies/3/positions/4",
        response: () => jsonResponse(unarchived ? { ...archived, archivedAt: null } : archived),
      },
      ...companyRoutes,
    ]);
    const view = renderRoute(<PositionEditorPage />, { path: ROUTE_PATTERNS.position, initialEntry: paths.position(4) });
    const user = userEvent.setup();

    expect(await screen.findByRole("heading", { level: 1, name: "Padeiro" })).toBeInTheDocument();
    expect(screen.getByText("Arquivado")).toBeInTheDocument();
    expect(screen.getByText(/desde 15\/11\/2026\. Ele não conta no limite do plano/)).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Cargos" })).toHaveAttribute("href", paths.positions({ [QUERY.status]: QUERY_VALUES.archived }));
    // Dados em texto, sem campos nem "Salvar cargo"
    expect(screen.queryByLabelText("Nome do cargo")).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Salvar cargo" })).not.toBeInTheDocument();
    expect(screen.getByRole("region", { name: "Dados do cargo" })).toHaveTextContent("Carga semanal44 h");
    expect(screen.getByText(/Já teve colaboradores, então não pode ser excluído\./)).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Excluir cargo" })).not.toBeInTheDocument();
    expect(await axeInAct(view.container)).toHaveNoViolations();

    await user.click(screen.getByRole("button", { name: "Desarquivar" }));
    const alert = await screen.findByRole("alert");
    expect(alert).toHaveTextContent("Seu plano permite até 3 cargos.");
    expect(within(alert).getByRole("link", { name: "Fazer upgrade" })).toHaveAttribute("href", paths.plan());

    await user.click(screen.getByRole("button", { name: "Desarquivar" }));
    expect(await screen.findByText("Cargo Padeiro desarquivado.")).toBeInTheDocument();
    expect(await screen.findByLabelText("Nome do cargo")).toHaveValue("Padeiro");
    expect(screen.getByRole("button", { name: "Salvar cargo" })).toBeInTheDocument();
    expect(api.requestsTo("/api/companies/3/positions/4/unarchive", "POST")).toHaveLength(2);
  });

  it("422 position_archived ao salvar recarrega o cargo e mostra o modo só leitura", async () => {
    let archivedNow = false;
    const { user } = renderEdit([
      {
        method: "PUT",
        url: "/api/companies/3/positions/4",
        response: () => {
          archivedNow = true;
          return codedErrorResponse(422, "Este cargo está arquivado.", "position_archived");
        },
      },
      {
        method: "GET",
        url: "/api/companies/3/positions/4",
        response: () => jsonResponse(archivedNow ? { ...position, archivedAt: "2026-12-02" } : position),
      },
    ]);
    const name = await screen.findByLabelText("Nome do cargo");
    await waitFor(() => expect(name).toHaveValue("Atendente"));
    await user.clear(name);
    await user.type(name, "Atendente sênior");
    await user.click(screen.getByRole("button", { name: "Salvar cargo" }));

    expect(await screen.findByText(/Este cargo está arquivado/, { selector: "strong" })).toBeInTheDocument();
    expect(screen.queryByLabelText("Nome do cargo")).not.toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Desarquivar" })).toBeInTheDocument();
  });

  it("422 sem código (outra recusa) ao salvar fica no aviso do topo, sem trocar para só leitura", async () => {
    const { api, user } = renderEdit([
      { method: "PUT", url: "/api/companies/3/positions/4", response: errorResponse(422, "Este cargo está arquivado.") },
    ]);
    const name = await screen.findByLabelText("Nome do cargo");
    await waitFor(() => expect(name).toHaveValue("Atendente"));
    await user.clear(name);
    await user.type(name, "Atendente sênior");
    await user.click(screen.getByRole("button", { name: "Salvar cargo" }));

    expect(await screen.findByRole("alert")).toHaveTextContent("Este cargo está arquivado.");
    expect(screen.getByLabelText("Nome do cargo")).toBeInTheDocument();
    // Não recarregou o cargo (só a carga inicial)
    expect(api.requestsTo("/api/companies/3/positions/4", "GET")).toHaveLength(1);
  });

  it("cargo novo aberto já no limite: aviso abaixo do cabeçalho e 'Salvar cargo' aria-disabled, sem enviar (T069 A-1)", async () => {
    const { api, view, user } = renderNew(
      [],
      planSummary({
        code: "free",
        name: "Grátis",
        limits: { maxTeams: 0, maxMembers: 10, maxPositions: 3 },
        usage: { members: 2, reservedSeats: 0, teams: 0, positions: 3 },
      }),
    );
    await waitForCompany(api);

    const alert = await screen.findByRole("alert");
    expect(alert).toHaveTextContent("Seu plano permite até 3 cargos.");
    expect(within(alert).getByRole("link", { name: "Fazer upgrade" })).toHaveAttribute("href", paths.plan());
    // Voltar com o nome da lista (T069 A-2)
    expect(screen.getByRole("link", { name: "Cargos" })).toHaveAttribute("href", paths.positions());
    const save = screen.getByRole("button", { name: "Salvar cargo" });
    expect(save).toHaveAttribute("aria-disabled", "true");
    expect(save).toHaveAccessibleDescription(/Seu plano permite até 3 cargos\./);
    // O formulário continua visível
    expect(screen.getByLabelText("Nome do cargo")).toBeInTheDocument();
    expect(await axeInAct(view.container)).toHaveNoViolations();

    await user.type(screen.getByLabelText("Nome do cargo"), "Caixa");
    await user.click(save);
    expect(api.requestsTo("/api/companies/3/positions", "POST")).toHaveLength(0);
    expect(screen.queryByText("Lista de cargos")).not.toBeInTheDocument();
  });

  it("cargo novo abaixo do limite não mostra o aviso", async () => {
    const { api } = renderNew(
      [],
      planSummary({
        code: "free",
        name: "Grátis",
        limits: { maxTeams: 0, maxMembers: 10, maxPositions: 3 },
        usage: { members: 2, reservedSeats: 0, teams: 0, positions: 2 },
      }),
    );
    await waitForCompany(api);
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Salvar cargo" })).not.toHaveAttribute("aria-disabled");
  });

  it("criar no limite do plano (422 plan_limit_positions) mostra a recusa em linha com o upgrade", async () => {
    const { api, user } = renderNew([
      {
        method: "POST",
        url: "/api/companies/3/positions",
        response: codedErrorResponse(422, "Seu plano permite até 3 cargos.", "plan_limit_positions"),
      },
    ]);
    await waitForCompany(api);
    await user.type(screen.getByLabelText("Nome do cargo"), "Caixa");
    await user.click(screen.getByRole("button", { name: "Salvar cargo" }));

    const alert = await screen.findByRole("alert");
    expect(alert).toHaveTextContent("Seu plano permite até 3 cargos.");
    expect(within(alert).getByRole("link", { name: "Fazer upgrade" })).toBeInTheDocument();
    expect(screen.queryByText("Lista de cargos")).not.toBeInTheDocument();
  });

  it("cargo novo com 'Não registra ponto': jornada sai do DOM e envia só recordsPunches e vigência, sem violações", async () => {
    const today = todayInZone("America/Sao_Paulo");
    const { api, view, user } = renderNew([
      {
        method: "POST",
        url: "/api/companies/3/positions",
        response: jsonResponse({ ...position, positionId: 7, name: "Diretoria", recordsPunches: false }, { status: 201 }),
      },
    ]);
    await waitForCompany(api);

    const toggle = screen.getByRole("switch", { name: "Não registra ponto" });
    expect(toggle).toHaveAttribute("aria-checked", "false");
    expect(toggle).toHaveAccessibleDescription(/Para cargos como diretoria e sócios/);
    expect(screen.getByLabelText("Carga semanal")).toBeInTheDocument();

    await user.click(toggle);
    expect(toggle).toHaveAttribute("aria-checked", "true");
    // FR-001: modo, dias, períodos e cargas saem do formulário (não só desabilitados)
    expect(screen.queryByLabelText("Carga semanal")).not.toBeInTheDocument();
    expect(screen.queryAllByLabelText("Nome do período")).toHaveLength(0);
    expect(screen.getByLabelText("Vale a partir de")).toHaveValue(today);
    expect(screen.getAllByText(`Não registra ponto · a partir de ${formatYmdNumeric(today)}`).length).toBeGreaterThan(0);
    expect(await axeInAct(view.container)).toHaveNoViolations();

    await user.type(screen.getByLabelText("Nome do cargo"), "Diretoria");
    await user.click(screen.getByRole("button", { name: "Salvar cargo" }));

    expect(await screen.findByText("Lista de cargos")).toBeInTheDocument();
    expect(api.requestsTo("/api/companies/3/positions", "POST")[0]?.body).toEqual({
      name: "Diretoria",
      schedule: { recordsPunches: false, effectiveFrom: today },
    });
  });

  it("ligar em cargo com membros: pede vigência (não passada), avisa os membros e grava a nova versão", async () => {
    const today = todayInZone("America/Sao_Paulo");
    const from = addDays(today, 5);
    const { api, user } = renderEdit([
      {
        method: "PUT",
        url: "/api/companies/3/positions/4/schedule",
        response: jsonResponse({ scheduleId: 10, mode: "weekly", effectiveFrom: from, recordsPunches: false, weeklyMinutes: 0, days: [] }),
      },
    ]);
    const name = await screen.findByLabelText("Nome do cargo");
    await waitFor(() => expect(name).toHaveValue("Atendente"));

    await user.click(screen.getByRole("switch", { name: "Não registra ponto" }));
    const date = screen.getByLabelText("Vale a partir de");
    expect(date).toHaveValue(today);
    expect(screen.getByText(/deixam de registrar ponto a partir de/)).toHaveTextContent(
      `Os 6 membros deste cargo deixam de registrar ponto a partir de ${formatYmdNumeric(today)}.`,
    );

    // Vigência no passado: erro ligado ao campo e nada é enviado
    fireEvent.change(date, { target: { value: addDays(today, -1) } });
    await user.click(screen.getByRole("button", { name: "Salvar cargo" }));
    expect(date).toHaveAccessibleDescription(/A vigência não pode começar no passado\./);
    expect(date).toHaveFocus();
    expect(api.requestsTo("/api/companies/3/positions/4/schedule", "PUT")).toHaveLength(0);

    fireEvent.change(date, { target: { value: from } });
    expect(screen.getByText(/deixam de registrar ponto a partir de/)).toHaveTextContent(formatYmdNumeric(from));
    await user.click(screen.getByRole("button", { name: "Salvar cargo" }));

    expect(await screen.findByText("Lista de cargos")).toBeInTheDocument();
    expect(api.requestsTo("/api/companies/3/positions/4/schedule", "PUT")[0]?.body).toEqual({
      recordsPunches: false,
      effectiveFrom: from,
    });
    expect(api.requestsTo("/api/companies/3/positions/4", "PUT")).toHaveLength(0);
  });

  it("cargo já salvo sem ponto: o cartão do meio só tem o texto com a data e o resumo mostra \"a partir de\", sem violações (A-7)", async () => {
    const since = "2026-11-20";
    const exempt: PositionInfo = {
      ...position,
      positionId: 7,
      name: "Diretoria",
      recordsPunches: false,
      currentSchedule: { scheduleId: 12, mode: "weekly", effectiveFrom: since, recordsPunches: false, weeklyMinutes: 0, days: [] },
      scheduleHistory: [
        { scheduleId: 12, mode: "weekly", effectiveFrom: since, recordsPunches: false, weeklyMinutes: 0, days: [] },
        { ...(position.currentSchedule as NonNullable<PositionInfo["currentSchedule"]>) },
      ],
    };
    seedSession();
    const api = mockFetch([{ method: "GET", url: "/api/companies/3/positions/7", response: jsonResponse(exempt) }, ...companyRoutes]);
    const view = renderRoute(<PositionEditorPage />, { path: ROUTE_PATTERNS.position, initialEntry: paths.position(7) });
    await waitForCompany(api);

    expect(await screen.findByRole("heading", { level: 1, name: "Diretoria" })).toBeInTheDocument();
    expect(screen.getByRole("switch", { name: "Não registra ponto" })).toHaveAttribute("aria-checked", "true");
    expect(
      screen.getByText(
        `Este cargo não registra ponto desde ${formatYmdNumeric(since)}. Para voltar a registrar, desligue o interruptor e defina a jornada.`,
      ),
    ).toBeInTheDocument();
    // A faixa aparece uma vez só (no "Resumo"), com a data
    expect(screen.getAllByText(`Não registra ponto · a partir de ${formatYmdNumeric(since)}`)).toHaveLength(1);
    expect(screen.queryByText("Não registra ponto", { selector: "p" })).not.toBeInTheDocument();
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("renomeia sem gravar nova jornada quando só o nome muda", async () => {
    const { api, user } = renderEdit([
      {
        method: "PUT",
        url: "/api/companies/3/positions/4",
        response: jsonResponse({ ...position, name: "Atendente sênior" }),
      },
      { method: "PUT", url: "/api/companies/3/positions/4/schedule", response: emptyResponse() },
    ]);
    const name = await screen.findByLabelText("Nome do cargo");
    await waitFor(() => expect(name).toHaveValue("Atendente"));

    await user.clear(name);
    await user.type(name, "Atendente sênior");
    await user.click(screen.getByRole("button", { name: "Salvar cargo" }));

    expect(await screen.findByText("Lista de cargos")).toBeInTheDocument();
    expect(api.requestsTo("/api/companies/3/positions/4", "PUT")[0]?.body).toEqual({ name: "Atendente sênior" });
    expect(api.requestsTo("/api/companies/3/positions/4/schedule", "PUT")).toHaveLength(0);
  });
});
