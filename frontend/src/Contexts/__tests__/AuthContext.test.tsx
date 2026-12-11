import { act, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { AuthProvider } from "../AuthContext";
import { useAuth } from "../../hooks/useAuth";
import { apiFetch } from "../../Services/apiClient";
import {
  AUTH_STORAGE_KEY,
  COMPANY_STORAGE_KEY,
  RETURN_TO_STORAGE_KEY,
} from "../../Services/authSession";
import { offlineCache } from "../../Services/offlineCache";
import { emptyResponse, errorResponse, jsonResponse, mockFetch } from "../../test/fetchMock";
import { TEST_USER, UNVERIFIED_USER, seedSession } from "../../test/renderWithProviders";
import { paths } from "../../routes/paths";

const Probe = () => {
  const { user, isAuthenticated, sessionExpired, login, logout } = useAuth();
  return (
    <div>
      <p data-testid="status">{isAuthenticated ? `logado:${user?.name}` : "anonimo"}</p>
      <p data-testid="expired">{sessionExpired ? "expirou" : "ativa"}</p>
      <button type="button" onClick={() => void login({ email: "ana@ex.com", password: "segredo123" }).catch(() => undefined)}>
        entrar
      </button>
      <button type="button" onClick={logout}>
        sair
      </button>
    </div>
  );
};

/** Estado de validação/assistente e as ações da 007. */
const VerifyProbe = () => {
  const { user, confirmVerification, completeOnboarding } = useAuth();
  return (
    <div>
      <p data-testid="verify">{`${user?.emailVerified ? "validado" : "pendente"}:${user?.onboarding.step ?? "-"}`}</p>
      <p data-testid="required">{user?.emailVerificationRequired ? "exige" : "livre"}</p>
      <button type="button" onClick={() => void confirmVerification("123456").catch(() => undefined)}>
        validar
      </button>
      <button type="button" onClick={() => void completeOnboarding().catch(() => undefined)}>
        concluir
      </button>
    </div>
  );
};

const renderAuth = () =>
  render(
    <AuthProvider>
      <Probe />
    </AuthProvider>,
  );

describe("AuthContext", () => {
  afterEach(() => {
    window.history.replaceState({}, "", "/");
  });

  it("restaura a sessão válida guardada", () => {
    seedSession();
    renderAuth();
    expect(screen.getByTestId("status")).toHaveTextContent("logado:Ana Silva");
  });

  it("descarta a sessão expirada na abertura", () => {
    seedSession({}, new Date(Date.now() - 1000).toISOString());
    renderAuth();
    expect(screen.getByTestId("status")).toHaveTextContent("anonimo");
    expect(localStorage.getItem(AUTH_STORAGE_KEY)).toBeNull();
  });

  it("descarta sessão corrompida", () => {
    localStorage.setItem(AUTH_STORAGE_KEY, "{nao-e-json");
    renderAuth();
    expect(screen.getByTestId("status")).toHaveTextContent("anonimo");
    expect(localStorage.getItem(AUTH_STORAGE_KEY)).toBeNull();
  });

  it("entra e grava a sessão em pontua:auth", async () => {
    mockFetch([
      {
        method: "POST",
        url: "/api/auth/login",
        response: jsonResponse({
          token: "novo-token",
          expiresAt: new Date(Date.now() + 3_600_000).toISOString(),
          isNewUser: false,
          user: TEST_USER,
        }),
      },
    ]);
    renderAuth();

    await userEvent.click(screen.getByRole("button", { name: "entrar" }));

    await waitFor(() => expect(screen.getByTestId("status")).toHaveTextContent("logado:Ana Silva"));
    const stored = JSON.parse(localStorage.getItem(AUTH_STORAGE_KEY) ?? "{}") as { token?: string };
    expect(stored.token).toBe("novo-token");
  });

  it("401 limpa sessão, empresa e cache do usuário e guarda o returnTo", async () => {
    seedSession();
    localStorage.setItem(COMPANY_STORAGE_KEY, JSON.stringify({ userId: 7, companyId: 3 }));
    await offlineCache.set(7, "/api/companies", [{ companyId: 3 }]);
    window.history.replaceState({}, "", paths.history({ month: "2026-10" }));
    mockFetch([{ url: "/api/auth/me", response: errorResponse(401, "Token expirado.") }]);
    renderAuth();

    await act(async () => {
      await apiFetch("/api/auth/me").catch(() => undefined);
    });

    expect(screen.getByTestId("status")).toHaveTextContent("anonimo");
    expect(screen.getByTestId("expired")).toHaveTextContent("expirou");
    expect(localStorage.getItem(AUTH_STORAGE_KEY)).toBeNull();
    expect(localStorage.getItem(COMPANY_STORAGE_KEY)).toBeNull();
    expect(sessionStorage.getItem(RETURN_TO_STORAGE_KEY)).toBe(paths.history({ month: "2026-10" }));
    await waitFor(async () => expect(await offlineCache.get(7, "/api/companies")).toBeUndefined());
  });

  it("confirmVerification troca o token e completeOnboarding encerra o assistente (007)", async () => {
    seedSession(UNVERIFIED_USER);
    mockFetch([
      {
        method: "POST",
        url: "/api/auth/email-verification/confirm",
        response: jsonResponse({
          token: "token-validado",
          expiresAt: new Date(Date.now() + 3_600_000).toISOString(),
          isNewUser: false,
          user: { ...UNVERIFIED_USER, emailVerified: true, onboarding: { pending: true, step: "company", companyId: null } },
        }),
      },
      { method: "POST", url: "/api/auth/onboarding/complete", response: emptyResponse() },
    ]);
    render(
      <AuthProvider>
        <VerifyProbe />
      </AuthProvider>,
    );
    expect(screen.getByTestId("verify")).toHaveTextContent("pendente:verify");

    await userEvent.click(screen.getByRole("button", { name: "validar" }));
    await waitFor(() => expect(screen.getByTestId("verify")).toHaveTextContent("validado:company"));
    const stored = JSON.parse(localStorage.getItem(AUTH_STORAGE_KEY) ?? "{}") as { token?: string };
    expect(stored.token).toBe("token-validado");

    await userEvent.click(screen.getByRole("button", { name: "concluir" }));
    await waitFor(() => expect(screen.getByTestId("verify")).toHaveTextContent("validado:done"));
  });

  it("403 email_not_verified marca a conta como não validada (os guardas redirecionam)", async () => {
    seedSession();
    mockFetch([
      {
        url: "/api/companies",
        response: jsonResponse({ sucesso: false, mensagem: "Valide seu email.", erros: [], codigo: "email_not_verified" }, { status: 403 }),
      },
    ]);
    render(
      <AuthProvider>
        <VerifyProbe />
      </AuthProvider>,
    );
    expect(screen.getByTestId("verify")).toHaveTextContent("validado:done");

    await act(async () => {
      await apiFetch("/api/companies").catch(() => undefined);
    });

    expect(screen.getByTestId("verify")).toHaveTextContent("pendente:done");
    expect(screen.getByTestId("required")).toHaveTextContent("exige");
  });

  it("logout limpa a sessão sem marcar como expirada nem guardar returnTo", async () => {
    seedSession();
    localStorage.setItem(COMPANY_STORAGE_KEY, JSON.stringify({ userId: 7, companyId: 3 }));
    renderAuth();

    await userEvent.click(screen.getByRole("button", { name: "sair" }));

    expect(screen.getByTestId("status")).toHaveTextContent("anonimo");
    expect(screen.getByTestId("expired")).toHaveTextContent("ativa");
    expect(localStorage.getItem(AUTH_STORAGE_KEY)).toBeNull();
    expect(localStorage.getItem(COMPANY_STORAGE_KEY)).toBeNull();
    expect(sessionStorage.getItem(RETURN_TO_STORAGE_KEY)).toBeNull();
  });
});
