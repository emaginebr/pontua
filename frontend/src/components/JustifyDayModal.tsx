import { useEffect, useRef, useState } from "react";
import type { FormEvent } from "react";
import { Trans, useTranslation } from "react-i18next";
import { CircleAlert, CloudOff } from "lucide-react";
import type { LucideIcon } from "lucide-react";
import "../i18n/justificativa";
import { useConnectivity } from "../hooks/useConnectivity";
import { fieldErrorsOf, isApiError, toErrorMessage } from "../Services/apiClient";
import type { DayJustification, JustificationType } from "../types/justification";
import { cn } from "../utils/cn";
import { formatYmdLong, formatYmdShort } from "../utils/dateTime";
import { notifySuccess, notifyWarning } from "../utils/notify";
import { JUSTIFICATION_ICON, JUSTIFICATION_NOTE_MAX_LENGTH, JUSTIFICATION_TYPES } from "../utils/justification";
import { Button } from "./Button";
import { Modal, ModalBody, ModalContent, ModalDescription, ModalFooter, ModalHeader, ModalTitle } from "./Modal";
import { Notice } from "./Notice";
import { TextArea } from "./TextArea";

/** `request` = pedido que aguarda aprovação; `direct` = registro já aprovado (responsável/dono). */
export type JustifyDayMode = "request" | "direct";

export interface JustifyDayInput {
  type: JustificationType;
  note: string | null;
}

export interface JustifyDayModalProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  /** Dia a justificar (`yyyy-MM-dd`) */
  date: string;
  mode: JustifyDayMode;
  /** Nome do colaborador em `direct` vindo de Pontos do colaborador; ausente no próprio histórico */
  memberName?: string;
  submit: (input: JustifyDayInput) => Promise<DayJustification>;
  /** 201: a página recarrega o período (o toast de sucesso sai daqui, com os textos do chunk lazy) */
  onDone: (result: DayJustification) => void;
  /** 409: o modal fecha e avisa; a página recarrega */
  onConflict: () => void;
}

const CONFLICT_STATUS = 409;
const FORBIDDEN_STATUS = 403;
const INVALID_STATUS = 400;

interface FormError {
  message: string;
  icon: LucideIcon;
}

const lowerFirst = (text: string): string => text.charAt(0).toLocaleLowerCase("pt-BR") + text.slice(1);

/**
 * "Justificar dia" (feature 012, components.md §22.2, mockup justify-012.html): tipo (Dispensa,
 * Feriado, Justificativa médica) em rádios grandes, observação opcional (até 500) e aviso do efeito.
 * O modo muda só os textos. Carregado sob demanda e fora do precache — importar sempre por
 * `LazyJustifyDayModal` (`components/lazyModals.ts`).
 */
