import { useEffect, useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { Trans, useTranslation } from "react-i18next";
import "../i18n/feriados";
import { Building2, CalendarPlus, ChevronRight, Ellipsis, Flag, MapPin, Pencil, Plus, Trash2, Users } from "lucide-react";
import type { LucideIcon } from "lucide-react";
import { Button } from "../components/Button";
import { buttonClasses } from "../components/buttonStyles";
import { ConfirmModal } from "../components/ConfirmModal";
import { EmptyState } from "../components/EmptyState";
import { ErrorState } from "../components/ErrorState";
import { LoadingState } from "../components/LoadingState";
import { Modal, ModalBody, ModalContent, ModalDescription, ModalHeader, ModalTitle } from "../components/Modal";
import { PageHeader } from "../components/PageHeader";
import { YEAR_MAX, YEAR_MIN, YearStepper } from "../components/YearStepper";
import { HolidayProvider } from "../Contexts/HolidayContext";
import { useCompany } from "../hooks/useCompany";
import { useConnectivity } from "../hooks/useConnectivity";
import { useHolidays } from "../hooks/useHolidays";
import { QUERY, paths } from "../routes/paths";
import { isApiError, toErrorMessage } from "../Services/apiClient";
import type { Holiday, HolidayScope } from "../types/holiday";
import { cn } from "../utils/cn";
import { DEFAULT_TIME_ZONE, formatYmdLong, formatYmdRange, formatYmdShort, todayInZone } from "../utils/dateTime";
import { holidayScopeLabel, holidayScopeTarget, weekdayShort, yearOfYmd } from "../utils/holidayLabels";
import { notifyError, notifyInfo, notifyOffline, notifySuccess } from "../utils/notify";

const SCOPE_ICON: Record<HolidayScope, LucideIcon> = { company: Building2, region: MapPin, team: Users };

/** Ano válido do `?year=` (2000–2100) ou `null`. */
const parseYear = (raw: string | null): number | null => {
  if (!raw || !/^\d{4}$/.test(raw)) return null;
  const value = Number(raw);
  return value >= YEAR_MIN && value <= YEAR_MAX ? value : null;
};

/**
 * Feriados da empresa (`/company/holidays`, feature 014, components.md §24.3, mockups 2–9): seletor
 * de ano, importação dos nacionais, lista do ano com a folha de ações (renomear/remover). Só o
 * responsável (rota sob `RequireRole owner`). Fora do precache, com o `HolidayProvider` local.
 */
const HolidaysContent = () => {
  const { t } = useTranslation();
  const { activeCompany } = useCompany();
  const { isOnline } = useConnectivity();
  const { holidays, year: loadedYear, loading, error, loadYear, remove, importNational } = useHolidays();
  const [searchParams, setSearchParams] = useSearchParams();
  const [importing, setImporting] = useState(false);
  const [actionsFor, setActionsFor] = useState<Holiday | null>(null);
  const [removeTarget, setRemoveTarget] = useState<Holiday | null>(null);

  const timeZone = activeCompany?.timeZone ?? DEFAULT_TIME_ZONE;
  const today = todayInZone(timeZone);
  const currentYear = yearOfYmd(today);
  const year = parseYear(searchParams.get(QUERY.year)) ?? currentYear;
  const offline = !isOnline;

  useEffect(() => {
    void loadYear(year);
  }, [loadYear, year]);

  const changeYear = (next: number) =>
    setSearchParams(
      (previous) => {
        const params = new URLSearchParams(previous);
        if (next === currentYear) params.delete(QUERY.year);
        else params.set(QUERY.year, String(next));
        return params;
      },
      { replace: true },
    );

  const listReady = loadedYear === year;
  const list = listReady ? holidays : [];
  // Próximo feriado: só no ano corrente, o primeiro com data ≥ hoje
  const nextId = year === currentYear ? (list.find((item) => item.date >= today)?.holidayId ?? null) : null;

  const runImport = async () => {
    if (offline) {
      notifyOffline(t("comum:availableOnline"));
      return;
    }
    if (importing) return;
    setImporting(true);
    try {
      const { added, skipped } = await importNational(year);
      if (added > 0)
        notifySuccess(
          t("feriados:import.added", { count: added }),
          skipped > 0 ? t("feriados:import.skipped", { count: skipped }) : undefined,
        );
      else notifyInfo(t("feriados:import.none"), t("feriados:import.noneText", { year }));
    } catch (err) {
      notifyError(toErrorMessage(err));
    } finally {
      setImporting(false);
    }
  };

  const handleRemove = async () => {
    if (!removeTarget) return;
    try {
      await remove(removeTarget.holidayId);
      notifySuccess(t("feriados:remove.done"));
    } catch (err) {
      if (isApiError(err) && err.status === 404) {
        notifyInfo(t("feriados:remove.gone"));
        void loadYear(year);
        return;
      }
      notifyError(toErrorMessage(err));
      throw err;
    }
  };

  const importLabel = t("feriados:import.button", { year });
  const newHref = paths.holidayNew({ year });

  const newButton = offline ? (
    <Button
      size="sm"
      aria-disabled
      onClick={() => notifyOffline(t("comum:availableOnline"))}
      icon={<Plus aria-hidden="true" className="size-5" />}
    >
      {t("feriados:new")}
      <span className="sr-only">
        {` (${t("comum:availableOnline")})`}
      </span>
    </Button>
  ) : (
    <Link to={newHref} className={buttonClasses({ size: "sm" })}>
      <Plus aria-hidden="true" className="size-5" />
      {t("feriados:new")}
    </Link>
  );

  const importButton = (fullWidthMobile: boolean, variant: "primary" | "secondary") => (
    <Button
      variant={variant}
      fullWidth={fullWidthMobile}
      className={variant === "secondary" ? "lg:w-auto lg:self-start" : undefined}
      loading={importing}
      loadingText={t("feriados:import.loading")}
      aria-disabled={offline || importing || undefined}
      onClick={() => void runImport()}
      icon={<CalendarPlus aria-hidden="true" className="size-5" />}
    >
      {importLabel}
    </Button>
  );

  let body;
  if (!listReady && error) {
    body = <ErrorState message={offline ? t("erros:rede") : error} onRetry={() => void loadYear(year)} retrying={loading} />;
  } else if (!listReady || (loading && list.length === 0)) {
    body = <LoadingState lines={5} label={t("feriados:loading")} />;
  } else if (error && list.length === 0) {
    body = <ErrorState message={offline ? t("erros:rede") : error} onRetry={() => void loadYear(year)} retrying={loading} />;
  } else if (list.length === 0) {
    body = (
      <EmptyState
        icon={Flag}
        title={t("feriados:empty.title", { year })}
        description={t("feriados:empty.text")}
        actionClassName="self-stretch lg:self-center"
        action={
          <div className="mx-auto flex w-full max-w-[340px] flex-col gap-2">
            {importButton(true, "primary")}
            {offline ? (
              <Button
                variant="secondary"
                fullWidth
                aria-disabled
                onClick={() => notifyOffline(t("comum:availableOnline"))}
                icon={<Plus aria-hidden="true" className="size-5" />}
              >
                {t("feriados:new")}
              </Button>
            ) : (
              <Link to={newHref} className={buttonClasses({ variant: "secondary", fullWidth: true })}>
                <Plus aria-hidden="true" className="size-5" />
                {t("feriados:new")}
              </Link>
            )}
            {offline && <p className="text-center text-caption text-muted">{t("comum:availableOnline")}</p>}
          </div>
        }
      />
    );
  } else {
    body = (
      <>
        <div className="mb-4 flex flex-col gap-1">
          {importButton(true, "secondary")}
          {offline && <p className="text-caption text-muted">{t("comum:availableOnline")}</p>}
        </div>
        <ul
          aria-label={t("feriados:year.list", { year })}
          className="divide-y divide-separator rounded-card border border-separator bg-surface shadow-sm"
        >
          {list.map((holiday) => {
            const past = holiday.date < today;
            const ScopeIcon = SCOPE_ICON[holiday.scope];
            const actionLabel = t("feriados:actions.label", { name: holiday.name, date: formatYmdShort(holiday.date) });
            return (
              <li key={holiday.holidayId} className="flex min-h-16 items-center gap-3 py-3 pr-1 pl-4">
                <div className="flex w-14 shrink-0 flex-col">
                  <span
                    className={cn(
                      "text-body whitespace-nowrap tabular-nums",
                      past ? "font-semibold text-muted" : "font-bold text-text",
                    )}
                  >
                    {formatYmdRange(holiday.date, holiday.date)}
                  </span>
                  <span className="text-caption text-muted">{weekdayShort(holiday.date)}</span>
                </div>
                <div className="flex min-w-0 grow flex-col gap-0.5">
                  <span className="flex flex-wrap items-center gap-x-2 gap-y-1">
                    <span className="font-semibold break-words text-text">{holiday.name}</span>
                    {holiday.holidayId === nextId && (
                      <span className="inline-flex h-6 items-center rounded-sm bg-primary-soft px-2 text-caption font-semibold text-primary">
                        {t("feriados:next")}
                      </span>
                    )}
                  </span>
                  <span className="text-caption text-muted">
                    <ScopeIcon aria-hidden="true" className="mr-1 inline size-3.5 align-[-2px]" />
                    {holidayScopeLabel(t, holiday)}
                    {holiday.national && ` · ${t("feriados:national")}`}
                  </span>
                </div>
                <Button
                  variant="icon"
                  aria-label={offline ? t("feriados:actions.offline", { label: actionLabel }) : actionLabel}
                  aria-disabled={offline || undefined}
                  onClick={() => (offline ? notifyOffline(t("comum:availableOnline")) : setActionsFor(holiday))}
                  icon={<Ellipsis aria-hidden="true" className="size-5" />}
                />
              </li>
            );
          })}
        </ul>
        <p className="mt-3 text-caption text-muted">
          {`${t("feriados:count", { count: list.length, year })} · ${t("feriados:countHint")}`}
        </p>
      </>
    );
  }

  return (
    <>
      <PageHeader
        title={t("feriados:title")}
        subtitle={t("feriados:subtitle")}
        backTo={paths.company()}
        backLabel={t("feriados:back")}
        actions={newButton}
      />
      <YearStepper
        year={year}
        onChange={changeYear}
        label={t("feriados:year.label")}
        prevLabel={(target) => t("feriados:year.prev", { year: target })}
        nextLabel={(target) => t("feriados:year.next", { year: target })}
        className="mb-4"
      />
      {body}

      <Modal open={actionsFor !== null} onOpenChange={(open) => (open ? undefined : setActionsFor(null))}>
        <ModalContent>
          <ModalHeader>
            <ModalTitle>{actionsFor?.name ?? ""}</ModalTitle>
            <ModalDescription>
              {actionsFor ? `${formatYmdLong(actionsFor.date)} · ${holidayScopeLabel(t, actionsFor)}` : ""}
            </ModalDescription>
          </ModalHeader>
          {actionsFor && (
            <ModalBody>
              <Link
                to={paths.holidayEdit(actionsFor.holidayId, year === currentYear ? null : year)}
                className={buttonClasses({ variant: "secondary", fullWidth: true })}
              >
                <Pencil aria-hidden="true" className="size-5" />
                <span className="grow text-left">{t("feriados:actions.rename")}</span>
                <ChevronRight aria-hidden="true" className="size-5" />
              </Link>
              <Button
                variant="danger-ghost"
                fullWidth
                onClick={() => {
                  setRemoveTarget(actionsFor);
                  setActionsFor(null);
                }}
                icon={<Trash2 aria-hidden="true" className="size-5" />}
              >
                {t("feriados:actions.remove")}
              </Button>
            </ModalBody>
          )}
        </ModalContent>
      </Modal>

      <ConfirmModal
        open={removeTarget !== null}
        onOpenChange={(open) => (open ? undefined : setRemoveTarget(null))}
        onConfirm={handleRemove}
        variant="danger"
        title={t("feriados:remove.title")}
        description={
          removeTarget ? (
            <Trans
              i18nKey="feriados:remove.text"
              values={{
                name: removeTarget.name,
                date: formatYmdShort(removeTarget.date),
                target: holidayScopeTarget(t, removeTarget),
              }}
              components={{ strong: <strong className="font-bold text-text" /> }}
            />
          ) : undefined
        }
        confirmLabel={t("feriados:remove.confirm")}
        confirmLoadingLabel={t("feriados:remove.loading")}
        cancelLabel={t("feriados:remove.cancel")}
        confirmIcon={<Trash2 aria-hidden="true" className="size-5" />}
      />
    </>
  );
};

const HolidaysPage = () => (
  <HolidayProvider>
    <HolidaysContent />
  </HolidayProvider>
);

export default HolidaysPage;
