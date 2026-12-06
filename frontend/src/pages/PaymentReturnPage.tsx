import { useEffect, useRef, useState } from "react";
import type { ReactNode } from "react";
import { Link, useNavigate } from "react-router-dom";
import { Trans, useTranslation } from "react-i18next";
import { CircleX, CloudOff, LoaderCircle, Receipt, RefreshCw } from "lucide-react";
import type { LucideIcon } from "lucide-react";
import "../i18n/cadastro";
import "../i18n/pagamento";
import { BareLayout } from "../components/BareLayout";
import { buttonClasses } from "../components/buttonStyles";
import { Notice } from "../components/Notice";
import { useAuth } from "../hooks/useAuth";
import { useCompany } from "../hooks/useCompany";
import { useConnectivity } from "../hooks/useConnectivity";
import { usePaymentReturnCheck } from "../hooks/usePaymentReturnCheck";
import { usePlan } from "../hooks/usePlan";
import { cn } from "../utils/cn";
import { notifySuccess, notifyWarning } from "../utils/notify";
import { clearPaymentReturn, readPaymentReturn } from "../utils/paymentReturn";
import type { PaymentReturnRecord, PlanPageFocusState } from "../utils/paymentReturn";
import { isPaidPlanCode, planChoiceSearch } from "../utils/planIntent";
import { SignupLayout } from "./signup/SignupLayout";
import type { DoneStepState } from "./signup/useSignupCompany";

/** Estados com conteúdo nesta página (C, D e E da §18.4); A/B = conferindo. */
type FinalState = "declined" | "invalid" | "unknown";

const CIRCLE = "grid size-[72px] shrink-0 place-items-center rounded-full";
/** Ações: largura total < 1024; ≥ 1024 com a largura do conteúdo, à esquerda */
const ACTIONS = "flex w-full flex-col gap-2 lg:w-auto lg:flex-row lg:items-center [&>*]:w-full lg:[&>*]:w-auto";

/**
 * Volta automática do Asaas depois do pagamento com cartão (`/pagamento/retorno`,
 * components.md §18.4). O Asaas não diz qual contratação era: a página lê o registro local da
 * §18.3 (`pontua:paymentReturn`), confere `GET payments/{id}` por até 30 s de tela visível e
 * segue sozinha — assistente → passo 6 (`/cadastro/concluir`) com "Confirmado"/"Aguardando";
 * troca de plano → `/empresa/plano` com toast. Recusa, cobrança que não vale mais e "sem
 * informação" ficam nesta página. O registro é apagado em qualquer desfecho. Chunk fora do
 * precache (`vite.config.ts`): pagamento só funciona com conexão.
 */
