import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Ban, CircleCheck, Clock, Copy, Mail, Share2, UserCheck } from "lucide-react";
import type { LucideIcon } from "lucide-react";
import { useCompany } from "../hooks/useCompany";
import { useInvitations } from "../hooks/useInvitations";
import { useInviteSharing } from "../hooks/useInviteSharing";
import { hasErrorCode, isApiError, toErrorMessage } from "../Services/apiClient";
import type { InvitationInfo, InvitationStatus } from "../types/invitation";
import { cn } from "../utils/cn";
import { DEFAULT_TIME_ZONE, formatDateTimeShortInZone } from "../utils/dateTime";
import { notifyError, notifySuccess, notifyWarning } from "../utils/notify";
import { Button } from "./Button";

const STATUS_STYLE: Record<InvitationStatus, { icon: LucideIcon; className: string }> = {
  active: { icon: CircleCheck, className: "bg-success-soft text-success" },
  // Feature 004: todas as vagas aceitas
  used: { icon: UserCheck, className: "bg-neutral-soft text-neutral" },
  expired: { icon: Clock, className: "bg-neutral-soft text-neutral" },
  revoked: { icon: Ban, className: "bg-danger-soft text-danger" },
};

export interface InvitationRowProps {
  invitation: InvitationInfo;
  /** Sem conexão: "Revogar" desabilitado */
  offline: boolean;
  /** Abre a confirmação de revogar */
  onRevoke: (invitation: InvitationInfo) => void;
  /** Mostra "Equipe: …" (lista geral de convites) */
  showTeam?: boolean;
  /** Nível do título do cargo (3 dentro de uma seção com `h2`) */
  headingLevel?: 2 | 3;
  /**
   * `card` (padrão): cartão próprio, para a lista geral de convites. `row`: linha de uma lista
   * dentro de outro cartão (ex.: "Convites da equipe"), sem borda, sombra nem raio, separada por
   * divisória da lista; as ações ficam numa só linha, que quebra só se faltar espaço (REVIEW
   * T065, A-6)
   */
  appearance?: "card" | "row";
  className?: string;
  /** "Reenviar email" recusado com `409 invitation_not_active`: a lista recarrega (feature 007) */
  onNotActive?: () => void;
}

/**
 * Convite na lista (components.md §11 "InvitationRow"): cargo + selo de situação, validade,
 * aceites e, se pedido, a equipe; ações "Compartilhar", "Copiar link" e "Revogar" só no ativo.
 */
