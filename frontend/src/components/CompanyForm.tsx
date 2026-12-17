import { useEffect, useId, useRef, useState } from "react";
import type { FormEvent } from "react";
import { useTranslation } from "react-i18next";
import { Building2 } from "lucide-react";
import type { LucideIcon } from "lucide-react";
import { useCompany } from "../hooks/useCompany";
import { useConnectivity } from "../hooks/useConnectivity";
import { fieldErrorsOf, toErrorMessage } from "../Services/apiClient";
import type { CompanyInfo } from "../types/company";
import { BRAZIL_TIME_ZONES, DEFAULT_COMPANY_TIME_ZONE, timeZoneHelp } from "../utils/timeZones";
import { invalidFields } from "../utils/validation";
import type { FieldErrors } from "../utils/validation";
import { Button } from "./Button";
import { FormActionBar } from "./FormActionBar";
import { Notice } from "./Notice";
import { Select } from "./Select";
import { TextField } from "./TextField";

/** Limites de `POST /api/companies` (CompanyRules do backend). */
const COMPANY_NAME_MAX_LENGTH = 160;
const COMPANY_DOCUMENT_MAX_LENGTH = 20;

type CompanyField = "name" | "document" | "timeZone";
const FIELD_ORDER: readonly CompanyField[] = ["name", "document", "timeZone"];

export interface CompanyFormProps {
  /** Texto do botão ("Criar empresa", "Criar empresa e continuar") */
  submitLabel: string;
  /** Texto do botão durante o envio */
  submittingLabel: string;
  /** Empresa criada (já selecionada como ativa); erros lançados aqui aparecem no aviso do form */
  onCreated: (info: CompanyInfo) => void | Promise<void>;
  /** Ícone do aviso do responsável (padrão: o da variante `info`) */
  ownerNoteIcon?: LucideIcon;
  /** Envio em andamento (o cartão "Plano escolhido" desabilita as ações) */
  onBusyChange?: (busy: boolean) => void;
  /**
   * No celular, o botão de envio vai para a `FormActionBar` grudada no fim da tela (components.md
   * §21.5); ≥ 1024 px continua em linha. Só para telas fora do `AppShell` (sem BottomNav).
   */
  stickyActions?: boolean;
}

/**
 * Formulário de nova empresa (US3-1; compartilhado por `/companies/new` e pelo passo 3 do
 * assistente de cadastro, feature 007 T018): nome, documento opcional (só dígitos) e fuso do
 * Brasil (padrão `America/Sao_Paulo`). O criador vira responsável e a empresa é selecionada.
 */
