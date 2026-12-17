import { useEffect } from "react";
import type { ReactNode } from "react";
import { Navigate, Outlet, useLocation } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { toast } from "sonner";
import { useAuth } from "../hooks/useAuth";
import { useCompany } from "../hooks/useCompany";
import { useRole } from "../hooks/useRole";
import { isInternalPath } from "../routes/isInternalPath";
import { translateLegacyRoot } from "../routes/legacyEntry";
import { paths } from "../routes/paths";
import { pendingSignupPath, signupRedirect } from "../Services/authSession";
import { isStandaloneDisplay } from "../utils/displayMode";
import { AppShell } from "./AppShell";
import { CompanyBlockedBanner } from "./CompanyBlockedBanner";
import { BareLayout } from "./BareLayout";
import { ErrorState } from "./ErrorState";
import { LoadingState } from "./LoadingState";
import { SkipLink } from "./SkipLink";

export interface RootRouteProps {
  /** O que `/` mostra para o visitante sem sessão no navegador (a landing pública). */
  visitorHome: ReactNode;
}

/**
 * Raiz `/` (pública; feature 010 FR-001..FR-004, research R-05 da 009):
 * - **App instalado** (standalone): com sessão → `/app`, sem sessão → `/login` (replace).
 * - **Navegador**: a raiz é independente do app — mostra a landing com ou sem sessão (com sessão,
 *   a landing troca "Entrar"/"Criar conta" por "Abrir o app").
 * - Exceção (com sessão, em qualquer modo): parâmetros antigos da tela inicial (ver
 *   `translateLegacyRoot`, inclusive o atalho do PWA instalado antes da 009, também sem conexão) →
 *   endereço novo (replace, contracts/ui-routes.md §2).
 */
export const RootRoute = ({ visitorHome }: RootRouteProps) => {
  const { isAuthenticated } = useAuth();
  const location = useLocation();
  if (isAuthenticated) {
    const legacyTarget = translateLegacyRoot(location.search);
    if (legacyTarget) return <Navigate to={legacyTarget} replace state={location.state as unknown} />;
  }
  if (isStandaloneDisplay()) {
    return isAuthenticated ? (
      <Navigate to={paths.app()} replace state={location.state as unknown} />
    ) : (
      <Navigate to={paths.login()} replace />
    );
  }
  return <>{visitorHome}</>;
};

/**
 * Sem sessão → `/login`, levando a rota pedida em `state.from` (FR-008; só caminho interno). Com
 * sessão, conta com email a validar ou assistente de cadastro pendente (feature 007) vai para o
 * passo pendente (`/signup/verify`, `/signup/company`…) — inclusive `/welcome` e `/companies/new`.
 */
export const RequireAuth = () => {
  const { isAuthenticated, user } = useAuth();
  const location = useLocation();
  if (!isAuthenticated) {
    const from = `${location.pathname}${location.search}`;
    return <Navigate to={paths.login()} replace state={isInternalPath(from) ? { from } : undefined} />;
  }
  const signup = user ? pendingSignupPath(user) : null;
  if (signup) return <Navigate to={signup} replace />;
  return <Outlet />;
};

/**
 * Passos 2–6 do assistente (`/signup/verify|company|plan|payment|done`): exige sessão e leva ao
 * passo certo (contracts/ui-routes.md › Guardas); assistente encerrado → app.
 */
export const RequireSignupStep = () => {
  const { isAuthenticated, user } = useAuth();
  const location = useLocation();
  if (!isAuthenticated || !user) return <Navigate to={paths.login()} replace />;
  const target = signupRedirect(user, location.pathname);
  if (target !== null && target !== location.pathname) return <Navigate to={target} replace />;
  return <Outlet />;
};

/**
 * Landing indisponível (sem conexão; o chunk fica fora do precache): com sessão segue para o app
 * (feature 010 — a raiz não redireciona mais quem tem sessão), sem sessão para o login.
 */
export const LandingUnavailable = () => {
  const { isAuthenticated } = useAuth();
  return <Navigate to={isAuthenticated ? paths.app() : paths.login()} replace />;
};

/**
 * Passo do assistente sem conexão e sem o chunk (fora do precache, feature 007): aviso de falta
 * de conexão com "Tentar de novo" (recarrega para baixar a tela).
 */
export const SignupUnavailable = () => {
  const { t } = useTranslation();
  return (
    <CompanyGate>
      <h1 className="sr-only">{t("comum:appName")}</h1>
      <ErrorState message={t("erros:rede")} onRetry={() => window.location.reload()} />
    </CompanyGate>
  );
};

/** Tela cheia enquanto a lista de empresas carrega (ou falha sem dados). */
const CompanyGate = ({ children }: { children: ReactNode }) => (
  <div className="min-h-dvh bg-bg">
    <SkipLink />
    <main id="conteudo" tabIndex={-1} className="mx-auto max-w-form px-4 pt-10">
      {children}
    </main>
  </div>
);

/** Primeira carga das empresas: carregando ou erro com "Tentar de novo". */
const useCompanyGate = (): ReactNode | null => {
  const { t } = useTranslation();
  const { initialized, loading, error, activeCompany, refresh } = useCompany();
  if (!initialized) {
    return (
      <CompanyGate>
        <h1 className="sr-only">{t("comum:appName")}</h1>
        <LoadingState />
      </CompanyGate>
    );
  }
  if (error && !activeCompany) {
    return (
      <CompanyGate>
        <h1 className="sr-only">{t("comum:appName")}</h1>
        <ErrorState message={error} onRetry={() => void refresh()} retrying={loading} />
      </CompanyGate>
    );
  }
  return null;
};

/** Sem empresa ativa → `/welcome`; com empresa, renderiza a casca do app. */
export const RequireCompany = () => {
  const { activeCompany } = useCompany();
  const gate = useCompanyGate();
  if (gate) return gate;
  if (!activeCompany) return <Navigate to={paths.welcome()} replace />;
  return <AppShell top={<CompanyBlockedBanner />} />;
};

/** `/account` e telas sem empresa: casca do app quando há empresa, casca simples quando não há. */
export const AccountLayout = () => {
  const { activeCompany } = useCompany();
  const gate = useCompanyGate();
  if (gate) return gate;
  return activeCompany ? <AppShell /> : <BareLayout />;
};

/** Telas sem empresa (`/welcome`, `/companies/new`): sempre a casca simples. */
export const NoCompanyLayout = () => {
  const gate = useCompanyGate();
  if (gate) return gate;
  return <BareLayout />;
};

/** Aviso único (id fixo evita duplicar no StrictMode) e volta para a tela inicial. */
const AccessDenied = () => {
  const { t } = useTranslation();
  useEffect(() => {
    toast.warning(t("comum:noAccess"), { id: "sem-acesso" });
  }, [t]);
  return <Navigate to={paths.app()} replace />;
};

export interface RequireRoleProps {
  /** `owner` = só responsável · `supervisor` = responsável ou gerente de ao menos uma equipe */
  role: "owner" | "supervisor";
}

/** Rota sem permissão → `/app` com toast "Você não tem acesso a esta área." */
export const RequireRole = ({ role }: RequireRoleProps) => {
  const { isOwner, canSupervise } = useRole();
  const allowed = role === "owner" ? isOwner : canSupervise;
  return allowed ? <Outlet /> : <AccessDenied />;
};
