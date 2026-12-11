import { useEffect, useRef, useState } from "react";
import type { ReactNode } from "react";
import { Link, Navigate, useNavigate, useSearchParams } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { ChevronLeft, CircleCheck, Info, RefreshCw } from "lucide-react";
import "../../i18n/cadastro";
import "../../i18n/pagamento";
import "../../i18n/plano";
import { BillingProfileForm } from "../../components/BillingProfileForm";
import { Button } from "../../components/Button";
import { buttonClasses } from "../../components/buttonStyles";
import { ErrorState } from "../../components/ErrorState";
import { LoadingState } from "../../components/LoadingState";
import { Notice } from "../../components/Notice";
import { PageHeader } from "../../components/PageHeader";
import { CardName } from "../../components/CardName";
import { CardCheckout } from "../../components/CardCheckout";
import { cardSubmitResultOf } from "../../components/CreditCardForm";
import type { CreditCardFormNotice, CreditCardSubmitResult } from "../../components/CreditCardForm";
import { METHOD_UNAVAILABLE_NOTICE_ID } from "../../components/PaymentMethodPicker";
import { PaymentMethodStep, PaymentWaitStep } from "../../components/PaymentSteps";
import type { PaymentChangeError } from "../../components/PaymentSteps";
import { ProrationSummary } from "../../components/ProrationSummary";
import { BillingProvider } from "../../Contexts/BillingContext";
import { useAuth } from "../../hooks/useAuth";
import { useBilling } from "../../hooks/useBilling";
import { useConnectivity } from "../../hooks/useConnectivity";
import { usePaymentStatus } from "../../hooks/usePaymentStatus";
import { usePlan } from "../../hooks/usePlan";
import {
  isApiError,
  isBillingProfileRequiredError,
  isPaymentPendingError,
  isPaymentRefusedError,
  isPaymentUnavailableError,
  paymentOfError,
  toErrorMessage,
} from "../../Services/apiClient";
import type { PaymentDetailInfo, PaymentInfo, PaymentInsertInfo, PaymentMethod } from "../../types/payment";
import type { PlanChangeResult, PlanPreviewInfo } from "../../types/plan";
import { isInvalidPayment, isPaymentOff } from "../../utils/payment";
import { formatCents, priceCents } from "../../utils/plan";
import { isPaidPlanCode, parsePlanParams, planChoiceQuery } from "../../utils/planIntent";
import { paths } from "../../routes/paths";
import type { PlanChoice } from "../../utils/planIntent";
import { SignupLayout } from "./SignupLayout";
import { useSignupCompany } from "./useSignupCompany";
import type { DoneStepState, SignupPaymentState } from "./useSignupCompany";

/** Seções do passo 5 — as etapas da 005/008, uma por vez (components.md §17.6 e §19). */
type Section = "profile" | "method" | "card" | "payment" | "confirmed";

const OFFLINE_HINT_ID = "pagamento-offline";

/**
 * Passo 5 do assistente (`/signup/payment?plan&period`, components.md §17.6): as etapas do
 * `PlanChangeModal` (dados de cobrança, forma de pagamento, instruções com espera) como seções
 * com `h2`, sem "Passo X de Y" interno. "Pagar depois" e "Continuar" (com a cobrança gerada)
 * levam à conclusão; a empresa usa o Grátis até a confirmação.
 */