export const CompanyForm = ({
  submitLabel,
  submittingLabel,
  onCreated,
  ownerNoteIcon,
  onBusyChange,
  stickyActions = false,
}: CompanyFormProps) => {
  const { t } = useTranslation();
  const { createCompany } = useCompany();
  const { isOnline } = useConnectivity();
  const offlineId = useId();
  const [name, setName] = useState("");
  const [document, setDocument] = useState("");
  const [timeZone, setTimeZone] = useState(DEFAULT_COMPANY_TIME_ZONE);
  const [errors, setErrors] = useState<FieldErrors<CompanyField>>({});
  const [formError, setFormError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);
  const refs = {
    name: useRef<HTMLInputElement>(null),
    document: useRef<HTMLInputElement>(null),
    timeZone: useRef<HTMLSelectElement>(null),
  };
  const formErrorRef = useRef<HTMLDivElement>(null);

  useEffect(() => {
    if (formError) formErrorRef.current?.focus();
  }, [formError]);

  useEffect(() => {
    onBusyChange?.(saving);
  }, [saving, onBusyChange]);

  const digits = document.replace(/\D/g, "");

  const validate = (): FieldErrors<CompanyField> => {
    const next: FieldErrors<CompanyField> = {};
    if (!name.trim()) next.name = t("empresa:new.errors.nameRequired");
    else if (name.trim().length > COMPANY_NAME_MAX_LENGTH)
      next.name = t("empresa:new.errors.nameLength", { max: COMPANY_NAME_MAX_LENGTH });
    if (document.trim() && (digits.length === 0 || digits.length > COMPANY_DOCUMENT_MAX_LENGTH))
      next.document = t("empresa:new.errors.document", { max: COMPANY_DOCUMENT_MAX_LENGTH });
    if (!timeZone) next.timeZone = t("empresa:new.errors.timeZone");
    return next;
  };

  const applyErrors = (next: FieldErrors<CompanyField>): boolean => {
    setErrors(next);
    const first = invalidFields(next, FIELD_ORDER)[0];
    if (first) refs[first].current?.focus();
    return first !== undefined;
  };

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    setFormError(null);
    if (applyErrors(validate())) return;
    setSaving(true);
    try {
      // `createCompany` já seleciona a empresa nova
      const info = await createCompany({ name: name.trim(), document: digits || null, timeZone });
      await onCreated(info);
    } catch (err) {
      const fields = fieldErrorsOf(err);
      const apiErrors: FieldErrors<CompanyField> = {
        name: fields.name,
        document: fields.document,
        timeZone: fields.timezone,
      };
      if (!applyErrors(apiErrors)) setFormError(toErrorMessage(err));
    } finally {
      setSaving(false);
    }
  };

  const errorCount = invalidFields(errors, FIELD_ORDER).length;

  const offlineNote = !isOnline ? t("comum:availableOnline") : undefined;
  const submitButton = (
    <Button
      type="submit"
      fullWidth
      loading={saving}
      loadingText={submittingLabel}
      disabled={!isOnline}
      aria-describedby={!isOnline ? offlineId : undefined}
      icon={<Building2 aria-hidden="true" className="size-5" />}
    >
      {submitLabel}
    </Button>
  );

  return (
    <>
      {formError && (
        <Notice ref={formErrorRef} variant="danger" role="alert" tabIndex={-1}>
          {formError}
        </Notice>
      )}
      <form noValidate onSubmit={(event) => void handleSubmit(event)} className="flex flex-col gap-4">
        {errorCount > 1 && <Notice variant="danger">{t("comum:formErrorsSummary", { count: errorCount })}</Notice>}
        <TextField
          ref={refs.name}
          label={t("empresa:new.name")}
          name="organization"
          autoComplete="organization"
          value={name}
          onChange={(event) => setName(event.target.value)}
          error={errors.name}
        />
        <TextField
          ref={refs.document}
          label={t("empresa:new.document")}
          optional
          inputMode="numeric"
          enterKeyHint="done"
          autoComplete="off"
          placeholder={t("empresa:new.documentPlaceholder")}
          help={t("empresa:new.documentHelp")}
          value={document}
          onChange={(event) => setDocument(event.target.value)}
          error={errors.document}
        />
        <Select
          ref={refs.timeZone}
          label={t("empresa:new.timeZone")}
          help={timeZoneHelp(t, timeZone)}
          value={timeZone}
          onChange={(event) => setTimeZone(event.target.value)}
          error={errors.timeZone}
        >
          {BRAZIL_TIME_ZONES.map((zone) => (
            <option key={zone.id} value={zone.id}>
              {t(`empresa:timeZones.${zone.key}.label`)}
            </option>
          ))}
        </Select>
        <Notice variant="info" icon={ownerNoteIcon}>
          {t("empresa:new.ownerNote")}
        </Notice>
        {stickyActions ? (
          <FormActionBar note={offlineNote} noteId={offlineId} className="mt-2">
            {submitButton}
          </FormActionBar>
        ) : (
          <>
            {submitButton}
            {!isOnline && (
              <p id={offlineId} className="text-caption text-muted">
                {offlineNote}
              </p>
            )}
          </>
        )}
      </form>
    </>
  );
};

export default CompanyForm;
