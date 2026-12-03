import { useTranslation } from "react-i18next";
import { FlaskConical } from "lucide-react";
import "../i18n/pagamento";
import type { PaymentMode } from "../types/plan";
import { Notice } from "./Notice";

export interface PaymentModeNoticeProps {
  mode: PaymentMode;
  className?: string;
}

/**
 * Aviso de ambiente de pagamento (components.md §13.1 e §15.1, FR-021/FR-023): `sandbox` →
 * "Ambiente de testes: nenhuma cobrança real é feita."; `simulated` → "Pagamento simulado:
 * nenhuma cobrança é feita." (004); `production` → nada. Informativo, permanente e não
 * dispensável (`role="note"`, não interrompe o leitor de tela).
 */
export const PaymentModeNotice = ({ mode, className }: PaymentModeNoticeProps) => {
  const { t } = useTranslation();
  if (mode === "production") return null;
  const [label, text] =
    mode === "sandbox"
      ? [t("pagamento:mode.sandboxLabel"), t("pagamento:mode.sandboxText")]
      : [t("plano:simulated.label"), t("plano:simulated.text")];
  return (
    <Notice variant="info" icon={FlaskConical} role="note" className={className}>
      <strong className="font-bold">{label}</strong> {text}
    </Notice>
  );
};

export default PaymentModeNotice;
