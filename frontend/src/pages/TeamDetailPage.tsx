import { useCallback, useEffect, useMemo, useState } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { useTranslation } from "react-i18next";
import {
  BriefcaseBusiness,
  Ellipsis,
  History,
  Lock,
  MapPin,
  Pencil,
  ShieldCheck,
  ShieldPlus,
  Trash2,
  UserMinus,
  UserPlus,
  Users,
} from "lucide-react";
import { Avatar } from "../components/Avatar";
import { Button } from "../components/Button";
import { buttonClasses } from "../components/buttonStyles";
import type { ChangePositionTarget } from "../components/ChangePositionModal";
import { ConfirmModal } from "../components/ConfirmModal";
import { EmptyState } from "../components/EmptyState";
import { ErrorState } from "../components/ErrorState";
import { InvitationRow } from "../components/InvitationRow";
import { LoadingState } from "../components/LoadingState";
import { LazyChangePositionModal, LazyMemberPickerModal, LazyNewInvitationModal } from "../components/lazyModals";
import { Modal, ModalBody, ModalContent, ModalHeader, ModalTitle } from "../components/Modal";
import { Notice } from "../components/Notice";
import { PageHeader } from "../components/PageHeader";
import { SearchField } from "../components/SearchField";
import { StaleDataNotice } from "../components/StaleDataNotice";
import { LazyDeleteTeamModal, LazyTeamFormModal } from "../components/lazyModals";
import { useCompany } from "../hooks/useCompany";
import { useConnectivity } from "../hooks/useConnectivity";
import { useInvitations } from "../hooks/useInvitations";
import { useIsDesktop } from "../hooks/useMediaQuery";
import { useRole } from "../hooks/useRole";
import { useTeam } from "../hooks/useTeam";
import { paths } from "../routes/paths";
import { isApiError, toErrorMessage } from "../Services/apiClient";
import type { InvitationInfo } from "../types/invitation";
import type { TeamCollaboratorInfo, TeamDetail, TeamManagerInfo } from "../types/team";
import { DEFAULT_TIME_ZONE, addDays, formatYmdNumeric, toYmdInZone, todayInZone } from "../utils/dateTime";
import { cn } from "../utils/cn";
import { INVITE_MAX_DAYS } from "../utils/invitationLimits";
import { notifyError, notifySuccess } from "../utils/notify";
import { joinNames, matchesSearch } from "../utils/search";

/** A partir de quantos colaboradores aparece a busca (components.md §12.11). */
const SEARCH_THRESHOLD = 10;

const SECTION = "overflow-hidden rounded-card border border-separator bg-surface shadow-sm";
const SECTION_HEAD = "flex min-h-14 flex-wrap items-center justify-between gap-2 border-b border-separator px-4 py-2";

/**
 * Gestão da equipe (`/company/teams/:teamId`, mockup teams.html 4–7; US2, FR-005–FR-010):
 * colaboradores (com as outras equipes de cada um), incluir pelo `MemberPickerModal`, remover e
 * trocar cargo (ações visíveis ≥ 1024; no celular numa folha "⋯"); gerentes — o responsável
 * designa e remove; o gerente vê a lista sem essas ações e não troca o cargo de si, do
 * responsável nem de outro gerente da equipe (FR-014); convites da equipe (gerar, copiar,
 * compartilhar, revogar — US3).
 */
