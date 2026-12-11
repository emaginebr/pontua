import { act, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { axe } from "vitest-axe";
import { BoletoPanel } from "../BoletoPanel";
import { Toaster } from "../Toaster";
import { ConnectivityProvider } from "../../Contexts/ConnectivityContext";
import { BOLETO_LINE, paymentDetail } from "../../test/fixtures";

const PAYMENT = paymentDetail({ method: "boleto", dueDate: "2026-12-13" });

const setup = (onDownload: (paymentId: number) => Promise<Blob>) => {
  const user = userEvent.setup();
  const view = render(
    <ConnectivityProvider>
      <BoletoPanel payment={PAYMENT} planLabel="Empresa mensal" onDownload={onDownload} />
      <Toaster />
    </ConnectivityProvider>,
  );
  return { user, view };
};

describe("BoletoPanel (components.md §19.7)", () => {
  const originalCreate = URL.createObjectURL;
  const originalRevoke = URL.revokeObjectURL;

  afterEach(() => {
    URL.createObjectURL = originalCreate;
    URL.revokeObjectURL = originalRevoke;
  });

  it("linha digitável, copiar, vencimento e prazo de compensação; sem link externo nem violações", async () => {
    const { user, view } = setup(vi.fn());

    expect(screen.getByRole("group", { name: "Linha digitável" })).toHaveTextContent(BOLETO_LINE);
    expect(screen.getByText("Vence em 13/12/2026.")).toBeInTheDocument();
    expect(
      screen.getByText(
        "Depois de pago, o banco leva até 3 dias úteis para confirmar. O plano muda quando o pagamento for confirmado.",
      ),
    ).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Baixar boleto (PDF)" })).toBeInTheDocument();
    expect(screen.queryByRole("link")).not.toBeInTheDocument();
    expect(await axe(view.container)).toHaveNoViolations();

    await user.click(screen.getByRole("button", { name: "Copiar linha digitável" }));

    expect(await navigator.clipboard.readText()).toBe(BOLETO_LINE);
    expect(await screen.findByText("Linha digitável copiada.")).toBeInTheDocument();
  });

  it("baixa o PDF pela API (blob → a[download] → URL revogada), sem abrir página", async () => {
    const blob = new Blob(["%PDF-1.4"], { type: "application/pdf" });
    const onDownload = vi.fn().mockResolvedValue(blob);
    URL.createObjectURL = vi.fn(() => "blob:boleto");
    URL.revokeObjectURL = vi.fn();
    const clicked: HTMLAnchorElement[] = [];
    const click = vi.spyOn(HTMLAnchorElement.prototype, "click").mockImplementation(function (this: HTMLAnchorElement) {
      clicked.push(this);
    });
    const { user } = setup(onDownload);

    await user.click(screen.getByRole("button", { name: "Baixar boleto (PDF)" }));

    expect(onDownload).toHaveBeenCalledWith(PAYMENT.paymentId);
    expect(URL.createObjectURL).toHaveBeenCalledWith(blob);
    expect(clicked).toHaveLength(1);
    expect(clicked[0]?.getAttribute("download")).toBe(`boleto-${PAYMENT.paymentId}.pdf`);
    expect(clicked[0]?.getAttribute("href")).toBe("blob:boleto");
    expect(clicked[0]?.isConnected).toBe(false);
    await act(async () => {
      await new Promise((resolve) => setTimeout(resolve, 0));
    });
    expect(URL.revokeObjectURL).toHaveBeenCalledWith("blob:boleto");
    click.mockRestore();
  });

  it("falha do download: aviso em linha (role=alert) e o botão continua para tentar de novo", async () => {
    const onDownload = vi.fn().mockRejectedValue(new Error("rede"));
    const { user } = setup(onDownload);

    await user.click(screen.getByRole("button", { name: "Baixar boleto (PDF)" }));

    expect(await screen.findByRole("alert")).toHaveTextContent("Não foi possível baixar o boleto. Tente de novo.");
    expect(screen.getByRole("button", { name: "Baixar boleto (PDF)" })).toBeEnabled();
  });
});
