import { useId, useRef, useState } from "react";
import type { FormEvent, ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { Lock } from "lucide-react";
import "../i18n/pagamento";
import { useBilling } from "../hooks/useBilling";
import { useConnectivity } from "../hooks/useConnectivity";
import { fieldErrorsOf, isPaymentUnavailableError, toErrorMessage } from "../Services/apiClient";
import type { BillingProfileInfo, BillingProfileInsertInfo } from "../types/billing";
import { CNPJ_LENGTH, CPF_LENGTH, documentDigits, formatCpfCnpj, isValidCpfCnpj } from "../utils/cpfCnpj";
import { invalidFields, isValidEmail } from "../utils/validation";
import type { FieldErrors } from "../utils/validation";
import { Notice } from "./Notice";
import { TextField } from "./TextField";

type Field = "name" | "cpfCnpj" | "email";
const FIELD_ORDER: readonly Field[] = ["name", "cpfCnpj", "email"];
const NAME_MIN = 2;
const NAME_MAX = 120;
const EMAIL_MAX = 260;

/** Estado repassado ao rodapé (botões ficam com quem usa o formulário). */
export interface BillingProfileFormState {
  /** Enviando (botão "Salvando…") */
  busy: boolean;
  /** Última tentativa falhou por serviço de pagamento indisponível (botão "Tentar de novo") */
  failed: boolean;
  /** Sem conexão (botão `aria-disabled` + "Disponível com conexão") */
  offline: boolean;
}

export interface BillingProfileFormProps {
  /** Perfil atual (edição): nome e e-mail preenchidos; o documento fica vazio e opcional */
  initial?: BillingProfileInfo | null;
  /** E-mail do responsável (pré-preenche o e-mail de cobrança na criação) */
  defaultEmail?: string;
  onSaved: (profile: BillingProfileInfo) => void;
  /** Aviso acima dos campos (ex.: "Informe os dados de cobrança antes de contratar.") */
  notice?: ReactNode;
  /** Rodapé dentro do `<form>` — o botão de envio usa `type="submit"` */
  footer: (state: BillingProfileFormState) => ReactNode;
  className?: string;
}

/**
 * Dados de cobrança (components.md §15.2, FR-001): nome ou razão social, CPF/CNPJ com máscara pela
 * quantidade de dígitos e dígitos verificadores, e-mail de cobrança. Erros por campo (também os
 * 400 da API, inclusive o `payer_invalid` do cadastro de pagador); 503 `payment_unavailable` em linha. Na edição o
 * documento não volta da API (só mascarado): vazio mantém o atual (contrato da 005).
 */
export const BillingProfileForm = ({ initial, defaultEmail = "", onSaved, notice, footer, className }: BillingProfileFormProps) => {
  const { t } = useTranslation();
  const { saveProfile } = useBilling();
  const { isOnline } = useConnectivity();
  const editing = Boolean(initial);
  const [name, setName] = useState(initial?.name ?? "");
  const [document, setDocument] = useState("");
  const [email, setEmail] = useState(initial?.email ?? defaultEmail);
  const [errors, setErrors] = useState<FieldErrors<Field>>({});
  const [formError, setFormError] = useState<string | null>(null);
  const [failed, setFailed] = useState(false);
  const [busy, setBusy] = useState(false);
  const refs = useRef<Partial<Record<Field, HTMLInputElement | null>>>({});
  const formId = useId();
  const offline = !isOnline;

  const digits = documentDigits(document);

  const validateDocument = (value: string): string | undefined => {
    const onlyDigits = documentDigits(value);
    if (onlyDigits.length === 0) return editing ? undefined : t("pagamento:profile.errors.documentRequired");
    return isValidCpfCnpj(onlyDigits) ? undefined : t("pagamento:profile.errors.documentInvalid");
  };

  const validate = (): FieldErrors<Field> => {
    const next: FieldErrors<Field> = {};
    const trimmed = name.trim();
    if (!trimmed) next.name = t("pagamento:profile.errors.nameRequired");
    else if (trimmed.length < NAME_MIN || trimmed.length > NAME_MAX) next.name = t("pagamento:profile.errors.nameLength");
    const documentError = validateDocument(document);
    if (documentError) next.cpfCnpj = documentError;
    if (!isValidEmail(email) || email.trim().length > EMAIL_MAX) next.email = t("pagamento:profile.errors.emailInvalid");
    return next;
  };

  const focusFirst = (found: FieldErrors<Field>) => {
    const first = invalidFields(found, FIELD_ORDER)[0];
    if (first) refs.current[first]?.focus();
  };

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (busy || offline) return;
    const found = validate();
    setErrors(found);
    setFormError(null);
    if (invalidFields(found, FIELD_ORDER).length > 0) {
      focusFirst(found);
      return;
    }
    const data: BillingProfileInsertInfo = {
      name: name.trim(),
      email: email.trim(),
      ...(digits.length > 0 ? { cpfCnpj: digits } : {}),
    };
    setBusy(true);
    try {
      const saved = await saveProfile(data);
      setFailed(false);
      onSaved(saved);
    } catch (err) {
      const byField = fieldErrorsOf(err);
      const apiErrors: FieldErrors<Field> = {
        ...(byField.name ? { name: byField.name } : {}),
        ...(byField.cpfcnpj ? { cpfCnpj: byField.cpfcnpj } : {}),
        ...(byField.email ? { email: byField.email } : {}),
      };
      setFailed(isPaymentUnavailableError(err));
      if (invalidFields(apiErrors, FIELD_ORDER).length > 0) {
        setErrors(apiErrors);
        focusFirst(apiErrors);
      } else {
        setFormError(toErrorMessage(err));
      }
    } finally {
      setBusy(false);
    }
  };

  const documentHelp = editing && digits.length === 0
    ? t("pagamento:profile.documentHelpCurrent", { masked: initial?.cpfCnpjMasked ?? "" })
    : digits.length === CPF_LENGTH
      ? t("pagamento:profile.documentHelpCpf")
      : digits.length === CNPJ_LENGTH
        ? t("pagamento:profile.documentHelpCnpj")
        : t("pagamento:profile.documentHelpEmpty");

  return (
    <form
      id={formId}
      noValidate
      aria-busy={busy || undefined}
      onSubmit={(event) => void handleSubmit(event)}
      className={className ?? "flex flex-col gap-4"}
    >
      {notice}
      <TextField
        ref={(element) => {
          refs.current.name = element;
        }}
        label={t("pagamento:profile.name")}
        autoComplete="name"
        maxLength={NAME_MAX}
        value={name}
        readOnly={busy}
        error={errors.name}
        help={t("pagamento:profile.nameHelp")}
        onChange={(event) => setName(event.target.value)}
      />
      <TextField
        ref={(element) => {
          refs.current.cpfCnpj = element;
        }}
        label={t("pagamento:profile.document")}
        optional={editing}
        inputMode="numeric"
        autoComplete="off"
        className="tabular-nums"
        value={document}
        readOnly={busy}
        error={errors.cpfCnpj}
        help={documentHelp}
        onChange={(event) => {
          setDocument(formatCpfCnpj(event.target.value));
          if (errors.cpfCnpj) setErrors((previous) => ({ ...previous, cpfCnpj: undefined }));
        }}
        onBlur={() => {
          const documentError = documentDigits(document).length > 0 ? validateDocument(document) : undefined;
          setErrors((previous) => ({ ...previous, cpfCnpj: documentError }));
        }}
      />
      <TextField
        ref={(element) => {
          refs.current.email = element;
        }}
        label={t("pagamento:profile.email")}
        type="email"
        autoComplete="email"
        maxLength={EMAIL_MAX}
        value={email}
        readOnly={busy}
        error={errors.email}
        help={t("pagamento:profile.emailHelp")}
        onChange={(event) => setEmail(event.target.value)}
      />
      <p className="flex items-start gap-1.5 text-caption text-muted">
        <Lock aria-hidden="true" className="mt-px size-4 shrink-0" />
        <span>{t("pagamento:profile.privacy")}</span>
      </p>
      {formError && (
        <Notice variant="danger" role="alert">
          {formError}
        </Notice>
      )}
      {footer({ busy, failed, offline })}
    </form>
  );
};

export default BillingProfileForm;
