import {
  PENDING_INVITE_STORAGE_KEY,
  RETURN_TO_STORAGE_KEY,
  pendingSignupPath,
  resolvePostLoginPath,
  signupRedirect,
} from "../authSession";
import { TEST_USER, UNVERIFIED_USER } from "../../test/renderWithProviders";
import type { UserInfo } from "../../types/auth";
import { PLAN_INTENT_STORAGE_KEY, attachCompany, markDeferred, readPlanIntent, savePlanIntent } from "../../utils/planIntent";

describe("resolvePostLoginPath (feature 006, R-03)", () => {
  it("com plano escolhido na landing, segue para /contratar (antes da rota pedida e da guardada)", () => {
    savePlanIntent({ plan: "business", period: "yearly" });
    sessionStorage.setItem(RETURN_TO_STORAGE_KEY, "/historico");

    expect(resolvePostLoginPath("/empresa")).toBe("/contratar");
    // A intenção continua para a contratação
    expect(readPlanIntent()?.plan).toBe("business");
  });

  it("convite pendente tem prioridade e descarta a escolha de plano", () => {
    savePlanIntent({ plan: "team", period: "monthly" });
    sessionStorage.setItem(PENDING_INVITE_STORAGE_KEY, "abc123");

    expect(resolvePostLoginPath()).toBe("/convite/abc123");
    expect(localStorage.getItem(PLAN_INTENT_STORAGE_KEY)).toBeNull();
  });

  it("intenção adiada (\"Pagar depois\") não desvia o login: o aviso da tela inicial cuida dela", () => {
    savePlanIntent({ plan: "team", period: "monthly" });
    attachCompany(3);
    markDeferred();

    expect(resolvePostLoginPath()).toBe("/");
    expect(readPlanIntent()).not.toBeNull();
  });

  it("sem intenção mantém o comportamento atual: rota pedida → rota guardada → ponto", () => {
    expect(resolvePostLoginPath("/historico")).toBe("/historico");
    sessionStorage.setItem(RETURN_TO_STORAGE_KEY, "/empresa");
    expect(resolvePostLoginPath("/cadastro")).toBe("/empresa");
    expect(resolvePostLoginPath()).toBe("/");
  });

  it("intenção inválida ou expirada é ignorada (feature 006)", () => {
    localStorage.setItem(PLAN_INTENT_STORAGE_KEY, "{não é json");
    expect(resolvePostLoginPath()).toBe("/");

    savePlanIntent({ plan: "team", period: "monthly" }, new Date(Date.now() - 25 * 60 * 60 * 1000));
    expect(resolvePostLoginPath()).toBe("/");
  });
});

describe("resolvePostLoginPath e guardas do assistente (feature 007, contracts/ui-routes.md)", () => {
  const pending = (step: UserInfo["onboarding"]["step"], companyId: number | null = null): UserInfo => ({
    ...UNVERIFIED_USER,
    emailVerified: true,
    onboarding: { pending: true, step, companyId },
  });

  it("email não validado vai para a validação, antes do convite e da escolha de plano", () => {
    savePlanIntent({ plan: "team", period: "monthly" });
    sessionStorage.setItem(PENDING_INVITE_STORAGE_KEY, "abc123");

    expect(resolvePostLoginPath(null, UNVERIFIED_USER)).toBe("/cadastro/verificar");
    // O convite fica guardado para depois da validação
    expect(sessionStorage.getItem(PENDING_INVITE_STORAGE_KEY)).toBe("abc123");
  });

  it("convite pendente vence o assistente pendente", () => {
    sessionStorage.setItem(PENDING_INVITE_STORAGE_KEY, "abc123");
    expect(resolvePostLoginPath(null, pending("company"))).toBe("/convite/abc123");
  });

  it("assistente pendente vence a escolha de plano da landing e a rota pedida", () => {
    savePlanIntent({ plan: "team", period: "monthly" });
    expect(resolvePostLoginPath("/historico", pending("company"))).toBe("/cadastro/empresa");
    expect(resolvePostLoginPath("/historico", pending("plan", 3))).toBe("/cadastro/plano");
    expect(resolvePostLoginPath(null, pending("payment", 3))).toBe("/cadastro/pagamento");
    // A escolha continua para o passo 4
    expect(readPlanIntent()?.plan).toBe("team");
  });

  it("conta antiga (sem exigência, assistente encerrado) mantém o comportamento atual", () => {
    expect(resolvePostLoginPath("/historico", TEST_USER)).toBe("/historico");
  });

  it("guarda dos passos: validação e empresa só no próprio passo; 4–6 navegáveis entre si", () => {
    expect(signupRedirect(UNVERIFIED_USER, "/cadastro/empresa")).toBe("/cadastro/verificar");
    expect(signupRedirect(UNVERIFIED_USER, "/cadastro/verificar")).toBeNull();
    expect(signupRedirect(pending("company"), "/cadastro/verificar")).toBe("/cadastro/empresa");
    expect(signupRedirect(pending("company"), "/cadastro/plano")).toBe("/cadastro/empresa");
    expect(signupRedirect(pending("plan", 3), "/cadastro/empresa")).toBe("/cadastro/plano");
    expect(signupRedirect(pending("plan", 3), "/cadastro/pagamento")).toBeNull();
    expect(signupRedirect(pending("payment", 3), "/cadastro/concluir")).toBeNull();
    expect(signupRedirect(TEST_USER, "/cadastro/plano")).toBe("/");
    sessionStorage.setItem(PENDING_INVITE_STORAGE_KEY, "abc123");
    expect(signupRedirect(TEST_USER, "/cadastro/empresa")).toBe("/convite/abc123");
  });

  it("passo pendente: \"verify\" com o email já validado segue para a empresa", () => {
    expect(pendingSignupPath(pending("verify"))).toBe("/cadastro/empresa");
    expect(pendingSignupPath(TEST_USER)).toBeNull();
  });
});
