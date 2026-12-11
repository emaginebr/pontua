import { useEffect, useRef, useState } from "react";
import type { FormEvent } from "react";
import { Link, useLocation } from "react-router-dom";
import { Trans, useTranslation } from "react-i18next";
import { ChevronLeft, Mail, RefreshCw } from "lucide-react";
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
import { NETWORK_ERROR_STATUS, isApiError, toErrorMessage } from "../Services/apiClient";
import { isValidEmail } from "../utils/validation";

/** Espera no cliente entre dois pedidos (components.md §17.9, como o reenvio do código). */
const RESEND_WAIT_SECONDS = 60;

/** `m:ss` da contagem. */
const formatWait = (seconds: number): string => `${Math.floor(seconds / 60)}:${String(seconds % 60).padStart(2, "0")}`;

const readEmail = (state: unknown): string => {
  if (typeof state !== "object" || state === null || !("email" in state)) return "";
  const email: unknown = state.email;
  return typeof email === "string" ? email : "";
};

type FormNotice = { kind: "tooMany"; minutes: number } | { kind: "error"; message: string } | null;

/**
 * Esqueci minha senha (`/forgot-password`, components.md §17.9; US2, FR-017): pede o link de
 * redefinição. A API responde sempre `202` (exista ou não a conta), então a tela "Confira seu
 * email" é a mesma para qualquer email. Chunk fora do precache (só funciona com conexão).
 */
