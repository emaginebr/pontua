import { act, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { axe } from "vitest-axe";
import { CreditCardForm, cardSubmitResultOf } from "../CreditCardForm";
import type { CreditCardFormProps, CreditCardSubmitResult } from "../CreditCardForm";
import { ConnectivityProvider } from "../../Contexts/ConnectivityContext";
import { ApiError } from "../../Services/apiClient";
import { savedCard } from "../../test/fixtures";
import type { PaymentInsertInfo } from "../../types/payment";

/** "Pagar R$ 99,90" (o Intl usa espaço inseparável depois do "R$"). */
const PAY_BUTTON = /^Pagar R\$\s99,90$/;

/** Número de teste (nunca real). */
const CARD_NUMBER = "4111111111111111";

const HOLDER_DEFAULTS = { name: "Padaria Sol Ltda", email: "financeiro@padariasol.com.br", documentMasked: "12.***.***/0001-**" };

const setup = (props: Partial<CreditCardFormProps> = {}) => {
  const onSubmit = vi.fn<(payment: PaymentInsertInfo) => Promise<CreditCardSubmitResult>>(async () => ({ status: "done" }));
  const user = userEvent.setup();
  const view = render(
    <ConnectivityProvider>
      <CreditCardForm
        amountCents={9990}
        caption="Empresa mensal · depois R$ 99,90 por mês no cartão"
        holderDefaults={HOLDER_DEFAULTS}
        savedCardEnabled
        onSubmit={onSubmit}
        footer={({ submit }) => submit}
        {...props}
      />
    </ConnectivityProvider>,
  );
  const form = screen.getByRole("form", { name: "Cartão de crédito" });
  const field = (label: string | RegExp) => within(form).getByLabelText(label) as HTMLInputElement;
  return { onSubmit, user, view, form, field };
};

const fill = async (user: ReturnType<typeof userEvent.setup>, field: (label: string | RegExp) => HTMLInputElement) => {
  await user.type(field("Número do cartão"), CARD_NUMBER);
  await user.type(field("Nome impresso no cartão"), "ANA SOUZA");
  await user.type(field("Validade"), "1230");
  await user.type(field("Código de segurança"), "123");
  await user.type(field("Telefone"), "11987654321");
  await user.type(field("CEP"), "01310100");
  await user.type(field("Número do endereço"), "100");
};

/** Nada do cartão no aparelho: storage, URL nem console. */
const expectNothingStored = () => {
  const stored = [
    ...Object.keys(localStorage).map((key) => `${key}=${localStorage.getItem(key) ?? ""}`),
    ...Object.keys(sessionStorage).map((key) => `${key}=${sessionStorage.getItem(key) ?? ""}`),
    window.location.href,
  ].join("|");
  expect(stored).not.toContain(CARD_NUMBER);
  expect(stored).not.toContain("4111 1111");
  expect(stored).not.toContain("ANA SOUZA");
};

describe("CreditCardForm (components.md §19.5, T020)", () => {
  it("campos com rótulo visível, autocomplete e teclado numérico corretos; sem violações", async () => {
    const { view, field, form } = setup({ savedCard: savedCard() });

    expect(field("Número do cartão")).toHaveAttribute("autocomplete", "cc-number");
    expect(field("Número do cartão")).toHaveAttribute("inputmode", "numeric");
    expect(field("Nome impresso no cartão")).toHaveAttribute("autocomplete", "cc-name");
    expect(field("Validade")).toHaveAttribute("autocomplete", "cc-exp");
    expect(field("Validade")).toHaveAttribute("inputmode", "numeric");
    expect(field("Código de segurança")).toHaveAttribute("autocomplete", "cc-csc");
    expect(field("Código de segurança")).toHaveAttribute("inputmode", "numeric");
    expect(field("CEP")).toHaveAttribute("autocomplete", "postal-code");
    expect(field("Telefone")).toHaveAttribute("autocomplete", "tel");
    expect(field("E-mail")).toHaveAttribute("autocomplete", "email");
    expect(form).toHaveAttribute("novalidate");
    // Titular pré-preenchido; CPF/CNPJ em branco usa o dos dados de cobrança
    expect(field("Nome do titular")).toHaveValue("Padaria Sol Ltda");
    expect(field("E-mail")).toHaveValue("financeiro@padariasol.com.br");
    expect(field(/^CPF ou CNPJ/)).toHaveValue("");
    expect(field(/^CPF ou CNPJ/)).toHaveAccessibleDescription(
      "Deixe em branco para usar o dos dados de cobrança: 12.***.***/0001-**.",
    );
    // "Salvar este cartão" desmarcado, avisando que substitui o salvo
    const save = within(form).getByRole("checkbox", { name: "Salvar este cartão para as próximas compras" });
    expect(save).not.toBeChecked();
    expect(save).toHaveAccessibleDescription(/^Este cartão vai substituir o Visa/);
    expect(within(form).getByRole("button", { name: PAY_BUTTON })).toHaveAttribute("type", "submit");
    expect(await axe(view.container)).toHaveNoViolations();
  });

  it("sem cartão salvo habilitado, a caixa \"Salvar este cartão\" não aparece", () => {
    const { form } = setup({ savedCardEnabled: false });

    expect(within(form).queryByRole("checkbox")).not.toBeInTheDocument();
  });

  it("validação local no envio: erros por campo, foco no primeiro inválido e nada enviado", async () => {
    const { user, form, field, onSubmit, view } = setup();

    await user.type(field("Número do cartão"), "4111111111111112");
    await user.type(field("Validade"), "0120");
    await user.click(within(form).getByRole("button", { name: PAY_BUTTON }));

    expect(onSubmit).not.toHaveBeenCalled();
    expect(field("Número do cartão")).toHaveAccessibleDescription(/Número do cartão inválido\./);
    expect(field("Número do cartão")).toHaveAttribute("aria-invalid", "true");
    expect(field("Nome impresso no cartão")).toHaveAccessibleDescription(/Informe o nome impresso no cartão\./);
    expect(field("Validade")).toHaveAccessibleDescription(/Validade do cartão vencida\./);
    expect(field("Código de segurança")).toHaveAccessibleDescription(/Código de segurança inválido\./);
    expect(field("CEP")).toHaveAccessibleDescription(/CEP inválido\./);
    expect(field("Telefone")).toHaveAccessibleDescription(/Telefone inválido\./);
    expect(field("Número do endereço")).toHaveAccessibleDescription(/Informe o número do endereço\./);
    // Titular em branco vale (dados de cobrança): CPF/CNPJ vazio não é erro
    expect(field(/^CPF ou CNPJ/)).not.toHaveAttribute("aria-invalid", "true");
    expect(field("Número do cartão")).toHaveFocus();
    expect(await axe(view.container)).toHaveNoViolations();

    // Corrigir tira o erro na hora
    await user.clear(field("Número do cartão"));
    await user.type(field("Número do cartão"), CARD_NUMBER);
    expect(field("Número do cartão")).not.toHaveAttribute("aria-invalid", "true");
  });

  it("valida no blur só depois de digitar", async () => {
    const { user, field } = setup();

    await user.click(field("CEP"));
    await user.tab();
    expect(field("CEP")).not.toHaveAttribute("aria-invalid", "true");

    await user.type(field("CEP"), "0131");
    await user.tab();
    expect(field("CEP")).toHaveAttribute("aria-invalid", "true");
    expect(field("CEP")).toHaveAccessibleDescription(/CEP inválido\./);
  });

  it("envia o bloco de pagamento; durante o envio o botão fica ocupado e os campos só leitura; depois limpa tudo", async () => {
    let resolve: (result: CreditCardSubmitResult) => void = () => undefined;
    const onSubmit = vi.fn(() => new Promise<CreditCardSubmitResult>((done) => (resolve = done)));
    const onBusyChange = vi.fn();
    const { user, form, field } = setup({ onSubmit, onBusyChange });
    await fill(user, field);
    expect(field("Número do cartão")).toHaveValue("4111 1111 1111 1111");
    expect(field("Validade")).toHaveValue("12/30");
    expect(field("CEP")).toHaveValue("01310-100");
    expect(field("Telefone")).toHaveValue("(11) 98765-4321");
    expect(within(form).getByText("Visa")).toBeInTheDocument();
    expect(field("Número do cartão")).toHaveAccessibleDescription(/Visa/);

    await user.click(within(form).getByRole("button", { name: PAY_BUTTON }));

    expect(onSubmit).toHaveBeenCalledTimes(1);
    expect(onSubmit).toHaveBeenCalledWith({
      method: "creditCard",
      creditCard: { holderName: "ANA SOUZA", number: CARD_NUMBER, expiryMonth: "12", expiryYear: "2030", ccv: "123" },
      creditCardHolder: {
        name: "Padaria Sol Ltda",
        email: "financeiro@padariasol.com.br",
        postalCode: "01310100",
        addressNumber: "100",
        phone: "11987654321",
      },
    });
    expect(onBusyChange).toHaveBeenLastCalledWith(true);
    const busy = within(form).getByRole("button", { name: "Pagando…" });
    expect(busy).toHaveAttribute("aria-busy", "true");
    expect(field("Número do cartão")).toHaveAttribute("readonly");
    await user.click(busy);
    expect(onSubmit).toHaveBeenCalledTimes(1);

    await act(async () => resolve({ status: "done" }));

    expect(onBusyChange).toHaveBeenLastCalledWith(false);
    expect(field("Número do cartão")).toHaveValue("");
    expect(field("Nome impresso no cartão")).toHaveValue("");
    expect(field("Validade")).toHaveValue("");
    expect(field("Código de segurança")).toHaveValue("");
    expect(field("CEP")).toHaveValue("");
    expectNothingStored();
  });

  it("CPF/CNPJ do titular preenchido vai no envio; nome e e-mail apagados ficam de fora", async () => {
    const { user, form, field, onSubmit } = setup();
    await fill(user, field);
    await user.clear(field("Nome do titular"));
    await user.clear(field("E-mail"));
    await user.type(field(/^CPF ou CNPJ/), "52998224725");
    expect(field(/^CPF ou CNPJ/)).toHaveValue("529.982.247-25");

    await user.click(within(form).getByRole("button", { name: PAY_BUTTON }));

    const holder = onSubmit.mock.calls[0]?.[0].creditCardHolder;
    expect(holder).toEqual({ cpfCnpj: "52998224725", postalCode: "01310100", addressNumber: "100", phone: "11987654321" });
  });

  it("marcar \"Salvar este cartão\" envia saveCard", async () => {
    const { user, form, field, onSubmit } = setup();
    await fill(user, field);
    await user.click(within(form).getByRole("checkbox", { name: "Salvar este cartão para as próximas compras" }));

    await user.click(within(form).getByRole("button", { name: PAY_BUTTON }));

    expect(onSubmit.mock.calls[0]?.[0]).toMatchObject({ saveCard: true });
  });

  it("recusado: aviso no topo, limpa número/validade/código, mantém o titular e foca o número", async () => {
    const onSubmit = vi.fn(async (): Promise<CreditCardSubmitResult> => ({
      status: "refused",
      message: "O cartão foi recusado. Use outro cartão.",
      detail: "Seu plano continua Equipe. Os dados do titular foram mantidos.",
    }));
    const { user, form, field, view } = setup({ onSubmit });
    await fill(user, field);

    await user.click(within(form).getByRole("button", { name: PAY_BUTTON }));

    const alert = await within(form).findByRole("alert");
    expect(alert).toHaveTextContent("O cartão foi recusado. Use outro cartão. Seu plano continua Equipe. Os dados do titular foram mantidos.");
    // O aviso vem antes dos campos
    expect(alert.compareDocumentPosition(field("Número do cartão")) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    expect(field("Número do cartão")).toHaveValue("");
    expect(field("Validade")).toHaveValue("");
    expect(field("Código de segurança")).toHaveValue("");
    expect(field("Nome impresso no cartão")).toHaveValue("ANA SOUZA");
    expect(field("CEP")).toHaveValue("01310-100");
    await waitFor(() => expect(field("Número do cartão")).toHaveFocus());
    expect(await axe(view.container)).toHaveNoViolations();
    expectNothingStored();
  });

  it("dados rejeitados (card_invalid): limpa só o código de segurança", async () => {
    const onSubmit = vi.fn(async (): Promise<CreditCardSubmitResult> =>
      cardSubmitResultOf(new ApiError(400, "Não foi possível processar o cartão. Confira os dados.", [], false, { codigo: "card_invalid" }), {
        currentPlan: "Equipe",
      }),
    );
    const { user, form, field } = setup({ onSubmit });
    await fill(user, field);

    await user.click(within(form).getByRole("button", { name: PAY_BUTTON }));

    expect(await within(form).findByRole("alert")).toHaveTextContent(
      "Não foi possível processar o cartão. Confira os dados. Nada foi cobrado. Digite o código de segurança de novo.",
    );
    expect(field("Número do cartão")).toHaveValue("4111 1111 1111 1111");
    expect(field("Código de segurança")).toHaveValue("");
  });

  it("indisponível (503): mantém os campos, aviso acima do rodapé e o botão vira \"Tentar de novo\"", async () => {
    const onSubmit = vi.fn(async (): Promise<CreditCardSubmitResult> =>
      cardSubmitResultOf(
        new ApiError(503, "Pagamento temporariamente indisponível. Tente de novo mais tarde.", [], false, {
          codigo: "payment_unavailable",
        }),
        { currentPlan: "Equipe" },
      ),
    );
    const { user, form, field } = setup({ onSubmit });
    await fill(user, field);

    await user.click(within(form).getByRole("button", { name: PAY_BUTTON }));

    expect(await within(form).findByRole("alert")).toHaveTextContent(
      "Pagamento temporariamente indisponível. Tente de novo mais tarde. Nada foi cobrado e seu plano não mudou.",
    );
    expect(field("Número do cartão")).toHaveValue("4111 1111 1111 1111");
    expect(field("Código de segurança")).toHaveValue("123");
    expect(within(form).getByRole("button", { name: "Tentar de novo" })).toBeInTheDocument();
  });

  it("erros por campo da API vão para os campos (`creditCardHolder.postalCode`)", async () => {
    const onSubmit = vi.fn(async (): Promise<CreditCardSubmitResult> =>
      cardSubmitResultOf(
        new ApiError(400, "Dados inválidos.", [{ campo: "creditCardHolder.postalCode", mensagem: "CEP inválido." }]),
        { currentPlan: "Equipe" },
      ),
    );
    const { user, form, field } = setup({ onSubmit });
    await fill(user, field);

    await user.click(within(form).getByRole("button", { name: PAY_BUTTON }));

    await waitFor(() => expect(field("CEP")).toHaveAttribute("aria-invalid", "true"));
    expect(field("CEP")).toHaveFocus();
  });

  it("desmontar descarta os dados digitados (montar de novo começa vazio)", async () => {
    const { user, field, view } = setup();
    await fill(user, field);
    view.unmount();

    const again = setup();
    expect(again.field("Número do cartão")).toHaveValue("");
    expect(again.field("Código de segurança")).toHaveValue("");
    expectNothingStored();
  });

  it("nada do cartão vai para o console", async () => {
    const spies = (["log", "info", "warn", "error", "debug"] as const).map((level) => vi.spyOn(console, level));
    const { user, form, field } = setup();
    await fill(user, field);
    await user.click(within(form).getByRole("button", { name: PAY_BUTTON }));

    for (const spy of spies) {
      const printed = JSON.stringify(spy.mock.calls);
      expect(printed).not.toContain(CARD_NUMBER);
      expect(printed).not.toContain("4111 1111");
      spy.mockRestore();
    }
  });

  it("troca do cartão das renovações: \"Usar este cartão nas renovações\" e aviso de que nada é cobrado", () => {
    render(
      <ConnectivityProvider>
        <CreditCardForm
          label="Cartão das renovações"
          holderDefaults={HOLDER_DEFAULTS}
          savedCardEnabled={false}
          onSubmit={vi.fn()}
          footer={({ submit }) => submit}
        />
      </ConnectivityProvider>,
    );
    const form = screen.getByRole("form", { name: "Cartão das renovações" });

    expect(within(form).getByRole("button", { name: "Usar este cartão nas renovações" })).toBeInTheDocument();
    expect(
      within(form).getByText(
        "Nada é cobrado agora. Vale a partir da próxima cobrança de renovação, inclusive a que estiver em aberto.",
      ),
    ).toBeInTheDocument();
  });
});
