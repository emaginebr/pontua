/** Valor exibido quando o build não recebeu `VITE_APP_VERSION` (desenvolvimento local). */
export const DEV_APP_VERSION = "dev";

/**
 * Versão do app embutida no build (`VITE_APP_VERSION`, calculada pelo GitVersion no CI — ex.:
 * `0.1.4`). Vazia ou ausente = `"dev"`. Lida a cada chamada para que os testes possam usar
 * `vi.stubEnv`.
 */
export const getAppVersion = (): string => {
  const version = import.meta.env.VITE_APP_VERSION?.trim() ?? "";
  return version.length > 0 ? version : DEV_APP_VERSION;
};
