import { act, renderHook } from "@testing-library/react";
import { usePlanIntent } from "../../hooks/usePlanIntent";
import type { CompanyInfo } from "../../types/company";
import type { BillingPeriod, CompanyPendingPayment, PlanCode } from "../../types/plan";
import {
  PLAN_INTENT_STORAGE_KEY,
  PLAN_INTENT_TTL_MS,
  attachCompany,
  clearPlanIntent,
  contractPathFor,
  markDeferred,
  parsePlanParams,
  planCoversChoice,
  readPlanIntent,
  resolvePlanIntentNotice,
  savePlanIntent,
  signUpPathForPlan,
} from "../planIntent";
import type { PlanIntent } from "../planIntent";

const stored = () => JSON.parse(localStorage.getItem(PLAN_INTENT_STORAGE_KEY) ?? "null") as unknown;

describe("planIntent", () => {
  beforeEach(() => localStorage.clear());

  it("grava e lê a intenção na chave pontua:planIntent", () => {
    const now = new Date("2026-12-03T12:00:00Z");
    savePlanIntent({ plan: "business", period: "yearly" }, now);

    expect(stored()).toEqual({ plan: "business", period: "yearly", createdAt: "2026-12-03T12:00:00.000Z" });
    expect(readPlanIntent(now)).toEqual({ plan: "business", period: "yearly", createdAt: "2026-12-03T12:00:00.000Z" });
  });

  it("sem intenção devolve null", () => {
    expect(readPlanIntent()).toBeNull();
  });

  it("JSON inválido é removido sem erro", () => {
    localStorage.setItem(PLAN_INTENT_STORAGE_KEY, "{oops");
    expect(readPlanIntent()).toBeNull();
    expect(localStorage.getItem(PLAN_INTENT_STORAGE_KEY)).toBeNull();
  });

  it("plano free ou desconhecido é removido", () => {
    const createdAt = new Date().toISOString();
    for (const plan of ["free", "gold", 3]) {
      localStorage.setItem(PLAN_INTENT_STORAGE_KEY, JSON.stringify({ plan, period: "monthly", createdAt }));
      expect(readPlanIntent()).toBeNull();
      expect(localStorage.getItem(PLAN_INTENT_STORAGE_KEY)).toBeNull();
    }
  });

  it("periodicidade ausente ou inválida vale mensal", () => {
    localStorage.setItem(
      PLAN_INTENT_STORAGE_KEY,
      JSON.stringify({ plan: "team", period: "weekly", createdAt: new Date().toISOString() }),
    );
    expect(readPlanIntent()?.period).toBe("monthly");
  });

  it("expira 24 h depois sem companyId", () => {
    const created = new Date("2026-12-03T12:00:00Z");
    savePlanIntent({ plan: "team", period: "monthly" }, created);

    expect(readPlanIntent(new Date(created.getTime() + PLAN_INTENT_TTL_MS))).not.toBeNull();
    expect(readPlanIntent(new Date(created.getTime() + PLAN_INTENT_TTL_MS + 1))).toBeNull();
    expect(localStorage.getItem(PLAN_INTENT_STORAGE_KEY)).toBeNull();
  });

  it("com companyId não expira", () => {
    localStorage.setItem(
      PLAN_INTENT_STORAGE_KEY,
      JSON.stringify({ plan: "unlimited", period: "yearly", createdAt: "2026-01-01T00:00:00.000Z", companyId: 4 }),
    );
    expect(readPlanIntent(new Date("2026-12-03T12:00:00Z"))).toEqual({
      plan: "unlimited",
      period: "yearly",
      createdAt: "2026-01-01T00:00:00.000Z",
      companyId: 4,
    });
  });

  it("attachCompany e markDeferred completam a intenção atual", () => {
    savePlanIntent({ plan: "team", period: "monthly" });
    expect(attachCompany(9)?.companyId).toBe(9);

    const deferredAt = new Date("2026-12-03T15:00:00Z");
    const intent = markDeferred(deferredAt);
    expect(intent).toMatchObject({ plan: "team", companyId: 9, deferredAt: "2026-12-03T15:00:00.000Z" });
    expect(stored()).toMatchObject({ companyId: 9, deferredAt: "2026-12-03T15:00:00.000Z" });
  });

  it("attachCompany e markDeferred sem intenção não gravam nada", () => {
    expect(attachCompany(9)).toBeNull();
    expect(markDeferred()).toBeNull();
    expect(localStorage.getItem(PLAN_INTENT_STORAGE_KEY)).toBeNull();
  });

  it("clearPlanIntent remove a intenção", () => {
    savePlanIntent({ plan: "team", period: "monthly" });
    clearPlanIntent();
    expect(readPlanIntent()).toBeNull();
  });

  describe("parsePlanParams", () => {
    const parse = (query: string) => parsePlanParams(new URLSearchParams(query));

    it("aceita team|business|unlimited e period monthly/yearly", () => {
      expect(parse("plan=team&period=monthly")).toEqual({ plan: "team", period: "monthly" });
      expect(parse("plan=business&period=yearly")).toEqual({ plan: "business", period: "yearly" });
      expect(parse("plan=unlimited")).toEqual({ plan: "unlimited", period: "monthly" });
      // Valor de periodicidade fora do contrato (ex.: o antigo `anual`) vale mensal
      expect(parse("plan=team&period=anual")).toEqual({ plan: "team", period: "monthly" });
    });

    it("ignora Grátis, plano desconhecido ou ausente", () => {
      expect(parse("plan=free&period=yearly")).toBeNull();
      expect(parse("plan=gold")).toBeNull();
      expect(parse("period=yearly")).toBeNull();
      expect(parse("")).toBeNull();
    });
  });

  it("signUpPathForPlan monta o destino da landing", () => {
    expect(signUpPathForPlan("team", "monthly")).toBe("/signup?plan=team&period=monthly");
    expect(signUpPathForPlan("business", "yearly")).toBe("/signup?plan=business&period=yearly");
    expect(signUpPathForPlan("free", "yearly")).toBe("/signup");
  });

  it("contractPathFor monta a troca de plano (com ou sem a origem do cadastro)", () => {
    expect(contractPathFor({ plan: "team", period: "monthly" })).toBe("/company/plan/change?plan=team&period=monthly&origin=signup");
    expect(contractPathFor({ plan: "business", period: "yearly" }, false)).toBe("/company/plan/change?plan=business&period=yearly");
  });
});

