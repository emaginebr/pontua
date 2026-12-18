import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import MemberDetailPage from "../MemberDetailPage";
import { codedErrorResponse, emptyResponse, errorResponse, jsonResponse, mockFetch } from "../../test/fetchMock";
import type { MockRoute } from "../../test/fetchMock";
import { TODAY, dayRecord, hoursSummary, punch } from "../../test/fixtures";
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
import type { MemberInfo } from "../../types/member";
import { ROUTE_PATTERNS, paths } from "../../routes/paths";

/** Gerente da equipe Suporte (memberId 30), não responsável. */
const MANAGER = myAccessInfo({ memberId: 30, isOwner: false, managedTeams: [{ teamId: 3, name: "Suporte" }] });

const joao = (overrides: Partial<MemberInfo> = {}): MemberInfo =>
  memberInfo({
    memberId: 15,
    userId: 22,
    name: "João Lima",
    email: "joao@ex.com",
    isOwner: false,
    position: { positionId: 4, name: "Atendente" },
    joinedAt: "2026-11-03T12:00:00Z",
    positionHistory: [{ positionId: 4, name: "Atendente", effectiveFrom: "2026-11-03" }],
    scheduleHistory: [],
    ...overrides,
  });

const setup = async (member: MemberInfo = joao(), routes: MockRoute[] = [], access?: MyAccessInfo) => {
  seedSession();
  const api = mockFetch([
    ...routes,
    {
      method: "GET",
      url: "/api/companies",
      response: jsonResponse([companySummary(access ? { isOwner: access.isOwner, managesTeams: access.managedTeams.length > 0, memberId: access.memberId } : {})]),
    },
    { method: "GET", url: "/api/companies/3", response: jsonResponse(companyInfo(access ? { myAccess: access } : {})) },
    { method: "GET", url: "/api/companies/3/members/me", response: jsonResponse(memberInfo()) },
    { method: "GET", url: `/api/companies/3/members/${member.memberId}`, response: jsonResponse(member) },
    {
      method: "GET",
      url: `/api/companies/3/members/${member.memberId}/punches`,
      response: jsonResponse([dayRecord({ punches: [punch({ memberId: member.memberId })] })]),
    },
    { method: "GET", url: `/api/companies/3/members/${member.memberId}/summary`, response: jsonResponse(hoursSummary()) },
    {
      method: "GET",
      url: "/api/companies/3/positions",
      response: jsonResponse([
        { positionId: 4, name: "Atendente", activeMembers: 3, currentSchedule: null },
        { positionId: 6, name: "Padeiro", activeMembers: 2, currentSchedule: null },
      ]),
    },
  ]);
  const view = await renderRouteReady(<MemberDetailPage />, {
    path: ROUTE_PATTERNS.member,
    initialEntry: paths.member(member.memberId),
    extraRoutes: [{ path: ROUTE_PATTERNS.settings, element: <p>Tela de configurações</p> }],
  });
  await screen.findByRole("heading", { level: 1, name: member.name });
  return { api, view, user: userEvent.setup() };
};

