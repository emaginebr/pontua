import { act, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import PlanPage from "../../pages/PlanPage";
import { codedErrorResponse, emptyResponse, errorResponse, jsonResponse, mockFetch } from "../../test/fetchMock";
import type { MockRoute } from "../../test/fetchMock";
import { paymentDetail, paymentInfo } from "../../test/fixtures";
import {
  axeInAct,
  companyInfo,
  companySummary,
  memberInfo,
  planSummary,
  renderRouteReady,
  seedSession,
} from "../../test/renderWithProviders";
import type { BillingProfileInfo } from "../../types/billing";
import type { CompanyPlanSummary, PlanCatalogItem, PlanOverview } from "../../types/plan";
import { attachCompany, readPlanIntent, savePlanIntent } from "../../utils/planIntent";

const PLANS: PlanCatalogItem[] = [
  { code: "free", name: "Grátis", order: 0, maxTeams: 0, maxMembers: 10, monthlyCents: 0, yearlyCents: 0, yearlyDiscountPercent: 0 },
  { code: "team", name: "Equipe", order: 1, maxTeams: 5, maxMembers: 30, monthlyCents: 3990, yearlyCents: 39900, yearlyDiscountPercent: 16.7 },
  { code: "business", name: "Empresa", order: 2, maxTeams: 15, maxMembers: 100, monthlyCents: 9990, yearlyCents: 95900, yearlyDiscountPercent: 20 },
  { code: "unlimited", name: "Ilimitado", order: 3, maxTeams: null, maxMembers: null, monthlyCents: 24990, yearlyCents: 224900, yearlyDiscountPercent: 25 },
];

const PROFILE: BillingProfileInfo = {
  name: "Padaria Sol Ltda",
  cpfCnpjMasked: "12.***.***/0001-**",
  personType: "company",
  email: "financeiro@padariasol.com.br",
  updatedAt: "2026-12-03",
};

const overview = (overrides: Partial<PlanOverview> = {}): PlanOverview => ({
  paymentMode: "sandbox",
  plans: PLANS,
  subscription: {
    plan: "team",
    billingPeriod: "monthly",
    currentPeriodStart: "2026-11-10",
    currentPeriodEnd: "2026-12-10",
    paymentMethod: "pix",
    renewalPaymentRequired: false,
    blocked: null,
    scheduledChange: null,
  },
  usage: { members: 12, reservedSeats: 0, teams: 3 },
  limits: { maxTeams: 5, maxMembers: 30 },
  overLimit: false,
  canManage: true,
  pendingPayment: null,
  billingProfileComplete: true,
  ...overrides,
});

const UPGRADED = overview({
  subscription: {
    plan: "business",
    billingPeriod: "monthly",
    currentPeriodStart: "2026-12-04",
    currentPeriodEnd: "2027-01-04",
    paymentMethod: "pix",
    renewalPaymentRequired: false,
    blocked: null,
    scheduledChange: null,
  },
  limits: { maxTeams: 15, maxMembers: 100 },
});

const PLAN_URL = "/api/companies/3/plan";
const CHANGE_URL = "/api/companies/3/plan/change";
const PROFILE_URL = "/api/companies/3/billing-profile";
const PAYMENT_URL = "/api/companies/3/payments/41";

const setup = async (
  data: PlanOverview,
  routes: MockRoute[] = [],
  profile: BillingProfileInfo | null = PROFILE,
  companyPlan: CompanyPlanSummary = planSummary({ code: "team", name: "Equipe" }),
) => {
  seedSession();
  const api = mockFetch([
    ...routes,
    { method: "GET", url: "/api/companies", response: jsonResponse([companySummary()]) },
    {
      method: "GET",
      url: "/api/companies/3",
      response: jsonResponse(companyInfo({ plan: companyPlan })),
    },
    { method: "GET", url: "/api/companies/3/members/me", response: jsonResponse(memberInfo()) },
    {
      method: "GET",
      url: PROFILE_URL,
      response: profile
        ? jsonResponse(profile)
        : errorResponse(404, "Os dados de cobrança ainda não foram informados."),
    },
    { method: "GET", url: PLAN_URL, response: jsonResponse(data) },
  ]);
  const user = userEvent.setup();
  const view = await renderRouteReady(<PlanPage />, { path: "/empresa/plano" });
  await screen.findByRole("heading", { level: 2, name: "Seu plano" });
  return { api, user, view };
};

/** Volta para a aba: a espera consulta a cobrança na hora (sem esperar os 5 s). */
const returnToTab = async () => {
  await act(async () => {
    document.dispatchEvent(new Event("visibilitychange"));
  });
};

describe("PlanChangeModal — pagamento pelo Asaas", () => {
  it("primeira contratação: resumo → dados de cobrança → forma de pagamento → PIX → confirmado", async () => {
    const { api, user } = await setup(
      overview({ billingProfileComplete: false }),
      [
        { method: "PUT", url: PROFILE_URL, response: jsonResponse(PROFILE) },
        {
          method: "POST",
          url: CHANGE_URL,
          response: jsonResponse({ result: "pending", payment: paymentInfo(), overview: overview() }, { status: 202 }),
        },
        { method: "GET", url: PAYMENT_URL, response: jsonResponse(paymentDetail()) },
      ],
      null,
    );
    expect(await screen.findByText("Nenhum dado de cobrança ainda. Eles são pedidos na primeira contratação.")).toBeInTheDocument();

    // 1. Resumo
    await user.click(screen.getByRole("button", { name: "Fazer upgrade para o plano Empresa, mensal" }));
    let dialog = await screen.findByRole("dialog", { name: "Fazer upgrade para o plano Empresa" });
    expect(dialog).toHaveAccessibleDescription("Passo 1 de 4");
    expect(within(dialog).getByText("Assim que o pagamento for confirmado")).toBeInTheDocument();
    expect(within(dialog).getByText("vigência de 1 mês a partir da confirmação")).toBeInTheDocument();
    expect(within(dialog).getByRole("note")).toHaveTextContent("Ambiente de testes: nenhuma cobrança real é feita.");
    const next = within(dialog).getByRole("button", { name: "Continuar" });
    await waitFor(() => expect(next).toHaveFocus());
    expect(await axeInAct(dialog)).toHaveNoViolations();
    await user.click(next);

    // 2. Dados de cobrança
    dialog = await screen.findByRole("dialog", { name: "Dados de cobrança" });
    expect(dialog).toHaveAccessibleDescription("Passo 2 de 4");
    await waitFor(() => expect(within(dialog).getByRole("heading", { name: "Dados de cobrança" })).toHaveFocus());
    expect(within(dialog).getByLabelText("E-mail de cobrança")).toHaveValue("ana@ex.com");
    await user.type(within(dialog).getByLabelText("Nome ou razão social"), "Padaria Sol Ltda");
    await user.type(within(dialog).getByLabelText("CPF ou CNPJ"), "12345678000195");
    expect(await axeInAct(dialog)).toHaveNoViolations();
    await user.click(within(dialog).getByRole("button", { name: "Continuar" }));

    // 3. Forma de pagamento (radiogroup com setas, circular)
    dialog = await screen.findByRole("dialog", { name: "Como você quer pagar?" });
    expect(dialog).toHaveAccessibleDescription("Passo 3 de 4");
    expect(api.requestsTo(PROFILE_URL, "PUT")[0]?.body).toEqual({
      name: "Padaria Sol Ltda",
      email: "ana@ex.com",
      cpfCnpj: "12345678000195",
    });
    const group = within(dialog).getByRole("radiogroup", { name: "Forma de pagamento" });
    const pix = within(group).getByRole("radio", { name: /^PIX/ });
    expect(pix).toHaveAttribute("aria-checked", "true");
    pix.focus();
    await user.keyboard("{ArrowRight}");
    expect(within(group).getByRole("radio", { name: /^Boleto/ })).toHaveAttribute("aria-checked", "true");
    expect(within(group).getByRole("radio", { name: /^Boleto/ })).toHaveFocus();
    await user.keyboard("{ArrowLeft}{ArrowLeft}");
    expect(within(group).getByRole("radio", { name: /^Cartão de crédito/ })).toHaveAttribute("aria-checked", "true");
    await user.keyboard("{ArrowRight}");
    expect(pix).toHaveAttribute("aria-checked", "true");
    expect(await axeInAct(dialog)).toHaveNoViolations();
    await user.click(within(dialog).getByRole("button", { name: "Continuar para pagamento" }));

    // 4. PIX, aguardando
    dialog = await screen.findByRole("dialog", { name: "Pague com PIX" });
    expect(dialog).toHaveAccessibleDescription("Passo 4 de 4");
    expect(api.requestsTo(CHANGE_URL, "POST")[0]?.body).toEqual({ plan: "business", billingPeriod: "monthly", paymentMethod: "pix" });
    expect(await within(dialog).findByRole("button", { name: "Copiar código PIX" })).toBeInTheDocument();
    expect(within(dialog).getByRole("status")).toHaveTextContent("Aguardando pagamento…");
    expect(await axeInAct(dialog)).toHaveNoViolations();

    // Confirmado no Asaas: a próxima consulta muda o estado e recarrega plano e empresa na hora
    const companyLoads = api.requestsTo("/api/companies/3", "GET").length;
    api.use(
      {
        method: "GET",
        url: PAYMENT_URL,
        response: jsonResponse(
          paymentDetail({ status: "confirmed", confirmedAt: "2026-12-04T13:00:00Z", periodStart: "2026-12-04", periodEnd: "2027-01-04" }),
        ),
      },
      { method: "GET", url: PLAN_URL, response: jsonResponse(UPGRADED) },
    );
    await returnToTab();

    dialog = await screen.findByRole("dialog", { name: "Pagamento confirmado" });
    expect(within(dialog).getByText("Plano alterado para Empresa.")).toBeInTheDocument();
    expect(within(dialog).getByText("Os limites novos já valem: até 15 equipes e 100 colaboradores.")).toBeInTheDocument();
    expect(within(dialog).getByText("Vigência até 04/01/2027.")).toBeInTheDocument();
    const done = within(dialog).getByRole("button", { name: "Concluir" });
    await waitFor(() => expect(done).toHaveFocus());
    await waitFor(() => expect(api.requestsTo("/api/companies/3", "GET").length).toBeGreaterThan(companyLoads));

    await user.click(done);
    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(screen.getByText("Renova em 04/01/2027")).toBeInTheDocument();
    // Fluxo inteiro com 4 análises do axe: mais lento que o padrão sob carga
  }, 40_000);

  it("serviço de pagamento indisponível (503): erro em linha, \"Tentar de novo\" e cartão abre a fatura", async () => {
    const card = paymentInfo({ method: "creditCard" });
    const { api, user } = await setup(overview(), [
      {
        method: "POST",
        url: CHANGE_URL,
        once: true,
        response: codedErrorResponse(503, "Não foi possível falar com o serviço de pagamento. Tente de novo em instantes.", "payment_gateway_unavailable"),
      },
      {
        method: "POST",
        url: CHANGE_URL,
        response: jsonResponse({ result: "pending", payment: card, overview: overview() }, { status: 202 }),
      },
      { method: "GET", url: PAYMENT_URL, response: jsonResponse(paymentDetail({ method: "creditCard" })) },
    ]);

    await user.click(screen.getByRole("button", { name: "Fazer upgrade para o plano Empresa, mensal" }));
    let dialog = await screen.findByRole("dialog", { name: "Fazer upgrade para o plano Empresa" });
    expect(dialog).toHaveAccessibleDescription("Passo 1 de 3");
    await user.click(within(dialog).getByRole("button", { name: "Continuar" }));

    dialog = await screen.findByRole("dialog", { name: "Como você quer pagar?" });
    await user.click(within(dialog).getByRole("radio", { name: /^Cartão de crédito/ }));
    await user.click(within(dialog).getByRole("button", { name: "Continuar para pagamento" }));

    const alert = await within(dialog).findByRole("alert");
    expect(alert).toHaveTextContent("Não foi possível falar com o serviço de pagamento. Tente de novo em instantes.");
    expect(alert).toHaveTextContent("Nada foi cobrado e seu plano não mudou.");
    // Nada mudou: o plano atual continua (cartão atrás do modal)
    expect(within(screen.getByRole("article", { name: "Equipe", hidden: true })).getByText("Plano atual")).toBeInTheDocument();

    await user.click(within(dialog).getByRole("button", { name: "Tentar de novo" }));

    dialog = await screen.findByRole("dialog", { name: "Pague com cartão de crédito" });
    expect(api.requestsTo(CHANGE_URL, "POST")[1]?.body).toEqual({
      plan: "business",
      billingPeriod: "monthly",
      paymentMethod: "creditCard",
    });
    // §18: "Pagar com cartão" abre o aviso por cima da folha (diálogo aninhado); "Voltar" fecha só ele
    const pay = within(dialog).getByRole("button", { name: "Pagar com cartão" });
    expect(pay).toHaveAttribute("aria-haspopup", "dialog");
    expect(dialog.querySelector("input")).toBeNull();
    await user.click(pay);
    const redirect = await screen.findByRole("dialog", { name: "Pagar no ambiente seguro do Asaas" });
    await user.click(within(redirect).getByRole("button", { name: "Voltar" }));
    await waitFor(() =>
      expect(screen.queryByRole("dialog", { name: "Pagar no ambiente seguro do Asaas" })).not.toBeInTheDocument(),
    );
    expect(screen.getByRole("dialog", { name: "Pague com cartão de crédito" })).toBeInTheDocument();
    await waitFor(() => expect(within(screen.getByRole("dialog", { name: "Pague com cartão de crédito" })).getByRole("button", { name: "Pagar com cartão" })).toHaveFocus());
    expect(localStorage.getItem("pontua:paymentReturn")).toBeNull();
  });

  it("409 (o plano mudou enquanto a cobrança era criada) também é erro em linha com \"Tentar de novo\"", async () => {
    const { user } = await setup(overview(), [
      {
        method: "POST",
        url: CHANGE_URL,
        response: errorResponse(409, "O plano da empresa mudou enquanto a cobrança era criada. Tente de novo."),
      },
    ]);

    await user.click(screen.getByRole("button", { name: "Fazer upgrade para o plano Empresa, mensal" }));
    await user.click(within(await screen.findByRole("dialog")).getByRole("button", { name: "Continuar" }));
    const dialog = await screen.findByRole("dialog", { name: "Como você quer pagar?" });
    await user.click(within(dialog).getByRole("button", { name: "Continuar para pagamento" }));

    expect(await within(dialog).findByRole("alert")).toHaveTextContent("O plano da empresa mudou enquanto a cobrança era criada.");
    expect(within(dialog).getByRole("button", { name: "Tentar de novo" })).toBeInTheDocument();
  });

  it("cobrança pendente: aviso no resumo, \"Pagar\" reabre as instruções e \"Cancelar cobrança\" cancela", async () => {
    const pending = paymentInfo({ method: "boleto", dueDate: "2026-12-06" });
    const { api, user, view } = await setup(overview({ pendingPayment: pending }), [
      { method: "GET", url: PAYMENT_URL, response: jsonResponse(paymentDetail({ method: "boleto", dueDate: "2026-12-06" })) },
      { method: "POST", url: `${PAYMENT_URL}/cancel`, response: emptyResponse() },
    ]);

    const block = screen.getByRole("region", { name: "Cobrança pendente" });
    expect(within(block).getByText("Aguardando pagamento")).toBeInTheDocument();
    expect(within(block).getByText("Empresa mensal")).toBeInTheDocument();
    expect(within(block).getByText("06/12/2026")).toBeInTheDocument();
    expect(within(block).getByText("Boleto")).toBeInTheDocument();
    expect(within(screen.getByRole("region", { name: "Dados de cobrança" })).getByText("12.***.***/0001-**")).toBeInTheDocument();
    expect(await axeInAct(view.container)).toHaveNoViolations();

    // Escolher outro plano avisa que a pendente será cancelada
    await user.click(screen.getByRole("button", { name: "Fazer upgrade para o plano Ilimitado, mensal" }));
    let dialog = await screen.findByRole("dialog", { name: "Fazer upgrade para o plano Ilimitado" });
    expect(within(dialog).getByText("A cobrança pendente de Empresa mensal será cancelada.")).toBeInTheDocument();
    await user.click(within(dialog).getByRole("button", { name: "Cancelar" }));
    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());

    // "Pagar": direto nas instruções do boleto; fechar mantém a cobrança pendente
    await user.click(within(block).getByRole("button", { name: "Pagar" }));
    dialog = await screen.findByRole("dialog", { name: "Pague com boleto" });
    expect(await within(dialog).findByRole("button", { name: "Copiar linha digitável" })).toBeInTheDocument();
    // O último "Fechar" é o do rodapé (o primeiro é o X do canto)
    const closeButtons = within(dialog).getAllByRole("button", { name: "Fechar" });
    await user.click(closeButtons[closeButtons.length - 1] as HTMLElement);
    expect(await screen.findByText("A cobrança continua pendente. Você pode pagar em Plano › Cobrança pendente.")).toBeInTheDocument();

    // "Cancelar cobrança" com confirmação
    api.use({ method: "GET", url: PLAN_URL, response: jsonResponse(overview()) });
    await user.click(within(block).getByRole("button", { name: "Cancelar cobrança" }));
    const confirm = await screen.findByRole("dialog", { name: "Cancelar a cobrança de Empresa mensal?" });
    await user.click(within(confirm).getByRole("button", { name: "Cancelar cobrança" }));

    expect(await screen.findByText("Cobrança cancelada.")).toBeInTheDocument();
    expect(api.requestsTo(`${PAYMENT_URL}/cancel`, "POST")).toHaveLength(1);
    await waitFor(() => expect(screen.queryByRole("region", { name: "Cobrança pendente" })).not.toBeInTheDocument());
  });
});

