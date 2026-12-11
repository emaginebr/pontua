import { useId, useRef } from "react";
import type { KeyboardEvent } from "react";
import { useTranslation } from "react-i18next";
import { Barcode, CreditCard, QrCode, TriangleAlert } from "lucide-react";
import type { LucideIcon } from "lucide-react";
import "../i18n/pagamento";
import { PAYMENT_METHODS } from "../types/payment";
import type { CardInfo, PaymentMethod } from "../types/payment";
import { cn } from "../utils/cn";
import { CardName } from "./CardName";
import { Notice } from "./Notice";

/**
 * Id do aviso "Pagamento temporariamente indisponível." do seletor (§19.10): o grupo e o botão
 * "Continuar para pagamento" apontam para ele com `aria-describedby`. Um seletor por tela.
 */
export const METHOD_UNAVAILABLE_NOTICE_ID = "forma-pagamento-indisponivel";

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
  /** Meios oferecidos pelo ambiente (`overview.payments.methods`); padrão: todos */
  methods?: readonly PaymentMethod[];
  /** Contexto "Alterar" das renovações: o cartão diz "Renovações cobradas automaticamente." */
  renewal?: boolean;
  /**
   * Pagamento desligado (`paymentMode = disabled` ou `payments.enabled = false`, §19.10): todas as
   * opções apagadas e `aria-disabled`, nenhuma marcada, e o aviso "Pagamento temporariamente
   * indisponível." logo abaixo (id `METHOD_UNAVAILABLE_NOTICE_ID`, citado pelo grupo)
   */
  unavailable?: boolean;
  /** Cartão salvo da empresa: a descrição do cartão ganha " Visa •••• 4242 salvo." */
  savedCard?: CardInfo | null;
  className?: string;
}

/**
 * Forma de pagamento (components.md §15.3 e §19.10): `radiogroup` com roving tabindex — só a opção
 * marcada recebe o Tab; setas movem **e** selecionam (circular); Espaço/Enter marcam a focada.
 * Selecionada = borda 2 px `primary` + fundo `primary-soft` + rádio cheio + `aria-checked` (não só
 * cor). Com o pagamento desligado, nada pode ser escolhido e o motivo aparece em texto.
 */
export const PaymentMethodPicker = ({
  value,
  onChange,
  label,
  disabled: busyDisabled = false,
  showFooter = true,
  methods,
  renewal = false,
  unavailable = false,
  savedCard = null,
  className,
}: PaymentMethodPickerProps) => {
  const { t } = useTranslation();
  const refs = useRef<Array<HTMLButtonElement | null>>([]);
  const footerId = useId();
  const disabled = busyDisabled || unavailable;
  const options = PAYMENT_METHODS.filter((method) => !methods || methods.includes(method));
  // Desligado: nenhuma opção marcada. Valor fora dos meios oferecidos: o primeiro recebe o Tab
  const selected: PaymentMethod | null = unavailable ? null : value;
  const tabbable = selected !== null && options.includes(selected) ? selected : options[0];
  const hintsKey = renewal ? "methodHintsRenewal" : "methodHints";
  const describedBy = [unavailable ? METHOD_UNAVAILABLE_NOTICE_ID : null, showFooter ? footerId : null]
    .filter(Boolean)
    .join(" ");

  const select = (index: number) => {
    const next = options[(index + options.length) % options.length];
    if (!next) return;
    onChange(next);
    refs.current[options.indexOf(next)]?.focus();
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
        aria-describedby={describedBy || undefined}
        className="flex flex-col gap-2"
      >
        {options.map((method, index) => {
          const checked = method === selected;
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
              tabIndex={method === tabbable ? 0 : -1}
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
                <span className="text-body-sm text-muted">
                  {t(`pagamento:${hintsKey}.${method}`)}
                  {method === "creditCard" && savedCard && !renewal && (
                    <>
                      {" "}
                      <CardName card={savedCard} /> {t("pagamento:picker.savedSuffix")}
                    </>
                  )}
                </span>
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
      {unavailable && (
        <Notice id={METHOD_UNAVAILABLE_NOTICE_ID} variant="warning" icon={TriangleAlert} role="note">
          <strong className="font-bold">{t("pagamento:mode.disabledStrong")}</strong> {t("pagamento:mode.disabledText")}
        </Notice>
      )}
      {showFooter && (
        <p id={footerId} className="text-caption text-muted">
          {t("pagamento:picker.footer")}
        </p>
      )}
    </div>
  );
};

export default PaymentMethodPicker;
