import { useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { ChevronRight, Ellipsis, LayoutGrid, MapPin, Pencil, Plus, Trash2, TriangleAlert, Users } from "lucide-react";
import { Button } from "../components/Button";
import { EmptyState } from "../components/EmptyState";
import { ErrorState } from "../components/ErrorState";
import { LoadingState } from "../components/LoadingState";
import { Modal, ModalBody, ModalContent, ModalDescription, ModalHeader, ModalTitle } from "../components/Modal";
import { PageHeader } from "../components/PageHeader";
import { PlanUsage } from "../components/PlanUsage";
import { StaleDataNotice } from "../components/StaleDataNotice";
import { LazyDeleteTeamModal, LazyTeamFormModal } from "../components/lazyModals";
import type { TeamFormValues } from "../components/TeamFormModal";
import { UpgradeLink } from "../components/UpgradeLink";
import { useCompany } from "../hooks/useCompany";
import { useConnectivity } from "../hooks/useConnectivity";
import { useRole } from "../hooks/useRole";
import { useTeam } from "../hooks/useTeam";
import { paths } from "../routes/paths";
import { toErrorMessage } from "../Services/apiClient";
import type { TeamInfo } from "../types/team";
import { notifyError, notifySuccess } from "../utils/notify";
import { isCompanyBlocked, planOf } from "../utils/plan";
import { BlockedReason } from "../components/BlockedReason";
import { joinNames } from "../utils/search";

type FormState = { mode: "create" } | { mode: "rename"; team: TeamInfo };

/**
 * Equipes da empresa (`/company/teams`, mockup teams.html 1–3; US2, FR-005–FR-009): lista
 * com colaboradores e gerentes; o responsável cria, renomeia e exclui (gerente vê só as suas,
 * sem ações de responsável).
 */
const TeamsPage = () => {
  const { t } = useTranslation();
  const { activeCompany, reloadActiveCompany } = useCompany();
  const { isOnline } = useConnectivity();
  const { isOwner } = useRole();
  const { teams, loading, error, stale, fetchedAt, load, create, rename, remove } = useTeam();
  const [form, setForm] = useState<FormState | null>(null);
  const [formOpen, setFormOpen] = useState(false);
  const [actionsFor, setActionsFor] = useState<TeamInfo | null>(null);
  const [deleteTarget, setDeleteTarget] = useState<TeamInfo | null>(null);
  const offline = !isOnline;
  // Feature 004: limite de equipes do plano (sem resumo = sem bloqueio no cliente; o servidor decide)
  const plan = planOf(activeCompany);
  const maxTeams = plan ? plan.limits.maxTeams : null;
  const teamsLoaded = !(loading && teams.length === 0);
  const teamsNotAllowed = isOwner && maxTeams === 0;
  const atTeamLimit = isOwner && maxTeams !== null && maxTeams > 0 && teamsLoaded && teams.length >= maxTeams;
  // Feature 005: empresa bloqueada por falta de pagamento — criar fica indisponível com o motivo
  const companyBlocked = isCompanyBlocked(activeCompany);
  const createDisabled = atTeamLimit || companyBlocked;

  useEffect(() => {
    void load();
  }, [load]);

  const openForm = (next: FormState) => {
    setActionsFor(null);
    setForm(next);
    setFormOpen(true);
  };

  const submitForm = async ({ name, regionId }: TeamFormValues) => {
    if (!form) return;
    if (form.mode === "create") {
      await create({ name });
      notifySuccess(t("equipes:created", { name }));
      void reloadActiveCompany();
    } else {
      // "Editar equipe" (014): `regionId` só vai quando mudou (ausente = não muda)
      await rename(form.team.teamId, regionId === undefined ? { name } : { name, regionId });
      notifySuccess(t("equipes:updated"));
    }
  };

  const handleDelete = async () => {
    if (!deleteTarget) return;
    try {
      await remove(deleteTarget.teamId);
      notifySuccess(t("equipes:deleted", { name: deleteTarget.name }));
      void reloadActiveCompany();
    } catch (err) {
      notifyError(toErrorMessage(err));
      throw err;
    }
  };

  // No Grátis não há "Nova equipe"; no limite o botão continua visível, `aria-disabled`, com o
  // motivo e o caminho de upgrade logo abaixo (components.md §13.10)
  const newButton =
    isOwner && !teamsNotAllowed ? (
      <div className="flex flex-col gap-1 lg:items-end">
        <Button
          size="sm"
          disabled={offline}
          aria-disabled={createDisabled || undefined}
          aria-describedby={
            companyBlocked ? "equipes-bloqueio" : atTeamLimit ? "equipes-limite" : offline ? "equipes-offline" : undefined
          }
          onClick={() => {
            if (!createDisabled) openForm({ mode: "create" });
          }}
          icon={<Plus aria-hidden="true" className="size-5" />}
        >
          {t("equipes:new")}
        </Button>
        {companyBlocked ? (
          <BlockedReason id="equipes-bloqueio" />
        ) : atTeamLimit && maxTeams !== null ? (
          <div className="flex flex-col lg:items-end">
            <p id="equipes-limite" className="text-caption text-muted lg:max-w-[320px] lg:text-right">
              {t("plano:limit.teamsMax", { count: maxTeams })}
            </p>
            <UpgradeLink canManage align="end" />
          </div>
        ) : (
          offline && (
            <p id="equipes-offline" className="text-caption text-muted">
              {t("comum:availableOnline")}
            </p>
          )
        )}
      </div>
    ) : undefined;

  const subtitle = teams.length > 0 ? t("equipes:count", { count: teams.length }) : undefined;

  const managersText = (team: TeamInfo): string | null =>
    team.managers.length === 0
      ? null
      : t("equipes:managersList", { count: team.managers.length, names: joinNames(team.managers.map((m) => m.name)) });

  return (
    <>
      <PageHeader title={t("equipes:title")} subtitle={subtitle} backTo={paths.company()} actions={newButton} />
      <StaleDataNotice stale={stale} fetchedAt={fetchedAt} timeZone={activeCompany?.timeZone} className="mb-4" />
      {isOwner && plan && !teamsNotAllowed && teamsLoaded && !(error && teams.length === 0) && (
        <PlanUsage kind="teams" used={teams.length} limit={maxTeams} className="mb-4" />
      )}
      {teamsNotAllowed && teams.length > 0 && (
        <div className="mb-4 flex flex-col">
          <p className="text-body-sm text-muted">{t("plano:limit.noTeams")}</p>
          <UpgradeLink canManage />
        </div>
      )}

      {loading && teams.length === 0 ? (
        <LoadingState lines={5} label={t("equipes:loading")} />
      ) : error && teams.length === 0 ? (
        <ErrorState message={error} onRetry={() => void load()} retrying={loading} />
      ) : teams.length === 0 && teamsNotAllowed ? (
        <EmptyState
          icon={LayoutGrid}
          title={t("plano:limit.noTeamsTitle")}
          description={t("plano:limit.noTeamsText")}
          action={<UpgradeLink canManage variant="button" />}
          actionClassName="self-stretch lg:self-center"
        />
      ) : teams.length === 0 ? (
        <EmptyState
          icon={Users}
          title={t("equipes:empty")}
          description={isOwner ? t("equipes:emptyText") : undefined}
          action={
            // Bloqueio (005): a ação do cabeçalho já mostra o motivo; aqui não duplica o botão
            isOwner && !companyBlocked ? (
              <Button
                variant="secondary"
                disabled={offline}
                onClick={() => openForm({ mode: "create" })}
                icon={<Plus aria-hidden="true" className="size-5" />}
              >
                {t("equipes:new")}
              </Button>
            ) : undefined
          }
        />
      ) : (
        <ul
          aria-label={t("equipes:listLabel")}
          className="divide-y divide-separator overflow-hidden rounded-card border border-separator bg-surface shadow-sm"
        >
          {teams.map((team) => {
            const managers = managersText(team);
            return (
              <li key={team.teamId} className="flex items-center gap-1 pr-1">
                <Link
                  to={paths.team(team.teamId)}
                  className="flex min-h-16 min-w-0 flex-1 items-center gap-3 py-2.5 pl-4 text-text hover:bg-surface-2 active:bg-pressed"
                >
                  <span className="flex min-w-0 flex-1 flex-col gap-0.5">
                    <span className="text-title-sm break-words">{team.name}</span>
                    <span className="text-body-sm text-muted">
                      {team.region && (
                        <>
                          <MapPin aria-hidden="true" className="mr-1 inline size-3.5 align-[-2px]" />
                          {team.region.name}
                          {" · "}
                        </>
                      )}
                      {t("equipes:collaborators", { count: team.collaborators })}
                      {managers ? ` · ${managers}` : ""}
                    </span>
                    {!managers && (
                      <span className="inline-flex h-6 w-fit items-center gap-1 rounded-sm bg-warning-soft px-2 text-caption font-semibold text-warning">
                        <TriangleAlert aria-hidden="true" className="size-3.5" />
                        {t("equipes:noManager")}
                      </span>
                    )}
                  </span>
                  {!isOwner && <ChevronRight aria-hidden="true" className="mr-3 size-5 shrink-0 text-muted" />}
                </Link>
                {isOwner && (
                  <Button
                    variant="icon"
                    aria-label={t("equipes:actions.label", { name: team.name })}
                    onClick={() => setActionsFor(team)}
                    icon={<Ellipsis aria-hidden="true" className="size-5" />}
                  />
                )}
              </li>
            );
          })}
        </ul>
      )}

      {isOwner && teams.length > 0 && <p className="mt-3 text-caption text-muted">{t("equipes:unassignedHint")}</p>}

      <Modal open={actionsFor !== null} onOpenChange={(open) => (open ? undefined : setActionsFor(null))}>
        <ModalContent>
          <ModalHeader>
            <ModalTitle>{actionsFor ? t("equipes:actions.label", { name: actionsFor.name }) : ""}</ModalTitle>
            <ModalDescription>
              {actionsFor ? t("equipes:collaborators", { count: actionsFor.collaborators }) : ""}
            </ModalDescription>
          </ModalHeader>
          {actionsFor && (
            <ModalBody>
              <Button
                variant="secondary"
                fullWidth
                disabled={offline}
                onClick={() => openForm({ mode: "rename", team: actionsFor })}
                icon={<Pencil aria-hidden="true" className="size-5" />}
              >
                {t("equipes:actions.edit")}
              </Button>
              <Button
                variant="danger-ghost"
                fullWidth
                disabled={offline}
                onClick={() => {
                  setDeleteTarget(actionsFor);
                  setActionsFor(null);
                }}
                icon={<Trash2 aria-hidden="true" className="size-5" />}
              >
                {t("equipes:actions.delete")}
              </Button>
              {offline && <p className="text-caption text-muted">{t("comum:availableOnline")}</p>}
            </ModalBody>
          )}
        </ModalContent>
      </Modal>

      {form && (
        <LazyTeamFormModal
          open={formOpen}
          onOpenChange={setFormOpen}
          mode={form.mode}
          initialName={form.mode === "rename" ? form.team.name : ""}
          initialRegionId={form.mode === "rename" ? (form.team.region?.regionId ?? null) : null}
          onSubmit={submitForm}
        />
      )}

      <LazyDeleteTeamModal
        open={deleteTarget !== null}
        onOpenChange={(open) => (open ? undefined : setDeleteTarget(null))}
        team={
          deleteTarget
            ? { name: deleteTarget.name, collaborators: deleteTarget.collaborators, managers: deleteTarget.managers.length }
            : null
        }
        onConfirm={handleDelete}
      />
    </>
  );
};

export default TeamsPage;
