import { useCallback, useEffect } from "react";
import { useSearchParams } from "react-router-dom";
import { PLANS_ANCHOR, paths } from "../routes/paths";
import {
  PLAN_PARAM,
  PLAN_PERIOD_PARAM,
  parsePlanParams,
  planChoiceQuery,
  readPlanIntent,
  savePlanIntent,
} from "../utils/planIntent";
import type { PlanChoice } from "../utils/planIntent";
import { useKeepFree } from "./useKeepFree";
import { usePlanIntent } from "./usePlanIntent";

export interface ChosenPlanFromUrl {
  /** Escolha exibida (da URL ou, sem parâmetros, da intenção gravada); `null` = fluxo atual */
  choice: PlanChoice | null;
  /** Query a preservar nos links entre cadastro e login (`?plan&period` ou vazio) */
  search: string;
  /** Destino de "Trocar plano": a landing na mesma periodicidade, na seção de planos */
  changeHref: string;
  keepFree: () => void;
  /** Texto do `status` "Plano Grátis selecionado…" */
  announcement: string;
}

/**
 * Cadastro e login com plano escolhido (feature 006, R-01/R-02): `?plan&period` válidos gravam a
 * intenção (parâmetro inválido é ignorado sem erro); sem parâmetros, vale a intenção gravada
 * (ex.: PWA, ou volta depois). "Seguir no Grátis" remove a intenção e os parâmetros da URL.
 */
export const useChosenPlanFromUrl = (): ChosenPlanFromUrl => {
  const [searchParams, setSearchParams] = useSearchParams();
  const intent = usePlanIntent();
  const fromUrl = parsePlanParams(searchParams);
  const urlPlan = fromUrl?.plan ?? null;
  const urlPeriod = fromUrl?.period ?? null;

  useEffect(() => {
    if (!urlPlan || !urlPeriod) return;
    const current = readPlanIntent();
    // Mesma escolha ainda sem empresa: mantém a data original (não renova as 24 h a cada visita)
    if (current && current.plan === urlPlan && current.period === urlPeriod && current.companyId === undefined) return;
    savePlanIntent({ plan: urlPlan, period: urlPeriod });
  }, [urlPlan, urlPeriod]);

  const removeParams = useCallback(() => {
    setSearchParams(
      (previous) => {
        const params = new URLSearchParams(previous);
        params.delete(PLAN_PARAM);
        params.delete(PLAN_PERIOD_PARAM);
        return params;
      },
      { replace: true },
    );
  }, [setSearchParams]);
  const { announcement, keepFree } = useKeepFree(removeParams);

  const choice: PlanChoice | null =
    urlPlan && urlPeriod ? { plan: urlPlan, period: urlPeriod } : intent ? { plan: intent.plan, period: intent.period } : null;

  return {
    choice,
    search: choice ? `?${new URLSearchParams(planChoiceQuery(choice)).toString()}` : "",
    changeHref: paths.home({ [PLAN_PERIOD_PARAM]: choice?.period ?? "monthly" }, PLANS_ANCHOR),
    keepFree,
    announcement,
  };
};

export default useChosenPlanFromUrl;
