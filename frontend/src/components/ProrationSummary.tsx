import { useTranslation } from "react-i18next";
import { RefreshCw } from "lucide-react";
import "../i18n/pagamento";
import type { BillingPeriod, PlanPreviewInfo } from "../types/plan";
import { formatYmdNumeric } from "../utils/dateTime";
import { formatCents } from "../utils/plan";
import { Button } from "./Button";
import { LoadingState } from "./LoadingState";
import { Notice } from "./Notice";

export interface ProrationSummaryProps {
  /** Cotação (`GET plan/preview`); nula enquanto carrega ou depois de um erro */
  preview: PlanPreviewInfo | null;
  loading?: boolean;
  /** Erro da prévia ("Não foi possível calcular o valor…") com "Tentar de novo" */
  error?: string | null;
  onRetry?: () => void;
  /** Plano atual (linha do crédito) */
  currentPlanName: string;
  /** Plano de destino */
  targetPlanName: string;
  billingPeriod: BillingPeriod;
  /** Cobrança mínima (`payments.minimumChargeCents`) para a nota de mínimo aplicado */
  minimumChargeCents: number;
}

/** "−" (U+2212) + espaço inseparável, com "menos" para o leitor de tela (§19.1). */
const Minus = () => {
  const { t } = useTranslation();
  return (
    <>
      <span aria-hidden="true">{"− "}</span>
      <span className="sr-only">{t("pagamento:proration.minus")} </span>
    </>
  );
};

const ROW_LABEL = "font-semibold text-muted";
const ROW_VALUE = "text-right font-[650] text-text tabular-nums";

/**
 * Resumo com crédito proporcional (components.md §19.3, US7): plano, periodicidade, preço cheio,
 * crédito pelos dias não usados do plano atual (em `success`, com "−" e o rótulo — nunca só cor),
 * total agora e a próxima cobrança. Os valores vêm da prévia do servidor; o servidor recalcula na
 * contratação.
 */
export const ProrationSummary = ({
  preview,
  loading = false,
  error = null,
  onRetry,
  currentPlanName,
  targetPlanName,
  billingPeriod,
  minimumChargeCents,
}: ProrationSummaryProps) => {
  const { t } = useTranslation();

  if (!preview) {
    if (error && !loading) {
      // Compacto, dentro do passo (o título do modal continua o do passo)
      return (
        <Notice variant="danger" role="alert">
          <p>{t("pagamento:proration.error")}</p>
          {onRetry && (
            <Button
              variant="secondary"
              size="sm"
              className="mt-2"
              icon={<RefreshCw aria-hidden="true" className="size-4" />}
              onClick={onRetry}
            >
              {t("comum:retry")}
            </Button>
          )}
        </Notice>
      );
    }
    return (
      <div aria-busy="true">
        <LoadingState lines={5} label={t("pagamento:proration.loading")} />
      </div>
    );
  }

  const credit = preview.prorationCreditCents > 0;
  const periodHint = t(
    billingPeriod === "yearly" ? "pagamento:proration.whenYearly" : "pagamento:proration.whenMonthly",
  );

  return (
    <div className="flex flex-col gap-1.5">
      <dl
        aria-label={t("pagamento:proration.label")}
        className="grid grid-cols-[1fr_auto] gap-x-4 gap-y-2 rounded-md bg-surface-2 px-3.5 py-3 text-body-sm"
      >
        <dt className={ROW_LABEL}>{t("pagamento:proration.plan")}</dt>
        <dd className={ROW_VALUE}>{targetPlanName}</dd>
        <dt className={ROW_LABEL}>{t("pagamento:proration.period")}</dt>
        <dd className={ROW_VALUE}>{t(`plano:periods.${billingPeriod}`)}</dd>
        <dt className={ROW_LABEL}>{t("pagamento:proration.list")}</dt>
        <dd className={ROW_VALUE}>{formatCents(preview.listAmountCents)}</dd>
        {credit && (
          <>
            <dt className={ROW_LABEL}>
              {t("pagamento:proration.credit", { count: preview.prorationDays, plan: currentPlanName })}
            </dt>
            <dd className="text-right font-[650] text-success tabular-nums">
              <Minus />
              {formatCents(preview.prorationCreditCents)}
            </dd>
          </>
        )}
        <dt className="border-t border-separator pt-2 text-title-sm font-[750] text-text">{t("pagamento:proration.total")}</dt>
        <dd className="border-t border-separator pt-2 text-right text-title-sm font-[750] text-text tabular-nums">
          {formatCents(preview.totalAmountCents)}
        </dd>
        <dt className={ROW_LABEL}>{t("pagamento:proration.next")}</dt>
        <dd className={ROW_VALUE}>
          {formatCents(preview.nextChargeAmountCents)}
          {preview.nextChargeDate && (
            <span className="block text-caption font-normal text-muted">
              {t("pagamento:proration.nextDate", { date: formatYmdNumeric(preview.nextChargeDate) })}
            </span>
          )}
        </dd>
      </dl>
      {preview.minimumApplied && (
        <p className="text-caption text-muted tabular-nums">
          {t("pagamento:proration.minimum", { value: formatCents(minimumChargeCents) })}
        </p>
      )}
      <p className="text-caption text-muted">
        {credit ? `${t("pagamento:proration.hint")} ` : ""}
        {periodHint}
      </p>
    </div>
  );
};

export default ProrationSummary;