describe("planCoversChoice", () => {
  it("compara só o plano: o mesmo plano em qualquer periodicidade cobre a escolha", () => {
    expect(planCoversChoice({ code: "business" }, { plan: "business" })).toBe(true);
    const monthlyBusiness = { code: "business" as const, billingPeriod: "monthly" as const };
    const yearlyBusinessChoice = { plan: "business" as const, period: "yearly" as const };
    expect(planCoversChoice(monthlyBusiness, yearlyBusinessChoice)).toBe(true);
    const yearlyTeam = { code: "team" as const, billingPeriod: "yearly" as const };
    const monthlyTeamChoice = { plan: "team" as const, period: "monthly" as const };
    expect(planCoversChoice(yearlyTeam, monthlyTeamChoice)).toBe(true);
  });

  it("plano maior cobre; plano menor (ou Grátis) não cobre", () => {
    expect(planCoversChoice({ code: "unlimited" }, { plan: "team" })).toBe(true);
    expect(planCoversChoice({ code: "business" }, { plan: "team" })).toBe(true);
    expect(planCoversChoice({ code: "team" }, { plan: "business" })).toBe(false);
    expect(planCoversChoice({ code: "business" }, { plan: "unlimited" })).toBe(false);
    expect(planCoversChoice({ code: "free" }, { plan: "team" })).toBe(false);
  });
});

