import { useCallback, useEffect, useMemo, useState } from "react";
import { useParams, useSearchParams } from "react-router-dom";
import { Trans, useTranslation } from "react-i18next";
import { Check, ClipboardCheck, History, Hourglass, Info, PenLine, ShieldCheck, TimerOff, X } from "lucide-react";
import { Avatar } from "../components/Avatar";
import { Button } from "../components/Button";
import { ConfirmModal } from "../components/ConfirmModal";
import { DayCard, DaysOffCard } from "../components/DayCard";
import { DaySituationBadge } from "../components/DaySituationBadge";
import { EmptyState } from "../components/EmptyState";
import { ErrorState } from "../components/ErrorState";
import { LoadingState } from "../components/LoadingState";
import { JUSTIFICATION_MAX_LENGTH } from "../components/ManualPunchModal";
import { PageHeader } from "../components/PageHeader";
import { PeriodFilter } from "../components/PeriodFilter";
import { SegmentedControl } from "../components/SegmentedControl";
import { StaleDataNotice } from "../components/StaleDataNotice";
import { SummaryHeader } from "../components/SummaryHeader";
import { TextArea } from "../components/TextArea";
import { useApprovals } from "../hooks/useApprovals";
import { useCompany } from "../hooks/useCompany";
import { useCompanyBlocked } from "../hooks/useCompanyBlocked";
import { BlockedReason } from "../components/BlockedReason";
import { Notice } from "../components/Notice";
import { useConnectivity } from "../hooks/useConnectivity";
import { useHistory } from "../hooks/useHistory";
import { useIsDesktop } from "../hooks/useMediaQuery";
import { useMembers } from "../hooks/useMembers";
import { usePeriodFilter } from "../hooks/usePeriodFilter";
import { useRole } from "../hooks/useRole";
import { useTeam } from "../hooks/useTeam";
import { QUERY, QUERY_VALUES, paths } from "../routes/paths";
import { isApiError, toErrorMessage } from "../Services/apiClient";
import { LazyJustifyDayModal, LazyRemoveJustificationModal } from "../components/lazyModals";
import type { DayJustification } from "../types/justification";
import type { MemberInfo } from "../types/member";
import type { DayRecord, PunchDayFilter, PunchInfo } from "../types/punch";
import { DEFAULT_TIME_ZONE, formatYmdNumeric, formatYmdShort, toYmdInZone, todayInZone } from "../utils/dateTime";
import { groupDays } from "../utils/dayRows";
import { notifyError, notifySuccess, notifyWarning } from "../utils/notify";

/**
 * Filtro de situação na URL (`?filter=all|issues|pending|manual`, contracts/ui-routes.md; `issues`
 * = "Com pendência", feature 011 — vem do link da visão de equipes com `start`/`end` da janela).
 */
export const FILTER_PARAM = QUERY.filter;
type SituationFilter = PunchDayFilter;
const FILTERS: SituationFilter[] = ["all", "issues", "pending", "manual"];
/** Grupo "Sem equipe" no segmento `:teamId` */
const UNASSIGNED_KEY = QUERY_VALUES.noTeam;

/** Status da API quando outra pessoa já analisou a marcação. */
const ALREADY_REVIEWED_STATUS = 409;

const NO_DAYS: DayRecord[] = [];

const isSituationFilter = (value: string | null): value is SituationFilter =>
  value !== null && (FILTERS as string[]).includes(value);

interface RejectTarget {
  punch: PunchInfo;
  label: string;
  date: string;
  /** Horário da marcação original, quando é uma correção */
  correctionOf: string | null;
}

/** `:teamId` da rota: id da equipe, "Sem equipe" (só o responsável) ou inválido. */
type TeamKey = number | typeof UNASSIGNED_KEY | null;

const parseTeamKey = (raw: string | undefined, isOwner: boolean): TeamKey => {
  if (raw === UNASSIGNED_KEY) return isOwner ? UNASSIGNED_KEY : null;
  const id = Number(raw);
  return Number.isInteger(id) && id > 0 ? id : null;
};

