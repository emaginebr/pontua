import { useRef } from "react";
import type { KeyboardEvent } from "react";
import { useTranslation } from "react-i18next";
import "../i18n/plano";
import { Check, Percent } from "lucide-react";
import type { BillingPeriod } from "../types/plan";
import { cn } from "../utils/cn";
import { formatPercent } from "../utils/plan";

export interface BillingPeriodToggleProps {
  value: BillingPeriod;
  onChange: (value: BillingPeriod) => void;
  /** Maior desconto anual do catálogo (selo "economize até X%") */
  maxDiscountPercent: number;
  /** Nome acessível do grupo (padrão "Periodicidade"; a landing usa "Periodicidade dos preços") */
  label?: string;
  className?: string;
}

const OPTIONS: BillingPeriod[] = ["monthly", "yearly"];

/**
 * Seletor Mensal/Anual (components.md §13.6): `radiogroup` com roving tabindex — só a opção
 * marcada recebe o Tab; setas movem **e** selecionam (circular); Espaço/Enter marcam a focada.
 * A marcada tem fundo, peso e o ícone `Check` (forma além da cor).
 */
export const BillingPeriodToggle = ({ value, onChange, maxDiscountPercent, label, className }: BillingPeriodToggleProps) => {
  const { t } = useTranslation();
  const refs = useRef<Array<HTMLButtonElement | null>>([]);

  const select = (index: number) => {
    const next = OPTIONS[(index + OPTIONS.length) % OPTIONS.length];
    if (!next) return;
    onChange(next);
    refs.current[OPTIONS.indexOf(next)]?.focus();
  };

  const handleKeyDown = (event: KeyboardEvent<HTMLButtonElement>, index: number) => {
    if (event.key === "ArrowRight" || event.key === "ArrowDown") {
      event.preventDefault();
      select(index + 1);
    } else if (event.key === "ArrowLeft" || event.key === "ArrowUp") {
      event.preventDefault();
      select(index - 1);
    }
  };

  return (
    <div
      role="radiogroup"
      aria-label={label ?? t("plano:toggle.label")}
      className={cn("flex min-h-[52px] w-full gap-1 rounded-control bg-surface-2 p-1 lg:w-[400px]", className)}
    >
      {OPTIONS.map((option, index) => {
        const checked = option === value;
        return (
          <button
            key={option}
            ref={(element) => {
              refs.current[index] = element;
            }}
            type="button"
            role="radio"
            aria-checked={checked}
            tabIndex={checked ? 0 : -1}
            onClick={() => onChange(option)}
            onKeyDown={(event) => handleKeyDown(event, index)}
            className={cn(
              // < 1024 px: rótulo e selo empilhados, para o selo não quebrar a 360 px; ≥ 1024, lado a
              // lado (REVIEW T050, A-7)
              "flex min-h-touch flex-1 flex-col items-center justify-center gap-0.5 rounded-[9px] px-2 py-1 text-[0.9375rem]",
              "lg:flex-row lg:flex-wrap lg:gap-x-1.5",
              checked ? "bg-surface font-bold text-text shadow-sm" : "font-semibold text-muted",
            )}
          >
            <span className="inline-flex items-center gap-1.5">
              {checked && <Check aria-hidden="true" className="size-4 shrink-0" />}
              {t(`plano:periods.${option}`)}
            </span>
            {option === "yearly" && maxDiscountPercent > 0 && (
              <span className="inline-flex items-center gap-1 rounded-sm bg-primary-soft px-1.5 py-0.5 text-caption font-bold whitespace-nowrap text-primary">
                <Percent aria-hidden="true" className="size-3.5" />
                {t("plano:toggle.saveUpTo", { percent: formatPercent(maxDiscountPercent) })}
              </span>
            )}
          </button>
        );
      })}
    </div>
  );
};

export default BillingPeriodToggle;
