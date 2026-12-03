import { useTranslation } from "react-i18next";
import { FlaskConical } from "lucide-react";
import { Notice } from "./Notice";

/**
 * Faixa "Pagamento simulado: nenhuma cobrança é feita." (components.md §13.1, FR-023): aviso
 * informativo, permanente e não dispensável (`role="note"`, não interrompe o leitor de tela).
 */
export const SimulatedPaymentNotice = ({ className }: { className?: string }) => {
  const { t } = useTranslation();
  return (
    <Notice variant="info" icon={FlaskConical} role="note" className={className}>
      <strong className="font-bold">{t("plano:simulated.label")}</strong> {t("plano:simulated.text")}
    </Notice>
  );
};

export default SimulatedPaymentNotice;
