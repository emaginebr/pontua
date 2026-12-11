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
import { PlanUsage } from "../components/PlanUsage";
import { StaleDataNotice } from "../components/StaleDataNotice";
import { UpgradeLink } from "../components/UpgradeLink";
import { useCompany } from "../hooks/useCompany";
import { useConnectivity } from "../hooks/useConnectivity";
import { useInvitations } from "../hooks/useInvitations";
import { usePeriodFilter } from "../hooks/usePeriodFilter";
import { useRole } from "../hooks/useRole";
import { useTeamOptions } from "../hooks/useTeamOptions";
import { QUERY, paths } from "../routes/paths";
import { toErrorMessage } from "../Services/apiClient";
import type { InvitationInfo, InvitationStatus } from "../types/invitation";
import { DEFAULT_TIME_ZONE } from "../utils/dateTime";
import { notifyError, notifySuccess } from "../utils/notify";
import { freeSeats, isCompanyBlocked, planOf } from "../utils/plan";
import { BlockedReason } from "../components/BlockedReason";

const STATUS_PARAM = QUERY.status;
const STATUSES: InvitationStatus[] = ["active", "used", "expired", "revoked"];

const isStatus = (value: string | null): value is InvitationStatus =>
  value !== null && (STATUSES as string[]).includes(value);

/**
 * Convites (`/company/invitations`, mockup invite.html §3–4; US4, FR-019): filtro por mês e
 * situação, gerar (cargo, equipe opcional e validade 1–30 dias), compartilhar (menu nativo, com
 * "Copiar link" como alternativa) e revogar com confirmação. O gerente usa a seção "Convites da
 * equipe" em `/company/teams/:teamId`.
 */
const InvitationsPage = () => {
  const { t } = useTranslation();
  const filter = usePeriodFilter();
  const [searchParams, setSearchParams] = useSearchParams();
  const { activeCompany, reloadActiveCompany } = useCompany();
  const { isOwner } = useRole();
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
      // Revogar libera as vagas reservadas: atualiza `company.plan`
      void reloadActiveCompany();
    } catch (err) {
      notifyError(toErrorMessage(err));
      throw err;
    }
  };

  const offline = !isOnline;
  // Feature 004: vagas do plano (membros + vagas reservadas em convites ≥ limite = sem vagas)
  const plan = planOf(activeCompany);
  const seats = plan ? freeSeats(plan.limits.maxMembers, plan.usage) : null;
  const noSeats = seats !== null && seats <= 0;
  // Feature 005: empresa bloqueada por falta de pagamento — gerar convite fica indisponível
  const companyBlocked = isCompanyBlocked(activeCompany);
  const createDisabled = noSeats || companyBlocked;
  const openNew = () => {
    if (!createDisabled) setNewOpen(true);
  };

  // Sem vagas: o motivo e o caminho de upgrade ficam na mesma coluna do botão bloqueado, colados a
  // ele nas duas larguras (components.md §13.10, REVIEW T050, A-4 — igual ao TeamsPage)
  const newButton = (
    <div className="flex flex-col gap-1 lg:items-end">
      <Button
        size="sm"
        onClick={openNew}
        disabled={offline}
        aria-disabled={createDisabled || undefined}
        aria-describedby={
          companyBlocked ? "convites-bloqueio" : noSeats ? "convites-sem-vagas" : offline ? "convites-offline" : undefined
        }
        icon={<UserPlus aria-hidden="true" className="size-5" />}
      >
        {t("convites:new")}
      </Button>
      {companyBlocked ? (
        <BlockedReason id="convites-bloqueio" />
      ) : plan && noSeats ? (
        <div className="flex flex-col lg:items-end">
          <p id="convites-sem-vagas" className="text-caption text-muted lg:max-w-[320px] lg:text-right">
            {plan.usage.reservedSeats > 0
              ? t("plano:limit.noSeats", {
                  members: plan.usage.members,
                  reserved: plan.usage.reservedSeats,
                  limit: plan.limits.maxMembers ?? 0,
                })
              : t("plano:limit.noSeatsNoReserved", {
                  members: plan.usage.members,
                  limit: plan.limits.maxMembers ?? 0,
                })}
          </p>
          <UpgradeLink canManage={isOwner} align="end" />
        </div>
      ) : (
        offline && (
          <p id="convites-offline" className="text-caption text-muted">
            {t("comum:availableOnline")}
          </p>
        )
      )}
    </div>
  );

  return (
    <>
      <PageHeader title={t("convites:title")} backTo={paths.company()} actions={newButton} />
      {plan && (
        <PlanUsage
          kind="members"
          used={plan.usage.members}
          reserved={plan.usage.reservedSeats}
          limit={plan.limits.maxMembers}
          className="mb-4"
        />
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
              {t(`convites:statusOptions.${item}`)}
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
            noSeats ? undefined : (
              <Button variant="secondary" onClick={openNew} disabled={offline}>
                {t("convites:new")}
              </Button>
            )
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
              onNotActive={() => void load({ month, start, end }, status)}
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
