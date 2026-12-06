import { act, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { PaymentInstructions } from "../PaymentInstructions";
import { ConnectivityProvider } from "../../Contexts/ConnectivityContext";
import { paymentDetail } from "../../test/fixtures";
import { axeInAct } from "../../test/renderWithProviders";
import { assignExternalUrl } from "../../utils/externalNavigation";
import { PAYMENT_RETURN_STORAGE_KEY, readPaymentReturn } from "../../utils/paymentReturn";
import type { PaymentReturnOrigin } from "../../utils/paymentReturn";

// O jsdom não navega: a saída para o Asaas (`location.assign`) é simulada
vi.mock("../../utils/externalNavigation", () => ({ assignExternalUrl: vi.fn() }));

const INVOICE_URL = "https://sandbox.asaas.com/i/abc123";
const DIALOG_NAME = "Pagar no ambiente seguro do Asaas";

const setup = (origin: PaymentReturnOrigin = "signup") => {
  const user = userEvent.setup();
  const payment = paymentDetail({ method: "creditCard", kind: "contract", billingPeriod: "yearly", amountCents: 95900 });
  render(
    <ConnectivityProvider>
      <PaymentInstructions payment={payment} planLabel="Empresa anual" origin={origin} companyId={3} />
    </ConnectivityProvider>,
  );
  return { user, pay: screen.getByRole("button", { name: "Pagar com cartão" }) };
};

describe("CardRedirectModal — aviso antes de sair para o Asaas (§18.2)", () => {
  beforeEach(() => {
    vi.mocked(assignExternalUrl).mockClear();
  });

  it("abre com título, descrição e lista; foco inicial em \"Ir para o pagamento seguro\"; sem violações", async () => {
    const { user, pay } = setup();

    await user.click(pay);

    const dialog = await screen.findByRole("dialog", { name: DIALOG_NAME });
    expect(dialog).toHaveAccessibleDescription(/Você vai sair do Pontua por alguns instantes para pagar R\$\s959,00 \(Empresa anual\)\./);
    const items = within(dialog).getAllByRole("listitem");
    expect(items.map((item) => item.textContent)).toEqual([
      "Você vai digitar o cartão no ambiente seguro do Asaas.",
      "O Pontua não vê nem guarda os dados do cartão.",
      "Ao concluir, você volta automaticamente ao Pontua.",
    ]);
    expect(within(dialog).getByText("Se desistir, use o botão voltar do navegador. A cobrança continua em aberto.")).toBeInTheDocument();
    const confirm = within(dialog).getByRole("button", { name: "Ir para o pagamento seguro" });
    await waitFor(() => expect(confirm).toHaveFocus());
    expect(await axeInAct(dialog)).toHaveNoViolations();
  });

  it("\"Voltar\" fecha sem gravar nada e devolve o foco a \"Pagar com cartão\"", async () => {
    const { user, pay } = setup();

    await user.click(pay);
    const dialog = await screen.findByRole("dialog", { name: DIALOG_NAME });
    await user.click(within(dialog).getByRole("button", { name: "Voltar" }));

    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    await waitFor(() => expect(pay).toHaveFocus());
    expect(localStorage.getItem(PAYMENT_RETURN_STORAGE_KEY)).toBeNull();
    expect(assignExternalUrl).not.toHaveBeenCalled();
  });

  it("confirmar grava o registro de retorno, mostra \"Abrindo o Asaas…\" e sai na mesma aba", async () => {
    const { user, pay } = setup("signup");

    await user.click(pay);
    const dialog = await screen.findByRole("dialog", { name: DIALOG_NAME });
    await user.click(within(dialog).getByRole("button", { name: "Ir para o pagamento seguro" }));

    expect(assignExternalUrl).toHaveBeenCalledWith(INVOICE_URL);
    expect(readPaymentReturn()).toEqual({
      paymentId: 41,
      companyId: 3,
      origin: "signup",
      planCode: "business",
      billingPeriod: "yearly",
      createdAt: expect.any(String) as string,
    });
    // Carregando: "Abrindo o Asaas…" com `aria-busy`; "Voltar" e "Fechar" desabilitados
    const busy = await within(dialog).findByRole("button", { name: "Abrindo o Asaas…" });
    expect(busy).toHaveAttribute("aria-busy", "true");
    expect(within(dialog).getByRole("button", { name: "Voltar" })).toBeDisabled();
    expect(within(dialog).getByRole("button", { name: "Fechar" })).toBeDisabled();
    await user.keyboard("{Escape}");
    expect(screen.getByRole("dialog", { name: DIALOG_NAME })).toBeInTheDocument();
  });

  it("voltando pelo bfcache (`pageshow` persistido): fecha o diálogo e mantém o registro", async () => {
    const { user, pay } = setup("plan");

    await user.click(pay);
    const dialog = await screen.findByRole("dialog", { name: DIALOG_NAME });
    await user.click(within(dialog).getByRole("button", { name: "Ir para o pagamento seguro" }));
    await within(dialog).findByRole("button", { name: "Abrindo o Asaas…" });

    await act(async () => {
      const event = new Event("pageshow") as PageTransitionEvent;
      Object.defineProperty(event, "persisted", { value: true });
      window.dispatchEvent(event);
    });

    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(readPaymentReturn()?.origin).toBe("plan");
    // De novo: abre sem o carregando
    await user.click(pay);
    const again = await screen.findByRole("dialog", { name: DIALOG_NAME });
    expect(within(again).getByRole("button", { name: "Ir para o pagamento seguro" })).not.toHaveAttribute("aria-busy");
  });

  it("sem conexão: \"Pagar com cartão\" fica `aria-disabled` com o motivo e não abre o aviso", async () => {
    vi.spyOn(navigator, "onLine", "get").mockReturnValue(false);
    const { user, pay } = setup();

    expect(pay).toHaveAttribute("aria-disabled", "true");
    expect(pay).toHaveAccessibleDescription("Disponível com conexão");
    await user.click(pay);
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
  });
});
