import { useCallback, useEffect, useMemo, useState } from "react";
import type { FormEvent } from "react";
import { Link, useLocation, useParams } from "react-router-dom";
import { useTranslation } from "react-i18next";
import {
  ArrowLeftRight,
  BriefcaseBusiness,
  CalendarDays,
  Crown,
  Eye,
  History,
  Lock,
  RotateCcw,
  ShieldCheck,
  UserCheck,
  UserX,
} from "lucide-react";
import { Avatar } from "../components/Avatar";
import { Button } from "../components/Button";
import { buttonClasses } from "../components/buttonStyles";
import type { ChangePositionTarget } from "../components/ChangePositionModal";
import { LazyChangePositionModal } from "../components/lazyModals";
import { ConfirmModal } from "../components/ConfirmModal";
import { DayCard, DaysOffCard } from "../components/DayCard";
import type { PunchChip } from "../components/DayCard";
import { EmptyState } from "../components/EmptyState";
import { ErrorState } from "../components/ErrorState";
import { LoadingState } from "../components/LoadingState";
import { Modal, ModalBody, ModalContent, ModalDescription, ModalFooter, ModalHeader, ModalTitle } from "../components/Modal";
import { Notice } from "../components/Notice";
import { PageHeader } from "../components/PageHeader";
import { PeriodFilter } from "../components/PeriodFilter";
import { PlanLimitError } from "../components/PlanLimitError";
import { RoleBadges } from "../components/RoleBadge";
import { LazyScheduleEditor } from "../components/LazyScheduleEditor";
import { ScheduleSummary } from "../components/ScheduleSummary";
import { StaleDataNotice } from "../components/StaleDataNotice";
import { SummaryHeader } from "../components/SummaryHeader";
import { TextField } from "../components/TextField";
import { useCompany } from "../hooks/useCompany";
import { useConnectivity } from "../hooks/useConnectivity";
import { useCompanyBlocked } from "../hooks/useCompanyBlocked";
import { BlockedReason } from "../components/BlockedReason";
import { useHistory } from "../hooks/useHistory";
import { useIsDesktop } from "../hooks/useMediaQuery";
import { useMembers } from "../hooks/useMembers";
import { usePeriodFilter } from "../hooks/usePeriodFilter";
import { useRole } from "../hooks/useRole";
import { paths } from "../routes/paths";
import { isApiError, isPlanLimitError, isPositionArchivedError, toErrorMessage } from "../Services/apiClient";
import type { MemberInfo } from "../types/member";
import type { DayRecord, PunchInfo } from "../types/punch";
import { DEFAULT_TIME_ZONE, formatYmdNumeric, isValidYmd, toYmdInZone, todayInZone } from "../utils/dateTime";
import { groupDays } from "../utils/dayRows";
import { notifyError, notifySuccess } from "../utils/notify";
import {
  defaultScheduleDraft,
  draftFromSchedule,
  mapApiScheduleErrors,
  orderedErrorKeys,
  scheduleFieldId,
  shapeFromInfo,
  toScheduleInput,
  validateScheduleDraft,
} from "../utils/schedule";
import type { ScheduleDraft, ScheduleErrors } from "../utils/schedule";

const NO_DAYS: DayRecord[] = [];
const SCHEDULE_ID_PREFIX = "jornada-membro";
const SECTION = "rounded-card border border-separator bg-surface p-4 shadow-sm";

type Dialog = "schedule" | "clearSchedule" | "deactivate" | "ownerBlocked" | "reactivate" | null;

/**
 * Detalhe do membro (`/company/members/:memberId`, mockup members.html; US7, FR-020): dados,
 * cargo e histórico, jornada (do cargo ou própria), equipes de que é colaborador e que gerencia,
 * histórico e resumo do período; ações do responsável: trocar cargo, jornada própria / voltar à
 * do cargo, desativar e reativar (desativar o responsável é explicado e leva à transferência).
 * O gerente vê só "Trocar cargo", desabilitado com o motivo quando não é permitido (FR-014).
 * Gerentes de equipe são designados na gestão da equipe (feature 003), não aqui.
 */