describe("PlanChangeModal — modo boas-vindas (feature 006, §16.5)", () => {
  const FREE_SANDBOX = overview({
    subscription: {
      plan: "free",
      billingPeriod: null,
      currentPeriodStart: "2026-12-03",
      currentPeriodEnd: null,
      paymentMethod: null,
      renewalPaymentRequired: false,
      blocked: null,
      scheduledChange: null,
    },
    usage: { members: 1, reservedSeats: 0, teams: 0 },
    limits: { maxTeams: 0, maxMembers: 10 },
  });
  const CONTRACT = paymentInfo({ kind: "contract" });

  /** Empresa recém-criada no Grátis, vinda do cadastro com "Empresa mensal" escolhido. */
  const setupWelcome = async (routes: MockRoute[] = []) => {
    savePlanIntent({ plan: "business", period: "monthly" });
    attachCompany(3);
    seedSession();
    const api = mockFetch([
      ...routes,
      { method: "GET", url: "/api/companies", response: jsonResponse([companySummary()]) },
      { method: "GET", url: "/api/companies/3", response: jsonResponse(companyInfo({ plan: planSummary({ code: "free", name: "Grátis" }) })) },
      { method: "GET", url: "/api/companies/3/members/me", response: jsonResponse(memberInfo()) },
      { method: "GET", url: PROFILE_URL, response: jsonResponse(PROFILE) },
      { method: "GET", url: PLAN_URL, response: jsonResponse(FREE_SANDBOX) },
    ]);
    const user = userEvent.setup();
    const view = await renderRouteReady(<PlanPage />, {
      path: "/empresa/plano",
      initialEntry: "/empresa/plano?contratar=business&periodo=mensal&origem=cadastro",
    });
    const dialog = await screen.findByRole("dialog", { name: "Contratar o plano Empresa" });
    return { api, user, view, dialog };
  };

  const toMethod = async (user: ReturnType<typeof userEvent.setup>, dialog: HTMLElement) => {
    await user.click(within(dialog).getByRole("button", { name: "Continuar" }));
    return screen.findByRole("dialog", { name: "Como você quer pagar?" });
  };

  const expectAtHome = async () => {
    await waitFor(() => expect(screen.getByTestId("location")).toHaveTextContent(/^\/$/));
  };

  it("\"Pagar depois\" antes de gerar a cobrança: adia a contratação e vai para o app", async () => {
    const { api, user, dialog } = await setupWelcome();

    expect(dialog).toHaveAccessibleDescription("Conta e empresa criadas. Passo 1 de 3");
    expect(within(dialog).getByText("Enquanto o pagamento não é confirmado, a empresa usa o plano Grátis.")).toBeInTheDocument();
    await waitFor(() => expect(within(dialog).getByRole("button", { name: "Continuar" })).toHaveFocus());
    expect(await axeInAct(dialog)).toHaveNoViolations();

    await user.click(within(dialog).getByRole("button", { name: "Pagar depois" }));

    await expectAtHome();
    expect(readPlanIntent()).toMatchObject({ plan: "business", companyId: 3 });
    expect(readPlanIntent()?.deferredAt).toBeDefined();
    expect(api.requestsTo(CHANGE_URL, "POST")).toHaveLength(0);
  });

  it("cobrança gerada: a intenção sai, a espera explica o aviso da tela inicial e \"Ir para o app\" sai", async () => {
    const { user, dialog } = await setupWelcome([
      {
        method: "POST",
        url: CHANGE_URL,
        response: jsonResponse({ result: "pending", payment: CONTRACT, overview: FREE_SANDBOX }, { status: 202 }),
      },
      { method: "GET", url: PAYMENT_URL, response: jsonResponse(paymentDetail({ kind: "contract" })) },
    ]);

    const method = await toMethod(user, dialog);
    await user.click(within(method).getByRole("button", { name: "Continuar para pagamento" }));

    const pix = await screen.findByRole("dialog", { name: "Pague com PIX" });
    expect(readPlanIntent()).toBeNull();
    expect(within(pix).getByRole("status")).toHaveTextContent(
      "Esta tela se atualiza sozinha. Se preferir, vá para o app: a empresa usa o Grátis até a confirmação, e o aviso na tela inicial traz você de volta a esta cobrança.",
    );
    // "Ir para o app" no lugar do "Fechar" do rodapé (só o X do canto continua "Fechar")
    expect(within(pix).getAllByRole("button", { name: "Fechar" })).toHaveLength(1);
    await user.click(within(pix).getByRole("button", { name: "Ir para o app" }));

    await expectAtHome();
    expect(readPlanIntent()).toBeNull();
  });

  it("pagamento confirmado na espera: \"Tudo pronto\" e \"Começar a usar\" leva ao app", async () => {
    const { api, user, dialog } = await setupWelcome([
      {
        method: "POST",
        url: CHANGE_URL,
        response: jsonResponse({ result: "pending", payment: CONTRACT, overview: FREE_SANDBOX }, { status: 202 }),
      },
      { method: "GET", url: PAYMENT_URL, response: jsonResponse(paymentDetail({ kind: "contract" })) },
    ]);
    const method = await toMethod(user, dialog);
    await user.click(within(method).getByRole("button", { name: "Continuar para pagamento" }));
    await screen.findByRole("dialog", { name: "Pague com PIX" });

    api.use(
      {
        method: "GET",
        url: PAYMENT_URL,
        response: jsonResponse(
          paymentDetail({ kind: "contract", status: "confirmed", confirmedAt: "2026-12-04T13:00:00Z", periodStart: "2026-12-04", periodEnd: "2027-01-04" }),
        ),
      },
      { method: "GET", url: PLAN_URL, response: jsonResponse(UPGRADED) },
    );
    await returnToTab();

    const done = await screen.findByRole("dialog", { name: "Pagamento confirmado" });
    expect(within(done).getByText("Tudo pronto: Padaria Sol já está no plano Empresa.")).toBeInTheDocument();
    expect(within(done).getByText("Pagamento confirmado. Padaria Sol já está no plano Empresa.")).toHaveClass("sr-only");
    const start = within(done).getByRole("button", { name: "Começar a usar" });
    await waitFor(() => expect(start).toHaveFocus());
    expect(await axeInAct(done)).toHaveNoViolations();

    await user.click(start);
    await expectAtHome();
  });

  it("cartão recusado: motivo, nova tentativa e \"Pagar depois\" (a empresa segue no Grátis)", async () => {
    const { user, dialog } = await setupWelcome([
      {
        method: "POST",
        url: CHANGE_URL,
        response: codedErrorResponse(422, "Pagamento não aprovado. Tente novamente.", "payment_declined"),
      },
    ]);
    const method = await toMethod(user, dialog);
    await user.click(within(method).getByRole("radio", { name: /^Cartão de crédito/ }));
    await user.click(within(method).getByRole("button", { name: "Continuar para pagamento" }));

    const alert = await within(method).findByRole("alert");
    expect(alert).toHaveTextContent("Pagamento não aprovado. Tente novamente.");
    expect(alert).toHaveTextContent("A empresa continua no plano Grátis. Tente outro cartão, outro meio ou pague depois.");
    expect(within(method).getByRole("radiogroup", { name: "Forma de pagamento" })).toBeInTheDocument();
    expect(within(method).getByRole("button", { name: "Tentar de novo" })).toBeInTheDocument();
    expect(readPlanIntent()).not.toBeNull();

    await user.click(within(method).getByRole("button", { name: "Pagar depois" }));

    await expectAtHome();
    expect(readPlanIntent()?.deferredAt).toBeDefined();
  });

  it("serviço de pagamento indisponível: nada foi cobrado e \"Pagar depois\" continua disponível", async () => {
    const { user, dialog } = await setupWelcome([
      {
        method: "POST",
        url: CHANGE_URL,
        response: codedErrorResponse(503, "Não foi possível falar com o serviço de pagamento. Tente de novo em instantes.", "payment_gateway_unavailable"),
      },
    ]);
    const method = await toMethod(user, dialog);
    await user.click(within(method).getByRole("button", { name: "Continuar para pagamento" }));

    const alert = await within(method).findByRole("alert");
    expect(alert).toHaveTextContent("Nada foi cobrado. Você pode começar no plano Grátis e pagar depois.");
    expect(within(method).getByRole("button", { name: "Pagar depois" })).toBeEnabled();
    expect(within(method).getByRole("button", { name: "Tentar de novo" })).toBeInTheDocument();
  });
});

