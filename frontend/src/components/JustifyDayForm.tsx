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
import { formatYmdShort } from "../utils/dateTime";
import { notifySuccess, notifyWarning } from "../utils/notify";
import {
  JUSTIFICATION_ICON,
  JUSTIFICATION_NOTE_MAX_LENGTH,
  JUSTIFICATION_TYPES,
  formatJustifiedDuration,
  partialRangeMinutes,
} from "../utils/justification";
import { Notice } from "./Notice";
import { SegmentedControl } from "./SegmentedControl";
import { TextArea } from "./TextArea";
import { TextField } from "./TextField";

/** `request` = pedido que aguarda aprovação; `direct` = registro já aprovado (responsável/dono). */
export type JustifyDayMode = "request" | "direct";

/** Abrangência (feature 013): o dia inteiro (padrão, comportamento da 012) ou um intervalo. */
export type JustifyDayScope = "whole" | "partial";

export interface JustifyDayInput {
  type: JustificationType;
  note: string | null;
  /** `"HH:mm"`; só enviados na parte do dia (ausentes = dia inteiro, contracts/api.md da 013) */
  startTime?: string;
  endTime?: string;
}

export interface JustifyDayFormProps {
  /** `id` do `<form>` (a ação primária fica fora dele, na `FormActionBar`, com `form={id}`) */
  id: string;
  mode: JustifyDayMode;
  /** Nome do colaborador em `direct` vindo de Pontos do colaborador; ausente no próprio histórico */
  memberName?: string;
  submit: (input: JustifyDayInput) => Promise<DayJustification>;
  /** 201: o toast de sucesso já saiu; a página refresca e volta à origem */
  onDone: (result: DayJustification) => void;
  /** 409: o aviso já saiu; a página refresca e volta à origem */
  onConflict: () => void;
  /** Envio em andamento (a página trava "Cancelar", o link de volta e a ação primária) */
  onSendingChange?: (sending: boolean) => void;
}

const CONFLICT_STATUS = 409;
const FORBIDDEN_STATUS = 403;
const INVALID_STATUS = 400;

interface FormError {
  message: string;
  icon: LucideIcon;
}

/**
 * Corpo do "Justificar dia" (feature 012, components.md §22.2/§23.3), sem moldura: `Notice` de
 * erro, tipo (Dispensa, Feriado, Justificativa médica) em rádios grandes, observação opcional (até
 * 500) e aviso do efeito. O modo muda só os textos. Usado pela `JustifyDayPage` (fora do precache,
 * com os textos `i18n/justificativa`).
 */
