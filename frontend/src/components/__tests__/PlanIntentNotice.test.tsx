import { act, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { PlanIntentNoticeSlot } from "../PlanIntentNoticeSlot";
import { PageHeader } from "../PageHeader";
import { ROUTE_PATTERNS, paths } from "../../routes/paths";
import { jsonResponse, mockFetch } from "../../test/fetchMock";
import type { MockRoute } from "../../test/fetchMock";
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
import type { RenderRouteOptions } from "../../test/renderWithProviders";
import type { CompanyPlanSummary } from "../../types/plan";
import { PLAN_INTENT_STORAGE_KEY, contractPathFor, readPlanIntent } from "../../utils/planIntent";
import type { PlanIntent } from "../../utils/planIntent";

const FREE_PLAN = planSummary({
  code: "free",
  name: "Grátis",
  billingPeriod: null,
  limits: { maxTeams: 1, maxMembers: 5 },
  pendingPayment: null,
});

const DEFERRED: PlanIntent = {
  plan: "business",
  period: "yearly",
  createdAt: "2026-12-01T12:00:00Z",
  companyId: 3,
  deferredAt: "2026-12-01T12:10:00Z",
};

/** Nenhuma variante do aviso na tela. */
const expectNoNotice = () =>
  expect(screen.queryByText(/^(Pagamento do plano|O pagamento do plano|Continue a contratação)/)).not.toBeInTheDocument();

const seedIntent =(intent: PlanIntent) => localStorage.setItem(PLAN_INTENT_STORAGE_KEY, JSON.stringify(intent));

const Screen = () => (
  <>
    <PlanIntentNoticeSlot />
    <PageHeader title="Início" hideTitle />
  </>
);

interface SetupOptions {
  plan?: CompanyPlanSummary;
  /** Resposta da segunda leitura da empresa (recarga ao montar); padrão: igual à primeira */
  reloadedPlan?: CompanyPlanSummary;
  isOwner?: boolean;
  initialEntry?: RenderRouteOptions["initialEntry"];
}

const setup = async ({ plan = FREE_PLAN, reloadedPlan, isOwner = true, initialEntry }: SetupOptions = {}) => {
  seedSession();
  const company = (value: CompanyPlanSummary) => companyInfo({ myAccess: myAccessInfo({ isOwner }), plan: value });
  const routes: MockRoute[] = [
    { method: "GET", url: "/api/companies", response: jsonResponse([companySummary({ isOwner })]) },
    { method: "GET", url: "/api/companies/3", response: jsonResponse(company(plan)), once: reloadedPlan !== undefined },
    { method: "GET", url: "/api/companies/3/members/me", response: jsonResponse(memberInfo({ isOwner })) },
  ];
  if (reloadedPlan) routes.push({ method: "GET", url: "/api/companies/3", response: jsonResponse(company(reloadedPlan)) });
  const api = mockFetch(routes);
  const view = await renderRouteReady(<Screen />, { path: ROUTE_PATTERNS.app, initialEntry: initialEntry ?? paths.app() });
  return { api, view };
};

describe("PlanIntentNotice (US2, components.md §16.6)", () => {
  beforeEach(() => {
    localStorage.clear();
    sessionStorage.clear();
  });

  it("responsável com pagamento pendente: variante pendente com link para /company/plan/pay", async () => {
    const { view, api } = await setup({
      plan: { ...FREE_PLAN, pendingPayment: { plan: "business", billingPeriod: "yearly", status: "pending" } },
    });

    const notice = await screen.findByRole("status", { name: "Pagamento do plano Empresa anual pendente." });
    expect(notice).toHaveTextContent(
      "Até a confirmação, a empresa usa o plano Grátis. Veja as instruções, troque o meio de pagamento ou desista da contratação.",
    );
    expect(within(notice).getByRole("link", { name: "Ver o pagamento pendente do plano Empresa anual" })).toHaveAttribute(
      "href",
      paths.planPay(),
    );
    expect(within(notice).queryByRole("button", { name: /Dispensar/ })).not.toBeInTheDocument();
    // Recarrega o resumo da empresa ao montar (reflete a confirmação)
    expect(api.requestsTo("/api/companies/3", "GET")).toHaveLength(2);
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("pagamento vencido: variante vencido", async () => {
    await setup({
      plan: { ...FREE_PLAN, pendingPayment: { plan: "team", billingPeriod: "monthly", status: "overdue" } },
    });

    const notice = await screen.findByRole("status", { name: "O pagamento do plano Equipe mensal venceu." });
    expect(notice).toHaveTextContent("A empresa continua no plano Grátis. Gere uma nova cobrança ou escolha outro meio de pagamento.");
    expect(within(notice).getByRole("link", { name: "Ver o pagamento vencido do plano Equipe mensal" })).toHaveAttribute(
      "href",
      paths.planPay(),
    );
  });

  it("intenção adiada da empresa atual: \"Continuar contratação\" e \"Dispensar\" que limpa e anuncia", async () => {
    seedIntent(DEFERRED);
    const user = userEvent.setup();
    const { view } = await setup();

    const notice = await screen.findByRole("status", { name: "Continue a contratação do plano Empresa anual." });
    expect(notice).toHaveTextContent("Por enquanto, a empresa está no plano Grátis.");
    const link = within(notice).getByRole("link", { name: "Continuar a contratação do plano Empresa anual" });
    expect(link).toHaveAttribute("href", contractPathFor({ plan: "business", period: "yearly" }, false));
    expect(link).toHaveTextContent("Continuar contratação");
    expect(await axeInAct(view.container)).toHaveNoViolations();

    await user.click(within(notice).getByRole("button", { name: "Dispensar o aviso de contratação do plano Empresa anual" }));

    expect(readPlanIntent()).toBeNull();
    expect(
      await screen.findByText("Aviso dispensado. Você pode contratar quando quiser em Empresa › Plano."),
    ).toBeInTheDocument();
    expect(screen.queryByText("Continue a contratação do plano Empresa anual.")).not.toBeInTheDocument();
    expect(screen.getByRole("heading", { level: 1, name: "Início" })).toHaveFocus();
  });

  it("intenção adiada de outra empresa ou não adiada: não renderiza", async () => {
    seedIntent({ ...DEFERRED, companyId: 99 });
    const { view } = await setup();
    expectNoNotice();
    view.unmount();

    seedIntent({ plan: "business", period: "yearly", createdAt: new Date().toISOString(), companyId: 3 });
    await setup();
    expectNoNotice();
  });

  it("empresa bloqueada: não renderiza (o CompanyBlockedBanner tem prioridade)", async () => {
    seedIntent(DEFERRED);
    await setup({
      plan: {
        ...FREE_PLAN,
        blocked: true,
        pendingPayment: { plan: "business", billingPeriod: "yearly", status: "overdue" },
      },
    });

    expectNoNotice();
    expect(readPlanIntent()).not.toBeNull();
  });

  it("membro (não responsável): não renderiza nem recarrega", async () => {
    seedIntent(DEFERRED);
    const { api } = await setup({
      isOwner: false,
      plan: { ...FREE_PLAN, pendingPayment: { plan: "business", billingPeriod: "yearly", status: "pending" } },
    });

    expectNoNotice();
    expect(api.requestsTo("/api/companies/3", "GET")).toHaveLength(1);
  });

  it("plano atual já é o escolhido ou acima: não renderiza e limpa a intenção", async () => {
    seedIntent(DEFERRED);
    await setup({
      plan: planSummary({ code: "unlimited", name: "Ilimitado", billingPeriod: "monthly", pendingPayment: null }),
    });

    await waitFor(() => expect(readPlanIntent()).toBeNull());
    expectNoNotice();
  });

  it("mesmo plano em outra periodicidade já atende a escolha (regra da PlanPage): não renderiza e limpa", async () => {
    seedIntent(DEFERRED);
    await setup({
      plan: planSummary({ code: "business", name: "Empresa", billingPeriod: "monthly", pendingPayment: null }),
    });

    await waitFor(() => expect(readPlanIntent()).toBeNull());
    expectNoNotice();
  });

  it("plano menor que o escolhido: mostra \"Continue a contratação\"", async () => {
    seedIntent(DEFERRED);
    await setup({
      plan: planSummary({ code: "team", name: "Equipe", billingPeriod: "yearly", pendingPayment: null }),
    });

    expect(await screen.findByRole("status", { name: "Continue a contratação do plano Empresa anual." })).toBeInTheDocument();
    expect(readPlanIntent()).not.toBeNull();
  });

  it("offline: ação principal indisponível com \"Disponível com conexão\"; \"Dispensar\" continua", async () => {
    seedIntent(DEFERRED);
    const { view } = await setup();
    await screen.findByRole("status", { name: "Continue a contratação do plano Empresa anual." });

    act(() => {
      window.dispatchEvent(new Event("offline"));
    });

    const action = await screen.findByRole("button", { name: "Continuar a contratação do plano Empresa anual" });
    expect(action).toHaveAttribute("aria-disabled", "true");
    expect(action).toHaveAccessibleDescription("Disponível com conexão");
    expect(screen.queryByRole("link", { name: /Continuar/ })).not.toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Dispensar o aviso de contratação do plano Empresa anual" })).toBeEnabled();
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("volta do modal de boas-vindas: recarrega a empresa e move o foco para o título do aviso", async () => {
    // Cobrança gerada no modal: a intenção saiu, e a primeira leitura (anterior) ainda não tem a pendência
    const { api } = await setup({
      plan: FREE_PLAN,
      reloadedPlan: { ...FREE_PLAN, pendingPayment: { plan: "team", billingPeriod: "monthly", status: "pending" } },
      initialEntry: { pathname: paths.app(), state: { focusPlanNotice: true } },
    });

    const title = await screen.findByText("Pagamento do plano Equipe mensal pendente.");
    await waitFor(() => expect(title).toHaveFocus());
    expect(api.requestsTo("/api/companies/3", "GET")).toHaveLength(2);
  });
});
