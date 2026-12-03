import { useEffect, useState } from "react";
import { Link, useLocation } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { CircleArrowDown, Lock } from "lucide-react";
import { useCompany } from "../hooks/useCompany";
import { useConnectivity } from "../hooks/useConnectivity";
import { usePlan } from "../hooks/usePlan";
import { formatYmdNumeric } from "../utils/dateTime";
import { PLAN_ROUTE, formatCents, isCompanyBlocked } from "../utils/plan";
import { Button } from "./Button";
import { buttonClasses } from "./buttonStyles";

/** Query de `/empresa/plano` que abre o modal: pagar a cobrança vencida ou ir ao Grátis. */
export const PLAN_PAY_PARAM = "pagar";
export const PLAN_FREE_PARAM = "gratis";

const alertKey = (companyId: number): string => `pontua:bloqueio-avisado:${companyId}`;

/**
 * Aviso de empresa bloqueada por falta de pagamento (components.md §15.8), no topo de todas as
 * telas da empresa — menos em `/empresa/plano`, onde a cobrança vencida sobe ao topo com as mesmas
 * ações. Responsável: valor e vencimento, "Pagar agora" e "Mudar para o Grátis"; demais: "Fale com
 * o responsável". `role="alert"` na primeira exibição da sessão (por empresa), depois `status`.
 */
export const CompanyBlockedBanner = () => {
  const { t } = useTranslation();
  const { pathname } = useLocation();
  const { activeCompany } = useCompany();
  const { isOnline } = useConnectivity();
  const { overview, loadOverview } = usePlan();
  const blocked = isCompanyBlocked(activeCompany);
  const companyId = activeCompany?.companyId ?? null;
  const isOwner = activeCompany?.myAccess.isOwner === true;
  const onPlanPage = pathname === PLAN_ROUTE;
  // Empresa cujo aviso é a primeira exibição da sessão (`role="alert"`); as seguintes usam `status`
  const [alertFor, setAlertFor] = useState<number | null>(null);
  if (blocked && companyId !== null && alertFor !== companyId && !sessionStorage.getItem(alertKey(companyId))) {
    setAlertFor(companyId);
  }
  const firstShow = alertFor !== null && alertFor === companyId;

  // Responsável: valor e vencimento vêm da cobrança vencida (`GET plan`, só com o bloqueio)
  useEffect(() => {
    if (blocked && isOwner && !onPlanPage && overview === null && isOnline) void loadOverview();
  }, [blocked, isOwner, onPlanPage, overview, isOnline, loadOverview]);

  useEffect(() => {
    if (blocked && companyId !== null) sessionStorage.setItem(alertKey(companyId), "1");
  }, [blocked, companyId]);

  if (!blocked || onPlanPage) return null;

  const pending = overview?.pendingPayment ?? null;
  const overdue = pending && pending.kind === "renewal" && pending.status === "overdue" ? pending : null;
  const planName = activeCompany?.plan.name ?? "";

  return (
    <section
      role={firstShow ? "alert" : "status"}
      aria-labelledby="empresa-bloqueada"
      className="mb-4 flex items-start gap-3 rounded-card bg-danger-soft px-4 py-3.5 text-text"
    >
      <Lock aria-hidden="true" className="mt-0.5 size-6 shrink-0 text-danger" />
      <div className="flex min-w-0 flex-1 flex-col gap-1">
        <p id="empresa-bloqueada" className="text-body font-bold">
          {t("empresa:blocked.title")}
        </p>
        {isOwner ? (
          <>
            <p className="text-body-sm">
              {overdue
                ? t("empresa:blocked.ownerDetail", {
                    plan: planName,
                    value: formatCents(overdue.amountCents),
                    date: formatYmdNumeric(overdue.dueDate),
                  })
                : t("empresa:blocked.ownerGeneric")}
            </p>
            <div className="mt-2 flex flex-col gap-2 lg:flex-row">
              {isOnline ? (
                <Link to={`${PLAN_ROUTE}?${PLAN_PAY_PARAM}=1`} className={buttonClasses({ size: "sm" })}>
                  {t("empresa:blocked.payNow")}
                </Link>
              ) : (
                <Button size="sm" aria-disabled="true" aria-describedby="empresa-bloqueada-offline">
                  {t("empresa:blocked.payNow")}
                </Button>
              )}
              <Link to={`${PLAN_ROUTE}?${PLAN_FREE_PARAM}=1`} className={buttonClasses({ variant: "secondary", size: "sm" })}>
                <CircleArrowDown aria-hidden="true" className="size-5" />
                {t("empresa:blocked.toFree")}
              </Link>
            </div>
            {!isOnline && (
              <p id="empresa-bloqueada-offline" className="text-caption text-muted">
                {t("comum:availableOnline")}
              </p>
            )}
          </>
        ) : (
          <>
            <p className="text-body-sm">{t("empresa:blocked.memberDetail")}</p>
            <p className="text-caption text-muted">{t("empresa:blocked.memberCaption")}</p>
          </>
        )}
      </div>
    </section>
  );
};

export default CompanyBlockedBanner;
