import { render, screen } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { axe } from "vitest-axe";
import { paths } from "../../routes/paths";
import { planSummary } from "../../test/renderWithProviders";
import { OverLimitBanner } from "../OverLimitBanner";

describe("OverLimitBanner", () => {
  it("explica o limite excedido do Grátis com o uso e o link de upgrade, sem violações", async () => {
    const plan = planSummary({
      code: "free",
      name: "Grátis",
      limits: { maxTeams: 0, maxMembers: 10 },
      usage: { members: 15, reservedSeats: 0, teams: 2 },
      overLimit: true,
    });
    const { container } = render(
      <MemoryRouter>
        <OverLimitBanner plan={plan} />
      </MemoryRouter>,
    );

    const banner = screen.getByRole("status");
    expect(banner).toHaveTextContent("Sua empresa está acima do limite do plano Grátis.");
    expect(screen.getByRole("group", { name: "Colaboradores: 15 de 10 usados, acima do limite" })).toBeInTheDocument();
    // Linha das equipes com o mesmo tratamento da linha "acima do limite" (REVIEW T050, A-2)
    const teams = screen.getByRole("group", { name: "Equipes: 2, o plano Grátis não permite equipes" });
    expect(teams).toHaveTextContent("2 equipes");
    expect(teams.querySelector("span.text-danger")).toHaveTextContent("· o plano Grátis não permite equipes");
    expect(teams.querySelector("svg.text-danger")).not.toBeNull();
    expect(banner).toHaveTextContent("Tudo continua funcionando.");
    const upgrade = screen.getByRole("link", { name: "Fazer upgrade" });
    expect(upgrade).toHaveAttribute("href", paths.plan());
    // Largura total < 1024 px e automática ≥ 1024, sem esticar no `flex-col` (A-1)
    expect(upgrade).toHaveClass("w-full", "lg:w-auto", "lg:self-start");
    expect(await axe(container)).toHaveNoViolations();
  });

  it("adendo de cargos: linha de cargos acima do limite, na ordem colaboradores → equipes → cargos", async () => {
    const plan = planSummary({
      code: "free",
      name: "Grátis",
      limits: { maxTeams: 0, maxMembers: 10, maxPositions: 3 },
      usage: { members: 15, reservedSeats: 0, teams: 2, positions: 5 },
      overLimit: true,
    });
    const { container } = render(
      <MemoryRouter>
        <OverLimitBanner plan={plan} />
      </MemoryRouter>,
    );

    const groups = screen.getAllByRole("group").map((group) => group.getAttribute("aria-label"));
    expect(groups).toEqual([
      "Colaboradores: 15 de 10 usados, acima do limite",
      "Equipes: 2, o plano Grátis não permite equipes",
      "Cargos: 5 de 3 usados, acima do limite",
    ]);
    expect(screen.getByRole("group", { name: "Cargos: 5 de 3 usados, acima do limite" })).toHaveTextContent(
      /5 de 3 cargos\s*· acima do limite/,
    );
    expect(await axe(container)).toHaveNoViolations();
  });

  it("cargos dentro do limite (ou dado antigo sem `maxPositions`) não geram linha", () => {
    render(
      <MemoryRouter>
        <OverLimitBanner
          plan={planSummary({
            code: "free",
            name: "Grátis",
            limits: { maxTeams: 0, maxMembers: 10 },
            usage: { members: 15, reservedSeats: 0, teams: 0, positions: 9 },
            overLimit: true,
          })}
        />
      </MemoryRouter>,
    );
    expect(screen.queryByRole("group", { name: /^Cargos/ })).not.toBeInTheDocument();
  });
});
