import { useEffect, useRef, useState } from "react";
import type { FormEvent } from "react";
import { Link } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { CalendarX, CircleCheck, Lock } from "lucide-react";
import "../i18n/cadastro";
import { Button } from "../components/Button";
import { buttonClasses } from "../components/buttonStyles";
import { Notice } from "../components/Notice";
import { PageHeader } from "../components/PageHeader";
import { PublicLayout } from "../components/PublicLayout";
import { TextField } from "../components/TextField";
import { useAuth } from "../hooks/useAuth";
import { useConnectivity } from "../hooks/useConnectivity";
import { paths } from "../routes/paths";
import { fieldErrorsOf, hasErrorCode, toErrorMessage } from "../Services/apiClient";
import { PASSWORD_MIN_LENGTH, invalidFields } from "../utils/validation";
import type { FieldErrors } from "../utils/validation";

type ResetField = "password" | "passwordConfirmation";
const FIELD_ORDER: readonly ResetField[] = ["password", "passwordConfirmation"];

/** Código da API para link expirado, usado, substituído ou inexistente (mesma resposta). */
const RESET_INVALID = "password_reset_invalid";

/** Token do fragmento `#token=…` (nunca vai ao servidor na navegação nem fica no histórico). */
const readTokenFromHash = (): string | null => {
  const hash = window.location.hash.replace(/^#/, "");
  if (!hash) return null;
  const token = new URLSearchParams(hash).get("token");
  return token && token.trim() ? token.trim() : null;
};

type View = "form" | "success" | "invalid";

/**
 * Redefinir senha (`/reset-password#token=…`, components.md §17.10; US2, research R-06): lê o
 * token do fragmento e o tira da URL ao montar (`history.replaceState`); o token só segue no corpo
 * do `POST /api/auth/password/reset`. Sem token ou `400 password_reset_invalid` → "Este link não
 * vale mais". Chunk fora do precache (só funciona com conexão).
 */
const ResetPasswordPage = () => {
  const { t } = useTranslation();
  const { isOnline } = useConnectivity();
  const { resetPassword } = useAuth();
  const [token] = useState(readTokenFromHash);
  const [view, setView] = useState<View>(() => (token ? "form" : "invalid"));
  const [password, setPassword] = useState("");
  const [confirmation, setConfirmation] = useState("");
  const [errors, setErrors] = useState<FieldErrors<ResetField>>({});
  const [formError, setFormError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);
  const passwordRef = useRef<HTMLInputElement>(null);
  const confirmationRef = useRef<HTMLInputElement>(null);
  const refs = { password: passwordRef, passwordConfirmation: confirmationRef };
  const formErrorRef = useRef<HTMLDivElement>(null);

  // Privacidade (§17.12): o token sai da barra de endereço e do histórico assim que é lido
  useEffect(() => {
    if (!window.location.hash) return;
    const { pathname, search } = window.location;
    window.history.replaceState(window.history.state, "", `${pathname}${search}`);
  }, []);

  // Foco inicial no primeiro campo (o `PageHeader` foca o `h1` antes, este efeito roda depois)
  // Só na montagem com token: os estados de resultado focam o próprio `h1`
  useEffect(() => {
    if (token) passwordRef.current?.focus();
  }, [token]);

  useEffect(() => {
    if (formError) formErrorRef.current?.focus();
  }, [formError]);

  const offline = !isOnline;

  const applyErrors = (next: FieldErrors<ResetField>): boolean => {
    setErrors(next);
    const first = invalidFields(next, FIELD_ORDER)[0];
    if (first) refs[first].current?.focus();
    return first !== undefined;
  };

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (saving || offline || !token) return;
    setFormError(null);
    const next: FieldErrors<ResetField> = {};
    if (password.length < PASSWORD_MIN_LENGTH) next.password = t("cadastro:reset.errors.passwordLength");
    if (!confirmation || confirmation !== password) next.passwordConfirmation = t("cadastro:reset.errors.mismatch");
    if (applyErrors(next)) return;
    setSaving(true);
    try {
      await resetPassword({ token, password, passwordConfirmation: confirmation });
      setView("success");
    } catch (err) {
      if (hasErrorCode(err, RESET_INVALID)) {
        setView("invalid");
        return;
      }
      const fields = fieldErrorsOf(err);
      const apiErrors: FieldErrors<ResetField> = {
        password: fields.password,
        passwordConfirmation: fields.passwordconfirmation,
      };
      if (!applyErrors(apiErrors)) setFormError(toErrorMessage(err));
    } finally {
      setSaving(false);
    }
  };

  const content = (() => {
    if (view === "success") {
      return (
        <div className="flex flex-col items-center gap-3 text-center">
          <span className="grid size-[72px] place-items-center rounded-full bg-success-soft text-success">
            <CircleCheck aria-hidden="true" className="size-10" strokeWidth={1.75} />
          </span>
          <PageHeader key="success" title={t("cadastro:reset.successTitle")} centered className="mb-0" />
          <p className="text-body text-text">{t("cadastro:reset.successText")}</p>
          <Link to={paths.login()} replace className={buttonClasses({ fullWidth: true, className: "mt-2" })}>
            {t("cadastro:reset.signIn")}
          </Link>
        </div>
      );
    }
    if (view === "invalid") {
      return (
        <div className="flex flex-col items-center gap-3 text-center">
          <span className="grid size-[72px] place-items-center rounded-full bg-danger-soft text-danger">
            <CalendarX aria-hidden="true" className="size-10" strokeWidth={1.75} />
          </span>
          <PageHeader key="invalid" title={t("cadastro:reset.invalidTitle")} centered className="mb-0" />
          <p className="text-body text-text">{t("cadastro:reset.invalidText")}</p>
          <Link to={paths.forgotPassword()} replace className={buttonClasses({ fullWidth: true, className: "mt-2" })}>
            {t("cadastro:reset.requestNew")}
          </Link>
          <Link to={paths.login()} replace className={buttonClasses({ variant: "tertiary" })}>
            {t("cadastro:reset.back")}
          </Link>
        </div>
      );
    }
    const errorCount = invalidFields(errors, FIELD_ORDER).length;
    const offlineId = "redefinir-offline";
    return (
      <>
        <PageHeader key="form" title={t("cadastro:reset.title")} centered className="mb-0" />
        {formError && (
          <Notice ref={formErrorRef} variant="danger" role="alert" tabIndex={-1}>
            {formError}
          </Notice>
        )}
        <form noValidate onSubmit={(event) => void handleSubmit(event)} className="flex flex-col gap-4">
          {errorCount > 1 && (
            <Notice variant="danger">{t("comum:formErrorsSummary", { count: errorCount })}</Notice>
          )}
          <TextField
            ref={refs.password}
            label={t("cadastro:reset.password")}
            name="password"
            autoComplete="new-password"
            revealable
            help={t("cadastro:reset.passwordHelp")}
            value={password}
            onChange={(event) => setPassword(event.target.value)}
            error={errors.password}
          />
          <TextField
            ref={refs.passwordConfirmation}
            label={t("cadastro:reset.passwordConfirmation")}
            name="passwordConfirmation"
            autoComplete="new-password"
            revealable
            value={confirmation}
            onChange={(event) => setConfirmation(event.target.value)}
            onBlur={(event) => {
              const value = event.target.value;
              setErrors((previous) => ({
                ...previous,
                passwordConfirmation: value && value !== password ? t("cadastro:reset.errors.mismatch") : undefined,
              }));
            }}
            error={errors.passwordConfirmation}
          />
          <Notice variant="info" icon={Lock} role={null}>
            {t("cadastro:reset.sessionsNotice")}
          </Notice>
          <Button
            type="submit"
            fullWidth
            loading={saving}
            loadingText={t("cadastro:reset.submitting")}
            aria-disabled={offline || undefined}
            aria-describedby={offline ? offlineId : undefined}
          >
            {t("cadastro:reset.submit")}
          </Button>
          {offline && (
            <p id={offlineId} className="text-caption text-muted">
              {t("cadastro:reset.offline")}
            </p>
          )}
        </form>
      </>
    );
  })();

  return (
    <PublicLayout
      headline={t("auth:brand.loginHeadline")}
      text={t("auth:brand.loginText")}
      bullets={[t("auth:brand.offline"), t("auth:brand.manual"), t("auth:brand.install")]}
    >
      {content}
    </PublicLayout>
  );
};

export default ResetPasswordPage;
