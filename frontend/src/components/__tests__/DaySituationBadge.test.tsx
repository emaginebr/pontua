import { render, screen } from "@testing-library/react";
import { axe } from "vitest-axe";
import { DaySituationBadge } from "../DaySituationBadge";
import type { DaySituation } from "../../types/team";

describe("DaySituationBadge", () => {
  it.each<[DaySituation, string, string]>([
    ["working", "Em jornada", "text-primary"],
    ["missing", "Sem marcação", "text-danger"],
    ["complete", "Completo", "text-success"],
    ["dayOff", "Folga", "text-neutral"],
    ["noPunch", "Não registra ponto", "text-exempt"],
  ])("%s mostra o rótulo em texto (nunca só cor) e ícone decorativo", async (situation, label, tone) => {
    const { container } = render(<DaySituationBadge situation={situation} />);

    const badge = screen.getByText(label);
    expect(badge).toHaveClass(tone);
    const icon = badge.querySelector("svg");
    expect(icon).not.toBeNull();
    expect(icon).toHaveAttribute("aria-hidden", "true");
    expect(await axe(container)).toHaveNoViolations();
  });

  it("sem compact mostra só o rótulo longo com px-2 (usos do §12.6 não mudam)", () => {
    const { container } = render(<DaySituationBadge situation="noPunch" />);

    const badge = container.firstElementChild as HTMLElement;
    expect(badge).toHaveTextContent(/^Não registra ponto$/);
    expect(badge).toHaveClass("px-2", "shrink-0");
    expect(screen.queryByText("Sem ponto")).not.toBeInTheDocument();
  });

  it.each<[DaySituation, string, string]>([
    ["working", "Em jornada", "Em jornada"],
    ["missing", "Não marcou", "Sem marcação"],
    ["complete", "Completo", "Completo"],
    ["dayOff", "Folga", "Folga"],
    ["noPunch", "Sem ponto", "Não registra ponto"],
  ])("compact (%s): rótulo curto < 1024 com truncate e px-1.5; longo ≥ 1024 com px-2", async (situation, short, long) => {
    const { container } = render(<DaySituationBadge situation={situation} compact />);

    const badge = container.firstElementChild as HTMLElement;
    expect(badge).toHaveClass("px-1.5", "lg:px-2", "min-w-0", "whitespace-nowrap");
    expect(badge).not.toHaveClass("shrink-0");
    const spans = Array.from(badge.querySelectorAll(":scope > span"));
    expect(spans.map((span) => span.textContent)).toEqual([short, long]);
    expect(spans[0]).toHaveClass("truncate", "lg:hidden");
    expect(spans[1]).toHaveClass("hidden", "lg:inline");
    expect(badge.querySelector("svg")).toHaveClass("shrink-0");
    expect(await axe(container)).toHaveNoViolations();
  });

  it("cada situação usa um ícone de forma diferente", () => {
    const situations: DaySituation[] = ["working", "missing", "complete", "dayOff", "noPunch"];
    const { container } = render(
      <>
        {situations.map((situation) => (
          <DaySituationBadge key={situation} situation={situation} />
        ))}
      </>,
    );

    const shapes = Array.from(container.querySelectorAll("svg")).map((svg) => svg.innerHTML);
    expect(new Set(shapes).size).toBe(situations.length);
  });
});
