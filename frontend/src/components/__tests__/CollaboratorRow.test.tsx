import { render, screen, within } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { axe } from "vitest-axe";
import { CollaboratorRow } from "../CollaboratorRow";
import type { CollaboratorStatus } from "../../types/team";

const status = (overrides: Partial<CollaboratorStatus> = {}): CollaboratorStatus => ({
  memberId: 21,
  name: "Bia Souza",
  position: "Atendente",
  recordsPunches: true,
  daySituation: "working",
  pendingPunches: 0,
  pendingDays: 0,
  isManager: false,
  punchesToday: 2,
  ...overrides,
});

const renderRow = (item: CollaboratorStatus) => {
  const view = render(
    <MemoryRouter>
      <ul>
        <li>
          <CollaboratorRow item={item} href="/teams/3/members/21" isSelf={false} />
        </li>
      </ul>
    </MemoryRouter>,
  );
  const link = screen.getByRole("link");
  const badges = within(link).getByTestId("collaborator-badges");
  return { view, link, badges };
};

/** Selos < 1024: o de situação e, no máximo, um de pendência (rótulos curtos). */
const shortPending = () => screen.queryByTestId("collaborator-pending-short");

describe("CollaboratorRow — linha de selos < 1024 (components.md §12.5)", () => {
  it("linha de selos numa linha só: flex-nowrap, min-w-0 e overflow-hidden; pendência shrink-0", () => {
    const { badges } = renderRow(status({ daySituation: "noPunch", pendingDays: 5, pendingPunches: 3 }));

    expect(badges).toHaveClass("flex", "flex-nowrap", "gap-1", "min-w-0", "overflow-hidden", "lg:contents");
    expect(badges).not.toHaveClass("flex-wrap");
    expect(badges).not.toHaveClass("gap-1.5");
    const pending = shortPending();
    expect(pending).toHaveClass("shrink-0", "whitespace-nowrap", "px-1.5", "lg:hidden");
    expect(pending).not.toHaveClass("px-2");
    expect(pending?.parentElement).toHaveClass("shrink-0", "flex-nowrap");
  });

  it("com dias com pendência: só o selo de dias, curto (\"5 pendências\"); o de marcações fica só ≥ 1024", async () => {
    const { view, link } = renderRow(status({ daySituation: "noPunch", pendingDays: 5, pendingPunches: 3 }));

    const pending = shortPending();
    expect(pending).toHaveTextContent(/^5 pendências$/);
    expect(pending).toHaveClass("text-danger");
    // Situação curta < 1024 e longa ≥ 1024
    expect(within(link).getByText("Sem ponto")).toHaveClass("lg:hidden");
    expect(within(link).getByText("Não registra ponto")).toHaveClass("hidden", "lg:inline");
    // ≥ 1024: os dois selos longos continuam
    expect(within(link).getByText("5 dias com pendência")).toHaveClass("hidden", "lg:inline-flex");
    expect(within(link).getByText("3 pendências")).toHaveClass("hidden", "lg:inline-flex");
    expect(within(link).queryByText(/a aprovar/)).not.toBeInTheDocument();
    // Nome acessível completo e com os textos longos
    expect(link).toHaveAccessibleName(
      "Bia Souza, Atendente, Não registra ponto, 3 pendências, 5 dias com pendência",
    );
    expect(await axe(view.container)).toHaveNoViolations();
  });

  it("1 dia com pendência usa o singular curto", () => {
    renderRow(status({ pendingDays: 1 }));
    expect(shortPending()).toHaveTextContent(/^1 pendência$/);
  });

  it("sem dias e com marcações aguardando: selo \"N a aprovar\" (warning)", () => {
    const { link } = renderRow(status({ daySituation: "missing", pendingPunches: 3 }));

    const pending = shortPending();
    expect(pending).toHaveTextContent(/^3 a aprovar$/);
    expect(pending).toHaveClass("text-warning");
    expect(within(link).getByText("Não marcou")).toBeInTheDocument();
    expect(within(link).getByText("3 pendências")).toHaveClass("hidden", "lg:inline-flex");
    expect(link).toHaveAccessibleName("Bia Souza, Atendente, Sem marcação, 3 pendências");
  });

  it("acima de 99 marcações aguardando, o selo curto mostra \"99+ a aprovar\"", () => {
    renderRow(status({ pendingPunches: 120 }));
    expect(shortPending()).toHaveTextContent(/^99\+ a aprovar$/);
  });

  it("sem pendências: nenhum selo de pendência < 1024 e \"—\" só ≥ 1024", () => {
    const { link } = renderRow(status({ daySituation: "complete" }));

    expect(shortPending()).not.toBeInTheDocument();
    expect(within(link).getByText("—")).toHaveClass("hidden", "lg:inline");
  });
});
