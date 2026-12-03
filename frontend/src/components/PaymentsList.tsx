import { useEffect, useId, useState } from "react";
import { useTranslation } from "react-i18next";
import { ChevronDown, ExternalLink, Receipt } from "lucide-react";
import "../i18n/pagamento";
import { useBilling } from "../hooks/useBilling";
import type { PaymentInfo } from "../types/payment";
import { isPayableStatus } from "../types/payment";
import type { PlanCatalogItem } from "../types/plan";
import { cn } from "../utils/cn";
import { formatYmdNumeric, toYmdInZone } from "../utils/dateTime";
import { formatCents } from "../utils/plan";
import { Button } from "./Button";
import { buttonClasses } from "./buttonStyles";
import { ErrorState } from "./ErrorState";
import { LoadingState } from "./LoadingState";
import { PaymentStatusBadge } from "./PaymentStatusBadge";

export interface PaymentsListProps {
  payments: PaymentInfo[];
  plans: PlanCatalogItem[];
  /** Fuso da empresa (data da confirmação, que vem em UTC) */
  timeZone: string;
  /** "Pagar" numa cobrança pendente/vencida (abre as instruções) */
  onPay: (payment: PaymentInfo) => void;
}

/**
 * Lista de cobranças (components.md §15.7, FR-017): origem, plano, valor, meio, situação em texto
 * (selo com ícone — nunca só cor), "Pagar" nas abertas e "Ver fatura" nas demais.
 */
export const PaymentsList = ({ payments, plans, timeZone, onPay }: PaymentsListProps) => {
  const { t } = useTranslation();
  if (payments.length === 0) return <p className="py-4 text-body-sm text-muted">{t("pagamento:list.empty")}</p>;

  const nameOf = (payment: PaymentInfo): string =>
    t("plano:planWithPeriod", {
      plan: plans.find((plan) => plan.code === payment.plan)?.name ?? t(`plano:names.${payment.plan}`),
      period: t(`plano:periodsLower.${payment.billingPeriod}`),
    });

  const metaOf = (payment: PaymentInfo): string => {
    const method = t(`pagamento:methods.${payment.method}`);
    switch (payment.status) {
      case "confirmed":
        return t("pagamento:list.metaPaid", {
          date: formatYmdNumeric(payment.confirmedAt ? toYmdInZone(payment.confirmedAt, timeZone) : payment.dueDate),
          method,
        });
      case "canceled":
        return t("pagamento:list.metaCanceled", { method });
      case "refunded":
        return t("pagamento:list.metaRefunded", { method });
      case "declined":
        return t("pagamento:list.metaDeclined", { date: formatYmdNumeric(payment.dueDate), method });
      default:
        return t("pagamento:list.metaDue", { date: formatYmdNumeric(payment.dueDate), method });
    }
  };

  /** "Pagar" nas abertas; "Ver fatura" nas demais (com fatura). */
  const action = (payment: PaymentInfo, date: string) =>
    isPayableStatus(payment.status) ? (
      <Button
        variant="secondary"
        size="sm"
        aria-label={t("pagamento:list.payLabel", { date })}
        onClick={() => onPay(payment)}
      >
        {t("pagamento:list.pay")}
      </Button>
    ) : payment.invoiceUrl ? (
      <a
        href={payment.invoiceUrl}
        target="_blank"
        rel="noopener noreferrer"
        aria-label={t("pagamento:list.invoiceLabel", { date })}
        className={buttonClasses({ variant: "tertiary", size: "sm", className: "-ml-3 lg:ml-0" })}
      >
        {t("pagamento:list.invoice")}
        <ExternalLink aria-hidden="true" className="size-4" />
      </a>
    ) : null;

  return (
    <ul aria-label={t("pagamento:list.listLabel")} className="divide-y divide-separator">
      {payments.map((payment) => {
        const date = formatYmdNumeric(payment.dueDate);
        return (
          // < 1024: texto e, abaixo, a ação à esquerda; valor e selo empilhados à direita (nada
          // transborda a 360 px). ≥ 1024: a ação vai para a direita, depois do selo (§15.7)
          <li
            key={payment.paymentId}
            className="grid min-h-16 grid-cols-[minmax(0,1fr)_auto] items-start gap-x-3 gap-y-1.5 py-3 lg:grid-cols-[minmax(0,1fr)_auto_auto] lg:items-center"
          >
            <span className="col-start-1 row-start-1 flex min-w-0 flex-col gap-0.5">
              <span className="text-body font-[650] break-words text-text">
                {t("pagamento:list.rowTitle", { kind: t(`pagamento:kinds.${payment.kind}`), plan: nameOf(payment) })}
              </span>
              <span className="text-caption text-muted tabular-nums">
                {metaOf(payment)}
                {payment.status === "declined" && payment.failureReason ? ` · ${payment.failureReason}` : ""}
              </span>
            </span>
            <span className="col-start-2 row-span-2 row-start-1 flex flex-col items-end gap-1 text-body-sm font-[650] text-text tabular-nums lg:row-span-1">
              {formatCents(payment.amountCents)}
              <PaymentStatusBadge status={payment.status} />
            </span>
            {action(payment, date) && (
              <span className="col-start-1 row-start-2 flex justify-self-start lg:col-start-3 lg:row-start-1">
                {action(payment, date)}
              </span>
            )}
          </li>
        );
      })}
    </ul>
  );
};

/** Seção recolhível "Cobranças" de `/empresa/plano` (👑): carrega a lista ao abrir. */
export const PaymentsSection = ({
  plans,
  timeZone,
  onPay,
}: Omit<PaymentsListProps, "payments">) => {
  const { t } = useTranslation();
  const { payments, paymentsLoading, paymentsError, loadPayments } = useBilling();
  const [open, setOpen] = useState(false);
  const listId = useId();

  // Aberta sem dados (primeira abertura ou depois de cancelar uma cobrança): carrega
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
          className="flex min-h-14 w-full items-center gap-3 rounded-card px-4 text-left text-title-sm text-text hover:bg-surface-2"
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
            <PaymentsList payments={payments ?? []} plans={plans} timeZone={timeZone} onPay={onPay} />
          ))}
      </div>
    </section>
  );
};