describe("MemberDetailPage", () => {
  it("mostra dados, cargo, jornada, histórico e resumo do período do membro, sem violações", async () => {
    const { api, view, user } = await setup();

    expect(screen.getByText("Membro")).toBeInTheDocument();
    expect(screen.getAllByText("Atendente").length).toBeGreaterThan(0);
    expect(screen.getByText("Do cargo")).toBeInTheDocument();
    expect(await screen.findByRole("region", { name: "Totais do período" })).toBeInTheDocument();
    expect(api.requestsTo("/api/companies/3/members/15/punches", "GET")[0]?.path).toMatch(/month=/);
    // No celular, dia passado sem pendência começa recolhido (revisão T070, I-09)
    const dayHeader = screen.getByRole("button", { expanded: false, name: /^ter|^qua|^qui|^sex|^sáb|^dom|^seg/ });
    await user.click(dayHeader);
    // Uma marcação só: a ficha compacta inteira é o link do detalhe (components.md §3.3a)
    const chip = screen.getByRole("link", { name: "Ver detalhes da marcação Entrada, marcado às 08:00" });
    expect(chip).toHaveTextContent("08:00");
    expect(chip.closest("ol")).toHaveAccessibleName("Marcações do dia");
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("troca o cargo a partir de uma data", async () => {
    const { api, user } = await setup(joao(), [
      {
        method: "PUT",
        url: "/api/companies/3/members/15/position",
        response: jsonResponse(joao({ position: { positionId: 6, name: "Padeiro" } })),
      },
    ]);

    await user.click(screen.getByRole("button", { name: "Trocar cargo" }));
    const dialog = await screen.findByRole("dialog", { name: "Trocar o cargo de João Lima" });
    await within(dialog).findByRole("option", { name: "Padeiro" });
    await user.selectOptions(within(dialog).getByLabelText("Novo cargo"), "6");
    expect(within(dialog).getByLabelText("A partir de")).toHaveValue(TODAY);
    await user.click(within(dialog).getByRole("button", { name: "Trocar cargo" }));

    expect(await screen.findByText("Cargo de João atualizado")).toBeInTheDocument();
    expect(api.requestsTo("/api/companies/3/members/15/position", "PUT")[0]?.body).toEqual({
      positionId: 6,
      effectiveFrom: TODAY,
    });
  });

  it("gerente vê só \"Trocar cargo\" e troca o cargo de um colaborador da equipe", async () => {
    const { api, user } = await setup(
      joao({ teams: [{ teamId: 3, name: "Suporte" }] }),
      [
        {
          method: "PUT",
          url: "/api/companies/3/members/15/position",
          response: jsonResponse(joao({ position: { positionId: 6, name: "Padeiro" } })),
        },
      ],
      MANAGER,
    );

    expect(screen.queryByRole("button", { name: "Desativar João" })).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Definir jornada própria" })).not.toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Trocar cargo" }));
    const dialog = await screen.findByRole("dialog", { name: "Trocar o cargo de João Lima" });
    await within(dialog).findByRole("option", { name: "Padeiro" });
    await user.selectOptions(within(dialog).getByLabelText("Novo cargo"), "6");
    await user.click(within(dialog).getByRole("button", { name: "Trocar cargo" }));

    // O estado do sonner é global: o toast do teste anterior pode ainda estar na lista
    expect((await screen.findAllByText("Cargo de João atualizado")).length).toBeGreaterThan(0);
    expect(api.requestsTo("/api/companies/3/members/15/position", "PUT")).toHaveLength(1);
  });

  it("gerente: troca de cargo de outro gerente das suas equipes fica desabilitada com o motivo", async () => {
    const { view } = await setup(
      joao({ teams: [{ teamId: 3, name: "Suporte" }], managedTeams: [{ teamId: 3, name: "Suporte" }] }),
      [],
      MANAGER,
    );

    const button = screen.getByRole("button", { name: "Trocar cargo" });
    expect(button).toBeDisabled();
    expect(button).toHaveAccessibleDescription("Você não pode trocar o cargo de quem também gerencia uma equipe sua.");
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("mostra as equipes do membro em chips, com a indicação de gerente, sem ação de gestor por cargo", async () => {
    const { api, view } = await setup(
      joao({
        teams: [
          { teamId: 3, name: "Suporte" },
          { teamId: 7, name: "Vendas" },
        ],
        managedTeams: [
          { teamId: 3, name: "Suporte" },
          { teamId: 9, name: "Loja Norte" },
        ],
      }),
    );

    const teamsCell = screen.getByText("Equipes").nextElementSibling as HTMLElement;
    expect(teamsCell.tagName).toBe("DD");
    // A-8: um chip por equipe; colaborador e gerente da mesma equipe = um chip só
    const chips = within(teamsCell).getAllByRole("listitem");
    expect(chips.map((item) => item.textContent)).toEqual(["Suporte · gerente", "Vendas", "Loja Norte · gerente"]);
    expect(screen.queryByText("Gerente de")).not.toBeInTheDocument();
    // Papel "Gerente" (gerencia ao menos uma equipe)
    expect(screen.getByText("Gerente")).toBeInTheDocument();
    // O gestor por cargo foi removido (FR-027): sem botão e sem chamada `PUT .../manager`
    expect(screen.queryByRole("button", { name: /gestor/i })).not.toBeInTheDocument();
    expect(api.requestsTo("/api/companies/3/members/15/manager")).toHaveLength(0);
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("membro sem equipe mostra \"Sem equipe\" e nenhum chip", async () => {
    await setup();

    expect(screen.getByText("Sem equipe")).toBeInTheDocument();
    expect(screen.queryByText(/· gerente/)).not.toBeInTheDocument();
  });

  it("desativar o responsável é bloqueado com explicação e atalho para a transferência", async () => {
    const { api, user } = await setup(
      memberInfo({ positionHistory: [], scheduleHistory: [], joinedAt: "2026-11-01T12:00:00Z" }),
    );

    await user.click(screen.getByRole("button", { name: "Desativar Ana" }));
    const dialog = await screen.findByRole("dialog", { name: "Não é possível desativar você" });
    expect(within(dialog).getByText(/Transfira a responsabilidade para outro membro/)).toBeInTheDocument();
    expect(within(dialog).getByRole("link", { name: "Transferir responsabilidade" })).toHaveAttribute(
      "href",
      paths.settings(),
    );
    expect(api.requestsTo("/api/companies/3/members/12/deactivate")).toHaveLength(0);
    // Não há mais ação de gestor por cargo
    expect(screen.queryByRole("button", { name: /gestor/i })).not.toBeInTheDocument();
  });

  it("desativa um membro com confirmação e mostra o erro da API se houver", async () => {
    const { api, user } = await setup(joao(), [
      { method: "POST", url: "/api/companies/3/members/15/deactivate", response: errorResponse(422, "Não foi possível desativar.") },
    ]);

    await user.click(screen.getByRole("button", { name: "Desativar João" }));
    const dialog = await screen.findByRole("dialog", { name: "Desativar João Lima?" });
    expect(within(dialog).getByRole("button", { name: "Cancelar" })).toHaveFocus();
    await user.click(within(dialog).getByRole("button", { name: "Desativar" }));

    expect(await screen.findAllByText("Não foi possível desativar.")).not.toHaveLength(0);
    expect(api.requestsTo("/api/companies/3/members/15/deactivate", "POST")).toHaveLength(1);

    api.use({ method: "POST", url: "/api/companies/3/members/15/deactivate", response: emptyResponse() });
    api.use({ method: "GET", url: "/api/companies/3/members/15", response: jsonResponse(joao({ status: "inactive" })) });
    await user.click(within(dialog).getByRole("button", { name: "Desativar" }));
    expect(await screen.findByText("João Lima foi desativado")).toBeInTheDocument();
    await waitFor(() => expect(screen.getByRole("button", { name: "Reativar João" })).toBeInTheDocument());
  });

  it("reativação recusada por limite do plano mostra o motivo em linha com o upgrade (botão segue habilitado)", async () => {
    const { api, user, view } = await setup(joao({ status: "inactive" }), [
      {
        method: "POST",
        url: "/api/companies/3/members/15/reactivate",
        response: codedErrorResponse(422, "Seu plano permite até 10 colaboradores.", "plan_limit_members"),
      },
    ]);

    const button = screen.getByRole("button", { name: "Reativar João" });
    expect(button).toBeEnabled();
    await user.click(button);
    const dialog = await screen.findByRole("dialog", { name: "Reativar João Lima?" });
    await user.click(within(dialog).getByRole("button", { name: "Reativar" }));

    const alert = await screen.findByRole("alert");
    expect(alert).toHaveTextContent("Seu plano permite até 10 colaboradores.");
    expect(within(alert).getByRole("link", { name: "Fazer upgrade" })).toHaveAttribute("href", paths.plan());
    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(screen.getByRole("button", { name: "Reativar João" })).toBeEnabled();
    expect(api.requestsTo("/api/companies/3/members/15/reactivate", "POST")).toHaveLength(1);
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("reativação recusada por cargo arquivado (422 position_archived) mostra a mensagem do servidor em linha, sem upgrade", async () => {
    const message = "Este cargo está arquivado.";
    const { user } = await setup(joao({ status: "inactive" }), [
      {
        method: "POST",
        url: "/api/companies/3/members/15/reactivate",
        response: codedErrorResponse(422, message, "position_archived"),
      },
    ]);

    await user.click(screen.getByRole("button", { name: "Reativar João" }));
    const dialog = await screen.findByRole("dialog", { name: "Reativar João Lima?" });
    await user.click(within(dialog).getByRole("button", { name: "Reativar" }));

    const alert = await screen.findByRole("alert");
    expect(alert).toHaveTextContent(message);
    expect(within(alert).queryByRole("link", { name: "Fazer upgrade" })).not.toBeInTheDocument();
    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(screen.getByRole("button", { name: "Reativar João" })).toBeEnabled();
  });
});
