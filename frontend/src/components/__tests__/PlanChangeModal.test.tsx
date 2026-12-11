import { act, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import PlanPage from "../../pages/PlanPage";
import { QUERY_VALUES, ROUTE_PATTERNS, paths } from "../../routes/paths";
import { codedErrorResponse, emptyResponse, errorResponse, jsonResponse, mockFetch } from "../../test/fetchMock";
import type { MockRoute } from "../../test/fetchMock";
import { PREVIEW_URL, paymentDetail, paymentInfo, paymentsCapability, planPreview, savedCard } from "../../test/fixtures";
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
  payments: paymentsCapability(),
  plans: PLANS,
  subscription: {
    plan: "team",
    billingPeriod: "monthly",
    currentPeriodStart: "2026-11-10",
    currentPeriodEnd: "2026-12-10",
    paymentMethod: "pix",
    card: null,
    renewalPaymentRequired: false,
    blocked: null,
    scheduledChange: null,
  },
  usage: { members: 12, reservedSeats: 0, teams: 3 },
  limits: { maxTeams: 5, maxMembers: 30 },
  overLimit: false,
  canManage: true,
  pendingPayment: null,
  savedCard: null,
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
    card: null,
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

/** Prévia sem crédito: preço cheio do plano/periodicidade pedidos (o padrão de cada teste). */
const listPreviewRoute: MockRoute = {
  method: "GET",
  url: PREVIEW_URL,
  response: (request) => {
    const query = new URLSearchParams(request.path.split("?")[1] ?? "");
    const plan = PLANS.find((item) => item.code === query.get("plan"));
    const cents = (query.get("billingPeriod") === "yearly" ? plan?.yearlyCents : plan?.monthlyCents) ?? 9990;
    return jsonResponse(planPreview({ listAmountCents: cents, totalAmountCents: cents, nextChargeAmountCents: cents }));
  },
};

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
    listPreviewRoute,
  ]);
  const user = userEvent.setup();
  const view = await renderRouteReady(<PlanPage />, { path: paths.plan() });
  await screen.findByRole("heading", { level: 2, name: "Seu plano" });
  return { api, user, view };
};

/** Volta para a aba: a espera consulta a cobrança na hora (sem esperar os 3 s). */
const returnToTab = async () => {
  await act(async () => {
    document.dispatchEvent(new Event("visibilitychange"));
  });
};

/** "Pagar R$ 99,90" (o Intl usa espaço inseparável depois do "R$"). */
const PAY_BUTTON = /^Pagar R\$\s99,90$/;

/** Dados de teste do cartão (número de teste, nunca real). */
const TEST_CARD = "4111111111111111";

/** Preenche o `CreditCardForm` (o titular vem dos dados de cobrança; CPF/CNPJ em branco). */
const fillCard = async (user: ReturnType<typeof userEvent.setup>, form: HTMLElement) => {
  await user.type(within(form).getByLabelText("Número do cartão"), TEST_CARD);
  await user.type(within(form).getByLabelText("Nome impresso no cartão"), "ANA SOUZA");
  await user.type(within(form).getByLabelText("Validade"), "1230");
  await user.type(within(form).getByLabelText("Código de segurança"), "123");
  await user.type(within(form).getByLabelText("Telefone"), "11987654321");
  await user.type(within(form).getByLabelText("CEP"), "01310100");
  await user.type(within(form).getByLabelText("Número do endereço"), "100");
};

/** Nada do cartão fica no aparelho. */
const expectNoCardStored = () => {
  const stored = [
    ...Object.keys(localStorage).map((key) => localStorage.getItem(key) ?? ""),
    ...Object.keys(sessionStorage).map((key) => sessionStorage.getItem(key) ?? ""),
  ].join("|");
  expect(stored).not.toContain(TEST_CARD);
  expect(stored).not.toContain("ANA SOUZA");
};

