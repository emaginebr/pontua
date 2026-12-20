import { Suspense, lazy } from "react";
import type { ComponentType, LazyExoticComponent } from "react";
import type { RouteObject } from "react-router-dom";
import { FeriadosUnavailable } from "./components/FeriadosUnavailable";
import { JustifyDayUnavailable } from "./components/JustifyDayUnavailable";
import { LoadingState } from "./components/LoadingState";
import { PlanPageUnavailable } from "./components/PlanPageUnavailable";
import {
  AccountLayout,
  LandingUnavailable,
  NoCompanyLayout,
  RequireAuth,
  RequireCompany,
  RequireRole,
  RequireSignupStep,
  RootRoute,
  SignupUnavailable,
} from "./components/RouteGuards";
import { LEGACY_ROUTE_PATTERNS } from "./routes/legacyEntry";
import { ROUTE_PATTERNS } from "./routes/paths";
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
 * Landing pública (`/` no navegador, com ou sem sessão — feature 010): chunk próprio e **fora do
 * precache** (`vite.config.ts`), pois só serve com conexão no navegador. Falhou o download: com
 * conexão, recarrega uma vez (deploy novo, como `lazyPage`); sem conexão (ou na segunda falha), vai
 * para `/app` com sessão ou `/login` sem sessão (`LandingUnavailable`).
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

/** `/` no navegador: a landing ocupa a tela toda (sem casca), então o fallback também. */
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
 * `/subscribe` (feature 006, R-03): resolve a contratação do plano escolhido na landing. Chunk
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
/**
 * "Justificar dia" (feature 012, components.md §23): chunk **fora do precache** (`vite.config.ts`),
 * com os textos `justificativa` — justificar só funciona com conexão (o botão que abre a rota fica
 * desabilitado offline). Falhou o download: com conexão, recarrega uma vez (deploy novo); sem
 * conexão (ou na segunda falha), aviso offline com "Tentar de novo".
 */
const JustifyDayPage = lazy(async () => {
  try {
    const module = await import("./pages/JustifyDayPage");
    sessionStorage.removeItem(CHUNK_RELOAD_KEY);
    return module;
  } catch {
    if (navigator.onLine && !sessionStorage.getItem(CHUNK_RELOAD_KEY)) {
      sessionStorage.setItem(CHUNK_RELOAD_KEY, "1");
      window.location.reload();
      return new Promise<never>(() => undefined);
    }
    return { default: JustifyDayUnavailable };
  }
});
/**
 * Feriados e regiões (feature 014, components.md §24): chunks **fora do precache**
 * (`vite.config.ts`, `ONLINE_ONLY_PAGES`) com os textos `feriados`, o serviço e os providers
 * locais. Falhou o download: com conexão, recarrega uma vez (deploy novo); sem conexão (ou na
 * segunda falha), aviso offline da área com "Tentar de novo".
 */
const lazyFeriados = (
  load: () => Promise<{ default: ComponentType }>,
  area: "holidays" | "regions",
): LazyExoticComponent<ComponentType> =>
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
      return { default: () => <FeriadosUnavailable area={area} /> };
    }
  });
const HolidaysPage = lazyFeriados(() => import("./pages/HolidaysPage"), "holidays");
const HolidayFormPage = lazyFeriados(() => import("./pages/HolidayFormPage"), "holidays");
const RegionsPage = lazyFeriados(() => import("./pages/RegionsPage"), "regions");
const RegionFormPage = lazyFeriados(() => import("./pages/RegionFormPage"), "regions");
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
// Aceite de convite (feature 009, R-08): sempre consulta e aceita o convite na API, então só
// funciona com conexão — fora do precache, com o mesmo aviso offline do assistente
const InvitePage = lazySignupStep(() => import("./pages/InvitePage"));
// Endereços antigos (feature 009, R-02): tradução sob demanda, fora do precache; sem conexão e
// sem o chunk, aviso offline com "Tentar de novo"
const LegacyRedirect = lazySignupStep(() => import("./routes/LegacyRedirect"));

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

const R = ROUTE_PATTERNS;

