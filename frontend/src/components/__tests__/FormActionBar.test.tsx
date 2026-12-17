import { act, render, screen } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { axe } from "vitest-axe";
import { FormActionBar } from "../FormActionBar";

/** `visualViewport` falso: a altura muda quando o "teclado" abre e dispara `resize`. */
class FakeVisualViewport extends EventTarget {
  height: number;
  scale = 1;
  constructor(height: number) {
    super();
    this.height = height;
  }
  resizeTo(height: number) {
    this.height = height;
    this.dispatchEvent(new Event("resize"));
  }
}

const original = Object.getOwnPropertyDescriptor(window, "visualViewport");
let viewport: FakeVisualViewport;

beforeEach(() => {
  viewport = new FakeVisualViewport(window.innerHeight);
  Object.defineProperty(window, "visualViewport", { configurable: true, value: viewport });
});

afterEach(() => {
  if (original) Object.defineProperty(window, "visualViewport", original);
  else Reflect.deleteProperty(window, "visualViewport");
});

const renderBar = () =>
  render(
    <form aria-label="Cargo">
      <label htmlFor="nome">Nome</label>
      <input id="nome" />
      <FormActionBar note="Disponível com conexão" noteId="nota">
        <button type="submit" aria-describedby="nota">
          Salvar cargo
        </button>
      </FormActionBar>
    </form>,
  );

describe("FormActionBar (components.md §21.5)", () => {
  it("mostra a ação principal e a nota, sem violações de axe", async () => {
    const { container } = renderBar();

    const bar = container.querySelector("[data-action-bar]");
    expect(bar).not.toBeNull();
    expect(bar).not.toHaveClass("max-lg:hidden");
    expect(screen.getByRole("button", { name: "Salvar cargo" })).toHaveAccessibleDescription("Disponível com conexão");
    expect(await axe(container)).toHaveNoViolations();
  });

  it("some no celular com o teclado virtual aberto e volta quando ele fecha", () => {
    const { container } = renderBar();
    const bar = () => container.querySelector("[data-action-bar]");

    act(() => viewport.resizeTo(window.innerHeight - 300));
    expect(bar()).toHaveClass("max-lg:hidden");
    expect(bar()).toHaveAttribute("data-keyboard-open", "true");

    act(() => viewport.resizeTo(window.innerHeight));
    expect(bar()).not.toHaveClass("max-lg:hidden");
    expect(bar()).not.toHaveAttribute("data-keyboard-open");
  });

  it("zoom por pinça não conta como teclado aberto", () => {
    const { container } = renderBar();

    act(() => {
      viewport.scale = 2;
      viewport.resizeTo(window.innerHeight / 2);
    });
    expect(container.querySelector("[data-action-bar]")).not.toHaveClass("max-lg:hidden");
  });
});
