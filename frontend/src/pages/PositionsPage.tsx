import { useEffect, useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { Archive, ArchiveRestore, BriefcaseBusiness, ChevronRight, Plus, Trash2 } from "lucide-react";
import { ArchivedBadge } from "../components/ArchivedBadge";
import { Button } from "../components/Button";
import { buttonClasses } from "../components/buttonStyles";
import { DaySituationBadge } from "../components/DaySituationBadge";
import { EmptyState } from "../components/EmptyState";
import { ErrorState } from "../components/ErrorState";
import { LoadingState } from "../components/LoadingState";
import { Notice } from "../components/Notice";
import { PageHeader } from "../components/PageHeader";
import { PlanLimitError } from "../components/PlanLimitError";
import { PlanUsage } from "../components/PlanUsage";
import { DeletePositionModal } from "../components/PositionArchiveModals";
import type { PositionActionTarget } from "../components/PositionArchiveModals";
import { ScheduleSummary } from "../components/ScheduleSummary";
import { SegmentedControl } from "../components/SegmentedControl";
import { StaleDataNotice } from "../components/StaleDataNotice";
import { UpgradeLink } from "../components/UpgradeLink";
import { useCompany } from "../hooks/useCompany";
import { useConnectivity } from "../hooks/useConnectivity";
import { usePositions } from "../hooks/usePositions";
import { useRole } from "../hooks/useRole";
import { QUERY, QUERY_VALUES, paths } from "../routes/paths";
import { isPlanLimitError, toErrorMessage } from "../Services/apiClient";
import type { PositionInfo } from "../types/position";
import { formatYmdNumeric } from "../utils/dateTime";
import { notifySuccess } from "../utils/notify";
import { hasPositionsLimitInfo, isCompanyBlocked, planOf, positionsLimitOf } from "../utils/plan";
import { BlockedReason } from "../components/BlockedReason";
import { canDeletePosition } from "../utils/position";
import { shapeFromInfo, summarizeSchedule } from "../utils/schedule";

type Situation = "active" | "archived";

const SITUATION_PARAM = QUERY.status;
const ARCHIVED_VALUE = QUERY_VALUES.archived;

/**
 * Cargos da empresa (`/company/positions`, mockup position-editor.html §3 e plan-limits.html 12–14):
 * resumo da jornada e membros; cargo sem ponto mostra o selo "Não registra ponto" (feature 003).
 * Adendo de cargos (004): uso do plano, "Novo cargo" bloqueado no limite com o motivo e o caminho
 * de upgrade, alternância Ativos | Arquivados (`?status=archived`) e, nos arquivados,
 * "Desarquivar" (recusa em linha no cartão) e "Excluir" (só se nunca teve colaborador).
 */
const PositionsPage = () => {
  const { t } = useTranslation();
  const [searchParams, setSearchParams] = useSearchParams();
  const { activeCompany, reloadActiveCompany } = useCompany();
  const { isOwner } = useRole();
  const { isOnline } = useConnectivity();
  const { positions, archivedPositions, loaded, loading, error, stale, fetchedAt, load } = usePositions();
  const [deleteTarget, setDeleteTarget] = useState<PositionActionTarget | null>(null);
  const situation: Situation = searchParams.get(SITUATION_PARAM) === ARCHIVED_VALUE ? "archived" : "active";
  const offline = !isOnline;

  // Feature 004 (adendo): limite de cargos ativos (sem o dado = sem bloqueio no cliente)
  const plan = planOf(activeCompany);
  const maxPositions = plan ? positionsLimitOf(plan.limits) : null;
  const showUsage = isOwner && plan !== null && hasPositionsLimitInfo(plan.limits) && loaded.active;
  const atLimit = isOwner && maxPositions !== null && loaded.active && positions.length >= maxPositions;
  const limitUsage = maxPositions !== null && loaded.active ? { used: positions.length, limit: maxPositions } : null;

  useEffect(() => {
    void load("active");
    void load("archived");
  }, [load]);

  const setSituation = (value: Situation) => {
    setSearchParams(
      (previous) => {
        const params = new URLSearchParams(previous);
        if (value === "archived") params.set(SITUATION_PARAM, ARCHIVED_VALUE);
        else params.delete(SITUATION_PARAM);
        return params;
      },
      { replace: true },
    );
  };

  const reloadAll = () => {
    void load("active");
    void load("archived");
    void reloadActiveCompany();
  };

  // Feature 005: empresa bloqueada — "Novo cargo" visível, `aria-disabled`, com o motivo
  const companyBlocked = isCompanyBlocked(activeCompany);

  // No limite, "Novo cargo" continua visível, `aria-disabled`, com o motivo e o upgrade logo abaixo
  const newButton = companyBlocked ? (
    <div className="flex flex-col gap-1 lg:max-w-[320px] lg:items-end">
      <Button
        size="sm"
        aria-disabled="true"
        aria-describedby="cargos-bloqueio"
        icon={<Plus aria-hidden="true" className="size-5" />}
      >
        {t("cargos:new")}
      </Button>
      <BlockedReason id="cargos-bloqueio" />
    </div>
  ) : atLimit ? (
    <div className="flex flex-col gap-1 lg:max-w-[320px] lg:items-end">
      <Button
        size="sm"
        aria-disabled="true"
        aria-describedby="cargos-limite"
        icon={<Plus aria-hidden="true" className="size-5" />}
      >
        {t("cargos:new")}
      </Button>
      <div className="flex flex-col lg:items-end">
        <p id="cargos-limite" className="text-caption text-muted lg:text-right">
          {t("plano:limit.positionsMax", { count: maxPositions ?? 0 })}
        </p>
        <UpgradeLink canManage align="end" />
      </div>
    </div>
  ) : (
    <Link to={paths.positionNew()} className={buttonClasses({ size: "sm" })}>
      <Plus aria-hidden="true" className="size-5" />
      {t("cargos:new")}
    </Link>
  );

  const subtitle =
    loaded.active && loaded.archived
      ? `${t("cargos:activeCount", { count: positions.length })} · ${t("cargos:archivedCount", { count: archivedPositions.length })}`
      : undefined;

  const listLoaded = situation === "active" ? loaded.active : loaded.archived;

  const renderActive = () =>
    positions.length === 0 ? (
      <EmptyState icon={BriefcaseBusiness} title={t("cargos:empty")} description={t("cargos:emptyText")} />
    ) : (
      <ul
        aria-label={t("cargos:activeListLabel")}
        className="divide-y divide-separator overflow-hidden rounded-card border border-separator bg-surface shadow-sm"
      >
        {positions.map((position) => (
          <li key={position.positionId}>
            <Link
              to={paths.position(position.positionId)}
              className="flex min-h-16 items-center gap-3 py-2.5 pr-3 pl-4 text-text hover:bg-surface-2 active:bg-pressed"
            >
              <span className="flex min-w-0 flex-1 flex-col">
                <span className="text-title-sm">{position.name}</span>
                {position.recordsPunches === false ? (
                  <DaySituationBadge situation="noPunch" className="mt-0.5" />
                ) : position.currentSchedule ? (
                  <ScheduleSummary schedule={shapeFromInfo(position.currentSchedule)} />
                ) : (
                  <span className="text-body-sm text-muted">{t("cargos:noCurrentSchedule")}</span>
                )}
                <span className="text-caption text-subtle">
                  {position.activeMembers === 0 ? t("cargos:noMembersToday") : t("cargos:members", { count: position.activeMembers })}
                </span>
              </span>
              <ChevronRight aria-hidden="true" className="size-5 shrink-0 text-muted" />
            </Link>
          </li>
        ))}
      </ul>
    );

  const renderArchived = () => (
    <div className="flex flex-col gap-3">
      <Notice variant="info" role={null}>
        {atLimit && maxPositions !== null
          ? t("cargos:archived.noticeAtLimit", { used: positions.length, limit: maxPositions })
          : t("cargos:archived.notice")}
      </Notice>
      {archivedPositions.length === 0 ? (
        <EmptyState icon={Archive} title={t("cargos:archived.empty")} description={t("cargos:archived.emptyText")} />
      ) : (
        <ul aria-label={t("cargos:archivedListLabel")} className="flex flex-col gap-3">
          {archivedPositions.map((position) => (
            <ArchivedPositionCard
              key={position.positionId}
              position={position}
              offline={offline}
              canManage={isOwner}
              onUnarchived={reloadAll}
              onDelete={() => setDeleteTarget({ positionId: position.positionId, name: position.name, archived: true })}
            />
          ))}
        </ul>
      )}
    </div>
  );

  return (
    <>
      <PageHeader
        title={t("cargos:title")}
        subtitle={subtitle}
        backTo={paths.company()}
        backLabel={t("empresa:title")}
        actions={newButton}
      />
      <StaleDataNotice stale={stale} fetchedAt={fetchedAt} timeZone={activeCompany?.timeZone} className="mb-4" />
      {showUsage && plan && (
        <PlanUsage kind="positions" used={positions.length} limit={maxPositions} className="mb-4" />
      )}
      <SegmentedControl
        label={t("cargos:situation.label")}
        value={situation}
        onChange={setSituation}
        options={[
          {
            value: "active",
            label: loaded.active ? t("cargos:situation.activeCount", { count: positions.length }) : t("cargos:situation.active"),
          },
          {
            value: "archived",
            label: loaded.archived
              ? t("cargos:situation.archivedCount", { count: archivedPositions.length })
              : t("cargos:situation.archived"),
          },
        ]}
        className="mb-4 lg:w-[400px]"
      />
      {!listLoaded && (loading || !error) ? (
        <LoadingState lines={5} />
      ) : !listLoaded && error ? (
        <ErrorState message={error} onRetry={() => void load(situation)} retrying={loading} />
      ) : situation === "active" ? (
        renderActive()
      ) : (
        renderArchived()
      )}

      <DeletePositionModal
        open={deleteTarget !== null}
        onOpenChange={(open) => (open ? undefined : setDeleteTarget(null))}
        target={deleteTarget}
        usage={limitUsage}
        onDeleted={reloadAll}
        onArchived={reloadAll}
      />
    </>
  );
};

// ---------------------------------------------------------------------------------------------
// Cartão de cargo arquivado
// ---------------------------------------------------------------------------------------------

interface ArchivedPositionCardProps {
  position: PositionInfo;
  offline: boolean;
  canManage: boolean;
  onUnarchived: () => void;
  onDelete: () => void;
}

/**
 * Cartão da aba "Arquivados" (plan-limits.html 13–14): link de 64 px para o editor (só leitura),
 * selo, data e situação do histórico; "Desarquivar" sem confirmação (reversível) e, se nunca teve
 * colaborador, "Excluir". A recusa por limite aparece dentro do cartão (`role="alert"`).
 */
const ArchivedPositionCard = ({ position, offline, canManage, onUnarchived, onDelete }: ArchivedPositionCardProps) => {
  const { t } = useTranslation();
  const { unarchive } = usePositions();
  const [unarchiving, setUnarchiving] = useState(false);
  const [limitError, setLimitError] = useState<string | null>(null);
  const [otherError, setOtherError] = useState<string | null>(null);
  const deletable = canDeletePosition(position);

  const schedule =
    position.recordsPunches === false
      ? t("cargos:noPunch.summary")
      : position.currentSchedule
        ? summarizeSchedule(shapeFromInfo(position.currentSchedule))
        : t("cargos:noCurrentSchedule");
  const meta = position.archivedAt
    ? t("cargos:archived.meta", { date: formatYmdNumeric(position.archivedAt), schedule })
    : schedule;

  const handleUnarchive = async () => {
    if (unarchiving || offline) return;
    setUnarchiving(true);
    setLimitError(null);
    setOtherError(null);
    try {
      await unarchive(position.positionId);
      notifySuccess(t("cargos:unarchive.done", { name: position.name }));
      onUnarchived();
    } catch (err) {
      if (isPlanLimitError(err)) setLimitError(err.mensagem);
      else setOtherError(toErrorMessage(err));
      setUnarchiving(false);
    }
  };

  return (
    <li className="overflow-hidden rounded-card border border-separator bg-surface shadow-sm">
      <Link
        to={paths.position(position.positionId)}
        className="flex min-h-16 items-center gap-3 py-2.5 pr-3 pl-4 text-text hover:bg-surface-2 active:bg-pressed"
      >
        <span className="flex min-w-0 flex-1 flex-col gap-0.5">
          <span className="flex flex-wrap items-center gap-2">
            <span className="text-body font-[650] break-words">{position.name}</span>
            <ArchivedBadge />
          </span>
          <span className="text-caption text-muted">{meta}</span>
          <span className="text-caption text-muted">
            {deletable ? t("cargos:archived.neverHadMembers") : t("cargos:archived.hadMembers")}
          </span>
        </span>
        <ChevronRight aria-hidden="true" className="size-5 shrink-0 text-muted" />
      </Link>
      <div className="flex items-center gap-2 border-t border-separator px-2 py-1.5">
        <Button
          variant="secondary"
          size="sm"
          loading={unarchiving}
          loadingText={t("cargos:unarchive.loading")}
          disabled={offline}
          aria-label={t("cargos:unarchive.label", { name: position.name })}
          onClick={() => void handleUnarchive()}
          icon={<ArchiveRestore aria-hidden="true" className="size-4" />}
        >
          {t("cargos:unarchive.button")}
        </Button>
        {deletable && (
          <Button
            variant="danger-ghost"
            size="sm"
            className="ml-auto"
            disabled={offline}
            aria-label={t("cargos:delete.label", { name: position.name })}
            onClick={onDelete}
            icon={<Trash2 aria-hidden="true" className="size-4" />}
          >
            {t("cargos:delete.short")}
          </Button>
        )}
      </div>
      {limitError && (
        <div className="px-3 pb-3">
          <PlanLimitError message={limitError} canManage={canManage} />
        </div>
      )}
      {otherError && (
        <div className="px-3 pb-3">
          <Notice variant="danger" role="alert">
            {otherError}
          </Notice>
        </div>
      )}
    </li>
  );
};

export default PositionsPage;
