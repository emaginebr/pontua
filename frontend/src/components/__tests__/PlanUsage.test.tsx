import type { ReactElement } from "react";
import { render, screen } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { axe } from "vitest-axe";
import { PlanLimitError } from "../PlanLimitError";
import { PlanUsage } from "../PlanUsage";
import { UpgradeLink } from "../UpgradeLink";
import { paths } from "../../routes/paths";

const inRouter = (ui: ReactElement) => render(<MemoryRouter>{ui}</MemoryRouter>);

describe("PlanUsage", () => {
  it("mostra uso, vagas em convites e o rótulo completo para leitor de tela, sem violações", async () => {
    const { container } = inRouter(<PlanUsage kind="members" used={8} reserved={2} limit={30} />);

    const group = screen.getByRole("group", { name: "Colaboradores: 8 de 30 usados, 2 vagas reservadas em convites" });
    expect(group).toHaveTextContent("8 de 30 colaboradores");
    expect(group).toHaveTextContent("· 2 vagas em convites");
    expect(group).not.toHaveTextContent("limite atingido");
    expect(await axe(container)).toHaveNoViolations();
  });

  it("escreve 'limite atingido' e 'acima do limite' (nunca só cor)", () => {
    const { rerender } = inRouter(<PlanUsage kind="members" used={8} reserved={2} limit={10} />);
    const atLimit = screen.getByRole("group", {
      name: "Colaboradores: 8 de 10 usados, 2 vagas reservadas em convites, limite atingido",
    });
    expect(atLimit).toHaveTextContent("8 de 10 colaboradores");
    expect(atLimit).toHaveTextContent("limite atingido");

    rerender(
      <MemoryRouter>
        <PlanUsage kind="members" used={15} limit={10} />
      </MemoryRouter>,
    );
    const over = screen.getByRole("group", { name: "Colaboradores: 15 de 10 usados, acima do limite" });
    expect(over).toHaveTextContent("15 de 10 colaboradores");
    expect(over).toHaveTextContent("acima do limite");
  });

  it("ilimitado mostra só a contagem; equipes no Grátis (limite 0) não renderizam", () => {
    const { container, rerender } = inRouter(<PlanUsage kind="teams" used={3} limit={null} />);
    expect(screen.getByRole("group", { name: "Equipes: 3, ilimitado" })).toHaveTextContent("3 equipes · ilimitado");

    rerender(
      <MemoryRouter>
        <PlanUsage kind="teams" used={0} limit={0} />
      </MemoryRouter>,
    );
    expect(container).toBeEmptyDOMElement();
  });
});

describe("UpgradeLink", () => {
  it("responsável: link 'Fazer upgrade' para /company/plan, sem violações", async () => {
    const { container } = inRouter(<UpgradeLink canManage />);
    expect(screen.getByRole("link", { name: "Fazer upgrade" })).toHaveAttribute("href", paths.plan());
    expect(await axe(container)).toHaveNoViolations();
  });

  it("demais: texto (não link) orientando a falar com o responsável", async () => {
    const { container } = inRouter(<UpgradeLink canManage={false} />);
    expect(screen.queryByRole("link")).not.toBeInTheDocument();
    expect(screen.getByText("Fale com o responsável pela empresa para aumentar o limite.")).toBeInTheDocument();
    expect(await axe(container)).toHaveNoViolations();
  });
});

describe("PlanLimitError", () => {
  it("anuncia a mensagem da API em linha com o caminho de upgrade", async () => {
    const { container } = inRouter(<PlanLimitError message="Seu plano permite até 5 equipes." canManage />);
    const alert = screen.getByRole("alert");
    expect(alert).toHaveTextContent("Seu plano permite até 5 equipes.");
    expect(screen.getByRole("link", { name: "Fazer upgrade" })).toBeInTheDocument();
    expect(await axe(container)).toHaveNoViolations();
  });
});
