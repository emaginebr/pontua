import type { ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { Clock, Hourglass, Info, RefreshCw } from "lucide-react";
import "../i18n/pagamento";
import type { PaymentStatusState } from "../hooks/usePaymentStatus";
import type { CardInfo, PaymentDetailInfo, PaymentInfo, PaymentMethod } from "../types/payment";
import type { PaymentMode } from "../types/plan";
import { isInvalidPayment, shownPaymentOf } from "../utils/payment";
import { formatCents } from "../utils/plan";
import { BoletoPanel } from "./BoletoPanel";
import { Button } from "./Button";
import { CardName } from "./CardName";
import { LoadingState } from "./LoadingState";
import { Notice } from "./Notice";
import { PaymentMethodPicker } from "./PaymentMethodPicker";
import { PaymentModeNotice } from "./PaymentModeNotice";
import { PixPanel } from "./PixPanel";

/**
 * Etapas da contratação com pagamento (components.md §15.3–§15.5 e §19), usadas no
 * `PlanChangeModal` e no passo 5 do assistente de cadastro: forma de pagamento e instruções com a
 * espera. Cada uso cuida do título, do rodapé e da navegação entre as etapas. O cartão de crédito
 * tem o próprio passo (`CreditCardForm`).
 */

/** Erro da geração da cobrança (PIX/boleto), em linha acima do rodapé. */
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
  /** Meios oferecidos (`overview.payments.methods`) */
  methods?: readonly PaymentMethod[];
  /** Offline ou gerando a cobrança */
  disabled: boolean;
  mode: PaymentMode;
  error: PaymentChangeError | null;
  /** Cartão salvo da empresa (descrição do cartão no seletor) */
  savedCard?: CardInfo | null;
  /**
   * Pagamento desligado (`paymentMode = disabled` ou `payments.enabled = false`): seletor
   * desabilitado com o aviso; quem usa deixa "Continuar para pagamento" `aria-disabled` apontando
   * para `METHOD_UNAVAILABLE_NOTICE_ID`. Padrão: calculado de `mode`
   */
  unavailable?: boolean;
}

/** Forma de pagamento (§15.3/§19.10): resumo, `PaymentMethodPicker`, aviso do ambiente e erro. */
export const PaymentMethodStep = ({
  summary,
  method,
  onMethodChange,
  methods,
  disabled,
  mode,
  error,
  savedCard = null,
  unavailable = mode === "disabled",
}: PaymentMethodStepProps) => (
  <>
    {summary && (
      <p className="text-body-sm text-text">
        <strong className="font-bold">{summary.planLabel}</strong>
        {" · "}
        <span className="tabular-nums">{formatCents(summary.amountCents)}</span>
      </p>
    )}
    <PaymentMethodPicker
      value={method}
      onChange={onMethodChange}
      methods={methods}
      disabled={disabled}
      unavailable={unavailable}
      savedCard={savedCard}
    />
    <PaymentModeNotice mode={mode} />
    <PaymentChangeErrorNotice error={error} />
  </>
);

/** Cartão em análise (§19.8): valor e "Empresa mensal · Visa •••• 4242". */
const CardPaymentSummary = ({ payment, planLabel }: { payment: PaymentInfo; planLabel: string }) => (
  <div className="flex flex-col">
    <span className="text-title-lg font-[750] text-text tabular-nums">{formatCents(payment.amountCents)}</span>
    <span className="text-caption text-muted">
      {planLabel}
      {payment.card && (
        <>
          {" · "}
          <CardName card={payment.card} />
        </>
      )}
    </span>
  </div>
);

export interface PaymentWaitStepProps {
  /** Cobrança gerada (ou a pendente aberta por "Pagar") */
  payment: PaymentInfo | null;
  /** Leitura periódica da cobrança (`usePaymentStatus`, controlada por quem usa) */
  status: PaymentStatusState;
  /** "{plano} {periodicidade}" das instruções */
  planLabel: string;
  /** Texto da caixa "Aguardando pagamento…" (PIX/boleto) */
  waitText: ReactNode;
  mode: PaymentMode;
  /** PDF do boleto com o token (`useBilling().downloadBoleto`) */
  onDownloadBoleto: (paymentId: number) => Promise<Blob>;
  /** "Gerar nova cobrança" quando a cobrança não vale mais (omitido = sem a ação) */
  onNewCharge?: () => void;
  /** 409 `payment_pending`: a cobrança mostrada é a que já estava aguardando */
  pendingExists?: boolean;
}

