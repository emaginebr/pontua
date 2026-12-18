import { render, screen } from "@testing-library/react";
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

describe("PeriodFilter — layout com intervalo ativo (celular de 320–360 px)", () => {
  it("renderiza setas, rótulo e pílula; o contêiner quebra linha e o rótulo não quebra por caractere", async () => {
    const { container } = render(<PeriodFilter filter={rangeFilter()} />);

    const label = screen.getByText("17/11 – 16/12/2026");
    expect(label).toHaveAttribute("aria-live", "polite");
    // Anula o `overflow-wrap: anywhere` global: quebra só nos espaços
    expect(label.className).toMatch(/\bwrap-normal\b/);

    const previous = screen.getByRole("button", { name: "Mês anterior" });
    const next = screen.getByRole("button", { name: "Próximo mês" });
    const custom = screen.getByRole("button", { name: "Período personalizado" });
    const clear = screen.getByRole("button", { name: "Limpar filtro avançado" });
    expect(next).toBeDisabled();

    // A raiz permite quebra; a navegação "‹ rótulo ›" fica junta num grupo com base mínima
    const root = screen.getByTestId("period-filter");
    expect(root.className).toMatch(/\bflex-wrap\b/);
    const nav = label.parentElement as HTMLElement;
    expect(nav).toContainElement(previous);
    expect(nav).toContainElement(next);
    expect(nav.className).toMatch(/\bflex-1\b/);
    expect(nav.className).toMatch(/\bbasis-\[/);

    // A pílula é irmã do grupo (desce de linha quando não cabe) e não encolhe
    const pill = custom.parentElement as HTMLElement;
    expect(pill.parentElement).toBe(root);
    expect(pill).toContainElement(clear);
    expect(pill.className).toMatch(/\bflex-none\b/);
    // Alvos de 44 px
    expect(custom.className).toMatch(/\bmin-h-touch\b/);
    expect(clear.className).toMatch(/\bsize-touch\b/);

    expect(await runAxe(container)).toHaveNoViolations();
  });

  it("sem intervalo mostra o botão do filtro avançado fora do grupo de navegação", async () => {
    const { container } = render(
      <PeriodFilter
        filter={rangeFilter({
          period: { kind: "month", month: "2026-12" },
          query: { start: "2026-12-01", end: "2026-12-31" },
          label: "Dezembro de 2026",
          isRange: false,
        })}
      />,
    );

    const root = screen.getByTestId("period-filter");
    const advanced = screen.getByRole("button", { name: "Filtro avançado" });
    expect(advanced.parentElement).toBe(root);
    expect(screen.queryByRole("button", { name: "Período personalizado" })).not.toBeInTheDocument();
    expect(await runAxe(container)).toHaveNoViolations();
  });
});
