import { useEffect, useMemo, useRef, useState } from "react";
import type { FormEvent } from "react";
import { Link, Navigate, useLocation, useSearchParams } from "react-router-dom";
import { useTranslation } from "react-i18next";
import "../../i18n/gestao";
import { Building2, LogIn, UserPlus } from "lucide-react";
import "../../i18n/cadastro";
import { Button } from "../../components/Button";
import { buttonClasses } from "../../components/buttonStyles";
import { GoogleSignInButton } from "../../components/GoogleSignInButton";
import { LazyChosenPlanCard } from "../../components/LazyChosenPlanCard";
import { Notice } from "../../components/Notice";
import { PageHeader } from "../../components/PageHeader";
import { TextField } from "../../components/TextField";
import { useAuth } from "../../hooks/useAuth";
import { useChosenPlanFromUrl } from "../../hooks/useChosenPlanFromUrl";
import { useConnectivity } from "../../hooks/useConnectivity";
import { useInvitations } from "../../hooks/useInvitations";
import { useIsDesktop } from "../../hooks/useMediaQuery";
import { QUERY, paths } from "../../routes/paths";
import { fieldErrorsOf, isApiError, toErrorMessage } from "../../Services/apiClient";
import { pendingSignupPath, readPendingInvite, resolvePostLoginPath, savePendingInvite } from "../../Services/authSession";
import type { AuthResult } from "../../types/auth";
import type { InvitationPublicInfo } from "../../types/invitation";
import { isGoogleSignInEnabled } from "../../utils/google";
import { extractInviteToken } from "../../utils/invite";
import { PASSWORD_MIN_LENGTH, invalidFields, isValidEmail } from "../../utils/validation";
import type { FieldErrors } from "../../utils/validation";
import { SignupLayout } from "./SignupLayout";

type AccountField = "name" | "email" | "password" | "passwordConfirmation";
const FIELD_ORDER: readonly AccountField[] = ["name", "email", "password", "passwordConfirmation"];

/** Parâmetro do cadastro vindo de um convite (R-09; `?invite=<token|link>`). */
const INVITE_PARAM = QUERY.invite;

const readFrom = (state: unknown): string | null => {
  if (typeof state !== "object" || state === null || !("from" in state)) return null;
  const from: unknown = state.from;
  return typeof from === "string" ? from : null;
};

/** Estado deixado para o passo 2 (`verificationEmailSent=false` no cadastro). */
export interface VerifyStepState {
  sendFailed?: boolean;
}

/**
 * Passo 1 do assistente de cadastro (`/signup`, components.md §17.2; substitui o formulário da
 * antiga `RegisterPage`): nome, email, senha e confirmação, com Google antes. Preserva a escolha
 * de plano da landing (`?plan&period`, feature 006). `?invite=<token>` (ou convite pendente):
 * modo convite — moldura pública sem stepper, cartão do convite e só os passos 1–2 (R-09).
 */
