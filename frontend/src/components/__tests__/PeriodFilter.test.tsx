import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { vi } from "vitest";
import { PeriodFilter } from "../PeriodFilter";
import type { PeriodFilterState } from "../../hooks/usePeriodFilter";
import { axeInAct as runAxe } from "../../test/renderWithProviders";

const noop = () => undefined;

const rangeFilter = (overrides: Partial<PeriodFilterState> = {}): PeriodFilterState => ({
  period: { kind: "range", start: "2026-11-17", end: "2026-12-16" },
  query: { start: "2026-11-17", end: "2026-12-16" },
  label: "17/11 – 16/12/2026",
  today: "2026-12-17",
  currentMonth: "2026-12",
  isRange: true,
  canGoNext: false,
  previousMonth: noop,
  nextMonth: noop,
  setMonth: noop,
  setRange: noop,
  clearRange: noop,
  ...overrides,
});

const monthFilter = (overrides: Partial<PeriodFilterState> = {}): PeriodFilterState =>
  rangeFilter({
    period: { kind: "month", month: "2026-12" },
    query: { start: "2026-12-01", end: "2026-12-31" },
    label: "Dezembro de 2026",
    isRange: false,
    ...overrides,
  });

describe("PeriodFilter — uma linha só (§4.1)", () => {
  it("no personalizado a data vira a pílula entre as setas, sem quebra de linha", async () => {
    const { container } = render(<PeriodFilter filter={rangeFilter()} />);

    const root = screen.getByTestId("period-filter");
    expect(root.className).toMatch(/\bflex-nowrap\b/);
    expect(root.className).not.toMatch(/\bflex-wrap\b/);

    const previous = screen.getByRole("button", { name: "Mês anterior" });
    const next = screen.getByRole("button", { name: "Próximo mês" });
    const open = screen.getByRole("button", { name: "Período personalizado, 17/11 – 16/12/2026" });
    const clear = screen.getByRole("button", { name: "Limpar período personalizado" });
    expect(next).toBeDisabled();
    expect(open).toHaveAttribute("aria-haspopup", "dialog");

    // Ordem na linha: ‹ · pílula · ›; sem "Filtro avançado" no personalizado
    const pill = screen.getByTestId("period-filter-pill");
    expect(Array.from(root.children).slice(0, 3)).toEqual([previous, pill, next]);
    expect(pill).toContainElement(open);
    expect(pill).toContainElement(clear);
    expect(pill.className).toMatch(/\bflex-1\b/);
    expect(pill.className).toMatch(/\bborder-primary\b/);
    expect(pill.className).toMatch(/\bbg-primary-soft\b/);
    expect(screen.queryByRole("button", { name: "Filtro avançado" })).not.toBeInTheDocument();

    // aria-live só no span da data; data sem quebra e sem truncar
    const label = screen.getByText("17/11 – 16/12/2026");
    expect(label).toHaveAttribute("aria-live", "polite");
    expect(label.className).toMatch(/\bwhitespace-nowrap\b/);
    expect(label.className).toMatch(/\btext-body\b/);
    expect(label.className).not.toMatch(/\btruncate\b/);
    expect(container.querySelectorAll("[aria-live]")).toHaveLength(1);

    // Setas somem abaixo de 360 px só no personalizado; alvos de 44 px
    expect(previous.className).toMatch(/max-\[359px\]:hidden/);
    expect(next.className).toMatch(/max-\[359px\]:hidden/);
    expect(open.className).toMatch(/\bmin-h-touch\b/);
    expect(clear.className).toMatch(/\bsize-touch\b/);

    expect(await runAxe(container)).toHaveNoViolations();
  });

  it("tocar na data abre o modal e o ✕ limpa o período", async () => {
    const user = userEvent.setup();
    const clearRange = vi.fn();
    render(<PeriodFilter filter={rangeFilter({ clearRange })} />);

    await user.click(screen.getByRole("button", { name: "Limpar período personalizado" }));
    expect(clearRange).toHaveBeenCalledTimes(1);

    await user.click(screen.getByRole("button", { name: /^Período personalizado, / }));
    expect(await screen.findByRole("dialog", { name: "Filtro avançado" })).toBeInTheDocument();
  });

  it("as setas continuam ativas no personalizado", async () => {
    const user = userEvent.setup();
    const previousMonth = vi.fn();
    const nextMonth = vi.fn();
    render(<PeriodFilter filter={rangeFilter({ previousMonth, nextMonth, canGoNext: true })} />);

    await user.click(screen.getByRole("button", { name: "Mês anterior" }));
    await user.click(screen.getByRole("button", { name: "Próximo mês" }));
    expect(previousMonth).toHaveBeenCalledTimes(1);
    expect(nextMonth).toHaveBeenCalledTimes(1);
  });

  it("no modo mês mostra rótulo title-sm sem quebra e o botão do filtro avançado na mesma linha", async () => {
    const { container } = render(<PeriodFilter filter={monthFilter()} />);

    const root = screen.getByTestId("period-filter");
    const label = screen.getByText("Dezembro de 2026");
    expect(label).toHaveAttribute("aria-live", "polite");
    expect(label.className).toMatch(/\btext-title-sm\b/);
    expect(label.className).toMatch(/\bwhitespace-nowrap\b/);
    expect(label.parentElement).toBe(root);

    const advanced = screen.getByRole("button", { name: "Filtro avançado" });
    expect(advanced.parentElement).toBe(root);
    expect(screen.getByRole("button", { name: "Mês anterior" }).className).not.toMatch(/max-\[359px\]:hidden/);
    expect(screen.queryByTestId("period-filter-pill")).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Limpar período personalizado" })).not.toBeInTheDocument();
    expect(await runAxe(container)).toHaveNoViolations();
  });
});
