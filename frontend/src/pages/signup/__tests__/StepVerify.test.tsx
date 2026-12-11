import { screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import StepVerify from "../StepVerify";
import { AUTH_STORAGE_KEY } from "../../../Services/authSession";
import { jsonResponse, mockFetch } from "../../../test/fetchMock";
import type { MockRoute } from "../../../test/fetchMock";
import { UNVERIFIED_USER, axeInAct, renderRouteReady, seedSession } from "../../../test/renderWithProviders";
import { COMPANY_STEP_USER } from "../../../test/signupFixtures";
import { ROUTE_PATTERNS, paths } from "../../../routes/paths";

const CONFIRM_URL = "/api/auth/email-verification/confirm";
const SEND_URL = "/api/auth/email-verification/send";
const EMAIL_URL = "/api/auth/email-verification/email";

/** Erro com `codigo` e extras (`attemptsLeft`, `retryAfterSeconds`) no envelope. */
const coded = (status: number, codigo: string, extras: Record<string, number> = {}) =>
  jsonResponse({ sucesso: false, mensagem: "Erro", erros: [], codigo, ...extras }, { status });

const setup = async (routes: MockRoute[] = [], state?: unknown) => {
  seedSession(UNVERIFIED_USER);
  const api = mockFetch([...routes, { method: "GET", url: "/api/companies", response: jsonResponse([]) }]);
  const view = await renderRouteReady(<StepVerify />, {
    path: ROUTE_PATTERNS.signupVerify,
    initialEntry: { pathname: paths.signupVerify(), state },
    extraRoutes: [{ path: ROUTE_PATTERNS.signupCompany, element: <p>Passo 3</p> }],
  });
  return { api, view, user: userEvent.setup() };
};

const codeField = () => screen.getByLabelText("Código de verificação");

describe("StepVerify — passo 2 do assistente (§17.3)", () => {
  it("campo único de 6 dígitos com foco, email completo e reenvio em contagem, sem violações", async () => {
    const { view } = await setup();

    expect(screen.getByRole("heading", { level: 1, name: "Confirme seu email" })).toBeInTheDocument();
    expect(screen.getByText("ana@ex.com").tagName).toBe("STRONG");
    const field = codeField();
    expect(field).toHaveAttribute("inputmode", "numeric");
    expect(field).toHaveAttribute("autocomplete", "one-time-code");
    expect(field).toHaveAttribute("maxlength", "6");
    expect(field).toHaveAccessibleDescription("O código vale por 15 minutos.");
    await waitFor(() => expect(field).toHaveFocus());
    const resend = screen.getByRole("button", { name: /^Reenviar código, disponível em \d+ segundos$/ });
    expect(resend).toHaveAttribute("aria-disabled", "true");
    expect(resend).toHaveTextContent(/Reenviar código em [01]:\d\d/);
    expect(screen.getByText("Passo 2 de 6")).toBeInTheDocument();
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("menos de 6 dígitos: pede os 6 dígitos, sem chamar a API", async () => {
    const { api, user } = await setup();

    await user.type(codeField(), "4829");
    await user.click(screen.getByRole("button", { name: "Confirmar código" }));

    expect(codeField()).toHaveAccessibleDescription("O código vale por 15 minutos. Digite os 6 dígitos do código.");
    expect(api.requestsTo(CONFIRM_URL)).toHaveLength(0);
  });

  it("aceita o código colado com espaço ou hífen (só os dígitos)", async () => {
    const { user } = await setup();

    codeField().focus();
    await user.paste("123 456");
    expect(codeField()).toHaveValue("123456");
    await user.clear(codeField());
    await user.paste("654-321");
    expect(codeField()).toHaveValue("654321");
  });

  it("código incorreto: mensagem com as tentativas restantes ligada ao campo, foco no campo", async () => {
    const { user, view } = await setup([
      { method: "POST", url: CONFIRM_URL, response: coded(400, "verification_code_invalid", { attemptsLeft: 2 }) },
    ]);

    await user.type(codeField(), "482931");
    await user.click(screen.getByRole("button", { name: "Confirmar código" }));

    await waitFor(() =>
      expect(codeField()).toHaveAccessibleDescription(
        "O código vale por 15 minutos. Código incorreto. Você tem mais 2 tentativas.",
      ),
    );
    expect(codeField()).toHaveAttribute("aria-invalid", "true");
    expect(codeField()).toHaveFocus();
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("última tentativa usa o singular", async () => {
    const { user } = await setup([
      { method: "POST", url: CONFIRM_URL, response: coded(400, "verification_code_invalid", { attemptsLeft: 1 }) },
    ]);

    await user.type(codeField(), "482931");
    await user.click(screen.getByRole("button", { name: "Confirmar código" }));

    expect(await screen.findByText("Código incorreto. Você tem mais 1 tentativa.")).toBeInTheDocument();
  });

  it("5 erros: confirmar fica indisponível com o motivo ligado; reenviar liberado depois", async () => {
    const { api, user } = await setup([{ method: "POST", url: CONFIRM_URL, response: coded(400, "verification_code_locked") }]);

    await user.type(codeField(), "111111");
    await user.click(screen.getByRole("button", { name: "Confirmar código" }));

    const confirm = await screen.findByRole("button", { name: "Confirmar código" });
    await waitFor(() => expect(confirm).toHaveAttribute("aria-disabled", "true"));
    expect(confirm).toHaveAccessibleDescription("Você errou o código 5 vezes. Peça um novo código para continuar.");
    await user.click(confirm);
    expect(api.requestsTo(CONFIRM_URL)).toHaveLength(1);
  });

  it("código certo: troca o token e segue para a empresa", async () => {
    const { api, user } = await setup([
      {
        method: "POST",
        url: CONFIRM_URL,
        response: jsonResponse({
          token: "jwt-validado",
          expiresAt: new Date(Date.now() + 3_600_000).toISOString(),
          isNewUser: false,
          user: COMPANY_STEP_USER,
        }),
      },
    ]);

    await user.type(codeField(), "482931");
    await user.click(screen.getByRole("button", { name: "Confirmar código" }));

    expect(await screen.findByText("Passo 3")).toBeInTheDocument();
    expect(api.requestsTo(CONFIRM_URL)[0]?.body).toEqual({ code: "482931" });
    expect(JSON.parse(localStorage.getItem(AUTH_STORAGE_KEY) ?? "{}")).toMatchObject({
      token: "jwt-validado",
      user: { emailVerified: true },
    });
  });

  it("falha de envio no cadastro (503): aviso com reenvio liberado; reenviado, anuncia e volta a contar", async () => {
    const { api, user, view } = await setup(
      [{ method: "POST", url: SEND_URL, response: jsonResponse({ resendAvailableInSeconds: 1, sentTo: "a***@ex.com" }, { status: 202 }) }],
      { sendFailed: true },
    );

    expect(screen.getByRole("alert")).toHaveTextContent(
      "Não foi possível enviar o código agora. Tente reenviar em instantes.",
    );
    const resend = screen.getByRole("button", { name: "Reenviar código" });
    expect(resend).not.toHaveAttribute("aria-disabled");
    expect(await axeInAct(view.container)).toHaveNoViolations();

    await user.click(resend);

    expect(await screen.findByText("Enviamos um novo código para ana@ex.com.")).toHaveAttribute("role", "status");
    expect(api.requestsTo(SEND_URL)).toHaveLength(1);
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
    // A liberação do reenvio é anunciada uma vez
    expect(await screen.findByText("Você já pode pedir um novo código.")).toHaveAttribute("role", "status");
    expect(screen.getByRole("button", { name: "Reenviar código" })).not.toHaveAttribute("aria-disabled");
  });

  it("reenvio com serviço de email fora (503 email_unavailable) mostra o aviso de falha", async () => {
    const { user } = await setup([{ method: "POST", url: SEND_URL, response: coded(503, "email_unavailable") }], {
      sendFailed: true,
    });

    await user.click(screen.getByRole("button", { name: "Reenviar código" }));

    await waitFor(() =>
      expect(screen.getByRole("alert")).toHaveTextContent("Não foi possível enviar o código agora."),
    );
  });

  it("limite por hora (429): aviso com os minutos e reenvio indisponível", async () => {
    const { user } = await setup(
      [{ method: "POST", url: SEND_URL, response: coded(429, "verification_hourly_limit", { retryAfterSeconds: 1500 }) }],
      { sendFailed: true },
    );

    await user.click(screen.getByRole("button", { name: "Reenviar código" }));

    expect(await screen.findByText("Você pediu muitos códigos.")).toBeInTheDocument();
    expect(screen.getByText("Tente de novo em 25 min.")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Alterar email" })).toHaveAttribute("aria-disabled", "true");
  });

  it("alterar email: foco no campo novo, código enviado ao novo endereço e email atualizado no topo", async () => {
    const { api, user, view } = await setup([
      { method: "PUT", url: EMAIL_URL, response: jsonResponse({ resendAvailableInSeconds: 60, sentTo: "n***@ex.com" }, { status: 202 }) },
    ]);

    await user.click(screen.getByRole("button", { name: "Alterar email" }));
    const field = screen.getByLabelText("Novo email");
    await waitFor(() => expect(field).toHaveFocus());
    expect(await axeInAct(view.container)).toHaveNoViolations();
    await user.type(field, "novo@ex.com");
    await user.click(screen.getByRole("button", { name: "Enviar código" }));

    expect(await screen.findByText("Enviamos um código para novo@ex.com.")).toHaveAttribute("role", "status");
    expect(api.requestsTo(EMAIL_URL)[0]?.body).toEqual({ email: "novo@ex.com" });
    expect(screen.getByText("novo@ex.com").tagName).toBe("STRONG");
    expect(screen.queryByLabelText("Novo email")).not.toBeInTheDocument();
    await waitFor(() => expect(codeField()).toHaveFocus());
  });

  it("alterar email para um já em uso (409): erro no campo", async () => {
    const { user } = await setup([{ method: "PUT", url: EMAIL_URL, response: coded(409, "email_in_use") }]);

    await user.click(screen.getByRole("button", { name: "Alterar email" }));
    await user.type(screen.getByLabelText("Novo email"), "bia@ex.com");
    await user.click(screen.getByRole("button", { name: "Enviar código" }));

    await waitFor(() =>
      expect(screen.getByLabelText("Novo email")).toHaveAccessibleDescription("Já existe uma conta com este email."),
    );
  });

  it("cancelar a troca devolve o foco ao \"Alterar email\"", async () => {
    const { user } = await setup();

    await user.click(screen.getByRole("button", { name: "Alterar email" }));
    await user.click(screen.getByRole("button", { name: "Cancelar" }));

    await waitFor(() => expect(screen.getByRole("button", { name: "Alterar email" })).toHaveFocus());
  });
});
