import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { NewInvitationModal } from "../NewInvitationModal";
import { errorResponse, jsonResponse, mockFetch } from "../../test/fetchMock";
import type { MockRoute } from "../../test/fetchMock";
import {
  axeInAct,
  companyInfo,
  companySummary,
  memberInfo,
  renderRouteReady,
  seedSession,
} from "../../test/renderWithProviders";
import type { InvitationInfo } from "../../types/invitation";
import type { PositionInfo } from "../../types/position";

const INVITE_URL = "/api/companies/3/invitations";

const positions: PositionInfo[] = [
  { positionId: 4, name: "Atendente", activeMembers: 6, recordsPunches: true, currentSchedule: null },
];

const created = (overrides: Partial<InvitationInfo> = {}): InvitationInfo => ({
  invitationId: 9,
  position: { positionId: 4, name: "Atendente" },
  token: "q3Xy_8-abcdefghijklmnopqrstuvwxyz0123456789",
  url: "https://pontua.site/convite/q3Xy_8-abcdefghijklmnopqrstuvwxyz0123456789",
  status: "active",
  expiresAt: "2026-12-11T15:00:00Z",
  acceptedCount: 0,
  maxUses: 1,
  createdBy: "Ana Silva",
  createdAt: "2026-12-04T15:00:00Z",
  inviteeEmail: null,
  emailSentAt: null,
  ...overrides,
});

const setup = async (routes: MockRoute[] = []) => {
  seedSession();
  const api = mockFetch([
    ...routes,
    { method: "GET", url: "/api/companies", response: jsonResponse([companySummary()]) },
    { method: "GET", url: "/api/companies/3", response: jsonResponse(companyInfo()) },
    { method: "GET", url: "/api/companies/3/members/me", response: jsonResponse(memberInfo()) },
    { method: "GET", url: "/api/companies/3/positions", response: jsonResponse(positions) },
  ]);
  const user = userEvent.setup();
  const view = await renderRouteReady(<NewInvitationModal open onOpenChange={() => undefined} />);
  const dialog = await screen.findByRole("dialog", { name: "Novo convite" });
  await within(dialog).findByRole("option", { name: "Atendente" });
  await user.selectOptions(within(dialog).getByLabelText("Cargo"), "4");
  return { api, user, view, dialog };
};

describe("NewInvitationModal › email do convidado (feature 007)", () => {
  it("campo opcional com ajuda; o botão muda de texto com email válido; sem violações", async () => {
    const { user, view, dialog } = await setup();

    const field = within(dialog).getByLabelText(/^Email do convidado/);
    expect(field).toHaveAttribute("type", "email");
    expect(field).toHaveAttribute("autocomplete", "off");
    expect(field).toHaveAccessibleDescription(
      "Com email, o Pontua envia o convite para a pessoa. Sem email, você compartilha o link.",
    );
    expect(within(dialog).getByText("(opcional)")).toBeInTheDocument();
    expect(within(dialog).getByRole("button", { name: "Gerar link" })).toBeInTheDocument();
    expect(await axeInAct(view.container)).toHaveNoViolations();

    await user.type(field, "bia@");
    // Email ainda inválido: o botão continua "Gerar link"
    expect(within(dialog).getByRole("button", { name: "Gerar link" })).toBeInTheDocument();
    await user.type(field, "ex.com");
    expect(within(dialog).getByRole("button", { name: "Gerar e enviar convite" })).toBeInTheDocument();
    await user.clear(field);
    expect(within(dialog).getByRole("button", { name: "Gerar link" })).toBeInTheDocument();
  });

  it("email inválido mostra o erro no campo e não chama a API", async () => {
    const { api, user, dialog } = await setup();

    const field = within(dialog).getByLabelText(/^Email do convidado/);
    await user.type(field, "bia@ex");
    await user.click(within(dialog).getByRole("button", { name: "Gerar link" }));

    expect(field).toHaveAttribute("aria-invalid", "true");
    expect(field).toHaveAccessibleDescription(expect.stringContaining("Informe um email válido."));
    expect(field).toHaveFocus();
    expect(api.requestsTo(INVITE_URL, "POST")).toHaveLength(0);
  });

  it("com email envia `inviteeEmail` e o convite criado confirma o envio, sem violações", async () => {
    const { api, user, view, dialog } = await setup([
      {
        method: "POST",
        url: INVITE_URL,
        response: jsonResponse(created({ inviteeEmail: "bia@ex.com", emailSentAt: null }), { status: 201 }),
      },
    ]);

    await user.type(within(dialog).getByLabelText(/^Email do convidado/), "  bia@ex.com ");
    await user.click(within(dialog).getByRole("button", { name: "Gerar e enviar convite" }));

    const done = await screen.findByRole("dialog", { name: "Convite criado" });
    expect(api.requestsTo(INVITE_URL, "POST")[0]?.body).toEqual({
      positionId: 4,
      expiresInDays: 7,
      maxUses: 1,
      inviteeEmail: "bia@ex.com",
    });
    expect(within(done).getByText(/Convite enviado por email para/)).toHaveTextContent(
      "Convite enviado por email para bia@ex.com.",
    );
    // Link, copiar e compartilhar continuam iguais
    expect(within(done).getByLabelText("Link do convite")).toHaveValue(created().url);
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("sem email gera só o link (sem `inviteeEmail` e sem aviso de envio)", async () => {
    const { api, user } = await setup([
      { method: "POST", url: INVITE_URL, response: jsonResponse(created(), { status: 201 }) },
    ]);

    await user.click(screen.getByRole("button", { name: "Gerar link" }));

    const done = await screen.findByRole("dialog", { name: "Convite criado" });
    expect(api.requestsTo(INVITE_URL, "POST")[0]?.body).toEqual({ positionId: 4, expiresInDays: 7, maxUses: 1 });
    expect(within(done).queryByText(/Convite enviado por email/)).not.toBeInTheDocument();
  });

  it("erro de validação da API no email aparece no campo", async () => {
    const { user, dialog } = await setup([
      {
        method: "POST",
        url: INVITE_URL,
        response: errorResponse(400, "Dados inválidos.", [{ campo: "InviteeEmail", mensagem: "Email inválido." }]),
      },
    ]);

    const field = within(dialog).getByLabelText(/^Email do convidado/);
    await user.type(field, "bia@ex.com");
    await user.click(within(dialog).getByRole("button", { name: "Gerar e enviar convite" }));

    expect(await within(dialog).findByText("Email inválido.")).toBeInTheDocument();
    expect(field).toHaveFocus();
  });
});
