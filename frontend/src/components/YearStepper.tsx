import { ChevronLeft, ChevronRight } from "lucide-react";
import { Button } from "./Button";
import { cn } from "../utils/cn";

export const YEAR_MIN = 2000;
export const YEAR_MAX = 2100;

export interface YearStepperProps {
  year: number;
  onChange: (year: number) => void;
  /** `aria-label` do botão anterior (recebe o ano de destino) */
  prevLabel: (year: number) => string;
  /** `aria-label` do botão seguinte (recebe o ano de destino) */
  nextLabel: (year: number) => string;
  /** Nome do grupo para leitores de tela ("Ano") */
  label: string;
  className?: string;
}

/**
 * Seletor de ano (feature 014, components.md §24.3 item 2): a barra do `PeriodFilter` só com o ano —
 * 48 px, borda `separator`, fundo `surface`; setas de 44 px; ano central com `aria-live`. Limites
 * 2000–2100 (botão `disabled` na borda).
 */
export const YearStepper = ({ year, onChange, prevLabel, nextLabel, label, className }: YearStepperProps) => (
  <div
    role="group"
    aria-label={label}
    className={cn(
      "flex h-12 items-center justify-between rounded-card border border-separator bg-surface px-0.5 shadow-sm",
      className,
    )}
  >
    <Button
      variant="icon"
      aria-label={prevLabel(year - 1)}
      disabled={year <= YEAR_MIN}
      onClick={() => onChange(year - 1)}
      icon={<ChevronLeft aria-hidden="true" className="size-5" />}
    />
    <span aria-live="polite" className="text-title-sm tabular-nums">
      {year}
    </span>
    <Button
      variant="icon"
      aria-label={nextLabel(year + 1)}
      disabled={year >= YEAR_MAX}
      onClick={() => onChange(year + 1)}
      icon={<ChevronRight aria-hidden="true" className="size-5" />}
    />
  </div>
);

export default YearStepper;
