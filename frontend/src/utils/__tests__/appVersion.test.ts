import { DEV_APP_VERSION, getAppVersion } from "../appVersion";

describe("getAppVersion", () => {
  afterEach(() => {
    vi.unstubAllEnvs();
  });

  it("devolve a versão do build sem espaços", () => {
    vi.stubEnv("VITE_APP_VERSION", "  0.1.4\n");
    expect(getAppVersion()).toBe("0.1.4");
  });

  it("vazia ou só com espaços vira dev", () => {
    vi.stubEnv("VITE_APP_VERSION", "");
    expect(getAppVersion()).toBe(DEV_APP_VERSION);
    vi.stubEnv("VITE_APP_VERSION", "   ");
    expect(getAppVersion()).toBe("dev");
  });
});
