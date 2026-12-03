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
});
