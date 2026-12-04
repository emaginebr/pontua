import { render, screen, within } from "@testing-library/react";
import { axe } from "vitest-axe";
import { SignupStepper } from "../SignupStepper";

describe("SignupStepper (components.md §17.1)", () => {
  it("trilho: lista ordenada dos 6 passos, aria-current só no atual e situação escrita, sem violações", async () => {
    const { container } = render(<SignupStepper variant="rail" current={3} />);

    const nav = screen.getByRole("navigation", { name: "Etapas do cadastro" });
    const items = within(nav).getAllByRole("listitem");
    expect(items).toHaveLength(6);
    expect(items[0]).toHaveTextContent(/Dados básicos.*Concluído/);
    expect(items[1]).toHaveTextContent(/Validação do email.*Concluído/);
    expect(items[2]).toHaveAttribute("aria-current", "step");
    expect(items[2]).toHaveTextContent(/Empresa.*Agora/);
    expect(items[3]).not.toHaveAttribute("aria-current");
    expect(items[3]).not.toHaveTextContent(/Concluído|Agora/);
    expect(container.querySelectorAll("[aria-current]")).toHaveLength(1);
    expect(await axe(container)).toHaveNoViolations();
  });

  it("Grátis escolhido: o passo 5 aparece como \"Não se aplica no plano Grátis\"", () => {
    render(<SignupStepper variant="rail" current={4} skipPayment />);

    const items = within(screen.getByRole("navigation", { name: "Etapas do cadastro" })).getAllByRole("listitem");
    expect(items[4]).toHaveTextContent(/Pagamento.*Não se aplica no plano Grátis/);
    expect(items[3]).toHaveAttribute("aria-current", "step");
  });

  it("compacto: a lista continua para leitores de tela e o resumo \"Passo X de 6\" é decorativo, sem violações", async () => {
    const { container } = render(<SignupStepper variant="compact" current={2} />);

    const nav = screen.getByRole("navigation", { name: "Etapas do cadastro" });
    expect(within(nav).getAllByRole("listitem")).toHaveLength(6);
    expect(within(nav).getByRole("list")).toHaveClass("sr-only");
    const summary = within(nav).getByText("Passo 2 de 6");
    expect(summary.closest("[aria-hidden='true']")).not.toBeNull();
    expect(within(nav).getAllByText("Validação do email")).toHaveLength(2);
    expect(await axe(container)).toHaveNoViolations();
  });

  it("compacto no Grátis: passo 6 continua \"Passo 6 de 6\"", () => {
    render(<SignupStepper variant="compact" current={6} skipPayment />);
    expect(screen.getByText("Passo 6 de 6")).toBeInTheDocument();
    expect(screen.getByText("Não se aplica no plano Grátis")).toBeInTheDocument();
  });
});
