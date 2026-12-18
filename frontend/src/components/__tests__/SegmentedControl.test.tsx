import { useState } from "react";
import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { axe } from "vitest-axe";
import { SegmentedControl } from "../SegmentedControl";
import type { SegmentedOption } from "../SegmentedControl";

type Mode = "a" | "b" | "c";

const Harness = ({ options, labelled }: { options: Array<SegmentedOption<Mode>>; labelled?: boolean }) => {
  const [value, setValue] = useState<Mode>("a");
  return (
    <div>
      {labelled && <span id="grp">Situação</span>}
      <SegmentedControl
        label="Modo"
        labelledBy={labelled ? "grp" : undefined}
        value={value}
        onChange={setValue}
        options={options}
      />
    </div>
  );
};

describe("SegmentedControl", () => {
  it("padrão: rótulo como texto, rádios nativos e setas trocam a opção", async () => {
    const user = userEvent.setup();
    const view = render(
      <Harness
        options={[
          { value: "a", label: "Semanal" },
          { value: "b", label: "Diário" },
        ]}
      />,
    );
    const group = screen.getByRole("radiogroup", { name: "Modo" });
    expect(group).toHaveClass("flex");
    expect(group).not.toHaveClass("grid");
    expect(screen.getByRole("radio", { name: "Semanal" })).toBeChecked();
    expect(group.querySelector("span[aria-hidden]")).toBeNull();

    await user.click(screen.getByRole("radio", { name: "Semanal" }));
    await user.keyboard("{ArrowRight}");
    expect(screen.getByRole("radio", { name: "Diário" })).toBeChecked();
    expect(await axe(view.container)).toHaveNoViolations();
  });

  it("variante count: partes iguais, contagem sobre rótulo, nome pelo ariaLabel", async () => {
    const user = userEvent.setup();
    const view = render(
      <Harness
        labelled
        options={[
          { value: "a", label: "Todos", count: 12, ariaLabel: "Todos (12)" },
          { value: "b", label: "Sem marcação", count: 0, ariaLabel: "Sem marcação (0)" },
          { value: "c", label: "Com pendência", count: 3, ariaLabel: "Com pendência (3)" },
        ]}
      />,
    );
    const group = screen.getByRole("radiogroup", { name: "Situação" });
    expect(group).toHaveClass("grid");
    expect(group.style.gridTemplateColumns).toBe("repeat(3, minmax(0, 1fr))");
    expect(within(group).getAllByRole("radio")).toHaveLength(3);

    const zero = screen.getByRole("radio", { name: "Sem marcação (0)" });
    const spans = Array.from(zero.closest("label")?.querySelectorAll("span") ?? []);
    expect(spans.map((span) => span.textContent)).toEqual(["0", "Sem marcação"]);
    spans.forEach((span) => expect(span).toHaveAttribute("aria-hidden", "true"));

    const all = screen.getByRole("radio", { name: "Todos (12)" });
    expect(all).toBeChecked();
    expect(all.closest("label")).toHaveClass("ring-1");

    await user.click(all);
    await user.keyboard("{ArrowLeft}");
    expect(screen.getByRole("radio", { name: "Com pendência (3)" })).toBeChecked();
    expect(screen.getByRole("radio", { name: "Com pendência (3)" })).toHaveFocus();
    expect(await axe(view.container)).toHaveNoViolations();
  });
});