/**
 * Instruções e espera (§19.6–§19.8): PIX/boleto no próprio Pontua ou o cartão em análise, erro de
 * leitura com "Tentar de novo", cobrança que não vale mais, a caixa de espera (`role="status"`, um
 * texto só — não anuncia a cada consulta) e, depois de 30 min, "Verificar de novo".
 */
export const PaymentWaitStep = ({
  payment,
  status,
  planLabel,
  waitText,
  mode,
  onDownloadBoleto,
  onNewCharge,
  pendingExists = false,
}: PaymentWaitStepProps) => {
  const { t } = useTranslation();
  const shownPayment: PaymentDetailInfo | null = shownPaymentOf(status.detail, payment);
  const invalid = status.detail !== null && isInvalidPayment(status.detail);
  const review = (shownPayment ?? payment)?.method === "creditCard";

  let instructions: ReactNode;
  if (shownPayment) {
    instructions =
      shownPayment.method === "pix" ? (
        <PixPanel payment={shownPayment} planLabel={planLabel} />
      ) : shownPayment.method === "boleto" ? (
        <BoletoPanel payment={shownPayment} planLabel={planLabel} onDownload={onDownloadBoleto} />
      ) : (
        <CardPaymentSummary payment={shownPayment} planLabel={planLabel} />
      );
  } else if (status.error) {
    instructions = (
      <Notice variant="danger" role="alert">
        <p>{t("pagamento:instructions.loadError")}</p>
        <Button
          variant="secondary"
          size="sm"
          className="mt-2"
          icon={<RefreshCw aria-hidden="true" className="size-4" />}
          onClick={status.refresh}
        >
          {t("comum:retry")}
        </Button>
      </Notice>
    );
  } else {
    instructions = (
      <div aria-busy="true">
        <LoadingState lines={3} label={t("pagamento:instructions.loading")} />
      </div>
    );
  }

  let waitBox: ReactNode;
  if (invalid) {
    waitBox = (
      <Notice variant="danger" role="alert">
        <p>{t("pagamento:wait.invalid")}</p>
        {onNewCharge && (
          <Button variant="secondary" size="sm" className="mt-2" onClick={onNewCharge}>
            {t("pagamento:wait.newCharge")}
          </Button>
        )}
      </Notice>
    );
  } else if (status.expired) {
    // 30 min sem confirmação: as consultas param; o plano muda sozinho quando compensar
    waitBox = (
      <div role="status" className="flex items-start gap-2.5 rounded-md bg-surface-2 px-3.5 py-3 text-body-sm text-text">
        <Clock aria-hidden="true" className="mt-0.5 size-5 shrink-0 text-muted" />
        <div className="flex flex-col items-start gap-2">
          <p>
            <strong className="block font-bold">{t("pagamento:wait.expiredTitle")}</strong>
            {t("pagamento:wait.expiredText")}
          </p>
          <Button variant="secondary" size="sm" icon={<RefreshCw aria-hidden="true" className="size-4" />} onClick={status.refresh}>
            {t("pagamento:wait.checkAgain")}
          </Button>
        </div>
      </div>
    );
  } else {
    // Estado vivo: um texto só; não anuncia a cada consulta (o texto não muda)
    waitBox = (
      <div
        role="status"
        aria-live="polite"
        className="flex items-start gap-2.5 rounded-md bg-warning-soft px-3.5 py-3 text-body-sm text-text"
      >
        <Hourglass aria-hidden="true" className="mt-0.5 size-5 shrink-0 text-warning" />
        <p>
          <strong className="block font-bold">{review ? t("pagamento:wait.reviewTitle") : t("pagamento:wait.title")}</strong>
          {review ? t("pagamento:wait.reviewText") : waitText}
        </p>
      </div>
    );
  }

  return (
    <>
      {pendingExists && (
        <Notice variant="info" icon={Info}>
          {t("pagamento:wait.pendingExists")}
        </Notice>
      )}
      {instructions}
      {waitBox}
      <PaymentModeNotice mode={mode} />
    </>
  );
};
