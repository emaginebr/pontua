import { render, screen, within } from "@testing-library/react";
import { axe } from "vitest-axe";
import { CompanyBlockedBanner } from "../CompanyBlockedBanner";
import { PunchButton } from "../PunchButton";
import { QueueIndicator } from "../QueueIndicator";
import TeamsPage from "../../pages/TeamsPage";
import { paths } from "../../routes/paths";
import { jsonResponse, mockFetch } from "../../test/fetchMock";
import { paymentInfo, paymentsCapability } from "../../test/fixtures";
import {
  axeInAct,
  companyInfo,
  companySummary,
  memberInfo,
  myAccessInfo,
  planSummary,
  renderRouteReady,
  seedSession,
} from "../../test/renderWithProviders";
import type { PlanOverview } from "../../types/plan";

const BLOCKED_PLAN = planSummary({
  code: "team",
  name: "Equipe",
  billingPeriod: "monthly",
  limits: { maxTeams: 5, maxMembers: 30 },
  blocked: true,
});

const OVERDUE = paymentInfo({ kind: "renewal", plan: "team", amountCents: 3990, dueDate: "2026-12-03", status: "overdue" });

const blockedOverview: PlanOverview = {
  paymentMode: "sandbox",
  payments: paymentsCapability(),
  plans: [],
  subscription: {
    plan: "team",
    billingPeriod: "monthly",
    currentPeriodStart: "2026-11-03",
    currentPeriodEnd: "2026-12-03",
    paymentMethod: "pix",
    card: null,
    renewalPaymentRequired: false,
    blocked: { since: "2026-12-04", paymentId: 41 },
    scheduledChange: null,
  },
  usage: { members: 4, reservedSeats: 0, teams: 1 },
  limits: { maxTeams: 5, maxMembers: 30 },
  overLimit: false,
  canManage: true,
  pendingPayment: OVERDUE,
  savedCard: null,
  billingProfileComplete: true,
};

const setup = async (isOwner: boolean, path = paths.company()) => {
  seedSession();
  const api = mockFetch([
    { method: "GET", url: "/api/companies", response: jsonResponse([companySummary({ isOwner })]) },
    {
      method: "GET",
      url: "/api/companies/3",
      response: jsonResponse(companyInfo({ myAccess: myAccessInfo({ isOwner }), plan: BLOCKED_PLAN })),
    },
    { method: "GET", url: "/api/companies/3/members/me", response: jsonResponse(memberInfo({ isOwner })) },
    { method: "GET", url: "/api/companies/3/plan", response: jsonResponse(blockedOverview) },
    { method: "GET", url: "/api/companies/3/teams", response: jsonResponse([]) },
  ]);
  const view = await renderRouteReady(<CompanyBlockedBanner />, { path, initialEntry: path });
  return { api, view };
};

describe("CompanyBlockedBanner (US3)", () => {
  beforeEach(() => sessionStorage.clear());

  it("responsável: valor e vencimento, \"Pagar agora\" e \"Mudar para o Grátis\"; alerta só na primeira vez", async () => {
    const { view } = await setup(true);

    const banner = await screen.findByRole("alert");
    expect(banner).toHaveTextContent("A empresa está bloqueada por falta de pagamento.");
    expect(
      await within(banner).findByText(
        "Renovação do plano Equipe de R$ 39,90 vencida em 03/12/2026. Ninguém registra ponto nem cadastra nada novo até o pagamento.",
      ),
    ).toBeInTheDocument();
    expect(within(banner).getByRole("link", { name: "Pagar agora" })).toHaveAttribute("href", "/company/plan/pay");
    expect(within(banner).getByRole("link", { name: "Mudar para o Grátis" })).toHaveAttribute("href", "/company/plan/change?plan=free");
    expect(await axeInAct(view.container)).toHaveNoViolations();

    // Mesma sessão: o aviso volta como `status` (não interrompe de novo)
    view.unmount();
    await setup(true);
    expect(await screen.findByRole("status", { name: "A empresa está bloqueada por falta de pagamento." })).toBeInTheDocument();
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
  });

  it("demais membros: \"Fale com o responsável\", sem ações", async () => {
    const { api } = await setup(false);

    const banner = await screen.findByRole("alert");
    expect(banner).toHaveTextContent("Fale com o responsável pela empresa.");
    expect(banner).toHaveTextContent("Enquanto isso, não é possível registrar ponto. O histórico continua disponível.");
    expect(within(banner).queryByRole("link")).not.toBeInTheDocument();
    expect(api.requestsTo("/api/companies/3/plan", "GET")).toHaveLength(0);
  });

  it.each([paths.plan(), paths.planPay()])(
    "não aparece em %s (a cobrança vencida sobe ao topo da página)",
    async (path) => {
      await setup(true, path);

      expect(screen.queryByText("A empresa está bloqueada por falta de pagamento.")).not.toBeInTheDocument();
    },
  );
});

describe("Bloqueio nas telas (US3)", () => {
  it("botão de ponto bloqueado: aria-disabled, rótulo e motivo visível, não chama a ação", async () => {
    const onPress = vi.fn();
    const { container } = render(
      <>
        <PunchButton periodLine="Entrada" onPress={onPress} lockedReasonId="motivo" />
        <p id="motivo">Não é possível registrar ponto: a empresa está bloqueada por falta de pagamento.</p>
      </>,
    );

    const button = screen.getByRole("button", { name: /Ponto bloqueado/ });
    expect(button).toHaveAttribute("aria-disabled", "true");
    expect(button).toHaveAccessibleDescription("Não é possível registrar ponto: a empresa está bloqueada por falta de pagamento.");
    button.click();
    expect(onPress).not.toHaveBeenCalled();
    expect(await axe(container)).toHaveNoViolations();
  });

  it("fila offline: item recusado com company_blocked aparece como \"não foi enviada\" com o motivo", () => {
    render(
      <QueueIndicator
        waiting={0}
        rejected={[
          {
            clientId: "x",
            userId: 7,
            companyId: 3,
            punchedAt: "2026-11-25T13:02:00-03:00",
            createdAt: "2026-11-25T16:02:00Z",
            state: "rejected",
            rejectReason: "company_blocked",
            sendingAt: null,
          },
        ]}
        onDismiss={() => undefined}
        timeZone="America/Sao_Paulo"
      />,
    );

    const alert = screen.getByRole("alert");
    expect(alert).toHaveTextContent("Uma marcação feita sem conexão não foi enviada.");
    expect(alert).toHaveTextContent("às 13:02 — empresa bloqueada por falta de pagamento.");
  });

  it("\"Nova equipe\" fica visível, indisponível e com o motivo", async () => {
    seedSession();
    mockFetch([
      { method: "GET", url: "/api/companies", response: jsonResponse([companySummary()]) },
      { method: "GET", url: "/api/companies/3", response: jsonResponse(companyInfo({ plan: BLOCKED_PLAN })) },
      { method: "GET", url: "/api/companies/3/members/me", response: jsonResponse(memberInfo()) },
      { method: "GET", url: "/api/companies/3/teams", response: jsonResponse([]) },
    ]);
    await renderRouteReady(<TeamsPage />, { path: paths.teams() });

    const button = await screen.findByRole("button", { name: "Nova equipe" });
    expect(button).toHaveAttribute("aria-disabled", "true");
    expect(button).toHaveAccessibleDescription("Indisponível: a empresa está bloqueada por falta de pagamento.");
  });
});
