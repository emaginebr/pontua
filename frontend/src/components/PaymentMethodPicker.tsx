import { useId, useRef } from "react";
import type { KeyboardEvent } from "react";
import { useTranslation } from "react-i18next";
import { Barcode, CreditCard, QrCode } from "lucide-react";
import type { LucideIcon } from "lucide-react";
import "../i18n/pagamento";
import { PAYMENT_METHODS } from "../types/payment";
import type { PaymentMethod } from "../types/payment";
import { cn } from "../utils/cn";

const ICONS: Record<PaymentMethod, LucideIcon> = { pix: QrCode, boleto: Barcode, creditCard: CreditCard };

export interface PaymentMethodPickerProps {
  value: PaymentMethod;
  onChange: (value: PaymentMethod) => void;
  /** Nome acessível do grupo (padrão "Forma de pagamento") */
  label?: string;
  /** Offline ou enquanto a cobrança é gerada (o motivo aparece no rodapé do modal) */
  disabled?: boolean;
  /** Mostra a nota "O mesmo meio será usado nas renovações…" */
  showFooter?: boolean;
  className?: string;
}

/**
 * Forma de pagamento (components.md §15.3): `radiogroup` com roving tabindex — só a opção marcada
 * recebe o Tab; setas movem **e** selecionam (circular); Espaço/Enter marcam a focada. Selecionada
 * = borda 2 px `primary` + fundo `primary-soft` + rádio cheio + `aria-checked` (não só cor).
 */
export const PaymentMethodPicker = ({
  value,
  onChange,
  label,
  disabled = false,
  showFooter = true,
  className,
}: PaymentMethodPickerProps) => {
  const { t } = useTranslation();
  const refs = useRef<Array<HTMLButtonElement | null>>([]);
  const footerId = useId();

  const select = (index: number) => {
    const next = PAYMENT_METHODS[(index + PAYMENT_METHODS.length) % PAYMENT_METHODS.length];
    if (!next) return;
    onChange(next);
    refs.current[PAYMENT_METHODS.indexOf(next)]?.focus();
  };

  const handleKeyDown = (event: KeyboardEvent<HTMLButtonElement>, index: number) => {
    if (disabled) return;
    if (event.key === "ArrowRight" || event.key === "ArrowDown") {
      event.preventDefault();
      select(index + 1);
    } else if (event.key === "ArrowLeft" || event.key === "ArrowUp") {
      event.preventDefault();
      select(index - 1);
    }
  };

  return (
    <div className={cn("flex flex-col gap-2", className)}>
      <div
        role="radiogroup"
        aria-label={label ?? t("pagamento:picker.label")}
        aria-disabled={disabled || undefined}
        aria-describedby={showFooter ? footerId : undefined}
        className="flex flex-col gap-2"
      >
        {PAYMENT_METHODS.map((method, index) => {
          const checked = method === value;
          const Icon = ICONS[method];
          return (
            <button
              key={method}
              ref={(element) => {
                refs.current[index] = element;
              }}
              type="button"
              role="radio"
              aria-checked={checked}
              aria-disabled={disabled || undefined}
              tabIndex={checked ? 0 : -1}
              onClick={() => {
                if (!disabled) onChange(method);
              }}
              onKeyDown={(event) => handleKeyDown(event, index)}
              // O `cn` do projeto só junta classes (não resolve conflitos): cada estado leva o seu
              // conjunto exclusivo de fundo/borda/padding, sem repetir propriedade (REVIEW T044, A-2)
              className={cn(
                "flex min-h-[72px] w-full items-center gap-3 rounded-lg text-left",
                checked
                  ? "border-2 border-primary bg-primary-soft px-[13px] py-[11px]"
                  : disabled
                    ? "cursor-not-allowed border border-separator bg-surface px-3.5 py-3 text-muted"
                    : "border border-border bg-surface px-3.5 py-3 hover:bg-surface-2 active:bg-surface-3",
                checked && disabled && "cursor-not-allowed",
              )}
            >
              <span
                aria-hidden="true"
                className={cn(
                  "grid size-10 shrink-0 place-items-center rounded-md text-primary",
                  checked ? "bg-surface" : "bg-primary-soft",
                )}
              >
                <Icon className="size-6" />
              </span>
              <span className="flex min-w-0 flex-1 flex-col">
                <span className={cn("text-body font-[650]", disabled && !checked ? "text-muted" : "text-text")}>
                  {t(`pagamento:methods.${method}`)}
                </span>
                <span className="text-body-sm text-muted">{t(`pagamento:methodHints.${method}`)}</span>
              </span>
              <span
                aria-hidden="true"
                className={cn(
                  "grid size-[22px] shrink-0 place-items-center rounded-full border-2",
                  checked ? "border-primary bg-primary" : "border-border bg-surface",
                )}
              >
                {checked && <span className="size-2 rounded-full bg-surface" />}
              </span>
            </button>
          );
        })}
      </div>
      {showFooter && (
        <p id={footerId} className="text-caption text-muted">
          {t("pagamento:picker.footer")}
        </p>
      )}
    </div>
  );
};

export default PaymentMethodPicker;
