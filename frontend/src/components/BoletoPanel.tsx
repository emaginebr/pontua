import { useId, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { Calendar, Copy, Download } from "lucide-react";
import "../i18n/pagamento";
import { useConnectivity } from "../hooks/useConnectivity";
import type { PaymentDetailInfo } from "../types/payment";
import { copyCode } from "../utils/clipboard";
import { cn } from "../utils/cn";
import { formatYmdNumeric } from "../utils/dateTime";
import { formatCents } from "../utils/plan";
import { Button } from "./Button";
import { CODE_BOX } from "./PixPanel";

export interface BoletoPanelProps {
  payment: PaymentDetailInfo;
  /** "Empresa mensal" (legenda abaixo do valor) */
  planLabel: string;
  /** PDF do boleto pela API com o token (`useBilling().downloadBoleto`) */
  onDownload: (paymentId: number) => Promise<Blob>;
  className?: string;
}

/** Salva o PDF por uma URL temporária do blob (revogada logo depois); nada abre página externa. */
const saveBlob = (blob: Blob, fileName: string): void => {
  const url = URL.createObjectURL(blob);
  const link = document.createElement("a");
  link.href = url;
  link.download = fileName;
  document.body.appendChild(link);
  link.click();
  link.remove();
  setTimeout(() => URL.revokeObjectURL(url), 0);
};

/**
 * Boleto no próprio Pontua (components.md §19.7): linha digitável, "Copiar" e "Baixar boleto
 * (PDF)" baixado com o token (`fetch` → `Blob` → `a[download]`), vencimento e prazo de
 * compensação. Falha do download fica no próprio painel (`role="alert"`).
 */
export const BoletoPanel = ({ payment, planLabel, onDownload, className }: BoletoPanelProps) => {
  const { t } = useTranslation();
  const { isOnline } = useConnectivity();
  const codeRef = useRef<HTMLParagraphElement>(null);
  const lineLabelId = useId();
  const offlineId = useId();
  const [downloading, setDownloading] = useState(false);
  const [failed, setFailed] = useState(false);
  const { boleto } = payment;

  const download = async () => {
    if (downloading || !isOnline) return;
    setDownloading(true);
    setFailed(false);
    try {
      saveBlob(await onDownload(payment.paymentId), `boleto-${payment.paymentId}.pdf`);
    } catch {
      setFailed(true);
    } finally {
      setDownloading(false);
    }
  };

  return (
    <div className={cn("flex flex-col gap-4", className)}>
      <div className="flex flex-col">
        <span className="text-title-lg font-[750] text-text tabular-nums">{formatCents(payment.amountCents)}</span>
        <span className="text-caption text-muted">{planLabel}</span>
      </div>
      {boleto && (
        <>
          <div role="group" aria-labelledby={lineLabelId} className="flex flex-col gap-1.5">
            <span id={lineLabelId} className="text-label text-text">
              {t("pagamento:boleto.line")}
            </span>
            <p ref={codeRef} className={cn(CODE_BOX, "tabular-nums")}>
              {boleto.digitableLine}
            </p>
          </div>
          <div className="flex flex-col gap-2 lg:flex-row lg:items-start">
            <Button
              fullWidth
              className="lg:w-auto"
              aria-label={t("pagamento:boleto.copyLabel")}
              icon={<Copy aria-hidden="true" className="size-5" />}
              onClick={() =>
                void copyCode(boleto.digitableLine, codeRef.current, t("pagamento:boleto.copied"), t("pagamento:copyFailed"))
              }
            >
              {t("pagamento:boleto.copy")}
            </Button>
            {boleto.pdfUrl && (
              <div className="flex flex-col gap-1 lg:w-auto">
                <Button
                  variant="secondary"
                  fullWidth
                  className="lg:w-auto"
                  loading={downloading}
                  loadingText={t("pagamento:boleto.downloading")}
                  aria-disabled={!isOnline || undefined}
                  aria-describedby={!isOnline ? offlineId : undefined}
                  icon={<Download aria-hidden="true" className="size-5" />}
                  onClick={() => void download()}
                >
                  {t("pagamento:boleto.download")}
                </Button>
                {!isOnline && (
                  <p id={offlineId} className="text-caption text-muted">
                    {t("comum:availableOnline")}
                  </p>
                )}
              </div>
            )}
          </div>
          {failed && (
            <p role="alert" className="text-body-sm text-danger">
              {t("pagamento:boleto.downloadFailed")}
            </p>
          )}
        </>
      )}
      <p className="flex items-center gap-1.5 text-body-sm text-text tabular-nums">
        <Calendar aria-hidden="true" className="size-4 shrink-0 text-muted" />
        {t("pagamento:boleto.due", { date: formatYmdNumeric(payment.dueDate) })}
      </p>
      <p className="text-caption text-muted">{t("pagamento:boleto.hint")}</p>
    </div>
  );
};

export default BoletoPanel;
