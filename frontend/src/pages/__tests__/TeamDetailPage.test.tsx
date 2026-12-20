import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import TeamDetailPage from "../TeamDetailPage";
import { ROUTE_PATTERNS, paths } from "../../routes/paths";
import { jsonResponse, mockFetch } from "../../test/fetchMock";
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
import { setMatchMedia } from "../../test/matchMedia";
import { DESKTOP_QUERY } from "../../hooks/useMediaQuery";
import type { MyAccessInfo } from "../../types/company";
import type { InvitationInfo } from "../../types/invitation";
import type { PositionInfo } from "../../types/position";
import type { MemberPick, TeamCollaboratorInfo, TeamDetail, TeamManagerInfo } from "../../types/team";

const collaborator = (overrides: Partial<TeamCollaboratorInfo> = {}): TeamCollaboratorInfo => ({
  memberId: 21,
  name: "Bia Souza",
  position: { positionId: 4, name: "Atendente" },
  isManager: false,
  otherTeams: ["Loja Norte"],
  addedAt: "2026-12-01T12:00:00Z",
  addedBy: "Ana Silva",
  ...overrides,
});

const manager = (overrides: Partial<TeamManagerInfo> = {}): TeamManagerInfo => ({
  memberId: 15,
  name: "Carla Mendes",
  assignedAt: "2026-12-02T15:00:00Z",
  assignedBy: "Ana Silva",
  ...overrides,
});

const DETAIL: TeamDetail = {
  teamId: 3,
  name: "Loja Centro",
  managers: [manager()],
  collaborators: [collaborator(), collaborator({ memberId: 15, name: "Carla Mendes", isManager: true, otherTeams: [] })],
};

const CANDIDATES: MemberPick[] = [
  { memberId: 30, name: "Caio Reis", position: "Atendente", teams: ["Vendas"] },
  { memberId: 31, name: "Davi Rocha", position: "Entregador", teams: [] },
];

const INVITATION: InvitationInfo = {
  invitationId: 5,
  position: { positionId: 4, name: "Atendente" },
  team: { teamId: 3, name: "Loja Centro" },
  token: "abc",
  url: "https://pontua.site/convite/abc",
  status: "active",
  expiresAt: "2026-12-09T15:00:00Z",
  acceptedCount: 0,
  maxUses: 1,
  createdBy: "Carla Mendes",
  createdAt: "2026-12-02T15:00:00Z",
};

const POSITIONS: PositionInfo[] = [
  { positionId: 4, name: "Atendente", activeMembers: 3, recordsPunches: true, currentSchedule: null },
  { positionId: 6, name: "Padeiro", activeMembers: 2, recordsPunches: true, currentSchedule: null },
];

/** Gerente da Loja Centro (Carla, memberId 15), não responsável. */
const MANAGER_ACCESS: Partial<MyAccessInfo> = {
  isOwner: false,
  memberId: 15,
  managedTeams: [{ teamId: 3, name: "Loja Centro" }],
};

const setup = async (routes: MockRoute[] = [], access: Partial<MyAccessInfo> = {}) => {
  seedSession();
  const isOwner = access.isOwner ?? true;
  const api = mockFetch([
    ...routes,
    { method: "GET", url: "/api/companies/3/invitations", response: jsonResponse([INVITATION]) },
    { method: "GET", url: "/api/companies/3/positions", response: jsonResponse(POSITIONS) },
    { method: "GET", url: "/api/companies", response: jsonResponse([companySummary({ isOwner, managesTeams: !isOwner })]) },
    { method: "GET", url: "/api/companies/3", response: jsonResponse(companyInfo({ myAccess: myAccessInfo(access) })) },
    { method: "GET", url: "/api/companies/3/members/me", response: jsonResponse(memberInfo({ isOwner })) },
    { method: "GET", url: "/api/companies/3/teams/3", response: jsonResponse(DETAIL) },
    { method: "GET", url: "/api/companies/3/teams/3/candidates", response: jsonResponse(CANDIDATES) },
  ]);
  const user = userEvent.setup();
  const view = await renderRouteReady(<TeamDetailPage />, {
    path: ROUTE_PATTERNS.team,
    initialEntry: paths.team(3),
  });
  return { api, user, view };
};

