import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { axe } from "vitest-axe";
import { PaymentInstructions } from "../PaymentInstructions";
import { Toaster } from "../Toaster";
import { ConnectivityProvider } from "../../Contexts/ConnectivityContext";
import { PIX_PAYLOAD, paymentDetail } from "../../test/fixtures";
import type { PaymentDetailInfo } from "../../types/payment";
import { formatCents } from "../../utils/plan";

const setup = (payment: PaymentDetailInfo) => {
  const user = userEvent.setup();
  const view = render(
    <ConnectivityProvider>
      <PaymentInstructions payment={payment} planLabel="Empresa mensal" companyId={3} />
      <Toaster />
    </ConnectivityProvider>,
  );
  return { user, view };
};

describe("PaymentInstructions", () => {
  it("PIX: valor, código copiável, QR com alt descritivo e validade, sem violações", async () => {
    const { user, view } = setup(paymentDetail());

    // O "R$ " do Intl usa espaço inseparável; o getByText normaliza o texto do DOM para espaço comum
    expect(screen.getByText(formatCents(9990).replace(/\s/g, " "))).toBeInTheDocument();
    expect(screen.getByText("Empresa mensal · vence em 04/12/2026")).toBeInTheDocument();
    expect(screen.getByRole("img", { name: `QR code PIX para pagar ${formatCents(9990)}` })).toHaveAttribute(
      "src",
      "data:image/png;base64,iVBORw0KGgo=",
    );
    expect(screen.getByRole("group", { name: "Código PIX (Copia e Cola)" })).toHaveTextContent(PIX_PAYLOAD);
    expect(screen.getByText("Válido até 04/12/2026 às 23:59.")).toBeInTheDocument();
    // Celular: "Copiar código PIX" vem antes do QR no DOM (quem paga pelo mesmo aparelho)
    const copy = screen.getByRole("button", { name: "Copiar código PIX" });
    const qr = screen.getByRole("img");
    expect(copy.compareDocumentPosition(qr) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    expect(await axe(view.container)).toHaveNoViolations();

    await user.click(copy);

    expect(await navigator.clipboard.readText()).toBe(PIX_PAYLOAD);
    expect(await screen.findByText("Código copiado.")).toBeInTheDocument();
  });

  it("PIX: sem área de transferência, avisa e seleciona o código", async () => {
    const { user } = setup(paymentDetail());
    vi.spyOn(navigator.clipboard, "writeText").mockRejectedValue(new Error("negado"));

    await user.click(screen.getByRole("button", { name: "Copiar código PIX" }));

    expect(await screen.findByText("Não foi possível copiar. Selecione o código e copie.")).toBeInTheDocument();
    expect(window.getSelection()?.toString()).toBe(PIX_PAYLOAD);
  });

  it("boleto: linha digitável, copiar e PDF em nova aba", async () => {
    const payment = paymentDetail({ method: "boleto", dueDate: "2026-12-06" });
    const { user, view } = setup(payment);

    expect(screen.getByRole("group", { name: "Linha digitável" })).toHaveTextContent("23793.38128 60082.677132 47000.063306 1 12340000009990");
    const pdf = screen.getByRole("link", { name: "Abrir boleto (PDF) (abre em nova aba)" });
    expect(pdf).toHaveAttribute("href", "https://sandbox.asaas.com/b/pdf/abc");
    expect(pdf).toHaveAttribute("target", "_blank");
    expect(pdf).toHaveAttribute("rel", expect.stringContaining("noopener"));
    expect(screen.getByText("Vence em 06/12/2026.")).toBeInTheDocument();
    expect(await axe(view.container)).toHaveNoViolations();

    await user.click(screen.getByRole("button", { name: "Copiar linha digitável" }));
    expect(await navigator.clipboard.readText()).toBe("23793.38128 60082.677132 47000.063306 1 12340000009990");
    expect(await screen.findByText("Linha digitável copiada.")).toBeInTheDocument();
  });

  it("cartão (§18.1): nenhum campo de cartão; \"Pagar com cartão\" é botão de diálogo, sem nova aba", async () => {
    const { view } = setup(paymentDetail({ method: "creditCard" }));

    expect(view.container.querySelector("input")).toBeNull();
    expect(screen.getByText("Você vai digitar o cartão no ambiente seguro do Asaas.")).toBeInTheDocument();
    const pay = screen.getByRole("button", { name: "Pagar com cartão" });
    expect(pay).toHaveAttribute("aria-haspopup", "dialog");
    expect(screen.queryByRole("link", { name: /Pagar com cartão/ })).not.toBeInTheDocument();
    expect(screen.queryByText("(abre em nova aba)")).not.toBeInTheDocument();
    expect(within(view.container).getByText("Empresa mensal · renova todo mês no cartão")).toBeInTheDocument();
    expect(
      screen.getByText(
        "Ao concluir o pagamento, o Asaas traz você de volta ao Pontua. As renovações serão cobradas automaticamente neste cartão.",
      ),
    ).toBeInTheDocument();
    expect(await axe(view.container)).toHaveNoViolations();
  });
});
