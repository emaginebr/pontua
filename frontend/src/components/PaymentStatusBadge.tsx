import { useTranslation } from "react-i18next";
import { Ban, CalendarX, CircleAlert, CircleCheck, CircleX, Hourglass, ScanSearch, Undo2 } from "lucide-react";
import type { LucideIcon } from "lucide-react";
import "../i18n/pagamento";
import type { PaymentKind, PaymentStatus } from "../types/payment";
import { cn } from "../utils/cn";
import { isExpiredAttempt } from "../utils/payment";

/** Situação exibida: `overdue` vira "Vencida" (renovação) ou "Expirada" (tentativa de troca). */
type ShownStatus = PaymentStatus | "expired";

const STYLES: Record<ShownStatus, { icon: LucideIcon; className: string }> = {
  pending: { icon: Hourglass, className: "bg-warning-soft text-warning" },
  // "Em revisão" ainda pode virar paga: mesma família de "Aguardando" (§19.1)
  review: { icon: ScanSearch, className: "bg-warning-soft text-warning" },
  confirmed: { icon: CircleCheck, className: "bg-success-soft text-success" },
  overdue: { icon: CircleAlert, className: "bg-danger-soft text-danger" },
  // Tentativa expirada não pede ação (gera-se outra): neutra, não vermelha (§19.1)
  expired: { icon: CalendarX, className: "bg-neutral-soft text-neutral" },
  canceled: { icon: Ban, className: "bg-neutral-soft text-neutral" },
  refunded: { icon: Undo2, className: "bg-neutral-soft text-neutral" },
  declined: { icon: CircleX, className: "bg-danger-soft text-danger" },
};

export interface PaymentStatusBadgeProps {
  status: PaymentStatus;
  /** Origem da cobrança: `overdue` de troca/contratação aparece como "Expirada" */
  kind?: PaymentKind;
  className?: string;
}

/**
 * Selo da situação da cobrança (components.md §15.0 e §19.11.1): ícone + texto, nunca só cor.
 * `review` "Em revisão"; `overdue` "Vencida" na renovação e "Expirada" na tentativa de troca.
 */
export const PaymentStatusBadge = ({ status, kind = "renewal", className }: PaymentStatusBadgeProps) => {
  const { t } = useTranslation();
  const shown: ShownStatus = isExpiredAttempt({ status, kind }) ? "expired" : status;
  const style = STYLES[shown];
  const Icon = style.icon;
  return (
    <span
      className={cn(
        "inline-flex h-6 shrink-0 items-center gap-1 rounded-sm px-2 text-caption font-semibold whitespace-nowrap",
        style.className,
        className,
      )}
    >
      <Icon aria-hidden="true" className="size-3.5" />
      {t(`pagamento:status.${shown}`)}
    </span>
  );
};

export default PaymentStatusBadge;
