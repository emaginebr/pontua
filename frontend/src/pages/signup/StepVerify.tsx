import { useCallback, useEffect, useRef, useState } from "react";
import type { ClipboardEvent, FormEvent } from "react";
import { Navigate, useLocation } from "react-router-dom";
import { Trans, useTranslation } from "react-i18next";
import { Mail, RefreshCw } from "lucide-react";
import "../../i18n/cadastro";
import { Button } from "../../components/Button";
import { Notice } from "../../components/Notice";
import { PageHeader } from "../../components/PageHeader";
import { TextField } from "../../components/TextField";
import { useAuth } from "../../hooks/useAuth";
import { useConnectivity } from "../../hooks/useConnectivity";
import { useInvitations } from "../../hooks/useInvitations";
import { hasErrorCode, isApiError, toErrorMessage } from "../../Services/apiClient";
import { readPendingInvite, resolvePostLoginPath } from "../../Services/authSession";
import { isValidEmail } from "../../utils/validation";
import { SignupLayout } from "./SignupLayout";
import type { VerifyStepState } from "./StepAccount";

/** Tamanho do código (contracts/api.md). */
const CODE_LENGTH = 6;
/** Espera padrão entre envios (FR-009). */
const RESEND_WAIT_SECONDS = 60;
/** `id` do campo do código (o erro fica em `${id}-erro`, padrão do `TextField`). */
const CODE_FIELD_ID = "cadastro-codigo";

/** Só dígitos, no máximo 6 ("123 456" e "123-456" colados viram "123456"). */
const toCode = (value: string): string => value.replace(/\D/g, "").slice(0, CODE_LENGTH);

/** `m:ss` da contagem. */
const formatWait = (seconds: number): string => `${Math.floor(seconds / 60)}:${String(seconds % 60).padStart(2, "0")}`;

const readSendFailed = (state: unknown): boolean =>
  typeof state === "object" && state !== null && (state as VerifyStepState).sendFailed === true;

/** Avisos acima das ações (components.md §17.3). */
type SendNotice = { kind: "sendFailed" } | { kind: "hourly"; minutes: number } | null;

/**
 * Passo 2 do assistente (`/cadastro/verificar`, components.md §17.3): código de 6 dígitos num
 * campo só (`one-time-code`, sem envio automático), email completo, "Reenviar código" com contagem
 * de 60 s (ou `retryAfterSeconds`), "Alterar email" e erros com as tentativas restantes. Validou:
 * o token novo (sem restrição) entra na sessão e o assistente segue.
 */
