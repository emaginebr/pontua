import { act, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import StepPayment from "../StepPayment";
import { codedErrorResponse, jsonResponse, mockFetch } from "../../../test/fetchMock";
import type { MockRoute } from "../../../test/fetchMock";
import { PREVIEW_URL, paymentDetail, paymentInfo, paymentsCapability, planPreview } from "../../../test/fixtures";
import { axeInAct, renderRouteReady, seedSession } from "../../../test/renderWithProviders";
import { PLAN_STEP_USER, StateProbe, companyRoutes, newCompanyOverview } from "../../../test/signupFixtures";
import type { BillingProfileInfo } from "../../../types/billing";
import type { PlanOverview } from "../../../types/plan";
import { ROUTE_PATTERNS, paths } from "../../../routes/paths";

const PLAN_URL = "/api/companies/3/plan";
const CHANGE_URL = "/api/companies/3/plan/change";
const PROFILE_URL = "/api/companies/3/billing-profile";
const PAYMENT_URL = "/api/companies/3/payments/41";

const PROFILE: BillingProfileInfo = {
  name: "Padaria Sol Ltda",
  cpfCnpjMasked: "12.***.***/0001-**",
  personType: "company",
  email: "ana@ex.com",
  updatedAt: "2026-12-04",
};

const CONTRACT = paymentInfo({ kind: "contract" });

const setup = async (
  data: PlanOverview = newCompanyOverview(),
  routes: MockRoute[] = [],
  initialEntry = "/signup/payment?plan=business&period=monthly",
) => {
  seedSession(PLAN_STEP_USER);
  const api = mockFetch([
    ...routes,
    ...companyRoutes(),
    { method: "GET", url: PLAN_URL, response: jsonResponse(data) },
    { method: "GET", url: PREVIEW_URL, response: jsonResponse(planPreview()) },
  ]);
  const view = await renderRouteReady(<StepPayment />, {
    path: ROUTE_PATTERNS.signupPayment,
    initialEntry,
    extraRoutes: [
      { path: ROUTE_PATTERNS.signupPlan, element: <p>Passo 4</p> },
      { path: ROUTE_PATTERNS.signupDone, element: <StateProbe label="Passo 6" /> },
    ],
  });
  return { api, view, user: userEvent.setup() };
};

const pendingResult = (payment = CONTRACT) =>
  jsonResponse({ result: "pending", payment, overview: newCompanyOverview({ billingProfileComplete: true }) }, { status: 202 });

/** Volta para a aba: a espera consulta a cobrança na hora (sem esperar os 3 s). */
const returnToTab = async () => {
  await act(async () => {
    document.dispatchEvent(new Event("visibilitychange"));
  });
};

describe("StepPayment — passo 5 do assistente (§17.6)", () => {
  it("dados de cobrança → forma de pagamento → PIX aguardando → \"Continuar\" com pagamento pendente", async () => {
    const { api, user, view } = await setup(newCompanyOverview(), [
      { method: "PUT", url: PROFILE_URL, response: jsonResponse(PROFILE) },
      { method: "POST", url: CHANGE_URL, response: pendingResult() },
      { method: "GET", url: PAYMENT_URL, response: jsonResponse(paymentDetail({ kind: "contract" })) },
    ]);

    // Cabeçalho: plano escolhido, "Trocar plano" e o aviso do Grátis até a confirmação
    expect(screen.getByRole("heading", { level: 1, name: "Pagamento" })).toBeInTheDocument();
    expect(await screen.findByText("Empresa mensal")).toBeInTheDocument();
    expect(screen.getByText("R$ 99,90/mês")).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Trocar plano" })).toHaveAttribute(
      "href",
      "/signup/plan?plan=business&period=monthly",
    );
    expect(screen.getByText("Enquanto o pagamento não é confirmado, a empresa usa o plano Grátis.")).toBeInTheDocument();
    // Sem "Passo X de Y" interno: o stepper do assistente é o único contador
    expect(screen.queryByText(/Passo \d de 4/)).not.toBeInTheDocument();
    expect(screen.getByText("Passo 5 de 6")).toBeInTheDocument();

    // A. Dados de cobrança
    expect(await screen.findByRole("heading", { level: 2, name: "Dados de cobrança" })).toBeInTheDocument();
    expect(screen.getByLabelText("E-mail de cobrança")).toHaveValue("ana@ex.com");
    expect(screen.getByRole("button", { name: "Pagar depois" })).toBeInTheDocument();
    expect(await axeInAct(view.container)).toHaveNoViolations();
    await user.type(screen.getByLabelText("Nome ou razão social"), "Padaria Sol Ltda");
    await user.type(screen.getByLabelText("CPF ou CNPJ"), "12345678000195");
    await user.click(screen.getByRole("button", { name: "Continuar" }));

    // B. Forma de pagamento
    const methodTitle = await screen.findByRole("heading", { level: 2, name: "Como você quer pagar?" });
    await waitFor(() => expect(methodTitle).toHaveFocus());
    expect(screen.getByRole("radiogroup", { name: "Forma de pagamento" })).toBeInTheDocument();
    expect(await axeInAct(view.container)).toHaveNoViolations();
    await user.click(screen.getByRole("button", { name: "Continuar para pagamento" }));

    // C. PIX aguardando
    const pixTitle = await screen.findByRole("heading", { level: 2, name: "Pague com PIX" });
    await waitFor(() => expect(pixTitle).toHaveFocus());
    expect(api.requestsTo(CHANGE_URL, "POST")[0]?.body).toEqual({
      plan: "business",
      billingPeriod: "monthly",
      payment: { method: "pix" },
    });
    expect(await screen.findByRole("button", { name: "Copiar código PIX" })).toBeInTheDocument();
    expect(screen.getByText(/Esta tela se atualiza sozinha. Se preferir, continue/)).toBeInTheDocument();
    expect(screen.queryByRole("link", { name: "Trocar plano" })).not.toBeInTheDocument();
    expect(await axeInAct(view.container)).toHaveNoViolations();

    await user.click(screen.getByRole("button", { name: "Continuar" }));
    expect(
      await screen.findByText('Passo 6 {"payment":"waiting","plan":"business","period":"monthly"}'),
    ).toBeInTheDocument();
  });

  it("com dados de cobrança começa na forma de pagamento; \"Pagar depois\" conclui com pagamento adiado", async () => {
    const { api, user } = await setup(newCompanyOverview({ billingProfileComplete: true }));

    expect(await screen.findByRole("heading", { level: 2, name: "Como você quer pagar?" })).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Pagar depois" }));

    expect(
      await screen.findByText('Passo 6 {"payment":"deferred","plan":"business","period":"monthly"}'),
    ).toBeInTheDocument();
    expect(api.requestsTo(CHANGE_URL)).toHaveLength(0);
  });

  it("boleto: gera a cobrança e mostra a linha digitável e o PDF pela API", async () => {
    const payment = paymentInfo({ kind: "contract", method: "boleto" });
    const { api, user } = await setup(newCompanyOverview({ billingProfileComplete: true }), [
      { method: "POST", url: CHANGE_URL, response: pendingResult(payment) },
      { method: "GET", url: PAYMENT_URL, response: jsonResponse(paymentDetail({ kind: "contract", method: "boleto" })) },
    ]);

    await user.click(await screen.findByRole("radio", { name: /^Boleto/ }));
    await user.click(screen.getByRole("button", { name: "Continuar para pagamento" }));

    expect(await screen.findByRole("heading", { level: 2, name: "Pague com boleto" })).toBeInTheDocument();
    expect(api.requestsTo(CHANGE_URL, "POST")[0]?.body).toMatchObject({ payment: { method: "boleto" } });
    expect(await screen.findByRole("button", { name: "Copiar linha digitável" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Baixar boleto (PDF)" })).toBeInTheDocument();
  });

  it("cartão: formulário no próprio passo; aprovado na hora conclui com o cartão usado", async () => {
    const approved = paymentDetail({
      kind: "contract",
      method: "creditCard",
      status: "confirmed",
      card: { brand: "MASTERCARD", last4: "8829" },
      confirmedAt: "2026-12-10T13:00:00Z",
      pix: null,
    });
    const { api, user, view } = await setup(newCompanyOverview({ billingProfileComplete: true }), [
      { method: "GET", url: PROFILE_URL, response: jsonResponse(PROFILE) },
      {
        method: "POST",
        url: CHANGE_URL,
        response: jsonResponse({ result: "applied", payment: approved, overview: newCompanyOverview({ billingProfileComplete: true }) }),
      },
    ]);

    await user.click(await screen.findByRole("radio", { name: /^Cartão de crédito/ }));
    await user.click(screen.getByRole("button", { name: "Continuar para pagamento" }));

    expect(await screen.findByRole("heading", { level: 2, name: "Pague com cartão de crédito" })).toBeInTheDocument();
    expect(api.requestsTo(CHANGE_URL, "POST")).toHaveLength(0);
    const form = await screen.findByRole("form", { name: "Cartão de crédito" });
    expect(within(form).getByLabelText("Número do cartão")).toHaveAttribute("autocomplete", "cc-number");
    // Titular vem dos dados de cobrança
    expect(await within(form).findByDisplayValue("Padaria Sol Ltda")).toBeInTheDocument();
    await user.type(within(form).getByLabelText("Número do cartão"), "5162306219378829");
    await user.type(within(form).getByLabelText("Nome impresso no cartão"), "ANA SOUZA");
    await user.type(within(form).getByLabelText("Validade"), "0530");
    await user.type(within(form).getByLabelText("Código de segurança"), "318");
    await user.type(within(form).getByLabelText("Telefone"), "11987654321");
    await user.type(within(form).getByLabelText("CEP"), "01310100");
    await user.type(within(form).getByLabelText("Número do endereço"), "100");
    expect(await axeInAct(view.container)).toHaveNoViolations();
    await user.click(within(form).getByRole("button", { name: /^Pagar R\$\s99,90$/ }));

    const status = await screen.findByText("Padaria Sol já está no plano Empresa.", { exact: false });
    expect(status.closest("[role='status']")).toHaveTextContent(/R\$\s99,90 pago com Mastercard/);
    expect(api.requestsTo(CHANGE_URL, "POST")[0]?.body).toMatchObject({
      payment: { method: "creditCard", creditCard: { number: "5162306219378829", expiryMonth: "05", expiryYear: "2030" } },
    });
    expect(screen.queryByLabelText("Número do cartão")).not.toBeInTheDocument();
  }, 30_000);

  it("pagamento recusado (PIX/boleto): aviso com saída pelo Grátis e \"Tentar de novo\"", async () => {
    const { user, view } = await setup(newCompanyOverview({ billingProfileComplete: true }), [
      { method: "POST", url: CHANGE_URL, response: codedErrorResponse(402, "O pagamento foi recusado.", "payment_refused") },
    ]);

    await user.click(await screen.findByRole("button", { name: "Continuar para pagamento" }));

    const alert = await screen.findByRole("alert");
    expect(alert).toHaveTextContent("A empresa continua no plano Grátis. Tente outro cartão, outro meio ou pague depois.");
    expect(screen.getByRole("button", { name: "Tentar de novo" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Pagar depois" })).toBeInTheDocument();
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("serviço de pagamento indisponível (503): nada cobrado, dá para tentar de novo", async () => {
    const { user } = await setup(newCompanyOverview({ billingProfileComplete: true }), [
      {
        method: "POST",
        url: CHANGE_URL,
        response: codedErrorResponse(503, "Pagamento temporariamente indisponível. Tente de novo mais tarde.", "payment_unavailable"),
      },
    ]);

    await user.click(await screen.findByRole("button", { name: "Continuar para pagamento" }));

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "Nada foi cobrado. Você pode começar no plano Grátis e pagar depois.",
    );
    expect(screen.getByRole("button", { name: "Tentar de novo" })).toBeInTheDocument();
  });

  it("pagamento confirmado na espera: anuncia e \"Continuar\" recebe o foco", async () => {
    const { api, user } = await setup(newCompanyOverview({ billingProfileComplete: true }), [
      { method: "POST", url: CHANGE_URL, response: pendingResult() },
      { method: "GET", url: PAYMENT_URL, response: jsonResponse(paymentDetail({ kind: "contract" })) },
    ]);

    await user.click(await screen.findByRole("button", { name: "Continuar para pagamento" }));
    await screen.findByRole("heading", { level: 2, name: "Pague com PIX" });
    api.use({
      method: "GET",
      url: PAYMENT_URL,
      response: jsonResponse(paymentDetail({ kind: "contract", status: "confirmed", confirmedAt: "2026-12-04T13:00:00Z" })),
    });
    await returnToTab();

    const status = await screen.findByText("Padaria Sol já está no plano Empresa.", { exact: false });
    expect(within(status.closest("[role='status']") as HTMLElement).getByText("Pagamento confirmado.")).toBeInTheDocument();
    const next = screen.getByRole("button", { name: "Continuar" });
    await waitFor(() => expect(next).toHaveFocus());
    await user.click(next);
    expect(
      await screen.findByText('Passo 6 {"payment":"confirmed","plan":"business","period":"monthly"}'),
    ).toBeInTheDocument();
  });

  it("voltou à tela com a cobrança já gerada: abre direto nas instruções", async () => {
    await setup(newCompanyOverview({ billingProfileComplete: true, pendingPayment: CONTRACT }), [
      { method: "GET", url: PAYMENT_URL, response: jsonResponse(paymentDetail({ kind: "contract" })) },
    ], paths.signupPayment());

    expect(await screen.findByRole("heading", { level: 2, name: "Pague com PIX" })).toBeInTheDocument();
    // Cabeçalho do passo e legenda do valor no painel do PIX
    expect(screen.getAllByText("Empresa mensal").length).toBeGreaterThan(0);
  });

  it("pagamento desligado: formas desabilitadas com o motivo; \"Pagar depois\" continua", async () => {
    const { api, user, view } = await setup(
      newCompanyOverview({
        billingProfileComplete: true,
        paymentMode: "disabled",
        payments: paymentsCapability({ enabled: false }),
      }),
    );

    const group = await screen.findByRole("radiogroup", { name: "Forma de pagamento" });
    for (const radio of within(group).getAllByRole("radio")) {
      expect(radio).toHaveAttribute("aria-disabled", "true");
      expect(radio).toHaveAttribute("aria-checked", "false");
    }
    expect(document.getElementById("forma-pagamento-indisponivel")).toHaveTextContent(
      "Pagamento temporariamente indisponível. Tente de novo mais tarde.",
    );
    const toPayment = screen.getByRole("button", { name: "Continuar para pagamento" });
    expect(toPayment).toHaveAttribute("aria-disabled", "true");
    expect(toPayment.getAttribute("aria-describedby")).toContain("forma-pagamento-indisponivel");
    await user.click(toPayment);
    expect(api.requestsTo(CHANGE_URL)).toHaveLength(0);
    // Sem cobrança, sem prévia
    expect(api.requestsTo(PREVIEW_URL)).toHaveLength(0);
    expect(await axeInAct(view.container)).toHaveNoViolations();

    await user.click(screen.getByRole("button", { name: "Pagar depois" }));
    expect(
      await screen.findByText('Passo 6 {"payment":"deferred","plan":"business","period":"monthly"}'),
    ).toBeInTheDocument();
  });

  it("sem plano pago na URL nem cobrança: volta à escolha do plano", async () => {
    await setup(newCompanyOverview({ billingProfileComplete: true }), [], "/signup/payment?plan=gold");

    expect(await screen.findByText("Passo 4")).toBeInTheDocument();
  });
});
