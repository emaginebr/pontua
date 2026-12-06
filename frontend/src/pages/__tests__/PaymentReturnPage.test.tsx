import { screen, waitFor } from "@testing-library/react";
import PaymentReturnPage from "../PaymentReturnPage";
import { errorResponse, jsonResponse, mockFetch } from "../../test/fetchMock";
import type { MockRoute } from "../../test/fetchMock";
import { paymentDetail } from "../../test/fixtures";
import { TEST_USER, axeInAct, renderRouteReady, seedSession } from "../../test/renderWithProviders";
import { PLAN_STEP_USER, StateProbe, companyRoutes, newCompanyOverview } from "../../test/signupFixtures";
import { PAYMENT_RETURN_TIMING } from "../../hooks/usePaymentReturnCheck";
import type { UserInfo } from "../../types/auth";
import type { PaymentStatus } from "../../types/payment";
import { PAYMENT_RETURN_STORAGE_KEY, savePaymentReturn } from "../../utils/paymentReturn";
import type { PaymentReturnOrigin } from "../../utils/paymentReturn";

const PAYMENT_URL = "/api/companies/3/payments/41";
const PLAN_URL = "/api/companies/3/plan";
const DEFAULT_TIMING = { ...PAYMENT_RETURN_TIMING };

const cardPayment = (status: PaymentStatus) =>
  jsonResponse(paymentDetail({ method: "creditCard", kind: "contract", status }));

/** Grava o registro da §18.3 (como o `CardRedirectModal` ao confirmar). */
const saveRecord = (origin: PaymentReturnOrigin) =>
  savePaymentReturn({ paymentId: 41, companyId: 3, origin, planCode: "business", billingPeriod: "monthly" });

const setup = async (user: UserInfo, routes: MockRoute[] = []) => {
  seedSession(user);
  const api = mockFetch([
    ...routes,
    ...companyRoutes(),
    { method: "GET", url: PLAN_URL, response: jsonResponse(newCompanyOverview()) },
  ]);
  const view = await renderRouteReady(<PaymentReturnPage />, {
    path: "/pagamento/retorno",
    extraRoutes: [
      { path: "/cadastro/concluir", element: <StateProbe label="Passo 6" /> },
      { path: "/empresa/plano", element: <StateProbe label="Plano" /> },
    ],
  });
  return { api, view };
};

