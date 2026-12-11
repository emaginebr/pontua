import { Suspense, lazy, useCallback, useEffect, useState } from "react";
import type { ComponentType } from "react";
import { useLocation, useNavigate } from "react-router-dom";
import { useCompany } from "../hooks/useCompany";
import { useConnectivity } from "../hooks/useConnectivity";
import { usePlanIntent } from "../hooks/usePlanIntent";
import { clearPlanIntent, resolvePlanIntentNotice } from "../utils/planIntent";
import type { PlanIntentNoticeProps } from "./PlanIntentNotice";

/**
 * Corpo do aviso sob demanda: o chunk (componente + textos `contratacao`) fica fora do precache
 * (`vite.config.ts`, teto de 900 KiB). Sem o chunk (offline sem cache HTTP), o aviso não aparece.
 */
const PlanIntentNotice = lazy(async (): Promise<{ default: ComponentType<PlanIntentNoticeProps> }> => {
  try {
    return await import("./PlanIntentNotice");
  } catch {
    return { default: () => null };
  }
});

/** Flag de navegação do modal de boas-vindas ao sair sem concluir (components.md §16.6). */
export interface PlanNoticeLocationState {
  focusPlanNotice?: boolean;
}

const wantsFocus = (state: unknown): boolean =>
  typeof state === "object" && state !== null && (state as PlanNoticeLocationState).focusPlanNotice === true;

/**
 * Lugar do `PlanIntentNotice` na Home e em `/company` (feature 006, §16.6). Decide a variante sem
 * chamada extra (`resolvePlanIntentNotice`); com algo a mostrar (ou vindo do modal), recarrega o
 * resumo da empresa uma vez ao montar — só exibe depois, para refletir a confirmação sem "piscar"
 * um aviso errado. Remove a intenção já atendida pelo plano vigente. Empresa bloqueada: nada (o
 * `CompanyBlockedBanner` tem prioridade).
 */
export const PlanIntentNoticeSlot = () => {
  const { activeCompany, reloadActiveCompany } = useCompany();
  const intent = usePlanIntent();
  const { isOnline } = useConnectivity();
  const location = useLocation();
  const navigate = useNavigate();
  const { notice, clearIntent } = resolvePlanIntentNotice(activeCompany, intent);
  const [focusPending, setFocusPending] = useState(() => wantsFocus(location.state));
  /** Recarga feita (ou em andamento) por empresa: uma vez por montagem e empresa */
  const [reload, setReload] = useState<{ companyId: number; done: boolean } | null>(null);
  const companyId = activeCompany?.companyId ?? null;
  const shouldReload =
    isOnline && activeCompany?.myAccess.isOwner === true && (focusPending || notice !== null || clearIntent);
  const reloadStarted = companyId !== null && reload?.companyId === companyId;
  const reloading = reloadStarted ? reload?.done !== true : shouldReload;

  useEffect(() => {
    if (companyId === null || !shouldReload || reloadStarted) return;
    setReload({ companyId, done: false });
    void reloadActiveCompany().finally(() => {
      setReload((prev) => (prev?.companyId === companyId ? { companyId, done: true } : prev));
    });
  }, [companyId, shouldReload, reloadStarted, reloadActiveCompany]);

  useEffect(() => {
    if (clearIntent && !reloading) clearPlanIntent();
  }, [clearIntent, reloading]);

  const { pathname, search } = location;
  const onFocused = useCallback(() => {
    setFocusPending(false);
    // Consome a flag: voltar/recarregar a página não move o foco de novo
    navigate(`${pathname}${search}`, { replace: true, state: null });
  }, [navigate, pathname, search]);

  if (!notice || reloading) return null;

  return (
    <Suspense fallback={null}>
      <PlanIntentNotice notice={notice} offline={!isOnline} autoFocus={focusPending} onFocused={onFocused} />
    </Suspense>
  );
};

export default PlanIntentNoticeSlot;
