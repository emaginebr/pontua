import { forwardRef, useId } from "react";
import type { ReactNode } from "react";
import { CircleAlert, Minus, Plus } from "lucide-react";
import { cn } from "../utils/cn";
import { fieldInputClasses } from "./fieldStyles";

/** Botão `secondary` quadrado de 48 × 48 (components.md §7.2, sem o padding horizontal). */
const STEP_BUTTON =
  "inline-grid size-12 shrink-0 place-items-center rounded-control border border-border bg-surface text-primary " +
  "hover:bg-surface-2 active:bg-surface-3 disabled:cursor-not-allowed disabled:border-transparent " +
  "disabled:bg-surface-2 disabled:text-disabled";

export interface NumberStepperProps {
  label: ReactNode;
  /** Valor digitado (texto, para permitir apagar e redigitar) */
  value: string;
  onChange: (value: string) => void;
  min: number;
  max: number;
  /** Rótulos dos botões ("Diminuir"/"Aumentar") */
  decreaseLabel: string;
  increaseLabel: string;
  help?: ReactNode;
  error?: string | null;
  disabled?: boolean;
}

/**
 * Campo numérico com botões − / + (components.md §13.10 `NumberStepper`): botões 48 × 48
 * desabilitados nos extremos e `input inputmode="numeric"` central; ajuda e erro ligados por
 * `aria-describedby`.
 */
export const NumberStepper = forwardRef<HTMLInputElement, NumberStepperProps>(
  ({ label, value, onChange, min, max, decreaseLabel, increaseLabel, help, error, disabled = false }, ref) => {
    const id = `campo-${useId()}`;
    const helpId = `${id}-ajuda`;
    const errorId = `${id}-erro`;
    const hasError = Boolean(error);
    const describedBy = [help ? helpId : null, hasError ? errorId : null].filter(Boolean).join(" ") || undefined;
    const parsed = Number(value);
    const numeric = value.trim() !== "" && Number.isInteger(parsed);
    const clamp = (next: number) => String(Math.min(max, Math.max(min, next)));

    return (
      <div className="flex flex-col gap-1.5">
        <label htmlFor={id} className="text-label text-text">
          {label}
        </label>
        <div className="flex items-center gap-2">
          <button
            type="button"
            className={STEP_BUTTON}
            aria-label={decreaseLabel}
            aria-controls={id}
            disabled={disabled || !numeric || parsed <= min}
            onClick={() => onChange(clamp(parsed - 1))}
          >
            <Minus aria-hidden="true" className="size-5" />
          </button>
          {/* O invólucro fixa os 72 px: o `w-full` de `fieldInputClasses` venceria um `w-[72px]` no
              próprio campo, porque o `cn` só concatena (REVIEW T050, A-3) */}
          <div className="w-[72px] shrink-0">
            <input
              ref={ref}
              id={id}
              type="text"
              inputMode="numeric"
              pattern="[0-9]*"
              autoComplete="off"
              value={value}
              disabled={disabled}
              aria-invalid={hasError || undefined}
              aria-describedby={describedBy}
              onChange={(event) => onChange(event.target.value.replace(/[^\d]/g, ""))}
              className={cn(fieldInputClasses(hasError), "text-center text-title-sm font-bold tabular-nums")}
            />
          </div>
          <button
            type="button"
            className={STEP_BUTTON}
            aria-label={increaseLabel}
            aria-controls={id}
            disabled={disabled || (numeric && parsed >= max)}
            onClick={() => onChange(clamp(numeric ? parsed + 1 : min))}
          >
            <Plus aria-hidden="true" className="size-5" />
          </button>
        </div>
        {help && (
          <p id={helpId} className="text-caption text-muted">
            {help}
          </p>
        )}
        {hasError && (
          <p id={errorId} className="flex items-start gap-1.5 text-body-sm font-[550] text-danger">
            <CircleAlert aria-hidden="true" className="mt-0.5 size-4 shrink-0" />
            <span>{error}</span>
          </p>
        )}
      </div>
    );
  },
);

NumberStepper.displayName = "NumberStepper";

export default NumberStepper;