describe("PaymentReturnPage — volta do Asaas depois do cartão (§18.4)", () => {
  beforeEach(() => {
    // Espera encurtada: consulta a cada 20 ms, "falta pouco" aos 40 ms, teto de 300 ms
    Object.assign(PAYMENT_RETURN_TIMING, { intervalMs: 20, slowMs: 40, limitMs: 300 });
  });

  afterEach(() => {
    Object.assign(PAYMENT_RETURN_TIMING, DEFAULT_TIMING);
  });

  it("conferindo: foco no h1, região viva já com o texto inicial, sem botões e sem violações", async () => {
    Object.assign(PAYMENT_RETURN_TIMING, DEFAULT_TIMING);
    saveRecord("signup");
    const { view } = await setup(PLAN_STEP_USER, [{ method: "GET", url: PAYMENT_URL, response: cardPayment("pending") }]);

    const heading = await screen.findByRole("heading", { level: 1, name: "Confirmando seu pagamento…" });
    await waitFor(() => expect(heading).toHaveFocus());
    expect(screen.getByText(/Estamos conferindo com o Asaas se o pagamento de/)).toHaveTextContent(
      "Estamos conferindo com o Asaas se o pagamento de Empresa mensal foi aprovado.",
    );
    const live = screen.getByText("Isso leva só alguns segundos. Não feche esta tela.");
    expect(live).toHaveAttribute("role", "status");
    expect(live).toHaveAttribute("aria-live", "polite");
    expect(live).toHaveAttribute("aria-atomic", "true");
    expect(screen.queryByRole("button", { name: /Tentar|Ver meu plano|Continuar/ })).not.toBeInTheDocument();
    // Assistente: moldura do cadastro no passo 5
    expect(screen.getByText("Passo 5 de 6")).toBeInTheDocument();
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("assistente, confirmado: segue para o passo 6 com o selo Confirmado e apaga o registro", async () => {
    saveRecord("signup");
    const { api } = await setup(PLAN_STEP_USER, [{ method: "GET", url: PAYMENT_URL, response: cardPayment("confirmed") }]);

    expect(
      await screen.findByText('Passo 6 {"payment":"confirmed","plan":"business","period":"monthly","card":true}'),
    ).toBeInTheDocument();
    expect(api.requestsTo(PAYMENT_URL, "GET").length).toBeGreaterThan(0);
    expect(localStorage.getItem(PAYMENT_RETURN_STORAGE_KEY)).toBeNull();
  });

  it("assistente, ainda pendente depois do teto: segue para o passo 6 aguardando, troca o texto uma vez", async () => {
    saveRecord("signup");
    await setup(PLAN_STEP_USER, [{ method: "GET", url: PAYMENT_URL, response: cardPayment("pending") }]);

    expect(await screen.findByText("Ainda estamos conferindo. Falta pouco.")).toBeInTheDocument();
    expect(
      await screen.findByText('Passo 6 {"payment":"waiting","plan":"business","period":"monthly","card":true}'),
    ).toBeInTheDocument();
    expect(localStorage.getItem(PAYMENT_RETURN_STORAGE_KEY)).toBeNull();
  });

  it("erro do servidor em todas as consultas também termina em aguardando", async () => {
    saveRecord("signup");
    await setup(PLAN_STEP_USER, [{ method: "GET", url: PAYMENT_URL, response: errorResponse(500, "Erro interno.") }]);

    expect(
      await screen.findByText('Passo 6 {"payment":"waiting","plan":"business","period":"monthly","card":true}'),
    ).toBeInTheDocument();
  });

  it("troca de plano, confirmado: toast de sucesso, recarrega o plano e vai para /empresa/plano", async () => {
    saveRecord("plan");
    const { api } = await setup(TEST_USER, [{ method: "GET", url: PAYMENT_URL, response: cardPayment("confirmed") }]);

    expect(await screen.findByText('Plano {"focusMyPlan":true}')).toBeInTheDocument();
    expect(await screen.findByText("Pagamento confirmado.")).toBeInTheDocument();
    expect(screen.getByText("Plano alterado para Empresa.")).toBeInTheDocument();
    await waitFor(() => expect(api.requestsTo(PLAN_URL, "GET").length).toBeGreaterThan(0));
    expect(localStorage.getItem(PAYMENT_RETURN_STORAGE_KEY)).toBeNull();
  });

  it("troca de plano, ainda pendente: toast de aviso e vai para /empresa/plano", async () => {
    saveRecord("plan");
    await setup(TEST_USER, [{ method: "GET", url: PAYMENT_URL, response: cardPayment("pending") }]);

    expect(await screen.findByText('Plano {"focusMyPlan":true}')).toBeInTheDocument();
    expect(await screen.findByText("Ainda não recebemos a confirmação do pagamento.")).toBeInTheDocument();
    expect(
      screen.getByText("O plano muda assim que o Asaas confirmar. Acompanhe em Cobrança pendente."),
    ).toBeInTheDocument();
  });

  it("recusado (assistente): estado C com \"Tentar de novo\" e \"Pagar depois\", foco no h1, sem violações", async () => {
    saveRecord("signup");
    const { view } = await setup(PLAN_STEP_USER, [{ method: "GET", url: PAYMENT_URL, response: cardPayment("declined") }]);

    const heading = await screen.findByRole("heading", { level: 1, name: "O pagamento não foi aprovado" });
    await waitFor(() => expect(heading).toHaveFocus());
    expect(
      screen.getByText("O Asaas não aprovou o pagamento com este cartão. A empresa continua no plano Grátis."),
    ).toBeInTheDocument();
    expect(screen.getByText("Confira os dados do cartão ou escolha PIX ou boleto.")).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Tentar de novo" })).toHaveAttribute(
      "href",
      "/cadastro/pagamento?plano=business&periodo=mensal",
    );
    expect(screen.getByRole("link", { name: "Pagar depois" })).toHaveAttribute("href", "/cadastro/concluir");
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
    expect(localStorage.getItem(PAYMENT_RETURN_STORAGE_KEY)).toBeNull();
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("cancelada (troca de plano): estado D com \"Tentar de novo\" para /empresa/plano", async () => {
    saveRecord("plan");
    await setup(TEST_USER, [{ method: "GET", url: PAYMENT_URL, response: cardPayment("canceled") }]);

    expect(await screen.findByRole("heading", { level: 1, name: "Esta cobrança não vale mais" })).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Tentar de novo" })).toHaveAttribute("href", "/empresa/plano");
    expect(screen.queryByRole("link", { name: "Pagar depois" })).not.toBeInTheDocument();
  });

  it("sem registro: estado E (sem informação) com \"Ver meu plano\" e sem consultar a API, sem violações", async () => {
    const { api, view } = await setup(TEST_USER);

    const heading = await screen.findByRole("heading", { level: 1, name: "Não encontramos este pagamento" });
    await waitFor(() => expect(heading).toHaveFocus());
    expect(screen.getByText("O Asaas também envia o comprovante para o email de cobrança.")).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Ver meu plano" })).toHaveAttribute("href", "/empresa/plano");
    expect(api.requestsTo(PAYMENT_URL)).toHaveLength(0);
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("registro vencido (mais de 2 h) também é \"sem informação\"", async () => {
    savePaymentReturn(
      { paymentId: 41, companyId: 3, origin: "plan", planCode: "business", billingPeriod: "monthly" },
      new Date(Date.now() - 3 * 60 * 60 * 1000),
    );
    await setup(TEST_USER);

    expect(await screen.findByRole("heading", { level: 1, name: "Não encontramos este pagamento" })).toBeInTheDocument();
    expect(localStorage.getItem(PAYMENT_RETURN_STORAGE_KEY)).toBeNull();
  });

  it("cobrança não encontrada (404): estado E", async () => {
    saveRecord("plan");
    await setup(TEST_USER, [
      { method: "GET", url: PAYMENT_URL, response: errorResponse(404, "Cobrança não encontrada.") },
    ]);

    expect(await screen.findByRole("heading", { level: 1, name: "Não encontramos este pagamento" })).toBeInTheDocument();
  });
});
