import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { axe } from "vitest-axe";
import { METHOD_UNAVAILABLE_NOTICE_ID, PaymentMethodPicker } from "../PaymentMethodPicker";

/**
 * REVIEW T044, A-2: o `cn` do projeto não resolve conflitos — cada estado precisa de um conjunto
 * exclusivo de fundo/borda (a marcada com `bg-primary-soft`, nunca junto de `bg-surface`).
 */
describe("PaymentMethodPicker — classes por estado", () => {
  it("marcada: fundo primary-soft e borda primary, sem bg-surface; ícone sobre surface", async () => {
    const { container } = render(<PaymentMethodPicker value="pix" onChange={() => undefined} />);

    const pix = screen.getByRole("radio", { name: /^PIX/ });
    expect(pix).toHaveClass("bg-primary-soft", "border-primary", "border-2");
    expect(pix).not.toHaveClass("bg-surface");
    expect(pix.querySelector("[aria-hidden='true']")).toHaveClass("bg-surface");
    const boleto = screen.getByRole("radio", { name: /^Boleto/ });
    expect(boleto).toHaveClass("bg-surface", "border-border");
    expect(boleto).not.toHaveClass("bg-primary-soft");
    expect(await axe(container)).toHaveNoViolations();
  });

  it("desabilitado: a marcada mantém a aparência de selecionada; as outras ficam apagadas", () => {
    render(<PaymentMethodPicker value="pix" onChange={() => undefined} disabled />);

    const pix = screen.getByRole("radio", { name: /^PIX/ });
    expect(pix).toHaveClass("bg-primary-soft", "border-primary");
    expect(pix).not.toHaveClass("border-separator");
    const card = screen.getByRole("radio", { name: /^Cartão de crédito/ });
    expect(card).toHaveClass("border-separator", "text-muted");
    expect(card).not.toHaveClass("border-border");
  });
});

describe("PaymentMethodPicker — pagamento desligado (008, US5, §19.10)", () => {
  it("todas as opções desabilitadas, nenhuma marcada, com o motivo ligado ao grupo", async () => {
    const onChange = vi.fn();
    const user = userEvent.setup();
    const { container } = render(<PaymentMethodPicker value="pix" onChange={onChange} unavailable showFooter={false} />);

    const group = screen.getByRole("radiogroup", { name: "Forma de pagamento" });
    expect(group).toHaveAttribute("aria-disabled", "true");
    expect(group).toHaveAccessibleDescription("Pagamento temporariamente indisponível. Tente de novo mais tarde.");
    const radios = within(group).getAllByRole("radio");
    expect(radios).toHaveLength(3);
    for (const radio of radios) {
      expect(radio).toHaveAttribute("aria-disabled", "true");
      expect(radio).toHaveAttribute("aria-checked", "false");
      expect(radio).toHaveClass("cursor-not-allowed", "border-separator");
    }
    // Continua alcançável pelo teclado (o motivo é lido), mas nada muda
    expect(radios[0]).toHaveAttribute("tabindex", "0");
    await user.click(radios[1] as HTMLElement);
    radios[0]?.focus();
    await user.keyboard("{ArrowRight}");
    expect(onChange).not.toHaveBeenCalled();

    const note = screen.getByRole("note");
    expect(note).toHaveAttribute("id", METHOD_UNAVAILABLE_NOTICE_ID);
    expect(note).toHaveTextContent("Pagamento temporariamente indisponível. Tente de novo mais tarde.");
    expect(await axe(container)).toHaveNoViolations();
  });

  it("com cartão salvo, a opção de cartão cita a bandeira e o final (lido \"final\")", () => {
    render(
      <PaymentMethodPicker value="pix" onChange={() => undefined} savedCard={{ brand: "VISA", last4: "4242" }} showFooter={false} />,
    );

    expect(screen.getByRole("radio", { name: /^Cartão de crédito/ })).toHaveTextContent(/Visa.*final.*4242 salvo\./);
  });
});
