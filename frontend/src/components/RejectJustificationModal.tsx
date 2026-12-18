import { useState } from "react";
import { useTranslation } from "react-i18next";
import "../i18n/justificativa";
import { isApiError } from "../Services/apiClient";
import type { DayJustification } from "../types/justification";
import { formatYmdShort } from "../utils/dateTime";
import { JUSTIFICATION_CONFLICT_STATUS, JUSTIFICATION_NOTE_MAX_LENGTH } from "../utils/justification";
import { notifySuccess } from "../utils/notify";
import { ConfirmModal } from "./ConfirmModal";
import { TextArea } from "./TextArea";

export interface RejectJustificationModalProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  justification: DayJustification;
  memberName: string;
  /** `POST justifications/{id}/reject` (o contexto recarrega o painel e o contador) */
  reject: (justificationId: number, note: string) => Promise<unknown>;
  /** Toast de erro da tela (bloqueio, 409 "já decidido", rede) */
  onFailed: (err: unknown) => void;
}

/**
 * Recusar pedido de justificativa no painel de Aprovações (feature 012, components.md §22.5): motivo
 * opcional (até 500). Só com conexão (o botão "Recusar" fica desabilitado offline): carregado sob
 * demanda e fora do precache — importar por `LazyRejectJustificationModal`. Monte com `key` por
 * abertura para limpar o motivo.
 */
export const RejectJustificationModal = ({
  open,
  onOpenChange,
  justification,
  memberName,
  reject,
  onFailed,
}: RejectJustificationModalProps) => {
  const { t } = useTranslation();
  const [note, setNote] = useState("");

  const handleConfirm = async () => {
    try {
      await reject(justification.justificationId, note);
      notifySuccess(t("justificativa:toast.rejected"));
    } catch (err) {
      onFailed(err);
      // 409: a lista já foi atualizada; o modal fecha. Outros erros mantêm o modal aberto.
      if (!(isApiError(err) && err.status === JUSTIFICATION_CONFLICT_STATUS)) throw err;
    }
  };

  return (
    <ConfirmModal
      open={open}
      onOpenChange={onOpenChange}
      onConfirm={handleConfirm}
      title={t("justificativa:panel.rejectTitle")}
      description={t("justificativa:panel.rejectDescription", {
        name: memberName,
        type: t(`justificativa:types.${justification.type}`),
        date: formatYmdShort(justification.date),
      })}
      confirmLabel={t("justificativa:panel.rejectConfirm")}
      confirmLoadingLabel={t("justificativa:panel.rejecting")}
      variant="danger"
    >
      <TextArea
        label={t("aprovacoes:rejectReason")}
        optional
        placeholder={t("aprovacoes:rejectReasonPlaceholder")}
        help={t("aprovacoes:rejectReasonHelp", { name: memberName.split(" ")[0] })}
        value={note}
        maxLength={JUSTIFICATION_NOTE_MAX_LENGTH}
        showCounter
        onChange={(event) => setNote(event.target.value)}
      />
    </ConfirmModal>
  );
};

export default RejectJustificationModal;