/** Rotas do app (specs/009-rotas-por-pagina/contracts/ui-routes.md §1; padrões em `routes/paths.ts`). */
export const routes: RouteObject[] = [
  // Raiz pública: com sessão → `/app`; PWA instalado sem sessão → `/login`; navegador sem sessão →
  // landing (research R-05)
  { path: R.home, element: <RootRoute visitorHome={visitorHome} /> },

  // Públicas
  { path: R.login, element: <LoginPage /> },
  // Feature 007: recuperação de senha (o token chega no fragmento `#token=…`)
  { path: R.forgotPassword, element: signupPage(ForgotPasswordPage) },
  { path: R.resetPassword, element: signupPage(ResetPasswordPage) },
  // Feature 007: assistente de cadastro — passo 1 público (`?plan&period`, `?invite`); 2–6 com
  // sessão e guarda do passo pendente
  { path: R.signup, element: signupPage(StepAccount) },
  {
    element: <RequireSignupStep />,
    children: [
      { path: R.signupVerify, element: signupPage(StepVerify) },
      { path: R.signupCompany, element: signupPage(StepCompany) },
      { path: R.signupPlan, element: signupPage(StepPlan) },
      { path: R.signupPayment, element: signupPage(StepPayment) },
      { path: R.signupDone, element: signupPage(StepDone) },
    ],
  },
  { path: R.invite, element: page(InvitePage) },

  {
    // Sem sessão: `/login` com a rota pedida em `state.from`
    element: <RequireAuth />,
    children: [
      // Autenticadas sem empresa
      {
        element: <NoCompanyLayout />,
        children: [
          { path: R.welcome, element: page(WelcomePage) },
          { path: R.companyNew, element: page(NewCompanyPage) },
          // Feature 006: plano escolhido na landing → criar empresa, escolher empresa ou contratar
          { path: R.subscribe, element: page(ContractPlanPage) },
        ],
      },
      { element: <AccountLayout />, children: [{ path: R.account, element: page(AccountPage) }] },

      // Autenticadas com empresa ativa
      {
        element: <RequireCompany />,
        children: [
          // Feature 003: só ponto, abas "Meu ponto"/"Equipes", só equipes ou aviso de cargo sem ponto
          // (`:tab` = `teams`; research R-04)
          { path: R.app, element: <HomePage /> },
          { path: R.history, element: page(HistoryPage) },
          // Autor, gerente de uma equipe do autor ou responsável (a API devolve 404/403 para os demais)
          { path: R.punchDetail, element: page(PunchDetailPage) },
          // Feature 012 (components.md §23): justificar o próprio dia, com a guarda do Histórico
          { path: R.justifyDay, element: page(JustifyDayPage) },
          { path: R.company, element: page(CompanyPage) },
          // Feature 004: todos os membros veem o plano; só o responsável troca (`canManage`).
          // Feature 009 (ponte até T044): troca de plano e "pagar" abrem o modal da `PlanPage`
          { path: R.plan, element: page(PlanPage) },
          { path: R.planChange, element: page(PlanPage) },
          { path: R.planPay, element: page(PlanPage) },
          {
            element: <RequireRole role="supervisor" />,
            children: [
              { path: R.approvals, element: page(ApprovalsPage) },
              { path: R.members, element: page(MembersPage) },
              { path: R.member, element: page(MemberDetailPage) },
              // Feature 003: responsável vê todas; gerente só as que gerencia (a API devolve 403 nas outras)
              { path: R.teams, element: page(TeamsPage) },
              { path: R.team, element: page(TeamDetailPage) },
              // Pontos do colaborador; `:teamId` = `no-team` só para o responsável
              { path: R.collaboratorPunches, element: page(CollaboratorPunchesPage) },
              // Feature 012 (components.md §23): justificar um dia do colaborador (registro direto)
              { path: R.collaboratorJustifyDay, element: page(JustifyDayPage) },
            ],
          },
          {
            element: <RequireRole role="owner" />,
            children: [
              { path: R.positions, element: page(PositionsPage) },
              { path: R.positionNew, element: page(PositionEditorPage) },
              { path: R.position, element: page(PositionEditorPage) },
              { path: R.invitations, element: page(InvitationsPage) },
              { path: R.settings, element: page(CompanySettingsPage) },
              // Feature 014 (components.md §24): feriados e regiões, só o responsável
              { path: R.holidays, element: page(HolidaysPage) },
              { path: R.holidayNew, element: page(HolidayFormPage) },
              { path: R.holidayEdit, element: page(HolidayFormPage) },
              { path: R.regions, element: page(RegionsPage) },
              { path: R.regionNew, element: page(RegionFormPage) },
              { path: R.regionEdit, element: page(RegionFormPage) },
            ],
          },
        ],
      },
    ],
  },

  // Endereços antigos (contracts/ui-routes.md §2): fora das guardas — a guarda roda no endereço novo
  ...LEGACY_ROUTE_PATTERNS.map((path): RouteObject => ({ path, element: signupPage(LegacyRedirect) })),

  { path: "*", element: page(NotFoundPage) },
];

export default routes;
