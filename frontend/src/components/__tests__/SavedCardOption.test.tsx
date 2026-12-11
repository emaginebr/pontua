import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { axe } from "vitest-axe";
import { CardCheckout } from "../CardCheckout";
import type { CardCheckoutProps } from "../CardCheckout";
import type { CreditCardSubmitResult } from "../CreditCardForm";
import { ConnectivityProvider } from "../../Contexts/ConnectivityContext";
import { savedCard } from "../../test/fixtures";
import type { PaymentInsertInfo } from "../../types/payment";

/** "Pagar R$ 99,90 com Visa final 4242" (os pontos ficam fora da leitura). */
const PAY_SAVED = /^Pagar R\$\s99,90 com Visa\s+final\s+4242$/;

const setup = (props: Partial<CardCheckoutProps> = {}) => {
  const onSubmit = vi.fn<(payment: PaymentInsertInfo) => Promise<CreditCardSubmitResult>>(async () => ({ status: "done" }));
  const onSavedCardUnavailable = vi.fn();
  const user = userEvent.setup();
  const view = render(
    <ConnectivityProvider>
      <CardCheckout
        amountCents={9990}
        caption="Empresa mensal · depois R$ 99,90 por mês no cartão"
        holderDefaults={{ name: "Padaria Sol Ltda", email: "financeiro@padariasol.com.br", documentMasked: null }}
        savedCard={savedCard()}
        savedCardEnabled
        onSavedCardUnavailable={onSavedCardUnavailable}
        onSubmit={onSubmit}
        footer={({ submit }) => submit}
        {...props}
      />
    </ConnectivityProvider>,
  );
  return { onSubmit, onSavedCardUnavailable, user, view };
};

describe("SavedCardOption / CardCheckout (008, US6, §19.4)", () => {
  it("cartão salvo vem selecionado; o botão paga sem digitar nada nem o código de segurança", async () => {
    const { onSubmit, user, view } = setup();

    const option = screen.getByRole("group", { name: "Cartão selecionado" });
    expect(option).toHaveTextContent("Visa");
    expect(option).toHaveTextContent("4242");
    expect(option).toHaveTextContent("Cartão salvo em 10/12/2026. Não precisa digitar nada.");
    expect(within(option).getByText("selecionado")).toHaveClass("sr-only");
    // Nenhum campo de cartão nem o formulário
    expect(screen.queryByRole("form", { name: "Cartão de crédito" })).not.toBeInTheDocument();
    expect(screen.queryByLabelText("Código de segurança")).not.toBeInTheDocument();
    expect(await axe(view.container)).toHaveNoViolations();

    await user.click(screen.getByRole("button", { name: PAY_SAVED }));
    expect(onSubmit).toHaveBeenCalledWith({ method: "creditCard", useSavedCard: true });
  });

  it("\"Usar outro cartão\" abre o formulário com o link de volta ao salvo", async () => {
    const { user } = setup();

    await user.click(screen.getByRole("button", { name: "Usar outro cartão" }));
    const form = screen.getByRole("form", { name: "Cartão de crédito" });
    expect(within(form).getByLabelText("Número do cartão")).toBeInTheDocument();
    await waitFor(() => expect(within(form).getByLabelText("Número do cartão")).toHaveFocus());

    await user.click(screen.getByRole("button", { name: /^Usar o Visa\s+final\s+4242 salvo$/ }));
    await waitFor(() => expect(screen.getByRole("button", { name: PAY_SAVED })).toHaveFocus());
  });

  it("recusa do cartão salvo abre o formulário com o aviso; o cartão continua salvo", async () => {
    const { onSubmit, onSavedCardUnavailable, user } = setup();
    onSubmit.mockResolvedValueOnce({
      status: "refused",
      message: "O cartão salvo foi recusado. Use outro cartão.",
      detail: "Seu plano continua Equipe.",
    });

    await user.click(screen.getByRole("button", { name: PAY_SAVED }));

    const form = await screen.findByRole("form", { name: "Cartão de crédito" });
    const alert = within(form).getByRole("alert");
    expect(alert).toHaveTextContent("O cartão salvo foi recusado. Use outro cartão.");
    expect(alert).toHaveTextContent("Seu plano continua Equipe.");
    expect(onSavedCardUnavailable).not.toHaveBeenCalled();
    // Ainda dá para voltar ao salvo
    expect(screen.getByRole("button", { name: /^Usar o Visa\s+final\s+4242 salvo$/ })).toBeInTheDocument();
  });

  it("saved_card_unavailable: avisa quem usa (recarrega) e abre o formulário sem o link de volta", async () => {
    const { onSubmit, onSavedCardUnavailable, user } = setup();
    onSubmit.mockResolvedValueOnce({
      status: "refused",
      message: "Não há cartão salvo. Use outro cartão.",
      savedCardUnavailable: true,
    });

    await user.click(screen.getByRole("button", { name: PAY_SAVED }));

    const form = await screen.findByRole("form", { name: "Cartão de crédito" });
    expect(within(form).getByRole("alert")).toHaveTextContent("Não há cartão salvo. Use outro cartão.");
    expect(onSavedCardUnavailable).toHaveBeenCalledTimes(1);
    expect(screen.queryByRole("button", { name: /^Usar o Visa/ })).not.toBeInTheDocument();
    expect(screen.queryByRole("group", { name: "Cartão selecionado" })).not.toBeInTheDocument();
  });

  it("serviço indisponível: aviso no próprio cartão salvo e o botão vira \"Tentar de novo\"", async () => {
    const { onSubmit, user } = setup();
    onSubmit.mockResolvedValueOnce({ status: "unavailable", message: "Pagamento temporariamente indisponível. Tente de novo mais tarde." });

    await user.click(screen.getByRole("button", { name: PAY_SAVED }));

    expect(await screen.findByRole("alert")).toHaveTextContent("Pagamento temporariamente indisponível.");
    expect(screen.getByRole("group", { name: "Cartão selecionado" })).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Tentar de novo" }));
    expect(onSubmit).toHaveBeenCalledTimes(2);
  });

  it("renovação (sem valor): \"Usar o Visa •••• 4242 nas renovações\"", () => {
    setup({ amountCents: undefined, caption: undefined, label: "Cartão das renovações" });

    expect(screen.getByRole("button", { name: /^Usar o Visa\s+final\s+4242 nas renovações$/ })).toBeInTheDocument();
    expect(screen.getByText(/^Nada é cobrado agora\./)).toBeInTheDocument();
  });

  it("sem cartão salvo (ou cartão salvo desligado): só o formulário", () => {
    setup({ savedCardEnabled: false });

    expect(screen.getByRole("form", { name: "Cartão de crédito" })).toBeInTheDocument();
    expect(screen.queryByRole("group", { name: "Cartão selecionado" })).not.toBeInTheDocument();
  });
});