/** Data desde a qual o membro não registra ponto: a mais recente entre o cargo vigente e a jornada vigente. */
const noPunchSince = (member: MemberInfo, today: string): string | null => {
  const dates: string[] = [];
  if (member.currentSchedule && !member.currentSchedule.recordsPunches) dates.push(member.currentSchedule.effectiveFrom);
  const position = [...(member.positionHistory ?? [])]
    .filter((item) => item.effectiveFrom <= today)
    .sort((a, b) => b.effectiveFrom.localeCompare(a.effectiveFrom))[0];
  if (position) dates.push(position.effectiveFrom);
  dates.sort();
  return dates[dates.length - 1] ?? null;
};

/**
 * Pontos do colaborador (`/teams/:teamId/members/:memberId`, components.md §12.12, mockup
 * collaborator-punches.html; US5, FR-024/FR-025): cabeçalho com nome, cargo, equipe e situação de
 * hoje; `PeriodFilter` (mês, um dia ou intervalo) e situação "Todas · Com pendência · Aguardando aprovação · Manuais"
 * (`?filter=`); totais do período; dias (`DayCard`) com aprovar/rejeitar nas marcações pendentes
 * (motivo opcional, 409 tratado, recarga do dia — N-02). O gerente que vê os próprios pontos não
 * aprova; quem hoje não registra ponto ganha o aviso "Não registra ponto".
 */
