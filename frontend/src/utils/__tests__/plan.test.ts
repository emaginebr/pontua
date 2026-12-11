import type { PlanCatalogItem, SubscriptionInfo } from "../../types/plan";
import {
  addMonthsYmd,
  classifyChange,
  downgradeGap,
  formatCents,
  formatPercent,
  freeSeats,
  isGapBlocking,
  monthlyEquivalentCents,
} from "../plan";

const plan = (code: PlanCatalogItem["code"], order: number): PlanCatalogItem => ({
  code,
  name: code,
  order,
  maxTeams: order === 0 ? 0 : 5,
  maxMembers: 30,
  monthlyCents: 3990,
  yearlyCents: 39900,
  yearlyDiscountPercent: 16.7,
});

const CATALOG = [plan("free", 0), plan("team", 1), plan("business", 2), plan("unlimited", 3)];
const TEAM_MONTHLY: SubscriptionInfo = {
  plan: "team",
  billingPeriod: "monthly",
  currentPeriodStart: "2026-12-02",
  currentPeriodEnd: "2027-01-02",
  paymentMethod: null,
  card: null,
  renewalPaymentRequired: false,
  blocked: null,
  scheduledChange: null,
};

describe("utils/plan", () => {
  it("formata reais, desconto e o equivalente mensal do anual", () => {
    expect(formatCents(3990).replace(/\s/g, " ")).toBe("R$ 39,90");
    expect(formatCents(224900).replace(/\s/g, " ")).toBe("R$ 2.249,00");
    expect(formatCents(0).replace(/\s/g, " ")).toBe("R$ 0");
    expect(formatPercent(16.7)).toBe("16,7");
    expect(formatPercent(20)).toBe("20");
    expect(monthlyEquivalentCents(39900)).toBe(3325);
    expect(monthlyEquivalentCents(95900)).toBe(7992);
    expect(monthlyEquivalentCents(224900)).toBe(18742);
  });

  it("classifica a troca pelo par (ordem, periodicidade)", () => {
    const [free, team, business] = CATALOG as [PlanCatalogItem, PlanCatalogItem, PlanCatalogItem];
    expect(classifyChange(business, "monthly", TEAM_MONTHLY, CATALOG)).toBe("upgrade");
    expect(classifyChange(free, null, TEAM_MONTHLY, CATALOG)).toBe("downgrade");
    expect(classifyChange(team, "yearly", TEAM_MONTHLY, CATALOG)).toBe("periodUp");
    expect(classifyChange(team, "monthly", TEAM_MONTHLY, CATALOG)).toBe("same");
    expect(classifyChange(team, "monthly", { ...TEAM_MONTHLY, billingPeriod: "yearly" }, CATALOG)).toBe("periodDown");
  });

  it("calcula a diferença do downgrade e as vagas livres", () => {
    expect(
      downgradeGap({ members: 37, reservedSeats: 3, teams: 7, positions: 6 }, { maxTeams: 5, maxMembers: 30, maxPositions: 3 }),
    ).toEqual({
      teamsToRemove: 2,
      membersToDeactivate: 10,
      seatsInInvitations: 3,
      positionsToRemove: 3,
    });
    expect(downgradeGap({ members: 5, reservedSeats: 0, teams: 1 }, { maxTeams: null, maxMembers: null })).toEqual({
      teamsToRemove: 0,
      membersToDeactivate: 0,
      seatsInInvitations: 0,
      positionsToRemove: 0,
    });
    // Só cargos acima do destino já bloqueiam
    expect(
      isGapBlocking(downgradeGap({ members: 2, reservedSeats: 0, teams: 0, positions: 4 }, { maxTeams: 0, maxMembers: 10, maxPositions: 3 })),
    ).toBe(true);
    expect(freeSeats(10, { members: 6, reservedSeats: 2, teams: 0 })).toBe(2);
    expect(freeSeats(10, { members: 12, reservedSeats: 0, teams: 0 })).toBe(0);
    expect(freeSeats(null, { members: 12, reservedSeats: 0, teams: 0 })).toBeNull();
  });

  it("soma meses sem fuso, limitando ao último dia do mês", () => {
    expect(addMonthsYmd("2026-12-02", 1)).toBe("2027-01-02");
    expect(addMonthsYmd("2026-12-02", 12)).toBe("2027-12-02");
    expect(addMonthsYmd("2027-01-31", 1)).toBe("2027-02-28");
    expect(addMonthsYmd("2028-01-31", 1)).toBe("2028-02-29");
  });
});
