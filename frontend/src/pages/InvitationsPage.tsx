import { useEffect, useState } from "react";
import { useSearchParams } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { MailPlus, UserPlus } from "lucide-react";
import { Button } from "../components/Button";
import { ConfirmModal } from "../components/ConfirmModal";
import { EmptyState } from "../components/EmptyState";
import { ErrorState } from "../components/ErrorState";
import { InvitationRow } from "../components/InvitationRow";
import { LoadingState } from "../components/LoadingState";
import { NewInvitationModal } from "../components/NewInvitationModal";
import { PageHeader } from "../components/PageHeader";
import { PeriodFilter } from "../components/PeriodFilter";
import { Select } from "../components/Select";
import { StaleDataNotice } from "../components/StaleDataNotice";
import { useCompany } from "../hooks/useCompany";
import { useConnectivity } from "../hooks/useConnectivity";
import { useInvitations } from "../hooks/useInvitations";
import { usePeriodFilter } from "../hooks/usePeriodFilter";
import { useTeamOptions } from "../hooks/useTeamOptions";
import { toErrorMessage } from "../Services/apiClient";
import type { InvitationInfo, InvitationStatus } from "../types/invitation";
import { DEFAULT_TIME_ZONE } from "../utils/dateTime";
import { notifyError, notifySuccess } from "../utils/notify";

const STATUS_PARAM = "situacao";
const STATUSES: InvitationStatus[] = ["active", "expired", "revoked"];

const isStatus = (value: string | null): value is InvitationStatus =>
  value !== null && (STATUSES as string[]).includes(value);

/**
 * Convites (`/empresa/convites`, mockup invite.html §3–4; US4, FR-019): filtro por mês e
 * situação, gerar (cargo, equipe opcional e validade 1–30 dias), compartilhar (menu nativo, com
 * "Copiar link" como alternativa) e revogar com confirmação. O gerente usa a seção "Convites da
 * equipe" em `/empresa/equipes/:teamId`.
 */
const InvitationsPage = () => {
  const { t } = useTranslation();
  const filter = usePeriodFilter();
  const [searchParams, setSearchParams] = useSearchParams();
  const { activeCompany } = useCompany();
  const { isOnline } = useConnectivity();
  const { invitations, loading, error, stale, fetchedAt, load, revoke } = useInvitations();
  const teamOptions = useTeamOptions();
  const timeZone = activeCompany?.timeZone ?? DEFAULT_TIME_ZONE;
  const rawStatus = searchParams.get(STATUS_PARAM);
  const status = isStatus(rawStatus) ? rawStatus : null;
  const { month, start, end } = filter.query;

  const [newOpen, setNewOpen] = useState(false);
  const [revokeTarget, setRevokeTarget] = useState<InvitationInfo | null>(null);

  useEffect(() => {
    void load({ month, start, end }, status);
  }, [load, month, start, end, status]);

  const setStatus = (value: string) => {
    setSearchParams(
      (previous) => {
        const params = new URLSearchParams(previous);
        if (isStatus(value)) params.set(STATUS_PARAM, value);
        else params.delete(STATUS_PARAM);
        return params;
      },
      { replace: true },
    );
  };

  const handleRevoke = async () => {
    if (!revokeTarget) return;
    try {
      await revoke(revokeTarget.invitationId);
      notifySuccess(t("convites:revoked"));
    } catch (err) {
      notifyError(toErrorMessage(err));
      throw err;
    }
  };

  const offline = !isOnline;

  const newButton = (
    <Button
      size="sm"
      onClick={() => setNewOpen(true)}
      disabled={offline}
      aria-describedby={offline ? "convites-offline" : undefined}
      icon={<UserPlus aria-hidden="true" className="size-5" />}
    >
      {t("convites:new")}
    </Button>
  );

  return (
    <>
      <PageHeader title={t("convites:title")} backTo="/empresa" actions={newButton} />
      {offline && (
        <p id="convites-offline" className="-mt-4 mb-4 text-caption text-muted">
          {t("comum:availableOnline")}
        </p>
      )}

      <div className="mb-4 flex flex-col gap-3 lg:flex-row lg:items-end">
        <PeriodFilter
          filter={filter}
          className="rounded-control border border-separator bg-surface p-0.5 lg:flex-1"
        />
        <Select
          label={t("convites:statusFilter")}
          value={status ?? ""}
          onChange={(event) => setStatus(event.target.value)}
          containerClassName="lg:w-56"
        >
          <option value="">{t("convites:status.all")}</option>
          {STATUSES.map((item) => (
            <option key={item} value={item}>
              {t(`convites:status.${item}`)}
            </option>
          ))}
        </Select>
      </div>

      <StaleDataNotice stale={stale} fetchedAt={fetchedAt} timeZone={timeZone} className="mb-4" />

      {loading && invitations.length === 0 ? (
        <LoadingState lines={5} />
      ) : error && invitations.length === 0 ? (
        <ErrorState message={error} onRetry={() => void load({ month, start, end }, status)} retrying={loading} />
      ) : invitations.length === 0 ? (
        <EmptyState
          icon={MailPlus}
          title={t("convites:empty")}
          description={t("convites:emptyText")}
          action={
            <Button variant="secondary" onClick={() => setNewOpen(true)} disabled={offline}>
              {t("convites:new")}
            </Button>
          }
        />
      ) : (
        <ul className="flex flex-col gap-3">
          {invitations.map((invitation) => (
            <InvitationRow
              key={invitation.invitationId}
              invitation={invitation}
              offline={offline}
              onRevoke={setRevokeTarget}
              showTeam
            />
          ))}
        </ul>
      )}

      <NewInvitationModal open={newOpen} onOpenChange={setNewOpen} teamOptions={teamOptions} />

      <ConfirmModal
        open={revokeTarget !== null}
        onOpenChange={(open) => (open ? undefined : setRevokeTarget(null))}
        onConfirm={handleRevoke}
        title={t("convites:revokeTitle")}
        description={t("convites:revokeDescription", { position: revokeTarget?.position.name ?? "" })}
        confirmLabel={t("convites:revokeConfirm")}
        confirmLoadingLabel={t("convites:revoking")}
        variant="danger"
      />
    </>
  );
};

export default InvitationsPage;
