import { forwardRef } from "react";
import type { ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { CircleCheck, CreditCard, Lock, RefreshCw, ShieldCheck } from "lucide-react";
import "../i18n/pagamento";
import type { SavedCardInfo } from "../types/payment";
import { formatYmdNumeric } from "../utils/dateTime";
import { formatCents } from "../utils/plan";
import { Button } from "./Button";
import { CardName } from "./CardName";
import type { CreditCardFormFooterState, CreditCardFormNotice } from "./CreditCardForm";
import { Notice } from "./Notice";

export interface SavedCardOptionProps {
  /** Cartão salvo da empresa (só bandeira, final e data) */
  card: SavedCardInfo;
  /** Valor cobrado agora; ausente = troca do cartão das renovações (nada é cobrado) */
  amountCents?: number;
  /** Legenda abaixo do valor */
  caption?: ReactNode;
  /** Enviando: botão em gerúndio, "Usar outro cartão" desabilitado */
  busy: boolean;
  /** Sem conexão: botão `aria-disabled` com "Disponível com conexão" */
  offline: boolean;
  /** Indisponível/erro da última tentativa (acima do rodapé; o botão vira "Tentar de novo") */
  notice?: CreditCardFormNotice | null;
  /** Entre o valor e a opção (ex.: "Pagar de outra forma") */
  header?: ReactNode;
  /** "Pagar R$ X com Visa •••• 4242" — envia `{ method: "creditCard", useSavedCard: true }` */
  onPay: () => void;
  /** "Usar outro cartão": troca a área pelo `CreditCardForm` */
  onUseOther: () => void;
  footer: (state: CreditCardFormFooterState) => ReactNode;
}

const OFFLINE_ID = "cartao-salvo-offline";

/**
 * Cartão salvo selecionado (components.md §19.4, US6): a opção vem marcada (não é rádio — não há o
 * que alternar), o botão paga sem digitar nada nem o código de segurança, e "Usar outro cartão"
 * abre o formulário. Só bandeira, final e data aparecem: o app nunca tem o número do cartão salvo.
 */
export const SavedCardOption = forwardRef<HTMLButtonElement, SavedCardOptionProps>(
  ({ card, amountCents, caption, busy, offline, notice = null, header, onPay, onUseOther, footer }, ref) => {
    const { t } = useTranslation();
    const renewal = amountCents === undefined;
    const retry = notice?.kind === "unavailable";

    const submit = (
      <div className="flex flex-col gap-1">
        <Button
          ref={ref}
          fullWidth
          loading={busy}
          loadingText={renewal ? t("pagamento:card.renewalSaving") : t("pagamento:card.paying")}
          aria-disabled={offline || undefined}
          aria-describedby={offline ? OFFLINE_ID : undefined}
          icon={retry ? <RefreshCw aria-hidden="true" className="size-5" /> : <Lock aria-hidden="true" className="size-5" />}
          onClick={() => {
            if (!busy && !offline) onPay();
          }}
        >
          {retry ? (
            t("comum:retry")
          ) : renewal ? (
            // Um `span` só: o botão é `inline-flex` com `gap` entre os filhos
            <span>
              {t("pagamento:card.useSavedRenewalBefore")} <CardName card={card} /> {t("pagamento:card.useSavedRenewalAfter")}
            </span>
          ) : (
            <span className="tabular-nums">
              {t("pagamento:card.payWithSaved", { value: formatCents(amountCents) })} <CardName card={card} />
            </span>
          )}
        </Button>
        {offline && (
          <p id={OFFLINE_ID} className="text-caption text-muted">
            {t("comum:availableOnline")}
          </p>
        )}
      </div>
    );

    return (
      <div className="flex flex-col gap-4" aria-busy={busy || undefined}>
        {amountCents !== undefined && (
          <div className="flex flex-col">
            <span className="text-title-lg font-[750] text-text tabular-nums">{formatCents(amountCents)}</span>
            {caption && <span className="text-caption text-muted">{caption}</span>}
          </div>
        )}

        {header}

        <div className="flex flex-col items-start gap-1">
          <div
            role="group"
            aria-label={t("pagamento:card.savedGroup")}
            className="flex min-h-[72px] w-full items-center gap-3 rounded-lg border-2 border-primary bg-primary-soft px-[13px] py-[11px]"
          >
            <span aria-hidden="true" className="grid size-10 shrink-0 place-items-center rounded-md bg-surface text-primary">
              <CreditCard className="size-6" />
            </span>
            <span className="flex min-w-0 flex-1 flex-col">
              <span className="text-body font-bold text-text">
                <CardName card={card} />
              </span>
              <span className="text-body-sm text-muted tabular-nums">
                {t("pagamento:card.savedDesc", { date: formatYmdNumeric(card.savedAt) })}
              </span>
            </span>
            <CircleCheck aria-hidden="true" className="size-5 shrink-0 text-primary" />
            <span className="sr-only">{t("pagamento:card.savedSelected")}</span>
          </div>
          <Button
            variant="tertiary"
            size="sm"
            disabled={busy}
            icon={<CreditCard aria-hidden="true" className="size-4" />}
            onClick={onUseOther}
          >
            {t("pagamento:card.useOther")}
          </Button>
        </div>

        <p className="flex items-start gap-1.5 text-caption text-muted">
          <ShieldCheck aria-hidden="true" className="mt-px size-4 shrink-0 text-primary" />
          <span>{t("pagamento:card.security")}</span>
        </p>

        {renewal && <p className="text-caption text-muted">{t("pagamento:card.renewalHint")}</p>}

        {notice && (
          <Notice variant="danger" role="alert">
            <strong className="font-bold">{notice.message}</strong>
            {notice.detail && <> {notice.detail}</>}
          </Notice>
        )}

        {footer({ busy, retry, offline, submit })}
      </div>
    );
  },
);

SavedCardOption.displayName = "SavedCardOption";

export default SavedCardOption;
