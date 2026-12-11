import { useEffect, useId, useRef, useState } from "react";
import type { KeyboardEvent } from "react";
import { useTranslation } from "react-i18next";
import { CreditCard, Trash2 } from "lucide-react";
import "../i18n/pagamento";
import { useSavedCard } from "../hooks/useSavedCard";
import { brandName } from "../utils/cardDisplay";
import { formatYmdNumeric } from "../utils/dateTime";
import { notifySuccess } from "../utils/notify";
import { Button } from "./Button";
import { CardName } from "./CardName";
import { Notice } from "./Notice";

/**
 * Bloco "Cartão salvo" de `/empresa/plano` (components.md §19.12, US6, 👑): bandeira, final e data
 * do cartão salvo com "Remover cartão" e confirmação em linha (não modal); sem cartão, o texto de
 * estado vazio. Quem usa só o mostra com `payments.savedCardEnabled`. Remover não muda as
 * assinaturas ativas (continuam no cartão delas).
 */
export const SavedCardPanel = ({ offline }: { offline: boolean }) => {
  const { t } = useTranslation();
  const { savedCard, removing, error, remove, clearError } = useSavedCard();
  const [confirming, setConfirming] = useState(false);
  const headingRef = useRef<HTMLHeadingElement>(null);
  const questionRef = useRef<HTMLParagraphElement>(null);
  const removeRef = useRef<HTMLButtonElement>(null);
  const focusAfter = useRef<"question" | "remove" | "heading" | null>(null);
  const offlineId = useId();
  const questionId = useId();

  // Foco depois de abrir/fechar a confirmação ou de remover (depois do render)
  useEffect(() => {
    const target = focusAfter.current;
    if (!target) return;
    focusAfter.current = null;
    (target === "question" ? questionRef : target === "remove" ? removeRef : headingRef).current?.focus();
  });

  const openConfirm = () => {
    if (offline) return;
    clearError();
    focusAfter.current = "question";
    setConfirming(true);
  };

  const closeConfirm = () => {
    if (removing) return;
    clearError();
    focusAfter.current = "remove";
    setConfirming(false);
  };

  const handleRemove = async () => {
    if (removing || offline) return;
    const message = await remove();
    if (message === null) return;
    notifySuccess(message);
    focusAfter.current = "heading";
    setConfirming(false);
  };

  const handleKeyDown = (event: KeyboardEvent<HTMLDivElement>) => {
    if (event.key === "Escape") {
      event.stopPropagation();
      closeConfirm();
    }
  };

  return (
    <section aria-labelledby="cartao-salvo" className="flex flex-col gap-3 rounded-card border border-separator bg-surface p-4 shadow-sm">
      <h2 ref={headingRef} id="cartao-salvo" tabIndex={-1} className="text-title-sm text-text">
        {t("pagamento:savedCard.title")}
      </h2>

      {savedCard ? (
        <>
          <div className="flex items-center gap-3">
            <span aria-hidden="true" className="grid size-10 shrink-0 place-items-center rounded-md bg-primary-soft text-primary">
              <CreditCard className="size-6" />
            </span>
            <p className="flex min-w-0 flex-1 flex-col">
              <span className="text-body font-bold text-text">
                <CardName card={savedCard} />
                <span className="sr-only">,</span>
              </span>
              <span className="text-body-sm text-muted tabular-nums">
                {t("pagamento:savedCard.savedOn", { date: formatYmdNumeric(savedCard.savedAt) })}
              </span>
            </p>
          </div>
          <p className="text-caption text-muted">{t("pagamento:savedCard.hint")}</p>

          {confirming ? (
            <div
              role="group"
              aria-labelledby={questionId}
              onKeyDown={handleKeyDown}
              className="flex flex-col gap-3 rounded-md bg-warning-soft px-3.5 py-3 text-body-sm text-text"
            >
              <p id={questionId} ref={questionRef} tabIndex={-1}>
                <strong className="font-bold">{t("pagamento:savedCard.confirmQuestion")}</strong>{" "}
                {t("pagamento:savedCard.confirmText")}
              </p>
              {error && (
                <Notice variant="danger" role="alert">
                  {error}
                </Notice>
              )}
              <div className="flex flex-wrap gap-2">
                <Button variant="secondary" size="sm" disabled={removing} onClick={closeConfirm}>
                  {t("comum:cancel")}
                </Button>
                <Button
                  variant="danger"
                  size="sm"
                  loading={removing}
                  loadingText={t("pagamento:savedCard.removing")}
                  aria-disabled={offline || undefined}
                  aria-describedby={offline ? offlineId : undefined}
                  icon={<Trash2 aria-hidden="true" className="size-4" />}
                  onClick={() => void handleRemove()}
                >
                  {t("pagamento:savedCard.remove")}
                </Button>
              </div>
            </div>
          ) : (
            <Button
              ref={removeRef}
              variant="danger-ghost"
              size="sm"
              className="self-start"
              aria-label={t("pagamento:savedCard.removeLabel", {
                card: `${brandName(savedCard.brand) ?? t("pagamento:card.genericBrand")} ${t("pagamento:card.lastDigits")} ${savedCard.last4}`,
              })}
              aria-disabled={offline || undefined}
              aria-describedby={offline ? offlineId : undefined}
              icon={<Trash2 aria-hidden="true" className="size-4" />}
              onClick={openConfirm}
            >
              {t("pagamento:savedCard.remove")}
            </Button>
          )}
          {offline && (
            <p id={offlineId} className="text-caption text-muted">
              {t("comum:availableOnline")}
            </p>
          )}
        </>
      ) : (
        <p className="text-body-sm text-muted">{t("pagamento:savedCard.empty")}</p>
      )}
    </section>
  );
};

export default SavedCardPanel;
