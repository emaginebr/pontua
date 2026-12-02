import { useId } from "react";
import { useTranslation } from "react-i18next";
import { cn } from "../utils/cn";

export interface RecordsPunchesSwitchProps {
  /** Ligado = o cargo **não** registra ponto */
  checked: boolean;
  onChange: (checked: boolean) => void;
  disabled?: boolean;
  /** Motivo do bloqueio (ex.: "Disponível com conexão"), ligado por `aria-describedby` */
  disabledReason?: string | null;
  id?: string;
  className?: string;
}

/**
 * Interruptor "Não registra ponto" do editor de cargo (components.md §12.10, FR-001): linha
 * inteira clicável (rótulo ligado ao `switch`), trilho 44 × 28 com alvo de 44 px, ligado em
 * `exempt` com o botão à direita (posição + cor), descrição por `aria-describedby`.
 */
export const RecordsPunchesSwitch = ({
  checked,
  onChange,
  disabled = false,
  disabledReason,
  id,
  className,
}: RecordsPunchesSwitchProps) => {
  const { t } = useTranslation();
  const generated = useId();
  const switchId = id ?? `sem-ponto-${generated}`;
  const descriptionId = `${switchId}-descricao`;
  const reasonId = `${switchId}-motivo`;
  const describedBy = [descriptionId, disabled && disabledReason ? reasonId : null].filter(Boolean).join(" ");

  return (
    <div className={cn("flex min-h-14 items-center gap-3", className)}>
      <div className="flex min-w-0 flex-1 flex-col gap-0.5">
        <label htmlFor={switchId} className="cursor-pointer text-title-sm text-text">
          {t("cargos:noPunch.label")}
        </label>
        <p id={descriptionId} className="text-body-sm text-muted">
          {t("cargos:noPunch.description")}
        </p>
        {disabled && disabledReason && (
          <p id={reasonId} className="text-caption text-muted">
            {disabledReason}
          </p>
        )}
      </div>
      <button
        type="button"
        id={switchId}
        role="switch"
        aria-checked={checked}
        aria-describedby={describedBy}
        aria-disabled={disabled || undefined}
        onClick={() => {
          if (!disabled) onChange(!checked);
        }}
        className="inline-grid size-touch shrink-0 place-items-center rounded-full aria-disabled:cursor-not-allowed"
      >
        <span
          aria-hidden="true"
          className={cn(
            "relative inline-flex h-7 w-11 items-center rounded-full transition-colors duration-(--pt-duration-fast)",
            checked ? "bg-exempt" : "bg-border",
            disabled && "opacity-60",
          )}
        >
          <span
            className={cn(
              "absolute left-0.5 size-6 rounded-full bg-white shadow-sm transition-transform duration-(--pt-duration-fast)",
              checked && "translate-x-4",
            )}
          />
        </span>
      </button>
    </div>
  );
};

export default RecordsPunchesSwitch;
