import type {
  AuthResult,
  GoogleLoginInput,
  LoginInput,
  PasswordForgotInput,
  PasswordResetInput,
  PasswordUpdateInput,
  RegisterInput,
  UserInfo,
  UserUpdateInput,
  VerificationConfirmInput,
  VerificationEmailChangeInput,
  VerificationSendResult,
} from "../types/auth";
import { apiFetch } from "./apiClient";

const API_BASE = "/api/auth";

/**
 * Conta e sessão (API › Auth). Padrão de classe da skill `react-architecture`; o tratamento
 * da resposta (`handleResponse` da skill) fica centralizado no `apiClient` (research R-03).
 */
class AuthService {
  /**
   * Cria a conta e já devolve a sessão (`201 AuthResult`; 409 e-mail em uso). Sem convite
   * correspondente, a conta nasce com validação de email exigida e assistente pendente (007).
   */
  async register(data: RegisterInput): Promise<AuthResult> {
    return apiFetch<AuthResult>(`${API_BASE}/register`, {
      method: "POST",
      body: data,
      authenticated: false,
      allowOffline: true,
    });
  }

  /** Entra com e-mail e senha (401 "E-mail ou senha inválidos."). */
  async login(data: LoginInput): Promise<AuthResult> {
    return apiFetch<AuthResult>(`${API_BASE}/login`, {
      method: "POST",
      body: data,
      authenticated: false,
      allowOffline: true,
    });
  }

  /** Entra (ou cria a conta) com o ID token do Google. */
  async loginWithGoogle(data: GoogleLoginInput): Promise<AuthResult> {
    return apiFetch<AuthResult>(`${API_BASE}/google`, {
      method: "POST",
      body: data,
      authenticated: false,
      allowOffline: true,
    });
  }

  /** Dados da conta do usuário logado. */
  async me(): Promise<UserInfo> {
    return apiFetch<UserInfo>(`${API_BASE}/me`);
  }

  /** Atualiza o nome. */
  async updateName(data: UserUpdateInput): Promise<UserInfo> {
    return apiFetch<UserInfo>(`${API_BASE}/me`, { method: "PUT", body: data });
  }

  /**
   * Troca ou define a senha. Encerra as outras sessões (`sv`) e devolve `200 AuthResult` com o
   * token novo para a sessão atual continuar (007).
   */
  async updatePassword(data: PasswordUpdateInput): Promise<AuthResult> {
    return apiFetch<AuthResult>(`${API_BASE}/me/password`, { method: "PUT", body: data });
  }

  /**
   * (Re)envia o código de validação (`202`). `429 verification_resend_too_soon`/
   * `verification_hourly_limit` com `retryAfterSeconds`; `503 email_unavailable`;
   * `409 email_already_verified`.
   */
  async sendVerification(): Promise<VerificationSendResult> {
    return apiFetch<VerificationSendResult>(`${API_BASE}/email-verification/send`, { method: "POST" });
  }

  /**
   * Valida o código e devolve a sessão com o token novo, sem a restrição de email.
   * `400 verification_code_invalid { attemptsLeft }`/`verification_code_expired`/`verification_code_locked`.
   */
  async confirmVerification(code: string): Promise<AuthResult> {
    const body: VerificationConfirmInput = { code };
    return apiFetch<AuthResult>(`${API_BASE}/email-verification/confirm`, { method: "POST", body });
  }

  /** Troca o email ainda não validado e envia um código novo (`409 email_in_use`). */
  async changeVerificationEmail(email: string): Promise<VerificationSendResult> {
    const body: VerificationEmailChangeInput = { email };
    return apiFetch<VerificationSendResult>(`${API_BASE}/email-verification/email`, { method: "PUT", body });
  }

  /** Pede o link de redefinição (sempre `202`, exista ou não a conta). */
  async forgotPassword(email: string): Promise<void> {
    const body: PasswordForgotInput = { email };
    await apiFetch<void>(`${API_BASE}/password/forgot`, {
      method: "POST",
      body,
      authenticated: false,
      allowOffline: true,
    });
  }

  /** Redefine a senha com o token do link (`204`; `400 password_reset_invalid`). */
  async resetPassword(data: PasswordResetInput): Promise<void> {
    await apiFetch<void>(`${API_BASE}/password/reset`, {
      method: "POST",
      body: data,
      authenticated: false,
      allowOffline: true,
    });
  }

  /** Encerra o assistente de cadastro (`204`, idempotente). */
  async completeOnboarding(): Promise<void> {
    await apiFetch<void>(`${API_BASE}/onboarding/complete`, { method: "POST" });
  }
}

export const authService = new AuthService();
export default AuthService;