export const JustifyDayForm = ({
  id,
  mode,
  memberName,
  submit,
  onDone,
  onConflict,
  onSendingChange,
}: JustifyDayFormProps) => {
  const { t } = useTranslation();
  const { isOnline } = useConnectivity();
  const [type, setType] = useState<JustificationType | null>(null);
  const [note, setNote] = useState("");
  const [typeError, setTypeError] = useState(false);
  const [noteError, setNoteError] = useState<string | null>(null);
  const [scope, setScope] = useState<JustifyDayScope>("whole");
  const [startTime, setStartTime] = useState("");
  const [endTime, setEndTime] = useState("");
  const [startError, setStartError] = useState<string | null>(null);
  const [endError, setEndError] = useState<string | null>(null);
  const [formError, setFormError] = useState<FormError | null>(null);
  const [sending, setSending] = useState(false);
  const firstRadioRef = useRef<HTMLInputElement>(null);
  const startRef = useRef<HTMLInputElement>(null);
  const endRef = useRef<HTMLInputElement>(null);
  const noteRef = useRef<HTMLTextAreaElement>(null);
  const noticeRef = useRef<HTMLDivElement>(null);
  const mounted = useRef(true);

  useEffect(() => {
    mounted.current = true;
    return () => {
      mounted.current = false;
    };
  }, []);

  useEffect(() => {
    if (formError) noticeRef.current?.focus();
  }, [formError]);

  useEffect(() => {
    onSendingChange?.(sending);
  }, [sending, onSendingChange]);

  const direct = mode === "direct";
  const partial = scope === "partial";
  const typeErrorId = `${id}-type-error`;
  const scopeLabelId = `${id}-scope-label`;
  const partialHelpId = `${id}-partial-help`;
  const partialMinutes = partial ? partialRangeMinutes(startTime, endTime) : null;

  const showNetworkError = () => setFormError({ message: t("justificativa:modal.errorNetwork"), icon: CloudOff });

  /** Fim > início no cliente (research R-03); devolve `false` e foca o primeiro campo com erro. */
  const validateRange = (): boolean => {
    const nextStart = startTime === "" ? t("justificativa:modal.startRequired") : null;
    const nextEnd =
      endTime === ""
        ? t("justificativa:modal.endRequired")
        : nextStart === null && partialRangeMinutes(startTime, endTime) === null
          ? t("justificativa:modal.endAfterStart")
          : null;
    setStartError(nextStart);
    setEndError(nextEnd);
    if (nextStart) startRef.current?.focus();
    else if (nextEnd) endRef.current?.focus();
    return nextStart === null && nextEnd === null;
  };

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
    if (partial && !validateRange()) return;
    if (!isOnline) {
      showNetworkError();
      return;
    }
    const trimmed = note.trim();
    setSending(true);
    try {
      const input: JustifyDayInput = { type, note: trimmed === "" ? null : trimmed };
      if (partial) {
        input.startTime = startTime;
        input.endTime = endTime;
      }
      const result = await submit(input);
      const params = { type: t(`justificativa:types.${result.type}`), date: formatYmdShort(result.date) };
      if (result.status === "pending")
        notifySuccess(t("justificativa:toast.requested"), t("justificativa:toast.requestedText", params));
      else notifySuccess(t("justificativa:toast.justified"), t("justificativa:toast.justifiedText", params));
      onDone(result);
      return;
    } catch (err) {
      if (isApiError(err) && err.status === CONFLICT_STATUS) {
        notifyWarning(t("justificativa:toast.conflict"), t("justificativa:toast.conflictText"));
        onConflict();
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
        } else if (fields.starttime || fields.endtime) {
          // 400 do intervalo (contracts/api.md da 013; `fieldErrorsOf` normaliza o campo em minúsculas)
          setScope("partial");
          setStartError(fields.starttime ?? null);
          setEndError(fields.endtime ?? null);
          if (fields.starttime) startRef.current?.focus();
          else endRef.current?.focus();
        } else {
          setFormError({ message: err.mensagem || t("justificativa:modal.errorInvalid"), icon: CircleAlert });
        }
      } else if (isApiError(err) && err.status >= 500) {
        showNetworkError();
      } else {
        setFormError({ message: toErrorMessage(err), icon: CircleAlert });
      }
    } finally {
      // Sucesso/409 navegam para fora: o formulário pode já ter desmontado
      if (mounted.current) setSending(false);
    }
  };

  const noteHelp = !direct
    ? t("justificativa:modal.noteHelpRequest")
    : memberName
      ? t("justificativa:modal.noteHelpDirect", { name: memberName.split(" ")[0] ?? memberName })
      : undefined;

  return (
    <form
      id={id}
      noValidate
      aria-busy={sending || undefined}
      onSubmit={(event) => void handleSubmit(event)}
      className="flex flex-col gap-4"
    >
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
          const inputId = `${id}-type-${value}`;
          return (
            <label
              key={value}
              htmlFor={inputId}
              className={cn(
                "flex min-h-16 cursor-pointer items-start gap-3 rounded-control border px-3.5 py-3",
                "active:bg-pressed",
                checked ? "border-primary bg-primary-soft" : "border-border bg-surface",
                typeError && "border-danger",
                sending && "cursor-default",
              )}
            >
              <input
                ref={index === 0 ? firstRadioRef : undefined}
                id={inputId}
                type="radio"
                name={`${id}-type`}
                value={value}
                checked={checked}
                disabled={sending}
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
      <div className="flex flex-col gap-2">
        <p id={scopeLabelId} className="text-label text-text">
          {t("justificativa:modal.scopeLegend")}
        </p>
        <SegmentedControl<JustifyDayScope>
          labelledBy={scopeLabelId}
          value={scope}
          options={[
            { value: "whole", label: t("justificativa:modal.scopeWhole") },
            { value: "partial", label: t("justificativa:modal.scopePartial") },
          ]}
          onChange={(next) => {
            if (sending) return;
            setScope(next);
            setStartError(null);
            setEndError(null);
          }}
        />
      </div>
      {partial && (
        <div
          role="group"
          aria-label={t("justificativa:modal.scopePartial")}
          aria-describedby={partialHelpId}
          className="flex flex-col gap-2"
        >
          {/* Lado a lado quando cada campo tem ≥ 9rem; empilhados se não couberem (celular de 320 px) */}
          <div className="grid grid-cols-[repeat(auto-fit,minmax(9rem,1fr))] gap-3">
            <TextField
              ref={startRef}
              id={`${id}-start`}
              type="time"
              label={t("justificativa:modal.startTime")}
              value={startTime}
              readOnly={sending}
              error={startError}
              onChange={(event) => {
                setStartTime(event.target.value);
                setStartError(null);
              }}
            />
            <TextField
              ref={endRef}
              id={`${id}-end`}
              type="time"
              label={t("justificativa:modal.endTime")}
              value={endTime}
              readOnly={sending}
              error={endError}
              onChange={(event) => {
                setEndTime(event.target.value);
                setEndError(null);
              }}
            />
          </div>
          <p aria-live="polite" className="text-body-sm font-[550] text-text tabular-nums">
            {partialMinutes !== null &&
              t("justificativa:modal.partialDuration", { duration: formatJustifiedDuration(partialMinutes) })}
          </p>
          <p id={partialHelpId} className="text-caption text-muted">
            {t("justificativa:modal.partialHelp")}
          </p>
        </div>
      )}
      <TextArea
        ref={noteRef}
        id={`${id}-note`}
        label={t("justificativa:modal.note")}
        optional
        rows={3}
        value={note}
        maxLength={JUSTIFICATION_NOTE_MAX_LENGTH}
        showCounter
        readOnly={sending}
        enterKeyHint="done"
        placeholder={t("justificativa:modal.notePlaceholder")}
        help={noteHelp}
        error={noteError}
        onChange={(event) => setNote(event.target.value)}
      />
      <Notice variant="info">
        {direct ? (
          t(partial ? "justificativa:modal.infoPartialDirect" : "justificativa:modal.infoDirect")
        ) : (
          <Trans
            i18nKey={partial ? "justificativa:modal.infoPartialRequest" : "justificativa:modal.infoRequest"}
            components={{ strong: <strong className="font-bold" /> }}
          />
        )}
      </Notice>
    </form>
  );
};

export default JustifyDayForm;
