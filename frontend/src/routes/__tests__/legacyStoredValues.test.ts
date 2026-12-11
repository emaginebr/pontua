import { RETURN_TO_STORAGE_KEY, consumeReturnTo, translateStoredReturnTo } from "../../Services/authSession";
import { PLAN_INTENT_STORAGE_KEY, readPlanIntent } from "../../utils/planIntent";

/** Valores gravados no aparelho antes da feature 009 (contracts/ui-routes.md §2, R-05, T023). */
describe("valores gravados antes da mudança de endereços", () => {
  afterEach(() => {
    sessionStorage.clear();
    localStorage.clear();
  });

  it("`pontua:returnTo` antigo vira o endereço novo ao ser lido no login", async () => {
    sessionStorage.setItem(RETURN_TO_STORAGE_KEY, "/empresa/membros?situacao=inativos");

    await translateStoredReturnTo();

    expect(sessionStorage.getItem(RETURN_TO_STORAGE_KEY)).toBe("/company/members?status=inactive");
    expect(consumeReturnTo()).toBe("/company/members?status=inactive");
  });

  it("`pontua:returnTo` antigo de entrada (`/cadastro…`) é descartado", async () => {
    sessionStorage.setItem(RETURN_TO_STORAGE_KEY, "/cadastro/plano");

    await translateStoredReturnTo();

    expect(sessionStorage.getItem(RETURN_TO_STORAGE_KEY)).toBeNull();
  });

  it("`pontua:returnTo` já novo, externo ou ausente fica como está", async () => {
    await translateStoredReturnTo();
    expect(sessionStorage.getItem(RETURN_TO_STORAGE_KEY)).toBeNull();

    sessionStorage.setItem(RETURN_TO_STORAGE_KEY, "/history?month=2026-11");
    await translateStoredReturnTo();
    expect(sessionStorage.getItem(RETURN_TO_STORAGE_KEY)).toBe("/history?month=2026-11");

    sessionStorage.setItem(RETURN_TO_STORAGE_KEY, "//evil.example/historico");
    await translateStoredReturnTo();
    expect(sessionStorage.getItem(RETURN_TO_STORAGE_KEY)).toBe("//evil.example/historico");
    expect(consumeReturnTo()).toBeNull();
  });

  it("`pontua:planIntent` com a periodicidade antiga (`anual`) vale anual", () => {
    localStorage.setItem(
      PLAN_INTENT_STORAGE_KEY,
      JSON.stringify({ plan: "team", period: "anual", createdAt: new Date().toISOString() }),
    );

    expect(readPlanIntent()?.period).toBe("yearly");
  });
});