const PaymentReturnPage = () => {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const { user } = useAuth();
  const { isOnline } = useConnectivity();
  const { companies, activeCompany, initialized, selectCompany } = useCompany();
  const { refreshAfterPayment } = usePlan();
  // Lido uma vez ao montar (recarregar a página durante a conferência não perde o registro)
  const [record] = useState<PaymentReturnRecord | null>(() => readPaymentReturn());
  /** A troca para a empresa do registro terminou (com ou sem sucesso) */
  const [selectDone, setSelectDone] = useState(false);
  const selectingRef = useRef(false);
  const handledRef = useRef(false);
  const headingRef = useRef<HTMLHeadingElement>(null);
  const onboarding = user?.onboarding.pending === true;

  const recordCompanyKnown = record !== null && companies.some((item) => item.companyId === record.companyId);
  const companyReady = initialized && record !== null && activeCompany?.companyId === record.companyId;
  /** Lista de empresas carregada e a empresa do registro não está nela (outra conta/sem acesso) */
  const foreignCompany = initialized && record !== null && !recordCompanyKnown;

  // A cobrança é lida pela empresa ativa: ativa a empresa do registro (se o usuário tem acesso)
  useEffect(() => {
    if (!initialized || !record || !recordCompanyKnown || companyReady || selectingRef.current) return;
    selectingRef.current = true;
    selectCompany(record.companyId)
      .catch(() => undefined)
      .finally(() => setSelectDone(true));
  }, [initialized, record, recordCompanyKnown, companyReady, selectCompany]);

  const check = usePaymentReturnCheck(record?.paymentId ?? null, companyReady);

  const finalState: FinalState | null =
    record === null || foreignCompany || (selectDone && !companyReady) || check.outcome?.kind === "unknown"
      ? "unknown"
      : check.outcome?.kind === "declined"
        ? "declined"
        : check.outcome?.kind === "invalid"
          ? "invalid"
          : null;

  const planName = record ? t(`plano:names.${record.planCode}`) : "";
  const planLabel = record
    ? t("plano:planWithPeriod", { plan: planName, period: t(`plano:periodsLower.${record.billingPeriod}`) })
    : "";

  // Pago ou ainda aguardando: segue sozinho (uma vez)
  const outcome = check.outcome;
  useEffect(() => {
    if (!record || !outcome || handledRef.current) return;
    if (outcome.kind !== "confirmed" && outcome.kind !== "waiting") return;
    handledRef.current = true;
    clearPaymentReturn();
    const confirmed = outcome.kind === "confirmed";
    if (record.origin === "signup") {
      const state: DoneStepState = {
        payment: confirmed ? "confirmed" : "waiting",
        plan: record.planCode,
        period: record.billingPeriod,
        card: true,
      };
      navigate("/cadastro/concluir", { replace: true, state });
      return;
    }
    // Troca de plano: limites novos valem na hora (recarrega o plano e a empresa ativa)
    void refreshAfterPayment().catch(() => undefined);
    if (confirmed) {
      notifySuccess(t("pagamento:confirmed.announce"), t("pagamento:confirmed.planChanged", { plan: planName }));
    } else {
      notifyWarning(t("pagamento:return.pendingToastTitle"), t("pagamento:return.pendingToastText"));
    }
    const state: PlanPageFocusState = { focusMyPlan: true };
    navigate("/empresa/plano", { replace: true, state });
  }, [record, outcome, navigate, refreshAfterPayment, t, planName]);

  // Estados C/D/E: o registro sai e o foco vai para o novo `h1` (sem `role="alert"`)
  useEffect(() => {
    if (finalState === null) return;
    clearPaymentReturn();
  }, [finalState]);

  // Foco no `h1` ao montar e a cada troca de estado
  useEffect(() => {
    const frame = requestAnimationFrame(() => headingRef.current?.focus({ preventScroll: false }));
    return () => cancelAnimationFrame(frame);
  }, [finalState]);

  useEffect(() => {
    const title =
      finalState === "declined"
        ? t("pagamento:return.declinedTitle")
        : finalState === "invalid"
          ? t("pagamento:return.invalidTitle")
          : finalState === "unknown"
            ? t("pagamento:return.unknownTitle")
            : t("pagamento:return.checkingTitle");
    document.title = t("comum:pageTitle", { title });
  }, [finalState, t]);

  const signup = record?.origin === "signup";
  const paidChoice = record && isPaidPlanCode(record.planCode) ? { plan: record.planCode, period: record.billingPeriod } : null;

  const heading = (text: string) => (
    <h1 ref={headingRef} tabIndex={-1} className="text-title-lg break-words text-text">
      {text}
    </h1>
  );

  const circle = (Icon: LucideIcon, tone: "primary" | "danger", spinning = false) => (
    <span className={cn(CIRCLE, tone === "primary" ? "bg-primary-soft text-primary" : "bg-danger-soft text-danger")}>
      <Icon aria-hidden="true" className={cn("size-10", spinning && "animate-spin motion-reduce:animate-none")} />
    </span>
  );

  /** "Tentar de novo" (C/D): assistente → seção B do passo 5; plano → `/empresa/plano`. */
  const retryLink = (
    <Link
      to={
        signup
          ? paidChoice
            ? `/cadastro/pagamento?${planChoiceSearch(paidChoice)}`
            : "/cadastro/plano"
          : "/empresa/plano"
      }
      replace
      className={buttonClasses({ variant: "primary" })}
    >
      <RefreshCw aria-hidden="true" className="size-5" />
      {t("pagamento:return.retry")}
    </Link>
  );

  const payLaterState: DoneStepState | null = record
    ? { payment: "deferred", plan: record.planCode, period: record.billingPeriod }
    : null;

  const retryActions = (
    <div className={ACTIONS}>
      {retryLink}
      {signup && payLaterState && (
        <Link to="/cadastro/concluir" replace state={payLaterState} className={buttonClasses({ variant: "tertiary" })}>
          {t("cadastro:payment.payLater")}
        </Link>
      )}
    </div>
  );

  let content: ReactNode;
  if (finalState === "declined") {
    content = (
      <>
        {circle(CircleX, "danger")}
        {heading(t("pagamento:return.declinedTitle"))}
        <p className="text-body text-text">
          {signup ? t("pagamento:return.declinedSignup") : t("pagamento:return.declinedPlan")}
        </p>
        <p className="text-caption text-muted">{t("pagamento:return.declinedHint")}</p>
        {retryActions}
      </>
    );
  } else if (finalState === "invalid") {
    content = (
      <>
        {circle(CircleX, "danger")}
        {heading(t("pagamento:return.invalidTitle"))}
        <p className="text-body text-text">{t("pagamento:return.invalidText")}</p>
        {retryActions}
      </>
    );
  } else if (finalState === "unknown") {
    content = (
      <>
        {circle(Receipt, "primary")}
        {heading(t("pagamento:return.unknownTitle"))}
        <p className="text-body text-text">{t("pagamento:return.unknownText")}</p>
        <p className="text-caption text-muted">{t("pagamento:return.unknownHint")}</p>
        <div className={ACTIONS}>
          {onboarding ? (
            <Link to="/cadastro/pagamento" replace className={buttonClasses({ variant: "primary" })}>
              {t("pagamento:return.backToSignup")}
            </Link>
          ) : (
            <Link to="/empresa/plano" replace className={buttonClasses({ variant: "primary" })}>
              {t("pagamento:return.seePlan")}
            </Link>
          )}
        </div>
      </>
    );
  } else {
    // A/B — conferindo (sem botão: não há decisão a tomar)
    content = (
      <>
        {circle(LoaderCircle, "primary", isOnline)}
        {heading(t("pagamento:return.checkingTitle"))}
        <p className="text-body text-text">
          <Trans
            t={t}
            i18nKey="pagamento:return.checkingText"
            values={{ plan: planLabel }}
            components={{ strong: <strong className="font-bold" /> }}
          />
        </p>
        {isOnline ? (
          // Renderizada já com o texto inicial; muda no máximo uma vez ("Falta pouco")
          <p role="status" aria-live="polite" aria-atomic="true" className="text-caption text-muted">
            {check.slow ? t("pagamento:return.checkingSlow") : t("pagamento:return.checkingHint")}
          </p>
        ) : (
          <Notice variant="offline" icon={CloudOff}>
            {t("pagamento:return.offline")}
          </Notice>
        )}
      </>
    );
  }

  const body = <div className="flex flex-col items-start gap-4">{content}</div>;

  return signup ? (
    <SignupLayout step={5} top>
      {body}
    </SignupLayout>
  ) : (
    <BareLayout>{body}</BareLayout>
  );
};

export default PaymentReturnPage;
