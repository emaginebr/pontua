import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { axe } from "vitest-axe";
import { ProrationSummary } from "../ProrationSummary";
import { planPreview } from "../../test/fixtures";

const base = {
  currentPlanName: "Equipe",
  targetPlanName: "Empresa",
  billingPeriod: "monthly" as const,
  minimumChargeCents: 500,
};

/** Pares termo → valor do `<dl>`, com o texto como o leitor de tela recebe. */
const rows = () => {
  const list = screen.getByLabelText("Resumo da cobrança");
  return Array.from(list.querySelectorAll("dt")).map((term) => [term.textContent ?? "", term.nextElementSibling?.textContent ?? ""]);
};

describe("ProrationSummary (008, US7, §19.3)", () => {
  it("com crédito: preço cheio, crédito com \"−\" e \"menos\" (não só cor), total e próxima cobrança", async () => {
    const { container } = render(
      <ProrationSummary
        {...base}
        preview={planPreview({
          changeKind: "upgrade",
          listAmountCents: 9990,
          prorationCreditCents: 2128,
          prorationDays: 16,
          totalAmountCents: 7862,
          nextChargeAmountCents: 9990,
          nextChargeDate: "2027-01-10",
        })}
      />,
    );

    const list = screen.getByLabelText("Resumo da cobrança");
    expect(list.tagName).toBe("DL");
    expect(rows()).toEqual([
      ["Plano", "Empresa"],
      ["Periodicidade", "Mensal"],
      ["Preço cheio", expect.stringMatching(/^R\$\s99,90$/)],
      ["Crédito de 16 dias do plano Equipe", expect.stringMatching(/^−\smenos R\$\s21,28$/)],
      ["Total agora", expect.stringMatching(/^R\$\s78,62$/)],
      ["Próxima cobrança", expect.stringMatching(/^R\$\s99,90em 10\/01\/2027$/)],
    ]);
    // Sinal visual fora da leitura; "menos" só para o leitor de tela; cor success no valor
    const credit = within(list).getByText("menos", { exact: false }).closest("dd") as HTMLElement;
    expect(credit).toHaveClass("text-success");
    expect(within(credit).getByText("menos", { exact: false })).toHaveClass("sr-only");
    expect(within(credit).getByText(/^−/)).toHaveAttribute("aria-hidden", "true");
    expect(screen.getByText(/^O crédito vale pelos dias não usados do plano atual/)).toBeInTheDocument();
    expect(screen.queryByText(/Valor mínimo por cobrança/)).not.toBeInTheDocument();
    expect(await axe(container)).toHaveNoViolations();
  });

  it("crédito de 1 dia usa o singular", () => {
    render(<ProrationSummary {...base} preview={planPreview({ prorationCreditCents: 333, prorationDays: 1, totalAmountCents: 9657 })} />);

    expect(screen.getByText("Crédito de 1 dia do plano Equipe")).toBeInTheDocument();
  });

  it("sem crédito: sem a linha de crédito nem a explicação; anual explica a vigência de 12 meses", () => {
    render(<ProrationSummary {...base} billingPeriod="yearly" preview={planPreview()} />);

    expect(rows().map(([term]) => term)).toEqual(["Plano", "Periodicidade", "Preço cheio", "Total agora", "Próxima cobrança"]);
    expect(screen.queryByText(/Crédito de/)).not.toBeInTheDocument();
    expect(screen.queryByText(/O crédito vale/)).not.toBeInTheDocument();
    expect(
      screen.getByText("O plano muda assim que o pagamento for confirmado, com vigência de 12 meses a partir da confirmação."),
    ).toBeInTheDocument();
  });

  it("mínimo aplicado: avisa o valor mínimo por cobrança", async () => {
    const { container } = render(
      <ProrationSummary
        {...base}
        preview={planPreview({
          listAmountCents: 3990,
          prorationCreditCents: 3800,
          prorationDays: 28,
          totalAmountCents: 500,
          minimumApplied: true,
        })}
      />,
    );

    expect(screen.getByText(/^Valor mínimo por cobrança: R\$\s5,00\.$/)).toBeInTheDocument();
    expect(rows()[4]?.[1]).toMatch(/^R\$\s5,00$/);
    expect(await axe(container)).toHaveNoViolations();
  });

  it("carregando: esqueleto ocupado; erro: aviso com \"Tentar de novo\"", async () => {
    const onRetry = vi.fn();
    const user = userEvent.setup();
    const { container, rerender } = render(<ProrationSummary {...base} preview={null} loading />);

    expect(container.querySelector("[aria-busy='true']")).not.toBeNull();
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();

    rerender(<ProrationSummary {...base} preview={null} error="Falhou." onRetry={onRetry} />);
    expect(screen.getByRole("alert")).toHaveTextContent("Não foi possível calcular o valor. Tente de novo.");
    await user.click(screen.getByRole("button", { name: "Tentar de novo" }));
    expect(onRetry).toHaveBeenCalledTimes(1);
    expect(await axe(container)).toHaveNoViolations();
  });
});
