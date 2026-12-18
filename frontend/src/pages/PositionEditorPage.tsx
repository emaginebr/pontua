import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import type { FormEvent } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { Trans, useTranslation } from "react-i18next";
import { Archive, Save, TimerOff, Trash2, Users } from "lucide-react";
import { ArchivedBadge } from "../components/ArchivedBadge";
import { ArchivedPositionView } from "../components/ArchivedPositionView";
import { Button } from "../components/Button";
import { DaySituationBadge } from "../components/DaySituationBadge";
import { ErrorState } from "../components/ErrorState";
import { FormActionBar } from "../components/FormActionBar";
import { LoadingState } from "../components/LoadingState";
import { Notice } from "../components/Notice";
import { PageHeader } from "../components/PageHeader";
import { PlanLimitError } from "../components/PlanLimitError";
import { LazyArchivePositionModal, LazyDeletePositionModal } from "../components/lazyModals";
import { RecordsPunchesSwitch } from "../components/RecordsPunchesSwitch";
import { LazyScheduleEditor } from "../components/LazyScheduleEditor";
import { ScheduleSummary } from "../components/ScheduleSummary";
import { StaleDataNotice } from "../components/StaleDataNotice";
import { TextField } from "../components/TextField";
import { useCompany } from "../hooks/useCompany";
import { useConnectivity } from "../hooks/useConnectivity";
import { useIsDesktop } from "../hooks/useMediaQuery";
import { usePositions } from "../hooks/usePositions";
import { useRole } from "../hooks/useRole";
import { QUERY_VALUES, paths } from "../routes/paths";
import { isApiError, isPlanLimitError, isPositionArchivedError, toErrorMessage } from "../Services/apiClient";

/** Lista de cargos e a aba "Arquivados" (`?status=archived`). */
const POSITIONS_PATH = paths.positions();
const ARCHIVED_POSITIONS_PATH = paths.positions({ status: QUERY_VALUES.archived });
import type { PositionInfo } from "../types/position";
import type { NoPunchScheduleInput, ScheduleInfo } from "../types/schedule";
import { DEFAULT_TIME_ZONE, formatYmdNumeric, isValidYmd, todayInZone } from "../utils/dateTime";
import { notifySuccess } from "../utils/notify";
import { isCompanyBlocked, planOf, positionsLimitOf } from "../utils/plan";
import { BlockedReason } from "../components/BlockedReason";
import { canDeletePosition, isArchivedPosition } from "../utils/position";
import {
  POSITION_NAME_MAX_LENGTH,
  defaultScheduleDraft,
  draftFromSchedule,
  mapApiScheduleErrors,
  orderedErrorKeys,
  scheduleFieldId,
  shapeFromDraft,
  shapeFromInfo,
  toScheduleInput,
  validateScheduleDraft,
} from "../utils/schedule";
import type { MappedApiErrors, ScheduleDraft, ScheduleErrors } from "../utils/schedule";

const ID_PREFIX = "jornada";
const NAME_FIELD_ID = "cargo-nome";
const NO_PUNCH_SWITCH_ID = "cargo-sem-ponto";
const NO_PUNCH_FROM_ID = "cargo-sem-ponto-vigencia";

/** Versão que registra ponto (versões antigas sem o campo contam como "registra"). */
const recordsPunches = (version: ScheduleInfo | null | undefined): boolean => version?.recordsPunches !== false;

/**
 * Editor de cargo e jornada (`/company/positions/new` e `/company/positions/:positionId`, mockup
 * position-editor.html; US3, FR-018): nome, jornada semanal/diária, vigência, histórico de
 * versões e exclusão com explicação de 422/409. Feature 003 (FR-001/FR-004): interruptor
 * "Não registra ponto" — ligado, a jornada sai do DOM e só a data de vigência é enviada
 * (`{ recordsPunches: false, effectiveFrom }`). Adendo de cargos da 004 (components.md §13.12):
 * bloco "Arquivar ou excluir" com confirmações, recusa 409 da exclusão virando "Arquivar cargo",
 * criação recusada por limite (`PlanLimitError`) e cargo arquivado em modo só leitura com
 * "Desarquivar".
 */
