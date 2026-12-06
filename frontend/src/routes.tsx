import { Suspense, lazy } from "react";
import type { ComponentType, LazyExoticComponent } from "react";
import type { RouteObject } from "react-router-dom";
import { LoadingState } from "./components/LoadingState";
import { PlanPageUnavailable } from "./components/PlanPageUnavailable";
import {
  AccountLayout,
  LandingUnavailable,
  NoCompanyLayout,
  RequireAuth,
  RequireCompany,
  RequirePaymentReturn,
  RequireRole,
  RequireSignupStep,
  SignupUnavailable,
} from "./components/RouteGuards";
import { PAYMENT_RETURN_ROUTE } from "./Services/authSession";
// Chunk inicial: tela principal (ponto e equipes — uso diário, precisa abrir na hora) e login.
// Boas-vindas (uso único) é sob demanda para o chunk inicial ficar abaixo de 500 kB (feature
// 004); os chunks continuam no precache, então abrem offline (menos os de uso só com conexão:
// landing, plano/pagamento, contratação e o assistente de cadastro — ver `vite.config.ts`).
import HomePage from "./pages/HomePage";
import LoginPage from "./pages/LoginPage";

/** Marca da sessão para recarregar só uma vez quando um chunk sumir (deploy novo). */
const CHUNK_RELOAD_KEY = "pontua:chunk-reload";

/**
 * `React.lazy` com uma recarga única se o chunk não existir mais (versão nova publicada com a
 * aba aberta). Na segunda falha o erro segue para o React.
 */
const lazyPage = (load: () => Promise<{ default: ComponentType }>): LazyExoticComponent<ComponentType> =>
  lazy(async () => {
    try {
      const module = await load();
      sessionStorage.removeItem(CHUNK_RELOAD_KEY);
      return module;
    } catch (error) {
      if (typeof window !== "undefined" && !sessionStorage.getItem(CHUNK_RELOAD_KEY)) {
        sessionStorage.setItem(CHUNK_RELOAD_KEY, "1");
        window.location.reload();
        // Mantém o Suspense em espera até a recarga
        return new Promise<never>(() => undefined);
      }
      throw error;
    }
  });

/**
 * Landing pública (`/` sem sessão): chunk próprio e **fora do precache** (`vite.config.ts`), pois
 * só serve ao visitante com conexão no navegador. Falhou o download: com conexão, recarrega uma
 * vez (deploy novo, como `lazyPage`); sem conexão (ou na segunda falha), vai para `/entrar`.
 */
const LandingPage = lazy(async () => {
  try {
    const module = await import("./pages/LandingPage");
    sessionStorage.removeItem(CHUNK_RELOAD_KEY);
    return module;
  } catch {
    if (navigator.onLine && !sessionStorage.getItem(CHUNK_RELOAD_KEY)) {
      sessionStorage.setItem(CHUNK_RELOAD_KEY, "1");
      window.location.reload();
      return new Promise<never>(() => undefined);
    }
    return { default: LandingUnavailable };
  }
});

/** `/` do visitante: a landing ocupa a tela toda (sem casca), então o fallback também. */
const visitorHome = (
  <Suspense fallback={<div className="min-h-dvh bg-bg" />}>
    <LandingPage />
  </Suspense>
);

// Demais páginas: um chunk por tela, baixado na primeira visita (e pré-cacheado pelo SW, menos a
// `PlanPage`)
const AccountPage = lazyPage(() => import("./pages/AccountPage"));
const ApprovalsPage = lazyPage(() => import("./pages/ApprovalsPage"));
const CollaboratorPunchesPage = lazyPage(() => import("./pages/CollaboratorPunchesPage"));
const CompanyPage = lazyPage(() => import("./pages/CompanyPage"));
const CompanySettingsPage = lazyPage(() => import("./pages/CompanySettingsPage"));
const HistoryPage = lazyPage(() => import("./pages/HistoryPage"));
const InvitationsPage = lazyPage(() => import("./pages/InvitationsPage"));
const InvitePage = lazyPage(() => import("./pages/InvitePage"));
const MemberDetailPage = lazyPage(() => import("./pages/MemberDetailPage"));
const MembersPage = lazyPage(() => import("./pages/MembersPage"));
const NewCompanyPage = lazyPage(() => import("./pages/NewCompanyPage"));
const NotFoundPage = lazyPage(() => import("./pages/NotFoundPage"));
const PositionEditorPage = lazyPage(() => import("./pages/PositionEditorPage"));
/**
 * Plano e pagamento (features 004/005): chunk **fora do precache** (`vite.config.ts`) — a tela só
 * funciona com conexão e nada de pagamento fica guardado no aparelho. Falhou o download: com
 * conexão, recarrega uma vez (deploy novo); sem conexão (ou na segunda falha), mostra o aviso
 * offline da página com "Tentar de novo".
 */
