import { forwardRef, useId } from "react";
import type { InputHTMLAttributes } from "react";
import { useTranslation } from "react-i18next";
import { Search, X } from "lucide-react";
import { cn } from "../utils/cn";
import { fieldInputClasses } from "./fieldStyles";

export interface SearchFieldProps
  extends Omit<InputHTMLAttributes<HTMLInputElement>, "id" | "value" | "onChange" | "type"> {
  /** Rótulo visível acima do campo */
  label: string;
  value: string;
  onChange: (value: string) => void;
  id?: string;
  /** Rótulo do botão de limpar (padrão "Limpar busca") */
  clearLabel?: string;
  containerClassName?: string;
}

/**
 * Busca por nome (components.md §12.3 "SearchField"): rótulo visível, `type="search"`, ícone
 * `Search` à esquerda e botão `X` de 44 px "Limpar busca" quando há texto (o foco volta ao campo).
 */
export const SearchField = forwardRef<HTMLInputElement, SearchFieldProps>(
  ({ label, value, onChange, id, clearLabel, containerClassName, className, ...rest }, ref) => {
    const { t } = useTranslation();
    const generated = useId();
    const inputId = id ?? `busca-${generated}`;
    return (
      <div className={cn("flex flex-col gap-1.5", containerClassName)}>
        <label htmlFor={inputId} className="text-label text-text">
          {label}
        </label>
        <div className="relative">
          <Search aria-hidden="true" className="pointer-events-none absolute top-1/2 left-3.5 size-5 -translate-y-1/2 text-muted" />
          <input
            ref={ref}
            id={inputId}
            type="search"
            autoComplete="off"
            value={value}
            onChange={(event) => onChange(event.target.value)}
            className={cn(fieldInputClasses(false), "pl-11", value && "pr-12", "[&::-webkit-search-cancel-button]:hidden", className)}
            {...rest}
          />
          {value && (
            <button
              type="button"
              aria-label={clearLabel ?? t("equipes:search.clear")}
              onClick={(event) => {
                onChange("");
                (event.currentTarget.previousElementSibling as HTMLInputElement | null)?.focus();
              }}
              className="absolute top-0.5 right-0.5 inline-grid size-touch place-items-center rounded-full text-muted hover:bg-surface-2 active:bg-pressed"
            >
              <X aria-hidden="true" className="size-4" />
            </button>
          )}
        </div>
      </div>
    );
  },
);

SearchField.displayName = "SearchField";

export default SearchField;
