import { render, screen } from "@testing-library/react";
import { axe } from "vitest-axe";
import { PaymentMethodPicker } from "../PaymentMethodPicker";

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
