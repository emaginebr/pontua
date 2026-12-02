import { act, fireEvent, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { axe } from "vitest-axe";
import PositionEditorPage from "../PositionEditorPage";
import { emptyResponse, errorResponse, jsonResponse, mockFetch } from "../../test/fetchMock";
import type { MockRoute } from "../../test/fetchMock";
import { axeInAct, companyInfo, companySummary, memberInfo, renderRoute, seedSession } from "../../test/renderWithProviders";
import type { PositionInfo } from "../../types/position";
import { addDays, formatYmdNumeric, todayInZone } from "../../utils/dateTime";

const position: PositionInfo = {
  positionId: 4,
  name: "Atendente",
  activeMembers: 6,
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

const waitForCompany = async (api: ReturnType<typeof mockFetch>) => {
  await waitFor(() => expect(api.requestsTo("/api/companies/3/members/me")).toHaveLength(1));
  await act(() => new Promise((resolve) => setTimeout(resolve, 20)));
};

const renderNew = (routes: MockRoute[] = []) => {
  seedSession();
  const api = mockFetch([...routes, ...companyRoutes]);
  const view = renderRoute(<PositionEditorPage />, {
    path: "/empresa/cargos/novo",
    extraRoutes: [{ path: "/empresa/cargos", element: <p>Lista de cargos</p> }],
  });
  return { api, view, user: userEvent.setup() };
};

const renderEdit = (routes: MockRoute[] = []) => {
  seedSession();
  const api = mockFetch([
    ...routes,
    { method: "GET", url: "/api/companies/3/positions/4", response: jsonResponse(position) },
    ...companyRoutes,
  ]);
  const view = renderRoute(<PositionEditorPage />, {
    path: "/empresa/cargos/:positionId",
    initialEntry: "/empresa/cargos/4",
    extraRoutes: [{ path: "/empresa/cargos", element: <p>Lista de cargos</p> }],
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

  it.each([
    [422, "Não é possível excluir um cargo com membros ativos."],
    [409, "Este cargo tem histórico de marcações e não pode ser excluído."],
  ])("exclusão recusada (%i) explica o motivo e sugere renomear", async (status, message) => {
    const { api, view, user } = renderEdit([
      { method: "DELETE", url: "/api/companies/3/positions/4", response: errorResponse(status, message) },
    ]);
    expect(await screen.findByRole("heading", { level: 1, name: "Atendente" })).toBeInTheDocument();
    expect(screen.getByLabelText("Nome do cargo")).toHaveValue("Atendente");
    expect(screen.getByText("Seg–Sex · 2 marcações · 44 h/semana")).toBeInTheDocument();

    await user.click(screen.getByRole("button", { name: "Excluir cargo" }));
    const dialog = await screen.findByRole("dialog", { name: "Excluir o cargo Atendente?" });
    await user.click(within(dialog).getByRole("button", { name: "Excluir cargo" }));

    const alert = await screen.findByText(new RegExp(`${message} Se quiser reaproveitá-lo, renomeie o cargo`));
    expect(alert.closest("[role='alert']")).not.toBeNull();
    expect(api.requestsTo("/api/companies/3/positions/4", "DELETE")).toHaveLength(1);
    expect(screen.queryByText("Lista de cargos")).not.toBeInTheDocument();
    expect(await axe(view.container)).toHaveNoViolations();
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
    const view = renderRoute(<PositionEditorPage />, { path: "/empresa/cargos/:positionId", initialEntry: "/empresa/cargos/7" });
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