const PlanPage = lazy(async () => {
  try {
    const module = await import("./pages/PlanPage");
    sessionStorage.removeItem(CHUNK_RELOAD_KEY);
    return module;
  } catch {
    if (navigator.onLine && !sessionStorage.getItem(CHUNK_RELOAD_KEY)) {
      sessionStorage.setItem(CHUNK_RELOAD_KEY, "1");
      window.location.reload();
      return new Promise<never>(() => undefined);
    }
    return { default: PlanPageUnavailable };
  }
});
/**
 * `/contratar` (feature 006, R-03): resolve a contratação do plano escolhido na landing. Chunk
 * **fora do precache** (`vite.config.ts`) — só existe com conexão (a contratação segue para a
 * `PlanPage`, também fora do precache). Sem rede e sem o chunk, mostra o aviso offline do plano.
 */
const ContractPlanPage = lazy(async () => {
  try {
    const module = await import("./pages/ContractPlanPage");
    sessionStorage.removeItem(CHUNK_RELOAD_KEY);
    return module;
  } catch {
    if (navigator.onLine && !sessionStorage.getItem(CHUNK_RELOAD_KEY)) {
      sessionStorage.setItem(CHUNK_RELOAD_KEY, "1");
      window.location.reload();
      return new Promise<never>(() => undefined);
    }
    return { default: PlanPageUnavailable };
  }
});
const PositionsPage = lazyPage(() => import("./pages/PositionsPage"));
const PunchDetailPage = lazyPage(() => import("./pages/PunchDetailPage"));
const WelcomePage = lazyPage(() => import("./pages/WelcomePage"));

/**
 * Assistente de cadastro (feature 007, research R-08): cada passo é um chunk **fora do precache**
 * (`vite.config.ts`, plugin `pontua-online-only`), assim como os textos `cadastro` — cadastrar só
 * funciona com conexão e o precache está no teto de 900 KiB. Falhou o download: com conexão,
 * recarrega uma vez (deploy novo); sem conexão (ou na segunda falha), aviso com "Tentar de novo".
 */
const lazySignupStep = (load: () => Promise<{ default: ComponentType }>): LazyExoticComponent<ComponentType> =>
  lazy(async () => {
    try {
      const module = await load();
      sessionStorage.removeItem(CHUNK_RELOAD_KEY);
      return module;
    } catch {
      if (navigator.onLine && !sessionStorage.getItem(CHUNK_RELOAD_KEY)) {
        sessionStorage.setItem(CHUNK_RELOAD_KEY, "1");
        window.location.reload();
        return new Promise<never>(() => undefined);
      }
      return { default: SignupUnavailable };
    }
  });
const StepAccount = lazySignupStep(() => import("./pages/signup/StepAccount"));
const StepVerify = lazySignupStep(() => import("./pages/signup/StepVerify"));
const StepCompany = lazySignupStep(() => import("./pages/signup/StepCompany"));
const StepPlan = lazySignupStep(() => import("./pages/signup/StepPlan"));
const StepPayment = lazySignupStep(() => import("./pages/signup/StepPayment"));
const StepDone = lazySignupStep(() => import("./pages/signup/StepDone"));
// Recuperação de senha (feature 007, US2): mesmas regras do assistente — fora do precache, com
// os textos `cadastro`; só funcionam com conexão
const ForgotPasswordPage = lazySignupStep(() => import("./pages/ForgotPasswordPage"));
const ResetPasswordPage = lazySignupStep(() => import("./pages/ResetPasswordPage"));
// Volta do Asaas depois do cartão (components.md §18.4): mesmas regras — fora do precache, só com
// conexão, moldura própria (assistente ou casca simples)
const PaymentReturnPage = lazySignupStep(() => import("./pages/PaymentReturnPage"));

/** Passo do assistente: tela cheia (moldura própria), então o fallback também. */
const signupPage = (Page: LazyExoticComponent<ComponentType>) => (
  <Suspense fallback={<div className="min-h-dvh bg-bg" />}>
    <Page />
  </Suspense>
);
const TeamDetailPage = lazyPage(() => import("./pages/TeamDetailPage"));
const TeamsPage = lazyPage(() => import("./pages/TeamsPage"));

