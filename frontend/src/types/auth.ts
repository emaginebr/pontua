/** Tipos de conta e sessão (API › Auth). */

/** Passo do assistente de cadastro (feature 007, research R-08). */
export type OnboardingStep = "verify" | "company" | "plan" | "payment" | "done";

/** Estado do assistente de cadastro, derivado do servidor. */
export interface OnboardingInfo {
  /** Assistente em andamento (contas antigas: `false`) */
  pending: boolean;
  /** Passo atual (contas antigas: `done`) */
  step: OnboardingStep;
  /** Empresa criada no assistente, quando já existe */
  companyId: number | null;
}

/** Dados públicos da conta. */
export interface UserInfo {
  userId: number;
  name: string;
  email: string;
  /** A conta já tem senha (troca exige a senha atual) */
  hasPassword: boolean;
  /** A conta está ligada a um login Google */
  hasGoogle: boolean;
  /** Email já validado (feature 007) */
  emailVerified: boolean;
  /** A conta precisa validar o email para usar o app (contas antigas: `false`) */
  emailVerificationRequired: boolean;
  /** Assistente de cadastro */
  onboarding: OnboardingInfo;
  /** Só no cadastro: `false` quando o envio do código falhou (a tela oferece reenviar) */
  verificationEmailSent?: boolean;
}

/** Resultado de cadastro/entrada. */
export interface AuthResult {
  /** JWT da API */
  token: string;
  /** Expiração do token (ISO UTC) */
  expiresAt: string;
  /** Conta criada nesta requisição */
  isNewUser: boolean;
  user: UserInfo;
}

/** `POST /api/auth/register` */
export interface RegisterInput {
  name: string;
  email: string;
  /** Mínimo de 8 caracteres */
  password: string;
  /** Igual a `password` (400 no campo `passwordConfirmation` quando difere) */
  passwordConfirmation: string;
  /** Token do convite (cadastro vindo de `/convite/:token`) */
  invitationToken?: string | null;
}

/** `POST /api/auth/login` */
export interface LoginInput {
  email: string;
  password: string;
}

/** `POST /api/auth/google` */
export interface GoogleLoginInput {
  /** ID token devolvido pelo Google Identity Services */
  idToken: string;
}

/** `PUT /api/auth/me` */
export interface UserUpdateInput {
  name: string;
}

/** `PUT /api/auth/me/password` — `currentPassword` obrigatório quando a conta já tem senha. */
export interface PasswordUpdateInput {
  currentPassword?: string | null;
  newPassword: string;
}

/**
 * `202` de `POST /api/auth/email-verification/send` e `PUT /api/auth/email-verification/email`.
 */
export interface VerificationSendResult {
  /** Segundos até poder reenviar */
  resendAvailableInSeconds: number;
  /** Email de destino mascarado (`a***@ex.com`) */
  sentTo: string;
}

/** `POST /api/auth/email-verification/confirm` */
export interface VerificationConfirmInput {
  /** Código de 6 dígitos */
  code: string;
}

/** `PUT /api/auth/email-verification/email` */
export interface VerificationEmailChangeInput {
  email: string;
}

/** `POST /api/auth/password/forgot` (sempre `202`) */
export interface PasswordForgotInput {
  email: string;
}

/** `POST /api/auth/password/reset` (`204`; `400 password_reset_invalid`) */
export interface PasswordResetInput {
  /** Token lido do fragmento `#token=…` */
  token: string;
  password: string;
  passwordConfirmation: string;
}

/** Sessão guardada em `localStorage` (`pontua:auth`, Princípio VI). */
export interface AuthSession {
  token: string;
  expiresAt: string;
  user: UserInfo;
}
