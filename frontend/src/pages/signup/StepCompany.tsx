import { useId, useRef, useState } from "react";
import type { FormEvent } from "react";
import { Navigate, useNavigate } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { Crown, Link as LinkIcon } from "lucide-react";
import "../../i18n/cadastro";
import { Button } from "../../components/Button";
import { CompanyForm } from "../../components/CompanyForm";
import { PageHeader } from "../../components/PageHeader";
import { TextField } from "../../components/TextField";
import { useAuth } from "../../hooks/useAuth";
import { useConnectivity } from "../../hooks/useConnectivity";
import { useInvitations } from "../../hooks/useInvitations";
import { paths } from "../../routes/paths";
import { isApiError, toErrorMessage } from "../../Services/apiClient";
import { savePendingInvite } from "../../Services/authSession";
import type { CompanyInfo } from "../../types/company";
import { extractInviteToken } from "../../utils/invite";
import { attachCompany, readPlanIntent } from "../../utils/planIntent";
import { SignupLayout } from "./SignupLayout";

/**
 * Passo 3 do assistente (`/signup/company`, components.md §17.4): o formulário de nova empresa
 * (`CompanyForm`, o mesmo de `/companies/new`) e, recolhido abaixo, "Tenho um convite" — aceita o
 * link inteiro (`…/invite/<token>`) ou só o código, confere o convite (`GET /api/invitations/
 * {token}`) e, valendo, encerra o assistente e segue para o aceite (`/invite/:code`).
 */
const StepCompany = () => {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const { isOnline } = useConnectivity();
  const { completeOnboarding, updateOnboarding, refreshMe } = useAuth();
  const { getPublic } = useInvitations();
  const inviteSectionId = useId();
  const inviteTitleId = useId();
  const [inviteOpen, setInviteOpen] = useState(false);
  const [inviteValue, setInviteValue] = useState("");
  const [inviteError, setInviteError] = useState<string | null>(null);
  const [checking, setChecking] = useState(false);
  const [inviteTarget, setInviteTarget] = useState<string | null>(null);
  const inviteInputRef = useRef<HTMLInputElement>(null);

  const handleCreated = (info: CompanyInfo) => {
    // Feature 006: a escolha de plano da landing passa a ser desta empresa (pré-seleção do passo 4)
    if (readPlanIntent()) attachCompany(info.companyId);
    // Sem esperar o `GET me`: o passo 4 já vale; a leitura do servidor confirma em seguida
    updateOnboarding({ step: "plan", companyId: info.companyId });
    void refreshMe().catch(() => undefined);
    navigate(paths.signupPlan(), { replace: true });
  };

  const openInvite = () => {
    setInviteOpen((open) => !open);
    if (!inviteOpen) window.requestAnimationFrame(() => inviteInputRef.current?.focus());
  };

  const handleInvite = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (checking || !isOnline) return;
    const token = extractInviteToken(inviteValue);
    if (!token) {
      setInviteError(t("cadastro:company.errors.inviteFormat"));
      inviteInputRef.current?.focus();
      return;
    }
    setChecking(true);
    setInviteError(null);
    try {
      const info = await getPublic(token);
      if (info.status !== "active") {
        setInviteError(t("cadastro:company.errors.inviteInvalid"));
        setChecking(false);
        inviteInputRef.current?.focus();
        return;
      }
      // A tela do convite aceita sozinha o convite pendente (fluxo atual)
      savePendingInvite(token);
      await completeOnboarding();
      setInviteTarget(paths.invite(token));
    } catch (err) {
      setChecking(false);
      setInviteError(
        isApiError(err) && err.status === 404 ? t("cadastro:company.errors.inviteInvalid") : toErrorMessage(err),
      );
      inviteInputRef.current?.focus();
    }
  };

  if (inviteTarget) return <Navigate to={inviteTarget} replace />;

  return (
    <SignupLayout step={3}>
      <PageHeader title={t("cadastro:company.title")} className="mb-0" />
      <CompanyForm
        submitLabel={t("cadastro:company.submit")}
        submittingLabel={t("cadastro:company.submitting")}
        ownerNoteIcon={Crown}
        onCreated={handleCreated}
        stickyActions
      />

      <div className="flex items-center gap-3 text-body-sm text-muted before:h-px before:flex-1 before:bg-separator after:h-px after:flex-1 after:bg-separator">
        {t("cadastro:company.or")}
      </div>

      <Button
        variant="tertiary"
        className="self-start"
        aria-expanded={inviteOpen}
        aria-controls={inviteOpen ? inviteSectionId : undefined}
        icon={<LinkIcon aria-hidden="true" className="size-5" />}
        onClick={openInvite}
      >
        {t("cadastro:company.haveInvite")}
      </Button>

      {inviteOpen && (
        <section
          id={inviteSectionId}
          aria-labelledby={inviteTitleId}
          className="flex flex-col gap-3 rounded-lg bg-surface-2 p-4"
        >
          <h2 id={inviteTitleId} className="text-title-sm text-text">
            {t("cadastro:company.inviteTitle")}
          </h2>
          <p className="text-body-sm text-muted">{t("cadastro:company.inviteText")}</p>
          <form noValidate onSubmit={(event) => void handleInvite(event)} className="flex flex-col gap-3">
            <TextField
              ref={inviteInputRef}
              label={t("cadastro:company.inviteLabel")}
              name="invite"
              autoComplete="off"
              spellCheck={false}
              className="font-mono"
              help={t("cadastro:company.inviteHelp")}
              value={inviteValue}
              onChange={(event) => {
                setInviteValue(event.target.value);
                setInviteError(null);
              }}
              error={inviteError}
            />
            <Button
              type="submit"
              variant="secondary"
              fullWidth
              loading={checking}
              loadingText={t("cadastro:company.inviteChecking")}
              aria-disabled={!isOnline || undefined}
            >
              {t("cadastro:company.inviteSubmit")}
            </Button>
          </form>
        </section>
      )}
    </SignupLayout>
  );
};

export default StepCompany;
