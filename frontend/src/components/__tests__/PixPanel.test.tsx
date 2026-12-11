import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { axe } from "vitest-axe";
import { PixPanel } from "../PixPanel";
import { Toaster } from "../Toaster";
import { PIX_PAYLOAD, paymentDetail } from "../../test/fixtures";
import type { PaymentDetailInfo } from "../../types/payment";
import { formatCents } from "../../utils/plan";

const setup = (payment: PaymentDetailInfo = paymentDetail()) => {
  const user = userEvent.setup();
  const view = render(
    <>
      <PixPanel payment={payment} planLabel="Empresa mensal" />
      <Toaster />
    </>,
  );
  return { user, view };
};

describe("PixPanel (components.md §19.6)", () => {
  it("valor, legenda do plano, código copiável, QR com alt descritivo e validade; sem violações", async () => {
    const { user, view } = setup();

    // O "R$ " do Intl usa espaço inseparável; o getByText normaliza o texto do DOM para espaço comum
    expect(screen.getByText(formatCents(9990).replace(/\s/g, " "))).toBeInTheDocument();
    expect(screen.getByText("Empresa mensal")).toBeInTheDocument();
    expect(screen.getByRole("img", { name: `QR code PIX para pagar ${formatCents(9990)}` })).toHaveAttribute(
      "src",
      "data:image/png;base64,iVBORw0KGgo=",
    );
    expect(screen.getByRole("group", { name: "Código PIX (Copia e Cola)" })).toHaveTextContent(PIX_PAYLOAD);
    expect(screen.getByText("Válido até 04/12/2026 às 23:59.")).toBeInTheDocument();
    expect(screen.getByText("Para pagar de outro aparelho, escaneie o QR code.")).toBeInTheDocument();
    // Celular: "Copiar código PIX" vem antes do QR no DOM (quem paga pelo mesmo aparelho)
    const copy = screen.getByRole("button", { name: "Copiar código PIX" });
    expect(copy.compareDocumentPosition(screen.getByRole("img")) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    // Nada sai do Pontua
    expect(screen.queryByRole("link")).not.toBeInTheDocument();
    expect(await axe(view.container)).toHaveNoViolations();

    await user.click(copy);

    expect(await navigator.clipboard.readText()).toBe(PIX_PAYLOAD);
    expect(await screen.findByText("Código copiado.")).toBeInTheDocument();
  });

  it("sem área de transferência: avisa e seleciona o código", async () => {
    const { user } = setup();
    vi.spyOn(navigator.clipboard, "writeText").mockRejectedValue(new Error("negado"));

    await user.click(screen.getByRole("button", { name: "Copiar código PIX" }));

    expect(await screen.findByText("Não foi possível copiar. Selecione o código e copie.")).toBeInTheDocument();
    expect(window.getSelection()?.toString()).toBe(PIX_PAYLOAD);
  });

  it("sem instruções ainda: só o valor, sem botão de copiar", () => {
    setup(paymentDetail({ pix: null }));

    expect(screen.getByText("Empresa mensal")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Copiar código PIX" })).not.toBeInTheDocument();
  });
});
