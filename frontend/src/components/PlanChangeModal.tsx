import { useEffect, useRef, useState } from "react";
import type { ReactNode } from "react";
import { Link } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { ArrowRight, CalendarClock, CircleAlert, CircleArrowUp } from "lucide-react";
import { useConnectivity } from "../hooks/useConnectivity";
import { usePlan } from "../hooks/usePlan";
import { isApiError, toErrorMessage } from "../Services/apiClient";
import type { BillingPeriod, DowngradeGap, PlanCatalogItem, PlanChangeResult, PlanOverview } from "../types/plan";
import { formatYmdNumeric, todayInZone } from "../utils/dateTime";
import { notifyError, notifySuccess } from "../utils/notify";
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
import { Button } from "./Button";
import { Modal, ModalBody, ModalClose, ModalContent, ModalDescription, ModalFooter, ModalHeader, ModalTitle } from "./Modal";
import { Notice } from "./Notice";
import { SimulatedPaymentNotice } from "./SimulatedPaymentNotice";

/** Plano e periodicidade escolhidos no cartão (`billingPeriod` nulo = Grátis). */
export interface PlanChangeTarget {
  plan: PlanCatalogItem;
  billingPeriod: BillingPeriod | null;
}

export interface PlanChangeModalProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  target: PlanChangeTarget | null;
  overview: PlanOverview;
  /** Fuso da empresa (hoje para "vigência até") */
  timeZone: string;
  /** Troca feita (aplicada ou agendada); a página move o foco para "Seu plano" */
  onDone: (result: PlanChangeResult["result"]) => void;
}

interface BlockedState {
  message: string;
  gap: DowngradeGap;
}

const STEP_LINK =
  "inline-flex min-h-touch items-center gap-1 self-start text-body-sm font-[650] text-primary underline underline-offset-2";

/**
 * Confirmação de troca de plano (components.md §13.9, skill `react-modal`): A) upgrade ou
 * mensal → anual, cobrado agora; B) downgrade ou anual → mensal, agendado; C) downgrade
 * bloqueado com os passos para caber no destino. A classificação é feita no cliente (abre
 * direto em C quando o uso não cabe), mas a resposta do servidor é a fonte da verdade.
 */