export const InvitationRow = ({
  invitation,
  offline,
  onRevoke,
  showTeam = false,
  headingLevel = 2,
  appearance = "card",
  className,
  onNotActive,
}: InvitationRowProps) => {
  const isRow = appearance === "row";
  const { t } = useTranslation();
  const { activeCompany } = useCompany();
  const { share, copy, shareSupported } = useInviteSharing();
  const { sendEmail } = useInvitations();
  const [resending, setResending] = useState(false);
  const timeZone = activeCompany?.timeZone ?? DEFAULT_TIME_ZONE;
  const style = STATUS_STYLE[invitation.status];
  const StatusIcon = style.icon;
  const active = invitation.status === "active";
  const Heading = headingLevel === 3 ? "h3" : "h2";

  // Feature 007 (§17.11): convite com email — linha do envio e "Reenviar email" (só ativo)
  const inviteeEmail = invitation.inviteeEmail ?? null;
  const emailLine = (): string => {
    if (!inviteeEmail) return "";
    if (!invitation.emailSentAt) return t("convites:emailPending", { email: inviteeEmail });
    const sent = formatDateTimeShortInZone(invitation.emailSentAt, timeZone);
    return t("convites:emailSentAt", { email: inviteeEmail, date: sent.date, time: sent.time });
  };

  const handleResend = async () => {
    if (!inviteeEmail || resending || offline) return;
    setResending(true);
    try {
      await sendEmail(invitation.invitationId);
      notifySuccess(t("convites:resent", { email: inviteeEmail }));
    } catch (err) {
      // 429 `invitation_email_too_soon { retryAfterSeconds }`
      if (isApiError(err) && err.status === 429) {
        notifyWarning(t("convites:resendTooSoon", { seconds: err.retryAfterSeconds ?? 60 }));
      } else if (hasErrorCode(err, "invitation_not_active")) {
        notifyError(t("convites:notActive"));
        onNotActive?.();
      } else {
        notifyError(toErrorMessage(err));
      }
    } finally {
      setResending(false);
    }
  };

  const describe = (): string => {
    const expires = formatDateTimeShortInZone(invitation.expiresAt, timeZone).date;
    const createdOn = formatDateTimeShortInZone(invitation.createdAt, timeZone).date;
    // Feature 004: "1 de 3 usos" (convites antigos sem `maxUses` mantêm "N pessoas aceitaram")
    const accepted =
      typeof invitation.maxUses === "number"
        ? t("convites:uses", { used: invitation.acceptedCount, count: invitation.maxUses })
        : t("convites:accepted", { count: invitation.acceptedCount });
    const parts =
      invitation.status === "active"
        ? [t("convites:validUntil", { date: expires }), accepted, t("convites:createdOn", { date: createdOn })]
        : invitation.status === "expired"
          ? [t("convites:expiredOn", { date: expires }), accepted]
          : invitation.status === "used"
            ? // Esgotado: os usos vêm primeiro, como nos ativos (mockup plan-limits var. 5, REVIEW T050, A-10)
              [accepted, t("convites:createdOn", { date: createdOn })]
            : [t("convites:createdOn", { date: createdOn }), accepted];
    return parts.join(" · ");
  };

  return (
    <li
      className={cn(
        isRow
          ? "flex flex-col gap-1.5 px-4 py-3.5"
          : "overflow-hidden rounded-card border border-separator bg-surface shadow-sm",
        className,
      )}
    >
      <div className={cn("flex flex-col gap-1", !isRow && "px-4 py-3.5")}>
        <div className="flex flex-wrap items-center gap-2">
          <Heading className="text-title-sm text-text">{invitation.position.name}</Heading>
          <span className={cn("inline-flex h-6 items-center gap-1 rounded-sm px-2 text-caption font-semibold", style.className)}>
            <StatusIcon aria-hidden="true" className="size-3.5" />
            {t(`convites:status.${invitation.status}`)}
          </span>
        </div>
        {showTeam && invitation.team && (
          <p className="text-body-sm text-text">{t("convites:teamLine", { team: invitation.team.name })}</p>
        )}
        <p className="text-body-sm text-muted">{describe()}</p>
        {inviteeEmail && (
          <p className="flex items-start gap-1.5 text-caption text-muted [overflow-wrap:anywhere]">
            <Mail aria-hidden="true" className="mt-0.5 size-4 shrink-0" />
            {emailLine()}
          </p>
        )}
      </div>
      {active && (
        <div
          className={cn(
            "flex flex-wrap items-center",
            // Linha: o texto dos botões terciários (px-3) alinha com o conteúdo acima
            isRow ? "-mx-3 gap-x-0.5" : "gap-1 border-t border-separator px-2 py-1.5",
          )}
        >
          {shareSupported && (
            <Button
              variant="tertiary"
              size="sm"
              aria-label={t("convites:shareLabel", { position: invitation.position.name })}
              onClick={() => void share(invitation)}
              icon={<Share2 aria-hidden="true" className="size-4" />}
            >
              {t("convites:shareButton")}
            </Button>
          )}
          <Button
            variant="tertiary"
            size="sm"
            aria-label={t("convites:copyLabel", { position: invitation.position.name })}
            onClick={() => void copy(invitation)}
            icon={<Copy aria-hidden="true" className="size-4" />}
          >
            {t("convites:copy")}
          </Button>
          {inviteeEmail && (
            <Button
              variant="tertiary"
              size="sm"
              loading={resending}
              loadingText={t("convites:resending")}
              aria-disabled={offline || undefined}
              aria-label={
                resending ? undefined : t("convites:resendLabel", { position: invitation.position.name, email: inviteeEmail })
              }
              onClick={() => void handleResend()}
              icon={<Mail aria-hidden="true" className="size-4" />}
            >
              {t("convites:resend")}
            </Button>
          )}
          <Button
            variant="danger-ghost"
            size="sm"
            className="ml-auto"
            disabled={offline}
            aria-label={t("convites:revokeLabel", { position: invitation.position.name })}
            onClick={() => onRevoke(invitation)}
          >
            {t("convites:revoke")}
          </Button>
        </div>
      )}
    </li>
  );
};

export default InvitationRow;