describe("PlanPage — renovação (US2)", () => {
  it("aviso discreto da renovação com \"Pagar\" e meio das renovações com \"Alterar\"", async () => {
    const renewal = paymentInfo({ kind: "renewal", plan: "team", amountCents: 3990, method: "boleto", dueDate: "2026-12-10" });
    const { api, user, view } = await setup(overview({ pendingPayment: renewal }), [
      { method: "PUT", url: "/api/companies/3/plan/payment-method", response: emptyResponse() },
      {
        method: "GET",
        url: PAYMENT_URL,
        response: jsonResponse(paymentDetail({ kind: "renewal", plan: "team", amountCents: 3990, method: "boleto", dueDate: "2026-12-10" })),
      },
    ]);

    expect(screen.getByText("Sua renovação de R$ 39,90 vence em 10/12.")).toBeInTheDocument();
    // Renovação não vencida não ganha o bloco "Cobrança pendente"
    expect(screen.queryByRole("region", { name: "Cobrança pendente" })).not.toBeInTheDocument();
    expect(screen.getByText("PIX", { selector: "strong" })).toBeInTheDocument();
    expect(await axeInAct(view.container)).toHaveNoViolations();

    // "Alterar" → seletor em modal → PUT plan/payment-method
    await user.click(screen.getByRole("button", { name: "Alterar o meio de pagamento das renovações" }));
    let dialog = await screen.findByRole("dialog", { name: "Meio de pagamento das renovações" });
    await user.click(within(dialog).getByRole("radio", { name: /^Boleto/ }));
    await user.click(within(dialog).getByRole("button", { name: "Salvar" }));
    expect(await screen.findByText("Meio de pagamento alterado.")).toBeInTheDocument();
    expect(api.requestsTo("/api/companies/3/plan/payment-method", "PUT")[0]?.body).toEqual({ paymentMethod: "boleto" });
    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());

    // "Pagar" abre as instruções da renovação
    await user.click(screen.getByRole("button", { name: /^Pagar a renovação de R\$\s39,90$/ }));
    dialog = await screen.findByRole("dialog", { name: "Pague com boleto" });
    expect(await within(dialog).findByRole("button", { name: "Copiar linha digitável" })).toBeInTheDocument();
  });

  it("assinatura herdada sem cobrança (renewalPaymentRequired): escolhe o meio e paga a renovação no mesmo plano", async () => {
    const data = overview({
      subscription: { ...overview().subscription, renewalPaymentRequired: true },
    });
    const pendingRenewal = paymentInfo({ kind: "renewal", plan: "team", amountCents: 3990 });
    const { api, user } = await setup(data, [
      {
        method: "POST",
        url: CHANGE_URL,
        response: jsonResponse({ result: "pending", payment: pendingRenewal, overview: overview({ pendingPayment: pendingRenewal }) }, { status: 202 }),
      },
      { method: "GET", url: PAYMENT_URL, response: jsonResponse(paymentDetail({ kind: "renewal", plan: "team", amountCents: 3990 })) },
    ]);

    await user.click(screen.getByRole("button", { name: "Pagar a renovação" }));
    let dialog = await screen.findByRole("dialog", { name: "Como você quer pagar?" });
    expect(dialog).toHaveAccessibleDescription("Passo 1 de 2");
    await user.click(within(dialog).getByRole("button", { name: "Continuar para pagamento" }));

    dialog = await screen.findByRole("dialog", { name: "Pague com PIX" });
    expect(dialog).toHaveAccessibleDescription("Passo 2 de 2");
    expect(api.requestsTo(CHANGE_URL, "POST")[0]?.body).toEqual({ plan: "team", billingPeriod: "monthly", paymentMethod: "pix" });
  });
});

