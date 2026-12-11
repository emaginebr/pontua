import { useState } from "react";
import { Navigate, useLocation } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { Briefcase, CircleCheck, Clock, Hourglass, UserPlus } from "lucide-react";
import type { LucideIcon } from "lucide-react";
import "../../i18n/cadastro";
import { Button } from "../../components/Button";
import { ErrorState } from "../../components/ErrorState";
import { LoadingState } from "../../components/LoadingState";
import { Notice } from "../../components/Notice";
import { PageHeader } from "../../components/PageHeader";
import { useAuth } from "../../hooks/useAuth";
import { useConnectivity } from "../../hooks/useConnectivity";
import type { CompanyInfo } from "../../types/company";
import { cn } from "../../utils/cn";
import { clearPlanIntent, readPlanIntent } from "../../utils/planIntent";
import { paths } from "../../routes/paths";
import { SignupLayout } from "./SignupLayout";
import { useSignupCompany } from "./useSignupCompany";
import type { DoneStepState, SignupPaymentState } from "./useSignupCompany";

const OFFLINE_HINT_ID = "concluir-offline";

const PAYMENT_STATES:readonly SignupPaymentState[] = ["free", "confirmed", "waiting", "deferred"];

const readState = (state: unknown): DoneStepState | null => {
  if (typeof state !== "object" || state === null) return null;
  const payment = (state as Partial<DoneStepState>).payment;
  return typeof payment === "string" && (PAYMENT_STATES as readonly string[]).includes(payment)
    ? (state as DoneStepState)
    : null;
};

/**
 * Situação do pagamento sem o estado da navegação (ex.: recarregou a página): cobrança pendente →
 * aguardando; plano pago vigente → confirmado; intenção adiada desta empresa → pendente; senão,
 * Grátis.
 */
const paymentFromCompany = (company: CompanyInfo): SignupPaymentState => {
  const plan = company.plan;
  if (plan?.pendingPayment) return "waiting";
  if (plan && plan.code !== "free") return "confirmed";
  const intent = readPlanIntent();
  return intent?.companyId === company.companyId && intent.deferredAt !== undefined ? "deferred" : "free";
};

const BADGES: Record<Exclude<SignupPaymentState, "free">, { icon: LucideIcon; key: string; className: string }> = {
  confirmed: { icon: CircleCheck, key: "cadastro:done.paymentConfirmed", className: "bg-success-soft text-success" },
  waiting: { icon: Hourglass, key: "cadastro:done.paymentWaiting", className: "bg-warning-soft text-warning" },
  deferred: { icon: Hourglass, key: "cadastro:done.paymentDeferred", className: "bg-warning-soft text-warning" },
};

/**
 * Passo 6 do assistente (`/signup/done`, components.md §17.7): resumo (empresa, plano,
 * situação do pagamento com selo texto + ícone), próximos passos e "Começar a usar" — encerra o
 * assistente (`POST onboarding/complete`), remove a intenção da landing (006: o aviso de
 * pagamento pendente assume na tela inicial) e abre o app.
 */
