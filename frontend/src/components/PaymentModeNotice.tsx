import { useTranslation } from "react-i18next";
import { FlaskConical, TriangleAlert } from "lucide-react";
import "../i18n/pagamento";
import "../i18n/plano";
import type { PaymentMode } from "../types/plan";
import { Notice } from "./Notice";

export interface PaymentModeNoticeProps {
  mode: PaymentMode;
  /** Id do aviso (os botões de pagar apontam para ele com `aria-describedby` no modo `disabled`) */
  id?: string;
  /** Mostra o aviso do modo `disabled` (só no primeiro bloco de "Plano"; nos modais, nada) */
  showDisabled?: boolean;
  className?: string;
}

/** Id do aviso "Pagamento temporariamente indisponível." na página de plano (components.md §19.10). */
export const PAYMENT_DISABLED_NOTICE_ID = "pagamento-indisponivel";

/**
 * Aviso de ambiente de pagamento (components.md §13.1, §15.1 e §19.10, FR-021/FR-023): `sandbox`
 * → "Ambiente de testes: nenhuma cobrança real é feita."; `simulated` → "Pagamento simulado:
 * nenhuma cobrança é feita." (004); `disabled` → "Pagamento temporariamente indisponível. Tente de
 * novo mais tarde." (com `showDisabled`); `production` → nada. Informativo, permanente e não
 * dispensável (`role="note"`, não interrompe o leitor de tela).
 */
export const PaymentModeNotice = ({ mode, id, showDisabled = false, className }: PaymentModeNoticeProps) => {
  const { t } = useTranslation();
  if (mode === "production") return null;
  if (mode === "disabled") {
    if (!showDisabled) return null;
    return (
      <Notice id={id} variant="warning" icon={TriangleAlert} role="note" className={className}>
        <strong className="font-bold">{t("pagamento:mode.disabledStrong")}</strong> {t("pagamento:mode.disabledText")}
      </Notice>
    );
  }
  const [label, text] =
    mode === "sandbox"
      ? [t("pagamento:mode.sandboxLabel"), t("pagamento:mode.sandboxText")]
      : [t("plano:simulated.label"), t("plano:simulated.text")];
  return (
    <Notice id={id} variant="info" icon={FlaskConical} role="note" className={className}>
      <strong className="font-bold">{label}</strong> {text}
    </Notice>
  );
};

export default PaymentModeNotice;
