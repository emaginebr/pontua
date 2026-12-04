import { useEffect, useRef, useState } from "react";
import type { ReactNode } from "react";
import { Link, useNavigate } from "react-router-dom";
import { useTranslation } from "react-i18next";
import {
  ArrowRight,
  CalendarClock,
  ChevronLeft,
  CircleAlert,
  CircleArrowUp,
  CircleCheck,
  Hourglass,
  RefreshCw,
  TriangleAlert,
} from "lucide-react";
import "../i18n/pagamento";
import { useAuth } from "../hooks/useAuth";
import { useCompany } from "../hooks/useCompany";
import { useConnectivity } from "../hooks/useConnectivity";
import { usePaymentPolling } from "../hooks/usePaymentPolling";
import { usePlan } from "../hooks/usePlan";
import {
  isApiError,
  isBillingProfileRequiredError,
  isPaymentGatewayError,
  PAYMENT_DECLINED,
  toErrorMessage,
} from "../Services/apiClient";
import type { PaymentDetailInfo, PaymentInfo, PaymentMethod } from "../types/payment";
import type { BillingPeriod, DowngradeGap, PlanCatalogItem, PlanChangeResult, PlanCode, PlanOverview } from "../types/plan";
import { formatYmdNumeric, todayInZone } from "../utils/dateTime";
import { notifyError, notifyInfo, notifySuccess } from "../utils/notify";
import { clearPlanIntent, markDeferred, readPlanIntent } from "../utils/planIntent";
import {
  addMonthsYmd,
  classifyChange,
  downgradeGap,
  formatCents,
  isFreePlan,
  isGapBlocking,
  monthlyEquivalentCents,
  periodMonths,
  priceCents,
} from "../utils/plan";
import { BillingProfileForm } from "./BillingProfileForm";
import { Button } from "./Button";
import { LoadingState } from "./LoadingState";
import { Modal, ModalBody, ModalClose, ModalContent, ModalDescription, ModalFooter, ModalHeader, ModalTitle } from "./Modal";
import { Notice } from "./Notice";
import { PaymentInstructions } from "./PaymentInstructions";
import { PaymentMethodPicker } from "./PaymentMethodPicker";
import { PaymentModeNotice } from "./PaymentModeNotice";

/** Plano e periodicidade escolhidos no cartão (`billingPeriod` nulo = Grátis). */
export interface PlanChangeTarget {
  plan: PlanCatalogItem;
  billingPeriod: BillingPeriod | null;
}

export interface PlanChangeModalProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  /** Troca escolhida (nula ao pagar uma cobrança de renovação) */
  target: PlanChangeTarget | null;
  overview: PlanOverview;
  /** Fuso da empresa (hoje para "vigência até") */
  timeZone: string;
  /** Troca feita (aplicada, agendada ou paga); a página move o foco para "Seu plano" */
  onDone: (result: PlanChangeResult["result"]) => void;
  /** "Pagar" uma cobrança pendente: abre direto nas instruções (005) */
  payment?: PaymentInfo | null;
  /**
   * Pagar a renovação de uma assinatura sem cobrança no provedor (R-10, `renewalPaymentRequired`):
   * `target` = plano e periodicidade atuais; começa nos dados de cobrança (se faltarem) ou no meio
   */
  renewal?: boolean;
  /**
   * Empresa bloqueada (US3): o Grátis vale na hora e desbloqueia (components.md §15.9); acima dos
   * limites, "Pagar agora" leva às instruções da cobrança vencida no mesmo modal
   */
  companyBlocked?: boolean;
  /**
   * Modo boas-vindas (feature 006, components.md §16.5 — `origem=cadastro`): fim do cadastro com
   * plano escolhido. Título "Contratar o plano X", "Pagar depois" no lugar de "Cancelar", "Ir para
   * o app" na espera e "Começar a usar" no confirmado; toda saída leva a `/`
   */
  welcome?: boolean;
}

interface BlockedState {
  message: string;
  gap: DowngradeGap;
}

/** Passos do fluxo com pagamento real (components.md §15.5). */
type Step = "summary" | "profile" | "method" | "payment" | "confirmed";

/** Erro da geração da cobrança, em linha acima do rodapé. */
interface ChangeError {
  message: string;
  detail?: string;
  /** O botão principal vira "Tentar de novo" */
  retry: boolean;
}

const STEP_LINK =
  "inline-flex min-h-touch items-center gap-1 self-start text-body-sm font-[650] text-primary underline underline-offset-2";

/** A cobrança não pode mais ser paga (troca vencida/cancelada; qualquer uma recusada/estornada). */
const isInvalidPayment = (payment: PaymentInfo): boolean =>
  payment.status === "canceled" ||
  payment.status === "declined" ||
  payment.status === "refunded" ||
  (payment.status === "overdue" && payment.kind !== "renewal");

/**
 * Troca de plano (components.md §13.9 e §15.5, skill `react-modal`).
 * - Simulado (dev/testes) ou sem cobrança imediata (agendamento, Grátis): um passo só, como na
 *   004 — "Confirmar" (A: cobra e vale na hora no simulado; B: agendado; C: bloqueado).
 * - Asaas (`sandbox`/`production`) com cobrança imediata: resumo → dados de cobrança (só se
 *   faltarem) → forma de pagamento → instruções com espera (consulta a cada 5 s) → confirmado.
 * - `payment`: abre direto nas instruções de uma cobrança pendente ("Pagar").
 * A classificação é feita no cliente; a resposta do servidor é a fonte da verdade.
 */