describe("PlanChangeModal — pagamento no próprio Pontua", () => {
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
    // Resumo pela prévia do servidor (US7): sem crédito, total = preço cheio
    expect(await within(dialog).findByText("Total agora")).toBeInTheDocument();
    expect(
      within(dialog).getByText("O plano muda assim que o pagamento for confirmado, com vigência de 1 mês a partir da confirmação."),
    ).toBeInTheDocument();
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
    expect(api.requestsTo(CHANGE_URL, "POST")[0]?.body).toEqual({
      plan: "business",
      billingPeriod: "monthly",
      payment: { method: "pix" },
    });
    expect(await within(dialog).findByRole("button", { name: "Copiar código PIX" })).toBeInTheDocument();
    expect(within(dialog).getByRole("status")).toHaveTextContent("Aguardando pagamento…");
    expect(await axeInAct(dialog)).toHaveNoViolations();

    // Confirmado: a próxima consulta muda o estado e recarrega plano e empresa na hora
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

  it("serviço de pagamento indisponível (503): erro em linha e \"Tentar de novo\" gera a cobrança", async () => {
    const { api, user } = await setup(overview(), [
      {
        method: "POST",
        url: CHANGE_URL,
        once: true,
        response: codedErrorResponse(503, "Pagamento temporariamente indisponível. Tente de novo mais tarde.", "payment_unavailable"),
      },
      {
        method: "POST",
        url: CHANGE_URL,
        response: jsonResponse({ result: "pending", payment: paymentInfo({ method: "boleto" }), overview: overview() }, { status: 202 }),
      },
      { method: "GET", url: PAYMENT_URL, response: jsonResponse(paymentDetail({ method: "boleto" })) },
    ]);

    await user.click(screen.getByRole("button", { name: "Fazer upgrade para o plano Empresa, mensal" }));
    let dialog = await screen.findByRole("dialog", { name: "Fazer upgrade para o plano Empresa" });
    expect(dialog).toHaveAccessibleDescription("Passo 1 de 3");
    await user.click(within(dialog).getByRole("button", { name: "Continuar" }));

    dialog = await screen.findByRole("dialog", { name: "Como você quer pagar?" });
    await user.click(within(dialog).getByRole("radio", { name: /^Boleto/ }));
    await user.click(within(dialog).getByRole("button", { name: "Continuar para pagamento" }));

    const alert = await within(dialog).findByRole("alert");
    expect(alert).toHaveTextContent("Pagamento temporariamente indisponível. Tente de novo mais tarde.");
    expect(alert).toHaveTextContent("Nada foi cobrado e seu plano não mudou.");
    // Nada mudou: o plano atual continua (cartão atrás do modal)
    expect(within(screen.getByRole("article", { name: "Equipe", hidden: true })).getByText("Plano atual")).toBeInTheDocument();

    await user.click(within(dialog).getByRole("button", { name: "Tentar de novo" }));

    dialog = await screen.findByRole("dialog", { name: "Pague com boleto" });
    expect(api.requestsTo(CHANGE_URL, "POST")[1]?.body).toEqual({
      plan: "business",
      billingPeriod: "monthly",
      payment: { method: "boleto" },
    });
    expect(await within(dialog).findByRole("button", { name: "Copiar linha digitável" })).toBeInTheDocument();
    // Download do PDF pela API (blob), nunca link externo
    expect(within(dialog).getByRole("button", { name: "Baixar boleto (PDF)" })).toBeInTheDocument();
    expect(within(dialog).queryByRole("link")).not.toBeInTheDocument();
  });

  it("cartão: formulário no próprio Pontua, aprovado na hora → confirmado com a bandeira e o final", async () => {
    const approved = paymentDetail({
      method: "creditCard",
      status: "confirmed",
      card: { brand: "VISA", last4: "1111" },
      confirmedAt: "2026-12-10T13:00:00Z",
      periodStart: "2026-12-10",
      periodEnd: "2027-01-10",
      pix: null,
    });
    const { api, user } = await setup(overview(), [
      {
        method: "POST",
        url: CHANGE_URL,
        response: jsonResponse({ result: "applied", payment: approved, overview: UPGRADED, cardSaved: true }),
      },
    ]);

    await user.click(screen.getByRole("button", { name: "Fazer upgrade para o plano Empresa, mensal" }));
    await user.click(within(await screen.findByRole("dialog")).getByRole("button", { name: "Continuar" }));
    let dialog = await screen.findByRole("dialog", { name: "Como você quer pagar?" });
    expect(within(dialog).getByRole("radio", { name: /^Cartão de crédito/ })).toHaveTextContent("Aprovação na hora.");
    await user.click(within(dialog).getByRole("radio", { name: /^Cartão de crédito/ }));
    await user.click(within(dialog).getByRole("button", { name: "Continuar para pagamento" }));

    dialog = await screen.findByRole("dialog", { name: "Pague com cartão de crédito" });
    expect(dialog).toHaveAccessibleDescription("Passo 3 de 3");
    expect(api.requestsTo(CHANGE_URL, "POST")).toHaveLength(0);
    const form = within(dialog).getByRole("form", { name: "Cartão de crédito" });
    // Titular pré-preenchido com os dados de cobrança; CPF/CNPJ em branco usa o da cobrança
    expect(within(form).getByLabelText("Nome do titular")).toHaveValue("Padaria Sol Ltda");
    expect(within(form).getByLabelText("E-mail")).toHaveValue("financeiro@padariasol.com.br");
    expect(within(form).getByLabelText(/^CPF ou CNPJ/)).toHaveValue("");
    expect(within(form).getByLabelText(/^CPF ou CNPJ/)).toHaveAccessibleDescription(
      "Deixe em branco para usar o dos dados de cobrança: 12.***.***/0001-**.",
    );
    expect(within(form).getByRole("checkbox", { name: "Salvar este cartão para as próximas compras" })).not.toBeChecked();
    expect(within(form).getByRole("button", { name: PAY_BUTTON })).toBeInTheDocument();
    await fillCard(user, form);
    expect(within(form).getByLabelText("Número do cartão")).toHaveValue("4111 1111 1111 1111");
    expect(within(form).getByLabelText("Validade")).toHaveValue("12/30");
    expect(within(form).getByText("Visa")).toBeInTheDocument();
    await user.click(within(form).getByRole("checkbox", { name: "Salvar este cartão para as próximas compras" }));
    expect(await axeInAct(dialog)).toHaveNoViolations();
    await user.click(within(form).getByRole("button", { name: PAY_BUTTON }));

    dialog = await screen.findByRole("dialog", { name: "Pagamento confirmado" });
    expect(api.requestsTo(CHANGE_URL, "POST")[0]?.body).toEqual({
      plan: "business",
      billingPeriod: "monthly",
      payment: {
        method: "creditCard",
        saveCard: true,
        creditCard: { holderName: "ANA SOUZA", number: TEST_CARD, expiryMonth: "12", expiryYear: "2030", ccv: "123" },
        creditCardHolder: {
          name: "Padaria Sol Ltda",
          email: "financeiro@padariasol.com.br",
          postalCode: "01310100",
          addressNumber: "100",
          phone: "11987654321",
        },
      },
    });
    expect(dialog).toHaveTextContent(/R\$\s99,90 pago com Visa/);
    expect(dialog).toHaveTextContent("final 1111");
    expect(within(dialog).getByText("Cartão salvo para as próximas compras.")).toBeInTheDocument();
    expect(dialog).toHaveTextContent(/Vigência até 10\/01\/2027\. Renovação de R\$\s99,90 no mesmo cartão\./);
    await waitFor(() => expect(within(dialog).getByRole("button", { name: "Concluir" })).toHaveFocus());
    expect(dialog.querySelector("input")).toBeNull();
    expectNoCardStored();
  }, 30_000);

  it("upgrade com crédito proporcional (US7) pago com o cartão salvo (US6): valores da prévia, sem digitar nada", async () => {
    const approved = paymentDetail({
      method: "creditCard",
      status: "confirmed",
      card: { brand: "VISA", last4: "4242" },
      paidWithSavedCard: true,
      listAmountCents: 9990,
      prorationCreditCents: 2128,
      amountCents: 7862,
      confirmedAt: "2026-12-10T13:00:00Z",
      periodStart: "2026-12-10",
      periodEnd: "2027-01-10",
      pix: null,
    });
    const { api, user } = await setup(overview({ savedCard: savedCard() }), [
      {
        method: "GET",
        url: PREVIEW_URL,
        response: jsonResponse(
          planPreview({
            changeKind: "upgrade",
            listAmountCents: 9990,
            prorationCreditCents: 2128,
            prorationDays: 16,
            totalAmountCents: 7862,
            nextChargeAmountCents: 9990,
            nextChargeDate: "2027-01-10",
          }),
        ),
      },
      { method: "POST", url: CHANGE_URL, response: jsonResponse({ result: "applied", payment: approved, overview: UPGRADED }) },
    ]);

    await user.click(screen.getByRole("button", { name: "Fazer upgrade para o plano Empresa, mensal" }));
    let dialog = await screen.findByRole("dialog", { name: "Fazer upgrade para o plano Empresa" });
    const summary = await within(dialog).findByLabelText("Resumo da cobrança");
    expect(summary).toHaveTextContent("Crédito de 16 dias do plano Equipe");
    expect(summary).toHaveTextContent(/Total agora\s*R\$\s78,62/);
    expect(api.requestsTo(PREVIEW_URL)[0]?.path).toBe("/api/companies/3/plan/preview?plan=business&billingPeriod=monthly");
    expect(await axeInAct(dialog)).toHaveNoViolations();
    await user.click(within(dialog).getByRole("button", { name: "Continuar" }));

    dialog = await screen.findByRole("dialog", { name: "Como você quer pagar?" });
    expect(dialog).toHaveTextContent(/R\$\s78,62/);
    const cardOption = within(dialog).getByRole("radio", { name: /^Cartão de crédito/ });
    expect(cardOption).toHaveTextContent(/Visa\s*\S+\s*final\s*4242 salvo\./);
    await user.click(cardOption);
    await user.click(within(dialog).getByRole("button", { name: "Continuar para pagamento" }));

    dialog = await screen.findByRole("dialog", { name: "Pague com cartão de crédito" });
    expect(within(dialog).getByRole("group", { name: "Cartão selecionado" })).toBeInTheDocument();
    expect(within(dialog).queryByLabelText("Número do cartão")).not.toBeInTheDocument();
    // Legenda: depois, o preço cheio
    expect(dialog).toHaveTextContent(/depois R\$\s99,90 por mês no cartão/);
    await user.click(within(dialog).getByRole("button", { name: /^Pagar R\$\s78,62 com Visa\s+final\s+4242$/ }));

    dialog = await screen.findByRole("dialog", { name: "Pagamento confirmado" });
    expect(api.requestsTo(CHANGE_URL, "POST")[0]?.body).toEqual({
      plan: "business",
      billingPeriod: "monthly",
      payment: { method: "creditCard", useSavedCard: true },
    });
    expectNoCardStored();
  }, 30_000);

  it("cartão recusado (402): aviso no topo, número/validade/código limpos, titular mantido e foco no número", async () => {
    const { user } = await setup(overview(), [
      {
        method: "POST",
        url: CHANGE_URL,
        response: codedErrorResponse(402, "O cartão foi recusado. Use outro cartão.", "payment_refused"),
      },
    ]);

    await user.click(screen.getByRole("button", { name: "Fazer upgrade para o plano Empresa, mensal" }));
    await user.click(within(await screen.findByRole("dialog")).getByRole("button", { name: "Continuar" }));
    const method = await screen.findByRole("dialog", { name: "Como você quer pagar?" });
    await user.click(within(method).getByRole("radio", { name: /^Cartão de crédito/ }));
    await user.click(within(method).getByRole("button", { name: "Continuar para pagamento" }));

    const dialog = await screen.findByRole("dialog", { name: "Pague com cartão de crédito" });
    const form = within(dialog).getByRole("form", { name: "Cartão de crédito" });
    await fillCard(user, form);
    await user.click(within(form).getByRole("button", { name: PAY_BUTTON }));

    const alert = await within(form).findByRole("alert");
    expect(alert).toHaveTextContent("O cartão foi recusado. Use outro cartão.");
    expect(alert).toHaveTextContent("Seu plano continua Equipe. Os dados do titular foram mantidos.");
    const number = within(form).getByLabelText("Número do cartão");
    expect(number).toHaveValue("");
    expect(within(form).getByLabelText("Validade")).toHaveValue("");
    expect(within(form).getByLabelText("Código de segurança")).toHaveValue("");
    expect(within(form).getByLabelText("Nome impresso no cartão")).toHaveValue("ANA SOUZA");
    expect(within(form).getByLabelText("CEP")).toHaveValue("01310-100");
    await waitFor(() => expect(number).toHaveFocus());
    expectNoCardStored();
  }, 30_000);

  it("409 payment_pending: mostra a cobrança que já aguardava", async () => {
    const { user } = await setup(overview(), [
      {
        method: "POST",
        url: CHANGE_URL,
        response: jsonResponse(
          {
            sucesso: false,
            mensagem: "Já existe um pagamento aguardando para esta contratação.",
            erros: [],
            codigo: "payment_pending",
            dados: paymentDetail(),
          },
          { status: 409 },
        ),
      },
      { method: "GET", url: PAYMENT_URL, response: jsonResponse(paymentDetail()) },
    ]);

    await user.click(screen.getByRole("button", { name: "Fazer upgrade para o plano Empresa, mensal" }));
    await user.click(within(await screen.findByRole("dialog")).getByRole("button", { name: "Continuar" }));
    const method = await screen.findByRole("dialog", { name: "Como você quer pagar?" });
    await user.click(within(method).getByRole("button", { name: "Continuar para pagamento" }));

    const dialog = await screen.findByRole("dialog", { name: "Pague com PIX" });
    expect(within(dialog).getByText("Já existe um pagamento aguardando para esta contratação.")).toBeInTheDocument();
    expect(await within(dialog).findByRole("button", { name: "Copiar código PIX" })).toBeInTheDocument();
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
      card: null,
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
      listPreviewRoute,
    ]);
    const user = userEvent.setup();
    const view = await renderRouteReady(<PlanPage />, {
      path: ROUTE_PATTERNS.planChange,
      initialEntry: paths.planChange({ plan: "business", period: "monthly", origin: QUERY_VALUES.originSignup }),
      extraRoutes: [{ path: ROUTE_PATTERNS.plan, element: <PlanPage /> }],
    });
    const dialog = await screen.findByRole("dialog", { name: "Contratar o plano Empresa" });
    return { api, user, view, dialog };
  };

  const toMethod = async (user: ReturnType<typeof userEvent.setup>, dialog: HTMLElement) => {
    await user.click(within(dialog).getByRole("button", { name: "Continuar" }));
    return screen.findByRole("dialog", { name: "Como você quer pagar?" });
  };

  const expectAtHome = async () => {
    await waitFor(() => expect(screen.getByTestId("location").textContent).toBe(paths.app()));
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
        response: codedErrorResponse(402, "O cartão foi recusado. Use outro cartão.", "payment_refused"),
      },
    ]);
    const method = await toMethod(user, dialog);
    await user.click(within(method).getByRole("radio", { name: /^Cartão de crédito/ }));
    await user.click(within(method).getByRole("button", { name: "Continuar para pagamento" }));

    const cardDialog = await screen.findByRole("dialog", { name: "Pague com cartão de crédito" });
    const form = within(cardDialog).getByRole("form", { name: "Cartão de crédito" });
    await fillCard(user, form);
    await user.click(within(form).getByRole("button", { name: PAY_BUTTON }));

    const alert = await within(form).findByRole("alert");
    expect(alert).toHaveTextContent("O cartão foi recusado. Use outro cartão.");
    expect(alert).toHaveTextContent("A empresa continua no plano Grátis. Tente outro cartão, outro meio ou pague depois.");
    expect(within(form).getByLabelText("Número do cartão")).toHaveValue("");
    expect(readPlanIntent()).not.toBeNull();

    await user.click(within(cardDialog).getByRole("button", { name: "Pagar depois" }));

    await expectAtHome();
    expect(readPlanIntent()?.deferredAt).toBeDefined();
    expectNoCardStored();
  }, 30_000);

  it("pagamento desligado com a contratação aberta pelo link: o modal confere sozinho e não segue para pagar", async () => {
    const { api, user, dialog } = await setupWelcome([
      {
        method: "GET",
        url: PLAN_URL,
        response: jsonResponse({ ...FREE_SANDBOX, paymentMode: "disabled", payments: paymentsCapability({ enabled: false }) }),
      },
    ]);

    const notice = within(dialog).getByText("Pagamento temporariamente indisponível.").closest("[role='note']");
    expect(notice).not.toBeNull();
    const next = within(dialog).getByRole("button", { name: "Continuar" });
    expect(next).toHaveAttribute("aria-disabled", "true");
    expect(next).toHaveAccessibleDescription("Pagamento temporariamente indisponível. Tente de novo mais tarde.");
    expect(await axeInAct(dialog)).toHaveNoViolations();
    await user.click(next);
    expect(screen.queryByRole("dialog", { name: "Como você quer pagar?" })).not.toBeInTheDocument();
    expect(api.requestsTo(PREVIEW_URL)).toHaveLength(0);
    expect(api.requestsTo(CHANGE_URL)).toHaveLength(0);
    // "Pagar depois" continua
    await user.click(within(dialog).getByRole("button", { name: "Pagar depois" }));
    await expectAtHome();
  });

  it("serviço de pagamento indisponível: nada foi cobrado e \"Pagar depois\" continua disponível", async () => {
    const { user, dialog } = await setupWelcome([
      {
        method: "POST",
        url: CHANGE_URL,
        response: codedErrorResponse(503, "Pagamento temporariamente indisponível. Tente de novo mais tarde.", "payment_unavailable"),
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
    await user.click(screen.getByRole("button", { name: "Alterar a forma de pagamento das renovações" }));
    let dialog = await screen.findByRole("dialog", { name: "Forma de pagamento das renovações" });
    expect(within(dialog).getByRole("radio", { name: /^Cartão de crédito/ })).toHaveTextContent(
      "Renovações cobradas automaticamente.",
    );
    await user.click(within(dialog).getByRole("radio", { name: /^Boleto/ }));
    await user.click(within(dialog).getByRole("button", { name: "Salvar" }));
    expect(await screen.findByText("Forma de pagamento alterada.")).toBeInTheDocument();
    // 008: o corpo é o bloco de pagamento
    expect(api.requestsTo("/api/companies/3/plan/payment-method", "PUT")[0]?.body).toEqual({ method: "boleto" });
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
    expect(api.requestsTo(CHANGE_URL, "POST")[0]?.body).toEqual({
      plan: "team",
      billingPeriod: "monthly",
      payment: { method: "pix" },
    });
  });

  it("\"Alterar\" para cartão: formulário \"Usar este cartão nas renovações\" envia o bloco do cartão (nada cobrado)", async () => {
    const { api, user } = await setup(overview(), [
      { method: "PUT", url: "/api/companies/3/plan/payment-method", response: emptyResponse() },
    ]);

    await user.click(screen.getByRole("button", { name: "Alterar a forma de pagamento das renovações" }));
    const dialog = await screen.findByRole("dialog", { name: "Forma de pagamento das renovações" });
    await user.click(within(dialog).getByRole("radio", { name: /^Cartão de crédito/ }));
    const form = within(dialog).getByRole("form", { name: "Cartão das renovações" });
    expect(within(form).getByText(/^Nada é cobrado agora\./)).toBeInTheDocument();
    await fillCard(user, form);
    await user.click(within(form).getByRole("button", { name: "Usar este cartão nas renovações" }));

    expect(await screen.findByText("Forma de pagamento alterada.")).toBeInTheDocument();
    const body = api.requestsTo("/api/companies/3/plan/payment-method", "PUT")[0]?.body as Record<string, unknown>;
    expect(body).toMatchObject({ method: "creditCard", creditCard: { number: TEST_CARD, expiryMonth: "12", expiryYear: "2030" } });
    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expectNoCardStored();
  }, 30_000);

  it("pagamento desligado: aviso no topo; \"Alterar\" e planos pagos ficam indisponíveis apontando para ele", async () => {
    const { user } = await setup(overview({ paymentMode: "disabled", payments: paymentsCapability({ enabled: false }) }));

    const notice = screen.getByRole("note");
    expect(notice).toHaveTextContent("Pagamento temporariamente indisponível. Tente de novo mais tarde.");
    const change = screen.getByRole("button", { name: "Alterar a forma de pagamento das renovações" });
    expect(change).toHaveAttribute("aria-disabled", "true");
    expect(change).toHaveAccessibleDescription("Pagamento temporariamente indisponível. Tente de novo mais tarde.");
    const upgrade = screen.getByRole("button", { name: "Fazer upgrade para o plano Empresa, mensal" });
    expect(upgrade).toHaveAttribute("aria-disabled", "true");
    expect(upgrade).toHaveAccessibleDescription("Pagamento temporariamente indisponível. Tente de novo mais tarde.");
    await user.click(upgrade);
    await user.click(change);
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    // Mensal → anual cobra agora: indisponível também
    await user.click(screen.getByRole("radio", { name: /^Anual/ }));
    const toYearly = screen.getByRole("button", { name: "Mudar o plano Equipe para anual" });
    expect(toYearly).toHaveAttribute("aria-disabled", "true");
    expect(toYearly).toHaveAccessibleDescription("Pagamento temporariamente indisponível. Tente de novo mais tarde.");
    // "Mudar para o Grátis" continua disponível
    expect(screen.getByRole("button", { name: "Mudar para o plano Grátis" })).not.toHaveAttribute("aria-disabled");
  });

  it("pagamento desligado (FR-028): downgrade para plano pago menor, Grátis e cancelar agendamento continuam", async () => {
    const business = {
      ...overview().subscription,
      plan: "business" as const,
      currentPeriodStart: "2026-11-10",
      currentPeriodEnd: "2026-12-10",
    };
    const off = { paymentMode: "disabled" as const, payments: paymentsCapability({ enabled: false }), limits: { maxTeams: 15, maxMembers: 100 } };
    const scheduled = overview({
      ...off,
      subscription: { ...business, scheduledChange: { plan: "team", billingPeriod: "monthly", effectiveAt: "2026-12-10" } },
    });
    const { api, user, view } = await setup(
      overview({ ...off, subscription: business }),
      [
        { method: "POST", url: CHANGE_URL, response: jsonResponse({ result: "scheduled", overview: scheduled }) },
        { method: "POST", url: "/api/companies/3/plan/scheduled-change/cancel", response: emptyResponse() },
      ],
      PROFILE,
      planSummary({ code: "business", name: "Empresa" }),
    );

    // Só o upgrade fica indisponível
    expect(screen.getByRole("button", { name: "Fazer upgrade para o plano Ilimitado, mensal" })).toHaveAttribute("aria-disabled", "true");
    const toFree = screen.getByRole("button", { name: "Mudar para o plano Grátis" });
    expect(toFree).not.toHaveAttribute("aria-disabled");
    const downgrade = screen.getByRole("button", { name: "Mudar para o plano Equipe, mensal" });
    expect(downgrade).not.toHaveAttribute("aria-disabled");
    expect(downgrade).not.toHaveAccessibleDescription();
    expect(await axeInAct(view.container)).toHaveNoViolations();

    // Downgrade agendado para o plano pago menor: confirma sem passo de pagamento
    await user.click(downgrade);
    const dialog = await screen.findByRole("dialog", { name: "Mudar para o plano Equipe" });
    expect(within(dialog).queryByRole("radiogroup", { name: "Forma de pagamento" })).not.toBeInTheDocument();
    await user.click(within(dialog).getByRole("button", { name: "Confirmar" }));
    expect(await screen.findByText("Mudança agendada para 10/12/2026.")).toBeInTheDocument();
    expect(api.requestsTo(CHANGE_URL, "POST")[0]?.body).toEqual({ plan: "team", billingPeriod: "monthly" });
    // Nenhuma prévia/cobrança pedida com o pagamento desligado
    expect(api.requestsTo(PREVIEW_URL)).toHaveLength(0);

    // Cancelar o agendamento também continua
    api.use({ method: "GET", url: PLAN_URL, response: jsonResponse(overview({ ...off, subscription: business })) });
    const cancel = await screen.findByRole("button", { name: "Cancelar mudança" });
    expect(cancel).not.toHaveAttribute("aria-disabled");
    await user.click(cancel);
    expect(await screen.findByText("Mudança cancelada.")).toBeInTheDocument();
    expect(api.requestsTo("/api/companies/3/plan/scheduled-change/cancel", "POST")).toHaveLength(1);
  });

  it("pagamento desligado: \"Pagar\" de uma renovação no cartão abre a forma de pagamento desabilitada, sem formulário", async () => {
    const renewal = paymentInfo({ kind: "renewal", plan: "team", amountCents: 3990, method: "creditCard", dueDate: "2026-12-10", status: "overdue" });
    const { user, view } = await setup(
      overview({
        paymentMode: "disabled",
        payments: paymentsCapability({ enabled: false }),
        pendingPayment: renewal,
        subscription: { ...overview().subscription, paymentMethod: "creditCard", card: { brand: "VISA", last4: "4242" } },
      }),
    );

    // Na página, "Pagar" fica indisponível apontando para o aviso
    const pay = screen.getAllByRole("button", { name: /^Pagar/ }).find((button) => button.getAttribute("aria-disabled") === "true");
    expect(pay).toBeDefined();
    expect(pay).toHaveAccessibleDescription(/Pagamento temporariamente indisponível/);
    await user.click(pay as HTMLElement);
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    // "Cancelar" não existe em renovação; "Mudar para o Grátis" continua
    expect(screen.getByRole("button", { name: "Mudar para o plano Grátis" })).not.toHaveAttribute("aria-disabled");
    expect(await axeInAct(view.container)).toHaveNoViolations();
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
  it("seção recolhível carrega a lista ao abrir, com situação em texto e \"Pagar\" (sem fatura externa)", async () => {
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
      paymentInfo({ paymentId: 40, kind: "change", status: "canceled", method: "boleto" }),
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
    // PIX em aberto: as instruções já existem — "Ver PIX" (ver não cobra nada)
    expect(
      within(rows[0] as HTMLElement).getByRole("button", { name: /^Ver PIX de R\$\s39,90, vence em 10\/12\/2026$/ }),
    ).toHaveTextContent("Ver PIX");
    expect(within(rows[1] as HTMLElement).getByText("Paga em 10/11/2026 · PIX")).toBeInTheDocument();
    // 008: nenhuma cobrança leva a página externa
    expect(within(rows[1] as HTMLElement).queryByRole("link")).not.toBeInTheDocument();
    expect(within(rows[2] as HTMLElement).getByText("Troca de plano · Empresa mensal")).toBeInTheDocument();
    expect(within(rows[2] as HTMLElement).getByText("Cancelada · Boleto")).toBeInTheDocument();
    expect(within(rows[2] as HTMLElement).queryByRole("link")).not.toBeInTheDocument();
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("situações da 008: em revisão, expirada × vencida, cartão com final, crédito e ações por canPay/canCancel", async () => {
    const payments = [
      paymentInfo({ paymentId: 50, kind: "change", status: "review", method: "creditCard", card: { brand: "VISA", last4: "4242" }, dueDate: "2026-12-09" }),
      paymentInfo({ paymentId: 51, kind: "change", status: "overdue", method: "pix", dueDate: "2026-12-05", canPay: false, canCancel: false }),
      paymentInfo({ paymentId: 52, kind: "renewal", plan: "team", amountCents: 3990, status: "overdue", method: "boleto", dueDate: "2026-12-05" }),
      paymentInfo({
        paymentId: 53,
        kind: "change",
        status: "confirmed",
        listAmountCents: 9990,
        prorationCreditCents: 2128,
        amountCents: 7862,
        confirmedAt: "2026-12-08T15:00:00Z",
      }),
      paymentInfo({ paymentId: 54, kind: "change", status: "pending", method: "boleto", dueDate: "2026-12-13" }),
    ];
    const { api, user, view } = await setup(overview(), [
      { method: "GET", url: "/api/companies/3/payments", response: jsonResponse(payments) },
      { method: "POST", url: "/api/companies/3/payments/54/cancel", response: emptyResponse() },
    ]);

    await user.click(screen.getByRole("button", { name: "Cobranças" }));
    const list = await screen.findByRole("list", { name: "Cobranças" });
    const [review, expired, overdue, credited, boleto] = within(list).getAllByRole("listitem") as HTMLElement[];

    // Em revisão (texto + ícone, nunca só cor); cartão "•••• 4242" lido "final 4242"
    expect(within(review as HTMLElement).getByText("Em revisão")).toBeInTheDocument();
    expect(review).toHaveTextContent(/09\/12\/2026 · Cartão\s*\S+\s*final\s*4242/);
    expect(within(review as HTMLElement).queryByRole("button")).not.toBeInTheDocument();
    // Tentativa expirada × renovação vencida
    expect(within(expired as HTMLElement).getByText("Expirada")).toBeInTheDocument();
    expect(within(expired as HTMLElement).getByText("Expirada em 05/12/2026 · PIX")).toBeInTheDocument();
    expect(within(expired as HTMLElement).queryByRole("button")).not.toBeInTheDocument();
    expect(within(overdue as HTMLElement).getByText("Vencida")).toBeInTheDocument();
    expect(within(overdue as HTMLElement).getByText("Venceu em 05/12/2026 · Boleto")).toBeInTheDocument();
    expect(within(overdue as HTMLElement).getByRole("button", { name: /^Pagar R\$\s39,90, venceu em 05\/12\/2026$/ })).toBeInTheDocument();
    // Renovação não se cancela (canCancel = false)
    expect(within(overdue as HTMLElement).queryByRole("button", { name: /^Cancelar/ })).not.toBeInTheDocument();
    // Crédito proporcional: "R$ 99,90 − R$ 21,28 de crédito" ("menos" para o leitor de tela)
    expect(credited).toHaveTextContent(/R\$\s99,90\s−\s+menos\s+R\$\s21,28 de crédito/);
    expect(credited).toHaveTextContent(/R\$\s78,62/);
    expect(await axeInAct(view.container)).toHaveNoViolations();

    // "Cancelar" (canCancel) pede confirmação e cancela
    await user.click(within(boleto as HTMLElement).getByRole("button", { name: /^Cancelar a cobrança de R\$\s99,90$/ }));
    const confirm = await screen.findByRole("dialog", { name: "Cancelar a cobrança de Empresa mensal?" });
    await user.click(within(confirm).getByRole("button", { name: "Cancelar cobrança" }));
    expect(await screen.findByText("Cobrança cancelada.")).toBeInTheDocument();
    expect(api.requestsTo("/api/companies/3/payments/54/cancel", "POST")).toHaveLength(1);
  });

  it("pagamento desligado: \"Pagar\" da lista indisponível com o motivo; \"Ver boleto\" e \"Cancelar\" continuam", async () => {
    const payments = [
      paymentInfo({ paymentId: 52, kind: "renewal", plan: "team", amountCents: 3990, status: "overdue", method: "boleto", dueDate: "2026-12-05" }),
      paymentInfo({ paymentId: 54, kind: "change", status: "pending", method: "boleto", dueDate: "2026-12-13" }),
    ];
    const { user } = await setup(overview({ paymentMode: "disabled", payments: paymentsCapability({ enabled: false }) }), [
      { method: "GET", url: "/api/companies/3/payments", response: jsonResponse(payments) },
    ]);

    await user.click(screen.getByRole("button", { name: "Cobranças" }));
    const list = await screen.findByRole("list", { name: "Cobranças" });
    const [overdue, pending] = within(list).getAllByRole("listitem") as HTMLElement[];
    const pay = within(overdue as HTMLElement).getByRole("button", { name: /^Pagar R\$\s39,90/ });
    expect(pay).toHaveAttribute("aria-disabled", "true");
    expect(pay).toHaveAccessibleDescription("Pagamento temporariamente indisponível. Tente de novo mais tarde.");
    await user.click(pay);
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    expect(within(pending as HTMLElement).getByRole("button", { name: /^Ver boleto/ })).not.toHaveAttribute("aria-disabled");
    expect(within(pending as HTMLElement).getByRole("button", { name: /^Cancelar a cobrança/ })).not.toHaveAttribute("aria-disabled");
  });
});
