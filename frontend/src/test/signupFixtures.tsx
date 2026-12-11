import { useLocation } from "react-router-dom";
import { UNVERIFIED_USER, companyInfo, companySummary, memberInfo, planSummary } from "./renderWithProviders";
import { jsonResponse } from "./fetchMock";
import { paymentsCapability } from "./fixtures";
import type { MockRoute } from "./fetchMock";
import type { UserInfo } from "../types/auth";
import type { CompanyInfo } from "../types/company";
import type { PlanCatalogItem, PlanOverview } from "../types/plan";

/** Fixtures do assistente de cadastro (feature 007). */

/** Conta nova da 007 já validada, no passo da empresa. */
export const COMPANY_STEP_USER: UserInfo = {
  ...UNVERIFIED_USER,
  emailVerified: true,
  onboarding: { pending: true, step: "company", companyId: null },
};

/** Conta nova com a empresa criada (passos 4–6). */
export const PLAN_STEP_USER: UserInfo = {
  ...COMPANY_STEP_USER,
  onboarding: { pending: true, step: "plan", companyId: 3 },
};

export const PLANS: PlanCatalogItem[] = [
  { code: "free", name: "Grátis", order: 0, maxTeams: 0, maxMembers: 10, maxPositions: 3, monthlyCents: 0, yearlyCents: 0, yearlyDiscountPercent: 0 },
  { code: "team", name: "Equipe", order: 1, maxTeams: 5, maxMembers: 30, maxPositions: 10, monthlyCents: 3990, yearlyCents: 39900, yearlyDiscountPercent: 16.7 },
  { code: "business", name: "Empresa", order: 2, maxTeams: 15, maxMembers: 100, maxPositions: 25, monthlyCents: 9990, yearlyCents: 95900, yearlyDiscountPercent: 20 },
  { code: "unlimited", name: "Ilimitado", order: 3, maxTeams: null, maxMembers: null, maxPositions: null, monthlyCents: 24990, yearlyCents: 224900, yearlyDiscountPercent: 25 },
];

/** Plano de uma empresa recém-criada: Grátis, sem dados de cobrança. */
export const newCompanyOverview = (overrides: Partial<PlanOverview> = {}): PlanOverview => ({
  paymentMode: "sandbox",
  payments: paymentsCapability(),
  plans: PLANS,
  subscription: {
    plan: "free",
    billingPeriod: null,
    currentPeriodStart: "2026-12-04",
    currentPeriodEnd: null,
    paymentMethod: null,
    card: null,
    renewalPaymentRequired: false,
    blocked: null,
    scheduledChange: null,
  },
  usage: { members: 1, reservedSeats: 0, teams: 0, positions: 1 },
  limits: { maxTeams: 0, maxMembers: 10, maxPositions: 3 },
  overLimit: false,
  canManage: true,
  pendingPayment: null,
  savedCard: null,
  billingProfileComplete: false,
  ...overrides,
});

/** Empresa criada no passo 3, no Grátis. */
export const NEW_COMPANY: CompanyInfo = companyInfo({
  plan: planSummary({ code: "free", name: "Grátis", limits: { maxTeams: 0, maxMembers: 10, maxPositions: 3 } }),
});

/** Rotas de empresa (lista, dados e membro) da empresa 3. */
export const companyRoutes = (company: CompanyInfo = NEW_COMPANY): MockRoute[] => [
  { method: "GET", url: "/api/companies", response: jsonResponse([companySummary()]) },
  { method: "GET", url: "/api/companies/3", response: jsonResponse(company) },
  { method: "GET", url: "/api/companies/3/members/me", response: jsonResponse(memberInfo()) },
];

/** Destino de navegação que mostra o `location.state` recebido. */
export const StateProbe = ({ label }: { label: string }) => {
  const location = useLocation();
  return (
    <p>
      {label} {JSON.stringify(location.state ?? null)}
    </p>
  );
};