/** Página carregada sob demanda; a casca (menu, barras) continua visível enquanto baixa. */
const page = (Page: LazyExoticComponent<ComponentType>) => (
  <Suspense fallback={<LoadingState lines={4} />}>
    <Page />
  </Suspense>
);

/** Rotas do app (contracts/ui-routes.md). */
export const routes: RouteObject[] = [
  // Públicas
  { path: "/entrar", element: <LoginPage /> },
  // Feature 007: recuperação de senha (o token chega no fragmento `#token=…`)
  { path: "/esqueci-senha", element: signupPage(ForgotPasswordPage) },
  { path: "/redefinir-senha", element: signupPage(ResetPasswordPage) },
  // Feature 007: assistente de cadastro — passo 1 público (`?plano&periodo`, `?convite`); 2–6 com
  // sessão e guarda do passo pendente
  { path: "/cadastro", element: signupPage(StepAccount) },
  {
    element: <RequireSignupStep />,
    children: [
      { path: "/cadastro/verificar", element: signupPage(StepVerify) },
      { path: "/cadastro/empresa", element: signupPage(StepCompany) },
      { path: "/cadastro/plano", element: signupPage(StepPlan) },
      { path: "/cadastro/pagamento", element: signupPage(StepPayment) },
      { path: "/cadastro/concluir", element: signupPage(StepDone) },
    ],
  },
  { path: "/convite/:token", element: page(InvitePage) },
  // Volta do Asaas depois do pagamento com cartão (§18): com sessão, inclusive com o assistente
  // pendente (sem o redirecionamento para o passo pendente da `RequireAuth`)
  {
    element: <RequirePaymentReturn />,
    children: [{ path: PAYMENT_RETURN_ROUTE, element: signupPage(PaymentReturnPage) }],
  },

  {
    // Sem sessão: `/` mostra a landing (navegador) ou vai para `/entrar` (PWA instalado); as
    // demais rotas protegidas seguem para `/entrar` com a rota pedida em `state.from`
    element: <RequireAuth visitorHome={visitorHome} />,
    children: [
      // Autenticadas sem empresa
      {
        element: <NoCompanyLayout />,
        children: [
          { path: "/bem-vindo", element: page(WelcomePage) },
          { path: "/empresas/nova", element: page(NewCompanyPage) },
          // Feature 006: plano escolhido na landing → criar empresa, escolher empresa ou contratar
          { path: "/contratar", element: page(ContractPlanPage) },
        ],
      },
      { element: <AccountLayout />, children: [{ path: "/conta", element: page(AccountPage) }] },

      // Autenticadas com empresa ativa
      {
        element: <RequireCompany />,
        children: [
          // Feature 003: só ponto, abas "Meu ponto"/"Equipes", só equipes ou aviso de cargo sem ponto
          { path: "/", element: <HomePage /> },
          { path: "/historico", element: page(HistoryPage) },
          // Autor, gerente de uma equipe do autor ou responsável (a API devolve 404/403 para os demais)
          { path: "/historico/marcacao/:punchId", element: page(PunchDetailPage) },
          { path: "/empresa", element: page(CompanyPage) },
          // Feature 004: todos os membros veem o plano; só o responsável troca (`canManage`)
          { path: "/empresa/plano", element: page(PlanPage) },
          {
            element: <RequireRole role="supervisor" />,
            children: [
              { path: "/aprovacoes", element: page(ApprovalsPage) },
              { path: "/empresa/membros", element: page(MembersPage) },
              { path: "/empresa/membros/:memberId", element: page(MemberDetailPage) },
              // Feature 003: responsável vê todas; gerente só as que gerencia (a API devolve 403 nas outras)
              { path: "/empresa/equipes", element: page(TeamsPage) },
              { path: "/empresa/equipes/:teamId", element: page(TeamDetailPage) },
              // Pontos do colaborador; `:teamId` = `sem-equipe` só para o responsável
              { path: "/equipes/:teamId/colaboradores/:memberId", element: page(CollaboratorPunchesPage) },
            ],
          },
          {
            element: <RequireRole role="owner" />,
            children: [
              { path: "/empresa/cargos", element: page(PositionsPage) },
              { path: "/empresa/cargos/novo", element: page(PositionEditorPage) },
              { path: "/empresa/cargos/:positionId", element: page(PositionEditorPage) },
              { path: "/empresa/convites", element: page(InvitationsPage) },
              { path: "/empresa/configuracoes", element: page(CompanySettingsPage) },
            ],
          },
        ],
      },
    ],
  },

  { path: "*", element: page(NotFoundPage) },
];

export default routes;
