import { PENDING_INVITE_STORAGE_KEY, RETURN_TO_STORAGE_KEY, resolvePostLoginPath } from "../authSession";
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

  it("intenção inválida ou expirada é ignorada", () => {
    localStorage.setItem(PLAN_INTENT_STORAGE_KEY, "{não é json");
    expect(resolvePostLoginPath()).toBe("/");

    savePlanIntent({ plan: "team", period: "monthly" }, new Date(Date.now() - 25 * 60 * 60 * 1000));
    expect(resolvePostLoginPath()).toBe("/");
  });
});
