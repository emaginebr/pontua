import { useCallback, useEffect, useRef } from "react";
import { Trans, useTranslation } from "react-i18next";
import { ArrowLeftRight, Lock, ShieldCheck } from "lucide-react";
import type { LucideIcon } from "lucide-react";
import "../i18n/pagamento";
import type { PaymentDetailInfo } from "../types/payment";
import { assignExternalUrl } from "../utils/externalNavigation";
import { savePaymentReturn } from "../utils/paymentReturn";
import type { PaymentReturnOrigin } from "../utils/paymentReturn";
import { formatCents } from "../utils/plan";
import { ConfirmModal } from "./ConfirmModal";

export interface CardRedirectModalProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  /** Cobrança do cartão (usa `invoiceUrl`, `amountCents`, `paymentId`, plano e periodicidade) */
  payment: PaymentDetailInfo;
  /** "Empresa mensal" */
  planLabel: string;
  /** Onde a contratação começou: decide o destino da página de retorno */
  origin: PaymentReturnOrigin;
  /** Empresa da cobrança (gravada no registro de retorno) */
  companyId: number | null;
}

const ITEMS: ReadonlyArray<{ icon: LucideIcon; key: string }> = [
  { icon: ShieldCheck, key: "pagamento:cardRedirect.secure" },
  { icon: Lock, key: "pagamento:cardRedirect.privacy" },
  { icon: ArrowLeftRight, key: "pagamento:cardRedirect.comeBack" },
];

/**
 * Aviso antes de sair para a fatura do Asaas na mesma aba (components.md §18.2, WCAG 3.2.5):
 * `ConfirmModal` com foco inicial em "Ir para o pagamento seguro". Confirmar grava o registro de
 * retorno (§18.3), mostra "Abrindo o Asaas…" (fechamento desabilitado) e troca a página; a promise
 * do `onConfirm` não resolve. Voltando pelo "voltar" do navegador com a página restaurada do
 * bfcache (`pageshow` com `persisted`), o diálogo fecha e o carregando é limpo — o registro fica
 * até expirar. Sempre na camada de cima (`elevated`): no `PlanChangeModal` abre sobre a folha.
 */
export const CardRedirectModal = ({ open, onOpenChange, payment, planLabel, origin, companyId }: CardRedirectModalProps) => {
  const { t } = useTranslation();
  /** Rejeita a ação pendente (bfcache): o `ConfirmModal` sai do carregando */
  const abortRef = useRef<(() => void) | null>(null);

  useEffect(() => {
    const onPageShow = (event: PageTransitionEvent) => {
      if (!event.persisted || !abortRef.current) return;
      abortRef.current();
      abortRef.current = null;
      onOpenChange(false);
    };
    window.addEventListener("pageshow", onPageShow);
    return () => window.removeEventListener("pageshow", onPageShow);
  }, [onOpenChange]);

  const handleConfirm = useCallback((): Promise<void> => {
    const url = payment.invoiceUrl;
    if (!url) return Promise.resolve();
    if (companyId !== null) {
      savePaymentReturn({
        paymentId: payment.paymentId,
        companyId,
        origin,
        planCode: payment.plan,
        billingPeriod: payment.billingPeriod,
      });
    }
    return new Promise<void>((_resolve, reject) => {
      abortRef.current = () => reject(new Error("pageshow"));
      assignExternalUrl(url);
    });
  }, [payment, companyId, origin]);

  return (
    <ConfirmModal
      open={open}
      onOpenChange={onOpenChange}
      onConfirm={handleConfirm}
      elevated
      variant="primary"
      title={t("pagamento:cardRedirect.title")}
      description={
        <Trans
          t={t}
          i18nKey="pagamento:cardRedirect.description"
          values={{ value: formatCents(payment.amountCents), plan: planLabel }}
          components={{ strong: <strong className="font-bold text-text tabular-nums" /> }}
        />
      }
      confirmLabel={t("pagamento:cardRedirect.confirm")}
      confirmLoadingLabel={t("pagamento:cardRedirect.confirming")}
      cancelLabel={t("pagamento:cardRedirect.back")}
      confirmIcon={<Lock aria-hidden="true" className="size-5" />}
    >
      <ul className="flex list-none flex-col gap-3 rounded-md bg-surface-2 px-3.5 py-3">
        {ITEMS.map(({ icon: Icon, key }) => (
          <li key={key} className="grid grid-cols-[20px_1fr] items-start gap-2.5 text-body-sm text-text">
            <Icon aria-hidden="true" className="mt-0.5 size-5 text-primary" />
            <span>{t(key)}</span>
          </li>
        ))}
      </ul>
      <p className="text-caption text-muted">{t("pagamento:cardRedirect.giveUp")}</p>
    </ConfirmModal>
  );
};

export default CardRedirectModal;