const TeamDetailPage = () => {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const { teamId: rawId } = useParams();
  const teamId = Number(rawId);
  const invalidId = !Number.isInteger(teamId) || teamId <= 0;
  const { activeCompany } = useCompany();
  const { isOnline } = useConnectivity();
  const { isOwner, managedTeams } = useRole();
  const { selected, stale, fetchedAt, get, rename, remove, addMembers, removeMember, addManager, removeManager } = useTeam();
  const {
    invitations,
    loading: invitesLoading,
    error: invitesError,
    load: loadInvites,
    revoke,
  } = useInvitations();
  const isDesktop = useIsDesktop();
  const timeZone = activeCompany?.timeZone ?? DEFAULT_TIME_ZONE;
  const myMemberId = activeCompany?.myAccess.memberId ?? null;
  const offline = !isOnline;

  const [loading, setLoading] = useState(!invalidId);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [search, setSearch] = useState("");
  const [pickerOpen, setPickerOpen] = useState(false);
  const [managerPickerOpen, setManagerPickerOpen] = useState(false);
  const [removeTarget, setRemoveTarget] = useState<TeamCollaboratorInfo | null>(null);
  const [managerTarget, setManagerTarget] = useState<TeamManagerInfo | null>(null);
  const [menuOpen, setMenuOpen] = useState(false);
  const [renameOpen, setRenameOpen] = useState(false);
  const [deleteOpen, setDeleteOpen] = useState(false);
  const [actionsTarget, setActionsTarget] = useState<TeamCollaboratorInfo | null>(null);
  const [positionTarget, setPositionTarget] = useState<ChangePositionTarget | null>(null);
  const [inviteOpen, setInviteOpen] = useState(false);
  const [revokeTarget, setRevokeTarget] = useState<InvitationInfo | null>(null);

  const team: TeamDetail | null = selected?.teamId === teamId ? selected : null;
  /** Responsável ou gerente desta equipe: inclui e remove colaboradores, troca cargo, convida (🛡) */
  const managesThis = isOwner || managedTeams.some((item) => item.teamId === teamId);
  const ownerMemberId = activeCompany?.owner.memberId ?? null;
  const today = todayInZone(timeZone);
  const invitesFrom = addDays(today, -(INVITE_MAX_DAYS - 1));
  const teamInvitations = invitations.filter((item) => item.team?.teamId === teamId && item.status === "active");

  const loadInvitations = useCallback(() => {
    if (invalidId) return Promise.resolve();
    return loadInvites({ start: invitesFrom, end: today }, "active", teamId);
  }, [invalidId, loadInvites, invitesFrom, today, teamId]);

  useEffect(() => {
    if (managesThis) void loadInvitations();
  }, [managesThis, loadInvitations]);

  const load = useCallback(async () => {
    if (invalidId) return;
    try {
      setLoading(true);
      setLoadError(null);
      await get(teamId);
    } catch (err) {
      setLoadError(
        isApiError(err) && (err.status === 403 || err.status === 404) ? t("equipes:detail.notFoundText") : toErrorMessage(err),
      );
    } finally {
      setLoading(false);
    }
  }, [invalidId, get, teamId, t]);

  useEffect(() => {
    void load();
  }, [load]);

  const collaborators = useMemo(
    () => (team?.collaborators ?? []).filter((item) => matchesSearch(item.name, search)),
    [team, search],
  );
  const collaboratorIds = useMemo(() => new Set(team?.collaborators.map((item) => item.memberId) ?? []), [team]);
  const managerIds = useMemo(() => team?.managers.map((item) => item.memberId) ?? [], [team]);

  const handleAddMembers = async (memberIds: number[]) => {
    if (!team) return;
    await addMembers(team.teamId, memberIds);
    notifySuccess(t("equipes:detail.included", { count: memberIds.length, team: team.name }));
  };

  const handleAddManager = async (memberIds: number[]) => {
    const memberId = memberIds[0];
    if (!team || memberId === undefined) return;
    const detail = await addManager(team.teamId, memberId);
    const name = detail.managers.find((item) => item.memberId === memberId)?.name ?? "";
    notifySuccess(t("equipes:detail.managerAdded", { name, team: team.name }));
  };

  const handleRemoveMember = async () => {
    if (!team || !removeTarget) return;
    try {
      await removeMember(team.teamId, removeTarget.memberId);
      notifySuccess(t("equipes:detail.removed", { name: removeTarget.name, team: team.name }));
    } catch (err) {
      notifyError(toErrorMessage(err));
      throw err;
    }
  };

  const handleRemoveManager = async () => {
    if (!team || !managerTarget) return;
    try {
      await removeManager(team.teamId, managerTarget.memberId);
      notifySuccess(t("equipes:detail.managerRemoved", { name: managerTarget.name, team: team.name }));
    } catch (err) {
      notifyError(toErrorMessage(err));
      throw err;
    }
  };

  const handleDelete = async () => {
    if (!team) return;
    try {
      await remove(team.teamId);
      notifySuccess(t("equipes:deleted", { name: team.name }));
      navigate(paths.teams(), { replace: true });
    } catch (err) {
      notifyError(toErrorMessage(err));
      throw err;
    }
  };

  const firstName = (name: string): string => name.split(" ")[0] ?? name;

  /**
   * FR-014: o gerente não troca o próprio cargo, o do responsável nem o de outro gerente desta
   * equipe — a ação fica visível e desabilitada com o motivo (o servidor responde 403 nos
   * demais casos, como gerente de outra equipe que ele também gerencia).
   */
  const positionBlockedReason = (item: TeamCollaboratorInfo): string | null => {
    if (isOwner) return null;
    if (item.memberId === myMemberId) return t("membros:position.blocked.self");
    if (item.memberId === ownerMemberId) return t("membros:position.blocked.owner");
    if (item.isManager || team?.managers.some((manager) => manager.memberId === item.memberId))
      return t("membros:position.blocked.teamManager");
    return null;
  };

  const openChangePosition = (item: TeamCollaboratorInfo) => {
    setActionsTarget(null);
    setPositionTarget({ memberId: item.memberId, name: item.name, positionId: item.position?.positionId ?? null });
  };

  /** O cargo aparece no detalhe da equipe: recarrega depois da troca (falha não desfaz a troca). */
  const handlePositionChanged = () => {
    void get(teamId).catch(() => undefined);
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

  if (invalidId || (!team && loadError)) {
    return (
      <>
        <PageHeader title={t("equipes:detail.title")} backTo={paths.teams()} />
        <ErrorState
          title={invalidId ? t("equipes:detail.notFound") : undefined}
          message={invalidId ? t("equipes:detail.notFoundText") : loadError}
          onRetry={invalidId ? undefined : () => void load()}
          retrying={loading}
        />
      </>
    );
  }

  if (!team) {
    return (
      <>
        <PageHeader title={t("equipes:detail.title")} backTo={paths.teams()} />
        <LoadingState lines={8} label={t("equipes:loading")} />
      </>
    );
  }

  const collaboratorCaption = (item: TeamCollaboratorInfo): string => {
    const parts = [item.position?.name ?? t("equipes:picker.noPosition")];
    if (item.otherTeams.length > 0) parts.push(t("equipes:picker.alsoIn", { teams: joinNames(item.otherTeams) }));
    return parts.join(" · ");
  };

  const managerCaption = (item: TeamManagerInfo): string => {
    const date = formatYmdNumeric(toYmdInZone(item.assignedAt, timeZone));
    const assigned = item.assignedBy
      ? t("equipes:detail.assignedBy", { name: item.assignedBy, date })
      : t("equipes:detail.assignedAt", { date });
    return collaboratorIds.has(item.memberId) ? assigned : `${t("equipes:detail.notCollaborator")} · ${assigned}`;
  };

  const removeDescription = (item: TeamCollaboratorInfo): string => {
    const base =
      item.otherTeams.length > 0
        ? t("equipes:detail.removeStays", { teams: joinNames(item.otherTeams) })
        : t("equipes:detail.removeNoTeam");
    return item.isManager ? `${base} ${t("equipes:detail.removeStillManager", { name: firstName(item.name), team: team.name })}` : base;
  };

  const youSuffix = (memberId: number) => (memberId === myMemberId ? ` ${t("membros:you")}` : "");

  return (
    <>
      <PageHeader
        title={team.name}
        subtitle={
          <>
            {`${t("equipes:collaborators", { count: team.collaborators.length })} · ${t("equipes:managers", {
              count: team.managers.length,
            })}`}
            {team.region && (
              <>
                {" · "}
                <MapPin aria-hidden="true" className="mr-1 inline size-3.5 align-[-2px]" />
                {t("equipes:regionName", { name: team.region.name })}
              </>
            )}
          </>
        }
        backTo={paths.teams()}
        actions={
          isOwner ? (
            <Button
              variant="secondary"
              size="sm"
              disabled={offline}
              onClick={() => setMenuOpen(true)}
              icon={<Ellipsis aria-hidden="true" className="size-5" />}
            >
              {t("equipes:actions.title")}
            </Button>
          ) : undefined
        }
      />
      <StaleDataNotice stale={stale} fetchedAt={fetchedAt} timeZone={timeZone} className="mb-4" />

      <div className="grid gap-4 lg:grid-cols-[minmax(0,1fr)_360px] lg:items-start lg:gap-6">
        <section aria-labelledby="equipe-colaboradores" className={SECTION}>
          <div className={SECTION_HEAD}>
            <h2 id="equipe-colaboradores" className="text-title-sm text-text">
              {t("equipes:detail.collaboratorsTitle")}
            </h2>
            {managesThis && (
              <Button
                variant="secondary"
                size="sm"
                disabled={offline}
                aria-describedby={offline ? "equipe-offline" : undefined}
                onClick={() => setPickerOpen(true)}
                icon={<UserPlus aria-hidden="true" className="size-4" />}
              >
                {t("equipes:detail.include")}
              </Button>
            )}
          </div>
          {offline && (
            <p id="equipe-offline" className="px-4 pt-2 text-caption text-muted">
              {t("comum:availableOnline")}
            </p>
          )}
          {team.collaborators.length > SEARCH_THRESHOLD && (
            <div className="px-4 pt-3">
              <SearchField
                label={t("equipes:search.collaborator")}
                placeholder={t("equipes:search.placeholder")}
                value={search}
                onChange={setSearch}
              />
              <p className="sr-only" aria-live="polite">
                {search.trim() ? t("equipes:search.found", { count: collaborators.length, term: search.trim() }) : ""}
              </p>
            </div>
          )}
          {team.collaborators.length === 0 ? (
            <EmptyState
              icon={UserPlus}
              title={t("equipes:detail.emptyCollaborators")}
              action={
                managesThis ? (
                  <Button variant="secondary" size="sm" disabled={offline} onClick={() => setPickerOpen(true)}>
                    {t("equipes:detail.include")}
                  </Button>
                ) : undefined
              }
            />
          ) : collaborators.length === 0 ? (
            <EmptyState
              icon={Users}
              title={t("equipes:search.empty", { term: search.trim() })}
              action={
                <Button variant="secondary" size="sm" onClick={() => setSearch("")}>
                  {t("equipes:search.clear")}
                </Button>
              }
            />
          ) : (
            <ul aria-label={t("equipes:detail.collaboratorsTitle")} className="divide-y divide-separator">
              {collaborators.map((item) => (
                <li key={item.memberId} className="flex min-h-16 flex-wrap items-center gap-3 py-2.5 pr-2 pl-4">
                  <Avatar name={item.name} />
                  <span className="flex min-w-0 flex-1 flex-col">
                    <span className="font-[650] break-words text-text">
                      {item.name}
                      {youSuffix(item.memberId)}
                    </span>
                    <span className="text-caption text-muted">
                      {collaboratorCaption(item)}
                      {item.isManager && (
                        <>
                          {" · "}
                          <ShieldCheck aria-hidden="true" className="inline size-3.5 align-[-2px] text-success" />{" "}
                          {t("comum:roles.manager")}
                        </>
                      )}
                    </span>
                  </span>
                  {managesThis && isDesktop && (
                    <span className="flex flex-wrap items-start gap-1">
                      <span className="flex flex-col items-end">
                        <Button
                          variant="tertiary"
                          size="sm"
                          disabled={offline || positionBlockedReason(item) !== null}
                          aria-label={t("equipes:detail.changePositionLabel", { name: item.name })}
                          aria-describedby={positionBlockedReason(item) ? `cargo-motivo-${item.memberId}` : undefined}
                          onClick={() => openChangePosition(item)}
                          icon={
                            positionBlockedReason(item) ? (
                              <Lock aria-hidden="true" className="size-4" />
                            ) : (
                              <BriefcaseBusiness aria-hidden="true" className="size-4" />
                            )
                          }
                        >
                          {t("equipes:detail.changePosition")}
                        </Button>
                        {positionBlockedReason(item) && (
                          <span id={`cargo-motivo-${item.memberId}`} className="max-w-56 px-3 text-right text-caption text-muted">
                            {positionBlockedReason(item)}
                          </span>
                        )}
                      </span>
                      <Button
                        variant="danger-ghost"
                        size="sm"
                        disabled={offline}
                        aria-label={t("equipes:detail.removeLabel", { name: item.name })}
                        onClick={() => setRemoveTarget(item)}
                        icon={<UserMinus aria-hidden="true" className="size-4" />}
                      >
                        {t("equipes:detail.remove")}
                      </Button>
                    </span>
                  )}
                  {managesThis && !isDesktop && (
                    <Button
                      variant="icon"
                      aria-label={t("equipes:detail.actionsLabel", { name: item.name })}
                      onClick={() => setActionsTarget(item)}
                      icon={<Ellipsis aria-hidden="true" className="size-5" />}
                    />
                  )}
                </li>
              ))}
            </ul>
          )}
        </section>

        <div className="flex min-w-0 flex-col gap-4">
        <section aria-labelledby="equipe-gerentes" className={SECTION}>
          <div className={SECTION_HEAD}>
            <h2 id="equipe-gerentes" className="text-title-sm text-text">
              {t("equipes:detail.managersTitle")}
            </h2>
            {isOwner && (
              <Button
                variant="secondary"
                size="sm"
                disabled={offline}
                aria-describedby={offline ? "equipe-offline" : undefined}
                onClick={() => setManagerPickerOpen(true)}
                icon={<ShieldPlus aria-hidden="true" className="size-4" />}
              >
                {t("equipes:detail.designate")}
              </Button>
            )}
          </div>
          {team.managers.length === 0 ? (
            <div className="p-4">
              <Notice variant="warning">{isOwner ? t("equipes:detail.noManagersOwner") : t("equipes:noManager")}</Notice>
            </div>
          ) : (
            <ul aria-label={t("equipes:detail.managersTitle")} className="divide-y divide-separator">
              {team.managers.map((item) => (
                <li
                  key={item.memberId}
                  // A-5: `pr-2` só quando há o botão "Remover"; sem ele a legenda não encosta na borda
                  className={cn("flex min-h-16 flex-wrap items-center gap-3 py-2.5 pl-4", isOwner ? "pr-2" : "pr-4")}
                >
                  <ShieldCheck aria-hidden="true" className="size-5 shrink-0 text-success" />
                  <span className="flex min-w-0 flex-1 flex-col">
                    <span className="font-[650] break-words text-text">
                      {item.name}
                      {youSuffix(item.memberId)}
                    </span>
                    <span className="text-caption text-muted">{managerCaption(item)}</span>
                  </span>
                  {isOwner && (
                    <Button
                      variant="danger-ghost"
                      size="sm"
                      disabled={offline}
                      aria-label={t("equipes:detail.removeManagerLabel", { name: item.name })}
                      onClick={() => setManagerTarget(item)}
                    >
                      {t("equipes:detail.remove")}
                    </Button>
                  )}
                </li>
              ))}
            </ul>
          )}
          {!isOwner && <p className="px-4 pb-3.5 text-caption text-muted">{t("equipes:detail.onlyOwnerDesignates")}</p>}
        </section>

        {managesThis && (
          <section aria-labelledby="equipe-convites" className={SECTION}>
            <div className={SECTION_HEAD}>
              <h2 id="equipe-convites" className="text-title-sm text-text">
                {t("equipes:invites.title")}
              </h2>
              <Button
                size="sm"
                disabled={offline}
                aria-describedby={offline ? "equipe-offline" : undefined}
                onClick={() => setInviteOpen(true)}
                icon={<UserPlus aria-hidden="true" className="size-4" />}
              >
                {t("convites:new")}
              </Button>
            </div>
            {invitesLoading && teamInvitations.length === 0 ? (
              <LoadingState lines={3} className="px-4" />
            ) : invitesError && teamInvitations.length === 0 ? (
              <ErrorState message={invitesError} onRetry={() => void loadInvitations()} retrying={invitesLoading} />
            ) : teamInvitations.length === 0 ? (
              <p className="px-4 py-3.5 text-body-sm text-muted">{t("equipes:invites.empty")}</p>
            ) : (
              // A-6: linhas da lista separadas por divisória, sem cartão dentro do cartão
              <ul aria-label={t("equipes:invites.title")} className="divide-y divide-separator">
                {teamInvitations.map((invitation) => (
                  <InvitationRow
                    key={invitation.invitationId}
                    invitation={invitation}
                    offline={offline}
                    onRevoke={setRevokeTarget}
                    onNotActive={() => void loadInvitations()}
                    headingLevel={3}
                    appearance="row"
                  />
                ))}
              </ul>
            )}
          </section>
        )}
        </div>
      </div>

      <LazyMemberPickerModal
        open={pickerOpen}
        onOpenChange={setPickerOpen}
        teamId={team.teamId}
        teamName={team.name}
        mode="multiple"
        source="candidates"
        onConfirm={handleAddMembers}
      />

      {isOwner && (
        <LazyMemberPickerModal
          open={managerPickerOpen}
          onOpenChange={setManagerPickerOpen}
          teamId={team.teamId}
          teamName={team.name}
          mode="single"
          source="activeMembers"
          excludeIds={managerIds}
          onConfirm={handleAddManager}
        />
      )}

      <ConfirmModal
        open={removeTarget !== null}
        onOpenChange={(open) => (open ? undefined : setRemoveTarget(null))}
        onConfirm={handleRemoveMember}
        title={removeTarget ? t("equipes:detail.removeTitle", { name: removeTarget.name, team: team.name }) : ""}
        description={removeTarget ? removeDescription(removeTarget) : undefined}
        confirmLabel={t("equipes:detail.removeConfirm")}
        confirmLoadingLabel={t("equipes:detail.removing")}
        confirmIcon={<UserMinus aria-hidden="true" className="size-5" />}
        variant="danger"
      />

      <ConfirmModal
        open={managerTarget !== null}
        onOpenChange={(open) => (open ? undefined : setManagerTarget(null))}
        onConfirm={handleRemoveManager}
        title={managerTarget ? t("equipes:detail.removeManagerTitle", { name: managerTarget.name }) : ""}
        description={
          managerTarget
            ? t("equipes:detail.removeManagerText", { name: firstName(managerTarget.name), team: team.name })
            : undefined
        }
        confirmLabel={t("equipes:detail.removeManagerConfirm")}
        confirmLoadingLabel={t("equipes:detail.removing")}
        variant="danger"
      />

      {/* Celular: ações do colaborador numa folha (mockup teams.html 5) */}
      <Modal open={actionsTarget !== null} onOpenChange={(open) => (open ? undefined : setActionsTarget(null))}>
        <ModalContent aria-describedby={undefined}>
          <ModalHeader>
            <ModalTitle>{actionsTarget ? t("equipes:detail.actionsLabel", { name: actionsTarget.name }) : ""}</ModalTitle>
          </ModalHeader>
          {actionsTarget && (
            <ModalBody>
              <div className="flex flex-col gap-1">
                <Button
                  variant="secondary"
                  fullWidth
                  className="justify-start"
                  disabled={offline || positionBlockedReason(actionsTarget) !== null}
                  aria-describedby={positionBlockedReason(actionsTarget) ? "acoes-cargo-motivo" : undefined}
                  onClick={() => openChangePosition(actionsTarget)}
                  icon={
                    positionBlockedReason(actionsTarget) ? (
                      <Lock aria-hidden="true" className="size-5" />
                    ) : (
                      <BriefcaseBusiness aria-hidden="true" className="size-5" />
                    )
                  }
                >
                  {t("equipes:detail.changePosition")}
                </Button>
                {positionBlockedReason(actionsTarget) && (
                  <p id="acoes-cargo-motivo" className="px-1 text-caption text-muted">
                    {positionBlockedReason(actionsTarget)}
                  </p>
                )}
              </div>
              <Link
                to={paths.collaboratorPunches(team.teamId, actionsTarget.memberId)}
                className={buttonClasses({ variant: "secondary", fullWidth: true, className: "justify-start" })}
              >
                <History aria-hidden="true" className="size-5" />
                {t("equipes:detail.viewPunches")}
              </Link>
              <div className="flex flex-col gap-1">
                <Button
                  variant="danger-ghost"
                  fullWidth
                  className="justify-start"
                  disabled={offline}
                  onClick={() => {
                    setRemoveTarget(actionsTarget);
                    setActionsTarget(null);
                  }}
                  icon={<UserMinus aria-hidden="true" className="size-5" />}
                >
                  {t("equipes:detail.removeConfirm")}
                </Button>
                {actionsTarget.isManager && (
                  <p className="px-1 text-caption text-muted">
                    {t("equipes:detail.removeStillManager", { name: firstName(actionsTarget.name), team: team.name })}
                  </p>
                )}
              </div>
              {offline && <p className="text-caption text-muted">{t("comum:availableOnline")}</p>}
            </ModalBody>
          )}
        </ModalContent>
      </Modal>

      <LazyChangePositionModal target={positionTarget} onClose={() => setPositionTarget(null)} onChanged={handlePositionChanged} />

      {managesThis && (
        <LazyNewInvitationModal
          open={inviteOpen}
          onOpenChange={setInviteOpen}
          team={{ teamId: team.teamId, name: team.name }}
        />
      )}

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

      {isOwner && (
        <>
          <Modal open={menuOpen} onOpenChange={setMenuOpen}>
            <ModalContent aria-describedby={undefined}>
              <ModalHeader>
                <ModalTitle>{t("equipes:actions.label", { name: team.name })}</ModalTitle>
              </ModalHeader>
              <ModalBody>
                <Button
                  variant="secondary"
                  fullWidth
                  disabled={offline}
                  onClick={() => {
                    setMenuOpen(false);
                    setRenameOpen(true);
                  }}
                  icon={<Pencil aria-hidden="true" className="size-5" />}
                >
                  {t("equipes:actions.edit")}
                </Button>
                <Button
                  variant="danger-ghost"
                  fullWidth
                  disabled={offline}
                  onClick={() => {
                    setMenuOpen(false);
                    setDeleteOpen(true);
                  }}
                  icon={<Trash2 aria-hidden="true" className="size-5" />}
                >
                  {t("equipes:actions.delete")}
                </Button>
              </ModalBody>
            </ModalContent>
          </Modal>
          <LazyTeamFormModal
            open={renameOpen}
            onOpenChange={setRenameOpen}
            mode="rename"
            initialName={team.name}
            initialRegionId={team.region?.regionId ?? null}
            onSubmit={async ({ name, regionId }) => {
              // "Editar equipe" (014): `regionId` só vai quando mudou (ausente = não muda)
              await rename(team.teamId, regionId === undefined ? { name } : { name, regionId });
              notifySuccess(t("equipes:updated"));
            }}
          />
          <LazyDeleteTeamModal
            open={deleteOpen}
            onOpenChange={setDeleteOpen}
            team={{ name: team.name, collaborators: team.collaborators.length, managers: team.managers.length }}
            onConfirm={handleDelete}
          />
        </>
      )}
    </>
  );
};

export default TeamDetailPage;
