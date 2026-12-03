import type { PlanCatalogItem } from "../types/plan";

/** Plano do catálogo público, sem o nome (o nome vem do i18n `plano:names.*`). */
export type PublicPlan = Omit<PlanCatalogItem, "name">;

/**
 * Catálogo de planos da landing pública (components.md §14.6). Não há endpoint público: os valores
 * espelham o catálogo fixo do backend (feature 004) — mudou lá, muda aqui. Preços em centavos;
 * `null` = ilimitado; desconto do anual sobre 12 mensais.
 */
export const PUBLIC_PLANS: readonly PublicPlan[] = [
  {
    code: "free",
    order: 0,
    maxTeams: 0,
    maxMembers: 10,
    maxPositions: 3,
    monthlyCents: 0,
    yearlyCents: 0,
    yearlyDiscountPercent: 0,
  },
  {
    code: "team",
    order: 1,
    maxTeams: 5,
    maxMembers: 30,
    maxPositions: 10,
    monthlyCents: 3990,
    yearlyCents: 39900,
    yearlyDiscountPercent: 16.7,
  },
  {
    code: "business",
    order: 2,
    maxTeams: 15,
    maxMembers: 100,
    maxPositions: 25,
    monthlyCents: 9990,
    yearlyCents: 95900,
    yearlyDiscountPercent: 20,
  },
  {
    code: "unlimited",
    order: 3,
    maxTeams: null,
    maxMembers: null,
    maxPositions: null,
    monthlyCents: 24990,
    yearlyCents: 224900,
    yearlyDiscountPercent: 25,
  },
];
