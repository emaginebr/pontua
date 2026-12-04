import { vi } from "vitest";
import {
  ApiError,
  apiFetch,
  isEmailNotVerifiedError,
  isRateLimitedError,
  setEmailNotVerifiedHandler,
} from "../apiClient";
import { AUTH_STORAGE_KEY, readStoredSession } from "../authSession";
import { authService } from "../authService";
import { emptyResponse, errorResponse, jsonResponse, mockFetch } from "../../test/fetchMock";
import { TEST_USER, UNVERIFIED_USER, seedSession } from "../../test/renderWithProviders";
import type { AuthResult } from "../../types/auth";

const authResult = (overrides: Partial<AuthResult> = {}): AuthResult => ({
  token: "token-novo",
  expiresAt: new Date(Date.now() + 3_600_000).toISOString(),
  isNewUser: false,
  user: TEST_USER,
  ...overrides,
});

/** Envelope de erro com `codigo` e campos extras (feature 007). */
const coded = (status: number, codigo: string, extra: Record<string, unknown> = {}, headers?: Record<string, string>) =>
  jsonResponse({ sucesso: false, mensagem: `erro ${codigo}`, erros: [], codigo, ...extra }, { status, headers });

const catchError = async (promise: Promise<unknown>): Promise<unknown> => promise.then(() => undefined, (err: unknown) => err);