export const PlanChangeModal = ({
  open,
  onOpenChange,
  target,
  overview,
  timeZone,
  onDone,
  payment = null,
  renewal = false,
  companyBlocked = false,
  welcome = false,
}: PlanChangeModalProps) => {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const { user } = useAuth();
  const { activeCompany } = useCompany();
  const { isOnline } = useConnectivity();
  const { change, loadOverview, refreshAfterPayment } = usePlan();
  const [submitting, setSubmitting] = useState(false);
  const [declined, setDeclined] = useState(false);
  const [formError, setFormError] = useState<string | null>(null);
  const [serverBlocked, setServerBlocked] = useState<BlockedState | null>(null);
  const [step, setStep] = useState<Step>(payment ? "payment" : "summary");
  const [startedAtPayment, setStartedAtPayment] = useState(Boolean(payment));
  const [needsProfile, setNeedsProfile] = useState(!overview.billingProfileComplete);
  const [profileRequired, setProfileRequired] = useState(false);
  const [method, setMethod] = useState<PaymentMethod>(overview.subscription.paymentMethod ?? "pix");
  const [currentPayment, setCurrentPayment] = useState<PaymentInfo | null>(payment);
  const [changeError, setChangeError] = useState<ChangeError | null>(null);
  const [trackedOpen, setTrackedOpen] = useState(open);
  const confirmRef = useRef<HTMLButtonElement>(null);
  const closeRef = useRef<HTMLButtonElement>(null);
  const doneRef = useRef<HTMLButtonElement>(null);
  const titleRef = useRef<HTMLHeadingElement>(null);
  const previousStep = useRef<Step>(step);
  const offline = !isOnline;

  // Cada abertura começa limpa
  if (trackedOpen !== open) {
    setTrackedOpen(open);
    if (open) {
      setDeclined(false);
      setFormError(null);
      setServerBlocked(null);
      setStep(payment ? "payment" : renewal ? (overview.billingProfileComplete ? "method" : "profile") : "summary");
      setStartedAtPayment(Boolean(payment));
      setNeedsProfile(!overview.billingProfileComplete);
      setProfileRequired(false);
      setMethod(overview.subscription.paymentMethod ?? "pix");
      setCurrentPayment(payment);
      setChangeError(null);
    }
  }

  const { subscription, usage, plans } = overview;
  const nameOf = (code: PlanCode): string => plans.find((plan) => plan.code === code)?.name ?? t(`plano:names.${code}`);
  const currentName = nameOf(subscription.plan);
  const scheduledName = subscription.scheduledChange ? nameOf(subscription.scheduledChange.plan) : null;
  const withPeriod = (code: PlanCode, period: BillingPeriod | null): string =>
    period ? t("plano:planWithPeriod", { plan: nameOf(code), period: t(`plano:periodsLower.${period}`) }) : nameOf(code);

  /**
   * Mensagem do bloqueio montada no cliente, igual à do servidor (SubscriptionService): equipes,
   * cargos e colaboradores, nessa ordem — "a e b"; com três partes, "a, b e c".
   */
  const blockedMessage = (gap: DowngradeGap, plan: string): string => {
    const parts: string[] = [];
    if (gap.teamsToRemove > 0) parts.push(t("plano:modal.blocked.teams", { count: gap.teamsToRemove }));
    if (gap.positionsToRemove > 0) parts.push(t("plano:modal.blocked.positions", { count: gap.positionsToRemove }));
    if (gap.membersToDeactivate > 0) {
      const members = t("plano:modal.blocked.members", { count: gap.membersToDeactivate });
      parts.push(gap.seatsInInvitations > 0 ? t("plano:modal.blocked.orInvites", { members }) : members);
    }
    const last = parts[parts.length - 1] ?? "";
    const action =
      parts.length >= 2
        ? t("plano:modal.blocked.join", { first: parts.slice(0, -1).join(", "), second: last })
        : last;
    const capitalized = action.charAt(0).toLocaleUpperCase("pt-BR") + action.slice(1);
    return t("plano:modal.blocked.message", { action: capitalized, plan });
  };

  /** "Até 5 equipes, 30 colaboradores e 10 cargos" (ganho do upgrade e limites do confirmado). */
  const gainTextOf = (plan: PlanCatalogItem): string => {
    const withPositions = typeof plan.maxPositions === "number";
    if (plan.maxTeams === null || plan.maxMembers === null) {
      return plan.maxPositions === undefined ? t("plano:modal.gainUnlimited") : t("plano:modal.gainUnlimitedPositions");
    }
    return withPositions
      ? t("plano:modal.gainLimitedPositions", { teams: plan.maxTeams, members: plan.maxMembers, positions: plan.maxPositions })
      : t("plano:modal.gainLimited", { teams: plan.maxTeams, members: plan.maxMembers });
  };

  const planName = target?.plan.name ?? "";
  const direction = target ? classifyChange(target.plan, target.billingPeriod, subscription, plans) : "same";
  const charge = direction === "upgrade" || direction === "periodUp";
  /** Cobrança real em passos: Asaas (sandbox/produção) com cobrança imediata ou "Pagar" */
  const stepped = startedAtPayment || renewal || (overview.paymentMode !== "simulated" && charge);
  /** Grátis com a empresa bloqueada: vale na hora e desbloqueia (dentro dos limites) */
  const blockedFree = companyBlocked && target !== null && isFreePlan(target.plan);
  const overduePayment =
    overview.pendingPayment && overview.pendingPayment.status === "overdue" ? overview.pendingPayment : null;
  const clientGap = target && direction === "downgrade" ? downgradeGap(usage, target.plan) : null;
  const blocked: BlockedState | null =
    step !== "summary"
      ? null
      : (serverBlocked ??
        (clientGap && isGapBlocking(clientGap) ? { message: blockedMessage(clientGap, planName), gap: clientGap } : null));

  // --- Espera do pagamento ---------------------------------------------------------------------
  const polling = usePaymentPolling(currentPayment?.paymentId ?? null, open && step === "payment");
  const detail = polling.detail;
  const shownPayment: PaymentDetailInfo | null =
    detail ?? (currentPayment && currentPayment.method === "creditCard" ? { ...currentPayment, pix: null, boleto: null } : null);
  const invalid = detail !== null && isInvalidPayment(detail);
  const detailStatus = detail?.status ?? null;

  // Confirmado: recarrega o plano e a empresa **na hora** (limites novos valem já)
  useEffect(() => {
    if (step !== "payment" || detailStatus !== "confirmed") return;
    setStep("confirmed");
    void refreshAfterPayment();
  }, [step, detailStatus, refreshAfterPayment]);

  // Troca de passo: foco no título do passo (ou no "Concluir" do confirmado)
  useEffect(() => {
    if (previousStep.current === step) return;
    previousStep.current = step;
    if (!open) return;
    const frame = requestAnimationFrame(() => (step === "confirmed" ? doneRef : titleRef).current?.focus());
    return () => cancelAnimationFrame(frame);
  }, [step, open]);

  // Bloqueio vindo do servidor: o "Confirmar" some e o foco vai para "Fechar"
  useEffect(() => {
    if (serverBlocked) closeRef.current?.focus();
  }, [serverBlocked]);

  /** Feature 006 (FR-013): contratação concluída ou com cobrança gerada — a escolha de plano sai. */
  const discardIntent = () => {
    if (readPlanIntent()) clearPlanIntent();
  };

  const close = (next: boolean) => {
    if (next) {
      onOpenChange(true);
      return;
    }
    if (submitting) return;
    if (welcome) {
      // Modo boas-vindas (§16.5): toda saída vai para o app, sem toast. Com cobrança gerada ou
      // confirmada a intenção sai (o aviso de pagamento pendente assume); antes disso, fica adiada
      // (o aviso "Continue a contratação" traz a pessoa de volta)
      const settled = step === "confirmed" || (step === "payment" && !invalid);
      if (settled) discardIntent();
      else markDeferred();
      onOpenChange(false);
      navigate("/", { replace: true, state: step === "confirmed" ? undefined : { focusPlanNotice: true } });
      return;
    }
    if (step === "payment" && !invalid) {
      // A cobrança continua pendente e aparece no bloco "Cobrança pendente"
      notifyInfo(t("pagamento:change.stillPending"));
      void loadOverview();
    }
    onOpenChange(false);
    if (step === "confirmed") onDone("applied");
  };

  /** Fluxo de um passo (simulado ou sem cobrança imediata) — 004. */
  const handleConfirm = async () => {
    if (!target || submitting || offline) return;
    setSubmitting(true);
    setDeclined(false);
    setFormError(null);
    try {
      const result = await change({ plan: target.plan.code, billingPeriod: target.billingPeriod });
      if (result.result !== "scheduled") discardIntent();
      if (welcome && result.result === "applied") {
        // Simulado: vale na hora — mostra a conclusão com "Começar a usar" (sem toast)
        setStep("confirmed");
        return;
      }
      if (result.result === "scheduled") {
        const effectiveAt = result.overview.subscription.scheduledChange?.effectiveAt ?? subscription.currentPeriodEnd;
        notifySuccess(t("plano:toasts.scheduled", { date: effectiveAt ? formatYmdNumeric(effectiveAt) : "" }));
      } else {
        notifySuccess(blockedFree ? t("pagamento:blocked.freeDone") : t("plano:toasts.changed", { plan: planName }));
      }
      onOpenChange(false);
      onDone(result.result);
    } catch (err) {
      if (isApiError(err) && err.codigo === PAYMENT_DECLINED) {
        setDeclined(true);
        notifyError(t("plano:toasts.declined"));
      } else if (isApiError(err) && err.codigo === "plan_downgrade_blocked") {
        setServerBlocked({ message: err.mensagem, gap: err.gap ?? clientGap ?? downgradeGap(usage, target.plan) });
      } else {
        const message = toErrorMessage(err);
        setFormError(message);
        notifyError(message);
      }
    } finally {
      setSubmitting(false);
    }
  };

  /** Passo 3 → 4: gera a cobrança no Asaas (`POST plan/change` com `paymentMethod`). */
  const handleStartPayment = async () => {
    if (!target || submitting || offline) return;
    setSubmitting(true);
    setChangeError(null);
    try {
      const result = await change({ plan: target.plan.code, billingPeriod: target.billingPeriod, paymentMethod: method });
      if (result.result === "pending" && result.payment) {
        discardIntent();
        setCurrentPayment(result.payment);
        setStep("payment");
      } else if (result.result === "applied") {
        discardIntent();
        setStep("confirmed");
      } else {
        const effectiveAt = result.overview.subscription.scheduledChange?.effectiveAt ?? subscription.currentPeriodEnd;
        notifySuccess(t("plano:toasts.scheduled", { date: effectiveAt ? formatYmdNumeric(effectiveAt) : "" }));
        onOpenChange(false);
        onDone(result.result);
      }
    } catch (err) {
      if (isBillingProfileRequiredError(err)) {
        setNeedsProfile(true);
        setProfileRequired(true);
        setStep("profile");
      } else if (isApiError(err) && err.codigo === PAYMENT_DECLINED) {
        setChangeError({
          message: t("plano:modal.declined"),
          detail: welcome
            ? t("pagamento:welcome.declinedDetail")
            : t("pagamento:change.declinedDetail", { plan: currentName }),
          retry: true,
        });
      } else if (isPaymentGatewayError(err)) {
        setChangeError({
          message: err.mensagem,
          detail: welcome ? t("pagamento:welcome.gatewayDetail") : t("pagamento:change.gatewayDetail"),
          retry: true,
        });
      } else if (isApiError(err) && err.status === 409) {
        // O plano mudou enquanto a cobrança era criada: tentar de novo resolve
        setChangeError({ message: err.mensagem, retry: true });
      } else {
        setChangeError({ message: toErrorMessage(err), retry: false });
      }
    } finally {
      setSubmitting(false);
    }
  };

  // --- Indicador de passo ------------------------------------------------------------------------
  // Renovação (R-10) não tem o resumo: começa nos dados de cobrança ou no meio
  const offset = renewal ? 1 : 0;
  const totalSteps = (needsProfile ? 4 : 3) - offset;
  const stepNumber: Partial<Record<Step, number>> = needsProfile
    ? { summary: 1, profile: 2 - offset, method: 3 - offset, payment: 4 - offset }
    : { summary: 1, method: 2 - offset, payment: 3 - offset };
  const currentStepNumber = stepNumber[step];
  const showIndicator = stepped && !startedAtPayment && currentStepNumber !== undefined && !blocked;
  const indicator = showIndicator ? t("pagamento:steps.indicator", { current: currentStepNumber, total: totalSteps }) : null;

  // --- Corpo -----------------------------------------------------------------------------------
  const renderBlocked = (state: BlockedState, destination: PlanCatalogItem): ReactNode => {
    const { gap } = state;
    // Ordem dos passos: equipes → cargos → colaboradores (components.md §13.9 C)
    const positionsStep = gap.teamsToRemove > 0 ? 2 : 1;
    const membersStep = positionsStep + (gap.positionsToRemove > 0 ? 1 : 0);
    const onlyPositions = gap.positionsToRemove > 0 && gap.teamsToRemove === 0 && gap.membersToDeactivate === 0;
    return (
      <>
        <Notice variant="danger" role="alert">
          <span className="font-semibold">{state.message}</span>
        </Notice>
        <ol aria-label={t("plano:modal.blocked.stepsLabel")} className="flex flex-col gap-3">
          {gap.teamsToRemove > 0 && (
            <StepItem number={1}>
              <p className="font-bold text-text">{t("plano:modal.blocked.removeTeams", { count: gap.teamsToRemove })}</p>
              <p className="text-caption text-muted">
                {destination.maxTeams === 0
                  ? t("plano:modal.blocked.removeTeamsCaptionNone", { current: usage.teams, plan: destination.name })
                  : t("plano:modal.blocked.removeTeamsCaption", {
                      current: usage.teams,
                      plan: destination.name,
                      limit: destination.maxTeams ?? 0,
                    })}
              </p>
              <Link to="/empresa/equipes" className={STEP_LINK} onClick={() => onOpenChange(false)}>
                <ArrowRight aria-hidden="true" className="size-4" />
                {t("plano:modal.blocked.goTeams")}
              </Link>
            </StepItem>
          )}
          {gap.positionsToRemove > 0 && (
            <StepItem number={positionsStep}>
              <p className="font-bold text-text">{t("plano:modal.blocked.removePositions", { count: gap.positionsToRemove })}</p>
              <p className="text-caption text-muted">
                {t("plano:modal.blocked.removePositionsCaption", {
                  current: usage.positions ?? 0,
                  plan: destination.name,
                  limit: destination.maxPositions ?? 0,
                })}
              </p>
              <Link to="/empresa/cargos" className={STEP_LINK} onClick={() => onOpenChange(false)}>
                <ArrowRight aria-hidden="true" className="size-4" />
                {t("plano:modal.blocked.goPositions")}
              </Link>
            </StepItem>
          )}
          {gap.membersToDeactivate > 0 && (
            <StepItem number={membersStep}>
              <p className="font-bold text-text">{t("plano:modal.blocked.deactivate", { count: gap.membersToDeactivate })}</p>
              <p className="text-caption text-muted">
                {gap.seatsInInvitations > 0
                  ? t("plano:modal.blocked.deactivateCaptionInvites", {
                      current: usage.members,
                      count: gap.seatsInInvitations,
                      limit: destination.maxMembers ?? 0,
                    })
                  : t("plano:modal.blocked.deactivateCaption", {
                      current: usage.members,
                      plan: destination.name,
                      limit: destination.maxMembers ?? 0,
                    })}
              </p>
              <div className="flex flex-wrap gap-x-4">
                <Link to="/empresa/membros" className={STEP_LINK} onClick={() => onOpenChange(false)}>
                  <ArrowRight aria-hidden="true" className="size-4" />
                  {t("plano:modal.blocked.goMembers")}
                </Link>
                {gap.seatsInInvitations > 0 && (
                  <Link to="/empresa/convites" className={STEP_LINK} onClick={() => onOpenChange(false)}>
                    <ArrowRight aria-hidden="true" className="size-4" />
                    {t("plano:modal.blocked.revokeInvites")}
                  </Link>
                )}
              </div>
              {gap.seatsInInvitations > 0 && <p className="text-caption text-muted">{t("plano:modal.blocked.revokeHint")}</p>}
            </StepItem>
          )}
        </ol>
        <p className="text-caption text-muted">
          {onlyPositions ? t("plano:modal.blocked.nothingChangedPositions") : t("plano:modal.blocked.nothingChanged")}
        </p>
        {blockedFree && overduePayment && (
          <p className="flex flex-wrap items-center gap-x-2 text-caption text-muted">
            {t("pagamento:blocked.gapPay")}
            <button
              type="button"
              className={STEP_LINK}
              onClick={() => {
                // Mesmo modal, direto nas instruções da cobrança vencida
                setCurrentPayment(overduePayment);
                setStartedAtPayment(true);
                setServerBlocked(null);
                setStep("payment");
              }}
            >
              {t("pagamento:blocked.payNow")}
            </button>
          </p>
        )}
      </>
    );
  };

  const renderSummary = (destination: PlanChangeTarget): ReactNode => {
    const free = isFreePlan(destination.plan);
    const period = destination.billingPeriod;
    const price = period ? priceCents(destination.plan, period) : 0;
    const today = todayInZone(timeZone);
    const valueText = free || !period
      ? t("plano:modal.valueFree")
      : period === "yearly"
        ? t("plano:modal.valueYearly", { value: formatCents(price) })
        : t("plano:modal.valueMonthly", { value: formatCents(price) });
    const effectiveAt = subscription.currentPeriodEnd ?? today;
    const whenText = blockedFree
      ? t("pagamento:blocked.whenFree")
      : stepped
      ? t("pagamento:change.whenOnConfirm")
      : charge
        ? t("plano:modal.whenNow", { date: formatYmdNumeric(addMonthsYmd(today, periodMonths(period ?? "monthly"))) })
        : t("plano:modal.whenScheduled", { date: formatYmdNumeric(effectiveAt) });
    // Adendo de cargos: o limite de cargos entra no texto quando o catálogo o traz
    const targetPositions = destination.plan.maxPositions;
    const withPositions = typeof targetPositions === "number";
    const limitsText =
      destination.plan.maxTeams === 0
        ? withPositions
          ? t("plano:modal.limitsNoTeamsPositions", { members: destination.plan.maxMembers ?? 0, positions: targetPositions })
          : t("plano:modal.limitsNoTeams", { members: destination.plan.maxMembers ?? 0 })
        : withPositions
          ? t("plano:modal.limitsTeamsPositions", {
              teams: destination.plan.maxTeams ?? 0,
              members: destination.plan.maxMembers ?? 0,
              positions: targetPositions,
            })
          : t("plano:modal.limitsTeams", { teams: destination.plan.maxTeams ?? 0, members: destination.plan.maxMembers ?? 0 });
    const pending = overview.pendingPayment;
    const cancelsPending = stepped && pending !== null && pending.kind !== "renewal" && pending.status === "pending";

    return (
      <>
        <dl
          aria-label={t("plano:modal.summaryLabel")}
          className="grid grid-cols-[auto_1fr] gap-x-4 gap-y-2 rounded-control bg-surface-2 px-3.5 py-3 text-body-sm"
        >
          <dt className="text-muted">{t("plano:modal.plan")}</dt>
          <dd className="font-[650] text-text">{planName}</dd>
          <dt className="text-muted">{t("plano:modal.period")}</dt>
          <dd className="font-[650] text-text">{period ? t(`plano:periods.${period}`) : t("plano:modal.noPeriod")}</dd>
          <dt className="text-muted">{t("plano:modal.value")}</dt>
          <dd className="font-[650] text-text tabular-nums">
            {valueText}
            {period === "yearly" && !free && (
              <span className="block text-caption font-normal text-muted">
                {t("plano:modal.equivalent", { value: formatCents(monthlyEquivalentCents(destination.plan.yearlyCents)) })}
              </span>
            )}
          </dd>
          <dt className="text-muted">{t("plano:modal.when")}</dt>
          <dd className="font-[650] text-text">
            {whenText}
            {stepped && (
              <span className="block text-caption font-normal text-muted">
                {period === "yearly" ? t("pagamento:change.whenOnConfirmYearly") : t("pagamento:change.whenOnConfirmMonthly")}
              </span>
            )}
          </dd>
        </dl>

        {charge && direction === "upgrade" && (
          <p className="flex items-center gap-2 text-body-sm font-semibold text-text">
            <CircleArrowUp aria-hidden="true" className="size-5 shrink-0 text-primary" />
            {gainTextOf(destination.plan)}
          </p>
        )}

        {welcome && charge && <Notice variant="info" role={null}>{t("pagamento:welcome.freeMeanwhile")}</Notice>}

        {cancelsPending && pending && (
          <Notice variant="warning" icon={TriangleAlert} role={null}>
            <strong className="font-bold">
              {t("pagamento:change.cancelsPending", { plan: withPeriod(pending.plan, pending.billingPeriod) })}
            </strong>
          </Notice>
        )}

        {charge && scheduledName && (
          <Notice variant="info">{t("plano:modal.cancelsScheduled", { plan: scheduledName })}</Notice>
        )}

        {blockedFree && (
          <Notice variant="info" role={null}>
            {overduePayment
              ? t("pagamento:blocked.freeNotice", { value: formatCents(overduePayment.amountCents) })
              : t("pagamento:blocked.freeNoticeGeneric")}
          </Notice>
        )}

        {!charge && !blockedFree && (
          <Notice variant="info" icon={CalendarClock}>
            <p>
              {direction === "periodDown"
                ? t("plano:modal.scheduleInfoPeriod", { current: currentName })
                : t("plano:modal.scheduleInfo", { current: currentName, limits: limitsText })}
            </p>
            {scheduledName && <p className="mt-1">{t("plano:modal.replaces", { plan: scheduledName })}</p>}
          </Notice>
        )}

        {overview.paymentMode !== "production" && (
          <div className="flex flex-col gap-1.5">
            <PaymentModeNotice mode={overview.paymentMode} />
            {overview.paymentMode === "simulated" && !charge && !free && (
              <p className="text-caption text-muted">{t("plano:modal.paidOnChange")}</p>
            )}
          </div>
        )}

        {declined && (
          <div role="alert" className="flex items-start gap-2.5 rounded-control bg-danger-soft px-3.5 py-3 text-body-sm">
            <CircleAlert aria-hidden="true" className="mt-0.5 size-5 shrink-0 text-danger" />
            <p className="font-semibold text-text">{t("plano:modal.declined")}</p>
          </div>
        )}
        {formError && (
          <Notice variant="danger" role="alert">
            {formError}
          </Notice>
        )}
      </>
    );
  };

  const changeErrorNotice = changeError && (
    <Notice variant="danger" role="alert">
      <strong className="font-bold">{changeError.message}</strong>
      {changeError.detail && <> {changeError.detail}</>}
    </Notice>
  );

  const renderMethod = (destination: PlanChangeTarget): ReactNode => {
    const period = destination.billingPeriod ?? "monthly";
    return (
      <>
        <p className="text-body-sm text-text">
          <strong className="font-bold">{withPeriod(destination.plan.code, destination.billingPeriod)}</strong>
          {" · "}
          <span className="tabular-nums">{formatCents(priceCents(destination.plan, period))}</span>
        </p>
        <PaymentMethodPicker value={method} onChange={setMethod} disabled={submitting || offline} />
        <PaymentModeNotice mode={overview.paymentMode} />
        {changeErrorNotice}
      </>
    );
  };

  const renderPayment = (): ReactNode => {
    const planLabel = currentPayment ? withPeriod(currentPayment.plan, currentPayment.billingPeriod) : "";
    return (
      <>
        {shownPayment ? (
          <PaymentInstructions payment={shownPayment} planLabel={planLabel} />
        ) : polling.error ? (
          <Notice variant="danger" role="alert">
            <p>{t("pagamento:instructions.loadError")}</p>
            <Button
              variant="secondary"
              size="sm"
              className="mt-2"
              icon={<RefreshCw aria-hidden="true" className="size-4" />}
              onClick={polling.refresh}
            >
              {t("comum:retry")}
            </Button>
          </Notice>
        ) : (
          <div aria-busy="true">
            <LoadingState lines={3} label={t("pagamento:instructions.loading")} />
          </div>
        )}

        {invalid ? (
          <Notice variant="danger" role="alert">
            <p>{t("pagamento:wait.invalid")}</p>
            {target && currentPayment?.kind !== "renewal" && (
              <Button
                variant="secondary"
                size="sm"
                className="mt-2"
                onClick={() => {
                  setCurrentPayment(null);
                  setStartedAtPayment(false);
                  setChangeError(null);
                  setStep("method");
                }}
              >
                {t("pagamento:wait.newCharge")}
              </Button>
            )}
          </Notice>
        ) : (
          // Estado vivo: um texto só; não anuncia a cada consulta (o texto não muda)
          <div
            role="status"
            aria-live="polite"
            className="flex items-start gap-2.5 rounded-md bg-warning-soft px-3.5 py-3 text-body-sm text-text"
          >
            <Hourglass aria-hidden="true" className="mt-0.5 size-5 shrink-0 text-warning" />
            <p>
              <strong className="block font-bold">{t("pagamento:wait.title")}</strong>
              {welcome ? t("pagamento:welcome.waitText") : t("pagamento:wait.text")}
            </p>
          </div>
        )}
        <PaymentModeNotice mode={overview.paymentMode} />
      </>
    );
  };

  const renderConfirmed = (): ReactNode => {
    const code = currentPayment?.plan ?? target?.plan.code ?? subscription.plan;
    const catalogPlan = plans.find((plan) => plan.code === code) ?? null;
    const name = nameOf(code);
    const company = activeCompany?.name ?? "";
    const headline = welcome
      ? t("pagamento:welcome.confirmed", { company, plan: name })
      : currentPayment?.kind === "renewal"
        ? t("pagamento:confirmed.renewalPaid", { plan: name })
        : t("pagamento:confirmed.planChanged", { plan: name });
    const periodEnd = detail?.periodEnd ?? overview.subscription.currentPeriodEnd;
    const gain = catalogPlan ? gainTextOf(catalogPlan) : null;
    return (
      <div role="status" aria-live="polite" className="flex flex-col items-center gap-2 py-2 text-center">
        <span className="grid size-[72px] place-items-center rounded-full bg-success-soft text-success">
          <CircleCheck aria-hidden="true" className="size-10" />
        </span>
        <span className="sr-only">
          {welcome ? t("pagamento:welcome.confirmedAnnounce", { company, plan: name }) : t("pagamento:confirmed.announce")}
        </span>
        <p className="text-[1.0625rem] font-bold text-text">{headline}</p>
        {gain && currentPayment?.kind !== "renewal" && (
          <p className="text-body-sm text-muted">
            {t("pagamento:confirmed.limits", { limits: gain.charAt(0).toLocaleLowerCase("pt-BR") + gain.slice(1) })}
          </p>
        )}
        {periodEnd && (
          <p className="text-caption text-muted tabular-nums">
            {t("pagamento:confirmed.validUntil", { date: formatYmdNumeric(periodEnd) })}
          </p>
        )}
      </div>
    );
  };

  // --- Título ----------------------------------------------------------------------------------
  const paymentMethodShown: PaymentMethod = currentPayment?.method ?? method;
  const title =
    step === "profile"
      ? t("pagamento:steps.profileTitle")
      : step === "method"
        ? t("pagamento:steps.methodTitle")
        : step === "payment"
          ? t(`pagamento:instructions.titles.${paymentMethodShown}`)
          : step === "confirmed"
            ? t("pagamento:confirmed.title")
            : !target
              ? ""
              : blocked
                ? t("plano:modal.blockedTitle", { plan: planName })
                : welcome
                  ? t("pagamento:welcome.title", { plan: planName })
                  : blockedFree
                  ? t("pagamento:blocked.freeTitle")
                  : direction === "upgrade"
                  ? t("plano:modal.upgradeTitle", { plan: planName })
                  : direction === "periodUp"
                    ? t("plano:modal.toYearlyTitle", { plan: planName })
                    : direction === "periodDown"
                      ? t("plano:modal.toMonthlyTitle", { plan: planName })
                      : t("plano:modal.downgradeTitle", { plan: planName });

  const description: string | null =
    indicator ??
    (step === "summary" && !blocked && !stepped
      ? blockedFree
        ? t("pagamento:blocked.whenFree")
        : charge
        ? t("plano:modal.chargeDescription")
        : t("plano:modal.scheduleDescription")
      : null);
  /** Modo boas-vindas: "Conta e empresa criadas" só no passo 1, junto da descrição (§16.5) */
  const welcomeLine = welcome && step === "summary" && !blocked ? t("pagamento:welcome.done") : null;
  const fullDescription = welcomeLine ? [welcomeLine, description].filter(Boolean).join(". ") : description;

  const offlineHint = offline && (
    <p id="plano-modal-offline" className="text-caption text-muted">
      {t("comum:availableOnline")}
    </p>
  );

  const backButton = (onClick: () => void, disabled = false) => (
    <Button
      variant="tertiary"
      // ≥ 1024: "Voltar" na ponta esquerda do rodapé (REVIEW T044, A-4)
      className="lg:mr-auto"
      disabled={disabled}
      icon={<ChevronLeft aria-hidden="true" className="size-5" />}
      onClick={onClick}
    >
      {t("comum:back")}
    </Button>
  );

  /** "Pagar depois" (modo boas-vindas): sai para o app com a contratação adiada (§16.5). */
  const payLaterButton = (
    <ModalClose asChild>
      <Button variant="tertiary" disabled={submitting}>
        {t("pagamento:welcome.payLater")}
      </Button>
    </ModalClose>
  );

  const renderFooter = (): ReactNode => {
    if (step === "confirmed") {
      return (
        <ModalFooter>
          <ModalClose asChild>
            <Button ref={doneRef}>{welcome ? t("pagamento:welcome.start") : t("pagamento:confirmed.done")}</Button>
          </ModalClose>
        </ModalFooter>
      );
    }
    if (step === "payment") {
      return (
        <ModalFooter>
          <ModalClose asChild>
            <Button variant="secondary">{welcome ? t("pagamento:welcome.goToApp") : t("plano:modal.close")}</Button>
          </ModalClose>
        </ModalFooter>
      );
    }
    if (step === "method") {
      return (
        <ModalFooter>
          {welcome && changeError?.retry ? (
            // Recusa ou serviço indisponível: ninguém fica preso no pagamento (US2-4)
            payLaterButton
          ) : !renewal || needsProfile ? (
            backButton(() => setStep(needsProfile ? "profile" : "summary"), submitting)
          ) : (
            <ModalClose asChild>
              <Button variant="tertiary" disabled={submitting}>
                {t("comum:cancel")}
              </Button>
            </ModalClose>
          )}
          <div className="flex flex-col gap-1">
            <Button
              fullWidth
              loading={submitting}
              loadingText={t("pagamento:steps.generating")}
              aria-disabled={offline || undefined}
              aria-describedby={offline ? "plano-modal-offline" : undefined}
              icon={changeError?.retry ? <RefreshCw aria-hidden="true" className="size-5" /> : undefined}
              onClick={() => void handleStartPayment()}
            >
              {changeError?.retry ? t("comum:retry") : t("pagamento:steps.toPayment")}
            </Button>
            {offlineHint}
          </div>
        </ModalFooter>
      );
    }
    if (blocked) {
      return (
        <ModalFooter>
          <ModalClose asChild>
            <Button ref={closeRef} variant="secondary">
              {t("plano:modal.close")}
            </Button>
          </ModalClose>
        </ModalFooter>
      );
    }
    return (
      <ModalFooter>
        {welcome ? (
          payLaterButton
        ) : (
          <ModalClose asChild>
            <Button variant="tertiary" disabled={submitting}>
              {t("comum:cancel")}
            </Button>
          </ModalClose>
        )}
        <div className="flex flex-col gap-1">
          {stepped ? (
            <Button
              ref={confirmRef}
              fullWidth
              aria-disabled={offline || undefined}
              aria-describedby={offline ? "plano-modal-offline" : undefined}
              onClick={() => {
                if (!offline) setStep(needsProfile ? "profile" : "method");
              }}
            >
              {t("pagamento:steps.continue")}
            </Button>
          ) : (
            <Button
              ref={confirmRef}
              fullWidth
              loading={submitting}
              loadingText={blockedFree ? t("pagamento:blocked.freeConfirming") : t("plano:modal.confirming")}
              aria-disabled={offline || undefined}
              aria-describedby={offline ? "plano-modal-offline" : undefined}
              onClick={() => void handleConfirm()}
            >
              {blockedFree ? t("pagamento:blocked.toFree") : t("plano:modal.confirm")}
            </Button>
          )}
          {offlineHint}
        </div>
      </ModalFooter>
    );
  };

  const renderContent = (): ReactNode => {
    if (step === "profile") {
      return (
        <BillingProfileForm
          defaultEmail={user?.email ?? ""}
          onSaved={() => {
            setProfileRequired(false);
            setStep("method");
            void loadOverview();
          }}
          notice={
            <>
              <p className="text-body-sm text-muted">{t("pagamento:steps.profileIntro")}</p>
              {profileRequired && (
                <Notice variant="danger" role="alert">
                  {t("pagamento:change.profileRequired")}
                </Notice>
              )}
            </>
          }
          footer={({ busy, failed, offline: formOffline }) => (
            <ModalFooter className="mt-2">
              {renewal ? (
                <ModalClose asChild>
                  <Button variant="tertiary" disabled={busy}>
                    {t("comum:cancel")}
                  </Button>
                </ModalClose>
              ) : (
                backButton(() => setStep("summary"), busy)
              )}
              <div className="flex flex-col gap-1">
                <Button
                  type="submit"
                  fullWidth
                  loading={busy}
                  loadingText={t("comum:saving")}
                  aria-disabled={formOffline || undefined}
                  aria-describedby={formOffline ? "plano-modal-offline" : undefined}
                  icon={failed ? <RefreshCw aria-hidden="true" className="size-5" /> : undefined}
                >
                  {failed ? t("comum:retry") : t("pagamento:steps.continue")}
                </Button>
                {offlineHint}
              </div>
            </ModalFooter>
          )}
        />
      );
    }
    const body =
      step === "method" && target
        ? renderMethod(target)
        : step === "payment"
          ? renderPayment()
          : step === "confirmed"
            ? renderConfirmed()
            : target
              ? blocked
                ? renderBlocked(blocked, target.plan)
                : renderSummary(target)
              : null;
    return (
      <>
        <ModalBody>{body}</ModalBody>
        {renderFooter()}
      </>
    );
  };

  const wide = step === "payment" && paymentMethodShown === "pix";

  return (
    <Modal open={open} onOpenChange={close}>
      <ModalContent
        size={wide ? "lg" : "md"}
        closeDisabled={submitting}
        {...(fullDescription ? {} : { "aria-describedby": undefined })}
        onOpenAutoFocus={(event) => {
          event.preventDefault();
          (blocked ? closeRef : step === "summary" ? confirmRef : titleRef).current?.focus();
        }}
        onEscapeKeyDown={(event) => {
          if (submitting) event.preventDefault();
        }}
        onPointerDownOutside={(event) => {
          if (submitting) event.preventDefault();
        }}
      >
        <ModalHeader>
          {welcomeLine && (
            // Conclusão do cadastro acima do "Passo 1 de 4"; o leitor de tela ouve pela descrição
            <p aria-hidden="true" className="order-first flex items-center gap-1.5 text-body-sm font-[650] text-success">
              <CircleCheck aria-hidden="true" className="size-4 shrink-0" />
              {welcomeLine}
            </p>
          )}
          {indicator && (
            // "Passo 2 de 4" visível acima do título; o leitor de tela ouve pela descrição
            <p aria-hidden="true" className="order-first text-caption text-muted">
              {indicator}
            </p>
          )}
          <ModalTitle ref={titleRef} tabIndex={-1}>
            {title}
          </ModalTitle>
          {/* Só para leitores de tela (descrição acessível do Radix): o "Quando vale" do resumo já
              mostra a informação (REVIEW T050, A-8) */}
          {fullDescription && <ModalDescription className="sr-only">{fullDescription}</ModalDescription>}
        </ModalHeader>
        {renderContent()}
      </ModalContent>
    </Modal>
  );
};

/** Passo numerado do downgrade bloqueado (número em círculo, item ≥ 56 px). */
const StepItem = ({ number, children }: { number: number; children: ReactNode }) => (
  <li className="flex min-h-14 items-start gap-3">
    <span
      aria-hidden="true"
      className="grid size-6 shrink-0 place-items-center rounded-full bg-surface-2 text-caption font-bold text-text"
    >
      {number}
    </span>
    <div className="flex min-w-0 flex-1 flex-col gap-0.5 text-body-sm">{children}</div>
  </li>
);

export default PlanChangeModal;
