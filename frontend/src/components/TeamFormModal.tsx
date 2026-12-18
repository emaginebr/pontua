import { useRef, useState } from "react";
import type { FormEvent } from "react";
import { useTranslation } from "react-i18next";
import "../i18n/gestao";
import { Plus, Save } from "lucide-react";
import { useConnectivity } from "../hooks/useConnectivity";
import { useRole } from "../hooks/useRole";
import { isApiError, isPlanLimitError, toErrorMessage } from "../Services/apiClient";
import { Button } from "./Button";
import { PlanLimitError } from "./PlanLimitError";
import { Modal, ModalBody, ModalClose, ModalContent, ModalDescription, ModalFooter, ModalHeader, ModalTitle } from "./Modal";
import { Notice } from "./Notice";
import { TextField } from "./TextField";

/** Tamanho máximo do nome da equipe (validador do backend). */
export const TEAM_NAME_MAX_LENGTH = 80;

export interface TeamFormModalProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  /** `create` = "Nova equipe"; `rename` = "Renomear equipe" */
  mode: "create" | "rename";
  /** Nome atual (renomear) */
  initialName?: string;
  /** Grava o nome já sem espaços nas pontas; rejeitar com 409 mostra o erro no campo */
  onSubmit: (name: string) => Promise<void>;
}

/**
 * "Nova equipe" / "Renomear equipe" (components.md §12.11 `TeamFormModal`, mockup teams.html 2):
 * nome obrigatório até 80 caracteres com contador; nome repetido (409) aparece no próprio campo.
 */
export const TeamFormModal = ({ open, onOpenChange, mode, initialName = "", onSubmit }: TeamFormModalProps) => {
  const { t } = useTranslation();
  const { isOnline } = useConnectivity();
  const [name, setName] = useState(initialName);
  const [error, setError] = useState<string | null>(null);
  const [formError, setFormError] = useState<string | null>(null);
  /** Recusa por limite do plano (422 `plan_limit_teams`) */
  const [limitError, setLimitError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);
  const { isOwner } = useRole();
  const [trackedOpen, setTrackedOpen] = useState(open);
  const inputRef = useRef<HTMLInputElement>(null);

  // Cada abertura começa com o nome atual e sem erros
  if (trackedOpen !== open) {
    setTrackedOpen(open);
    if (open) {
      setName(initialName);
      setError(null);
      setFormError(null);
      setLimitError(null);
    }
  }

  const validate = (value: string): string | null => {
    const trimmed = value.trim();
    if (!trimmed) return t("equipes:form.errors.required");
    if (trimmed.length > TEAM_NAME_MAX_LENGTH) return t("equipes:form.errors.length", { max: TEAM_NAME_MAX_LENGTH });
    return null;
  };

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (saving) return;
    setFormError(null);
    setLimitError(null);
    const nextError = validate(name);
    setError(nextError);
    if (nextError) {
      inputRef.current?.focus();
      return;
    }
    setSaving(true);
    try {
      await onSubmit(name.trim());
      onOpenChange(false);
    } catch (err) {
      if (isPlanLimitError(err)) {
        // Corrida com outro cadastro: a recusa aparece em linha, acima do rodapé (components.md §13.10)
        setLimitError(err.mensagem);
      } else if (isApiError(err) && err.status === 409) {
        setError(t("equipes:form.errors.duplicate"));
        inputRef.current?.focus();
      } else if (isApiError(err) && err.erros.length > 0) {
        setError(err.erros[0]?.mensagem ?? toErrorMessage(err));
        inputRef.current?.focus();
      } else {
        setFormError(toErrorMessage(err));
      }
    } finally {
      setSaving(false);
    }
  };

  const length = name.trim().length;
  const offline = !isOnline;

  return (
    <Modal open={open} onOpenChange={(next) => (!saving || next ? onOpenChange(next) : undefined)}>
      <ModalContent
        onOpenAutoFocus={(event) => {
          event.preventDefault();
          inputRef.current?.focus();
        }}
      >
        <form noValidate onSubmit={(event) => void handleSubmit(event)}>
          <ModalHeader>
            <ModalTitle>{mode === "create" ? t("equipes:form.createTitle") : t("equipes:form.renameTitle")}</ModalTitle>
            <ModalDescription>
              {mode === "create" ? t("equipes:form.createDescription") : t("equipes:form.renameDescription")}
            </ModalDescription>
          </ModalHeader>
          <ModalBody>
            {formError && (
              <Notice variant="danger" role="alert">
                {formError}
              </Notice>
            )}
            <TextField
              ref={inputRef}
              label={t("equipes:form.name")}
              autoComplete="off"
              value={name}
              maxLength={TEAM_NAME_MAX_LENGTH + 20}
              onChange={(event) => {
                setName(event.target.value);
                setLimitError(null);
                if (error) setError(validate(event.target.value));
              }}
              error={error}
              readOnly={saving}
              help={
                <span className={length > TEAM_NAME_MAX_LENGTH ? "block text-right text-danger" : "block text-right"}>
                  <span aria-hidden="true">{t("comum:counter", { count: length, max: TEAM_NAME_MAX_LENGTH })}</span>
                  <span className="sr-only">{t("comum:counterLabel", { count: length, max: TEAM_NAME_MAX_LENGTH })}</span>
                </span>
              }
            />
            {offline && <p className="text-caption text-muted">{t("comum:availableOnline")}</p>}
            {limitError && <PlanLimitError message={limitError} canManage={isOwner} />}
          </ModalBody>
          <ModalFooter>
            <ModalClose asChild>
              <Button variant="secondary" disabled={saving}>
                {t("comum:cancel")}
              </Button>
            </ModalClose>
            <Button
              type="submit"
              loading={saving}
              loadingText={t("comum:saving")}
              disabled={offline}
              icon={
                mode === "create" ? <Plus aria-hidden="true" className="size-5" /> : <Save aria-hidden="true" className="size-5" />
              }
            >
              {mode === "create" ? t("equipes:form.create") : t("equipes:form.save")}
            </Button>
          </ModalFooter>
        </form>
      </ModalContent>
    </Modal>
  );
};

export default TeamFormModal;