const StepPayment = () => {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const [searchParams] = useSearchParams();
  const { user } = useAuth();
  const { isOnline } = useConnectivity();
  const { company, loading: companyLoading, error: companyError, retry } = useSignupCompany();
  const { overview, error: overviewError, loadOverview, change, refreshAfterPayment, getPreview } = usePlan();
  const {
    profile: billingProfile,
    profileLoaded,
    loading: profileLoading,
    loadProfile,
    getPayment,
    downloadBoleto,
  } = useBilling();
  const [section, setSection] = useState<Section | null>(null);
  const [method, setMethod] = useState<PaymentMethod>("pix");
  const [payment, setPayment] = useState<PaymentInfo | null>(null);
  const [changeError, setChangeError] = useState<PaymentChangeError | null>(null);
  const [profileRequired, setProfileRequired] = useState(false);
  const [submitting, setSubmitting] = useState(false);
  const [cardNotice, setCardNotice] = useState<CreditCardFormNotice | null>(null);
  const [pendingExists, setPendingExists] = useState(false);
  const [paidPayment, setPaidPayment] = useState<PaymentDetailInfo | null>(null);
  const [cardSaved, setCardSaved] = useState<boolean | null>(null);
  /** Prévia (`GET plan/preview`, 008 US7): total agora (empresa nova: sem crédito) e próxima cobrança */
  const [preview, setPreview] = useState<PlanPreviewInfo | null>(null);
  const [previewLoading, setPreviewLoading] = useState(false);
  const [previewError, setPreviewError] = useState<string | null>(null);
  const [previewAttempt, setPreviewAttempt] = useState(0);
  const headingRef = useRef<HTMLHeadingElement>(null);
  const doneRef = useRef<HTMLButtonElement>(null);
  const previousSection = useRef<Section | null>(null);
  const offline = !isOnline;
  const companyId = company?.companyId ?? null;
  const urlChoice = parsePlanParams(searchParams);

  useEffect(() => {
    if (companyId !== null && overview === null) void loadOverview();
  }, [companyId, overview, loadOverview]);

  // Primeira seção, quando o `overview` chega: cobrança já gerada (volta à tela) → instruções;
  // sem dados de cobrança → dados; senão, forma de pagamento
  const pendingContract =
    overview?.pendingPayment && overview.pendingPayment.kind !== "renewal" && overview.pendingPayment.status === "pending"
      ? overview.pendingPayment
      : null;
  if (section === null && overview) {
    if (pendingContract) {
      setPayment(pendingContract);
      setMethod(pendingContract.method);
      setSection("payment");
    } else {
      setSection(overview.billingProfileComplete ? "method" : "profile");
    }
  }

  // --- Espera do pagamento ---------------------------------------------------------------------
  const paymentStatus = usePaymentStatus({
    paymentId: payment?.paymentId ?? null,
    active: section === "payment",
    load: getPayment,
  });
  const detail = paymentStatus.detail;
  const detailStatus = detail?.status ?? null;
  const invalid = detail !== null && isInvalidPayment(detail);

  // Confirmado: plano e empresa recarregados na hora. Cartão recusado na análise: volta ao cartão
  useEffect(() => {
    if (section !== "payment" || !detail) return;
    if (detailStatus === "confirmed") {
      setPaidPayment(detail);
      setSection("confirmed");
      void refreshAfterPayment();
    } else if (detailStatus === "declined" && detail.method === "creditCard") {
      setCardNotice({
        kind: "refused",
        message: detail.failureReason ?? t("pagamento:card.refused"),
        detail: t("pagamento:welcome.declinedDetail"),
      });
      setPayment(null);
      setSection("card");
    }
  }, [section, detail, detailStatus, refreshAfterPayment, t]);

  // Cartão: o titular vem dos dados de cobrança (nome e e-mail; o documento só mascarado)
  useEffect(() => {
    if (section === "card" && !profileLoaded && overview?.billingProfileComplete) void loadProfile();
  }, [section, profileLoaded, overview?.billingProfileComplete, loadProfile]);

  // Troca de seção: foco no `h2` da seção (no confirmado, no "Continuar")
  useEffect(() => {
    if (section === null) return;
    const previous = previousSection.current;
    previousSection.current = section;
    if (previous === null || previous === section) return;
    const frame = window.requestAnimationFrame(() => (section === "confirmed" ? doneRef : headingRef).current?.focus());
    return () => window.cancelAnimationFrame(frame);
  }, [section]);

  // Plano da contratação: o da URL ou o da cobrança já gerada
  const paymentChoice: PlanChoice | null =
    payment && isPaidPlanCode(payment.plan) ? { plan: payment.plan, period: payment.billingPeriod } : null;
  const choice: PlanChoice | null = urlChoice ?? paymentChoice;
  const catalogPlan = choice && overview ? (overview.plans.find((plan) => plan.code === choice.plan) ?? null) : null;
  const paymentOff = overview ? isPaymentOff(overview) : false;

  // Prévia da contratação (US7): o valor do botão do cartão e o resumo vêm do servidor
  const choicePlan = choice?.plan ?? null;
  const choicePeriod = choice?.period ?? null;
  const needsPreview = overview !== null && !paymentOff && choicePlan !== null && choicePeriod !== null && section !== "confirmed";
  useEffect(() => {
    if (!needsPreview || choicePlan === null || choicePeriod === null) return;
    let active = true;
    setPreviewLoading(true);
    setPreviewError(null);
    getPreview(choicePlan, choicePeriod)
      .then((data) => {
        if (active) setPreview(data);
      })
      .catch((err: unknown) => {
        if (active) setPreviewError(toErrorMessage(err));
      })
      .finally(() => {
        if (active) setPreviewLoading(false);
      });
    return () => {
      active = false;
    };
  }, [needsPreview, choicePlan, choicePeriod, getPreview, previewAttempt]);

  // Sem plano pago escolhido (URL inválida, sem cobrança gerada): volta à escolha do plano
  if (overview && section !== null && catalogPlan === null) {
    return <Navigate to={paths.signupPlan()} replace />;
  }

  const planName = choice ? (catalogPlan?.name ?? t(`plano:names.${choice.plan}`)) : "";
  const planWithPeriod = choice
    ? t("plano:planWithPeriod", { plan: planName, period: t(`plano:periodsLower.${choice.period}`) })
    : "";
  const priceText =
    choice && catalogPlan
      ? `${formatCents(priceCents(catalogPlan, choice.period))}${choice.period === "yearly" ? t("plano:card.perYear") : t("plano:card.perMonth")}`
      : "";

  const finish = (state: SignupPaymentState) => {
    const next: DoneStepState = {
      payment: state,
      plan: choice?.plan,
      period: choice?.period ?? null,
      // Cartão: o passo 6 mostra a linha "costumam ser confirmados em poucos minutos" (§18.4)
      card: payment?.method === "creditCard" || undefined,
    };
    navigate(paths.signupDone(), { state: next });
  };

  /** Resposta da contratação: espera (PIX/boleto/cartão em análise) ou confirmado. */
  const applyResult = (result: PlanChangeResult) => {
    if (result.result === "pending" && result.payment) {
      setPendingExists(false);
      setPayment(result.payment);
      setSection("payment");
    } else {
      // Cartão aprovado, simulado (vale na hora) ou já resolvido no servidor
      if (result.payment) {
        setPayment(result.payment);
        setPaidPayment(result.payment);
      }
      setCardSaved(result.cardSaved ?? null);
      setSection("confirmed");
    }
  };

  /** Erros que mudam de seção: dados de cobrança faltando; 409 com a cobrança que já aguardava. */
  const handleSectionError = (err: unknown): boolean => {
    if (isBillingProfileRequiredError(err)) {
      setProfileRequired(true);
      setSection("profile");
      return true;
    }
    if (isPaymentPendingError(err)) {
      const pending = paymentOfError(err);
      if (!pending) return false;
      setPayment(pending);
      setPendingExists(true);
      setSection("payment");
      return true;
    }
    return false;
  };

  /** Envio do `CreditCardForm` (o bloco de pagamento vai direto na requisição). */
  const submitCard = async (info: PaymentInsertInfo): Promise<CreditCardSubmitResult> => {
    if (!choice) return { status: "done" };
    try {
      applyResult(await change({ plan: choice.plan, billingPeriod: choice.period, payment: info }));
      return { status: "done" };
    } catch (err) {
      if (handleSectionError(err)) return { status: "done" };
      const result = cardSubmitResultOf(err, {
        currentPlan: t("plano:names.free"),
        unavailableDetail: t("pagamento:welcome.gatewayDetail"),
        savedCard: info.useSavedCard === true,
      });
      return result.status === "refused" ? { ...result, detail: t("pagamento:welcome.declinedDetail") } : result;
    }
  };

  const handleStartPayment = async () => {
    if (!choice || submitting || offline || paymentOff) return;
    if (method === "creditCard") {
      setChangeError(null);
      setCardNotice(null);
      setSection("card");
      return;
    }
    setSubmitting(true);
    setChangeError(null);
    try {
      applyResult(await change({ plan: choice.plan, billingPeriod: choice.period, payment: { method } }));
    } catch (err) {
      if (handleSectionError(err)) {
        // seção já trocada
      } else if (isPaymentRefusedError(err)) {
        setChangeError({ message: t("plano:modal.declined"), detail: t("pagamento:welcome.declinedDetail"), retry: true });
      } else if (isPaymentUnavailableError(err)) {
        setChangeError({ message: err.mensagem, detail: t("pagamento:welcome.gatewayDetail"), retry: true });
      } else if (isApiError(err) && err.status === 409) {
        setChangeError({ message: err.mensagem, retry: true });
      } else {
        setChangeError({ message: toErrorMessage(err), retry: false });
      }
    } finally {
      setSubmitting(false);
    }
  };

  const sectionTitle =
    section === "profile"
      ? t("pagamento:steps.profileTitle")
      : section === "method"
        ? t("pagamento:steps.methodTitle")
        : section === "card"
          ? t("pagamento:instructions.titles.creditCard")
        : section === "payment"
          ? t(`pagamento:instructions.titles.${payment?.method ?? method}`)
          : null;

  const offlineHint = offline && (
    <p id={OFFLINE_HINT_ID} className="text-caption text-muted">
      {t("comum:availableOnline")}
    </p>
  );

  // `aria-disabled` (padrão do app): fica na ordem de foco enquanto salva/gera, o clique é ignorado
  const payLater = (unavailable = false) => (
    <Button
      variant="tertiary"
      fullWidth
      aria-disabled={unavailable || undefined}
      onClick={() => {
        if (!unavailable) finish("deferred");
      }}
    >
      {t("cadastro:payment.payLater")}
    </Button>
  );

  const renderSection = (): ReactNode => {
    if (!overview || section === null) {
      return overviewError ? (
        <ErrorState message={overviewError} onRetry={() => void loadOverview()} />
      ) : (
        <LoadingState lines={4} />
      );
    }
    if (section === "profile") {
      return (
        <BillingProfileForm
          defaultEmail={user?.email ?? ""}
          onSaved={() => {
            setProfileRequired(false);
            setSection("method");
            void loadOverview();
          }}
          notice={
            <>
              <p className="text-caption text-muted">{t("pagamento:steps.profileIntro")}</p>
              {profileRequired && (
                <Notice variant="danger" role="alert">
                  {t("pagamento:change.profileRequired")}
                </Notice>
              )}
            </>
          }
          footer={({ busy, failed, offline: formOffline }) => (
            <div className="mt-2 flex flex-col gap-2">
              <Button
                type="submit"
                fullWidth
                loading={busy}
                loadingText={t("comum:saving")}
                aria-disabled={formOffline || undefined}
                aria-describedby={formOffline ? OFFLINE_HINT_ID : undefined}
                icon={failed ? <RefreshCw aria-hidden="true" className="size-5" /> : undefined}
              >
                {failed ? t("comum:retry") : t("pagamento:steps.continue")}
              </Button>
              {offlineHint}
              {payLater(busy)}
            </div>
          )}
        />
      );
    }
    if (section === "method") {
      return (
        <>
          {needsPreview && choice && (
            // Empresa nova no Grátis: sem linha de crédito (components.md §19.13)
            <ProrationSummary
              preview={preview}
              loading={previewLoading}
              error={previewError}
              onRetry={() => setPreviewAttempt((attempt) => attempt + 1)}
              currentPlanName={t("plano:names.free")}
              targetPlanName={planName}
              billingPeriod={choice.period}
              minimumChargeCents={overview.payments.minimumChargeCents}
            />
          )}
          <PaymentMethodStep
            method={method}
            onMethodChange={setMethod}
            methods={overview.payments.methods.length > 0 ? overview.payments.methods : undefined}
            disabled={submitting || offline}
            mode={overview.paymentMode}
            unavailable={paymentOff}
            savedCard={overview.payments.savedCardEnabled ? overview.savedCard : null}
            error={changeError}
          />
          <div className="flex flex-col gap-2">
            <Button
              fullWidth
              loading={submitting}
              loadingText={t("pagamento:steps.generating")}
              aria-disabled={offline || paymentOff || undefined}
              aria-describedby={
                [offline ? OFFLINE_HINT_ID : null, paymentOff ? METHOD_UNAVAILABLE_NOTICE_ID : null].filter(Boolean).join(" ") ||
                undefined
              }
              icon={changeError?.retry ? <RefreshCw aria-hidden="true" className="size-5" /> : undefined}
              onClick={() => void handleStartPayment()}
            >
              {changeError?.retry ? t("comum:retry") : t("pagamento:steps.toPayment")}
            </Button>
            {offlineHint}
            {payLater(submitting)}
          </div>
        </>
      );
    }
    if (section === "card") {
      if (!profileLoaded && profileLoading) return <LoadingState lines={4} label={t("pagamento:page.loading")} />;
      const listPrice = catalogPlan && choice ? priceCents(catalogPlan, choice.period) : 0;
      return (
        <CardCheckout
          amountCents={preview?.totalAmountCents ?? listPrice}
          caption={t(choice?.period === "yearly" ? "pagamento:card.captionYearly" : "pagamento:card.captionMonthly", {
            plan: planWithPeriod,
            value: formatCents(preview?.nextChargeAmountCents ?? listPrice),
          })}
          holderDefaults={{
            name: billingProfile?.name ?? "",
            email: billingProfile?.email ?? user?.email ?? "",
            documentMasked: billingProfile?.cpfCnpjMasked ?? null,
          }}
          savedCard={overview.savedCard}
          savedCardEnabled={overview.payments.savedCardEnabled}
          onSavedCardUnavailable={() => void loadOverview()}
          initialNotice={cardNotice}
          onSubmit={submitCard}
          footer={({ busy, submit }) => (
            <div className="mt-2 flex flex-col gap-2">
              {submit}
              <Button
                variant="tertiary"
                fullWidth
                aria-disabled={busy || undefined}
                icon={<ChevronLeft aria-hidden="true" className="size-5" />}
                onClick={() => {
                  if (!busy) setSection("method");
                }}
              >
                {t("comum:back")}
              </Button>
              {payLater(busy)}
            </div>
          )}
        />
      );
    }
    if (section === "payment") {
      return (
        <>
          <PaymentWaitStep
            payment={payment}
            status={paymentStatus}
            planLabel={planWithPeriod}
            waitText={t("cadastro:payment.waitText")}
            mode={overview.paymentMode}
            onDownloadBoleto={downloadBoleto}
            pendingExists={pendingExists}
            onNewCharge={() => {
              setPayment(null);
              setPendingExists(false);
              setChangeError(null);
              setSection("method");
            }}
          />
          <Button fullWidth onClick={() => finish(invalid ? "deferred" : "waiting")}>
            {t("cadastro:payment.continue")}
          </Button>
        </>
      );
    }
    return (
      <>
        <div role="status" className="flex items-start gap-2.5 rounded-md bg-success-soft px-3.5 py-3 text-body-sm text-text">
          <CircleCheck aria-hidden="true" className="mt-0.5 size-5 shrink-0 text-success" />
          <p>
            <strong className="font-bold">{t("pagamento:confirmed.announce")}</strong>{" "}
            {t("cadastro:payment.confirmed", { company: company?.name ?? "", plan: planName })}
            {paidPayment?.method === "creditCard" && paidPayment.card && (
              <>
                {" "}
                {t("pagamento:confirmed.paidWith", { value: formatCents(paidPayment.amountCents) })}{" "}
                <CardName card={paidPayment.card} />.
              </>
            )}
          </p>
        </div>
        {cardSaved === true && (
          <Notice variant="success" role={null}>
            {t("pagamento:confirmed.cardSaved")}
          </Notice>
        )}
        {cardSaved === false && (
          <Notice variant="neutral" icon={Info} role={null}>
            {t("pagamento:confirmed.cardNotSaved")}
          </Notice>
        )}
        <Button ref={doneRef} fullWidth onClick={() => finish("confirmed")}>
          {t("cadastro:payment.continue")}
        </Button>
      </>
    );
  };

  return (
    <SignupLayout step={5} top>
      <PageHeader title={t("cadastro:payment.title")} className="mb-0" />
      {companyLoading ? (
        <LoadingState lines={4} />
      ) : companyError !== null ? (
        <ErrorState message={companyError || null} onRetry={retry} />
      ) : (
        <>
          {choice && (
            <div className="flex flex-wrap items-center justify-between gap-x-3 gap-y-1">
              <p className="text-body-sm text-text">
                <strong className="font-bold">{planWithPeriod}</strong>
                {priceText && (
                  <>
                    {" · "}
                    <span className="tabular-nums">{priceText}</span>
                  </>
                )}
              </p>
              {section !== "payment" && section !== "confirmed" && (
                <Link
                  to={paths.signupPlan(planChoiceQuery(choice))}
                  className={buttonClasses({ variant: "tertiary", size: "sm" })}
                >
                  <ChevronLeft aria-hidden="true" className="size-4" />
                  {t("cadastro:payment.changePlan")}
                </Link>
              )}
            </div>
          )}
          {section !== "confirmed" && (
            <Notice variant="info" role={null}>
              {t("pagamento:welcome.freeMeanwhile")}
            </Notice>
          )}
          {sectionTitle && (
            <h2 ref={headingRef} tabIndex={-1} className="text-title-sm text-text">
              {sectionTitle}
            </h2>
          )}
          {renderSection()}
        </>
      )}
    </SignupLayout>
  );
};

/** `BillingProvider` local (como na `PlanPage`): contexto de cobrança fora da casca/precache. */
const StepPaymentWithBilling = () => (
  <BillingProvider>
    <StepPayment />
  </BillingProvider>
);

export default StepPaymentWithBilling;
