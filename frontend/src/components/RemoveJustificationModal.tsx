import { useTranslation } from "react-i18next";
import "../i18n/justificativa";
import { isApiError, toErrorMessage } from "../Services/apiClient";
import type { DayJustification } from "../types/justification";
import { formatYmdShort } from "../utils/dateTime";
import { JUSTIFICATION_CONFLICT_STATUS } from "../utils/justification";
import { notifyError, notifySuccess, notifyWarning } from "../utils/notify";
import { ConfirmModal } from "./ConfirmModal";

export interface RemoveJustificationModalProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  /** Justificativa a cancelar/remover (mantida enquanto o modal fecha) */
  justification: DayJustification | null;
  /** `cancel` = o autor desiste do próprio pedido; `remove` = o responsável tira a justificativa */
  action: "cancel" | "remove";
  /** Nome do colaborador no texto de "Remover" */
  memberName: string;
  /** Chamada à API (`DELETE justifications/{id}`); a tela recarrega o período no contexto */
  remove: (justificationId: number) => Promise<unknown>;
  /** Depois da resposta (sucesso ou 409): a tela atualiza o que depende do servidor */
  onSettled?: () => void;
  /** Erro tratado pela tela (ex.: empresa bloqueada); `true` = não mostrar o toast padrão */
  handleError?: (err: unknown) => boolean;
}

/**
 * Confirmação de "Cancelar pedido" / "Remover justificativa" (feature 012, components.md §22.4), com
 * os toasts do resultado. Só funciona com conexão (os botões que a abrem ficam desabilitados offline):
 * carregada sob demanda e fora do precache — importar sempre por `LazyRemoveJustificationModal`.
 */
export const RemoveJustificationModal = ({
  open,
  onOpenChange,
  justification,
  action,
  memberName,
  remove,
  onSettled,
  handleError,
}: RemoveJustificationModalProps) => {
  const { t } = useTranslation();
  const cancelling = action === "cancel";
  const texts = cancelling ? "justificativa:cancelConfirm" : "justificativa:removeConfirm";

  const handleConfirm = async () => {
    if (!justification) return;
    try {
      await remove(justification.justificationId);
      onSettled?.();
      notifySuccess(t(cancelling ? "justificativa:toast.cancelled" : "justificativa:toast.removed"));
    } catch (err) {
      onSettled?.();
      if (handleError?.(err)) return;
      // 409: a justificativa já mudou; a lista já foi recarregada e o modal fecha
      if (isApiError(err) && err.status === JUSTIFICATION_CONFLICT_STATUS) {
        notifyWarning(t("justificativa:toast.changed"), t("justificativa:toast.changedText"));
        return;
      }
      notifyError(toErrorMessage(err));
      throw err;
    }
  };

  const params = justification
    ? { type: t(`justificativa:types.${justification.type}`), name: memberName, date: formatYmdShort(justification.date) }
    : null;

  return (
    <ConfirmModal
      open={open}
      onOpenChange={onOpenChange}
      onConfirm={handleConfirm}
      title={t(`${texts}.title`)}
      description={params ? t(`${texts}.description`, params) : undefined}
      confirmLabel={t(`${texts}.confirm`)}
      confirmLoadingLabel={t(cancelling ? "justificativa:cancelConfirm.cancelling" : "justificativa:removeConfirm.removing")}
      cancelLabel={t(`${texts}.keep`)}
      variant="danger"
    />
  );
};

export default RemoveJustificationModal;
