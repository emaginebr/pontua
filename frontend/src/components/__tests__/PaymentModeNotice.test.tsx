import { render, screen } from "@testing-library/react";
import { axe } from "vitest-axe";
import { PaymentModeNotice } from "../PaymentModeNotice";

describe("PaymentModeNotice (FR-021)", () => {
  it("sandbox: \"Ambiente de testes\" como nota, sem violações", async () => {
    const { container } = render(<PaymentModeNotice mode="sandbox" />);

    expect(screen.getByRole("note")).toHaveTextContent("Ambiente de testes: nenhuma cobrança real é feita.");
    expect(await axe(container)).toHaveNoViolations();
  });

  it("simulado: mantém o aviso da 004", () => {
    render(<PaymentModeNotice mode="simulated" />);

    expect(screen.getByRole("note")).toHaveTextContent("Pagamento simulado: nenhuma cobrança é feita.");
  });

  it("produção: nenhum aviso", () => {
    const { container } = render(<PaymentModeNotice mode="production" />);

    expect(screen.queryByRole("note")).not.toBeInTheDocument();
    expect(container).toBeEmptyDOMElement();
  });

  it("desligado (008, §19.10): aviso só onde pedido (`showDisabled`), com o id para os botões", async () => {
    const { container, rerender } = render(<PaymentModeNotice mode="disabled" />);
    expect(container).toBeEmptyDOMElement();

    rerender(<PaymentModeNotice mode="disabled" showDisabled id="pagamento-indisponivel" />);

    const note = screen.getByRole("note");
    expect(note).toHaveTextContent("Pagamento temporariamente indisponível. Tente de novo mais tarde.");
    expect(note).toHaveAttribute("id", "pagamento-indisponivel");
    expect(await axe(container)).toHaveNoViolations();
  });
});