describe("PlanPage — empresa bloqueada (US3)", () => {
  const OVERDUE = paymentInfo({ kind: "renewal", plan: "team", amountCents: 3990, dueDate: "2026-12-03", status: "overdue" });
  const BLOCKED_COMPANY = planSummary({ code: "team", name: "Equipe", billingPeriod: "monthly", blocked: true });
  const blockedOverview = (usage: PlanOverview["usage"]) =>
    overview({
      subscription: { ...overview().subscription, blocked: { since: "2026-12-04", paymentId: 41 } },
      pendingPayment: OVERDUE,
      usage,
    });

  it("cobrança vencida no topo, só o Grátis selecionável; Grátis dentro dos limites vale na hora", async () => {
    const { api, user, view } = await setup(
      blockedOverview({ members: 4, reservedSeats: 0, teams: 0 }),
      [
        {
          method: "POST",
          url: CHANGE_URL,
          response: jsonResponse({
            result: "applied",
            overview: overview({
              subscription: { ...overview().subscription, plan: "free", billingPeriod: null, currentPeriodEnd: null, paymentMethod: null },
            }),
          }),
        },
      ],
      PROFILE,
      BLOCKED_COMPANY,
    );

    const block = screen.getByRole("region", { name: "Cobrança pendente" });
    expect(within(block).getByText("A empresa está bloqueada por falta de pagamento. Pague esta cobrança ou mude para o plano Grátis.")).toBeInTheDocument();
    expect(within(block).getByText("Vencida")).toBeInTheDocument();
    expect(within(block).queryByRole("button", { name: "Cancelar cobrança" })).not.toBeInTheDocument();
    // O bloco vem antes de "Seu plano"
    const myPlan = screen.getByRole("heading", { level: 2, name: "Seu plano" });
    expect(block.compareDocumentPosition(myPlan) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    const upgrade = screen.getByRole("button", { name: "Fazer upgrade para o plano Empresa, mensal" });
    expect(upgrade).toHaveAttribute("aria-disabled", "true");
    expect(upgrade).toHaveAccessibleDescription(
      "Com a empresa bloqueada, só dá para mudar para o Grátis. Pague a cobrança vencida para trocar para um plano pago.",
    );
    expect(await axeInAct(view.container)).toHaveNoViolations();

    await user.click(upgrade);
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();

    await user.click(within(block).getByRole("button", { name: "Mudar para o Grátis" }));
    const dialog = await screen.findByRole("dialog", { name: "Mudar para o plano Grátis agora" });
    expect(within(within(dialog).getByLabelText("Resumo da troca")).getByText("Agora — desbloqueia a empresa")).toBeInTheDocument();
    expect(dialog).toHaveAccessibleDescription("Agora — desbloqueia a empresa");
    expect(within(dialog).getByText(/^A cobrança vencida de R\$\s39,90 será cancelada/)).toBeInTheDocument();
    await user.click(within(dialog).getByRole("button", { name: "Mudar para o Grátis" }));

    expect(await screen.findByText("Plano alterado para Grátis. A empresa foi desbloqueada.")).toBeInTheDocument();
    expect(api.requestsTo(CHANGE_URL, "POST")[0]?.body).toEqual({ plan: "free", billingPeriod: null });
  });

  it("Grátis acima dos limites mostra o que fazer e \"Pagar agora\"", async () => {
    const { api, user } = await setup(
      blockedOverview({ members: 12, reservedSeats: 0, teams: 3 }),
      [{ method: "GET", url: PAYMENT_URL, response: jsonResponse(paymentDetail({ kind: "renewal", plan: "team", status: "overdue" })) }],
      PROFILE,
      BLOCKED_COMPANY,
    );

    await user.click(screen.getByRole("button", { name: "Mudar para o plano Grátis" }));
    const dialog = await screen.findByRole("dialog", { name: "Ainda não dá para mudar para o plano Grátis" });
    expect(within(dialog).getByText("Enquanto isso, você também pode pagar a cobrança vencida.")).toBeInTheDocument();
    await user.click(within(dialog).getByRole("button", { name: "Pagar agora" }));

    expect(await screen.findByRole("dialog", { name: "Pague com PIX" })).toBeInTheDocument();
    expect(api.requestsTo(CHANGE_URL, "POST")).toHaveLength(0);
  });
});

describe("PlanPage — cobranças (US4)", () => {
  it("seção recolhível carrega a lista ao abrir, com situação em texto, \"Pagar\" e \"Ver fatura\"", async () => {
    const payments = [
      paymentInfo({ paymentId: 43, kind: "renewal", plan: "team", amountCents: 3990, dueDate: "2026-12-10" }),
      paymentInfo({
        paymentId: 42,
        kind: "renewal",
        plan: "team",
        amountCents: 3990,
        dueDate: "2026-11-10",
        status: "confirmed",
        confirmedAt: "2026-11-10T15:00:00Z",
      }),
      paymentInfo({ paymentId: 40, kind: "change", status: "canceled", method: "boleto", invoiceUrl: null }),
    ];
    const { api, user, view } = await setup(overview(), [
      { method: "GET", url: "/api/companies/3/payments", response: jsonResponse(payments) },
    ]);
    expect(api.requestsTo("/api/companies/3/payments", "GET")).toHaveLength(0);

    const toggle = screen.getByRole("button", { name: "Cobranças" });
    expect(toggle).toHaveAttribute("aria-expanded", "false");
    await user.click(toggle);

    const list = await screen.findByRole("list", { name: "Cobranças" });
    const rows = within(list).getAllByRole("listitem");
    expect(rows).toHaveLength(3);
    expect(within(rows[0] as HTMLElement).getByText("Renovação · Equipe mensal")).toBeInTheDocument();
    expect(within(rows[0] as HTMLElement).getByText("Vence em 10/12/2026 · PIX")).toBeInTheDocument();
    expect(within(rows[0] as HTMLElement).getByText("Aguardando pagamento")).toBeInTheDocument();
    expect(within(rows[0] as HTMLElement).getByRole("button", { name: "Pagar a cobrança de 10/12/2026" })).toBeInTheDocument();
    expect(within(rows[1] as HTMLElement).getByText("Paga em 10/11/2026 · PIX")).toBeInTheDocument();
    expect(within(rows[1] as HTMLElement).getByRole("link", { name: "Ver fatura de 10/11/2026 (abre em nova aba)" })).toHaveAttribute(
      "target",
      "_blank",
    );
    expect(within(rows[2] as HTMLElement).getByText("Troca de plano · Empresa mensal")).toBeInTheDocument();
    expect(within(rows[2] as HTMLElement).getByText("Cancelada · Boleto")).toBeInTheDocument();
    expect(within(rows[2] as HTMLElement).queryByRole("link")).not.toBeInTheDocument();
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });
});