const StepAccount = () => {
  const { t } = useTranslation();
  const location = useLocation();
  const [searchParams] = useSearchParams();
  const desktop = useIsDesktop();
  const { isOnline } = useConnectivity();
  const { register, loginWithGoogle, isAuthenticated, user, loading } = useAuth();
  const { getPublic } = useInvitations();
  const [name, setName] = useState("");
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [confirmation, setConfirmation] = useState("");
  const [errors, setErrors] = useState<FieldErrors<AccountField>>({});
  const [emailInUse, setEmailInUse] = useState(false);
  const [formError, setFormError] = useState<string | null>(null);
  const [redirect, setRedirect] = useState<{ to: string; state?: VerifyStepState } | null>(null);
  const [inviteInfo, setInviteInfo] = useState<InvitationPublicInfo | null>(null);
  const authenticating = useRef(false);
  const refs = {
    name: useRef<HTMLInputElement>(null),
    email: useRef<HTMLInputElement>(null),
    password: useRef<HTMLInputElement>(null),
    passwordConfirmation: useRef<HTMLInputElement>(null),
  };
  const formErrorRef = useRef<HTMLDivElement>(null);
  const from = readFrom(location.state);
  // Feature 006: plano escolhido na landing (`?plan&period` ou intenção gravada)
  const { choice, search, changeHref, keepFree, announcement } = useChosenPlanFromUrl();
  // Feature 007 (R-09): convite da URL ou o guardado pela tela do convite
  const urlInvite = searchParams.get(INVITE_PARAM);
  const inviteToken = useMemo(
    () => (urlInvite ? extractInviteToken(urlInvite) : null) ?? readPendingInvite(),
    [urlInvite],
  );
  const inviteMode = inviteToken !== null;

  useEffect(() => {
    if (formError) formErrorRef.current?.focus();
  }, [formError]);

  // O convite da URL fica guardado: depois de validar o email, a tela do convite aceita sozinha
  useEffect(() => {
    if (inviteToken && urlInvite) savePendingInvite(inviteToken);
  }, [inviteToken, urlInvite]);

  useEffect(() => {
    if (!inviteToken) return undefined;
    let cancelled = false;
    getPublic(inviteToken)
      .then((info) => {
        if (!cancelled && info.status === "active") setInviteInfo(info);
      })
      .catch(() => undefined);
    return () => {
      cancelled = true;
    };
  }, [inviteToken, getPublic]);

  if (redirect) return <Navigate to={redirect.to} replace state={redirect.state} />;
  if (isAuthenticated && user && !authenticating.current) {
    return <Navigate to={pendingSignupPath(user) ?? paths.app()} replace />;
  }

  const offline = !isOnline;
  const busy = loading && authenticating.current;

  const mismatchError = (value: string): string | undefined =>
    value && value !== password ? t("cadastro:account.errors.mismatch") : undefined;

  const validate = (): FieldErrors<AccountField> => {
    const next: FieldErrors<AccountField> = {};
    if (!name.trim()) next.name = t("cadastro:account.errors.name");
    if (!isValidEmail(email)) next.email = t("cadastro:account.errors.email");
    if (password.length < PASSWORD_MIN_LENGTH) next.password = t("cadastro:account.errors.passwordLength");
    if (!confirmation || confirmation !== password) next.passwordConfirmation = t("cadastro:account.errors.mismatch");
    return next;
  };

  const applyErrors = (next: FieldErrors<AccountField>): boolean => {
    setErrors(next);
    const first = invalidFields(next, FIELD_ORDER)[0];
    if (first) refs[first].current?.focus();
    return first !== undefined;
  };

  const finish = (result: AuthResult) => {
    const target = resolvePostLoginPath(from, result.user);
    setRedirect({
      to: target,
      state: result.user.verificationEmailSent === false ? { sendFailed: true } : undefined,
    });
  };

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (busy || offline) return;
    setFormError(null);
    setEmailInUse(false);
    if (applyErrors(validate())) return;
    authenticating.current = true;
    try {
      const result = await register({
        name: name.trim(),
        email: email.trim(),
        password,
        passwordConfirmation: confirmation,
        ...(inviteToken ? { invitationToken: inviteToken } : {}),
      });
      finish(result);
    } catch (err) {
      authenticating.current = false;
      const fields = fieldErrorsOf(err);
      const inUse = isApiError(err) && err.status === 409;
      setEmailInUse(inUse);
      const apiErrors: FieldErrors<AccountField> = {
        name: fields.name,
        email: inUse ? t("cadastro:account.errors.emailInUse") : fields.email,
        password: fields.password,
        passwordConfirmation: fields.passwordconfirmation,
      };
      if (!applyErrors(apiErrors)) setFormError(toErrorMessage(err));
    }
  };

  const handleGoogle = async (idToken: string) => {
    if (busy) return;
    setFormError(null);
    authenticating.current = true;
    try {
      // Conta nova pelo Google já vem validada e pula o passo 2 (FR-016)
      finish(await loginWithGoogle(idToken));
    } catch (err) {
      authenticating.current = false;
      setFormError(isApiError(err) ? err.mensagem : t("auth:google.error"));
    }
  };

  const errorCount = invalidFields(errors, FIELD_ORDER).length;
  const offlineId = "cadastro-offline";
  const signInState = { email: email.trim() || undefined };

  return (
    <SignupLayout step={1} invite={inviteMode} signInSearch={search}>
      <PageHeader
        title={inviteMode ? t("cadastro:invite.title") : t("cadastro:account.title")}
        className="mb-0"
      />

      {inviteMode && inviteInfo && (
        <div className="flex items-center gap-3 rounded-card bg-primary-soft p-4">
          <span className="grid size-10 shrink-0 place-items-center rounded-full bg-surface text-primary">
            <Building2 aria-hidden="true" className="size-5" />
          </span>
          <p className="text-body-sm font-semibold text-text">
            {t("convites:public.invited", { company: inviteInfo.companyName, position: inviteInfo.positionName })}
          </p>
        </div>
      )}

      {!inviteMode && choice && (
        <LazyChosenPlanCard
          plan={choice.plan}
          period={choice.period}
          context="register"
          changeHref={changeHref}
          onKeepFree={keepFree}
          busy={busy}
        />
      )}
      <p className="sr-only" role="status" aria-live="polite">
        {announcement}
      </p>

      {formError && (
        <Notice ref={formErrorRef} variant="danger" role="alert" tabIndex={-1}>
          {formError}
        </Notice>
      )}

      {isGoogleSignInEnabled() && (
        <>
          {/* "Criando conta…": `inert` tira o botão do Google (iframe) da ordem de foco e da árvore
              acessível; React 18 não tipa `inert`, então o atributo vai pelo ref */}
          <div
            ref={(element) => {
              element?.toggleAttribute("inert", busy);
            }}
            className={busy ? "pointer-events-none opacity-60" : undefined}
          >
            <GoogleSignInButton text="signup_with" onCredential={(idToken) => void handleGoogle(idToken)} />
          </div>
          <div className="flex items-center gap-3 text-body-sm text-muted before:h-px before:flex-1 before:bg-separator after:h-px after:flex-1 after:bg-separator">
            {t("auth:divider")}
          </div>
        </>
      )}

      <form noValidate onSubmit={(event) => void handleSubmit(event)} className="flex flex-col gap-4">
        {errorCount > 1 && (
          <Notice variant="danger">{t("comum:formErrorsSummary", { count: errorCount })}</Notice>
        )}
        <TextField
          ref={refs.name}
          label={t("cadastro:account.name")}
          name="name"
          autoComplete="name"
          readOnly={busy}
          value={name}
          onChange={(event) => setName(event.target.value)}
          error={errors.name}
        />
        <div className="flex flex-col gap-2">
          <TextField
            ref={refs.email}
            label={t("cadastro:account.email")}
            type="email"
            name="email"
            autoComplete="email"
            inputMode="email"
            readOnly={busy}
            help={
              inviteMode && inviteInfo?.inviteeEmailHint
                ? t("cadastro:invite.emailHint", { hint: inviteInfo.inviteeEmailHint })
                : undefined
            }
            value={email}
            onChange={(event) => {
              setEmail(event.target.value);
              setEmailInUse(false);
            }}
            error={errors.email}
          />
          {emailInUse && errors.email && (
            <div className="flex flex-wrap gap-2">
              <Link
                to={{ pathname: paths.login(), search }}
                state={signInState}
                className={buttonClasses({ variant: "secondary", size: "sm" })}
              >
                <LogIn aria-hidden="true" className="size-4" />
                {t("cadastro:account.emailInUseSignIn")}
              </Link>
              <Link
                to={paths.forgotPassword()}
                state={signInState}
                className={buttonClasses({ variant: "tertiary", size: "sm" })}
              >
                {t("cadastro:account.emailInUseForgot")}
              </Link>
            </div>
          )}
        </div>
        <TextField
          ref={refs.password}
          label={t("cadastro:account.password")}
          name="password"
          autoComplete="new-password"
          revealable
          readOnly={busy}
          help={t("cadastro:account.passwordHelp")}
          value={password}
          onChange={(event) => setPassword(event.target.value)}
          error={errors.password}
        />
        <TextField
          ref={refs.passwordConfirmation}
          label={t("cadastro:account.passwordConfirmation")}
          name="passwordConfirmation"
          autoComplete="new-password"
          revealable
          readOnly={busy}
          value={confirmation}
          onChange={(event) => setConfirmation(event.target.value)}
          onBlur={(event) => {
            const value = event.target.value;
            setErrors((previous) => ({ ...previous, passwordConfirmation: mismatchError(value) }));
          }}
          error={errors.passwordConfirmation}
        />
        <Button
          type="submit"
          fullWidth
          loading={busy}
          loadingText={t("cadastro:account.submitting")}
          aria-disabled={offline || undefined}
          aria-describedby={offline ? offlineId : undefined}
          icon={<UserPlus aria-hidden="true" className="size-5" />}
        >
          {inviteMode ? t("cadastro:invite.submit") : t("cadastro:account.submit")}
        </Button>
        {offline && (
          <p id={offlineId} className="text-caption text-muted">
            {t("cadastro:account.offline")}
          </p>
        )}
      </form>

      {(!desktop || inviteMode) && (
        <p className="text-center text-body-sm">
          {t("cadastro:layout.hasAccount")}{" "}
          <Link
            to={{ pathname: paths.login(), search }}
            state={location.state}
            className="font-bold text-primary underline underline-offset-2"
          >
            {t("cadastro:layout.signIn")}
          </Link>
        </p>
      )}
    </SignupLayout>
  );
};

export default StepAccount;