describe("TeamDetailPage", () => {
  it("mostra colaboradores (com outras equipes) e gerentes com quem designou, sem violações", async () => {
    setMatchMedia((query) => query === DESKTOP_QUERY);
    const { view } = await setup();

    expect(await screen.findByRole("heading", { level: 1, name: "Loja Centro" })).toBeInTheDocument();
    expect(screen.getByText("2 colaboradores · 1 gerente")).toBeInTheDocument();
    const collaborators = screen.getByRole("list", { name: "Colaboradores" });
    expect(within(collaborators).getByText("Atendente · também em Loja Norte")).toBeInTheDocument();
    expect(within(collaborators).getByRole("button", { name: "Remover Bia Souza da equipe" })).toBeInTheDocument();
    const managers = screen.getByRole("list", { name: "Gerentes" });
    expect(within(managers).getByText("Designado por Ana Silva em 02/12/2026")).toBeInTheDocument();
    expect(within(managers).getByRole("button", { name: "Remover a gerência de Carla Mendes" })).toBeInTheDocument();
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("equipe com região (014): subtítulo mostra 'Região {nome}'", async () => {
    await setup([
      {
        method: "GET",
        url: "/api/companies/3/teams/3",
        response: jsonResponse({ ...DETAIL, region: { regionId: 1, name: "Curitiba" } }),
      },
    ]);
    expect(await screen.findByRole("heading", { level: 1, name: "Loja Centro" })).toBeInTheDocument();
    expect(screen.getByText(/2 colaboradores · 1 gerente · Região Curitiba/)).toBeInTheDocument();
  });

  it("inclui colaboradores pelo MemberPickerModal (seleção múltipla)", async () => {
    const { api, user } = await setup([
      {
        method: "POST",
        url: "/api/companies/3/teams/3/members",
        response: jsonResponse({
          ...DETAIL,
          collaborators: [...DETAIL.collaborators, collaborator({ memberId: 30, name: "Caio Reis", otherTeams: ["Vendas"] })],
        }),
      },
    ]);
    await screen.findByRole("heading", { level: 1, name: "Loja Centro" });

    await user.click(screen.getByRole("button", { name: "Incluir colaboradores" }));
    const dialog = await screen.findByRole("dialog", { name: "Incluir colaboradores" });
    await waitFor(() => expect(within(dialog).getByLabelText("Buscar por nome")).toHaveFocus());
    const caio = await within(dialog).findByRole("checkbox", { name: /^Caio Reis/ });
    expect(within(dialog).getByText("Atendente · também em Vendas")).toBeInTheDocument();
    expect(within(dialog).getByText("Entregador · sem equipe")).toBeInTheDocument();

    // Sem seleção o botão fica desabilitado com o motivo
    const confirm = within(dialog).getByRole("button", { name: "Incluir" });
    expect(confirm).toBeDisabled();
    expect(confirm).toHaveAccessibleDescription("Selecione ao menos uma pessoa.");
    expect(await axeInAct(dialog)).toHaveNoViolations();

    await user.click(caio);
    expect(caio).toBeChecked();
    expect(within(dialog).getByRole("button", { name: "Tirar Caio Reis da seleção" })).toBeInTheDocument();
    await user.click(within(dialog).getByRole("button", { name: "Incluir 1 pessoa" }));

    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(api.requestsTo("/api/companies/3/teams/3/members", "POST")[0]?.body).toEqual({ memberIds: [30] });
    expect(await screen.findByText("1 pessoa incluída na Loja Centro")).toBeInTheDocument();
    expect(within(screen.getByRole("list", { name: "Colaboradores" })).getByText("Caio Reis")).toBeInTheDocument();
  });

  it("designa gerente entre os membros ativos, sem os gerentes atuais (picker de escolha única)", async () => {
    const { api, user } = await setup([
      {
        method: "GET",
        url: "/api/companies/3/members",
        response: jsonResponse([
          memberInfo({ memberId: 21, userId: 21, name: "Bia Souza", isOwner: false, position: { positionId: 4, name: "Atendente" }, teams: [{ teamId: 3, name: "Loja Centro" }] }),
          memberInfo({ memberId: 15, userId: 15, name: "Carla Mendes", isOwner: false }),
        ]),
      },
      {
        method: "POST",
        url: "/api/companies/3/teams/3/managers",
        response: jsonResponse({ ...DETAIL, managers: [...DETAIL.managers, manager({ memberId: 21, name: "Bia Souza" })] }),
      },
    ]);
    await screen.findByRole("heading", { level: 1, name: "Loja Centro" });

    await user.click(screen.getByRole("button", { name: "Designar gerente" }));
    const dialog = await screen.findByRole("dialog", { name: "Designar gerente" });
    const bia = await within(dialog).findByRole("radio", { name: /^Bia Souza/ });
    // Carla já é gerente: fica fora da lista
    expect(within(dialog).queryByRole("radio", { name: /^Carla Mendes/ })).not.toBeInTheDocument();
    expect(api.requestsTo("/api/companies/3/members", "GET")[0]?.path).toContain("status=active");

    await user.click(bia);
    await user.click(within(dialog).getByRole("button", { name: "Designar gerente" }));

    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(api.requestsTo("/api/companies/3/teams/3/managers", "POST")[0]?.body).toEqual({ memberId: 21 });
    expect(await screen.findByText("Bia Souza agora é gerente da Loja Centro")).toBeInTheDocument();
    expect(within(screen.getByRole("list", { name: "Gerentes" })).getByText("Bia Souza")).toBeInTheDocument();
  });

  it("gerente da equipe: inclui colaboradores, mas não designa nem remove gerentes", async () => {
    await setup([], MANAGER_ACCESS);

    expect(await screen.findByRole("heading", { level: 1, name: "Loja Centro" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Incluir colaboradores" })).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Designar gerente" })).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /^Remover a gerência/ })).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Ações" })).not.toBeInTheDocument();
    expect(screen.getByText("Só o responsável designa ou remove gerentes.")).toBeInTheDocument();
    // O próprio gerente aparece como "(você)"
    expect(within(screen.getByRole("list", { name: "Gerentes" })).getByText("Carla Mendes (você)")).toBeInTheDocument();
  });

  it("gerente (computador): troca de cargo desabilitada com o motivo para si e para outro gerente; permitida para colaborador", async () => {
    setMatchMedia((query) => query === DESKTOP_QUERY);
    const detail: TeamDetail = {
      ...DETAIL,
      managers: [manager({ memberId: 15, name: "Carla Mendes" }), manager({ memberId: 16, name: "Roberto Alves" })],
      collaborators: [
        ...DETAIL.collaborators,
        collaborator({ memberId: 16, name: "Roberto Alves", isManager: true, otherTeams: [] }),
        collaborator({ memberId: 12, name: "Ana Silva", otherTeams: [] }),
      ],
    };
    const { api, user, view } = await setup(
      [
        { method: "GET", url: "/api/companies/3/teams/3", response: jsonResponse(detail) },
        {
          method: "PUT",
          url: "/api/companies/3/members/21/position",
          response: jsonResponse(memberInfo({ memberId: 21, isOwner: false, position: { positionId: 6, name: "Padeiro" } })),
        },
        { method: "GET", url: "/api/companies/3/members/21", response: jsonResponse(memberInfo({ memberId: 21, isOwner: false })) },
      ],
      MANAGER_ACCESS,
    );
    await screen.findByRole("heading", { level: 1, name: "Loja Centro" });

    const other = screen.getByRole("button", { name: "Trocar cargo de Roberto Alves" });
    expect(other).toBeDisabled();
    expect(other).toHaveAccessibleDescription("Você não pode trocar o cargo de outro gerente desta equipe.");
    expect(screen.getByRole("button", { name: "Trocar cargo de Carla Mendes" })).toHaveAccessibleDescription(
      "Você não pode trocar o seu próprio cargo.",
    );
    expect(screen.getByRole("button", { name: "Trocar cargo de Ana Silva" })).toHaveAccessibleDescription(
      "Você não pode trocar o cargo do responsável pela empresa.",
    );
    // Remover da equipe continua disponível para o outro gerente
    expect(screen.getByRole("button", { name: "Remover Roberto Alves da equipe" })).toBeEnabled();
    expect(await axeInAct(view.container)).toHaveNoViolations();

    await user.click(screen.getByRole("button", { name: "Trocar cargo de Bia Souza" }));
    const dialog = await screen.findByRole("dialog", { name: "Trocar o cargo de Bia Souza" });
    await within(dialog).findByRole("option", { name: "Padeiro" });
    await user.selectOptions(within(dialog).getByLabelText("Novo cargo"), "6");
    await user.click(within(dialog).getByRole("button", { name: "Trocar cargo" }));

    expect(await screen.findByText("Cargo de Bia atualizado")).toBeInTheDocument();
    expect(api.requestsTo("/api/companies/3/members/21/position", "PUT")[0]?.body).toEqual(
      expect.objectContaining({ positionId: 6 }),
    );
  });

  it("gerente (celular): ações do colaborador numa folha, com a troca de cargo bloqueada e o motivo", async () => {
    const { user } = await setup([], MANAGER_ACCESS);
    await screen.findByRole("heading", { level: 1, name: "Loja Centro" });

    // Sem botões soltos na linha: um "⋯" por colaborador
    expect(screen.queryByRole("button", { name: "Remover Bia Souza da equipe" })).not.toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Ações de Carla Mendes" }));
    const sheet = await screen.findByRole("dialog", { name: "Ações de Carla Mendes" });
    const change = within(sheet).getByRole("button", { name: "Trocar cargo" });
    expect(change).toBeDisabled();
    expect(change).toHaveAccessibleDescription("Você não pode trocar o seu próprio cargo.");
    expect(within(sheet).getByRole("link", { name: "Ver pontos" })).toHaveAttribute("href", paths.collaboratorPunches(3, 15));
    expect(within(sheet).getByRole("button", { name: "Remover da equipe" })).toBeEnabled();
  });

  it("gerente (computador): linha de gerente sem botão com recuo à direita e convites como linhas da lista, sem violações (A-5, A-6)", async () => {
    setMatchMedia((query) => query === DESKTOP_QUERY);
    const { view } = await setup([], MANAGER_ACCESS);
    await screen.findByRole("heading", { level: 1, name: "Loja Centro" });

    // A-5: sem o botão "Remover", a legenda não encosta na borda (pr-4)
    const managerRow = within(screen.getByRole("list", { name: "Gerentes" })).getAllByRole("listitem")[0] as HTMLElement;
    expect(managerRow).toHaveClass("pr-4");
    expect(managerRow).not.toHaveClass("pr-2");

    // A-6: convite é uma linha da lista (divisória), não um cartão dentro do cartão
    const invites = await screen.findByRole("list", { name: "Convites da equipe" });
    expect(invites).toHaveClass("divide-y");
    const row = within(invites).getAllByRole("listitem")[0] as HTMLElement;
    expect(row).not.toHaveClass("rounded-card");
    expect(row).not.toHaveClass("shadow-sm");
    expect(row).not.toHaveClass("border");
    // "Copiar link" e "Revogar" na mesma fila de ações
    const copy = within(row).getByRole("button", { name: "Copiar link do convite de Atendente" });
    const revoke = within(row).getByRole("button", { name: "Revogar convite de Atendente" });
    expect(copy.parentElement).toBe(revoke.parentElement);
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("responsável: linha de gerente com o botão \"Remover\" mantém o recuo menor (A-5)", async () => {
    setMatchMedia((query) => query === DESKTOP_QUERY);
    await setup();
    await screen.findByRole("heading", { level: 1, name: "Loja Centro" });

    const managerRow = within(screen.getByRole("list", { name: "Gerentes" })).getAllByRole("listitem")[0] as HTMLElement;
    expect(managerRow).toHaveClass("pr-2");
    expect(within(managerRow).getByRole("button", { name: "Remover a gerência de Carla Mendes" })).toBeInTheDocument();
  });

  it("gerente lista os convites ativos da equipe e gera convite com a equipe fixa", async () => {
    const created: InvitationInfo = { ...INVITATION, invitationId: 9, position: { positionId: 6, name: "Padeiro" } };
    const { api, user } = await setup(
      [{ method: "POST", url: "/api/companies/3/invitations", response: jsonResponse(created, { status: 201 }) }],
      MANAGER_ACCESS,
    );
    await screen.findByRole("heading", { level: 1, name: "Loja Centro" });

    const invites = await screen.findByRole("list", { name: "Convites da equipe" });
    expect(within(invites).getByRole("heading", { level: 3, name: "Atendente" })).toBeInTheDocument();
    expect(within(invites).getByRole("button", { name: "Revogar convite de Atendente" })).toBeInTheDocument();
    const listRequest = api.requestsTo("/api/companies/3/invitations", "GET")[0];
    expect(listRequest?.path).toContain("teamId=3");
    expect(listRequest?.path).toContain("status=active");

    await user.click(screen.getByRole("button", { name: "Gerar convite" }));
    const dialog = await screen.findByRole("dialog", { name: "Novo convite" });
    expect(within(dialog).getByLabelText("Equipe")).toHaveValue("Loja Centro");
    await within(dialog).findByRole("option", { name: "Padeiro" });
    await user.selectOptions(within(dialog).getByLabelText("Cargo"), "6");
    await user.click(within(dialog).getByRole("button", { name: "Gerar link" }));

    const done = await screen.findByRole("dialog", { name: "Convite criado" });
    expect(within(done).getByText(/na equipe Loja Centro/)).toBeInTheDocument();
    expect(api.requestsTo("/api/companies/3/invitations", "POST")[0]?.body).toEqual({
      positionId: 6,
      teamId: 3,
      expiresInDays: 7,
      maxUses: 1,
    });
  });
});