const StepVerify = () => {
  const { t } = useTranslation();
  const location = useLocation();
  const { isOnline } = useConnectivity();
  const { user, confirmVerification, sendVerification, changeVerificationEmail, refreshMe } = useAuth();
  const { getPublic } = useInvitations();
  const [code, setCode] = useState("");
  const [codeError, setCodeError] = useState<string | null>(null);
  /** 5 erros ou código expirado: confirmar só depois de pedir outro */
  const [blocked, setBlocked] = useState(false);
  const [submitting, setSubmitting] = useState(false);
  const [sending, setSending] = useState(false);
  const [notice, setNotice] = useState<SendNotice>(() => (readSendFailed(location.state) ? { kind: "sendFailed" } : null));
  const [formError, setFormError] = useState<string | null>(null);
  const [status, setStatus] = useState("");
  const [resendAt, setResendAt] = useState<number>(() =>
    readSendFailed(location.state) ? 0 : Date.now() + RESEND_WAIT_SECONDS * 1000,
  );
  const [hourlyUntil, setHourlyUntil] = useState(0);
  const [now, setNow] = useState(() => Date.now());
  const [changing, setChanging] = useState(false);
  const [newEmail, setNewEmail] = useState("");
  const [newEmailError, setNewEmailError] = useState<string | null>(null);
  const [redirectTo, setRedirectTo] = useState<string | null>(null);
  const [inviteCompany, setInviteCompany] = useState<string | null>(null);
  const codeRef = useRef<HTMLInputElement>(null);
  const newEmailRef = useRef<HTMLInputElement>(null);
  const changeTriggerRef = useRef<HTMLButtonElement>(null);
  const waitingRef = useRef(resendAt > Date.now());

  /** Anuncia na região `role="status"`; limpa antes para repetir um texto igual ao anterior. */
  const announce = useCallback((text: string) => {
    setStatus("");
    window.requestAnimationFrame(() => setStatus(text));
  }, []);

  const offline = !isOnline;
  const waitSeconds = Math.max(0, Math.ceil((resendAt - now) / 1000));
  const hourlyLimited = hourlyUntil > now;
  /** Cadastro vindo de convite (sem assistente de empresa): moldura sem stepper (R-09) */
  const inviteMode = user !== null && !user.onboarding.pending && readPendingInvite() !== null;

  // Foco inicial no campo do código (única ação da tela; o `PageHeader` foca o `h1` antes)
  useEffect(() => {
    codeRef.current?.focus();
  }, []);

  // Contagem do reenvio (sem `aria-live`: a liberação é anunciada uma vez)
  useEffect(() => {
    if (waitSeconds <= 0 && !hourlyLimited) return undefined;
    const timer = window.setInterval(() => setNow(Date.now()), 1000);
    return () => window.clearInterval(timer);
  }, [waitSeconds, hourlyLimited]);

  useEffect(() => {
    if (waitSeconds > 0) {
      waitingRef.current = true;
      return;
    }
    if (waitingRef.current) {
      waitingRef.current = false;
      announce(t("cadastro:verify.resendAvailable"));
    }
  }, [waitSeconds, t, announce]);

  // Modo convite: a linha de contexto cita a empresa do convite
  useEffect(() => {
    const token = inviteMode ? readPendingInvite() : null;
    if (!token) return undefined;
    let cancelled = false;
    getPublic(token)
      .then((info) => {
        if (!cancelled) setInviteCompany(info.companyName);
      })
      .catch(() => undefined);
    return () => {
      cancelled = true;
    };
  }, [inviteMode, getPublic]);

  const startWait = useCallback((seconds: number) => {
    const current = Date.now();
    setNow(current);
    setResendAt(current + Math.max(0, seconds) * 1000);
  }, []);

  /** Erros comuns de "Reenviar" e "Alterar email" (429, 503, 409 já validado). */
  const handleSendError = async (err: unknown): Promise<boolean> => {
    if (hasErrorCode(err, "verification_resend_too_soon")) {
      startWait(err.retryAfterSeconds ?? RESEND_WAIT_SECONDS);
      return true;
    }
    if (hasErrorCode(err, "verification_hourly_limit")) {
      const seconds = err.retryAfterSeconds ?? 3600;
      setHourlyUntil(Date.now() + seconds * 1000);
      setNotice({ kind: "hourly", minutes: Math.max(1, Math.ceil(seconds / 60)) });
      return true;
    }
    if (hasErrorCode(err, "email_unavailable") || (isApiError(err) && err.status === 503)) {
      setNotice({ kind: "sendFailed" });
      setResendAt(0);
      return true;
    }
    if (hasErrorCode(err, "email_already_verified")) {
      // Já validado (ex.: em outra aba): a sessão atualizada leva ao próximo passo
      await refreshMe().catch(() => undefined);
      return true;
    }
    return false;
  };

  const focusCode = () => {
    const input = codeRef.current;
    input?.focus();
    input?.select();
  };

  const handleConfirm = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (submitting || offline || blocked) return;
    setFormError(null);
    if (code.length !== CODE_LENGTH) {
      setCodeError(t("cadastro:verify.errors.incomplete"));
      focusCode();
      return;
    }
    setSubmitting(true);
    try {
      const result = await confirmVerification(code);
      setRedirectTo(resolvePostLoginPath(null, result.user));
    } catch (err) {
      setSubmitting(false);
      if (hasErrorCode(err, "verification_code_invalid")) {
        setCodeError(t("cadastro:verify.errors.invalid", { count: err.attemptsLeft ?? 1 }));
      } else if (hasErrorCode(err, "verification_code_locked")) {
        setCodeError(t("cadastro:verify.errors.locked"));
        setBlocked(true);
      } else if (hasErrorCode(err, "verification_code_expired")) {
        setCodeError(t("cadastro:verify.errors.expired"));
        setBlocked(true);
      } else {
        setFormError(toErrorMessage(err));
        return;
      }
      focusCode();
    }
  };

  const handleResend = async () => {
    if (sending || offline || waitSeconds > 0 || hourlyLimited) return;
    setSending(true);
    setFormError(null);
    try {
      const result = await sendVerification();
      startWait(result.resendAvailableInSeconds);
      setNotice(null);
      setBlocked(false);
      setCodeError(null);
      setCode("");
      announce(t("cadastro:verify.resent",{ email: user?.email ?? "" }));
      codeRef.current?.focus();
    } catch (err) {
      if (!(await handleSendError(err))) setFormError(toErrorMessage(err));
    } finally {
      setSending(false);
    }
  };

  const openChange = () => {
    setChanging(true);
    setNewEmail("");
    setNewEmailError(null);
    window.requestAnimationFrame(() => newEmailRef.current?.focus());
  };

  const cancelChange = () => {
    setChanging(false);
    window.requestAnimationFrame(() => changeTriggerRef.current?.focus());
  };

  const handleChangeEmail = async () => {
    if (sending || offline || hourlyLimited) return;
    const value = newEmail.trim();
    if (!isValidEmail(value)) {
      setNewEmailError(t("cadastro:verify.errors.email"));
      newEmailRef.current?.focus();
      return;
    }
    setSending(true);
    setNewEmailError(null);
    setFormError(null);
    try {
      const result = await changeVerificationEmail(value);
      startWait(result.resendAvailableInSeconds);
      setChanging(false);
      setNotice(null);
      setBlocked(false);
      setCodeError(null);
      setCode("");
      announce(t("cadastro:verify.sentToNew",{ email: value }));
      window.requestAnimationFrame(() => codeRef.current?.focus());
    } catch (err) {
      if (hasErrorCode(err, "email_in_use") || (isApiError(err) && err.status === 409 && !err.codigo)) {
        setNewEmailError(t("cadastro:verify.errors.emailInUse"));
        newEmailRef.current?.focus();
      } else if (!(await handleSendError(err))) {
        setNewEmailError(toErrorMessage(err));
        newEmailRef.current?.focus();
      }
    } finally {
      setSending(false);
    }
  };

  if (redirectTo) return <Navigate to={redirectTo} replace />;

  const resendUnavailable = offline || waitSeconds > 0 || hourlyLimited;
  const email = user?.email ?? "";

  return (
    <SignupLayout step={2} invite={inviteMode}>
      <PageHeader title={t("cadastro:verify.title")} className="mb-0" />

      {inviteMode && inviteCompany && (
        <p className="text-body-sm text-muted">{t("cadastro:invite.verifyContext", { company: inviteCompany })}</p>
      )}

      {notice?.kind === "sendFailed" && (
        <Notice variant="danger" role="alert">
          <strong className="font-bold">{t("cadastro:verify.errors.sendFailedTitle")}</strong>{" "}
          {t("cadastro:verify.errors.sendFailedText")}
        </Notice>
      )}
      {offline && <Notice variant="offline">{t("cadastro:verify.offline")}</Notice>}
      {formError && (
        <Notice variant="danger" role="alert">
          {formError}
        </Notice>
      )}

      <p className="text-body text-text [overflow-wrap:anywhere]">
        <Trans
          i18nKey="cadastro:verify.sentTo"
          values={{ email }}
          components={{ strong: <strong className="font-bold" /> }}
        />
      </p>

      <form noValidate onSubmit={(event) => void handleConfirm(event)} className="flex flex-col gap-4">
        <TextField
          ref={codeRef}
          id={CODE_FIELD_ID}
          label={t("cadastro:verify.codeLabel")}
          name="code"
          inputMode="numeric"
          autoComplete="one-time-code"
          maxLength={CODE_LENGTH}
          pattern="[0-9]*"
          help={t("cadastro:verify.codeHelp")}
          className="h-14 max-w-[240px] text-center text-[1.5rem]! font-[750] tracking-[.4em] tabular-nums"
          value={code}
          onChange={(event) => {
            setCode(toCode(event.target.value));
            setCodeError(null);
          }}
          onPaste={(event: ClipboardEvent<HTMLInputElement>) => {
            event.preventDefault();
            const pasted = event.clipboardData.getData("text/plain") || event.clipboardData.getData("text");
            setCode(toCode(pasted));
            setCodeError(null);
          }}
          error={codeError}
        />
        <Button
          type="submit"
          fullWidth
          loading={submitting}
          loadingText={t("cadastro:verify.submitting")}
          aria-disabled={offline || blocked || undefined}
          // Bloqueado (5 erros/expirado): o motivo é a mensagem do campo (§17.12)
          aria-describedby={blocked && codeError ? `${CODE_FIELD_ID}-erro` : undefined}
        >
          {t("cadastro:verify.submit")}
        </Button>
      </form>

      {notice?.kind === "hourly" && (
        <Notice variant="warning">
          <strong className="font-bold">{t("cadastro:verify.errors.hourlyTitle")}</strong>{" "}
          {t("cadastro:verify.errors.hourlyText", { minutes: notice.minutes })}
        </Notice>
      )}

      {changing ? (
        <div className="flex flex-col gap-3 rounded-md bg-surface-2 p-3">
          <TextField
            ref={newEmailRef}
            label={t("cadastro:verify.newEmail")}
            type="email"
            name="newEmail"
            inputMode="email"
            autoComplete="email"
            value={newEmail}
            onChange={(event) => setNewEmail(event.target.value)}
            onKeyDown={(event) => {
              if (event.key === "Enter") {
                event.preventDefault();
                void handleChangeEmail();
              }
            }}
            error={newEmailError}
          />
          <div className="flex flex-wrap gap-2">
            <Button
              size="sm"
              loading={sending}
              loadingText={t("cadastro:verify.sendingToNew")}
              aria-disabled={offline || hourlyLimited || undefined}
              onClick={() => void handleChangeEmail()}
            >
              {t("cadastro:verify.sendToNew")}
            </Button>
            <Button variant="tertiary" size="sm" onClick={cancelChange}>
              {t("cadastro:verify.cancel")}
            </Button>
          </div>
        </div>
      ) : (
        <div className="-ml-3 flex flex-wrap gap-2">
          <Button
            variant={blocked ? "secondary" : "tertiary"}
            size="sm"
            className={blocked ? "ml-3" : undefined}
            loading={sending}
            aria-disabled={resendUnavailable || undefined}
            aria-label={
              waitSeconds > 0 ? t("cadastro:verify.resendInLabel", { seconds: waitSeconds }) : undefined
            }
            icon={<RefreshCw aria-hidden="true" className="size-4" />}
            onClick={() => void handleResend()}
          >
            <span className="tabular-nums">
              {waitSeconds > 0
                ? t("cadastro:verify.resendIn", { time: formatWait(waitSeconds) })
                : t("cadastro:verify.resend")}
            </span>
          </Button>
          <Button
            ref={changeTriggerRef}
            variant="tertiary"
            size="sm"
            aria-disabled={offline || hourlyLimited || undefined}
            icon={<Mail aria-hidden="true" className="size-4" />}
            onClick={() => {
              if (!offline && !hourlyLimited) openChange();
            }}
          >
            {t("cadastro:verify.changeEmail")}
          </Button>
        </div>
      )}

      <p className="flex items-start gap-2 text-caption text-muted">
        <Mail aria-hidden="true" className="mt-px size-4 shrink-0" />
        {t("cadastro:verify.spamTip")}
      </p>
      <p className="sr-only" role="status">
        {status}
      </p>
    </SignupLayout>
  );
};

export default StepVerify;
