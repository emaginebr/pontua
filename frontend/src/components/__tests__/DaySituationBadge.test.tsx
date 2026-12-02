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
