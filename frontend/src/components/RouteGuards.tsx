import { useEffect } from "react";
import type { ReactNode } from "react";
import { Navigate, Outlet, useLocation } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { toast } from "sonner";
import { useAuth } from "../hooks/useAuth";
import { useCompany } from "../hooks/useCompany";
import { useRole } from "../hooks/useRole";
import { pendingSignupPath, SIGNUP_STEP_ROUTES, signupRedirect } from "../Services/authSession";
import { isStandaloneDisplay } from "../utils/displayMode";
import { AppShell } from "./AppShell";
import { CompanyBlockedBanner } from "./CompanyBlockedBanner";
import { BareLayout } from "./BareLayout";
import { ErrorState } from "./ErrorState";
import { LoadingState } from "./LoadingState";
import { SkipLink } from "./SkipLink";

export interface RequireAuthProps {
  /**
   * O que `/` mostra para o visitante sem sessão no navegador (a landing pública). No PWA
   * instalado (standalone) a landing não aparece: `/` segue para `/entrar` como as demais rotas.
   */
  visitorHome?: ReactNode;
}

/**
 * Sem sessão → `/entrar`, levando a rota pedida em `state.from` (FR-008); `/` → landing. Com
 * sessão, conta com email a validar ou assistente de cadastro pendente (feature 007) vai para o
 * passo pendente (`/cadastro/verificar`, `/cadastro/empresa`…) — inclusive `/bem-vindo` e
 * `/empresas/nova`.
 */
export const RequireAuth = ({ visitorHome }: RequireAuthProps = {}) => {
  const { isAuthenticated, user } = useAuth();
  const location = useLocation();
  if (!isAuthenticated) {
    if (visitorHome && location.pathname === "/" && !isStandaloneDisplay()) return <>{visitorHome}</>;
    return <Navigate to="/entrar" replace state={{ from: `${location.pathname}${location.search}` }} />;
  }
  const signup = user ? pendingSignupPath(user) : null;
  if (signup) return <Navigate to={signup} replace />;
  return <Outlet />;
};

/**
 * Passos 2–6 do assistente (`/cadastro/verificar|empresa|plano|pagamento|concluir`): exige sessão
 * e leva ao passo certo (contracts/ui-routes.md › Guardas); assistente encerrado → app.
 */
export const RequireSignupStep = () => {
  const { isAuthenticated, user } = useAuth();
  const location = useLocation();
  if (!isAuthenticated || !user) return <Navigate to="/entrar" replace />;
  const target = signupRedirect(user, location.pathname);
  if (target !== null && target !== location.pathname) return <Navigate to={target} replace />;
  return <Outlet />;
};

/**
 * `/pagamento/retorno` (volta do Asaas, components.md §18.4): exige sessão (sem sessão → `/entrar`
 * e volta para cá), mas **não** leva ao passo pendente do assistente — quem pagou no passo 5 volta
 * com o onboarding pendente e precisa desta tela. Só a validação do email e a criação da empresa
 * (antes de qualquer cobrança) continuam redirecionando. Espera a lista de empresas; a página
 * escolhe a própria moldura (`SignupLayout` ou `BareLayout`).
 */
export const RequirePaymentReturn = () => {
  const { isAuthenticated, user } = useAuth();
  const location = useLocation();
  const gate = useCompanyGate();
  if (!isAuthenticated || !user) {
    return <Navigate to="/entrar" replace state={{ from: `${location.pathname}${location.search}` }} />;
  }
  const signup = pendingSignupPath(user);
  if (signup === SIGNUP_STEP_ROUTES.verify || signup === SIGNUP_STEP_ROUTES.company) {
    return <Navigate to={signup} replace />;
  }
  if (gate) return gate;
  return <Outlet />;
};

/** Landing indisponível (sem conexão; o chunk fica fora do precache): segue para o login. */
export const LandingUnavailable = () => <Navigate to="/entrar" replace />;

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

/** Sem empresa ativa → `/bem-vindo`; com empresa, renderiza a casca do app. */
export const RequireCompany = () => {
  const { activeCompany } = useCompany();
  const gate = useCompanyGate();
  if (gate) return gate;
  if (!activeCompany) return <Navigate to="/bem-vindo" replace />;
  return <AppShell top={<CompanyBlockedBanner />} />;
};

/** `/conta` e telas sem empresa: casca do app quando há empresa, casca simples quando não há. */
export const AccountLayout = () => {
  const { activeCompany } = useCompany();
  const gate = useCompanyGate();
  if (gate) return gate;
  return activeCompany ? <AppShell /> : <BareLayout />;
};

/** Telas sem empresa (`/bem-vindo`, `/empresas/nova`): sempre a casca simples. */
export const NoCompanyLayout = () => {
  const gate = useCompanyGate();
  if (gate) return gate;
  return <BareLayout />;
};

/** Aviso único (id fixo evita duplicar no StrictMode) e volta para o ponto. */
const AccessDenied = () => {
  const { t } = useTranslation();
  useEffect(() => {
    toast.warning(t("comum:noAccess"), { id: "sem-acesso" });
  }, [t]);
  return <Navigate to="/" replace />;
};

export interface RequireRoleProps {
  /** `owner` = só responsável · `supervisor` = responsável ou gerente de ao menos uma equipe */
  role: "owner" | "supervisor";
}

/** Rota sem permissão → `/` com toast "Você não tem acesso a esta área." */
export const RequireRole = ({ role }: RequireRoleProps) => {
  const { isOwner, canSupervise } = useRole();
  const allowed = role === "owner" ? isOwner : canSupervise;
  return allowed ? <Outlet /> : <AccessDenied />;
};
