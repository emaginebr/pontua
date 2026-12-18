import { useEffect, useMemo, useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { Ban, CircleCheck, ClipboardCheck, Ellipsis, Eye, History, PenLine, Plus } from "lucide-react";
import { Button } from "../components/Button";
import { buttonClasses } from "../components/buttonStyles";
import { ConfirmModal } from "../components/ConfirmModal";
import { DayCard, DaysOffCard } from "../components/DayCard";
import { EmptyState } from "../components/EmptyState";
import { ErrorState } from "../components/ErrorState";
import { LoadingState } from "../components/LoadingState";
import { ManualPunchModal } from "../components/ManualPunchModal";
import type { ManualOriginal } from "../components/ManualPunchModal";
import { Modal, ModalBody, ModalContent, ModalDescription, ModalHeader, ModalTitle } from "../components/Modal";
import { PageHeader } from "../components/PageHeader";
import { PeriodFilter } from "../components/PeriodFilter";
import { SegmentedControl } from "../components/SegmentedControl";
import { StaleDataNotice } from "../components/StaleDataNotice";
import { SummaryHeader } from "../components/SummaryHeader";
import { useCompany } from "../hooks/useCompany";
import { useConnectivity } from "../hooks/useConnectivity";
import { useHistory } from "../hooks/useHistory";
import { useIsDesktop } from "../hooks/useMediaQuery";
import { usePeriodFilter } from "../hooks/usePeriodFilter";
import { usePunch } from "../hooks/usePunch";
import { useRole } from "../hooks/useRole";
import { QUERY, paths } from "../routes/paths";
import { toErrorMessage } from "../Services/apiClient";
import { LazyJustifyDayModal, LazyRemoveJustificationModal } from "../components/lazyModals";
import type { DayJustification } from "../types/justification";
import type { DayRecord, ManualPunchInput, PunchDayFilter, PunchInfo } from "../types/punch";
import { DEFAULT_TIME_ZONE, applyServerOffset, formatTimeInZone, formatYmdShort, todayInZone } from "../utils/dateTime";
import { groupDays } from "../utils/dayRows";
import { isInManualWindow, manualWindow } from "../utils/manualWindow";
import { notifyError, notifySuccess } from "../utils/notify";
import { isCompanyBlocked } from "../utils/plan";
import { BlockedReason } from "../components/BlockedReason";

const NO_DAYS: DayRecord[] = [];

/**
 * Situação do histórico (`?filter=`, feature 011, research R-05): "Todos", "Com pendência"
 * (`issues`: sem marcação, incompleto ou aguardando aprovação) e "Aguardando aprovação" (`pending`).
 */
type HistorySituation = Extract<PunchDayFilter, "all" | "issues" | "pending">;
const HISTORY_SITUATIONS: HistorySituation[] = ["all", "issues", "pending"];

const isHistorySituation = (value: string | null): value is HistorySituation =>
  value !== null && (HISTORY_SITUATIONS as string[]).includes(value);

interface ManualState {
  mode: "include" | "correct";
  date: string;
  original: ManualOriginal | null;
  /** Hora "agora" no fuso da empresa quando a folha abriu */
  nowTime: string;
  /** Remonta a folha (formulário limpo) a cada abertura */
  key: number;
}

interface ActionTarget {
  punch: PunchInfo;
  name: string;
}

/**
 * Histórico (`/history`, mockup history.html; US5, FR-015–FR-017, FR-024): filtro de período,
 * totais e semanas, dias com marcações, "Incluir marcação", corrigir horário, cancelar pedido
 * pendente e detalhe da marcação.
 */
const HistoryPage = () => {
  const { t } = useTranslation();
  const filter = usePeriodFilter();
  const isDesktop = useIsDesktop();
  const { activeCompany, me } = useCompany();
  const { hasClock, isOwner } = useRole();
  const { isOnline, serverOffset } = useConnectivity();
  const {
    days,
    summary,
    memberId,
    filter: loadedFilter,
    loading,
    error,
    stale,
    fetchedAt,
    load,
    reload,
    createManual,
    cancel,
    justify,
    removeJustification,
  } = useHistory();
  const { loadPendingDays } = usePunch();
  const [searchParams, setSearchParams] = useSearchParams();
  // Feature 011: `?filter=issues|pending` (o aviso da tela de ponto abre `issues` com a janela)
  const rawSituation = searchParams.get(QUERY.filter);
  const situation: HistorySituation = isHistorySituation(rawSituation) ? rawSituation : "all";
  const timeZone = activeCompany?.timeZone ?? DEFAULT_TIME_ZONE;
  const today = todayInZone(timeZone, applyServerOffset(serverOffset));
  const manualRange = manualWindow(today, activeCompany?.manualRetroDays ?? 0, me?.joinedAt, timeZone);
  const { month, start, end } = filter.query;
  const offline = !isOnline;
  const companyBlocked = isCompanyBlocked(activeCompany);

  const [manual, setManual] = useState<ManualState | null>(null);
  const [manualOpen, setManualOpen] = useState(false);
  const [actionTarget, setActionTarget] = useState<ActionTarget | null>(null);
  const [cancelTarget, setCancelTarget] = useState<ActionTarget | null>(null);
  // Feature 012: "Justificar" (modal lazy) e cancelar/remover a justificativa do dia
  const [justifyDate, setJustifyDate] = useState<string | null>(null);
  const [justifyOpen, setJustifyOpen] = useState(false);
  const [justifyKey, setJustifyKey] = useState(0);
  const [removeTarget, setRemoveTarget] = useState<DayJustification | null>(null);
  const [removeOpen, setRemoveOpen] = useState(false);

  useEffect(() => {
    void load({ month, start, end }, null, situation);
  }, [load, month, start, end, situation]);

  const setSituation = (value: HistorySituation) => {
    setSearchParams(
      (previous) => {
        const params = new URLSearchParams(previous);
        if (value === "all") params.delete(QUERY.filter);
        else params.set(QUERY.filter, value);
        return params;
      },
      { replace: true },
    );
  };

  // Dados de outro membro (detalhe de membro) ou de outro filtro não aparecem aqui
  const ownDays = memberId === null && loadedFilter === situation ? days : NO_DAYS;
  const ownSummary = memberId === null ? summary : null;
  const items = useMemo(() => groupDays(ownDays, today), [ownDays, today]);
  /** Marcações com correção pendente (não se pede outra em cima) */
  const pendingCorrected = useMemo(() => {
    const ids = new Set<number>();
    ownDays.forEach((day) =>
      day.punches.forEach((punch) => {
        if (punch.status === "pending" && punch.replacesPunchId !== null) ids.add(punch.replacesPunchId);
      }),
    );
    return ids;
  }, [ownDays]);

  const canCorrect = (punch: PunchInfo): boolean =>
    (punch.status === "valid" || punch.status === "approved") &&
    !pendingCorrected.has(punch.punchId) &&
    isInManualWindow(punch.workDate, manualRange);
  const canCancel = (punch: PunchInfo): boolean => punch.status === "pending" && punch.kind === "manual";

  const openManual = (mode: ManualState["mode"], date: string, original: ManualOriginal | null = null) => {
    setActionTarget(null);
    setManual({
      mode,
      date,
      original,
      nowTime: formatTimeInZone(applyServerOffset(serverOffset), timeZone),
      key: Date.now(),
    });
    setManualOpen(true);
  };

  const submitManual = async (input: ManualPunchInput) => {
    await createManual(input);
    notifySuccess(t("historico:manual.sent"), t("historico:manual.sentDescription"));
  };

  const handleCancel = async () => {
    if (!cancelTarget) return;
    try {
      await cancel(cancelTarget.punch.punchId);
      notifySuccess(t("historico:cancel.done"));
    } catch (err) {
      notifyError(toErrorMessage(err));
      throw err;
    }
  };

  const punchLabel = (target: ActionTarget) => `${target.name} ${target.punch.localTime}`;

  // --- Justificativa (feature 012, components.md §22.1/§22.4) ---
  // Dono justifica o próprio dia direto (R-04); os demais pedem aprovação
  const justifyMode = isOwner ? "direct" : "request";

  const openJustify = (date: string) => {
    setActionTarget(null);
    setJustifyDate(date);
    setJustifyKey((key) => key + 1);
    setJustifyOpen(true);
  };

  /** Período e aviso de pendências da tela de ponto (011) refletem o servidor */
  const refreshAfterJustification = () => {
    void reload();
    void loadPendingDays();
  };

  const openRemove = (justification: DayJustification) => {
    setRemoveTarget(justification);
    setRemoveOpen(true);
  };

  const renderPunchAction = (punch: PunchInfo, name: string) => (
    <Button
      variant="icon"
      aria-label={t("historico:actions.label", { punch: `${name} ${punch.localTime}` })}
      onClick={() => setActionTarget({ punch, name })}
      icon={<Ellipsis aria-hidden="true" className="size-5" />}
    />
  );

  // Feature 003: sem ponto hoje, "Incluir marcação" fica só nos dias (anteriores) que registravam ponto.
  // Feature 005: empresa bloqueada — visível, indisponível e com o motivo; some dos dias (§15.9)
  const includeButton = hasClock && (
    <Button
      variant="secondary"
      size="sm"
      onClick={() => {
        if (!companyBlocked) openManual("include", today);
      }}
      disabled={offline}
      aria-disabled={companyBlocked || undefined}
      aria-describedby={companyBlocked ? "historico-bloqueio" : offline ? "historico-offline" : undefined}
      icon={<Plus aria-hidden="true" className="size-5" />}
    >
      {t("historico:include")}
    </Button>
  );

  const showSkeleton = loading && ownDays.length === 0;
  const showError = Boolean(error) && ownDays.length === 0;

  const summaryCard = ownSummary && (
    <SummaryHeader
      summary={ownSummary}
      today={today}
      title={filter.label}
      weeks={isDesktop ? "open" : "collapsed"}
      className={isDesktop ? "lg:sticky lg:top-6" : undefined}
    />
  );

  return (
    <>
      <PageHeader title={t("historico:title")} subtitle={t("historico:subtitle")} actions={includeButton || undefined} />
      {hasClock && companyBlocked ? (
        <BlockedReason id="historico-bloqueio" inline className="-mt-4 mb-4" />
      ) : (
        offline &&
        hasClock && (
          <p id="historico-offline" className="-mt-4 mb-4 text-caption text-muted">
            {t("comum:availableOnline")}
          </p>
        )
      )}

      <PeriodFilter filter={filter} className="mb-3 rounded-control border border-separator bg-surface p-0.5" />
      <SegmentedControl
        label={t("historico:filter")}
        value={situation}
        onChange={setSituation}
        options={HISTORY_SITUATIONS.map((value) => ({ value, label: t(`historico:filters.${value}`) }))}
        className="mb-4 flex-wrap"
      />
      <StaleDataNotice stale={stale} fetchedAt={fetchedAt} timeZone={timeZone} className="mb-4" />

      {showSkeleton ? (
        <LoadingState lines={6} />
      ) : showError ? (
        <ErrorState message={error} onRetry={() => void load({ month, start, end }, null, situation)} retrying={loading} />
      ) : (
        <div className="grid gap-4 lg:grid-cols-[minmax(0,1fr)_320px] lg:items-start lg:gap-6">
          <div className="flex flex-col gap-3">
            {!isDesktop && summaryCard}
            {items.length === 0 && situation !== "all" ? (
              <EmptyState
                icon={situation === "issues" ? CircleCheck : ClipboardCheck}
                title={t(situation === "issues" ? "historico:emptyIssues" : "historico:emptyPending")}
                description={situation === "issues" ? t("historico:emptyIssuesText") : undefined}
                action={
                  <Button variant="secondary" size="sm" onClick={() => setSituation("all")}>
                    {t("historico:showAll")}
                  </Button>
                }
              />
            ) : items.length === 0 ? (
              <EmptyState
                icon={History}
                title={t("historico:empty")}
                description={t("historico:emptyText")}
                action={
                  hasClock && !companyBlocked ? (
                    <Button variant="secondary" onClick={() => openManual("include", today)} disabled={offline}>
                      {t("historico:include")}
                    </Button>
                  ) : undefined
                }
              />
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
                        actionsDisabled={offline}
                        onInclude={
                          !companyBlocked && isInManualWindow(item.day.date, manualRange)
                            ? (date) => openManual("include", date)
                            : undefined
                        }
                        renderPunchAction={renderPunchAction}
                        onJustify={
                          !companyBlocked && isInManualWindow(item.day.date, manualRange) ? openJustify : undefined
                        }
                        onCancelJustification={companyBlocked ? undefined : openRemove}
                        onRemoveJustification={isOwner && !companyBlocked ? openRemove : undefined}
                        viewerMemberId={me?.memberId}
                      />
                    </li>
                  ),
                )}
              </ul>
            )}
          </div>
          {isDesktop && <aside aria-label={t("historico:summary.label")}>{summaryCard}</aside>}
        </div>
      )}

      {manual && (
        <ManualPunchModal
          key={manual.key}
          open={manualOpen}
          onOpenChange={setManualOpen}
          mode={manual.mode}
          original={manual.original}
          initialDate={manual.date}
          minDate={manualRange.min}
          maxDate={manualRange.max}
          nowTime={manual.nowTime}
          onSubmit={submitManual}
        />
      )}

      <Modal open={actionTarget !== null} onOpenChange={(open) => (open ? undefined : setActionTarget(null))}>
        <ModalContent>
          <ModalHeader>
            <ModalTitle>{actionTarget ? punchLabel(actionTarget) : ""}</ModalTitle>
            <ModalDescription>{actionTarget ? formatYmdShort(actionTarget.punch.workDate) : ""}</ModalDescription>
          </ModalHeader>
          {actionTarget && (
            <ModalBody>
              {canCorrect(actionTarget.punch) && (
                <Button
                  variant="secondary"
                  fullWidth
                  disabled={offline}
                  onClick={() =>
                    openManual("correct", actionTarget.punch.workDate, {
                      punch: actionTarget.punch,
                      name: actionTarget.name,
                    })
                  }
                  icon={<PenLine aria-hidden="true" className="size-5" />}
                >
                  {t("historico:actions.correct")}
                </Button>
              )}
              {canCancel(actionTarget.punch) && (
                <Button
                  variant="danger-ghost"
                  fullWidth
                  disabled={offline}
                  onClick={() => {
                    setCancelTarget(actionTarget);
                    setActionTarget(null);
                  }}
                  icon={<Ban aria-hidden="true" className="size-5" />}
                >
                  {t("historico:actions.cancel")}
                </Button>
              )}
              <Link
                to={paths.punchDetail(actionTarget.punch.punchId)}
                state={{ from: paths.history() }}
                className={buttonClasses({ variant: "tertiary", fullWidth: true })}
              >
                <Eye aria-hidden="true" className="size-5" />
                {t("historico:actions.details")}
              </Link>
              {offline && <p className="text-caption text-muted">{t("comum:availableOnline")}</p>}
            </ModalBody>
          )}
        </ModalContent>
      </Modal>

      <ConfirmModal
        open={cancelTarget !== null}
        onOpenChange={(open) => (open ? undefined : setCancelTarget(null))}
        onConfirm={handleCancel}
        title={t("historico:cancel.title")}
        description={
          cancelTarget
            ? t("historico:cancel.description", {
                punch: punchLabel(cancelTarget),
                date: formatYmdShort(cancelTarget.punch.workDate),
              })
            : undefined
        }
        confirmLabel={t("historico:cancel.confirm")}
        confirmLoadingLabel={t("historico:cancel.cancelling")}
        cancelLabel={t("historico:cancel.keep")}
        variant="danger"
      />

      {justifyDate && (
        <LazyJustifyDayModal
          key={justifyKey}
          open={justifyOpen}
          onOpenChange={setJustifyOpen}
          date={justifyDate}
          mode={justifyMode}
          submit={(input) => justify(null, { date: justifyDate, ...input })}
          onDone={refreshAfterJustification}
          onConflict={refreshAfterJustification}
        />
      )}

      {removeTarget && (
        <LazyRemoveJustificationModal
          open={removeOpen}
          onOpenChange={setRemoveOpen}
          justification={removeTarget}
          // Cancelar o próprio pedido ou (dono) remover a justificativa do próprio dia
          action={removeTarget.status === "pending" ? "cancel" : "remove"}
          memberName={me?.name ?? ""}
          remove={removeJustification}
          onSettled={() => void loadPendingDays()}
        />
      )}
    </>
  );
};

export default HistoryPage;