describe("authService (feature 007)", () => {
  afterEach(() => {
    setEmailNotVerifiedHandler(null);
  });

  it("register envia a confirmação e o convite opcional, sem Bearer, e devolve o estado do assistente", async () => {
    seedSession();
    const api = mockFetch([
      {
        method: "POST",
        url: "/api/auth/register",
        response: jsonResponse(authResult({ isNewUser: true, user: { ...UNVERIFIED_USER, verificationEmailSent: false } }), {
          status: 201,
        }),
      },
    ]);

    const result = await authService.register({
      name: "Ana",
      email: "ana@ex.com",
      password: "segredo123",
      passwordConfirmation: "segredo123",
      invitationToken: "conv-1",
    });

    const request = api.requestsTo("/api/auth/register", "POST")[0];
    expect(request?.body).toEqual({
      name: "Ana",
      email: "ana@ex.com",
      password: "segredo123",
      passwordConfirmation: "segredo123",
      invitationToken: "conv-1",
    });
    expect(request?.headers.get("Authorization")).toBeNull();
    expect(result.user.onboarding).toEqual({ pending: true, step: "verify", companyId: null });
    expect(result.user.emailVerificationRequired).toBe(true);
    expect(result.user.verificationEmailSent).toBe(false);
  });

  it("sendVerification e changeVerificationEmail são autenticados e devolvem o prazo de reenvio", async () => {
    seedSession(UNVERIFIED_USER);
    const sent = { resendAvailableInSeconds: 60, sentTo: "a***@ex.com" };
    const api = mockFetch([
      { method: "POST", url: "/api/auth/email-verification/send", response: jsonResponse(sent, { status: 202 }) },
      {
        method: "PUT",
        url: "/api/auth/email-verification/email",
        response: jsonResponse({ resendAvailableInSeconds: 60, sentTo: "n***@ex.com" }, { status: 202 }),
      },
    ]);

    await expect(authService.sendVerification()).resolves.toEqual(sent);
    await expect(authService.changeVerificationEmail("novo@ex.com")).resolves.toEqual({
      resendAvailableInSeconds: 60,
      sentTo: "n***@ex.com",
    });

    expect(api.requestsTo("/api/auth/email-verification/send")[0]?.headers.get("Authorization")).toBe(
      "Bearer token-de-teste",
    );
    expect(api.requestsTo("/api/auth/email-verification/email", "PUT")[0]?.body).toEqual({ email: "novo@ex.com" });
  });

  it("429 vira erro tipado com retryAfterSeconds (do corpo ou do header Retry-After)", async () => {
    seedSession(UNVERIFIED_USER);
    const api = mockFetch([
      {
        method: "POST",
        url: "/api/auth/email-verification/send",
        response: coded(429, "verification_resend_too_soon", { retryAfterSeconds: 42 }),
        once: true,
      },
    ]);

    const tooSoon = await catchError(authService.sendVerification());
    expect(isRateLimitedError(tooSoon)).toBe(true);
    expect((tooSoon as ApiError).retryAfterSeconds).toBe(42);
    expect((tooSoon as ApiError).codigo).toBe("verification_resend_too_soon");

    api.use({
      method: "POST",
      url: "/api/auth/email-verification/send",
      response: coded(429, "verification_hourly_limit", {}, { "Retry-After": "1800" }),
    });
    const hourly = await catchError(authService.sendVerification());
    expect(isRateLimitedError(hourly)).toBe(true);
    expect((hourly as ApiError).retryAfterSeconds).toBe(1800);

    // Sem prazo informado não é tratado como limite com contagem
    api.use({ method: "POST", url: "/api/auth/email-verification/send", response: coded(429, "outro") });
    expect(isRateLimitedError(await catchError(authService.sendVerification()))).toBe(false);
  });

  it("confirmVerification envia o código, devolve o token novo e expõe attemptsLeft no erro", async () => {
    seedSession(UNVERIFIED_USER);
    const api = mockFetch([
      {
        method: "POST",
        url: "/api/auth/email-verification/confirm",
        response: coded(400, "verification_code_invalid", { attemptsLeft: 3 }),
        once: true,
      },
      {
        method: "POST",
        url: "/api/auth/email-verification/confirm",
        response: jsonResponse(authResult({ user: { ...UNVERIFIED_USER, emailVerified: true } })),
      },
    ]);

    const invalid = await catchError(authService.confirmVerification("000000"));
    expect(invalid).toBeInstanceOf(ApiError);
    expect((invalid as ApiError).attemptsLeft).toBe(3);
    expect((invalid as ApiError).codigo).toBe("verification_code_invalid");

    const result = await authService.confirmVerification("123456");
    expect(result.token).toBe("token-novo");
    expect(result.user.emailVerified).toBe(true);
    expect(api.requestsTo("/api/auth/email-verification/confirm")[1]?.body).toEqual({ code: "123456" });
  });

  it("forgotPassword e resetPassword são anônimos; 202/204 resolvem sem dado", async () => {
    const api = mockFetch([
      { method: "POST", url: "/api/auth/password/forgot", response: emptyResponse({ status: 202 }) },
      { method: "POST", url: "/api/auth/password/reset", response: emptyResponse() },
    ]);

    await expect(authService.forgotPassword("ana@ex.com")).resolves.toBeUndefined();
    await expect(
      authService.resetPassword({ token: "tok", password: "novasenha1", passwordConfirmation: "novasenha1" }),
    ).resolves.toBeUndefined();

    const forgot = api.requestsTo("/api/auth/password/forgot")[0];
    expect(forgot?.body).toEqual({ email: "ana@ex.com" });
    expect(forgot?.headers.get("Authorization")).toBeNull();
    const reset = api.requestsTo("/api/auth/password/reset")[0];
    expect(reset?.body).toEqual({ token: "tok", password: "novasenha1", passwordConfirmation: "novasenha1" });
    expect(reset?.headers.get("Authorization")).toBeNull();
  });

  it("resetPassword com token inválido rejeita com password_reset_invalid", async () => {
    mockFetch([{ method: "POST", url: "/api/auth/password/reset", response: coded(400, "password_reset_invalid") }]);

    const err = await catchError(
      authService.resetPassword({ token: "velho", password: "novasenha1", passwordConfirmation: "novasenha1" }),
    );
    expect((err as ApiError).codigo).toBe("password_reset_invalid");
  });

  it("completeOnboarding faz POST autenticado (204) e updatePassword devolve AuthResult", async () => {
    seedSession();
    const api = mockFetch([
      { method: "POST", url: "/api/auth/onboarding/complete", response: emptyResponse() },
      { method: "PUT", url: "/api/auth/me/password", response: jsonResponse(authResult()) },
    ]);

    await expect(authService.completeOnboarding()).resolves.toBeUndefined();
    expect(api.requestsTo("/api/auth/onboarding/complete")[0]?.headers.get("Authorization")).toBe("Bearer token-de-teste");

    const result = await authService.updatePassword({ currentPassword: "antiga123", newPassword: "novasenha1" });
    expect(result.token).toBe("token-novo");
  });

  it("403 email_not_verified vira erro tipado e avisa o handler só em chamada autenticada", async () => {
    seedSession(UNVERIFIED_USER);
    const onBlocked = vi.fn();
    setEmailNotVerifiedHandler(onBlocked);
    mockFetch([
      { method: "GET", url: "/api/companies", response: coded(403, "email_not_verified") },
      { method: "POST", url: "/api/auth/login", response: coded(403, "email_not_verified") },
      { method: "GET", url: "/api/companies/3", response: errorResponse(403, "Sem acesso.") },
    ]);

    const blocked = await catchError(apiFetch("/api/companies"));
    expect(isEmailNotVerifiedError(blocked)).toBe(true);
    expect(onBlocked).toHaveBeenCalledTimes(1);

    await catchError(authService.login({ email: "ana@ex.com", password: "segredo123" }));
    expect(onBlocked).toHaveBeenCalledTimes(1);

    // Outro 403 (sem o código) não é bloqueio por email
    const other = await catchError(apiFetch("/api/companies/3"));
    expect(isEmailNotVerifiedError(other)).toBe(false);
    expect(onBlocked).toHaveBeenCalledTimes(1);
  });

  it("sessão gravada antes da 007 é lida como conta antiga (sem exigência, assistente encerrado)", () => {
    const legacyUser = { userId: 7, name: "Ana", email: "ana@ex.com", hasPassword: true, hasGoogle: false };
    localStorage.setItem(
      AUTH_STORAGE_KEY,
      JSON.stringify({ token: "t", expiresAt: new Date(Date.now() + 3_600_000).toISOString(), user: legacyUser }),
    );

    expect(readStoredSession()?.user).toEqual({
      ...legacyUser,
      emailVerified: true,
      emailVerificationRequired: false,
      onboarding: { pending: false, step: "done", companyId: null },
    });
  });
});
