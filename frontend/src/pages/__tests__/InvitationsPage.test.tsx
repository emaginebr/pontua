import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { axe } from "vitest-axe";
import InvitationsPage from "../InvitationsPage";
import { codedErrorResponse, emptyResponse, jsonResponse, mockFetch } from "../../test/fetchMock";
import type { MockRoute } from "../../test/fetchMock";
import {
  axeInAct,
  companyInfo,
  companySummary,
  memberInfo,
  planSummary,
  renderRouteReady,
  seedSession,
} from "../../test/renderWithProviders";
import type { InvitationInfo } from "../../types/invitation";
import type { CompanyPlanSummary } from "../../types/plan";
import type { PositionInfo } from "../../types/position";
import type { TeamInfo } from "../../types/team";
import { ROUTE_PATTERNS, paths } from "../../routes/paths";

const URL_ATENDENTE = "https://pontua.site/convite/q3Xy_8-abcdefghijklmnopqrstuvwxyz0123456789";

const invitation = (overrides: Partial<InvitationInfo> = {}): InvitationInfo => ({
  invitationId: 5,
  position: { positionId: 4, name: "Atendente" },
  token: "q3Xy_8-abcdefghijklmnopqrstuvwxyz0123456789",
  url: URL_ATENDENTE,
  status: "active",
  expiresAt: "2026-12-02T15:00:00Z",
  acceptedCount: 2,
  maxUses: 3,
  createdBy: "Ana Silva",
  createdAt: "2026-11-25T15:00:00Z",
  ...overrides,
});

const positions: PositionInfo[] = [
  { positionId: 4, name: "Atendente", activeMembers: 6, recordsPunches: true, currentSchedule: null },
  { positionId: 6, name: "Padeiro", activeMembers: 3, recordsPunches: true, currentSchedule: null },
];

const setup = async (
  routes: MockRoute[] = [],
  list: InvitationInfo[] = [invitation()],
  teams: TeamInfo[] = [],
  plan: CompanyPlanSummary = planSummary(),
) => {
  seedSession();
  const api = mockFetch([
    ...routes,
    { method: "GET", url: "/api/companies/3/teams", response: jsonResponse(teams) },
    { method: "GET", url: "/api/companies", response: jsonResponse([companySummary()]) },
    { method: "GET", url: "/api/companies/3", response: jsonResponse(companyInfo({ plan })) },
    { method: "GET", url: "/api/companies/3/members/me", response: jsonResponse(memberInfo()) },
    { method: "GET", url: "/api/companies/3/invitations", response: jsonResponse(list) },
    { method: "GET", url: "/api/companies/3/positions", response: jsonResponse(positions) },
  ]);
  const user = userEvent.setup();
  const view = await renderRouteReady(<InvitationsPage />, { path: ROUTE_PATTERNS.invitations, initialEntry: paths.invitations() });
  return { api, user, view };
};

const setShare = (share: ((data: ShareData) => Promise<void>) | undefined) => {
  Object.defineProperty(navigator, "share", { value: share, configurable: true, writable: true });
};