export const PlanChangeModal = ({ open, onOpenChange, target, overview, timeZone, onDone }: PlanChangeModalProps) => {
  const { t } = useTranslation();
  const { isOnline } = useConnectivity();
  const { change } = usePlan();
  const [submitting, setSubmitting] = useState(false);
  const [declined, setDeclined] = useState(false);
  const [formError, setFormError] = useState<string | null>(null);
  const [serverBlocked, setServerBlocked] = useState<BlockedState | null>(null);
  const [trackedOpen, setTrackedOpen] = useState(open);
  const confirmRef = useRef<HTMLButtonElement>(null);
  const closeRef = useRef<HTMLButtonElement>(null);
  const offline = !isOnline;

  // Cada abertura começa limpa
  if (trackedOpen !== open) {
    setTrackedOpen(open);
    if (open) {
      setDeclined(false);
      setFormError(null);
      setServerBlocked(null);
    }
  }

  const { subscription, usage, plans } = overview;
  const current = plans.find((plan) => plan.code === subscription.plan) ?? null;
  const currentName = current?.name ?? t(`plano:names.${subscription.plan}`);
  const scheduledName = subscription.scheduledChange
    ? (plans.find((plan) => plan.code === subscription.scheduledChange?.plan)?.name ??
      t(`plano:names.${subscription.scheduledChange.plan}`))
    : null;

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

  const planName = target?.plan.name ?? "";
  const direction = target ? classifyChange(target.plan, target.billingPeriod, subscription, plans) : "same";
  const charge = direction === "upgrade" || direction === "periodUp";
  const clientGap = target && direction === "downgrade" ? downgradeGap(usage, target.plan) : null;
  const blocked: BlockedState | null =
    serverBlocked ??
    (clientGap && isGapBlocking(clientGap) ? { message: blockedMessage(clientGap, planName), gap: clientGap } : null);

  // Bloqueio vindo do servidor: o "Confirmar" some e o foco vai para "Fechar"
  useEffect(() => {
    if (serverBlocked) closeRef.current?.focus();
  }, [serverBlocked]);

  const handleConfirm = async () => {
    if (!target || submitting || offline) return;
    setSubmitting(true);
    setDeclined(false);
    setFormError(null);
    try {
      const result = await change({ plan: target.plan.code, billingPeriod: target.billingPeriod });
      if (result.result === "applied") {
        notifySuccess(t("plano:toasts.changed", { plan: planName }));
      } else {
        const effectiveAt = result.overview.subscription.scheduledChange?.effectiveAt ?? subscription.currentPeriodEnd;
        notifySuccess(t("plano:toasts.scheduled", { date: effectiveAt ? formatYmdNumeric(effectiveAt) : "" }));
      }
      onOpenChange(false);
      onDone(result.result);
    } catch (err) {
      if (isApiError(err) && err.codigo === "payment_declined") {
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

  const renderBody = (): ReactNode => {
    if (!target) return null;

    // --- C. Bloqueado ---------------------------------------------------------------------
    if (blocked) {
      const { gap } = blocked;
      const destination = target.plan;
      // Ordem dos passos: equipes → cargos → colaboradores (components.md §13.9 C)
      const positionsStep = gap.teamsToRemove > 0 ? 2 : 1;
      const membersStep = positionsStep + (gap.positionsToRemove > 0 ? 1 : 0);
      const onlyPositions = gap.positionsToRemove > 0 && gap.teamsToRemove === 0 && gap.membersToDeactivate === 0;
      return (
        <>
          <Notice variant="danger" role="alert">
            <span className="font-semibold">{blocked.message}</span>
          </Notice>
          <ol aria-label={t("plano:modal.blocked.stepsLabel")} className="flex flex-col gap-3">
            {gap.teamsToRemove > 0 && (
              <Step number={1}>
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
              </Step>
            )}
            {gap.positionsToRemove > 0 && (
              <Step number={positionsStep}>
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
              </Step>
            )}
            {gap.membersToDeactivate > 0 && (
              <Step number={membersStep}>
                <p className="font-bold text-text">
                  {t("plano:modal.blocked.deactivate", { count: gap.membersToDeactivate })}
                </p>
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
                {gap.seatsInInvitations > 0 && (
                  <p className="text-caption text-muted">{t("plano:modal.blocked.revokeHint")}</p>
                )}
              </Step>
            )}
          </ol>
          <p className="text-caption text-muted">
            {onlyPositions ? t("plano:modal.blocked.nothingChangedPositions") : t("plano:modal.blocked.nothingChanged")}
          </p>
        </>
      );
    }

    // --- A/B. Resumo --------------------------------------------------------------------------
    const free = isFreePlan(target.plan);
    const period = target.billingPeriod;
    const price = period ? priceCents(target.plan, period) : 0;
    const today = todayInZone(timeZone);
    const valueText = free || !period
      ? t("plano:modal.valueFree")
      : period === "yearly"
        ? t("plano:modal.valueYearly", { value: formatCents(price) })
        : t("plano:modal.valueMonthly", { value: formatCents(price) });
    const effectiveAt = subscription.currentPeriodEnd ?? today;
    const whenText = charge
      ? t("plano:modal.whenNow", { date: formatYmdNumeric(addMonthsYmd(today, periodMonths(period ?? "monthly"))) })
      : t("plano:modal.whenScheduled", { date: formatYmdNumeric(effectiveAt) });
    // Adendo de cargos: o limite de cargos entra no texto quando o catálogo o traz
    const targetPositions = target.plan.maxPositions;
    const withPositions = typeof targetPositions === "number";
    const limitsText =
      target.plan.maxTeams === 0
        ? withPositions
          ? t("plano:modal.limitsNoTeamsPositions", { members: target.plan.maxMembers ?? 0, positions: targetPositions })
          : t("plano:modal.limitsNoTeams", { members: target.plan.maxMembers ?? 0 })
        : withPositions
          ? t("plano:modal.limitsTeamsPositions", {
              teams: target.plan.maxTeams ?? 0,
              members: target.plan.maxMembers ?? 0,
              positions: targetPositions,
            })
          : t("plano:modal.limitsTeams", { teams: target.plan.maxTeams ?? 0, members: target.plan.maxMembers ?? 0 });
    const gainText =
      target.plan.maxTeams === null || target.plan.maxMembers === null
        ? target.plan.maxPositions === undefined
          ? t("plano:modal.gainUnlimited")
          : t("plano:modal.gainUnlimitedPositions")
        : withPositions
          ? t("plano:modal.gainLimitedPositions", {
              teams: target.plan.maxTeams,
              members: target.plan.maxMembers,
              positions: targetPositions,
            })
          : t("plano:modal.gainLimited", { teams: target.plan.maxTeams, members: target.plan.maxMembers });

    return (
      <>
        <dl aria-label={t("plano:modal.summaryLabel")} className="grid grid-cols-[auto_1fr] gap-x-4 gap-y-2 rounded-control bg-surface-2 px-3.5 py-3 text-body-sm"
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
                {t("plano:modal.equivalent", { value: formatCents(monthlyEquivalentCents(target.plan.yearlyCents)) })}
              </span>
            )}
          </dd>
          <dt className="text-muted">{t("plano:modal.when")}</dt>
          <dd className="font-[650] text-text">{whenText}</dd>
        </dl>

        {charge && direction === "upgrade" && (
          <p className="flex items-center gap-2 text-body-sm font-semibold text-text">
            <CircleArrowUp aria-hidden="true" className="size-5 shrink-0 text-primary" />
            {gainText}
          </p>
        )}

        {charge && scheduledName && (
          <Notice variant="info">{t("plano:modal.cancelsScheduled", { plan: scheduledName })}</Notice>
        )}

        {!charge && (
          <Notice variant="info" icon={CalendarClock}>
            <p>
              {direction === "periodDown"
                ? t("plano:modal.scheduleInfoPeriod", { current: currentName })
                : t("plano:modal.scheduleInfo", { current: currentName, limits: limitsText })}
            </p>
            {scheduledName && <p className="mt-1">{t("plano:modal.replaces", { plan: scheduledName })}</p>}
          </Notice>
        )}

        {overview.paymentMode === "simulated" && (
          <div className="flex flex-col gap-1.5">
            <SimulatedPaymentNotice />
            {!charge && !free && <p className="text-caption text-muted">{t("plano:modal.paidOnChange")}</p>}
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

  const title = !target
    ? ""
    : blocked
      ? t("plano:modal.blockedTitle", { plan: planName })
      : direction === "upgrade"
        ? t("plano:modal.upgradeTitle", { plan: planName })
        : direction === "periodUp"
          ? t("plano:modal.toYearlyTitle", { plan: planName })
          : direction === "periodDown"
            ? t("plano:modal.toMonthlyTitle", { plan: planName })
            : t("plano:modal.downgradeTitle", { plan: planName });

  return (
    <Modal open={open} onOpenChange={(next) => (!submitting || next ? onOpenChange(next) : undefined)}>
      <ModalContent
        {...(blocked ? { "aria-describedby": undefined } : {})}
        onOpenAutoFocus={(event) => {
          event.preventDefault();
          (blocked ? closeRef : confirmRef).current?.focus();
        }}
        onEscapeKeyDown={(event) => {
          if (submitting) event.preventDefault();
        }}
        onPointerDownOutside={(event) => {
          if (submitting) event.preventDefault();
        }}
      >
        <ModalHeader>
          <ModalTitle>{title}</ModalTitle>
          {/* Só para leitores de tela (descrição acessível do Radix): o "Quando vale" do resumo já
              mostra a informação (REVIEW T050, A-8) */}
          {!blocked && (
            <ModalDescription className="sr-only">
              {charge ? t("plano:modal.chargeDescription") : t("plano:modal.scheduleDescription")}
            </ModalDescription>
          )}
        </ModalHeader>
        <ModalBody>{renderBody()}</ModalBody>
        <ModalFooter>
          {blocked ? (
            <ModalClose asChild>
              <Button ref={closeRef} variant="secondary">
                {t("plano:modal.close")}
              </Button>
            </ModalClose>
          ) : (
            <>
              <ModalClose asChild>
                <Button variant="tertiary" disabled={submitting}>
                  {t("comum:cancel")}
                </Button>
              </ModalClose>
              <div className="flex flex-col gap-1">
                <Button
                  ref={confirmRef}
                  fullWidth
                  loading={submitting}
                  loadingText={t("plano:modal.confirming")}
                  aria-disabled={offline || undefined}
                  aria-describedby={offline ? "plano-modal-offline" : undefined}
                  onClick={() => void handleConfirm()}
                >
                  {t("plano:modal.confirm")}
                </Button>
                {offline && (
                  <p id="plano-modal-offline" className="text-caption text-muted">
                    {t("comum:availableOnline")}
                  </p>
                )}
              </div>
            </>
          )}
        </ModalFooter>
      </ModalContent>
    </Modal>
  );
};

/** Passo numerado do downgrade bloqueado (número em círculo, item ≥ 56 px). */
const Step = ({ number, children }: { number: number; children: ReactNode }) => (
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
