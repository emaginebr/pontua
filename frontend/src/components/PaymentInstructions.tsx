import { useId, useRef, useState } from "react";
import type { ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { Calendar, Clock, Copy, CreditCard, ExternalLink, FileText, ShieldCheck } from "lucide-react";
import "../i18n/pagamento";
import { useConnectivity } from "../hooks/useConnectivity";
import type { PaymentDetailInfo } from "../types/payment";
import { cn } from "../utils/cn";
import { formatYmdNumeric } from "../utils/dateTime";
import { notifyError, notifySuccess } from "../utils/notify";
import type { PaymentReturnOrigin } from "../utils/paymentReturn";
import { formatCents } from "../utils/plan";
import { buttonClasses } from "./buttonStyles";
import { Button } from "./Button";
import { CardRedirectModal } from "./CardRedirectModal";
import { Notice } from "./Notice";

export interface PaymentInstructionsProps {
  payment: PaymentDetailInfo;
  /** "Empresa mensal" (legenda abaixo do valor) */
  planLabel: string;
  /**
   * Cartão (components.md §18): onde a contratação começou — passo 5 do assistente (`signup`) ou
   * troca de plano (`plan`). Decide o destino da página `/pagamento/retorno`
   */
  origin?: PaymentReturnOrigin;
  /** Empresa da cobrança (registro de retorno do cartão) */
  companyId?: number | null;
  className?: string;
}

const LOCAL_DATE_TIME = /^(\d{4})-(\d{2})-(\d{2})T(\d{2}):(\d{2})/;

/** Validade do PIX (horário de Brasília, sem fuso) → data e hora sem conversão. */
const splitLocalDateTime = (value: string): { date: string; time: string } | null => {
  const match = LOCAL_DATE_TIME.exec(value);
  if (!match) return null;
  return { date: `${match[3]}/${match[2]}/${match[1]}`, time: `${match[4]}:${match[5]}` };
};

/** Código em fonte mono que quebra em qualquer ponto (nunca truncado). */
const CODE_BOX = "rounded-md bg-surface-2 px-3 py-2.5 font-mono text-body-sm break-all text-text [overflow-wrap:anywhere]";

/**
 * Instruções de pagamento (components.md §15.4): PIX (copia e cola antes do QR no celular; QR à
 * esquerda no computador), boleto (linha digitável + PDF) e cartão (§18.1: botão que abre o
 * `CardRedirectModal` e sai para a fatura do Asaas na mesma aba, com volta automática para
 * `/pagamento/retorno` — nenhum campo de cartão existe no Pontua, FR-023).
 */
export const PaymentInstructions = ({
  payment,
  planLabel,
  origin = "plan",
  companyId = null,
  className,
}: PaymentInstructionsProps) => {
  const { t } = useTranslation();
  const { isOnline } = useConnectivity();
  const codeRef = useRef<HTMLParagraphElement>(null);
  const [cardDialogOpen, setCardDialogOpen] = useState(false);
  const cardOfflineId = useId();
  const value = formatCents(payment.amountCents);

  /** Copia; sem área de transferência, seleciona o código para o usuário copiar. */
  const copy = async (text: string, success: string) => {
    try {
      if (!navigator.clipboard) throw new Error("clipboard");
      await navigator.clipboard.writeText(text);
      notifySuccess(success);
    } catch {
      notifyError(t("pagamento:instructions.copyFailed"));
      const element = codeRef.current;
      const selection = typeof window !== "undefined" ? window.getSelection() : null;
      if (element && selection) {
        const range = document.createRange();
        range.selectNodeContents(element);
        selection.removeAllRanges();
        selection.addRange(range);
      }
    }
  };

  // Espaço fora do `sr-only`: dentro dele seria descartado no nome acessível
  const newTab = (
    <>
      {" "}
      <span className="sr-only">{t("pagamento:instructions.newTab")}</span>
    </>
  );
  const amount = (caption: string, extra?: string) => (
    <div className={cn("flex flex-col", extra)}>
      <span className="text-title-lg font-[750] text-text tabular-nums">{value}</span>
      <span className="text-caption text-muted">{caption}</span>
    </div>
  );
  const dueCaption = t("pagamento:instructions.caption", { plan: planLabel, date: formatYmdNumeric(payment.dueDate) });

  let body: ReactNode;
  if (payment.method === "pix" && payment.pix) {
    const { pix } = payment;
    const expires = pix.expiresAt ? splitLocalDateTime(pix.expiresAt) : null;
    body = (
      <div className="flex flex-col gap-4 lg:grid lg:grid-cols-[264px_1fr] lg:gap-x-6">
        {amount(dueCaption, "order-1 lg:col-start-2 lg:row-start-1")}
        <Button
          fullWidth
          className="order-2 lg:col-start-2 lg:row-start-2 lg:w-auto lg:justify-self-start"
          icon={<Copy aria-hidden="true" className="size-5" />}
          onClick={() => void copy(pix.payload, t("pagamento:instructions.pixCopied"))}
        >
          {t("pagamento:instructions.pixCopy")}
        </Button>
        <div
          role="group"
          aria-labelledby={`pix-${payment.paymentId}`}
          className="order-3 flex flex-col gap-1.5 lg:col-start-2 lg:row-start-3"
        >
          <span id={`pix-${payment.paymentId}`} className="text-label text-text">
            {t("pagamento:instructions.pixCodeLabel")}
          </span>
          <p ref={codeRef} className={CODE_BOX}>
            {pix.payload}
          </p>
        </div>
        {pix.qrCodeImage && (
          <div className="order-4 flex flex-col items-center gap-2 lg:col-start-1 lg:row-span-4 lg:row-start-1 lg:items-start">
            <img
              src={pix.qrCodeImage}
              alt={t("pagamento:instructions.pixQrAlt", { value })}
              className="size-[232px] rounded-md border border-separator bg-white p-4 lg:size-[264px]"
            />
            <p className="text-center text-caption text-muted lg:hidden">{t("pagamento:instructions.pixQrHint")}</p>
          </div>
        )}
        {expires && (
          <p className="order-5 flex items-center gap-1.5 text-body-sm text-text tabular-nums lg:col-start-2 lg:row-start-4">
            <Clock aria-hidden="true" className="size-4 shrink-0 text-muted" />
            {t("pagamento:instructions.pixValidUntil", expires)}
          </p>
        )}
      </div>
    );
  } else if (payment.method === "boleto" && payment.boleto) {
    const { boleto } = payment;
    body = (
      <div className="flex flex-col gap-4">
        {amount(planLabel)}
        <div role="group" aria-labelledby={`boleto-${payment.paymentId}`} className="flex flex-col gap-1.5">
          <span id={`boleto-${payment.paymentId}`} className="text-label text-text">
            {t("pagamento:instructions.boletoLine")}
          </span>
          <p ref={codeRef} className={cn(CODE_BOX, "tabular-nums")}>
            {boleto.identificationField}
          </p>
        </div>
        <div className="flex flex-col gap-2 lg:flex-row">
          <Button
            fullWidth
            className="lg:w-auto"
            aria-label={t("pagamento:instructions.boletoCopyLabel")}
            icon={<Copy aria-hidden="true" className="size-5" />}
            onClick={() => void copy(boleto.identificationField, t("pagamento:instructions.boletoCopied"))}
          >
            {t("pagamento:instructions.boletoCopy")}
          </Button>
          {boleto.bankSlipUrl && (
            <a
              href={boleto.bankSlipUrl}
              target="_blank"
              rel="noopener noreferrer"
              className={buttonClasses({ variant: "secondary", fullWidth: true, className: "lg:w-auto" })}
            >
              <FileText aria-hidden="true" className="size-5" />
              {t("pagamento:instructions.boletoOpen")}
              <ExternalLink aria-hidden="true" className="size-4" />
              {newTab}
            </a>
          )}
        </div>
        <p className="flex items-center gap-1.5 text-body-sm text-text tabular-nums">
          <Calendar aria-hidden="true" className="size-4 shrink-0 text-muted" />
          {t("pagamento:instructions.boletoDue", { date: formatYmdNumeric(payment.dueDate) })}
        </p>
        <p className="text-caption text-muted">{t("pagamento:instructions.boletoHint")}</p>
      </div>
    );
  } else if (payment.method === "creditCard") {
    body = (
      <div className="flex flex-col gap-4">
        {amount(
          payment.billingPeriod === "yearly"
            ? t("pagamento:instructions.captionCardYearly", { plan: planLabel })
            : t("pagamento:instructions.captionCardMonthly", { plan: planLabel }),
        )}
        <Notice variant="info" icon={ShieldCheck} role={null}>
          <strong className="font-bold">{t("pagamento:instructions.cardNoticeStrong")}</strong>{" "}
          {t("pagamento:instructions.cardNoticeText")}
        </Notice>
        {payment.invoiceUrl && (
          <>
            <Button
              fullWidth
              aria-haspopup="dialog"
              aria-disabled={!isOnline || undefined}
              aria-describedby={!isOnline ? cardOfflineId : undefined}
              icon={<CreditCard aria-hidden="true" className="size-5" />}
              onClick={() => {
                if (isOnline) setCardDialogOpen(true);
              }}
            >
              {t("pagamento:instructions.cardPay")}
            </Button>
            {!isOnline && (
              <p id={cardOfflineId} className="text-caption text-muted">
                {t("comum:availableOnline")}
              </p>
            )}
            <CardRedirectModal
              open={cardDialogOpen}
              onOpenChange={setCardDialogOpen}
              payment={payment}
              planLabel={planLabel}
              origin={origin}
              companyId={companyId}
            />
          </>
        )}
        <p className="text-caption text-muted">{t("pagamento:instructions.cardHint")}</p>
      </div>
    );
  } else {
    // PIX/boleto sem instruções (o Asaas ainda não as devolveu): a fatura do Asaas também serve
    body = (
      <div className="flex flex-col gap-4">
        {amount(dueCaption)}
        {payment.invoiceUrl && (
          <a
            href={payment.invoiceUrl}
            target="_blank"
            rel="noopener noreferrer"
            className={buttonClasses({ variant: "primary", fullWidth: true })}
          >
            {t("pagamento:instructions.invoice")}
            <ExternalLink aria-hidden="true" className="size-4" />
            {newTab}
          </a>
        )}
      </div>
    );
  }

  return <div className={className}>{body}</div>;
};

export default PaymentInstructions;
