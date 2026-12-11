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
import { paths } from "../../routes/paths";

describe("resolvePostLoginPath (feature 006, R-03)", () => {
  it("com plano escolhido na landing, segue para /subscribe (antes da rota pedida e da guardada)", () => {
    savePlanIntent({ plan: "business", period: "yearly" });
    sessionStorage.setItem(RETURN_TO_STORAGE_KEY, paths.history());

    expect(resolvePostLoginPath(paths.company())).toBe(paths.subscribe());
    // A intenção continua para a contratação
    expect(readPlanIntent()?.plan).toBe("business");
  });

  it("convite pendente tem prioridade e descarta a escolha de plano", () => {
    savePlanIntent({ plan: "team", period: "monthly" });
    sessionStorage.setItem(PENDING_INVITE_STORAGE_KEY, "abc123");

    expect(resolvePostLoginPath()).toBe(paths.invite("abc123"));
    expect(localStorage.getItem(PLAN_INTENT_STORAGE_KEY)).toBeNull();
  });

  it("intenção adiada (\"Pagar depois\") não desvia o login: o aviso da tela inicial cuida dela", () => {
    savePlanIntent({ plan: "team", period: "monthly" });
    attachCompany(3);
    markDeferred();

    expect(resolvePostLoginPath()).toBe(paths.app());
    expect(readPlanIntent()).not.toBeNull();
  });

  it("sem intenção mantém o comportamento atual: rota pedida → rota guardada → tela inicial /app", () => {
    expect(resolvePostLoginPath(paths.history())).toBe(paths.history());
    sessionStorage.setItem(RETURN_TO_STORAGE_KEY, paths.company());
    expect(resolvePostLoginPath(paths.signup())).toBe(paths.company());
    // Entradas públicas (`/login`, `/signup*`) nunca são destino de volta
    expect(resolvePostLoginPath(paths.login())).toBe(paths.app());
    expect(resolvePostLoginPath(paths.signupPlan())).toBe(paths.app());
    expect(resolvePostLoginPath()).toBe(paths.app());
  });

  it("intenção inválida ou expirada é ignorada (feature 006)", () => {
    localStorage.setItem(PLAN_INTENT_STORAGE_KEY, "{não é json");
    expect(resolvePostLoginPath()).toBe(paths.app());

    savePlanIntent({ plan: "team", period: "monthly" }, new Date(Date.now() - 25 * 60 * 60 * 1000));
    expect(resolvePostLoginPath()).toBe(paths.app());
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

    expect(resolvePostLoginPath(null, UNVERIFIED_USER)).toBe(paths.signupVerify());
    // O convite fica guardado para depois da validação
    expect(sessionStorage.getItem(PENDING_INVITE_STORAGE_KEY)).toBe("abc123");
  });

  it("convite pendente vence o assistente pendente", () => {
    sessionStorage.setItem(PENDING_INVITE_STORAGE_KEY, "abc123");
    expect(resolvePostLoginPath(null, pending("company"))).toBe(paths.invite("abc123"));
  });

  it("assistente pendente vence a escolha de plano da landing e a rota pedida", () => {
    savePlanIntent({ plan: "team", period: "monthly" });
    expect(resolvePostLoginPath(paths.history(), pending("company"))).toBe(paths.signupCompany());
    expect(resolvePostLoginPath(paths.history(), pending("plan", 3))).toBe(paths.signupPlan());
    expect(resolvePostLoginPath(null, pending("payment", 3))).toBe(paths.signupPayment());
    // A escolha continua para o passo 4
    expect(readPlanIntent()?.plan).toBe("team");
  });

  it("conta antiga (sem exigência, assistente encerrado) mantém o comportamento atual", () => {
    expect(resolvePostLoginPath(paths.history(), TEST_USER)).toBe(paths.history());
  });

  it("guarda dos passos: validação e empresa só no próprio passo; 4–6 navegáveis entre si", () => {
    expect(signupRedirect(UNVERIFIED_USER, paths.signupCompany())).toBe(paths.signupVerify());
    expect(signupRedirect(UNVERIFIED_USER, paths.signupVerify())).toBeNull();
    expect(signupRedirect(pending("company"), paths.signupVerify())).toBe(paths.signupCompany());
    expect(signupRedirect(pending("company"), paths.signupPlan())).toBe(paths.signupCompany());
    expect(signupRedirect(pending("plan", 3), paths.signupCompany())).toBe(paths.signupPlan());
    expect(signupRedirect(pending("plan", 3), paths.signupPayment())).toBeNull();
    expect(signupRedirect(pending("payment", 3), paths.signupDone())).toBeNull();
    expect(signupRedirect(TEST_USER, paths.signupPlan())).toBe(paths.app());
    sessionStorage.setItem(PENDING_INVITE_STORAGE_KEY, "abc123");
    expect(signupRedirect(TEST_USER, paths.signupCompany())).toBe(paths.invite("abc123"));
  });

  it("passo pendente: \"verify\" com o email já validado segue para a empresa", () => {
    expect(pendingSignupPath(pending("verify"))).toBe(paths.signupCompany());
    expect(pendingSignupPath(TEST_USER)).toBeNull();
  });
});
