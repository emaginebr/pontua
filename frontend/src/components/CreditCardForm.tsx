import { useEffect, useId, useRef, useState } from "react";
import type { FormEvent, ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { CircleAlert, CircleX, CreditCard, Lock, RefreshCw, ShieldCheck } from "lucide-react";
import i18n from "../i18n";
import "../i18n/pagamento";
import { useConnectivity } from "../hooks/useConnectivity";
import {
  fieldErrorsOf,
  isApiError,
  isCardInvalidError,
  isPaymentRefusedError,
  isPaymentUnavailableError,
  isSavedCardUnavailableError,
  toErrorMessage,
} from "../Services/apiClient";
import type { CardInfo, CreditCardHolderInfo, CreditCardInfo, PaymentInsertInfo } from "../types/payment";
import { brandName, cardText } from "../utils/cardDisplay";
import {
  ADDRESS_NUMBER_MAX_LENGTH,
  HOLDER_NAME_MAX_LENGTH,
  cardNumberDigits,
  cvvDigits,
  detectCardBrand,
  formatCardNumber,
  formatExpiry,
  formatPhone,
  formatPostalCode,
  invalidCardFields,
  onlyDigits,
  splitExpiry,
} from "../utils/cardRules";
import type { CardField } from "../utils/cardRules";
import { CNPJ_LENGTH, CPF_LENGTH, documentDigits, formatCpfCnpj } from "../utils/cpfCnpj";
import { formatCents } from "../utils/plan";
import type { FieldErrors } from "../utils/validation";
import { Button } from "./Button";
import { Notice } from "./Notice";
import { TextField } from "./TextField";

/** Ordem dos campos no formulário (o foco vai para o primeiro com erro). */
const FIELD_ORDER: readonly CardField[] = [
  "number",
  "holderName",
  "expiry",
  "ccv",
  "name",
  "email",
  "cpfCnpj",
  "phone",
  "postalCode",
  "addressNumber",
];

const EMAIL_MAX_LENGTH = 260;

/** Valores iniciais do titular, vindos dos dados de cobrança (o documento só chega mascarado). */
export interface CardHolderDefaults {
  name: string;
  email: string;
  /** CPF/CNPJ mascarado dos dados de cobrança (ajuda do campo vazio) */
  documentMasked: string | null;
}

/** Aviso do formulário: recusa/dados rejeitados no topo; indisponível/erro acima do rodapé. */
export interface CreditCardFormNotice {
  kind: "refused" | "invalid" | "unavailable" | "error";
  message: string;
  detail?: string;
}

/**
 * Resultado do envio devolvido por quem usa o formulário. O formulário aplica as regras do
 * contrato (ui-routes.md › Erros): `done` limpa tudo; `refused` limpa número, validade e código;
 * `invalid` limpa só o código; `unavailable` mantém tudo e o botão vira "Tentar de novo".
 */
export type CreditCardSubmitResult =
  | { status: "done" }
  | {
      status: "refused";
      message: string;
      detail?: string;
      /** 400 `saved_card_unavailable`: não há (mais) cartão salvo válido — recarregar e abrir o formulário */
      savedCardUnavailable?: boolean;
    }
  | { status: "invalid"; message: string; detail?: string }
  | { status: "unavailable"; message: string; detail?: string }
  | { status: "error"; message: string; detail?: string }
  | { status: "fields"; errors: FieldErrors<CardField> };

/** Estado repassado ao rodapé; `submit` é o botão de envio pronto (com a dica sem conexão). */
export interface CreditCardFormFooterState {
  busy: boolean;
  /** Última tentativa ficou indisponível (o botão principal é "Tentar de novo") */
  retry: boolean;
  offline: boolean;
  submit: ReactNode;
}

export interface CreditCardFormProps {
  /** Valor cobrado agora; ausente = troca do cartão das renovações (nada é cobrado) */
  amountCents?: number;
  /** Legenda abaixo do valor ("Empresa mensal · depois R$ 99,90 por mês no cartão") */
  caption?: ReactNode;
  holderDefaults: CardHolderDefaults;
  /** Cartão salvo da empresa (ajuda "vai substituir o … salvo") */
  savedCard?: CardInfo | null;
  /** Mostra a caixa "Salvar este cartão…" (desmarcada) */
  savedCardEnabled: boolean;
  /** Entre os avisos do topo e os campos (ex.: "Pagar de outra forma") */
  header?: ReactNode;
  /** Aviso ao abrir (ex.: recusa vinda da análise do cartão) */
  initialNotice?: CreditCardFormNotice | null;
  /** Nome acessível do formulário (padrão "Cartão de crédito") */
  label?: string;
  /** Envia o bloco de pagamento; nunca guarde o argumento — use e descarte */
  onSubmit: (payment: PaymentInsertInfo) => Promise<CreditCardSubmitResult>;
  /** Enviando (quem usa desabilita "Voltar", `X` e `Esc`) */
  onBusyChange?: (busy: boolean) => void;
  /** Foco no número do cartão ao montar ("Usar outro cartão", recusa do cartão salvo) */
  autoFocus?: boolean;
  footer: (state: CreditCardFormFooterState) => ReactNode;
}

/** Mapeia `erros[].campo` da API (`creditCard.number`, `creditCardHolder.postalCode`…) para o campo. */
const API_FIELDS: Record<string, CardField> = {
  number: "number",
  holdername: "holderName",
  expirymonth: "expiry",
  expiryyear: "expiry",
  ccv: "ccv",
  name: "name",
  email: "email",
  cpfcnpj: "cpfCnpj",
  postalcode: "postalCode",
  addressnumber: "addressNumber",
  phone: "phone",
};

const cardFieldErrorsOf = (err: unknown): FieldErrors<CardField> => {
  const found: FieldErrors<CardField> = {};
  Object.entries(fieldErrorsOf(err)).forEach(([key, message]) => {
    const field = API_FIELDS[key.split(".").pop() ?? key];
    if (field && !found[field]) found[field] = message;
  });
  return found;
};

export interface CardErrorDetails {
  /** Plano que continua valendo ("Seu plano continua {plano}…") */
  currentPlan: string;
  /** Linha extra do indisponível ("Nada foi cobrado e seu plano não mudou.") */
  unavailableDetail?: string;
  /** Envio com o cartão salvo: a recusa diz só "Seu plano continua {plano}." (o formulário abre vazio) */
  savedCard?: boolean;
}

/**
 * Erro do envio do cartão → resultado do formulário (components.md §19.5 e §19.9). As mensagens
 * dos códigos vêm fixas e neutras da API; os demais textos são do Pontua. `payment_pending` e
 * `billing_profile_required` ficam com quem chama (mudam de passo).
 */
export const cardSubmitResultOf = (err: unknown, details: CardErrorDetails): CreditCardSubmitResult => {
  if (isPaymentRefusedError(err)) {
    return {
      status: "refused",
      message: err.mensagem || i18n.t(details.savedCard ? "pagamento:card.savedRefused" : "pagamento:card.refused"),
      detail: details.savedCard
        ? i18n.t("pagamento:change.declinedDetail", { plan: details.currentPlan })
        : i18n.t("pagamento:card.refusedKeep", { plan: details.currentPlan }),
    };
  }
  if (isSavedCardUnavailableError(err)) {
    return { status: "refused", message: err.mensagem || i18n.t("pagamento:card.savedUnavailable"), savedCardUnavailable: true };
  }
  if (isCardInvalidError(err)) {
    return {
      status: "invalid",
      message: err.mensagem || i18n.t("pagamento:card.invalid"),
      detail: i18n.t("pagamento:card.invalidHint"),
    };
  }
  const unavailableDetail = details.unavailableDetail ?? i18n.t("pagamento:card.unavailableHint");
  if (isPaymentUnavailableError(err)) {
    return { status: "unavailable", message: err.mensagem || i18n.t("pagamento:card.unavailable"), detail: unavailableDetail };
  }
  if (isApiError(err) && err.status >= 500) {
    return { status: "unavailable", message: i18n.t("pagamento:card.unexpected"), detail: unavailableDetail };
  }
  const errors = cardFieldErrorsOf(err);
  if (Object.keys(errors).length > 0) return { status: "fields", errors };
  return { status: "error", message: toErrorMessage(err) };
};

/**
 * Cartão de crédito digitado no Pontua (components.md §19.5, contracts/ui-routes.md › Regras do
 * formulário do cartão). **Os valores só existem no `useState` deste componente**: limpos depois
 * do envio (sucesso ou recusa) e descartados ao desmontar; nunca vão para Context, storage, URL
 * ou `console`. Validação local (espelho da API) só como ajuda: no `blur` depois de digitar e no
 * envio. O titular vem dos dados de cobrança; nome, e-mail e CPF/CNPJ vazios valem os de cobrança.
 */
export const CreditCardForm = ({
  amountCents,
  caption,
  holderDefaults,
  savedCard = null,
  savedCardEnabled,
  header,
  initialNotice = null,
  label,
  onSubmit,
  onBusyChange,
  autoFocus = false,
  footer,
}: CreditCardFormProps) => {
  const { t } = useTranslation();
  const { isOnline } = useConnectivity();
  const offline = !isOnline;
  const renewal = amountCents === undefined;
  const formId = useId();
  const brandId = useId();
  const replaceId = useId();
  const offlineId = useId();

  const [number, setNumber] = useState("");
  const [holderName, setHolderName] = useState("");
  const [expiry, setExpiry] = useState("");
  const [cvv, setCvv] = useState("");
  const [name, setName] = useState(holderDefaults.name);
  const [email, setEmail] = useState(holderDefaults.email);
  const [holderDocument, setHolderDocument] = useState("");
  const [phone, setPhone] = useState("");
  const [postalCode, setPostalCode] = useState("");
  const [addressNumber, setAddressNumber] = useState("");
  const [saveCard, setSaveCard] = useState(false);
  const [errors, setErrors] = useState<FieldErrors<CardField>>({});
  const [notice, setNotice] = useState<CreditCardFormNotice | null>(initialNotice);
  const [busy, setBusy] = useState(false);
  const dirty = useRef<Partial<Record<CardField, boolean>>>({});
  const refs = useRef<Partial<Record<CardField, HTMLInputElement | null>>>({});
  const focusRequest = useRef<CardField | null>(autoFocus ? "number" : null);
  const mounted = useRef(true);

  useEffect(() => {
    mounted.current = true;
    return () => {
      mounted.current = false;
    };
  }, []);

  // Foco pedido por uma resposta (recusa → número; erro de campo → o primeiro), depois do render
  useEffect(() => {
    const field = focusRequest.current;
    if (!field) return;
    focusRequest.current = null;
    refs.current[field]?.focus();
  });

  const buildCard = (): CreditCardInfo => {
    const { month, year } = splitExpiry(expiry);
    return { holderName: holderName.trim(), number: cardNumberDigits(number), expiryMonth: month, expiryYear: year, ccv: cvv };
  };

  const buildHolder = (): CreditCardHolderInfo => {
    const holder: CreditCardHolderInfo = {
      postalCode: onlyDigits(postalCode),
      addressNumber: addressNumber.trim(),
      phone: onlyDigits(phone),
    };
    if (name.trim()) holder.name = name.trim();
    if (email.trim()) holder.email = email.trim();
    const digits = documentDigits(holderDocument);
    if (digits) holder.cpfCnpj = digits;
    return holder;
  };

  const errorText = (field: CardField): string => t(`pagamento:card.errors.${field}`);

  /** Valida um campo no `blur`, só depois de a pessoa ter digitado nele. */
  const validateOnBlur = (field: CardField) => {
    if (!dirty.current[field]) return;
    const invalid = invalidCardFields(buildCard(), buildHolder()).includes(field);
    setErrors((previous) => ({ ...previous, [field]: invalid ? errorText(field) : undefined }));
  };

  /** Digitou: marca o campo e tira o erro (volta no `blur` se continuar inválido). */
  const touch = (field: CardField) => {
    dirty.current[field] = true;
    if (errors[field]) setErrors((previous) => ({ ...previous, [field]: undefined }));
  };

  const clearCard = () => {
    setNumber("");
    setExpiry("");
    setCvv("");
  };

  const clearAll = () => {
    clearCard();
    setHolderName("");
    setName(holderDefaults.name);
    setEmail(holderDefaults.email);
    setHolderDocument("");
    setPhone("");
    setPostalCode("");
    setAddressNumber("");
    setSaveCard(false);
    dirty.current = {};
  };

  const apply = (result: CreditCardSubmitResult) => {
    switch (result.status) {
      case "done":
        clearAll();
        setErrors({});
        setNotice(null);
        return;
      case "refused":
        clearCard();
        setNotice({ kind: "refused", message: result.message, detail: result.detail });
        focusRequest.current = "number";
        return;
      case "invalid":
        setCvv("");
        setNotice({ kind: "invalid", message: result.message, detail: result.detail });
        focusRequest.current = "number";
        return;
      case "fields": {
        setErrors(result.errors);
        focusRequest.current = FIELD_ORDER.find((field) => Boolean(result.errors[field])) ?? null;
        return;
      }
      default:
        setNotice({ kind: result.status, message: result.message, detail: result.detail });
    }
  };

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (busy || offline) return;
    const card = buildCard();
    const holder = buildHolder();
    const invalid = invalidCardFields(card, holder);
    if (invalid.length > 0) {
      setErrors(Object.fromEntries(invalid.map((field) => [field, errorText(field)])) as FieldErrors<CardField>);
      const first = FIELD_ORDER.find((field) => invalid.includes(field));
      if (first) refs.current[first]?.focus();
      return;
    }
    setErrors({});
    setNotice(null);
    setBusy(true);
    onBusyChange?.(true);
    let result: CreditCardSubmitResult;
    try {
      result = await onSubmit({
        method: "creditCard",
        creditCard: card,
        creditCardHolder: holder,
        ...(savedCardEnabled && saveCard ? { saveCard: true } : {}),
      });
    } catch {
      result = { status: "error", message: t("pagamento:card.unexpected") };
    }
    onBusyChange?.(false);
    // Quem usa já trocou de passo (sucesso): o estado some com o componente
    if (!mounted.current) return;
    setBusy(false);
    apply(result);
  };

  const brand = brandName(detectCardBrand(number));
  const documentLength = documentDigits(holderDocument).length;
  const documentHelp =
    documentLength === CPF_LENGTH
      ? t("pagamento:profile.documentHelpCpf")
      : documentLength === CNPJ_LENGTH
        ? t("pagamento:profile.documentHelpCnpj")
        : documentLength > 0
          ? t("pagamento:profile.documentHelpEmpty")
          : holderDefaults.documentMasked
            ? t("pagamento:card.holderDocumentHelp", { masked: holderDefaults.documentMasked })
            : t("pagamento:card.holderDocumentHelpGeneric");

  const retry = notice?.kind === "unavailable";
  const topNotice = notice && (notice.kind === "refused" || notice.kind === "invalid") ? notice : null;
  const bottomNotice = notice && (notice.kind === "unavailable" || notice.kind === "error") ? notice : null;

  const register = (field: CardField) => (element: HTMLInputElement | null) => {
    refs.current[field] = element;
  };

  const submit = (
    <div className="flex flex-col gap-1">
      <Button
        type="submit"
        form={formId}
        fullWidth
        loading={busy}
        loadingText={renewal ? t("pagamento:card.renewalSaving") : t("pagamento:card.paying")}
        aria-disabled={offline || undefined}
        aria-describedby={offline ? offlineId : undefined}
        icon={
          retry ? <RefreshCw aria-hidden="true" className="size-5" /> : <Lock aria-hidden="true" className="size-5" />
        }
      >
        {retry
          ? t("comum:retry")
          : renewal
            ? t("pagamento:card.renewalSubmit")
            : t("pagamento:card.pay", { value: formatCents(amountCents ?? 0) })}
      </Button>
      {offline && (
        <p id={offlineId} className="text-caption text-muted">
          {t("comum:availableOnline")}
        </p>
      )}
    </div>
  );

  const noticeBody = (item: CreditCardFormNotice) => (
    <>
      <strong className="font-bold">{item.message}</strong>
      {item.detail && <> {item.detail}</>}
    </>
  );

  return (
    <form
      id={formId}
      noValidate
      aria-label={label ?? t("pagamento:card.formLabel")}
      aria-busy={busy || undefined}
      onSubmit={(event) => void handleSubmit(event)}
      className="flex flex-col gap-4"
    >
      {amountCents !== undefined && (
        <div className="flex flex-col">
          <span className="text-title-lg font-[750] text-text tabular-nums">{formatCents(amountCents)}</span>
          {caption && <span className="text-caption text-muted">{caption}</span>}
        </div>
      )}

      {topNotice && (
        <Notice variant="danger" role="alert" icon={topNotice.kind === "refused" ? CircleX : CircleAlert}>
          {noticeBody(topNotice)}
        </Notice>
      )}

      {header}

      <fieldset className="flex min-w-0 flex-col gap-4">
        <legend className="mb-3 text-title-sm font-bold text-text">{t("pagamento:card.groupCard")}</legend>
        <TextField
          ref={register("number")}
          label={t("pagamento:card.number")}
          labelAside={
            brand ? (
              <span
                id={brandId}
                className="inline-flex h-6 items-center gap-1 rounded-sm bg-surface-2 px-2 text-caption font-semibold text-text"
              >
                <CreditCard aria-hidden="true" className="size-3.5" />
                {brand}
              </span>
            ) : undefined
          }
          describedBy={brand ? brandId : undefined}
          inputMode="numeric"
          autoComplete="cc-number"
          className="font-mono tabular-nums"
          maxLength={23}
          value={number}
          readOnly={busy}
          error={errors.number}
          onChange={(event) => {
            touch("number");
            setNumber(formatCardNumber(event.target.value));
          }}
          onBlur={() => validateOnBlur("number")}
        />
        <TextField
          ref={register("holderName")}
          label={t("pagamento:card.holderName")}
          autoComplete="cc-name"
          autoCapitalize="characters"
          spellCheck={false}
          maxLength={HOLDER_NAME_MAX_LENGTH}
          value={holderName}
          readOnly={busy}
          error={errors.holderName}
          onChange={(event) => {
            touch("holderName");
            setHolderName(event.target.value);
          }}
          onBlur={() => validateOnBlur("holderName")}
        />
        <div className="grid grid-cols-2 items-start gap-3">
          <TextField
            ref={register("expiry")}
            label={t("pagamento:card.expiry")}
            inputMode="numeric"
            autoComplete="cc-exp"
            placeholder={t("pagamento:card.expiryPlaceholder")}
            className="tabular-nums"
            maxLength={5}
            value={expiry}
            readOnly={busy}
            error={errors.expiry}
            help={t("pagamento:card.expiryHelp")}
            onChange={(event) => {
              touch("expiry");
              setExpiry(formatExpiry(event.target.value));
            }}
            onBlur={() => validateOnBlur("expiry")}
          />
          <TextField
            ref={register("ccv")}
            label={t("pagamento:card.cvv")}
            inputMode="numeric"
            autoComplete="cc-csc"
            className="tabular-nums"
            maxLength={4}
            value={cvv}
            readOnly={busy}
            error={errors.ccv}
            help={t("pagamento:card.cvvHelp")}
            onChange={(event) => {
              touch("ccv");
              setCvv(cvvDigits(event.target.value));
            }}
            onBlur={() => validateOnBlur("ccv")}
          />
        </div>
      </fieldset>

      <fieldset className="flex min-w-0 flex-col gap-4">
        <legend className="mb-1 text-title-sm font-bold text-text">{t("pagamento:card.groupHolder")}</legend>
        <p className="text-caption text-muted">{t("pagamento:card.holderHint")}</p>
        <div className="grid grid-cols-1 items-start gap-4 lg:grid-cols-2 lg:gap-x-3">
          <TextField
            ref={register("name")}
            label={t("pagamento:card.holderFullName")}
            autoComplete="name"
            maxLength={HOLDER_NAME_MAX_LENGTH}
            value={name}
            readOnly={busy}
            error={errors.name}
            onChange={(event) => {
              touch("name");
              setName(event.target.value);
            }}
            onBlur={() => validateOnBlur("name")}
          />
          <TextField
            ref={register("email")}
            label={t("pagamento:card.holderEmail")}
            type="email"
            autoComplete="email"
            maxLength={EMAIL_MAX_LENGTH}
            value={email}
            readOnly={busy}
            error={errors.email}
            onChange={(event) => {
              touch("email");
              setEmail(event.target.value);
            }}
            onBlur={() => validateOnBlur("email")}
          />
          <TextField
            ref={register("cpfCnpj")}
            label={t("pagamento:card.holderDocument")}
            optional
            inputMode="numeric"
            autoComplete="off"
            className="tabular-nums"
            value={holderDocument}
            readOnly={busy}
            error={errors.cpfCnpj}
            help={documentHelp}
            onChange={(event) => {
              touch("cpfCnpj");
              setHolderDocument(formatCpfCnpj(event.target.value));
            }}
            onBlur={() => validateOnBlur("cpfCnpj")}
          />
          <TextField
            ref={register("phone")}
            label={t("pagamento:card.holderPhone")}
            type="tel"
            autoComplete="tel"
            className="tabular-nums"
            maxLength={15}
            value={phone}
            readOnly={busy}
            error={errors.phone}
            help={t("pagamento:card.phoneHelp")}
            onChange={(event) => {
              touch("phone");
              setPhone(formatPhone(event.target.value));
            }}
            onBlur={() => validateOnBlur("phone")}
          />
        </div>
        <div className="grid grid-cols-2 items-start gap-3">
          <TextField
            ref={register("postalCode")}
            label={t("pagamento:card.holderPostalCode")}
            inputMode="numeric"
            autoComplete="postal-code"
            className="tabular-nums"
            maxLength={9}
            value={postalCode}
            readOnly={busy}
            error={errors.postalCode}
            onChange={(event) => {
              touch("postalCode");
              setPostalCode(formatPostalCode(event.target.value));
            }}
            onBlur={() => validateOnBlur("postalCode")}
          />
          <TextField
            ref={register("addressNumber")}
            label={t("pagamento:card.holderAddressNumber")}
            maxLength={ADDRESS_NUMBER_MAX_LENGTH}
            value={addressNumber}
            readOnly={busy}
            error={errors.addressNumber}
            onChange={(event) => {
              touch("addressNumber");
              setAddressNumber(event.target.value);
            }}
            onBlur={() => validateOnBlur("addressNumber")}
          />
        </div>
      </fieldset>

      {savedCardEnabled && (
        <div className="flex flex-col gap-0.5">
          <label className="flex min-h-12 cursor-pointer items-start gap-3 py-1.5 text-body-sm text-text">
            <input
              type="checkbox"
              className="mt-0.5 size-6 shrink-0 cursor-pointer accent-primary"
              checked={saveCard}
              disabled={busy}
              aria-describedby={savedCard ? replaceId : undefined}
              onChange={(event) => setSaveCard(event.target.checked)}
            />
            <span className="pt-0.5">{t("pagamento:card.save")}</span>
          </label>
          {savedCard && (
            // Fora do rótulo: é a descrição da caixa, não parte do nome
            <p id={replaceId} className="-mt-1.5 pl-9 text-caption text-muted">
              {t("pagamento:card.saveReplaces", { card: cardText(savedCard, t("pagamento:card.genericBrand")) })}
            </p>
          )}
        </div>
      )}

      <p className="flex items-start gap-1.5 text-caption text-muted">
        <ShieldCheck aria-hidden="true" className="mt-px size-4 shrink-0 text-primary" />
        <span>{t("pagamento:card.security")}</span>
      </p>

      {renewal && <p className="text-caption text-muted">{t("pagamento:card.renewalHint")}</p>}

      {bottomNotice && (
        <Notice variant="danger" role="alert">
          {noticeBody(bottomNotice)}
        </Notice>
      )}

      {footer({ busy, retry, offline, submit })}
    </form>
  );
};

export default CreditCardForm;