describe("resolvePlanIntentNotice", () => {
  const COMPANY_ID = 7;

  interface PlanFixture {
    code: PlanCode;
    billingPeriod?: BillingPeriod | null;
    blocked?: boolean;
    pendingPayment?: CompanyPendingPayment | null;
  }

  const company = (plan: PlanFixture, isOwner = true): CompanyInfo => ({
    companyId: COMPANY_ID,
    name: "Padaria Central",
    document: null,
    timeZone: "America/Sao_Paulo",
    manualRetroDays: 30,
    owner: { memberId: 1, userId: 1, name: "Ana" },
    myAccess: {
      memberId: 1,
      isOwner,
      managedTeams: [],
      teamIds: [],
      recordsPunchesToday: true,
      teamsMigrationNotice: false,
    },
    plan: {
      name: plan.code,
      limits: { maxTeams: null, maxMembers: null },
      usage: { members: 1, reservedSeats: 0, teams: 0 },
      overLimit: false,
      scheduledChange: null,
      ...plan,
    },
    createdAt: "2026-12-01T00:00:00Z",
  });

  const intent = (overrides: Partial<PlanIntent> = {}): PlanIntent => ({
    plan: "business",
    period: "yearly",
    createdAt: "2026-12-03T12:00:00.000Z",
    companyId: COMPANY_ID,
    deferredAt: "2026-12-03T12:05:00.000Z",
    ...overrides,
  });

  it("empresa Empresa mensal + intenção Empresa anual: coberto, sem aviso e intenção limpa", () => {
    expect(resolvePlanIntentNotice(company({ code: "business", billingPeriod: "monthly" }), intent())).toEqual({
      notice: null,
      clearIntent: true,
    });
  });

  it("plano maior que a intenção: coberto e intenção limpa", () => {
    const result = resolvePlanIntentNotice(company({ code: "unlimited", billingPeriod: "monthly" }), intent());
    expect(result).toEqual({ notice: null, clearIntent: true });
  });

  it("plano menor + intenção adiada desta empresa: aviso 'deferred'", () => {
    const result = resolvePlanIntentNotice(company({ code: "team", billingPeriod: "yearly" }), intent());
    expect(result).toEqual({ notice: { kind: "deferred", plan: "business", period: "yearly" }, clearIntent: false });
  });

  it("intenção não adiada ou de outra empresa: sem aviso e sem limpar", () => {
    const free = company({ code: "free", billingPeriod: null });
    expect(resolvePlanIntentNotice(free, intent({ deferredAt: undefined }))).toEqual({ notice: null, clearIntent: false });
    expect(resolvePlanIntentNotice(free, intent({ companyId: 99 }))).toEqual({ notice: null, clearIntent: false });
    expect(resolvePlanIntentNotice(company({ code: "business" }), intent({ companyId: 99 }))).toEqual({
      notice: null,
      clearIntent: false,
    });
  });

  it("cobrança pendente tem prioridade sobre a intenção adiada", () => {
    const pendingPayment: CompanyPendingPayment = { plan: "business", billingPeriod: "monthly", status: "overdue" };
    const result = resolvePlanIntentNotice(company({ code: "free", billingPeriod: null, pendingPayment }), intent());
    expect(result).toEqual({ notice: { kind: "overdue", plan: "business", period: "monthly" }, clearIntent: false });
  });

  it("cobrança pendente com a intenção já coberta: mostra o pagamento e limpa a intenção", () => {
    const pendingPayment: CompanyPendingPayment = { plan: "unlimited", billingPeriod: "yearly", status: "pending" };
    const current = company({ code: "business", billingPeriod: "monthly", pendingPayment });
    const result = resolvePlanIntentNotice(current, intent());
    expect(result).toEqual({ notice: { kind: "pending", plan: "unlimited", period: "yearly" }, clearIntent: true });
  });

  it("não responsável, empresa bloqueada ou sem empresa: nada", () => {
    const none = { notice: null, clearIntent: false };
    expect(resolvePlanIntentNotice(company({ code: "free" }, false), intent())).toEqual(none);
    expect(resolvePlanIntentNotice(company({ code: "business", blocked: true }), intent())).toEqual(none);
    expect(resolvePlanIntentNotice(null, intent())).toEqual(none);
  });
});

describe("usePlanIntent", () => {
  beforeEach(() => localStorage.clear());

  it("reage a gravações na mesma aba", () => {
    const { result } = renderHook(() => usePlanIntent());
    expect(result.current).toBeNull();

    act(() => {
      savePlanIntent({ plan: "business", period: "yearly" });
    });
    expect(result.current).toMatchObject({ plan: "business", period: "yearly" });

    act(() => clearPlanIntent());
    expect(result.current).toBeNull();
  });

  it("reage ao evento storage de outra aba", () => {
    const { result } = renderHook(() => usePlanIntent());

    act(() => {
      localStorage.setItem(
        PLAN_INTENT_STORAGE_KEY,
        JSON.stringify({ plan: "team", period: "monthly", createdAt: new Date().toISOString() }),
      );
      window.dispatchEvent(new StorageEvent("storage", { key: PLAN_INTENT_STORAGE_KEY }));
    });
    expect(result.current).toMatchObject({ plan: "team", period: "monthly" });
  });
});
