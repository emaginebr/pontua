import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import PositionsPage from "../PositionsPage";
import { codedErrorResponse, emptyResponse, errorResponse, jsonResponse, mockFetch } from "../../test/fetchMock";
import type { MockRoute, RecordedRequest } from "../../test/fetchMock";
import {
  axeInAct,
  companyInfo,
  companySummary,
  memberInfo,
  planSummary,
  renderRouteReady,
  seedSession,
} from "../../test/renderWithProviders";
import type { PositionInfo } from "../../types/position";
import { ROUTE_PATTERNS, paths } from "../../routes/paths";

const schedule = {
  scheduleId: 9,
  mode: "weekly" as const,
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
};

const position = (positionId: number, name: string, overrides: Partial<PositionInfo> = {}): PositionInfo => ({
  positionId,
  name,
  activeMembers: 1,
  archivedAt: null,
  hasMemberHistory: true,
  recordsPunches: true,
  currentSchedule: schedule,
  ...overrides,
});

const ACTIVE = [position(1, "Atendente", { activeMembers: 6 }), position(2, "Caixa", { activeMembers: 0 }), position(3, "Gerente")];
const PADEIRO = position(12, "Padeiro", { activeMembers: 0, archivedAt: "2026-11-15", hasMemberHistory: true });
const ESTOQUISTA = position(15, "Estoquista", { activeMembers: 0, archivedAt: "2026-11-28", hasMemberHistory: false });

/** Plano Grátis com 3 de 3 cargos (limite atingido). */
const FULL_FREE = planSummary({
  code: "free",
  name: "Grátis",
  limits: { maxTeams: 0, maxMembers: 10, maxPositions: 3 },
  usage: { members: 2, reservedSeats: 0, teams: 0, positions: 3 },
});

interface Lists {
  active: PositionInfo[];
  archived: PositionInfo[];
}

const setup = async (lists: Lists, routes: MockRoute[] = [], search = "") => {
  seedSession();
  const api = mockFetch([
    ...routes,
    {
      method: "GET",
      url: "/api/companies/3/positions",
      response: (request: RecordedRequest) =>
        jsonResponse(request.path.includes("status=archived") ? lists.archived : lists.active),
    },
    { method: "GET", url: "/api/companies", response: jsonResponse([companySummary()]) },
    { method: "GET", url: "/api/companies/3", response: jsonResponse(companyInfo({ plan: FULL_FREE })) },
    { method: "GET", url: "/api/companies/3/members/me", response: jsonResponse(memberInfo()) },
  ]);
  const user = userEvent.setup();
  const view = await renderRouteReady(<PositionsPage />, {
    path: ROUTE_PATTERNS.positions,
    initialEntry: `${paths.positions()}${search}`,
  });
  await screen.findByRole("radio", { name: `Arquivados (${lists.archived.length})` });
  return { api, user, view };
};

const cardOf = (name: string): HTMLElement => {
  const li = screen.getByRole("button", { name: `Desarquivar o cargo ${name}` }).closest("li");
  if (!li) throw new Error(`cartão de ${name} não encontrado`);
  return li;
};

