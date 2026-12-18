import { useId } from "react";
import { cn } from "../utils/cn";

export interface SegmentedOption<T extends string> {
  value: T;
  label: string;
  /** Variante `count` (components.md §4.3): contagem exibida acima do rótulo. */
  count?: number;
  /** Nome acessível da opção (`aria-label` do rádio); útil quando o visual é só contagem + rótulo. */
  ariaLabel?: string;
}

export interface SegmentedControlProps<T extends string> {
  /** Rótulo do grupo (`aria-label`); ignorado quando `labelledBy` é informado */
  label?: string;
  /** `id` de um rótulo visível do grupo (`aria-labelledby`) */
  labelledBy?: string;
  value: T;
  options: Array<SegmentedOption<T>>;
  onChange: (value: T) => void;
  className?: string;
}

/**
 * Controle segmentado (components.md §4.3): grupo de rádios nativos estilizados — setas do
 * teclado trocam a opção, o leitor de tela anuncia "1 de 3". Quando alguma opção tem `count`,
 * vira a variante `count`: partes iguais numa linha, contagem em cima e rótulo embaixo (§12.3).
 */
export const SegmentedControl = <T extends string>({
  label,
  labelledBy,
  value,
  options,
  onChange,
  className,
}: SegmentedControlProps<T>) => {
  const name = useId();
  const withCount = options.some((option) => option.count !== undefined);
  return (
    <div
      role="radiogroup"
      aria-label={labelledBy ? undefined : label}
      aria-labelledby={labelledBy}
      className={cn("gap-1 rounded-control bg-surface-2 p-1", withCount ? "grid" : "flex", className)}
      style={withCount ? { gridTemplateColumns: `repeat(${options.length}, minmax(0, 1fr))` } : undefined}
    >
      {options.map((option) => {
        const checked = option.value === value;
        return (
          <label
            key={option.value}
            className={cn(
              "relative min-h-touch cursor-pointer rounded-[9px] text-center",
              withCount
                ? "flex min-w-0 flex-col items-center justify-center px-1 py-1"
                : // Rótulo numa linha só; abaixo de 400 px, texto `body-sm` e menos recuo (A-11)
                  "grid flex-auto place-items-center px-2 text-[0.9375rem] whitespace-nowrap max-[399px]:px-1.5 max-[399px]:text-body-sm",
              "has-[:focus-visible]:outline-2 has-[:focus-visible]:outline-offset-2 has-[:focus-visible]:outline-focus",
              checked
                ? cn("bg-surface font-bold text-text shadow-sm", withCount && "ring-1 ring-border")
                : cn("font-semibold text-muted", withCount && "hover:bg-surface/60"),
            )}
          >
            <input
              type="radio"
              name={name}
              value={option.value}
              checked={checked}
              aria-label={option.ariaLabel}
              onChange={() => onChange(option.value)}
              className="absolute inset-0 cursor-pointer opacity-0"
            />
            {withCount ? (
              <>
                <span aria-hidden="true" className="text-body leading-5 font-bold tabular-nums">
                  {option.count ?? 0}
                </span>
                <span
                  aria-hidden="true"
                  className={cn(
                    "block max-w-full truncate text-caption leading-4 whitespace-nowrap",
                    checked ? "font-bold" : "font-semibold",
                  )}
                >
                  {option.label}
                </span>
              </>
            ) : (
              option.label
            )}
          </label>
        );
      })}
    </div>
  );
};

export default SegmentedControl;
