import { createContext, useCallback, useEffect, useMemo, useRef, useState } from "react";
import type { ReactNode } from "react";
import { setEmailNotVerifiedHandler, setUnauthorizedHandler, toErrorMessage } from "../Services/apiClient";
import {
  AUTH_STORAGE_KEY,
  clearStoredCompany,
  clearStoredSession,
  normalizeUserInfo,
  readStoredSession,
  saveReturnTo,
  writeStoredSession,
} from "../Services/authSession";
import { authService } from "../Services/authService";
import { offlineCache } from "../Services/offlineCache";
import type {
  AuthResult,
  AuthSession,
  GoogleLoginInput,
  LoginInput,
  OnboardingInfo,
  PasswordResetInput,
  PasswordUpdateInput,
  RegisterInput,
  UserInfo,
  VerificationSendResult,
} from "../types/auth";

/** Maior atraso aceito por `setTimeout` (~24,8 dias). */
const MAX_TIMEOUT_MS = 2_147_483_647;

type LogoutListener = (userId: number) => void;

export interface AuthContextType {
  // Estado
  user: UserInfo | null;
  token: string | null;
  expiresAt: string | null;
  isAuthenticated: boolean;
  loading: boolean;
  error: string | null;
  /** A sessão terminou sozinha (expiração/401): a tela de entrada mostra o aviso */
  sessionExpired: boolean;
  // Métodos
  register: (data: RegisterInput) => Promise<AuthResult>;
  login: (data: LoginInput) => Promise<AuthResult>;
  loginWithGoogle: (idToken: string) => Promise<AuthResult>;
  logout: () => void;
  updateName: (name: string) => Promise<UserInfo>;
  /** Troca/define a senha e aplica o token novo (as outras sessões são encerradas) */
  updatePassword: (data: PasswordUpdateInput) => Promise<AuthResult>;
  refreshMe: () => Promise<UserInfo>;
  /** (Re)envia o código de validação do email */
  sendVerification: () => Promise<VerificationSendResult>;
  /** Valida o código e troca o token pelo novo, sem a restrição de email */
  confirmVerification: (code: string) => Promise<AuthResult>;
  /** Troca o email ainda não validado e envia código novo */
  changeVerificationEmail: (email: string) => Promise<VerificationSendResult>;
  /** Pede o link de redefinição de senha (anônimo, resposta sempre genérica) */
  forgotPassword: (email: string) => Promise<void>;
  /** Redefine a senha com o token do link (anônimo) */
  resetPassword: (data: PasswordResetInput) => Promise<void>;
  /** Encerra o assistente de cadastro */
  completeOnboarding: () => Promise<void>;
  /**
   * Atualiza só no aparelho o passo do assistente (ex.: empresa criada → `plan`), sem esperar o
   * `GET me`; a próxima leitura do servidor continua sendo a fonte da verdade
   */
  updateOnboarding: (patch: Partial<OnboardingInfo>) => void;
  /**
   * Troca a sessão pelo `AuthResult` devolvido por outra rota (ex.: aceite de convite que validou
   * o email — token novo sem a restrição, feature 007)
   */
  startSession: (result: AuthResult) => void;
  /**
   * Avisa quando a sessão de um usuário termina (caches de leitura). A fila de marcações offline
   * não escuta este evento: ela nunca é apagada no logout/401 (research R-07 › Atualização).
   */
  onLogout: (listener: LogoutListener) => () => void;
  clearError: () => void;
  clearSessionExpired: () => void;
}

const AuthContext = createContext<AuthContextType | undefined>(undefined);

const toSession = (result: AuthResult): AuthSession => ({
  token: result.token,
  expiresAt: result.expiresAt,
  user: normalizeUserInfo(result.user),
});

/** Rota atual relativa ao `basename` do roteador (para `returnTo`). */
const currentInternalPath = (): string => {
  const basename = (import.meta.env.VITE_SITE_BASENAME ?? "").replace(/\/+$/, "");
  const { pathname, search } = window.location;
  const path = basename && pathname.startsWith(basename) ? pathname.slice(basename.length) || "/" : pathname;
  return `${path}${search}`;
};

/**
 * Sessão JWT (research R-04, Princípio VI): `localStorage` `pontua:auth`, restaurada na abertura
 * (descarta a vencida), derrubada no 401 ou na expiração com `pontua:returnTo` guardado.
 */