describe("InvitationsPage", () => {
  afterEach(() => {
    setShare(undefined);
  });

  it("lista convites do mês com situação, validade e aceites, sem violações", async () => {
    const { api, view } = await setup([], [invitation(), invitation({ invitationId: 6, status: "revoked", acceptedCount: 0 })]);

    expect(await screen.findAllByRole("heading", { level: 2, name: "Atendente" })).toHaveLength(2);
    const [active, revoked] = screen
      .getAllByRole("heading", { level: 2, name: "Atendente" })
      .map((heading) => heading.closest("li") as HTMLElement);
    expect(within(active as HTMLElement).getByText("Ativo")).toBeInTheDocument();
    expect(within(active as HTMLElement).getByText(/Vale até 02\/12 · 2 de 3 usos/)).toBeInTheDocument();
    expect(within(revoked as HTMLElement).getByText("Revogado")).toBeInTheDocument();
    // Só o convite ativo tem ações
    expect(screen.getAllByRole("button", { name: /^Revogar convite de/ })).toHaveLength(1);
    expect(api.requestsTo("/api/companies/3/invitations", "GET")[0]?.path).toMatch(/month=\d{4}-\d{2}/);
    expect(await axe(view.container)).toHaveNoViolations();
  });

  it("filtra por situação repassando o status à API", async () => {
    const { api, user } = await setup();
    await screen.findAllByRole("heading", { level: 2, name: "Atendente" });

    await user.selectOptions(screen.getByLabelText("Situação"), "expired");

    await waitFor(() =>
      expect(api.requestsTo("/api/companies/3/invitations", "GET").some((request) => request.path.includes("status=expired"))).toBe(true),
    );
  });

  it("compartilha pelo menu nativo quando o aparelho oferece", async () => {
    const share = vi.fn<(data: ShareData) => Promise<void>>().mockResolvedValue(undefined);
    setShare(share);
    const { user } = await setup();

    await user.click(await screen.findByRole("button", { name: "Compartilhar convite de Atendente" }));

    expect(share).toHaveBeenCalledWith(expect.objectContaining({ url: URL_ATENDENTE }));
  });

  it("sem menu nativo, copia o link e avisa", async () => {
    const { user } = await setup();

    await screen.findAllByRole("heading", { level: 2, name: "Atendente" });
    expect(screen.queryByRole("button", { name: /^Compartilhar/ })).not.toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Copiar link do convite de Atendente" }));

    expect(await navigator.clipboard.readText()).toBe(URL_ATENDENTE);
    expect(await screen.findByText("Link copiado")).toBeInTheDocument();
  });

  it("revoga com confirmação", async () => {
    const { api, user } = await setup([
      { method: "POST", url: "/api/companies/3/invitations/5/revoke", response: emptyResponse() },
    ]);

    await user.click(await screen.findByRole("button", { name: "Revogar convite de Atendente" }));
    const dialog = await screen.findByRole("dialog", { name: "Revogar convite?" });
    // Ação destrutiva: foco inicial em Cancelar
    expect(within(dialog).getByRole("button", { name: "Cancelar" })).toHaveFocus();
    await user.click(within(dialog).getByRole("button", { name: "Revogar convite" }));

    await waitFor(() => expect(api.requestsTo("/api/companies/3/invitations/5/revoke", "POST")).toHaveLength(1));
    const item = screen.getByRole("heading", { level: 2, name: "Atendente" }).closest("li") as HTMLElement;
    expect(await within(item).findByText("Revogado")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Revogar convite de Atendente" })).not.toBeInTheDocument();
  });

  it("gera convite com cargo e validade e mostra o link para copiar", async () => {
    const created = invitation({ invitationId: 9, position: { positionId: 6, name: "Padeiro" }, acceptedCount: 0 });
    const { api, user } = await setup([
      { method: "POST", url: "/api/companies/3/invitations", response: jsonResponse(created, { status: 201 }) },
    ]);
    await screen.findAllByRole("heading", { level: 2, name: "Atendente" });

    await user.click(screen.getByRole("button", { name: "Gerar convite" }));
    const dialog = await screen.findByRole("dialog", { name: "Novo convite" });
    await within(dialog).findByRole("option", { name: "Padeiro" });
    await user.click(within(dialog).getByRole("button", { name: "Gerar link" }));
    expect(within(dialog).getByLabelText("Cargo")).toHaveAccessibleDescription("Escolha o cargo do convite.");

    await user.selectOptions(within(dialog).getByLabelText("Cargo"), "6");
    const days = within(dialog).getByLabelText("Validade (dias)");
    await user.clear(days);
    await user.type(days, "15");
    await user.click(within(dialog).getByRole("button", { name: "Gerar link" }));

    const done = await screen.findByRole("dialog", { name: "Convite criado" });
    expect(api.requestsTo("/api/companies/3/invitations", "POST")[0]?.body).toEqual({ positionId: 6, expiresInDays: 15, maxUses: 1 });
    expect(within(done).getByLabelText("Link do convite")).toHaveValue(URL_ATENDENTE);
    await user.click(within(done).getByRole("button", { name: "Copiar link" }));
    expect(await within(done).findByRole("button", { name: "Copiado" })).toBeInTheDocument();
  });

  it("convite esgotado mostra o selo 'Esgotado', os usos e nenhuma ação", async () => {
    await setup([], [invitation({ status: "used", acceptedCount: 3, maxUses: 3 })]);

    const item = (await screen.findByRole("heading", { level: 2, name: "Atendente" })).closest("li") as HTMLElement;
    expect(within(item).getByText("Esgotado")).toBeInTheDocument();
    // Usos antes da criação, como nos ativos (REVIEW T050, A-10)
    expect(within(item).getByText(/^3 de 3 usos · criado em \d{2}\/\d{2}$/)).toBeInTheDocument();
    expect(within(item).queryByRole("button")).not.toBeInTheDocument();
    expect(screen.getByRole("option", { name: "Esgotados" })).toBeInTheDocument();
  });

  it("mostra o uso do plano e envia as vagas escolhidas no stepper (máximo = vagas livres)", async () => {
    const plan = planSummary({
      code: "free",
      name: "Grátis",
      limits: { maxTeams: 0, maxMembers: 10 },
      usage: { members: 6, reservedSeats: 2, teams: 0 },
    });
    const created = invitation({ invitationId: 9, acceptedCount: 0, maxUses: 2 });
    const { api, user, view } = await setup(
      [{ method: "POST", url: "/api/companies/3/invitations", response: jsonResponse(created, { status: 201 }) }],
      [invitation()],
      [],
      plan,
    );
    await screen.findAllByRole("heading", { level: 2, name: "Atendente" });
    expect(screen.getByRole("group", { name: "Colaboradores: 6 de 10 usados, 2 vagas reservadas em convites" })).toBeInTheDocument();
    expect(await axeInAct(view.container)).toHaveNoViolations();

    await user.click(screen.getByRole("button", { name: "Gerar convite" }));
    const dialog = await screen.findByRole("dialog", { name: "Novo convite" });
    await within(dialog).findByRole("option", { name: "Padeiro" });
    await user.selectOptions(within(dialog).getByLabelText("Cargo"), "6");

    const field = within(dialog).getByLabelText("Quantas pessoas podem usar este convite");
    expect(field).toHaveValue("1");
    // Campo central com 72 px, sem esticar (A-3)
    expect(field.parentElement).toHaveClass("w-[72px]", "shrink-0");
    // Uso do plano logo abaixo do stepper, para todos os papéis (A-11)
    expect(
      within(dialog).getByRole("group", { name: "Colaboradores: 6 de 10 usados, 2 vagas reservadas em convites" }),
    ).toBeInTheDocument();
    expect(field).toHaveAccessibleDescription(
      "De 1 a 2. Cada pessoa ocupa uma vaga do plano até aceitar ou o convite vencer.",
    );
    expect(within(dialog).getByRole("button", { name: "Diminuir" })).toBeDisabled();
    await user.click(within(dialog).getByRole("button", { name: "Aumentar" }));
    expect(field).toHaveValue("2");
    expect(within(dialog).getByRole("button", { name: "Aumentar" })).toBeDisabled();

    // Acima do máximo: erro no campo, sem chamar a API
    await user.clear(field);
    await user.type(field, "5");
    await user.click(within(dialog).getByRole("button", { name: "Gerar link" }));
    expect(field).toHaveAccessibleDescription(expect.stringContaining("Escolha de 1 a 2 pessoas."));
    expect(api.requestsTo("/api/companies/3/invitations", "POST")).toHaveLength(0);

    await user.clear(field);
    await user.type(field, "2");
    await user.click(within(dialog).getByRole("button", { name: "Gerar link" }));
    expect(await screen.findByRole("dialog", { name: "Convite criado" })).toBeInTheDocument();
    expect(api.requestsTo("/api/companies/3/invitations", "POST")[0]?.body).toEqual({
      positionId: 6,
      expiresInDays: 7,
      maxUses: 2,
    });
  });

  it("sem vagas: 'Gerar convite' indisponível com o motivo e o link de upgrade", async () => {
    const plan = planSummary({
      code: "free",
      name: "Grátis",
      limits: { maxTeams: 0, maxMembers: 10 },
      usage: { members: 8, reservedSeats: 2, teams: 0 },
    });
    const { api, user } = await setup([], [invitation()], [], plan);
    await screen.findAllByRole("heading", { level: 2, name: "Atendente" });

    expect(screen.getByRole("group", { name: /limite atingido$/ })).toBeInTheDocument();
    const button = screen.getByRole("button", { name: "Gerar convite" });
    expect(button).toHaveAttribute("aria-disabled", "true");
    expect(button).toHaveAccessibleDescription(
      "Sem vagas: 8 colaboradores e 2 vagas em convites ocupam o limite de 10.",
    );
    const upgrade = screen.getByRole("link", { name: "Fazer upgrade" });
    expect(upgrade).toHaveAttribute("href", paths.plan());
    // Motivo e upgrade na mesma coluna do botão bloqueado, no cabeçalho (A-4)
    const header = button.closest("header") as HTMLElement;
    expect(within(header).getByText(/^Sem vagas:/)).toBeInTheDocument();
    expect(header).toContainElement(upgrade);
    expect(upgrade).toHaveClass("lg:self-end");

    await user.click(button);
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    expect(api.requestsTo("/api/companies/3/invitations", "POST")).toHaveLength(0);
  });

  it("recusa por limite no envio (422 plan_limit_members) aparece em linha no modal", async () => {
    const { user } = await setup([
      {
        method: "POST",
        url: "/api/companies/3/invitations",
        response: codedErrorResponse(422, "Seu plano permite até 10 colaboradores.", "plan_limit_members"),
      },
    ]);
    await screen.findAllByRole("heading", { level: 2, name: "Atendente" });

    await user.click(screen.getByRole("button", { name: "Gerar convite" }));
    const dialog = await screen.findByRole("dialog", { name: "Novo convite" });
    await within(dialog).findByRole("option", { name: "Padeiro" });
    await user.selectOptions(within(dialog).getByLabelText("Cargo"), "6");
    await user.click(within(dialog).getByRole("button", { name: "Gerar link" }));

    expect(await within(dialog).findByRole("alert")).toHaveTextContent("Seu plano permite até 10 colaboradores.");
    expect(within(dialog).getByRole("link", { name: "Fazer upgrade" })).toBeInTheDocument();
  });

  describe("convites com email (feature 007)", () => {
    const SEND_URL = "/api/companies/3/invitations/5/send-email";
    const withEmail = [
      invitation({ inviteeEmail: "bia@ex.com", emailSentAt: "2026-12-04T17:32:00Z" }),
      invitation({
        invitationId: 6,
        status: "revoked",
        position: { positionId: 6, name: "Padeiro" },
        inviteeEmail: "caio@ex.com",
        emailSentAt: "2026-12-01T12:00:00Z",
      }),
      invitation({ invitationId: 7, position: { positionId: 8, name: "Caixa" }, inviteeEmail: "duda@ex.com", emailSentAt: null }),
      invitation({ invitationId: 8, position: { positionId: 9, name: "Gerente" }, inviteeEmail: null }),
    ];
    const rowOf = (position: string) =>
      screen.getByRole("heading", { level: 2, name: position }).closest("li") as HTMLElement;

    it("mostra o envio do email e 'Reenviar email' só em convite ativo com email, sem violações", async () => {
      const { view } = await setup([], withEmail);
      await screen.findByRole("heading", { level: 2, name: "Atendente" });

      expect(within(rowOf("Atendente")).getByText("bia@ex.com · email enviado em 04/12 às 14:32")).toBeInTheDocument();
      expect(within(rowOf("Caixa")).getByText("duda@ex.com · envio em andamento")).toBeInTheDocument();
      expect(within(rowOf("Padeiro")).getByText(/^caio@ex\.com · email enviado em/)).toBeInTheDocument();
      expect(within(rowOf("Gerente")).queryByText(/@/)).not.toBeInTheDocument();

      expect(
        within(rowOf("Atendente")).getByRole("button", { name: "Reenviar o email do convite de Atendente para bia@ex.com" }),
      ).toBeInTheDocument();
      expect(within(rowOf("Caixa")).getByRole("button", { name: /^Reenviar o email/ })).toBeInTheDocument();
      // Revogado (inativo) e convite sem email: sem "Reenviar email"
      expect(within(rowOf("Padeiro")).queryByRole("button", { name: /Reenviar/ })).not.toBeInTheDocument();
      expect(within(rowOf("Gerente")).queryByRole("button", { name: /Reenviar/ })).not.toBeInTheDocument();
      expect(await axeInAct(view.container)).toHaveNoViolations();
    });

    it("202 avisa e atualiza a data do envio na linha", async () => {
      const { api, user } = await setup(
        [
          {
            method: "POST",
            url: SEND_URL,
            response: jsonResponse(
              invitation({ inviteeEmail: "bia@ex.com", emailSentAt: "2026-12-04T18:05:00Z" }),
              { status: 202 },
            ),
          },
        ],
        withEmail,
      );

      await user.click(
        await screen.findByRole("button", { name: "Reenviar o email do convite de Atendente para bia@ex.com" }),
      );

      expect(await screen.findByText("Email reenviado para bia@ex.com.")).toBeInTheDocument();
      expect(api.requestsTo(SEND_URL, "POST")).toHaveLength(1);
      expect(within(rowOf("Atendente")).getByText("bia@ex.com · email enviado em 04/12 às 15:05")).toBeInTheDocument();
    });

    it("429 avisa quantos segundos faltam para reenviar", async () => {
      const { user } = await setup(
        [
          {
            method: "POST",
            url: SEND_URL,
            response: jsonResponse(
              {
                sucesso: false,
                mensagem: "Aguarde para reenviar.",
                erros: [],
                codigo: "invitation_email_too_soon",
                retryAfterSeconds: 42,
              },
              { status: 429 },
            ),
          },
        ],
        withEmail,
      );

      await user.click(
        await screen.findByRole("button", { name: "Reenviar o email do convite de Atendente para bia@ex.com" }),
      );

      expect(await screen.findByText("Aguarde 42 s para reenviar este email.")).toBeInTheDocument();
      expect(within(rowOf("Atendente")).getByText("bia@ex.com · email enviado em 04/12 às 14:32")).toBeInTheDocument();
    });

    it("409 invitation_not_active avisa e recarrega a lista", async () => {
      const { api, user } = await setup(
        [
          {
            method: "POST",
            url: SEND_URL,
            response: codedErrorResponse(409, "Convite inativo.", "invitation_not_active"),
          },
        ],
        withEmail,
      );
      await screen.findByRole("heading", { level: 2, name: "Atendente" });
      const loads = api.requestsTo("/api/companies/3/invitations", "GET").length;

      await user.click(screen.getByRole("button", { name: "Reenviar o email do convite de Atendente para bia@ex.com" }));

      expect(await screen.findByText("Este convite não está mais ativo.")).toBeInTheDocument();
      await waitFor(() =>
        expect(api.requestsTo("/api/companies/3/invitations", "GET").length).toBeGreaterThan(loads),
      );
    });
  });

  it("responsável escolhe uma equipe opcional para o convite e a lista mostra a equipe", async () => {
    const team: TeamInfo = { teamId: 3, name: "Loja Centro", collaborators: 4, managers: [], createdAt: "2026-12-01T12:00:00Z" };
    const created = invitation({ invitationId: 9, team: { teamId: 3, name: "Loja Centro" }, acceptedCount: 0 });
    const { api, user } = await setup(
      [{ method: "POST", url: "/api/companies/3/invitations", response: jsonResponse(created, { status: 201 }) }],
      [invitation({ team: { teamId: 3, name: "Loja Centro" } })],
      [team],
    );
    expect(await screen.findByText("Equipe: Loja Centro")).toBeInTheDocument();

    await user.click(screen.getByRole("button", { name: "Gerar convite" }));
    const dialog = await screen.findByRole("dialog", { name: "Novo convite" });
    const teamSelect = within(dialog).getByLabelText(/^Equipe/);
    await within(dialog).findByRole("option", { name: "Atendente" });
    await user.selectOptions(teamSelect, "3");
    await user.selectOptions(within(dialog).getByLabelText("Cargo"), "4");
    expect(within(dialog).getByText(/já na equipe Loja Centro/)).toBeInTheDocument();
    await user.click(within(dialog).getByRole("button", { name: "Gerar link" }));

    expect(await screen.findByRole("dialog", { name: "Convite criado" })).toBeInTheDocument();
    expect(api.requestsTo("/api/companies/3/invitations", "POST")[0]?.body).toEqual({ positionId: 4, teamId: 3, expiresInDays: 7, maxUses: 1 });
  });
});
