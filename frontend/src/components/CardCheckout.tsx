import { useEffect, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { ChevronLeft } from "lucide-react";
import "../i18n/pagamento";
import { useConnectivity } from "../hooks/useConnectivity";
import type { SavedCardInfo } from "../types/payment";
import { Button } from "./Button";
import { CardName } from "./CardName";
import { CreditCardForm } from "./CreditCardForm";
import type { CreditCardFormNotice, CreditCardFormProps, CreditCardSubmitResult } from "./CreditCardForm";
import { SavedCardOption } from "./SavedCardOption";

export interface CardCheckoutProps extends Omit<CreditCardFormProps, "savedCard" | "autoFocus"> {
  /** Cartão salvo da empresa (`overview.savedCard`); nulo sem cartão */
  savedCard: SavedCardInfo | null;
  /**
   * 400 `saved_card_unavailable`: o cartão salvo não vale mais — quem usa recarrega o plano (que
   * volta sem cartão salvo); o formulário abre sem o link de volta
   */
  onSavedCardUnavailable?: () => void;
}

/**
 * Passo do cartão (components.md §19.4 e §19.5): com cartão salvo (e `savedCardEnabled`), vem o
 * `SavedCardOption` selecionado ("Pagar R$ X com Visa •••• 4242", sem código de segurança) e "Usar
 * outro cartão" abre o `CreditCardForm` com o link "Usar o Visa •••• 4242 salvo". Recusa do cartão
 * salvo abre o formulário com o aviso (o cartão continua salvo); `saved_card_unavailable` recarrega
 * e abre o formulário sem o link. Sem cartão salvo, só o formulário. Dados do cartão digitado só
 * no estado do `CreditCardForm`; aqui só bandeira, final e data.
 */
export const CardCheckout = ({
  savedCard,
  savedCardEnabled,
  onSavedCardUnavailable,
  initialNotice = null,
  onSubmit,
  onBusyChange,
  header,
  footer,
  amountCents,
  caption,
  ...formProps
}: CardCheckoutProps) => {
  const { t } = useTranslation();
  const { isOnline } = useConnectivity();
  const usableSaved = savedCardEnabled && savedCard !== null;
  const [mode, setMode] = useState<"saved" | "form">(usableSaved && !initialNotice ? "saved" : "form");
  /** O cartão salvo deixou de valer nesta abertura (`saved_card_unavailable`) */
  const [savedGone, setSavedGone] = useState(false);
  const [formNotice, setFormNotice] = useState<CreditCardFormNotice | null>(initialNotice);
  const [savedNotice, setSavedNotice] = useState<CreditCardFormNotice | null>(null);
  const [busy, setBusy] = useState(false);
  /** Remonta o formulário a cada abertura (aviso inicial novo, campos vazios) */
  const [formKey, setFormKey] = useState(0);
  const [focusPay, setFocusPay] = useState(false);
  const payRef = useRef<HTMLButtonElement>(null);
  const mounted = useRef(true);
  const showSaved = usableSaved && !savedGone && savedCard !== null;

  useEffect(() => {
    mounted.current = true;
    return () => {
      mounted.current = false;
    };
  }, []);

  // Voltou para o cartão salvo: foco no botão de pagar
  useEffect(() => {
    if (!focusPay || mode !== "saved") return;
    setFocusPay(false);
    payRef.current?.focus();
  }, [focusPay, mode]);

  const openForm = (notice: CreditCardFormNotice | null) => {
    setFormNotice(notice);
    setFormKey((key) => key + 1);
    setMode("form");
  };

  const paySaved = async () => {
    if (busy || !isOnline) return;
    setBusy(true);
    setSavedNotice(null);
    onBusyChange?.(true);
    let result: CreditCardSubmitResult;
    try {
      result = await onSubmit({ method: "creditCard", useSavedCard: true });
    } catch {
      result = { status: "error", message: t("pagamento:card.unexpected") };
    }
    onBusyChange?.(false);
    // Quem usa já trocou de passo (sucesso): nada mais a fazer
    if (!mounted.current) return;
    setBusy(false);
    switch (result.status) {
      case "done":
        return;
      case "refused":
        if (result.savedCardUnavailable) {
          setSavedGone(true);
          onSavedCardUnavailable?.();
        }
        openForm({ kind: "refused", message: result.message, detail: result.detail });
        return;
      case "invalid":
        openForm({ kind: "invalid", message: result.message, detail: result.detail });
        return;
      case "fields":
        setSavedNotice({ kind: "error", message: t("pagamento:card.unexpected") });
        return;
      default:
        setSavedNotice({ kind: result.status, message: result.message, detail: result.detail });
    }
  };

  if (mode === "saved" && showSaved && savedCard) {
    return (
      <SavedCardOption
        ref={payRef}
        card={savedCard}
        amountCents={amountCents}
        caption={caption}
        busy={busy}
        offline={!isOnline}
        notice={savedNotice}
        header={header}
        onPay={() => void paySaved()}
        onUseOther={() => {
          setSavedNotice(null);
          openForm(null);
        }}
        footer={footer}
      />
    );
  }

  const backToSaved =
    showSaved && savedCard ? (
      <Button
        variant="tertiary"
        size="sm"
        className="self-start"
        icon={<ChevronLeft aria-hidden="true" className="size-4" />}
        onClick={() => {
          setFormNotice(null);
          setMode("saved");
          setFocusPay(true);
        }}
      >
        <span>
          {t("pagamento:card.useSavedBefore")} <CardName card={savedCard} /> {t("pagamento:card.useSavedAfter")}
        </span>
      </Button>
    ) : null;

  return (
    <CreditCardForm
      key={formKey}
      {...formProps}
      amountCents={amountCents}
      caption={caption}
      savedCard={savedGone ? null : savedCard}
      savedCardEnabled={savedCardEnabled}
      initialNotice={formNotice}
      autoFocus={formKey > 0}
      onSubmit={onSubmit}
      onBusyChange={onBusyChange}
      header={
        backToSaved || header ? (
          <>
            {backToSaved}
            {header}
          </>
        ) : undefined
      }
      footer={footer}
    />
  );
};

export default CardCheckout;
