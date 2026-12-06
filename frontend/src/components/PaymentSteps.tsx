import type { ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { Hourglass, RefreshCw } from "lucide-react";
import "../i18n/pagamento";
import type { PaymentPollingState } from "../hooks/usePaymentPolling";
import type { PaymentInfo, PaymentMethod } from "../types/payment";
import type { PaymentMode } from "../types/plan";
import { isInvalidPayment, shownPaymentOf } from "../utils/payment";
import type { PaymentReturnOrigin } from "../utils/paymentReturn";
import { formatCents } from "../utils/plan";
import { Button } from "./Button";
import { LoadingState } from "./LoadingState";
import { Notice } from "./Notice";
import { PaymentInstructions } from "./PaymentInstructions";
import { PaymentMethodPicker } from "./PaymentMethodPicker";
import { PaymentModeNotice } from "./PaymentModeNotice";

/**
 * Etapas da contratação com pagamento (components.md §15.3–§15.5), extraídas do
 * `PlanChangeModal` para serem usadas também no passo 5 do assistente de cadastro (feature 007,
 * §17.6, T019): forma de pagamento e instruções com a espera. Cada uso cuida do título, do
 * rodapé e da navegação entre as etapas.
 */

/** Erro da geração da cobrança, em linha acima do rodapé. */
export interface PaymentChangeError {
  message: string;
  detail?: string;
  /** O botão principal vira "Tentar de novo" */
  retry: boolean;
}

/** Recusa, serviço indisponível ou outro erro da geração da cobrança (`role="alert"`). */
export const PaymentChangeErrorNotice = ({ error }: { error: PaymentChangeError | null }) =>
  error ? (
    <Notice variant="danger" role="alert">
      <strong className="font-bold">{error.message}</strong>
      {error.detail && <> {error.detail}</>}
    </Notice>
  ) : null;

export interface PaymentMethodStepProps {
  /** Linha de resumo "{plano} · {valor}" (omitida quando o resumo já está no cabeçalho) */
  summary?: { planLabel: string; amountCents: number } | null;
  method: PaymentMethod;
  onMethodChange: (method: PaymentMethod) => void;
  /** Offline ou gerando a cobrança */
  disabled: boolean;
  mode: PaymentMode;
  error: PaymentChangeError | null;
}

/** Forma de pagamento (§15.3): resumo, `PaymentMethodPicker`, aviso do ambiente e erro. */
export const PaymentMethodStep = ({ summary, method, onMethodChange, disabled, mode, error }: PaymentMethodStepProps) => (
  <>
    {summary && (
      <p className="text-body-sm text-text">
        <strong className="font-bold">{summary.planLabel}</strong>
        {" · "}
        <span className="tabular-nums">{formatCents(summary.amountCents)}</span>
      </p>
    )}
    <PaymentMethodPicker value={method} onChange={onMethodChange} disabled={disabled} />
    <PaymentModeNotice mode={mode} />
    <PaymentChangeErrorNotice error={error} />
  </>
);

export interface PaymentWaitStepProps {
  /** Cobrança gerada (ou a pendente aberta por "Pagar") */
  payment: PaymentInfo | null;
  /** Leitura periódica da cobrança (`usePaymentPolling`, controlada por quem usa) */
  polling: PaymentPollingState;
  /** "{plano} {periodicidade}" das instruções */
  planLabel: string;
  /** Texto da caixa "Aguardando pagamento…" */
  waitText: ReactNode;
  mode: PaymentMode;
  /** "Gerar nova cobrança" quando a cobrança não vale mais (omitido = sem a ação) */
  onNewCharge?: () => void;
  /** Cartão (§18): origem da contratação, para a página `/pagamento/retorno` */
  origin: PaymentReturnOrigin;
  /** Empresa da cobrança (registro de retorno do cartão) */
  companyId: number | null;
}

/**
 * Instruções e espera (§15.4): PIX/boleto/cartão, erro de leitura com "Tentar de novo", cobrança
 * que não vale mais ou a caixa de espera (`role="status"`, um texto só — não anuncia a cada
 * consulta).
 */
export const PaymentWaitStep = ({
  payment,
  polling,
  planLabel,
  waitText,
  mode,
  onNewCharge,
  origin,
  companyId,
}: PaymentWaitStepProps) => {
  const { t } = useTranslation();
  const shownPayment = shownPaymentOf(polling.detail, payment);
  const invalid = polling.detail !== null && isInvalidPayment(polling.detail);
  return (
    <>
      {shownPayment ? (
        <PaymentInstructions payment={shownPayment} planLabel={planLabel} origin={origin} companyId={companyId} />
      ) : polling.error ? (
        <Notice variant="danger" role="alert">
          <p>{t("pagamento:instructions.loadError")}</p>
          <Button
            variant="secondary"
            size="sm"
            className="mt-2"
            icon={<RefreshCw aria-hidden="true" className="size-4" />}
            onClick={polling.refresh}
          >
            {t("comum:retry")}
          </Button>
        </Notice>
      ) : (
        <div aria-busy="true">
          <LoadingState lines={3} label={t("pagamento:instructions.loading")} />
        </div>
      )}

      {invalid ? (
        <Notice variant="danger" role="alert">
          <p>{t("pagamento:wait.invalid")}</p>
          {onNewCharge && (
            <Button variant="secondary" size="sm" className="mt-2" onClick={onNewCharge}>
              {t("pagamento:wait.newCharge")}
            </Button>
          )}
        </Notice>
      ) : (
        // Estado vivo: um texto só; não anuncia a cada consulta (o texto não muda)
        <div
          role="status"
          aria-live="polite"
          className="flex items-start gap-2.5 rounded-md bg-warning-soft px-3.5 py-3 text-body-sm text-text"
        >
          <Hourglass aria-hidden="true" className="mt-0.5 size-5 shrink-0 text-warning" />
          <p>
            <strong className="block font-bold">{t("pagamento:wait.title")}</strong>
            {waitText}
          </p>
        </div>
      )}
      <PaymentModeNotice mode={mode} />
    </>
  );
};