const MemberDetailPage = () => {
  const { t } = useTranslation();
  const { memberId: rawId } = useParams();
  const location = useLocation();
  const memberId = Number(rawId);
  const validId = Number.isInteger(memberId) && memberId > 0;
  const filter = usePeriodFilter();
  const isDesktop = useIsDesktop();
  const { activeCompany, reloadActiveCompany } = useCompany();
  const { isOwner, managedTeams, canSupervise } = useRole();
  const { isOnline } = useConnectivity();
  const { selected, stale: memberStale, fetchedAt: memberFetchedAt, get, setSchedule, clearSchedule, deactivate, reactivate } =
    useMembers();
  const history = useHistory();
  const timeZone = activeCompany?.timeZone ?? DEFAULT_TIME_ZONE;
  const today = todayInZone(timeZone);
  const offline = !isOnline;
  // Feature 005: empresa bloqueada — "Reativar" indisponível com o motivo (§15.9)
  const { blocked: companyBlocked, blockedError, handleBlockedError } = useCompanyBlocked();
  const { month, start, end } = filter.query;

  const [loadingMember, setLoadingMember] = useState(validId);
  const [memberError, setMemberError] = useState<string | null>(null);
  const [dialog, setDialog] = useState<Dialog>(null);
  const [dialogError, setDialogError] = useState<string | null>(null);
  /** Reativação recusada por limite do plano (422 `plan_limit_members`) */
  const [reactivateLimit, setReactivateLimit] = useState<string | null>(null);
  /** Reativação recusada porque o cargo do membro está arquivado (422 `position_archived`) */
  const [reactivateRefusal, setReactivateRefusal] = useState<string | null>(null);
  // Trocar cargo
  const [positionTarget, setPositionTarget] = useState<ChangePositionTarget | null>(null);
  // Jornada própria
  const [draft, setDraft] = useState<ScheduleDraft>(() => defaultScheduleDraft(today));
  const [scheduleErrors, setScheduleErrors] = useState<ScheduleErrors>({});
  const [clearFrom, setClearFrom] = useState(today);
  const [saving, setSaving] = useState(false);

  const member: MemberInfo | null = selected?.memberId === memberId ? selected : null;

  const loadMember = useCallback(async () => {
    if (!validId) return;
    try {
      setLoadingMember(true);
      setMemberError(null);
      await get(memberId);
    } catch (err) {
      setMemberError(toErrorMessage(err));
    } finally {
      setLoadingMember(false);
    }
  }, [validId, memberId, get]);

  useEffect(() => {
    void loadMember();
  }, [loadMember]);

  const { load: loadHistory } = history;
  useEffect(() => {
    if (validId) void loadHistory({ month, start, end }, memberId);
  }, [validId, loadHistory, month, start, end, memberId]);

  const days = history.memberId === memberId ? history.days : NO_DAYS;
  const summary = history.memberId === memberId ? history.summary : null;
  const items = useMemo(() => groupDays(days, today), [days, today]);

  const closeDialog = () => {
    if (saving) return;
    setDialog(null);
    setDialogError(null);
  };

  const failed = (err: unknown) => {
    const message = toErrorMessage(err);
    setDialogError(message);
    notifyError(message);
  };

  const backTo = paths.members();

  if (!validId) {
    return (
      <>
        <PageHeader title={t("membros:detailTitle")} backTo={backTo} />
        <ErrorState title={t("membros:notFound")} message={t("membros:notFoundText")} />
      </>
    );
  }

  if (!member) {
    return (
      <>
        <PageHeader title={t("membros:detailTitle")} backTo={backTo} />
        {loadingMember || !memberError ? (
          <LoadingState lines={6} />
        ) : (
          <ErrorState message={memberError} onRetry={() => void loadMember()} retrying={loadingMember} />
        )}
      </>
    );
  }

  const active = member.status === "active";
  const isSelf = member.memberId === activeCompany?.myAccess.memberId;
  const positionHistory = [...(member.positionHistory ?? [])].sort((a, b) => b.effectiveFrom.localeCompare(a.effectiveFrom));
  const currentPosition = positionHistory.find((item) => item.effectiveFrom <= today) ?? null;
  const ownSchedules = member.scheduleHistory ?? [];
  // Equipes como colaborador e as gerenciadas, um chip só por equipe (colaborador e gerente da mesma)
  const managedIds = new Set((member.managedTeams ?? []).map((team) => team.teamId));
  const teamChips = [
    ...(member.teams ?? []).map((team) => ({ teamId: team.teamId, name: team.name, manager: managedIds.has(team.teamId) })),
    ...(member.managedTeams ?? [])
      .filter((team) => !(member.teams ?? []).some((item) => item.teamId === team.teamId))
      .map((team) => ({ teamId: team.teamId, name: team.name, manager: true })),
  ];
  const firstName = member.name.split(" ")[0] ?? member.name;

  // --- Ações -------------------------------------------------------------------------------

  const openPosition = () => {
    setPositionTarget({ memberId: member.memberId, name: member.name, positionId: member.position?.positionId ?? null });
  };

  /**
   * Gerente (FR-014): não troca o próprio cargo, o do responsável nem o de quem gerencia uma
   * equipe que ele também gerencia. A ação fica visível e desabilitada com o motivo.
   */
  const positionBlockedReason: string | null = isOwner
    ? null
    : isSelf
      ? t("membros:position.blocked.self")
      : member.isOwner
        ? t("membros:position.blocked.owner")
        : (member.managedTeams ?? []).some((team) => managedTeams.some((mine) => mine.teamId === team.teamId))
          ? t("membros:position.blocked.manager")
          : null;

  const openSchedule = () => {
    setDraft(draftFromSchedule(member.currentSchedule, today));
    setScheduleErrors({});
    setDialogError(null);
    setDialog("schedule");
  };

  const focusScheduleError = (errors: ScheduleErrors) => {
    const first = orderedErrorKeys(draft, errors)[0];
    if (first) requestAnimationFrame(() => document.getElementById(scheduleFieldId(SCHEDULE_ID_PREFIX, first))?.focus());
  };

  const submitSchedule = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    setDialogError(null);
    const errors = validateScheduleDraft(draft, today, true);
    setScheduleErrors(errors);
    if (Object.keys(errors).length > 0) {
      focusScheduleError(errors);
      return;
    }
    setSaving(true);
    try {
      await setSchedule(member.memberId, toScheduleInput(draft));
      notifySuccess(t("membros:schedule.saved", { name: firstName }));
      setDialog(null);
    } catch (err) {
      const mapped = isApiError(err) ? mapApiScheduleErrors(err.erros, draft) : { fields: {}, name: null, general: [] };
      if (Object.keys(mapped.fields).length > 0) {
        setScheduleErrors(mapped.fields);
        focusScheduleError(mapped.fields);
        if (mapped.general.length > 0) setDialogError(mapped.general.join(" "));
      } else {
        failed(err);
      }
    } finally {
      setSaving(false);
    }
  };

  const openClearSchedule = () => {
    setClearFrom(today);
    setDialogError(null);
    setDialog("clearSchedule");
  };

  const confirmClearSchedule = async () => {
    try {
      await clearSchedule(member.memberId, isValidYmd(clearFrom) ? clearFrom : null);
      notifySuccess(t("membros:schedule.cleared", { name: firstName }));
    } catch (err) {
      failed(err);
      throw err;
    }
  };

  const openDeactivate = () => {
    setDialogError(null);
    setDialog(member.isOwner ? "ownerBlocked" : "deactivate");
  };

  const confirmDeactivate = async () => {
    try {
      await deactivate(member.memberId);
      notifySuccess(t("membros:deactivate.done", { name: member.name }));
      // Libera uma vaga do plano: atualiza `company.plan`
      void reloadActiveCompany();
    } catch (err) {
      failed(err);
      throw err;
    }
  };

  const confirmReactivate = async () => {
    setReactivateLimit(null);
    setReactivateRefusal(null);
    try {
      await reactivate(member.memberId);
      notifySuccess(t("membros:reactivate.done", { name: member.name }));
      void reloadActiveCompany();
    } catch (err) {
      if (isPlanLimitError(err)) {
        // Feature 004: a recusa por limite aparece em linha, logo abaixo de "Reativar" (o modal fecha)
        setReactivateLimit(err.mensagem);
        return;
      }
      if (isPositionArchivedError(err)) {
        // Adendo de cargos: cargo arquivado (422 `position_archived`) — mensagem do servidor no mesmo lugar
        setReactivateRefusal(err.mensagem);
        return;
      }
      // Feature 005: empresa bloqueada no meio do caminho — aviso em linha, abaixo de "Reativar"
      if (handleBlockedError(err)) return;
      failed(err);
      throw err;
    }
  };

  // Variante compacta do dia (components.md §3.3a): a ficha inteira é o link para o detalhe
  const renderPunchAction = (punch: PunchInfo, name: string, chip?: PunchChip) => (
    <Link
      to={paths.punchDetail(punch.punchId)}
      state={{ from: `${paths.member(member.memberId)}${location.search}` }}
      aria-label={t("membros:punchDetails", { punch: chip ? chip.label : `${name} ${punch.localTime}` })}
      className={chip ? chip.className : buttonClasses({ variant: "icon" })}
    >
      {chip ? chip.children : <Eye aria-hidden="true" className="size-5" />}
    </Link>
  );

  const summaryCard = summary && (
    <SummaryHeader summary={summary} today={today} title={filter.label} weeks={isDesktop ? "open" : "collapsed"} />
  );

  const actionButton = "justify-start";

  return (
    <>
      <PageHeader title={member.name} subtitle={member.email} backTo={backTo} documentTitle={member.name} />
      <StaleDataNotice stale={memberStale} fetchedAt={memberFetchedAt} timeZone={timeZone} className="mb-4" />

      <div className="grid gap-4 lg:grid-cols-[minmax(0,1fr)_340px] lg:items-start lg:gap-6">
        <div className="flex min-w-0 flex-col gap-4">
          <section aria-labelledby="membro-dados" className={SECTION}>
            <div className="mb-3 flex items-center gap-3">
              <Avatar name={member.name} size="lg" inactive={!active} />
              <div className="flex min-w-0 flex-col gap-1">
                <h2 id="membro-dados" className="text-title-sm text-text">
                  {t("membros:dataTitle")}
                </h2>
                <RoleBadges member={member} />
              </div>
            </div>
            <dl className="grid grid-cols-[auto_1fr] gap-x-4 gap-y-2 text-[0.9375rem]">
              <dt className="font-semibold text-muted">{t("membros:joined")}</dt>
              <dd>{formatYmdNumeric(toYmdInZone(member.joinedAt, timeZone))}</dd>
              <dt className="font-semibold text-muted">{t("membros:position.label")}</dt>
              <dd>
                {member.position?.name ?? t("empresa:hub.noPosition")}
                {currentPosition && (
                  <span className="block text-caption text-muted">
                    {t("membros:sinceDate", { date: formatYmdNumeric(currentPosition.effectiveFrom) })}
                  </span>
                )}
              </dd>
              <dt className="font-semibold text-muted">{t("membros:schedule.label")}</dt>
              <dd>
                {member.hasOwnSchedule ? t("membros:schedule.own") : t("membros:schedule.fromPosition")}
                {member.currentSchedule && (
                  <ScheduleSummary schedule={shapeFromInfo(member.currentSchedule)} className="block" />
                )}
              </dd>
              <dt className="font-semibold text-muted">{t("membros:teams.label")}</dt>
              {/* A-8: um chip por equipe; a gerenciada ganha `ShieldCheck` e "· gerente" (texto, não só ícone) */}
              <dd>
                {teamChips.length > 0 ? (
                  <ul className="flex flex-wrap gap-1.5">
                    {teamChips.map((team) => (
                      <li
                        key={team.teamId}
                        className="inline-flex h-7 items-center gap-1 rounded-full border border-separator bg-surface-2 px-2.5 text-caption font-semibold text-text"
                      >
                        {team.manager && <ShieldCheck aria-hidden="true" className="size-3.5 shrink-0 text-success" />}
                        {team.manager ? t("membros:teams.managerChip", { name: team.name }) : team.name}
                      </li>
                    ))}
                  </ul>
                ) : (
                  <span className="text-muted">{t("membros:teams.none")}</span>
                )}
              </dd>
            </dl>
          </section>

          <section aria-labelledby="membro-periodo" className="flex flex-col gap-3">
            <h2 id="membro-periodo" className="text-title-sm text-text">
              {t("membros:periodTitle")}
            </h2>
            <PeriodFilter filter={filter} className="rounded-control border border-separator bg-surface p-0.5" />
            <StaleDataNotice stale={history.stale} fetchedAt={history.fetchedAt} timeZone={timeZone} />
            {!isDesktop && summaryCard}
            {history.loading && days.length === 0 ? (
              <LoadingState lines={5} />
            ) : history.error && days.length === 0 ? (
              <ErrorState
                message={history.error}
                onRetry={() => void loadHistory({ month, start, end }, memberId)}
                retrying={history.loading}
              />
            ) : items.length === 0 ? (
              <EmptyState icon={History} title={t("historico:empty")} />
            ) : (
              <ul aria-label={t("historico:listLabel")} className="flex flex-col gap-3">
                {items.map((item) =>
                  item.kind === "off" ? (
                    <li key={item.days[0]?.date}>
                      <DaysOffCard days={item.days} noPunch={item.noPunch} />
                    </li>
                  ) : (
                    <li key={item.day.date}>
                      <DayCard day={item.day} today={today} timeZone={timeZone} renderPunchAction={renderPunchAction} />
                    </li>
                  ),
                )}
              </ul>
            )}
          </section>
        </div>

        <aside className="flex flex-col gap-4 lg:sticky lg:top-6">
          {isDesktop && summaryCard}

          {isOwner && (
            <section aria-labelledby="membro-acoes" className={SECTION}>
              <h2 id="membro-acoes" className="mb-2 text-title-sm text-text">
                {t("membros:actions")}
              </h2>
              {offline && <p className="mb-2 text-caption text-muted">{t("comum:availableOnline")}</p>}
              <div className="flex flex-col gap-2">
                {active ? (
                  <>
                    <Button variant="secondary" fullWidth className={actionButton} disabled={offline} onClick={openPosition} icon={<BriefcaseBusiness aria-hidden="true" className="size-5" />}>
                      {t("membros:position.action")}
                    </Button>
                    <Button variant="secondary" fullWidth className={actionButton} disabled={offline} onClick={openSchedule} icon={<CalendarDays aria-hidden="true" className="size-5" />}>
                      {member.hasOwnSchedule ? t("membros:schedule.editOwn") : t("membros:schedule.setOwn")}
                    </Button>
                    {member.hasOwnSchedule && (
                      <Button variant="secondary" fullWidth className={actionButton} disabled={offline} onClick={openClearSchedule} icon={<RotateCcw aria-hidden="true" className="size-5" />}>
                        {t("membros:schedule.clear")}
                      </Button>
                    )}
                    <Button variant="danger-ghost" fullWidth disabled={offline} onClick={openDeactivate} icon={<UserX aria-hidden="true" className="size-5" />}>
                      {t("membros:deactivate.button", { name: firstName })}
                    </Button>
                  </>
                ) : (
                  <>
                    <Button
                      variant="secondary"
                      fullWidth
                      disabled={offline}
                      aria-disabled={companyBlocked || undefined}
                      aria-describedby={companyBlocked ? "membro-bloqueio" : undefined}
                      onClick={() => {
                        if (!companyBlocked) setDialog("reactivate");
                      }}
                      icon={<UserCheck aria-hidden="true" className="size-5" />}
                    >
                      {t("membros:reactivate.button", { name: firstName })}
                    </Button>
                    {companyBlocked && <BlockedReason id="membro-bloqueio" inline />}
                    {blockedError && (
                      <Notice variant="danger" role="alert">
                        {blockedError}
                      </Notice>
                    )}
                    {reactivateLimit && <PlanLimitError message={reactivateLimit} canManage={isOwner} />}
                    {reactivateRefusal && (
                      <Notice variant="danger" role="alert">
                        {reactivateRefusal}
                      </Notice>
                    )}
                  </>
                )}
              </div>
            </section>
          )}

          {!isOwner && canSupervise && active && (
            <section aria-labelledby="membro-acoes" className={SECTION}>
              <h2 id="membro-acoes" className="mb-2 text-title-sm text-text">
                {t("membros:actions")}
              </h2>
              <Button
                variant="secondary"
                fullWidth
                className={actionButton}
                disabled={offline || positionBlockedReason !== null}
                aria-describedby={positionBlockedReason ? "membro-cargo-motivo" : offline ? "membro-offline" : undefined}
                onClick={openPosition}
                icon={
                  positionBlockedReason ? (
                    <Lock aria-hidden="true" className="size-5" />
                  ) : (
                    <BriefcaseBusiness aria-hidden="true" className="size-5" />
                  )
                }
              >
                {t("membros:position.action")}
              </Button>
              {positionBlockedReason ? (
                <p id="membro-cargo-motivo" className="mt-1.5 text-caption text-muted">
                  {positionBlockedReason}
                </p>
              ) : (
                offline && (
                  <p id="membro-offline" className="mt-1.5 text-caption text-muted">
                    {t("comum:availableOnline")}
                  </p>
                )
              )}
            </section>
          )}

          {(positionHistory.length > 0 || ownSchedules.length > 0) && (
            <section aria-labelledby="membro-historicos" className={SECTION}>
              <h2 id="membro-historicos" className="mb-2 text-title-sm text-text">
                {t("membros:historyTitle")}
              </h2>
              {positionHistory.length > 0 && (
                <>
                  <h3 className="text-label text-muted">{t("membros:position.history")}</h3>
                  <ul className="mb-3 divide-y divide-separator">
                    {positionHistory.map((item) => (
                      <li key={`${item.positionId}-${item.effectiveFrom}`} className="flex justify-between gap-2 py-2 text-body-sm">
                        <span className="font-semibold">{item.name}</span>
                        <span className="text-muted">
                          {item.effectiveFrom > today
                            ? t("cargos:history.future", { date: formatYmdNumeric(item.effectiveFrom) })
                            : t("cargos:history.from", { date: formatYmdNumeric(item.effectiveFrom) })}
                        </span>
                      </li>
                    ))}
                  </ul>
                </>
              )}
              {ownSchedules.length > 0 && (
                <>
                  <h3 className="text-label text-muted">{t("membros:schedule.history")}</h3>
                  <ul className="divide-y divide-separator">
                    {ownSchedules.map((version) => (
                      <li key={version.scheduleId} className="flex flex-col gap-0.5 py-2 text-body-sm">
                        <span className="font-semibold">
                          {version.effectiveFrom > today
                            ? t("cargos:history.future", { date: formatYmdNumeric(version.effectiveFrom) })
                            : t("cargos:history.from", { date: formatYmdNumeric(version.effectiveFrom) })}
                        </span>
                        {version.inheritsPosition ? (
                          <span className="text-muted">{t("membros:schedule.backToPosition")}</span>
                        ) : (
                          <ScheduleSummary schedule={shapeFromInfo(version)} />
                        )}
                      </li>
                    ))}
                  </ul>
                </>
              )}
            </section>
          )}
          {isSelf && <p className="text-caption text-muted">{t("membros:selfHint")}</p>}
        </aside>
      </div>

      {/* Trocar cargo (responsável, ou gerente quando permitido) */}
      <LazyChangePositionModal target={positionTarget} onClose={() => setPositionTarget(null)} />

      {/* Jornada própria */}
      <Modal open={dialog === "schedule"} onOpenChange={(open) => (open ? undefined : closeDialog())}>
        <ModalContent size="lg">
          <ModalHeader>
            <ModalTitle>{t("membros:schedule.title", { name: member.name })}</ModalTitle>
            <ModalDescription>{t("membros:schedule.description")}</ModalDescription>
          </ModalHeader>
          <form noValidate onSubmit={(event) => void submitSchedule(event)}>
            <ModalBody>
              {dialogError && <Notice variant="danger" role="alert">{dialogError}</Notice>}
              <LazyScheduleEditor
                value={draft}
                onChange={(next) => {
                  setDraft(next);
                  if (Object.keys(scheduleErrors).length > 0) setScheduleErrors(validateScheduleDraft(next, today, true));
                }}
                errors={scheduleErrors}
                today={today}
                idPrefix={SCHEDULE_ID_PREFIX}
                disabled={saving}
              />
            </ModalBody>
            <ModalFooter>
              <Button variant="secondary" onClick={closeDialog} disabled={saving}>
                {t("comum:cancel")}
              </Button>
              <Button type="submit" loading={saving} loadingText={t("comum:saving")}>
                {t("membros:schedule.save")}
              </Button>
            </ModalFooter>
          </form>
        </ModalContent>
      </Modal>

      {/* Voltar à jornada do cargo */}
      <ConfirmModal
        open={dialog === "clearSchedule"}
        onOpenChange={(open) => (open ? undefined : closeDialog())}
        onConfirm={confirmClearSchedule}
        title={t("membros:schedule.clearTitle")}
        description={t("membros:schedule.clearDescription", { name: firstName, position: member.position?.name ?? "" })}
        confirmLabel={t("membros:schedule.clearConfirm")}
      >
        <TextField
          label={t("membros:position.from")}
          type="date"
          value={clearFrom}
          min={today}
          onChange={(event) => setClearFrom(event.target.value)}
        />
      </ConfirmModal>

      {/* Desativar */}
      <ConfirmModal
        open={dialog === "deactivate"}
        onOpenChange={(open) => (open ? undefined : closeDialog())}
        onConfirm={confirmDeactivate}
        title={t("membros:deactivate.title", { name: member.name })}
        description={t("membros:deactivate.description", { name: firstName })}
        confirmLabel={t("membros:deactivate.confirm")}
        variant="danger"
      />

      {/* Responsável não pode ser desativado (US7-4) */}
      <Modal open={dialog === "ownerBlocked"} onOpenChange={(open) => (open ? undefined : closeDialog())}>
        <ModalContent aria-describedby={undefined}>
          <ModalHeader>
            <ModalTitle>{isSelf ? t("membros:ownerBlocked.titleSelf") : t("membros:ownerBlocked.title", { name: member.name })}</ModalTitle>
          </ModalHeader>
          <ModalBody>
            <Notice variant="warning" icon={Crown}>
              {isSelf
                ? t("membros:ownerBlocked.textSelf", { company: activeCompany?.name ?? "" })
                : t("membros:ownerBlocked.text", { name: firstName, company: activeCompany?.name ?? "" })}
            </Notice>
          </ModalBody>
          <ModalFooter>
            <Button variant="tertiary" onClick={closeDialog}>
              {t("comum:close")}
            </Button>
            <Link to={paths.settings()} className={buttonClasses({ variant: "primary" })}>
              <ArrowLeftRight aria-hidden="true" className="size-5" />
              {t("empresa:transfer.title")}
            </Link>
          </ModalFooter>
        </ModalContent>
      </Modal>

      {/* Reativar */}
      <ConfirmModal
        open={dialog === "reactivate"}
        onOpenChange={(open) => (open ? undefined : closeDialog())}
        onConfirm={confirmReactivate}
        title={t("membros:reactivate.title", { name: member.name })}
        description={t("membros:reactivate.description", { name: firstName })}
        confirmLabel={t("membros:reactivate.confirm")}
      />
    </>
  );
};

export default MemberDetailPage;