const PositionEditorPage = () => {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const { positionId: rawId } = useParams();
  const positionId = rawId !== undefined ? Number(rawId) : null;
  const isNew = positionId === null;
  const invalidId = positionId !== null && (!Number.isInteger(positionId) || positionId <= 0);
  const { activeCompany, reloadActiveCompany } = useCompany();
  const { isOnline } = useConnectivity();
  const { isOwner } = useRole();
  const isDesktop = useIsDesktop();
  const { get, create, rename, saveSchedule, unarchive, stale, fetchedAt } = usePositions();
  const timeZone = activeCompany?.timeZone ?? DEFAULT_TIME_ZONE;
  const today = todayInZone(timeZone);

  const [position, setPosition] = useState<PositionInfo | null>(null);
  const [loadingPosition, setLoadingPosition] = useState(!isNew);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [name, setName] = useState("");
  const [draft, setDraft] = useState<ScheduleDraft>(() => defaultScheduleDraft(today));
  const [initialInput, setInitialInput] = useState<string>("");
  const [nameError, setNameError] = useState<string | null>(null);
  const [errors, setErrors] = useState<ScheduleErrors>({});
  const [noPunch, setNoPunch] = useState(false);
  const [savedNoPunch, setSavedNoPunch] = useState(false);
  /** Vigência da versão "não registra ponto" em vigor no cargo salvo (A-7) */
  const [savedNoPunchSince, setSavedNoPunchSince] = useState<string | null>(null);
  const [noPunchFrom, setNoPunchFrom] = useState(today);
  const [noPunchError, setNoPunchError] = useState<string | null>(null);
  const [submitted, setSubmitted] = useState(false);
  const [formError, setFormError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);
  const [archiveOpen, setArchiveOpen] = useState(false);
  const [deleteOpen, setDeleteOpen] = useState(false);
  /** Criação recusada por limite do plano (422 `plan_limit_positions`) */
  const [limitError, setLimitError] = useState<string | null>(null);
  const [unarchiving, setUnarchiving] = useState(false);
  const [unarchiveLimit, setUnarchiveLimit] = useState<string | null>(null);
  const [unarchiveError, setUnarchiveError] = useState<string | null>(null);
  const formErrorRef = useRef<HTMLDivElement>(null);

  const companyId = activeCompany?.companyId ?? null;

  const load = useCallback(async () => {
    if (positionId === null || invalidId || companyId === null) return;
    try {
      setLoadingPosition(true);
      setLoadError(null);
      const info = await get(positionId);
      const history = info.scheduleHistory ?? [];
      const current = info.currentSchedule ?? history[0] ?? null;
      const exempt = info.recordsPunches === false || (current !== null && !recordsPunches(current));
      // Cargo sem ponto: ao desligar, a jornada volta com a última versão com horário (ou o padrão)
      const base = exempt ? (history.find((version) => recordsPunches(version) && version.days.length > 0) ?? null) : current;
      const nextDraft = draftFromSchedule(base, today);
      // Versão sem ponto em vigor: a atual ou, sem ela, a mais recente já iniciada no histórico
      const noPunchVersion = exempt
        ? current !== null && !recordsPunches(current)
          ? current
          : ([...history]
              .filter((version) => !recordsPunches(version) && version.effectiveFrom <= today)
              .sort((a, b) => b.effectiveFrom.localeCompare(a.effectiveFrom))[0] ?? null)
        : null;
      setPosition(info);
      setName(info.name);
      setDraft(nextDraft);
      setNoPunch(exempt);
      setSavedNoPunch(exempt);
      setSavedNoPunchSince(noPunchVersion?.effectiveFrom ?? null);
      setNoPunchFrom(today);
      setInitialInput(JSON.stringify(toScheduleInput({ ...nextDraft, effectiveFrom: "" }, false)));
    } catch (err) {
      setLoadError(toErrorMessage(err));
    } finally {
      setLoadingPosition(false);
    }
  }, [positionId, invalidId, companyId, get, today]);

  useEffect(() => {
    void load();
  }, [load]);

  useEffect(() => {
    if (formError) formErrorRef.current?.focus();
  }, [formError]);

  const validateName = (value: string): string | null => {
    const trimmed = value.trim();
    if (!trimmed) return t("cargos:errors.nameRequired");
    if (trimmed.length > POSITION_NAME_MAX_LENGTH) return t("cargos:errors.nameLength", { max: POSITION_NAME_MAX_LENGTH });
    return null;
  };

  /** Mudou o estado do interruptor em relação ao salvo (na criação: ligado). */
  const noPunchChanged = isNew ? noPunch : noPunch !== savedNoPunch;
  /** Data de vigência do "Não registra ponto" é editável (edição ligando o interruptor). */
  const noPunchFromEditable = !isNew && noPunch && !savedNoPunch;

  const validateNoPunchFrom = (value: string): string | null => {
    if (!noPunchFromEditable) return null;
    if (!isValidYmd(value)) return t("cargos:errors.effectiveRequired");
    if (value < today) return t("cargos:errors.effectivePast");
    return null;
  };

  const scheduleChanged =
    isNew || JSON.stringify(toScheduleInput({ ...draft, effectiveFrom: "" }, false)) !== initialInput;
  const effectiveChanged = !isNew && draft.effectiveFrom !== today;
  /** A jornada com horário precisa ser gravada (inclui voltar a registrar ponto). */
  const mustSaveSchedule = !noPunch && (isNew || scheduleChanged || effectiveChanged || savedNoPunch);

  const runValidation = (nextDraft: ScheduleDraft, nextName: string, nextNoPunchFrom: string = noPunchFrom) => {
    const scheduleErrors = mustSaveSchedule ? validateScheduleDraft(nextDraft, today, !isNew) : {};
    setErrors(scheduleErrors);
    const nextNameError = validateName(nextName);
    setNameError(nextNameError);
    const nextNoPunchError = noPunch ? validateNoPunchFrom(nextNoPunchFrom) : null;
    setNoPunchError(nextNoPunchError);
    return { scheduleErrors, nextNameError, nextNoPunchError };
  };

  const focusFirstError = (scheduleErrors: ScheduleErrors, hasNameError: boolean, hasNoPunchError = false) => {
    if (hasNameError) {
      document.getElementById(NAME_FIELD_ID)?.focus();
      return;
    }
    if (hasNoPunchError) {
      document.getElementById(NO_PUNCH_FROM_ID)?.focus();
      return;
    }
    const first = orderedErrorKeys(draft, scheduleErrors)[0];
    if (!first) return;
    // Painéis do modo diário abrem no próximo render
    requestAnimationFrame(() => document.getElementById(scheduleFieldId(ID_PREFIX, first))?.focus());
  };

  const handleDraftChange = (next: ScheduleDraft) => {
    setDraft(next);
    if (submitted) runValidation(next, name);
    else if (Object.keys(errors).length > 0) setErrors({});
  };

  const handleNoPunchChange = (checked: boolean) => {
    setNoPunch(checked);
    setErrors({});
    setNoPunchError(null);
    setFormError(null);
  };

  const noPunchInput = (): NoPunchScheduleInput => ({
    recordsPunches: false,
    effectiveFrom: isNew ? today : noPunchFrom,
  });

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    // No limite ou com a empresa bloqueada (aviso já na tela): "Salvar cargo" está `aria-disabled`
    if (createAtLimit || createBlocked) return;
    setSubmitted(true);
    setFormError(null);
    setLimitError(null);
    const { scheduleErrors, nextNameError, nextNoPunchError } = runValidation(draft, name);
    if (nextNameError || nextNoPunchError || Object.keys(scheduleErrors).length > 0) {
      focusFirstError(scheduleErrors, Boolean(nextNameError), Boolean(nextNoPunchError));
      return;
    }
    setSaving(true);
    try {
      if (isNew) {
        await create({ name: name.trim(), schedule: noPunch ? noPunchInput() : toScheduleInput(draft, false) });
        notifySuccess(t("cargos:created", { name: name.trim() }));
        void reloadActiveCompany();
      } else if (positionId !== null && position) {
        if (name.trim() !== position.name) await rename(positionId, name.trim());
        if (noPunch && noPunchChanged) await saveSchedule(positionId, noPunchInput());
        else if (mustSaveSchedule) await saveSchedule(positionId, toScheduleInput(draft));
        notifySuccess(t("cargos:saved", { name: name.trim() }));
      }
      navigate(POSITIONS_PATH);
    } catch (err) {
      // Adendo de cargos: sem vaga no plano (corrida com outra aba) → recusa em linha com upgrade
      if (isPlanLimitError(err)) {
        setLimitError(err.mensagem);
        return;
      }
      // Arquivado por outra aba: recarrega e mostra o modo só leitura
      if (!isNew && isPositionArchivedError(err)) {
        void load();
        return;
      }
      const mapped: MappedApiErrors = isApiError(err)
        ? mapApiScheduleErrors(err.erros, draft)
        : { fields: {}, name: null, general: [] };
      if (noPunch) {
        // Sem jornada na tela: só a vigência tem campo; o resto vai para o aviso do topo
        const { effectiveFrom, ...others } = mapped.fields;
        const general = [...mapped.general, ...Object.values(others)];
        if (mapped.name) setNameError(mapped.name);
        if (effectiveFrom && noPunchFromEditable) setNoPunchError(effectiveFrom);
        else if (effectiveFrom) general.push(effectiveFrom);
        const hasField = Boolean(mapped.name) || Boolean(effectiveFrom && noPunchFromEditable);
        if (hasField) {
          if (general.length > 0) setFormError(general.join(" "));
          focusFirstError({}, Boolean(mapped.name), Boolean(effectiveFrom && noPunchFromEditable));
        } else {
          setFormError(general.length > 0 ? general.join(" ") : toErrorMessage(err));
        }
        return;
      }
      const fieldCount = Object.keys(mapped.fields).length;
      if (mapped.name) setNameError(mapped.name);
      if (fieldCount > 0) setErrors(mapped.fields);
      if (mapped.name || fieldCount > 0) {
        if (mapped.general.length > 0) setFormError(mapped.general.join(" "));
        focusFirstError(mapped.fields, Boolean(mapped.name));
      } else {
        setFormError(toErrorMessage(err));
      }
    } finally {
      setSaving(false);
    }
  };

  /** Arquivado ou excluído: volta para a lista (aba Ativos; o `h1` dela recebe o foco). */
  const leaveToList = (archivedTab = false) => {
    void reloadActiveCompany();
    navigate(archivedTab ? ARCHIVED_POSITIONS_PATH : POSITIONS_PATH);
  };

  const handleUnarchive = async () => {
    if (positionId === null || unarchiving || !isOnline) return;
    setUnarchiving(true);
    setUnarchiveLimit(null);
    setUnarchiveError(null);
    try {
      await unarchive(positionId);
      notifySuccess(t("cargos:unarchive.done", { name: position?.name ?? "" }));
      void reloadActiveCompany();
      await load();
      // Mesma rota, modo normal: o foco vai para o título
      requestAnimationFrame(() => document.querySelector<HTMLElement>("h1")?.focus());
    } catch (err) {
      if (isPlanLimitError(err)) setUnarchiveLimit(err.mensagem);
      else setUnarchiveError(toErrorMessage(err));
    } finally {
      setUnarchiving(false);
    }
  };

  const errorCount = (noPunch ? 0 : Object.keys(errors).length) + (nameError ? 1 : 0) + (noPunch && noPunchError ? 1 : 0);
  const shape = useMemo(() => shapeFromDraft(draft), [draft]);
  const title = isNew ? t("cargos:newTitle") : (position?.name ?? t("cargos:editorTitle"));
  const offline = !isOnline;
  // Adendo de cargos: uso de cargos ativos do plano ("de 3 de 3 para 2 de 3 cargos")
  const plan = planOf(activeCompany);
  const maxPositions = plan ? positionsLimitOf(plan.limits) : null;
  const limitUsage =
    plan && maxPositions !== null && plan.usage.positions !== undefined
      ? { used: plan.usage.positions, limit: maxPositions }
      : null;
  /**
   * Revisão T069 A-1: cargo novo aberto já no limite (favorito, outra aba) — aviso logo abaixo do
   * cabeçalho e "Salvar cargo" `aria-disabled`. O 422 `plan_limit_positions` continua para a corrida.
   */
  const createAtLimit =
    isNew &&
    isOwner &&
    maxPositions !== null &&
    plan !== null &&
    plan.usage.positions !== undefined &&
    plan.usage.positions >= maxPositions;
  /** Feature 005: cargo novo com a empresa bloqueada — o 422 `company_blocked` vira aviso em linha */
  const createBlocked = isNew && isCompanyBlocked(activeCompany);
  const actionTarget = position
    ? { positionId: position.positionId, name: position.name, archived: isArchivedPosition(position) }
    : null;

  const modals = (
    <>
      <LazyArchivePositionModal
        open={archiveOpen}
        onOpenChange={setArchiveOpen}
        target={actionTarget}
        usage={limitUsage}
        onArchived={() => leaveToList()}
      />
      <LazyDeletePositionModal
        open={deleteOpen}
        onOpenChange={setDeleteOpen}
        target={actionTarget}
        usage={limitUsage}
        onDeleted={() => leaveToList(actionTarget?.archived ?? false)}
        onArchived={() => leaveToList()}
      />
    </>
  );

  if (invalidId) {
    return (
      <>
        <PageHeader title={t("cargos:editorTitle")} backTo={POSITIONS_PATH} backLabel={t("cargos:title")} />
        <ErrorState title={t("cargos:notFound")} message={t("cargos:notFoundText")} />
      </>
    );
  }

  if (!isNew && loadingPosition && !position) {
    return (
      <>
        <PageHeader title={t("cargos:editorTitle")} backTo={POSITIONS_PATH} backLabel={t("cargos:title")} />
        <LoadingState lines={8} />
      </>
    );
  }

  if (!isNew && loadError && !position) {
    return (
      <>
        <PageHeader title={t("cargos:editorTitle")} backTo={POSITIONS_PATH} backLabel={t("cargos:title")} />
        <ErrorState message={loadError} onRetry={() => void load()} retrying={loadingPosition} />
      </>
    );
  }

  // --- Cargo arquivado: só leitura (components.md §13.12) -------------------------------------
  if (!isNew && position && isArchivedPosition(position)) {
    return (
      <>
        <PageHeader
          title={position.name}
          subtitle={<ArchivedBadge />}
          backTo={ARCHIVED_POSITIONS_PATH}
          backLabel={t("cargos:title")}
        />
        <StaleDataNotice stale={stale} fetchedAt={fetchedAt} timeZone={timeZone} className="mb-4" />
        <ArchivedPositionView
          position={position}
          usage={limitUsage}
          canManage={isOwner}
          offline={offline}
          unarchiving={unarchiving}
          limitError={unarchiveLimit}
          error={unarchiveError}
          onUnarchive={() => void handleUnarchive()}
          onDelete={() => setDeleteOpen(true)}
        />
        {modals}
      </>
    );
  }

  const history = position?.scheduleHistory ?? [];
  const membersCount = position?.activeMembers ?? 0;
  const deletable = position ? canDeletePosition(position) : false;
  const hasMembers = membersCount > 0;
  /** Data mostrada no resumo e no aviso aos membros. */
  const changeDate = noPunch ? (isNew ? today : noPunchFrom) : draft.effectiveFrom;
  const changeDateText = isValidYmd(changeDate) ? formatYmdNumeric(changeDate) : null;
  const showMembersWarning = !isNew && membersCount > 0 && noPunchChanged && changeDateText !== null;
  /** Data do "Não registra ponto": a vigência digitada quando muda; senão, a da versão em vigor. */
  const savedSinceText = savedNoPunchSince && isValidYmd(savedNoPunchSince) ? formatYmdNumeric(savedNoPunchSince) : null;
  const noPunchDateText = noPunchChanged ? changeDateText : savedSinceText;

  /**
   * Faixa `exempt-soft` do "Resumo" — a única da tela (A-7: o cartão do meio não a repete) — com a
   * data: "Não registra ponto · a partir de 02/12/2026". `aria-live`: anuncia a troca da data.
   */
  const noPunchSummary = (
    <p
      aria-live="polite"
      className="flex items-center gap-2.5 rounded-control bg-exempt-soft px-3.5 py-3 font-[650] text-text"
    >
      <TimerOff aria-hidden="true" className="size-5 shrink-0 text-exempt" />
      {noPunchDateText ? t("cargos:noPunch.summaryFrom", { date: noPunchDateText }) : t("cargos:noPunch.summary")}
    </p>
  );

  /** "Salvar cargo": no `aside` fixo (≥ 1024) ou na `FormActionBar` (celular) — nunca duplicado. */
  const saveButton = (
    <Button
      type="submit"
      fullWidth
      loading={saving}
      loadingText={t("comum:saving")}
      disabled={offline}
      aria-disabled={createAtLimit || createBlocked || undefined}
      aria-describedby={
        offline ? "cargo-offline" : createBlocked ? "cargo-bloqueio" : createAtLimit ? "cargo-limite" : undefined
      }
      icon={<Save aria-hidden="true" className="size-5" />}
    >
      {t("cargos:save")}
    </Button>
  );

  return (
    <>
      <PageHeader title={title} backTo={POSITIONS_PATH} backLabel={t("cargos:title")} />
      {!isNew && <StaleDataNotice stale={stale} fetchedAt={fetchedAt} timeZone={timeZone} className="mb-4" />}
      {createAtLimit && maxPositions !== null && (
        <PlanLimitError
          id="cargo-limite"
          message={t("plano:limit.positionsMax", { count: maxPositions })}
          canManage={isOwner}
          className="mb-4"
        />
      )}

      <form noValidate onSubmit={(event) => void handleSubmit(event)} className="flex flex-col gap-4">
        {formError && (
          <Notice ref={formErrorRef} variant="danger" role="alert" tabIndex={-1}>
            {formError}
          </Notice>
        )}
        {!formError && submitted && errorCount > 1 && (
          <Notice variant="danger">{t("comum:formErrorsSummary", { count: errorCount })}</Notice>
        )}
        <div className="grid gap-4 lg:grid-cols-[minmax(0,1fr)_320px] lg:items-start lg:gap-6">
          <div className="flex flex-col gap-4">
            <section className="flex flex-col gap-3 rounded-card border border-separator bg-surface p-4 shadow-sm">
              <TextField
                id={NAME_FIELD_ID}
                label={t("cargos:fields.name")}
                autoComplete="off"
                enterKeyHint="done"
                value={name}
                maxLength={POSITION_NAME_MAX_LENGTH + 20}
                onChange={(event) => {
                  setName(event.target.value);
                  if (submitted) setNameError(validateName(event.target.value));
                }}
                error={nameError}
              />
              <RecordsPunchesSwitch
                id={NO_PUNCH_SWITCH_ID}
                checked={noPunch}
                onChange={handleNoPunchChange}
                disabled={saving || offline}
                disabledReason={offline ? t("comum:availableOnline") : null}
              />
            </section>

            {noPunch ? (
              <section className="flex flex-col gap-3 rounded-card border border-separator bg-surface p-4 shadow-sm">
                {isNew || noPunchFromEditable ? (
                  <TextField
                    id={NO_PUNCH_FROM_ID}
                    label={t("cargos:editor.effectiveFrom")}
                    type="date"
                    min={today}
                    readOnly={isNew}
                    help={isNew ? t("cargos:editor.effectiveNewHelp") : t("cargos:noPunch.effectiveHelp")}
                    value={isNew ? today : noPunchFrom}
                    onChange={(event) => {
                      setNoPunchFrom(event.target.value);
                      if (submitted) setNoPunchError(validateNoPunchFrom(event.target.value));
                    }}
                    error={noPunchError}
                  />
                ) : (
                  // A-7: só o texto, com a data (sem repetir a faixa do "Resumo")
                  <p className="text-body-sm text-muted">
                    {savedSinceText
                      ? t("cargos:noPunch.savedHelpSince", { date: savedSinceText })
                      : t("cargos:noPunch.savedHelp")}
                  </p>
                )}
                <p className="text-body-sm text-muted">{t("cargos:noPunch.noSchedule")}</p>
              </section>
            ) : (
              <LazyScheduleEditor
                value={draft}
                onChange={handleDraftChange}
                errors={errors}
                today={today}
                idPrefix={ID_PREFIX}
                showEffectiveFrom={!isNew}
                disabled={saving}
              />
            )}

            {showMembersWarning && (
              <Notice variant="warning">
                <Trans
                  t={t}
                  i18nKey={noPunch ? "cargos:noPunch.membersOn" : "cargos:noPunch.membersOff"}
                  count={membersCount}
                  values={{ date: changeDateText }}
                  components={{ strong: <strong /> }}
                />
              </Notice>
            )}

            {!isNew && history.length > 0 && (
              <section aria-labelledby="historico-jornada" className="rounded-card border border-separator bg-surface p-4 shadow-sm">
                <h2 id="historico-jornada" className="mb-2 text-title-sm text-text">
                  {t("cargos:history.title")}
                </h2>
                <ul className="divide-y divide-separator">
                  {history.map((version) => (
                    <li key={version.scheduleId} className="flex flex-col gap-0.5 py-2.5">
                      <span className="text-body-sm font-semibold text-text">
                        {version.effectiveFrom > today
                          ? t("cargos:history.future", { date: formatYmdNumeric(version.effectiveFrom) })
                          : t("cargos:history.from", { date: formatYmdNumeric(version.effectiveFrom) })}
                      </span>
                      {recordsPunches(version) ? (
                        <ScheduleSummary schedule={shapeFromInfo(version)} />
                      ) : (
                        <DaySituationBadge situation="noPunch" />
                      )}
                    </li>
                  ))}
                </ul>
              </section>
            )}
          </div>

          <aside className="flex flex-col gap-4 lg:sticky lg:top-6">
          <section className="flex flex-col gap-3 rounded-card border border-separator bg-surface p-4 shadow-sm">
            <h2 className="text-title-sm text-text">{t("cargos:summary.title")}</h2>
            {noPunch ? (
              <>
                {noPunchSummary}
                <p className="text-body-sm text-muted">{t("cargos:noPunch.asideText")}</p>
              </>
            ) : (
              <ScheduleSummary schedule={shape} variant="card" />
            )}
            {!isNew && position && (
              <p className="text-body-sm text-muted">
                {t("cargos:members", { count: position.activeMembers })}
                {!noPunch && draft.effectiveFrom
                  ? ` · ${t("cargos:summary.effective", { date: formatYmdNumeric(draft.effectiveFrom) })}`
                  : ""}
              </p>
            )}
            {isDesktop && saveButton}
            {createBlocked && <BlockedReason id="cargo-bloqueio" inline />}
            {offline && (
              <p id="cargo-offline" className="text-caption text-muted">
                {t("comum:availableOnline")}
              </p>
            )}
            {/* Adendo de cargos: corrida com o limite ao criar (components.md §13.12) */}
            {limitError && <PlanLimitError message={limitError} canManage={isOwner} />}
          </section>

          {/* Bloco "Arquivar ou excluir" (substitui o antigo "Excluir cargo" solto) */}
          {!isNew && position && (
            <section
              aria-labelledby="cargo-arquivar-excluir"
              className="flex flex-col gap-3 rounded-card border border-separator bg-surface p-4 shadow-sm"
            >
              <h2 id="cargo-arquivar-excluir" className="text-title-sm text-text">
                {t("cargos:manage.title")}
              </h2>
              {hasMembers ? (
                <>
                  <Button
                    variant="secondary"
                    fullWidth
                    aria-disabled="true"
                    aria-describedby="cargo-acoes-motivo"
                    icon={<Archive aria-hidden="true" className="size-5" />}
                  >
                    {t("cargos:archive.button")}
                  </Button>
                  <Button
                    variant="danger-ghost"
                    fullWidth
                    aria-disabled="true"
                    aria-describedby="cargo-acoes-motivo"
                    icon={<Trash2 aria-hidden="true" className="size-5" />}
                  >
                    {t("cargos:delete.button")}
                  </Button>
                  <p id="cargo-acoes-motivo" className="text-caption text-muted">
                    {t("cargos:manage.hasMembers", { count: membersCount })}
                  </p>
                  <Link
                    to={paths.members()}
                    className="inline-flex min-h-touch items-center gap-1.5 self-start rounded-sm text-body-sm font-[650] text-primary underline underline-offset-2 active:bg-primary-soft"
                  >
                    <Users aria-hidden="true" className="size-4 shrink-0" />
                    {t("cargos:archive.goMembers")}
                  </Link>
                </>
              ) : (
                <>
                  <Button
                    variant="secondary"
                    fullWidth
                    disabled={offline || saving}
                    aria-describedby="cargo-arquivar-ajuda"
                    onClick={() => setArchiveOpen(true)}
                    icon={<Archive aria-hidden="true" className="size-5" />}
                  >
                    {t("cargos:archive.button")}
                  </Button>
                  <p id="cargo-arquivar-ajuda" className="text-caption text-muted">
                    {deletable ? t("cargos:manage.archiveHelp") : t("cargos:manage.archiveOnlyHelp")}
                  </p>
                  {deletable && (
                    <>
                      <Button
                        variant="danger-ghost"
                        fullWidth
                        disabled={offline || saving}
                        aria-describedby="cargo-excluir-ajuda"
                        onClick={() => setDeleteOpen(true)}
                        icon={<Trash2 aria-hidden="true" className="size-5" />}
                      >
                        {t("cargos:delete.button")}
                      </Button>
                      <p id="cargo-excluir-ajuda" className="text-caption text-muted">
                        {t("cargos:manage.deleteHelp")}
                      </p>
                    </>
                  )}
                  {offline && <p className="text-caption text-muted">{t("comum:availableOnline")}</p>}
                </>
              )}
            </section>
          )}
          </aside>
        </div>
        {/* Celular: "Salvar cargo" ao alcance do polegar (components.md §21.5); um só botão no DOM */}
        {!isDesktop && <FormActionBar aboveTabBar>{saveButton}</FormActionBar>}
      </form>

      {modals}
    </>
  );
};

export default PositionEditorPage;