const StepDone = () => {
  const { t } = useTranslation();
  const location = useLocation();
  const { completeOnboarding } = useAuth();
  const { isOnline } = useConnectivity();
  const offline = !isOnline;
  const { company, loading, error: companyError, retry } = useSignupCompany();
  const [starting, setStarting] = useState(false);
  const [error, setError] = useState(false);
  const [finished, setFinished] = useState(false);
  const navState = readState(location.state);

  if (finished) return <Navigate to={paths.app()} replace />;

  const handleStart = async () => {
    if (starting || offline) return;
    setStarting(true);
    setError(false);
    try {
      await completeOnboarding();
      if (readPlanIntent()) clearPlanIntent();
      setFinished(true);
    } catch {
      setStarting(false);
      setError(true);
    }
  };

  const payment: SignupPaymentState = navState?.payment ?? (company ? paymentFromCompany(company) : "free");
  const planCode = navState?.plan ?? company?.plan?.code ?? "free";
  const period = navState ? navState.period : (company?.plan?.billingPeriod ?? null);
  const planName = t(`plano:names.${planCode}`);
  const planText =
    planCode === "free" || !period
      ? planName
      : t("plano:planWithPeriod", { plan: planName, period: t(`plano:periodsLower.${period}`) });
  const companyName = company?.name ?? "";
  const pending = payment === "waiting" || payment === "deferred";
  const badge = payment === "free" ? null : BADGES[payment];

  const nextSteps: Array<{ icon: LucideIcon; key: string }> = [
    { icon: UserPlus, key: "cadastro:done.nextInvite" },
    { icon: Briefcase, key: "cadastro:done.nextPositions" },
    { icon: Clock, key: "cadastro:done.nextPunch" },
  ];

  return (
    <SignupLayout step={6} skipPayment={payment === "free"}>
      <span className="grid size-[72px] place-items-center rounded-full bg-success-soft text-success">
        <CircleCheck aria-hidden="true" className="size-10" />
      </span>
      <PageHeader title={t("cadastro:done.title")} className="mb-0" />

      {loading ? (
        <LoadingState lines={4} />
      ) : companyError !== null ? (
        <ErrorState message={companyError || null} onRetry={retry} />
      ) : (
        <>
          <p className="text-body text-text">{t("cadastro:done.text", { company: companyName })}</p>
          <dl className="grid grid-cols-[auto_1fr] items-center gap-x-4 gap-y-2 rounded-control bg-surface-2 px-3.5 py-3 text-body-sm">
            <dt className="text-muted">{t("cadastro:done.company")}</dt>
            <dd className="font-[650] text-text">{companyName}</dd>
            <dt className="text-muted">{t("cadastro:done.plan")}</dt>
            <dd className="font-[650] text-text">{planText}</dd>
            <dt className="text-muted">{t("cadastro:done.payment")}</dt>
            <dd>
              {badge ? (
                <span
                  className={cn(
                    "inline-flex items-center gap-1 rounded-sm px-2 py-0.5 text-caption font-bold",
                    badge.className,
                  )}
                >
                  <badge.icon aria-hidden="true" className="size-3.5" />
                  {t(badge.key)}
                </span>
              ) : (
                <span className="text-muted">{t("cadastro:done.paymentNotApplicable")}</span>
              )}
            </dd>
          </dl>

          {pending && (
            <Notice variant="warning" icon={Hourglass} role={null}>
              {t("cadastro:done.pendingNotice")}
            </Notice>
          )}
          {payment === "waiting" && navState?.card === true && (
            // Volta do cartão ainda sem confirmação (components.md §18.4)
            <p className="text-caption text-muted">{t("cadastro:done.cardPendingHint")}</p>
          )}

          <section aria-labelledby="cadastro-proximos" className="flex flex-col gap-2">
            <h2 id="cadastro-proximos" className="text-title-sm text-text">
              {t("cadastro:done.nextTitle")}
            </h2>
            <ul className="flex flex-col gap-2 text-body-sm text-text">
              {nextSteps.map(({ icon: Icon, key }) => (
                <li key={key} className="flex items-center gap-2">
                  <Icon aria-hidden="true" className="size-4 shrink-0 text-primary" />
                  {t(key)}
                </li>
              ))}
            </ul>
          </section>

          {error && (
            <Notice variant="danger" role="alert">
              {t("cadastro:done.error")}
            </Notice>
          )}
          <Button
            fullWidth
            loading={starting}
            loadingText={t("cadastro:done.starting")}
            aria-disabled={offline || undefined}
            aria-describedby={offline ? OFFLINE_HINT_ID : undefined}
            onClick={() => void handleStart()}
          >
            {t("cadastro:done.start")}
          </Button>
          {offline && (
            <p id={OFFLINE_HINT_ID} className="text-caption text-muted">
              {t("comum:availableOnline")}
            </p>
          )}
        </>
      )}
    </SignupLayout>
  );
};

export default StepDone;