const CollaboratorPunchesPage = () => {
  const { t } = useTranslation();
  const { teamId: rawTeam, memberId: rawMember } = useParams();
  const [searchParams, setSearchParams] = useSearchParams();
  const period = usePeriodFilter();
  const isDesktop = useIsDesktop();
  const { activeCompany } = useCompany();
  const { isOwner, managedTeams } = useRole();
  const { isOnline } = useConnectivity();
  const { selected, get } = useMembers();
  const { overview, collaborators, collaboratorsTeamId, reviewedSinceCollaborators, loadOverview, loadCollaborators } =
    useTeam();
  const history = useHistory();
  const { refreshCount } = useApprovals();
  const timeZone = activeCompany?.timeZone ?? DEFAULT_TIME_ZONE;
  const today = todayInZone(timeZone);
  const offline = !isOnline;
  // Feature 005: empresa bloqueada — aprovar/rejeitar indisponíveis com o motivo (§15.9)
  const { blocked: companyBlocked, blockedError, handleBlockedError } = useCompanyBlocked();
  const { month, start, end } = period.query;

  const memberId = Number(rawMember);
  const validMember = Number.isInteger(memberId) && memberId > 0;
  const teamKey = parseTeamKey(rawTeam, isOwner);
  const valid = validMember && teamKey !== null;
  const isUnassigned = teamKey === UNASSIGNED_KEY;
  const teamId = typeof teamKey === "number" ? teamKey : null;

  const rawFilter = searchParams.get(FILTER_PARAM);
  const situation: SituationFilter = isSituationFilter(rawFilter) ? rawFilter : "all";
  const apiFilter: PunchDayFilter = situation;

  const [loadingMember, setLoadingMember] = useState(valid);
  const [memberError, setMemberError] = useState<string | null>(null);
  const [rejectTarget, setRejectTarget] = useState<RejectTarget | null>(null);
  const [rejectNote, setRejectNote] = useState("");
  // Feature 012: justificar (registro direto) e remover a justificativa de um dia
  const [justifyDate, setJustifyDate] = useState<string | null>(null);
  const [justifyOpen, setJustifyOpen] = useState(false);
  const [justifyKey, setJustifyKey] = useState(0);
  const [removeTarget, setRemoveTarget] = useState<DayJustification | null>(null);
  const [removeOpen, setRemoveOpen] = useState(false);

  const member: MemberInfo | null = selected?.memberId === memberId ? selected : null;

  const loadMember = useCallback(async () => {
    if (!valid) return;
    try {
      setLoadingMember(true);
      setMemberError(null);
      await get(memberId);
    } catch (err) {
      setMemberError(toErrorMessage(err));
    } finally {
      setLoadingMember(false);
    }
  }, [valid, memberId, get]);

  useEffect(() => {
    void loadMember();
  }, [loadMember]);

  // Situação de hoje (selo do cabeçalho) vem do resumo da equipe
  useEffect(() => {
    if (valid) void loadCollaborators(isUnassigned ? null : teamId);
  }, [valid, isUnassigned, teamId, loadCollaborators]);

  // "Sem equipe" aberto pela URL: o resumo das equipes diz se a empresa tem equipes (FR-022)
  const hasOverview = overview.length > 0;
  useEffect(() => {
    if (valid && isUnassigned && !hasOverview) void loadOverview();
  }, [valid, isUnassigned, hasOverview, loadOverview]);

  const { load: loadHistory } = history;
  const reloadDays = useCallback(
    () => loadHistory({ month, start, end }, memberId, apiFilter),
    [loadHistory, month, start, end, memberId, apiFilter],
  );

  useEffect(() => {
    if (valid) void reloadDays();
  }, [valid, reloadDays]);

  const current = history.memberId === memberId && history.filter === apiFilter;
  const days = current ? history.days : NO_DAYS;
  const summary = history.memberId === memberId ? history.summary : null;
  const items = useMemo(() => groupDays(days, today), [days, today]);

  const expectedTeam = isUnassigned ? null : teamId;
  const collaborator =
    collaboratorsTeamId === expectedTeam ? (collaborators.find((item) => item.memberId === memberId) ?? null) : null;

  // Empresa sem nenhuma equipe: todos formam uma equipe só, "Colaboradores" (FR-022)
  const noTeams = hasOverview && overview.every((item) => item.teamId === null);
  const teamName = isUnassigned
    ? t(noTeams ? "equipes:view.allCollaborators" : "equipes:view.unassigned")
    : (member?.teams.find((item) => item.teamId === teamId)?.name ??
      managedTeams.find((item) => item.teamId === teamId)?.name ??
      overview.find((item) => item.teamId === teamId)?.name ??
      t("equipes:detail.title"));
  // Volta para a aba "Equipes" com a equipe aberta (US3 ajusta `/app` para quem só tem Equipes)
  const backTo = paths.appTeams({ [QUERY.team]: isUnassigned ? UNASSIGNED_KEY : String(teamId) });

  const setFilter = (value: SituationFilter) => {
    setSearchParams(
      (previous) => {
        const params = new URLSearchParams(previous);
        if (value === "all") params.delete(FILTER_PARAM);
        else params.set(FILTER_PARAM, value);
        return params;
      },
      { replace: true },
    );
  };

  if (!valid) {
    return (
      <>
        <PageHeader title={t("equipes:collaborator.title")} backTo={paths.appTeams()} backLabel={t("equipes:title")} />
        <ErrorState title={t("equipes:collaborator.notFound")} message={t("equipes:collaborator.notFoundText")} />
      </>
    );
  }

  if (!member) {
    return (
      <>
        <PageHeader title={t("equipes:collaborator.title")} backTo={backTo} backLabel={teamName} />
        {loadingMember || !memberError ? (
          <LoadingState lines={6} />
        ) : (
          <ErrorState message={memberError} onRetry={() => void loadMember()} retrying={loadingMember} />
        )}
      </>
    );
  }

  const isSelf = member.memberId === activeCompany?.myAccess.memberId;
  // Gerente não aprova as próprias marcações; o responsável pode (como em Aprovações)
  const canReview = !isSelf || isOwner;
  const firstName = member.name.split(" ")[0] ?? member.name;
  const isTeamManager =
    collaborator?.isManager ?? (teamId !== null && member.managedTeams.some((item) => item.teamId === teamId));
  const recordsToday = collaborator ? collaborator.recordsPunches : member.currentSchedule?.recordsPunches !== false;
  const since = recordsToday ? null : noPunchSince(member, today);
  const positionName = member.position?.name ?? t("equipes:picker.noPosition");
  // Pendências do selo (A-3): as análises feitas aqui depois da carga da equipe já descontam
  const pendingToReview = collaborator ? Math.max(0, collaborator.pendingPunches - reviewedSinceCollaborators) : 0;

  // --- Aprovar / rejeitar --------------------------------------------------------------------

  const punchLabel = (punch: PunchInfo, name: string): string =>
    name === t("ponto:extra")
      ? t("aprovacoes:extraLabel", { time: punch.localTime })
      : t("aprovacoes:punchLabel", { name, time: punch.localTime });

  const originalTimeOf = (punch: PunchInfo): string | null => {
    if (punch.replacesPunchId === null) return null;
    for (const day of days) {
      const found = day.punches.find((item) => item.punchId === punch.replacesPunchId);
      if (found) return found.localTime;
    }
    return null;
  };

  const reviewFailed = (err: unknown) => {
    if (handleBlockedError(err)) return;
    if (isApiError(err) && err.status === ALREADY_REVIEWED_STATUS) {
      notifyWarning(t("aprovacoes:conflict"), t("aprovacoes:conflictText"));
      return;
    }
    notifyError(toErrorMessage(err));
  };

  const handleApprove = async (punch: PunchInfo) => {
    try {
      await history.review("approve", punch.punchId);
      notifySuccess(t("aprovacoes:approved"));
    } catch (err) {
      reviewFailed(err);
    } finally {
      void refreshCount();
    }
  };

  const handleReject = async () => {
    if (!rejectTarget) return;
    try {
      await history.review("reject", rejectTarget.punch.punchId, rejectNote);
      notifySuccess(t("aprovacoes:rejected"));
    } catch (err) {
      reviewFailed(err);
      // 409: a lista já foi atualizada; o modal fecha. Outros erros mantêm o modal aberto.
      if (!(isApiError(err) && err.status === ALREADY_REVIEWED_STATUS)) throw err;
    } finally {
      void refreshCount();
    }
  };

  // --- Justificativa (feature 012, components.md §22.1/§22.4) ----------------------------------

  const joinedYmd = toYmdInZone(member.joinedAt, timeZone);
  // Mesma permissão da análise: gerente não justifica o próprio dia; o responsável pode
  const canJustify = canReview && !companyBlocked;

  const openJustify = (date: string) => {
    setJustifyDate(date);
    setJustifyKey((key) => key + 1);
    setJustifyOpen(true);
  };

  /** Período, selo de pendências do colaborador e contador de Aprovações refletem o servidor */
  const refreshAfterJustification = () => {
    void reloadDays();
    void loadCollaborators(isUnassigned ? null : teamId);
    void refreshCount();
  };

  const openRemove = (justification: DayJustification) => {
    setRemoveTarget(justification);
    setRemoveOpen(true);
  };

  /** Depois de remover (o período já recarrega no contexto): selo do colaborador e contador */
  const refreshAfterRemove = () => {
    void loadCollaborators(isUnassigned ? null : teamId);
    void refreshCount();
  };

  const renderReview = (punch: PunchInfo, name: string) => {
    if (!canReview) {
      return (
        <p className="mt-2 flex items-start gap-1.5 text-caption text-text">
          <Info aria-hidden="true" className="mt-px size-4 shrink-0 text-primary" />
          {t("equipes:collaborator.ownPunch")}
        </p>
      );
    }
    const label = punchLabel(punch, name);
    const busy = history.reviewing.includes(punch.punchId);
    const offlineId = `revisao-offline-${punch.punchId}`;
    return (
      <div className="mt-2 flex flex-col gap-1">
        <div className="grid grid-cols-2 gap-2 lg:flex lg:justify-end">
          <Button
            variant="reject"
            size="sm"
            disabled={offline || busy}
            aria-disabled={companyBlocked || undefined}
            aria-describedby={companyBlocked ? "colaborador-bloqueio" : offline ? offlineId : undefined}
            aria-label={t("aprovacoes:rejectLabel", { punch: label, name: member.name })}
            onClick={() => {
              if (companyBlocked) return;
              setRejectNote("");
              setRejectTarget({ punch, label, date: punch.workDate, correctionOf: originalTimeOf(punch) });
            }}
            icon={<X aria-hidden="true" className="size-5" />}
          >
            {t("aprovacoes:reject")}
          </Button>
          <Button
            variant="success"
            size="sm"
            disabled={offline || busy}
            aria-disabled={companyBlocked || undefined}
            aria-describedby={companyBlocked ? "colaborador-bloqueio" : offline ? offlineId : undefined}
            aria-label={t("aprovacoes:approveLabel", { punch: label, name: member.name })}
            onClick={() => {
              if (!companyBlocked) void handleApprove(punch);
            }}
            icon={<Check aria-hidden="true" className="size-5" />}
          >
            {t("aprovacoes:approve")}
          </Button>
        </div>
        {offline && (
          <p id={offlineId} className="text-caption text-muted lg:text-right">
            {t("comum:availableOnline")}
          </p>
        )}
      </div>
    );
  };

  // --- Conteúdo ------------------------------------------------------------------------------

  const summaryCard = summary && (
    <SummaryHeader summary={summary} today={today} title={period.label} weeks={isDesktop ? "open" : "collapsed"} />
  );

  const showAll = (
    <Button variant="secondary" size="sm" onClick={() => setFilter("all")}>
      {t("equipes:collaborator.showAll")}
    </Button>
  );

  const emptyState =
    situation === "issues" ? (
      <EmptyState icon={ClipboardCheck} title={t("equipes:collaborator.emptyIssues")} action={showAll} />
    ) : situation === "pending" ? (
      <EmptyState icon={ClipboardCheck} title={t("equipes:collaborator.emptyPending")} action={showAll} />
    ) : situation === "manual" ? (
      <EmptyState
        icon={PenLine}
        title={t("equipes:collaborator.emptyManual")}
        description={t("equipes:collaborator.emptyManualText", { name: firstName })}
        action={showAll}
      />
    ) : (
      <EmptyState icon={History} title={t("historico:empty")} />
    );

  const subtitle = (
    <>
      <span className="block text-caption text-muted">
        {positionName} · {teamName}
        {isTeamManager && (
          <>
            {" · "}
            <ShieldCheck aria-hidden="true" className="inline size-3.5 align-[-2px] text-success" />{" "}
            {t("comum:roles.manager")}
          </>
        )}
      </span>
      {collaborator && (
        <span className="mt-1.5 flex flex-wrap items-center gap-1.5">
          <span className="flex">
            <span className="sr-only">{t("equipes:collaborator.todayLabel")} </span>
            <DaySituationBadge situation={collaborator.daySituation} />
          </span>
          {/* A-3: o mesmo selo do `CollaboratorRow` — ícone + texto, não só a cor */}
          {pendingToReview > 0 && (
            <span className="inline-flex h-6 w-fit items-center gap-1 rounded-sm bg-warning-soft px-2 text-caption font-semibold text-warning">
              <Hourglass aria-hidden="true" className="size-3.5" strokeWidth={2.25} />
              {t("equipes:card.pending", { count: pendingToReview })}
            </span>
          )}
        </span>
      )}
    </>
  );

  return (
    <>
      <PageHeader
        title={isSelf ? t("equipes:collaborator.selfName", { name: member.name }) : member.name}
        documentTitle={member.name}
        subtitle={subtitle}
        backTo={backTo}
        backLabel={teamName}
        leading={<Avatar name={member.name} size="lg" />}
        className="mb-4"
      />

      {!recordsToday && (
        <div role="note" className="mb-4 flex items-start gap-2.5 rounded-control bg-exempt-soft px-3.5 py-3 text-body-sm text-text">
          <TimerOff aria-hidden="true" className="mt-0.5 size-5 shrink-0 text-exempt" />
          <p className="min-w-0 flex-1">
            {since ? (
              <Trans
                t={t}
                i18nKey="equipes:collaborator.noPunchSince"
                values={{ name: firstName, date: formatYmdNumeric(since), position: positionName }}
                components={{ strong: <strong className="font-bold" /> }}
              />
            ) : (
              t("equipes:collaborator.noPunch", { name: firstName, position: positionName })
            )}
          </p>
        </div>
      )}

      <div className="grid gap-4 lg:grid-cols-[minmax(0,1fr)_340px] lg:items-start lg:gap-6">
        <section aria-labelledby="colaborador-periodo" className="flex min-w-0 flex-col gap-3">
          <h2 id="colaborador-periodo" className="sr-only">
            {t("equipes:collaborator.periodTitle")}
          </h2>
          <PeriodFilter filter={period} className="rounded-control border border-separator bg-surface p-0.5" />
          <SegmentedControl
            label={t("equipes:collaborator.filter")}
            value={situation}
            onChange={setFilter}
            options={FILTERS.map((value) => ({ value, label: t(`equipes:collaborator.filters.${value}`) }))}
            className="flex-wrap"
          />
          <StaleDataNotice stale={history.stale} fetchedAt={history.fetchedAt} timeZone={timeZone} />
          {companyBlocked && canReview && <BlockedReason id="colaborador-bloqueio" inline />}
          {blockedError && (
            <Notice variant="danger" role="alert">
              {blockedError}
            </Notice>
          )}
          {!isDesktop && summaryCard}
          {history.loading && days.length === 0 ? (
            <LoadingState lines={5} />
          ) : history.error && days.length === 0 ? (
            <ErrorState message={history.error} onRetry={() => void reloadDays()} retrying={history.loading} />
          ) : items.length === 0 ? (
            <div className="rounded-card border border-separator bg-surface shadow-sm">{emptyState}</div>
          ) : (
            <ul aria-label={t("historico:listLabel")} className="flex flex-col gap-3">
              {items.map((item) =>
                item.kind === "off" ? (
                  <li key={item.days[0]?.date}>
                    <DaysOffCard days={item.days} noPunch={item.noPunch} />
                  </li>
                ) : (
                  <li key={item.day.date}>
                    <DayCard
                      day={item.day}
                      today={today}
                      timeZone={timeZone}
                      renderReview={renderReview}
                      actionsDisabled={offline}
                      onJustify={canJustify && item.day.date >= joinedYmd ? openJustify : undefined}
                      justifyFuture
                      onRemoveJustification={canJustify ? openRemove : undefined}
                      viewerMemberId={activeCompany?.myAccess.memberId}
                      approvalsHref={paths.approvals()}
                    />
                  </li>
                ),
              )}
            </ul>
          )}
        </section>

        {isDesktop && <aside className="flex flex-col gap-4 lg:sticky lg:top-6">{summaryCard}</aside>}
      </div>

      <ConfirmModal
        open={rejectTarget !== null}
        onOpenChange={(open) => (open ? undefined : setRejectTarget(null))}
        onConfirm={handleReject}
        title={t("aprovacoes:rejectTitle")}
        description={
          rejectTarget
            ? [
                t("aprovacoes:rejectDescription", {
                  name: member.name,
                  punch: rejectTarget.label,
                  date: formatYmdShort(rejectTarget.date),
                }),
                rejectTarget.correctionOf ? t("aprovacoes:rejectCorrectionNote", { time: rejectTarget.correctionOf }) : "",
              ]
                .filter(Boolean)
                .join(" ")
            : undefined
        }
        confirmLabel={t("aprovacoes:rejectConfirm")}
        confirmLoadingLabel={t("aprovacoes:rejecting")}
        variant="danger"
      >
        <TextArea
          label={t("aprovacoes:rejectReason")}
          optional
          placeholder={t("aprovacoes:rejectReasonPlaceholder")}
          help={t("aprovacoes:rejectReasonHelp", { name: firstName })}
          value={rejectNote}
          maxLength={JUSTIFICATION_MAX_LENGTH}
          showCounter
          onChange={(event) => setRejectNote(event.target.value)}
        />
      </ConfirmModal>

      {justifyDate && (
        <LazyJustifyDayModal
          key={justifyKey}
          open={justifyOpen}
          onOpenChange={setJustifyOpen}
          date={justifyDate}
          mode="direct"
          memberName={member.name}
          submit={(input) => history.justify(memberId, { date: justifyDate, ...input })}
          onDone={refreshAfterJustification}
          onConflict={refreshAfterJustification}
        />
      )}

      {removeTarget && (
        <LazyRemoveJustificationModal
          open={removeOpen}
          onOpenChange={setRemoveOpen}
          justification={removeTarget}
          action="remove"
          memberName={member.name}
          remove={history.removeJustification}
          onSettled={refreshAfterRemove}
          handleError={handleBlockedError}
        />
      )}
    </>
  );
};

export default CollaboratorPunchesPage;
