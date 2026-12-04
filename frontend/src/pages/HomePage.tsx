import { Suspense, lazy } from "react";
import { useSearchParams } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { ClockTabContent } from "../components/ClockTabContent";
import { HOME_TAB_IDS, HOME_TABS } from "../components/homeTabIds";
import type { HomeTab } from "../components/homeTabIds";
import { HomeTabs } from "../components/HomeTabs";
import { LoadingState } from "../components/LoadingState";
import { NoPunchNotice } from "../components/NoPunchNotice";
import { PageHeader } from "../components/PageHeader";
import { PlanIntentNoticeSlot } from "../components/PlanIntentNoticeSlot";
import { useCompany } from "../hooks/useCompany";
import { useRole } from "../hooks/useRole";
import { useTeamsPending } from "../hooks/useTeamsPending";

/**
 * Visão de equipes em chunk próprio: o membro comum (maioria) só baixa a tela de ponto no chunk
 * inicial; gerentes e responsáveis baixam as equipes na primeira visita (pré-cache do SW).
 */
const LazyTeamsView = lazy(() => import("../components/TeamsView").then((module) => ({ default: module.TeamsView })));

const TeamsPanel = () => (
  <Suspense fallback={<LoadingState lines={4} />}>
    <LazyTeamsView />
  </Suspense>
);

/** Aba na URL (`?aba=ponto|equipes`, components.md §12.2). */
export const TAB_PARAM = "aba";

const isHomeTab = (value: string | null): value is HomeTab => value !== null && (HOME_TABS as string[]).includes(value);

/** Esqueleto neutro enquanto o acesso (`myAccess`) carrega: nunca o relógio "por engano" (§12.1). */
const HomeSkeleton = () => {
  const { t } = useTranslation();
  return (
    <div aria-busy="true" className="flex flex-col gap-4">
      <span className="sr-only">{t("comum:loading")}</span>
      <span aria-hidden="true" className="block h-tabs rounded-control bg-surface-2" />
      <span aria-hidden="true" className="block h-[200px] rounded-card bg-surface-2" />
    </div>
  );
};

/**
 * Tela principal `/` (contracts/ui-routes.md, components.md §12.1; US6, FR-020, FR-026):
 *
 * | ponto | equipes | tela |
 * |---|---|---|
 * | sim | não | "Meu ponto" sem abas (`h1` "Ponto") |
 * | sim | sim | abas "Meu ponto" (padrão) e "Equipes", `?aba=` |
 * | não | sim | só "Equipes" |
 * | não | não | `NoPunchNotice` |
 *
 * Com abas, os dois painéis ficam montados (o inativo com `hidden`), preservando filtros, busca e
 * equipe aberta. `?acao=registrar` só tem efeito quando há ponto (o `ClockTabContent` o trata);
 * sem ponto o parâmetro é ignorado em silêncio.
 *
 * Feature 006: o `PlanIntentNoticeSlot` (pagamento pendente / contratação adiada, só o
 * responsável) é o primeiro bloco do conteúdo, acima das abas/`h1`.
 */
const HomePage = () => {
  const { t } = useTranslation();
  const [searchParams, setSearchParams] = useSearchParams();
  const { initialized } = useCompany();
  const { hasClock, hasTeamsView } = useRole();
  // Mesma soma que o contador da navegação usa (A-2): os dois mostram o mesmo número
  const teamsPending = useTeamsPending();

  const rawTab = searchParams.get(TAB_PARAM);
  const tab: HomeTab = isHomeTab(rawTab) ? rawTab : "ponto";

  const changeTab = (next: HomeTab) => {
    if (next === tab) return;
    setSearchParams(
      (previous) => {
        const params = new URLSearchParams(previous);
        params.set(TAB_PARAM, next);
        return params;
      },
      { replace: true },
    );
  };

  // Só decide depois de conhecer o acesso
  if (!initialized) return <HomeSkeleton />;

  // Não registra ponto e não gerencia: aviso com atalhos (tem o próprio `h1`)
  if (!hasClock && !hasTeamsView) {
    return (
      <>
        <PlanIntentNoticeSlot />
        <NoPunchNotice />
      </>
    );
  }

  // Membro que registra ponto: tela de ponto de sempre, sem abas
  if (hasClock && !hasTeamsView) {
    return (
      <>
        <PlanIntentNoticeSlot />
        <PageHeader title={t("ponto:title")} hideTitle className="mb-0" />
        <ClockTabContent />
      </>
    );
  }

  // Só a visão de equipes (cargo sem ponto que gerencia)
  if (!hasClock) {
    return (
      <>
        <PlanIntentNoticeSlot />
        <PageHeader title={t("inicio:title")} hideTitle className="mb-0" />
        <TeamsPanel />
      </>
    );
  }

  // Abas "Meu ponto" e "Equipes"
  return (
    <>
      <PlanIntentNoticeSlot />
      <PageHeader title={t("inicio:title")} hideTitle className="mb-0" />
      {/* `-mt-4` anula o `pt-4` do `main` quando as abas abrem a tela; depois do aviso de
          contratação (`data-plan-notice`, com `mb-4`) fica 0 → 16 px entre os dois (REVIEW O2) */}
      <HomeTabs
        value={tab}
        onChange={changeTab}
        teamsPending={teamsPending}
        className="-mt-4 mb-4 lg:mt-0 lg:mb-6 [[data-plan-notice]~&]:mt-0"
      />
      {HOME_TABS.map((item) => (
        <div
          key={item}
          role="tabpanel"
          id={HOME_TAB_IDS[item].panel}
          aria-labelledby={HOME_TAB_IDS[item].tab}
          tabIndex={0}
          hidden={item !== tab}
          className="rounded-card focus-visible:outline-offset-4"
        >
          {item === "ponto" ? <ClockTabContent /> : <TeamsPanel />}
        </div>
      ))}
    </>
  );
};

export default HomePage;