const ForgotPasswordPage = () => {
  const { t } = useTranslation();
  const location = useLocation();
  const { isOnline } = useConnectivity();
  const { forgotPassword } = useAuth();
  const [email, setEmail] = useState(() => readEmail(location.state));
  const [emailError, setEmailError] = useState<string | null>(null);
  const [notice, setNotice] = useState<FormNotice>(null);
  const [sending, setSending] = useState(false);
  const [sentTo, setSentTo] = useState<string | null>(null);
  const [resendAt, setResendAt] = useState(0);
  const [now, setNow] = useState(() => Date.now());
  const [status, setStatus] = useState("");
  const emailRef = useRef<HTMLInputElement>(null);

  const offline = !isOnline;
  const waitSeconds = Math.max(0, Math.ceil((resendAt - now) / 1000));

  // Foco inicial no campo (o `PageHeader` foca o `h1` antes, este efeito roda depois)
  useEffect(() => {
    emailRef.current?.focus();
  }, []);

  // Contagem do "Enviar de novo" (não anunciada segundo a segundo)
  useEffect(() => {
    if (waitSeconds <= 0) return undefined;
    const timer = window.setInterval(() => setNow(Date.now()), 1000);
    return () => window.clearInterval(timer);
  }, [waitSeconds]);

  /** Envia o pedido; `true` quando a API aceitou (`202`). */
  const send = async (target: string): Promise<boolean> => {
    setSending(true);
    setNotice(null);
    try {
      await forgotPassword(target);
      const current = Date.now();
      setNow(current);
      setResendAt(current + RESEND_WAIT_SECONDS * 1000);
      return true;
    } catch (err) {
      if (isApiError(err) && err.status === 429) {
        setNotice({ kind: "tooMany", minutes: Math.max(1, Math.ceil((err.retryAfterSeconds ?? 60) / 60)) });
      } else if (isApiError(err) && err.status === NETWORK_ERROR_STATUS) {
        setNotice({ kind: "error", message: t("cadastro:forgot.errors.network") });
      } else {
        setNotice({ kind: "error", message: toErrorMessage(err) });
      }
      return false;
    } finally {
      setSending(false);
    }
  };

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (sending || offline) return;
    const value = email.trim();
    if (!isValidEmail(value)) {
      setEmailError(t("cadastro:forgot.errors.email"));
      emailRef.current?.focus();
      return;
    }
    setEmailError(null);
    if (await send(value)) setSentTo(value);
  };

  const handleResend = async () => {
    if (!sentTo || sending || offline || waitSeconds > 0) return;
    if (!(await send(sentTo))) return;
    // Limpa antes: a região `role="status"` não repete um anúncio igual ao anterior
    const text = t("cadastro:forgot.resent", { email: sentTo });
    setStatus("");
    window.requestAnimationFrame(() => setStatus(text));
  };

  const offlineId = "esqueci-offline";
  const backLink = (variant: "secondary" | "tertiary") => (
    <Link
      to={paths.login()}
      state={sentTo || email.trim() ? { email: sentTo ?? email.trim() } : undefined}
      className={buttonClasses({ variant, fullWidth: true })}
    >
      {variant === "tertiary" && <ChevronLeft aria-hidden="true" className="size-5" />}
      {t("cadastro:forgot.back")}
    </Link>
  );

  const noticeView =
    notice?.kind === "tooMany" ? (
      <Notice variant="warning">
        <strong className="font-bold">{t("cadastro:forgot.errors.tooManyTitle")}</strong>{" "}
        {t("cadastro:forgot.errors.tooManyText", { minutes: notice.minutes })}
      </Notice>
    ) : notice?.kind === "error" ? (
      <Notice variant="danger" role="alert">
        {notice.message}
      </Notice>
    ) : null;

  return (
    <PublicLayout
      headline={t("auth:brand.loginHeadline")}
      text={t("auth:brand.loginText")}
      bullets={[t("auth:brand.offline"), t("auth:brand.manual"), t("auth:brand.install")]}
    >
      {sentTo ? (
        <div className="flex flex-col items-center gap-3 text-center">
          <span className="grid size-[72px] place-items-center rounded-full bg-primary-soft text-primary">
            <Mail aria-hidden="true" className="size-10" strokeWidth={1.75} />
          </span>
          <PageHeader key="sent" title={t("cadastro:forgot.sentTitle")} centered className="mb-0" />
          <p className="text-body text-text [overflow-wrap:anywhere]">
            <Trans
              i18nKey="cadastro:forgot.sentText"
              values={{ email: sentTo }}
              components={{ strong: <strong className="font-bold" /> }}
            />
          </p>
          <p className="text-caption text-muted">{t("cadastro:forgot.spamTip")}</p>
          {noticeView && <div className="w-full text-left">{noticeView}</div>}
          <Button
            variant="tertiary"
            size="sm"
            loading={sending}
            aria-disabled={offline || waitSeconds > 0 || undefined}
            aria-label={waitSeconds > 0 ? t("cadastro:forgot.resendInLabel", { seconds: waitSeconds }) : undefined}
            icon={<RefreshCw aria-hidden="true" className="size-4" />}
            onClick={() => void handleResend()}
          >
            <span className="tabular-nums">
              {waitSeconds > 0
                ? t("cadastro:forgot.resendIn", { time: formatWait(waitSeconds) })
                : t("cadastro:forgot.resend")}
            </span>
          </Button>
          {backLink("secondary")}
          <p className="sr-only" role="status">
            {status}
          </p>
        </div>
      ) : (
        <>
          <PageHeader
            key="form"
            title={t("cadastro:forgot.title")}
            subtitle={t("cadastro:forgot.lead")}
            centered
            className="mb-0"
          />
          {noticeView}
          <form noValidate onSubmit={(event) => void handleSubmit(event)} className="flex flex-col gap-4">
            <TextField
              ref={emailRef}
              label={t("cadastro:forgot.email")}
              type="email"
              name="email"
              autoComplete="email"
              inputMode="email"
              value={email}
              onChange={(event) => {
                setEmail(event.target.value);
                setEmailError(null);
              }}
              error={emailError}
            />
            <Button
              type="submit"
              fullWidth
              loading={sending}
              loadingText={t("cadastro:forgot.submitting")}
              aria-disabled={offline || undefined}
              aria-describedby={offline ? offlineId : undefined}
              icon={<Mail aria-hidden="true" className="size-5" />}
            >
              {t("cadastro:forgot.submit")}
            </Button>
            {offline && (
              <p id={offlineId} className="text-caption text-muted">
                {t("cadastro:forgot.offline")}
              </p>
            )}
          </form>
          {backLink("tertiary")}
        </>
      )}
    </PublicLayout>
  );
};

export default ForgotPasswordPage;
