import { useId, useRef } from "react";
import { useTranslation } from "react-i18next";
import { Clock, Copy } from "lucide-react";
import "../i18n/pagamento";
import type { PaymentDetailInfo } from "../types/payment";
import { copyCode } from "../utils/clipboard";
import { cn } from "../utils/cn";
import { formatCents } from "../utils/plan";
import { Button } from "./Button";

export interface PixPanelProps {
  payment: PaymentDetailInfo;
  /** "Empresa mensal" (legenda abaixo do valor) */
  planLabel: string;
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
export const CODE_BOX =
  "rounded-md bg-surface-2 px-3 py-2.5 font-mono text-body-sm break-all text-text [overflow-wrap:anywhere]";

/**
 * PIX no próprio Pontua (components.md §19.6): no celular valor → "Copiar código PIX" → código →
 * QR → validade; a partir de 1024 px o QR fica à esquerda. Sem instruções ainda, só o valor.
 */
export const PixPanel = ({ payment, planLabel, className }: PixPanelProps) => {
  const { t } = useTranslation();
  const codeRef = useRef<HTMLParagraphElement>(null);
  const codeLabelId = useId();
  const value = formatCents(payment.amountCents);
  const { pix } = payment;
  const expires = pix?.expiresAt ? splitLocalDateTime(pix.expiresAt) : null;

  return (
    <div className={cn("flex flex-col gap-4 lg:grid lg:grid-cols-[264px_1fr] lg:gap-x-6", className)}>
      <div className="order-1 flex flex-col lg:col-start-2 lg:row-start-1">
        <span className="text-title-lg font-[750] text-text tabular-nums">{value}</span>
        <span className="text-caption text-muted">{planLabel}</span>
      </div>
      {pix && (
        <>
          <Button
            fullWidth
            className="order-2 lg:col-start-2 lg:row-start-2 lg:w-auto lg:justify-self-start"
            icon={<Copy aria-hidden="true" className="size-5" />}
            onClick={() =>
              void copyCode(pix.copyPaste, codeRef.current, t("pagamento:pix.copied"), t("pagamento:copyFailed"))
            }
          >
            {t("pagamento:pix.copy")}
          </Button>
          <div role="group" aria-labelledby={codeLabelId} className="order-3 flex flex-col gap-1.5 lg:col-start-2 lg:row-start-3">
            <span id={codeLabelId} className="text-label text-text">
              {t("pagamento:pix.codeLabel")}
            </span>
            <p ref={codeRef} className={CODE_BOX}>
              {pix.copyPaste}
            </p>
          </div>
          {pix.qrCodeImage && (
            <div className="order-4 flex flex-col items-center gap-2 lg:col-start-1 lg:row-span-4 lg:row-start-1 lg:items-start">
              <img
                src={pix.qrCodeImage}
                alt={t("pagamento:pix.qrAlt", { value })}
                className="size-[232px] rounded-md border border-separator bg-white p-4 lg:size-[264px]"
              />
              <p className="text-center text-caption text-muted lg:hidden">{t("pagamento:pix.qrHint")}</p>
            </div>
          )}
          {expires && (
            <p className="order-5 flex items-center gap-1.5 text-body-sm text-text tabular-nums lg:col-start-2 lg:row-start-4">
              <Clock aria-hidden="true" className="size-4 shrink-0 text-muted" />
              {t("pagamento:pix.validUntil", expires)}
            </p>
          )}
        </>
      )}
    </div>
  );
};

export default PixPanel;