export const JustifyDayModal = ({
  open,
  onOpenChange,
  date,
  mode,
  memberName,
  submit,
  onDone,
  onConflict,
}: JustifyDayModalProps) => {
  const { t } = useTranslation();
  const { isOnline } = useConnectivity();
  const [type, setType] = useState<JustificationType | null>(null);
  const [note, setNote] = useState("");
  const [typeError, setTypeError] = useState(false);
  const [noteError, setNoteError] = useState<string | null>(null);
  const [formError, setFormError] = useState<FormError | null>(null);
  const [sending, setSending] = useState(false);
  const firstRadioRef = useRef<HTMLInputElement>(null);
  const noteRef = useRef<HTMLTextAreaElement>(null);
  const noticeRef = useRef<HTMLDivElement>(null);

  // Formulário limpo a cada abertura (o modal lazy continua montado entre aberturas)
  useEffect(() => {
    if (!open) return;
    setType(null);
    setNote("");
    setTypeError(false);
    setNoteError(null);
    setFormError(null);
    setSending(false);
  }, [open, date]);

  useEffect(() => {
    if (formError) noticeRef.current?.focus();
  }, [formError]);

  const direct = mode === "direct";
  const typeErrorId = "justify-type-error";

  const showNetworkError = () =>
    setFormError({ message: t("justificativa:modal.errorNetwork"), icon: CloudOff });

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (sending) return;
    setFormError(null);
    setNoteError(null);
    if (type === null) {
      setTypeError(true);
      firstRadioRef.current?.focus();
      return;
    }
    setTypeError(false);
    if (!isOnline) {
      showNetworkError();
      return;
    }
    const trimmed = note.trim();
    setSending(true);
    try {
      const result = await submit({ type, note: trimmed === "" ? null : trimmed });
      onDone(result);
      onOpenChange(false);
      const params = { type: t(`justificativa:types.${result.type}`), date: formatYmdShort(result.date) };
      if (result.status === "pending")
        notifySuccess(t("justificativa:toast.requested"), t("justificativa:toast.requestedText", params));
      else notifySuccess(t("justificativa:toast.justified"), t("justificativa:toast.justifiedText", params));
    } catch (err) {
      if (isApiError(err) && err.status === CONFLICT_STATUS) {
        onOpenChange(false);
        onConflict();
        notifyWarning(t("justificativa:toast.conflict"), t("justificativa:toast.conflictText"));
        return;
      }
      if (isApiError(err) && err.offline) {
        showNetworkError();
      } else if (isApiError(err) && err.status === FORBIDDEN_STATUS) {
        setFormError({ message: t("justificativa:modal.errorForbidden"), icon: CircleAlert });
      } else if (isApiError(err) && err.status === INVALID_STATUS) {
        const fields = fieldErrorsOf(err);
        if (fields.note) {
          setNoteError(fields.note);
          noteRef.current?.focus();
        } else if (fields.type) {
          setTypeError(true);
          firstRadioRef.current?.focus();
        } else {
          setFormError({ message: err.mensagem || t("justificativa:modal.errorInvalid"), icon: CircleAlert });
        }
      } else if (isApiError(err) && err.status >= 500) {
        showNetworkError();
      } else {
        setFormError({ message: toErrorMessage(err), icon: CircleAlert });
      }
    } finally {
      setSending(false);
    }
  };

  const description = !direct ? (
    t("justificativa:modal.descriptionRequest")
  ) : memberName ? (
    <Trans
      i18nKey="justificativa:modal.descriptionDirectMember"
      values={{ name: memberName }}
      components={{ strong: <strong className="font-bold text-text" /> }}
    />
  ) : (
    t("justificativa:modal.descriptionDirectSelf")
  );

  const noteHelp = !direct
    ? t("justificativa:modal.noteHelpRequest")
    : memberName
      ? t("justificativa:modal.noteHelpDirect", { name: memberName.split(" ")[0] ?? memberName })
      : undefined;

  return (
    <Modal open={open} onOpenChange={(next) => (sending ? undefined : onOpenChange(next))}>
      <ModalContent
        size="lg"
        closeDisabled={sending}
        onOpenAutoFocus={(event) => {
          event.preventDefault();
          firstRadioRef.current?.focus();
        }}
      >
        <ModalHeader>
          <ModalTitle>{t("justificativa:modal.title", { date: lowerFirst(formatYmdLong(date)) })}</ModalTitle>
          <ModalDescription>{description}</ModalDescription>
        </ModalHeader>
        <form noValidate onSubmit={(event) => void handleSubmit(event)}>
          <ModalBody>
            {formError && (
              <Notice ref={noticeRef} variant="danger" role="alert" icon={formError.icon} tabIndex={-1}>
                {formError.message}
              </Notice>
            )}
            <fieldset aria-describedby={typeError ? typeErrorId : undefined} className="flex flex-col gap-2">
              <legend className="mb-2 text-label text-text">{t("justificativa:modal.typeLegend")}</legend>
              {typeError && (
                <p id={typeErrorId} className="flex items-start gap-1.5 text-body-sm font-[550] text-danger">
                  <CircleAlert aria-hidden="true" className="mt-0.5 size-4 shrink-0" />
                  <span>{t("justificativa:modal.typeRequired")}</span>
                </p>
              )}
              {JUSTIFICATION_TYPES.map((value, index) => {
                const Icon = JUSTIFICATION_ICON[value];
                const checked = type === value;
                const inputId = `justify-type-${value}`;
                return (
                  <label
                    key={value}
                    htmlFor={inputId}
                    className={cn(
                      "flex min-h-16 cursor-pointer items-start gap-3 rounded-control border px-3.5 py-3",
                      "active:bg-pressed",
                      checked ? "border-primary bg-primary-soft" : "border-border bg-surface",
                      typeError && "border-danger",
                    )}
                  >
                    <input
                      ref={index === 0 ? firstRadioRef : undefined}
                      id={inputId}
                      type="radio"
                      name="justify-type"
                      value={value}
                      checked={checked}
                      onChange={() => {
                        setType(value);
                        setTypeError(false);
                      }}
                      aria-describedby={`${inputId}-hint`}
                      className="mt-0.5 size-5 shrink-0 accent-primary"
                    />
                    <span
                      aria-hidden="true"
                      className={cn(
                        "flex size-9 shrink-0 items-center justify-center rounded-full text-primary",
                        checked ? "bg-surface" : "bg-surface-2",
                      )}
                    >
                      <Icon className="size-5" />
                    </span>
                    <span className="flex min-w-0 flex-col">
                      <span className="text-body font-[650] text-text">{t(`justificativa:types.${value}`)}</span>
                      <span id={`${inputId}-hint`} className="text-caption text-muted">
                        {t(`justificativa:typeHints.${value}`)}
                      </span>
                    </span>
                  </label>
                );
              })}
            </fieldset>
            <TextArea
              ref={noteRef}
              label={t("justificativa:modal.note")}
              optional
              rows={3}
              value={note}
              maxLength={JUSTIFICATION_NOTE_MAX_LENGTH}
              showCounter
              placeholder={t("justificativa:modal.notePlaceholder")}
              help={noteHelp}
              error={noteError}
              onChange={(event) => setNote(event.target.value)}
            />
            <Notice variant="info">
              {direct ? (
                t("justificativa:modal.infoDirect")
              ) : (
                <Trans i18nKey="justificativa:modal.infoRequest" components={{ strong: <strong className="font-bold" /> }} />
              )}
            </Notice>
          </ModalBody>
          <ModalFooter>
            <Button variant="secondary" onClick={() => onOpenChange(false)} disabled={sending}>
              {t("comum:cancel")}
            </Button>
            <Button
              type="submit"
              loading={sending}
              loadingText={direct ? t("justificativa:modal.submittingDirect") : t("justificativa:modal.submittingRequest")}
            >
              {direct ? t("justificativa:modal.submitDirect") : t("justificativa:modal.submitRequest")}
            </Button>
          </ModalFooter>
        </form>
      </ModalContent>
    </Modal>
  );
};

export default JustifyDayModal;
