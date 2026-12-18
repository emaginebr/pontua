import { useEffect, useState } from "react";
import type { FormEvent } from "react";
import { useTranslation } from "react-i18next";
import "../i18n/gestao";
import { useCompany } from "../hooks/useCompany";
import { useMembers } from "../hooks/useMembers";
import { usePositions } from "../hooks/usePositions";
import { fieldErrorsOf, toErrorMessage } from "../Services/apiClient";
import type { MemberInfo } from "../types/member";
import { DEFAULT_TIME_ZONE, isValidYmd, todayInZone } from "../utils/dateTime";
import { notifyError, notifySuccess } from "../utils/notify";
import { Button } from "./Button";
import { Modal, ModalBody, ModalContent, ModalDescription, ModalFooter, ModalHeader, ModalTitle } from "./Modal";
import { NoActivePositionsHelp } from "./NoActivePositionsHelp";
import { Notice } from "./Notice";
import { Select } from "./Select";
import { TextField } from "./TextField";

/** Membro alvo da troca de cargo. */
export interface ChangePositionTarget {
  memberId: number;
  name: string;
  /** Cargo vigente hoje (pré-seleciona o campo) */
  positionId: number | null;
}

export interface ChangePositionModalProps {
  /** `null` = fechado */
  target: ChangePositionTarget | null;
  onClose: () => void;
  /** Chamado depois de trocar com sucesso (ex.: recarregar a equipe) */
  onChanged?: (member: MemberInfo) => void;
}

interface PositionErrors {
  positionId?: string;
  effectiveFrom?: string;
}

/**
 * Trocar cargo (`PUT .../members/{id}/position`, FR-014): novo cargo + data de vigência. Usado
 * pelo responsável e pelo gerente (no detalhe do membro e na gestão da equipe); o 403 do
 * servidor aparece no aviso do topo.
 */
export const ChangePositionModal = ({ target, onClose, onChanged }: ChangePositionModalProps) => {
  const { t } = useTranslation();
  const { activeCompany } = useCompany();
  const { changePosition } = useMembers();
  // Só cargos ativos (padrão `status=active`): arquivados não podem ser escolhidos
  const { positions, loaded, load: loadPositions, loading: positionsLoading } = usePositions();
  const today = todayInZone(activeCompany?.timeZone ?? DEFAULT_TIME_ZONE);
  const [positionValue, setPositionValue] = useState("");
  const [positionFrom, setPositionFrom] = useState(today);
  const [errors, setErrors] = useState<PositionErrors>({});
  const [formError, setFormError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);
  const open = target !== null;

  useEffect(() => {
    if (!target) return;
    setPositionValue(target.positionId !== null ? String(target.positionId) : "");
    setPositionFrom(today);
    setErrors({});
    setFormError(null);
    void loadPositions();
  }, [target, today, loadPositions]);

  const close = () => {
    if (!saving) onClose();
  };

  const firstName = (name: string): string => name.split(" ")[0] ?? name;

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (!target) return;
    const next: PositionErrors = {};
    if (!positionValue) next.positionId = t("membros:position.errors.position");
    if (!isValidYmd(positionFrom)) next.effectiveFrom = t("membros:position.errors.date");
    setErrors(next);
    setFormError(null);
    if (next.positionId || next.effectiveFrom) return;
    setSaving(true);
    try {
      const member = await changePosition(target.memberId, { positionId: Number(positionValue), effectiveFrom: positionFrom });
      notifySuccess(t("membros:position.saved", { name: firstName(target.name) }));
      onChanged?.(member);
      onClose();
    } catch (err) {
      const fields = fieldErrorsOf(err);
      const apiErrors: PositionErrors = { positionId: fields.positionid, effectiveFrom: fields.effectivefrom };
      setErrors(apiErrors);
      if (!apiErrors.positionId && !apiErrors.effectiveFrom) {
        const message = toErrorMessage(err);
        setFormError(message);
        notifyError(message);
      }
    } finally {
      setSaving(false);
    }
  };

  return (
    <Modal open={open} onOpenChange={(value) => (value ? undefined : close())}>
      <ModalContent>
        <ModalHeader>
          <ModalTitle>{t("membros:position.title", { name: target?.name ?? "" })}</ModalTitle>
          <ModalDescription>{t("membros:position.description")}</ModalDescription>
        </ModalHeader>
        <form noValidate onSubmit={(event) => void handleSubmit(event)}>
          <ModalBody>
            {formError && (
              <Notice variant="danger" role="alert">
                {formError}
              </Notice>
            )}
            <Select
              label={t("membros:position.new")}
              value={positionValue}
              onChange={(event) => setPositionValue(event.target.value)}
              error={errors.positionId}
              help={
                positionsLoading && positions.length === 0 ? (
                  t("comum:loading")
                ) : loaded.active && positions.length === 0 ? (
                  <NoActivePositionsHelp />
                ) : undefined
              }
            >
              <option value="">{t("convites:fields.positionPlaceholder")}</option>
              {positions.map((position) => (
                <option key={position.positionId} value={position.positionId}>
                  {position.recordsPunches === false
                    ? t("convites:fields.positionNoPunch", { position: position.name })
                    : position.name}
                </option>
              ))}
            </Select>
            <TextField
              label={t("membros:position.from")}
              type="date"
              value={positionFrom}
              help={t("membros:position.fromHelp")}
              onChange={(event) => setPositionFrom(event.target.value)}
              error={errors.effectiveFrom}
            />
          </ModalBody>
          <ModalFooter>
            <Button variant="secondary" onClick={close} disabled={saving}>
              {t("comum:cancel")}
            </Button>
            <Button type="submit" loading={saving} loadingText={t("comum:saving")}>
              {t("membros:position.save")}
            </Button>
          </ModalFooter>
        </form>
      </ModalContent>
    </Modal>
  );
};

export default ChangePositionModal;
