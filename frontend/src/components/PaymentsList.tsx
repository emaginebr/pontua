import { useEffect, useId, useState } from "react";
import type { ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { ChevronDown, Receipt } from "lucide-react";
import "../i18n/pagamento";
import { useBilling } from "../hooks/useBilling";
import { usePlan } from "../hooks/usePlan";
import { toErrorMessage } from "../Services/apiClient";
import type { PaymentInfo } from "../types/payment";
import { isPayableStatus } from "../types/payment";
import type { PlanCatalogItem } from "../types/plan";
import { CARD_DOTS } from "../utils/cardDisplay";
import { cn } from "../utils/cn";
import { formatYmdNumeric, toYmdInZone } from "../utils/dateTime";
import { notifyError, notifySuccess } from "../utils/notify";
import { isExpiredAttempt } from "../utils/payment";
import { formatCents } from "../utils/plan";
import { Button } from "./Button";
import { ConfirmModal } from "./ConfirmModal";
import { ErrorState } from "./ErrorState";
import { LoadingState } from "./LoadingState";
import { PaymentStatusBadge } from "./PaymentStatusBadge";

export interface PaymentsListProps {
  payments: PaymentInfo[];
  plans: PlanCatalogItem[];
  /** Fuso da empresa (data da confirmação, que vem em UTC) */
  timeZone: string;
  /**
   * "Ver PIX"/"Ver boleto" (instruções da própria cobrança) ou "Pagar" (renovação, `canPay`):
   * abre o passo de pagamento da cobrança
   */
  onPay: (payment: PaymentInfo) => void;
  /** Sem conexão: ações `aria-disabled` com "Disponível com conexão" */
  offline?: boolean;
  /**
   * Pagamento desligado (§19.10): "Pagar" fica `aria-disabled` apontando para o aviso da página
   * por este id; "Ver PIX/boleto" e "Cancelar" continuam (não cobram)
   */
  payDisabledReasonId?: string | null;
}

/** "−" (U+2212) com "menos" para o leitor de tela (§19.1). */
const MinusSign = () => {
  const { t } = useTranslation();
  return (
    <>
      <span aria-hidden="true">{"− "}</span>
      <span className="sr-only">{t("pagamento:proration.minus")} </span>
    </>
  );
};

/**
 * Lista de cobranças (components.md §15.7 e §19.11.1, FR-017): origem, plano, data por situação,
 * forma ("PIX", "Boleto", "Cartão •••• 4242"), valor (com o crédito proporcional quando houver),
 * situação em texto (selo com ícone — nunca só cor) e, nas pendentes, "Ver PIX"/"Ver boleto" ou
 * "Pagar" (`canPay`) e "Cancelar" (`canCancel`). Nenhum link externo.
 */
export const PaymentsList = ({ payments, plans, timeZone, onPay, offline = false, payDisabledReasonId = null }: PaymentsListProps) => {
  const { t } = useTranslation();
  const { cancelPayment } = useBilling();
  const { refreshAfterPayment } = usePlan();
  const offlineId = useId();
  const [toCancel, setToCancel] = useState<PaymentInfo | null>(null);
  if (payments.length === 0) return <p className="py-4 text-body-sm text-muted">{t("pagamento:list.empty")}</p>;

  const nameOf = (payment: PaymentInfo): string =>
    t("plano:planWithPeriod", {
      plan: plans.find((plan) => plan.code === payment.plan)?.name ?? t(`plano:names.${payment.plan}`),
      period: t(`plano:periodsLower.${payment.billingPeriod}`),
    });

  const dateOf = (payment: PaymentInfo): string => {
    const due = formatYmdNumeric(payment.dueDate);
    switch (payment.status) {
      case "confirmed":
        return t("pagamento:list.paidOn", {
          date: formatYmdNumeric(payment.confirmedAt ? toYmdInZone(payment.confirmedAt, timeZone) : payment.dueDate),
        });
      case "canceled":
        return t("pagamento:list.canceled");
      case "refunded":
        return t("pagamento:list.refunded");
      case "declined":
        return t("pagamento:list.declinedOn", { date: due });
      case "review":
        return due;
      case "overdue":
        return isExpiredAttempt(payment) ? t("pagamento:list.expiredOn", { date: due }) : t("pagamento:list.overdueOn", { date: due });
      default:
        return t("pagamento:list.dueOn", { date: due });
    }
  };

  /** "PIX", "Boleto", "Cartão •••• 4242" (lido "Cartão final 4242") ou "Cartão de crédito". */
  const methodOf = (payment: PaymentInfo): ReactNode =>
    payment.method === "creditCard" && payment.card ? (
      <>
        {t("pagamento:method.cardWord")} <span aria-hidden="true">{CARD_DOTS}</span>
        <span className="sr-only">{t("pagamento:card.lastDigits")}</span> {payment.card.last4}
      </>
    ) : (
      t(`pagamento:methods.${payment.method}`)
    );

  const actionsOf = (payment: PaymentInfo): ReactNode => {
    if (!isPayableStatus(payment.status)) return null;
    const value = formatCents(payment.amountCents);
    const date = formatYmdNumeric(payment.dueDate);
    const overdue = payment.status === "overdue";
    // PIX/boleto em aberto: as instruções já existem (ver não cobra nada); senão "Pagar" (`canPay`)
    const viewable = payment.status === "pending" && payment.method !== "creditCard";
    const payBlocked = payDisabledReasonId !== null;
    const describedBy = (blocked: boolean) =>
      [offline ? offlineId : null, blocked ? payDisabledReasonId : null].filter(Boolean).join(" ") || undefined;
    const buttons: ReactNode[] = [];
    if (!viewable && payment.canPay) {
      buttons.push(
        <Button
          key="pay"
          variant="secondary"
          size="sm"
          className="whitespace-nowrap"
          aria-label={t(overdue ? "pagamento:list.payOverdueLabel" : "pagamento:list.payLabel", { value, date })}
          aria-disabled={offline || payBlocked || undefined}
          aria-describedby={describedBy(payBlocked)}
          onClick={() => {
            if (!offline && !payBlocked) onPay(payment);
          }}
        >
          {t("pagamento:list.pay")}
        </Button>,
      );
    } else if (viewable) {
      const key = payment.method === "pix" ? "viewPix" : "viewBoleto";
      buttons.push(
        <Button
          key="view"
          variant="secondary"
          size="sm"
          className="whitespace-nowrap"
          aria-label={t(`pagamento:list.${key}Label`, { value, date })}
          aria-disabled={offline || undefined}
          aria-describedby={describedBy(false)}
          onClick={() => {
            if (!offline) onPay(payment);
          }}
        >
          {t(`pagamento:list.${key}`)}
        </Button>,
      );
    }
    if (payment.canCancel) {
      buttons.push(
        <Button
          key="cancel"
          variant="tertiary"
          size="sm"
          className="whitespace-nowrap"
          aria-haspopup="dialog"
          aria-label={t("pagamento:list.cancelLabel", { value })}
          aria-disabled={offline || undefined}
          aria-describedby={describedBy(false)}
          onClick={() => {
            if (!offline) setToCancel(payment);
          }}
        >
          {t("pagamento:list.cancel")}
        </Button>,
      );
    }
    return buttons.length > 0 ? buttons : null;
  };

  const handleCancel = async () => {
    if (!toCancel) return;
    try {
      await cancelPayment(toCancel.paymentId);
    } catch (err) {
      notifyError(toErrorMessage(err));
      throw err;
    }
    notifySuccess(t("pagamento:page.canceled"));
    void refreshAfterPayment();
  };

  return (
    <>
      <ul aria-label={t("pagamento:list.listLabel")} className="divide-y divide-separator">
        {payments.map((payment) => {
          const actions = actionsOf(payment);
          const credit = payment.prorationCreditCents > 0;
          return (
            // < 1024: texto e, abaixo, as ações à esquerda; valor e selo empilhados à direita (nada
            // transborda a 360 px). ≥ 1024: as ações vão para a direita, depois do selo (§15.7)
            <li
              key={payment.paymentId}
              className="grid min-h-16 grid-cols-[minmax(0,1fr)_auto] items-start gap-x-3 gap-y-1.5 py-3 lg:grid-cols-[minmax(0,1fr)_auto_auto] lg:items-center"
            >
              <span className="col-start-1 row-start-1 flex min-w-0 flex-col gap-0.5">
                <span className="text-body font-[650] break-words text-text">
                  {t("pagamento:list.rowTitle", { kind: t(`pagamento:kinds.${payment.kind}`), plan: nameOf(payment) })}
                </span>
                <span className="text-caption text-muted tabular-nums">
                  {dateOf(payment)} · {methodOf(payment)}
                </span>
                {credit && (
                  <span className="text-caption text-muted tabular-nums">
                    {formatCents(payment.listAmountCents)} <MinusSign />
                    {formatCents(payment.prorationCreditCents)} {t("pagamento:list.creditSuffix")}
                  </span>
                )}
                {payment.failureReason && <span className="text-caption text-muted">{payment.failureReason}</span>}
              </span>
              <span className="col-start-2 row-span-2 row-start-1 flex flex-col items-end gap-1 text-body-sm font-[650] text-text tabular-nums lg:row-span-1">
                {formatCents(payment.amountCents)}
                <PaymentStatusBadge status={payment.status} kind={payment.kind} />
              </span>
              {actions && (
                <span className="col-start-1 row-start-2 flex flex-wrap gap-2 justify-self-start lg:col-start-3 lg:row-start-1">
                  {actions}
                </span>
              )}
            </li>
          );
        })}
      </ul>
      {offline && (
        <p id={offlineId} className="pb-2 text-caption text-muted">
          {t("comum:availableOnline")}
        </p>
      )}
      <ConfirmModal
        open={toCancel !== null}
        onOpenChange={(open) => {
          if (!open) setToCancel(null);
        }}
        onConfirm={handleCancel}
        title={t("pagamento:page.cancelConfirmTitle", { plan: toCancel ? nameOf(toCancel) : "" })}
        description={t("pagamento:page.cancelConfirmText")}
        confirmLabel={t("pagamento:page.cancelCharge")}
        confirmLoadingLabel={t("pagamento:page.canceling")}
        cancelLabel={t("pagamento:page.keep")}
        variant="danger"
      />
    </>
  );
};

/** Seção recolhível "Cobranças" de `/company/plan` (👑): carrega a lista ao abrir. */
export const PaymentsSection = ({ plans, timeZone, onPay, offline, payDisabledReasonId }: Omit<PaymentsListProps, "payments">) => {
  const { t } = useTranslation();
  const { payments, paymentsLoading, paymentsError, loadPayments } = useBilling();
  const [open, setOpen] = useState(false);
  const listId = useId();

  // Aberta sem dados (primeira abertura ou depois de pagar/cancelar uma cobrança): carrega
  useEffect(() => {
    if (open && payments === null && !paymentsLoading && !paymentsError) void loadPayments();
  }, [open, payments, paymentsLoading, paymentsError, loadPayments]);

  return (
    <section className="rounded-card border border-separator bg-surface shadow-sm">
      <h2 className="m-0">
        <button
          type="button"
          aria-expanded={open}
          aria-controls={listId}
          onClick={() => setOpen((value) => !value)}
          className="flex min-h-14 w-full items-center gap-3 rounded-card px-4 text-left text-title-sm text-text hover:bg-surface-2 active:bg-pressed"
        >
          <Receipt aria-hidden="true" className="size-5 shrink-0 text-muted" />
          <span className="flex-1">{t("pagamento:list.title")}</span>
          <ChevronDown
            aria-hidden="true"
            className={cn("size-5 shrink-0 text-muted transition-transform motion-reduce:transition-none", open && "rotate-180")}
          />
        </button>
      </h2>
      <div id={listId} hidden={!open} className="border-t border-separator px-4 pb-2">
        {open &&
          (paymentsLoading && payments === null ? (
            <LoadingState lines={3} label={t("pagamento:list.loading")} />
          ) : paymentsError && payments === null ? (
            <ErrorState message={paymentsError} onRetry={() => void loadPayments()} retrying={paymentsLoading} className="py-4" />
          ) : (
            <PaymentsList
              payments={payments ?? []}
              plans={plans}
              timeZone={timeZone}
              onPay={onPay}
              offline={offline}
              payDisabledReasonId={payDisabledReasonId}
            />
          ))}
      </div>
    </section>
  );
};