export const AuthProvider = ({ children }: { children: ReactNode }) => {
  const [session, setSession] = useState<AuthSession | null>(() => readStoredSession());
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [sessionExpired, setSessionExpired] = useState(false);
  const sessionRef = useRef<AuthSession | null>(session);
  const logoutListeners = useRef(new Set<LogoutListener>());

  const applySession = useCallback((next: AuthSession | null) => {
    sessionRef.current = next;
    setSession(next);
  }, []);

  const handleError = useCallback((err: unknown): never => {
    setError(toErrorMessage(err));
    throw err;
  }, []);

  /**
   * Limpa a sessão do usuário que saiu (sessão, empresa, cache de leitura, ouvintes). A fila de
   * marcações offline fica guardada para o próximo acesso dele (research R-07 › Atualização).
   */
  const endSession = useCallback(() => {
    const previous = sessionRef.current;
    clearStoredSession();
    clearStoredCompany();
    if (previous) {
      void offlineCache.clearUser(previous.user.userId);
      logoutListeners.current.forEach((listener) => listener(previous.user.userId));
    }
    applySession(null);
  }, [applySession]);

  /** Sessão recusada (401) ou vencida: guarda onde estava e volta para a entrada. */
  const expireSession = useCallback(() => {
    if (!sessionRef.current) return;
    saveReturnTo(currentInternalPath());
    endSession();
    setSessionExpired(true);
  }, [endSession]);

  // Qualquer 401 em chamada autenticada derruba a sessão
  useEffect(() => {
    setUnauthorizedHandler(expireSession);
    return () => setUnauthorizedHandler(null);
  }, [expireSession]);

  // Expira com o app aberto
  useEffect(() => {
    if (!session) return undefined;
    const remaining = Date.parse(session.expiresAt) - Date.now();
    if (Number.isNaN(remaining) || remaining <= 0) {
      expireSession();
      return undefined;
    }
    if (remaining > MAX_TIMEOUT_MS) return undefined;
    const timer = window.setTimeout(expireSession, remaining);
    return () => window.clearTimeout(timer);
  }, [session, expireSession]);

  // Outras abas: entrar/sair em uma reflete nas demais
  useEffect(() => {
    const onStorage = (event: StorageEvent) => {
      if (event.key !== null && event.key !== AUTH_STORAGE_KEY) return;
      applySession(readStoredSession());
    };
    window.addEventListener("storage", onStorage);
    return () => window.removeEventListener("storage", onStorage);
  }, [applySession]);

  const startSession = useCallback(
    (result: AuthResult) => {
      const previous = sessionRef.current;
      // Outra pessoa entrando no mesmo aparelho não herda a empresa ativa
      if (previous && previous.user.userId !== result.user.userId) clearStoredCompany();
      const next = toSession(result);
      writeStoredSession(next);
      setSessionExpired(false);
      applySession(next);
    },
    [applySession],
  );

  const runAuth = useCallback(
    async (action: () => Promise<AuthResult>): Promise<AuthResult> => {
      try {
        setLoading(true);
        setError(null);
        const result = await action();
        startSession(result);
        return result;
      } catch (err) {
        return handleError(err);
      } finally {
        setLoading(false);
      }
    },
    [startSession, handleError],
  );

  const register = useCallback((data: RegisterInput) => runAuth(() => authService.register(data)), [runAuth]);

  const login = useCallback((data: LoginInput) => runAuth(() => authService.login(data)), [runAuth]);

  const loginWithGoogle = useCallback(
    (idToken: string) => {
      const data: GoogleLoginInput = { idToken };
      return runAuth(() => authService.loginWithGoogle(data));
    },
    [runAuth],
  );

  const logout = useCallback(() => {
    endSession();
    setError(null);
    setSessionExpired(false);
  }, [endSession]);

  /** Atualiza o usuário da sessão guardada. */
  const replaceUser = useCallback(
    (user: UserInfo) => {
      const current = sessionRef.current;
      if (!current) return;
      const next: AuthSession = { ...current, user: normalizeUserInfo(user) };
      writeStoredSession(next);
      applySession(next);
    },
    [applySession],
  );

  const updateName = useCallback(
    async (name: string): Promise<UserInfo> => {
      try {
        setLoading(true);
        setError(null);
        const user = await authService.updateName({ name });
        replaceUser(user);
        return user;
      } catch (err) {
        return handleError(err);
      } finally {
        setLoading(false);
      }
    },
    [replaceUser, handleError],
  );

  // A senha nova incrementa a versão da sessão: o token antigo deixa de valer (007)
  const updatePassword = useCallback(
    (data: PasswordUpdateInput) => runAuth(() => authService.updatePassword(data)),
    [runAuth],
  );

  const refreshMe = useCallback(async (): Promise<UserInfo> => {
    try {
      setError(null);
      const user = await authService.me();
      replaceUser(user);
      return user;
    } catch (err) {
      return handleError(err);
    }
  }, [replaceUser, handleError]);

  /** Executa uma ação com `loading`/`error`, sem mexer na sessão. */
  const run = useCallback(
    async <T,>(action: () => Promise<T>): Promise<T> => {
      try {
        setLoading(true);
        setError(null);
        return await action();
      } catch (err) {
        return handleError(err);
      } finally {
        setLoading(false);
      }
    },
    [handleError],
  );

  const sendVerification = useCallback(() => run(() => authService.sendVerification()), [run]);

  const confirmVerification = useCallback(
    (code: string) => runAuth(() => authService.confirmVerification(code)),
    [runAuth],
  );

  const changeVerificationEmail = useCallback(
    (email: string) =>
      run(async () => {
        const result = await authService.changeVerificationEmail(email);
        const current = sessionRef.current;
        if (current) replaceUser({ ...current.user, email, emailVerified: false });
        return result;
      }),
    [run, replaceUser],
  );

  const forgotPassword = useCallback((email: string) => run(() => authService.forgotPassword(email)), [run]);

  const resetPassword = useCallback(
    (data: PasswordResetInput) => run(() => authService.resetPassword(data)),
    [run],
  );

  const completeOnboarding = useCallback(
    () =>
      run(async () => {
        await authService.completeOnboarding();
        const current = sessionRef.current;
        if (current) {
          replaceUser({ ...current.user, onboarding: { ...current.user.onboarding, pending: false, step: "done" } });
        }
      }),
    [run, replaceUser],
  );

  const updateOnboarding = useCallback(
    (patch: Partial<OnboardingInfo>) => {
      const current = sessionRef.current;
      if (!current) return;
      replaceUser({ ...current.user, onboarding: { ...current.user.onboarding, ...patch } });
    },
    [replaceUser],
  );

  // 403 `email_not_verified`: marca a conta como não validada para os guardas redirecionarem
  const markEmailNotVerified = useCallback(() => {
    const current = sessionRef.current;
    if (!current) return;
    const { user } = current;
    if (user.emailVerificationRequired && !user.emailVerified) return;
    replaceUser({ ...user, emailVerified: false, emailVerificationRequired: true });
  }, [replaceUser]);

  useEffect(() => {
    setEmailNotVerifiedHandler(markEmailNotVerified);
    return () => setEmailNotVerifiedHandler(null);
  }, [markEmailNotVerified]);

  const onLogout = useCallback((listener: LogoutListener) => {
    const listeners = logoutListeners.current;
    listeners.add(listener);
    return () => {
      listeners.delete(listener);
    };
  }, []);

  const clearError = useCallback(() => setError(null), []);
  const clearSessionExpired = useCallback(() => setSessionExpired(false), []);

  const value = useMemo<AuthContextType>(
    () => ({
      user: session?.user ?? null,
      token: session?.token ?? null,
      expiresAt: session?.expiresAt ?? null,
      isAuthenticated: session !== null,
      loading,
      error,
      sessionExpired,
      register,
      login,
      loginWithGoogle,
      logout,
      updateName,
      updatePassword,
      refreshMe,
      sendVerification,
      confirmVerification,
      changeVerificationEmail,
      forgotPassword,
      resetPassword,
      completeOnboarding,
      updateOnboarding,
      startSession,
      onLogout,
      clearError,
      clearSessionExpired,
    }),
    [
      session,
      loading,
      error,
      sessionExpired,
      register,
      login,
      loginWithGoogle,
      logout,
      updateName,
      updatePassword,
      refreshMe,
      sendVerification,
      confirmVerification,
      changeVerificationEmail,
      forgotPassword,
      resetPassword,
      completeOnboarding,
      updateOnboarding,
      startSession,
      onLogout,
      clearError,
      clearSessionExpired,
    ],
  );

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
};

export default AuthContext;