describe("PositionsPage", () => {
  it("no limite: uso de cargos, 'Novo cargo' aria-disabled com o motivo e o upgrade, alternância com contagens, sem violações", async () => {
    const { api, view } = await setup({ active: ACTIVE, archived: [PADEIRO, ESTOQUISTA] });

    expect(screen.getByText("3 ativos · 2 arquivados")).toBeInTheDocument();
    expect(screen.getByRole("group", { name: "Cargos: 3 de 3 usados, limite atingido" })).toBeInTheDocument();
    const newButton = screen.getByRole("button", { name: "Novo cargo" });
    expect(newButton).toHaveAttribute("aria-disabled", "true");
    expect(newButton).toHaveAccessibleDescription("Seu plano permite até 3 cargos.");
    expect(screen.getByRole("link", { name: "Fazer upgrade" })).toHaveAttribute("href", paths.plan());
    expect(screen.queryByRole("link", { name: "Novo cargo" })).not.toBeInTheDocument();

    expect(screen.getByRole("radiogroup", { name: "Situação dos cargos" })).toBeInTheDocument();
    expect(screen.getByRole("radio", { name: "Ativos (3)" })).toBeChecked();
    expect(screen.getByText("Nenhum membro hoje")).toBeInTheDocument();
    // Lista de ativos com `status=active`; aba de arquivados com `status=archived`
    const requested = api.requestsTo("/api/companies/3/positions", "GET").map((request) => request.path);
    expect(requested).toEqual(expect.arrayContaining(["/api/companies/3/positions?status=active", "/api/companies/3/positions?status=archived"]));
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("abaixo do limite: 'Novo cargo' é o link de sempre", async () => {
    await setup({ active: ACTIVE.slice(0, 2), archived: [] });
    expect(screen.getByRole("link", { name: "Novo cargo" })).toHaveAttribute("href", paths.positionNew());
    expect(screen.getByRole("group", { name: "Cargos: 2 de 3 usados" })).toBeInTheDocument();
  });

  it("aba Arquivados: aviso, selo, datas e 'Excluir' só no que nunca teve colaborador; URL com ?status=archived", async () => {
    const { user, view } = await setup({ active: ACTIVE, archived: [PADEIRO, ESTOQUISTA] });

    await user.click(screen.getByRole("radio", { name: "Arquivados (2)" }));
    expect(screen.getByTestId("location")).toHaveTextContent("/company/positions?status=archived");
    expect(
      screen.getByText(
        "Cargos arquivados não contam no limite e não aparecem na escolha de cargo. Desarquivar volta a contar: com 3 de 3 cargos, libere uma vaga ou faça upgrade antes.",
      ),
    ).toBeInTheDocument();

    const padeiro = cardOf("Padeiro");
    expect(within(padeiro).getByText("Arquivado")).toBeInTheDocument();
    expect(within(padeiro).getByText(/^Arquivado em 15\/11\/2026 · Seg–Sex/)).toBeInTheDocument();
    expect(within(padeiro).getByText("Já teve colaboradores, por isso não pode ser excluído.")).toBeInTheDocument();
    expect(within(padeiro).getByRole("link", { name: /Padeiro/ })).toHaveAttribute("href", paths.position(12));
    expect(within(padeiro).queryByRole("button", { name: /^Excluir/ })).not.toBeInTheDocument();

    const estoquista = cardOf("Estoquista");
    expect(within(estoquista).getByText("Nunca teve colaboradores.")).toBeInTheDocument();
    expect(within(estoquista).getByRole("button", { name: "Excluir o cargo Estoquista" })).toBeInTheDocument();
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("desarquivar recusado no limite: PlanLimitError dentro do cartão, sem confirmação", async () => {
    const { api, user } = await setup(
      { active: ACTIVE, archived: [PADEIRO, ESTOQUISTA] },
      [
        {
          method: "POST",
          url: "/api/companies/3/positions/12/unarchive",
          response: codedErrorResponse(422, "Seu plano permite até 3 cargos.", "plan_limit_positions"),
        },
      ],
      "?status=archived",
    );

    await user.click(screen.getByRole("button", { name: "Desarquivar o cargo Padeiro" }));

    const alert = await within(cardOf("Padeiro")).findByRole("alert");
    expect(alert).toHaveTextContent("Seu plano permite até 3 cargos.");
    expect(within(alert).getByRole("link", { name: "Fazer upgrade" })).toHaveAttribute("href", paths.plan());
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    expect(api.requestsTo("/api/companies/3/positions/12/unarchive", "POST")).toHaveLength(1);
    // O outro cartão não mostra a recusa
    expect(within(cardOf("Estoquista")).queryByRole("alert")).not.toBeInTheDocument();
  });

  it("desarquivar com vaga: toast, o cartão sai da aba e as contagens sobem", async () => {
    const lists: Lists = { active: ACTIVE.slice(0, 2), archived: [PADEIRO] };
    const { user } = await setup(
      lists,
      [
        {
          method: "POST",
          url: "/api/companies/3/positions/12/unarchive",
          response: () => {
            lists.active = [...lists.active, { ...PADEIRO, archivedAt: null }];
            lists.archived = [];
            return emptyResponse();
          },
        },
      ],
      "?status=archived",
    );

    await user.click(screen.getByRole("button", { name: "Desarquivar o cargo Padeiro" }));

    expect(await screen.findByText("Cargo Padeiro desarquivado.")).toBeInTheDocument();
    expect(await screen.findByText("Nenhum cargo arquivado")).toBeInTheDocument();
    await waitFor(() => expect(screen.getByRole("radio", { name: "Ativos (3)" })).toBeInTheDocument());
  });

  it("excluir pela aba Arquivados recusado (409): texto do cliente e só 'Fechar'", async () => {
    const { user } = await setup(
      { active: ACTIVE, archived: [ESTOQUISTA] },
      [
        {
          method: "DELETE",
          url: "/api/companies/3/positions/15",
          response: errorResponse(409, "Este cargo já teve colaboradores e não pode ser excluído. Arquive-o para tirá-lo do limite."),
        },
      ],
      "?status=archived",
    );

    await user.click(screen.getByRole("button", { name: "Excluir o cargo Estoquista" }));
    const dialog = await screen.findByRole("dialog", { name: "Excluir o cargo Estoquista?" });
    expect(within(dialog).getByText("Não dá para desfazer.")).toBeInTheDocument();
    await user.click(within(dialog).getByRole("button", { name: "Excluir cargo" }));

    const blocked = await screen.findByRole("dialog", { name: "Não dá para excluir o cargo Estoquista" });
    expect(within(blocked).getByRole("alert")).toHaveTextContent(
      "Este cargo já teve colaboradores e não pode ser excluído. Ele continua arquivado e fora do limite.",
    );
    expect(within(blocked).queryByRole("button", { name: "Arquivar cargo" })).not.toBeInTheDocument();
    expect(within(blocked).queryByRole("button", { name: "Excluir cargo" })).not.toBeInTheDocument();
    const closeButtons = within(blocked).getAllByRole("button", { name: "Fechar" });
    await waitFor(() => expect(closeButtons[closeButtons.length - 1]).toHaveFocus());
  });
});
