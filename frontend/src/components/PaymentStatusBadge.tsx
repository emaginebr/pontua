import { useTranslation } from "react-i18next";
import { Ban, CircleAlert, CircleCheck, CircleX, Hourglass, Undo2 } from "lucide-react";
import type { LucideIcon } from "lucide-react";
import "../i18n/pagamento";
import type { PaymentStatus } from "../types/payment";
import { cn } from "../utils/cn";

const STYLES: Record<PaymentStatus, { icon: LucideIcon; className: string }> = {
  pending: { icon: Hourglass, className: "bg-warning-soft text-warning" },
  confirmed: { icon: CircleCheck, className: "bg-success-soft text-success" },
  overdue: { icon: CircleAlert, className: "bg-danger-soft text-danger" },
  canceled: { icon: Ban, className: "bg-neutral-soft text-neutral" },
  refunded: { icon: Undo2, className: "bg-neutral-soft text-neutral" },
  declined: { icon: CircleX, className: "bg-danger-soft text-danger" },
};

/** Selo da situação da cobrança (components.md §15.0): ícone + texto, nunca só cor. */
export const PaymentStatusBadge = ({ status, className }: { status: PaymentStatus; className?: string }) => {
  const { t } = useTranslation();
  const style = STYLES[status];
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
      {t(`pagamento:status.${status}`)}
    </span>
  );
};

export default PaymentStatusBadge;
