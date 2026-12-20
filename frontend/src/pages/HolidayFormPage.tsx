import { useEffect, useMemo, useRef, useState } from "react";
import type { FormEvent } from "react";
import { Link, useNavigate, useParams, useSearchParams } from "react-router-dom";
import { Trans, useTranslation } from "react-i18next";
import "../i18n/feriados";
import { Flag, MapPin, Plus, Save, TriangleAlert } from "lucide-react";
import { Button } from "../components/Button";
import { buttonClasses } from "../components/buttonStyles";
import { EmptyState } from "../components/EmptyState";
import { FormActionBar } from "../components/FormActionBar";
import { LoadingState } from "../components/LoadingState";
import { Notice } from "../components/Notice";
import { PageHeader } from "../components/PageHeader";
import { SegmentedControl } from "../components/SegmentedControl";
import { Select } from "../components/Select";
import { TextField } from "../components/TextField";
import { HolidayProvider } from "../Contexts/HolidayContext";
import { RegionProvider } from "../Contexts/RegionContext";
import { useCompany } from "../hooks/useCompany";
import { useConnectivity } from "../hooks/useConnectivity";
import { useHolidays } from "../hooks/useHolidays";
import { useRegions } from "../hooks/useRegions";
import { useTeam } from "../hooks/useTeam";
import { QUERY, QUERY_VALUES, paths } from "../routes/paths";
import { fieldErrorsOf, isApiError, toErrorMessage } from "../Services/apiClient";
import type { Holiday, HolidayInput, HolidayScope } from "../types/holiday";
import { DEFAULT_TIME_ZONE, formatYmdLong, formatYmdNumeric, formatYmdShort, isValidYmd, todayInZone } from "../utils/dateTime";
import { holidayScopeLabel, yearOfYmd } from "../utils/holidayLabels";
import { notifySuccess } from "../utils/notify";

/** Tamanho máximo do nome do feriado (contrato: 1..80). */
export const HOLIDAY_NAME_MAX_LENGTH = 80;
/** Rascunho do "Novo feriado" enquanto o responsável cadastra uma região (components.md §24.4). */
export const HOLIDAY_DRAFT_KEY = "pontua:holidayDraft";

const FORM_ID = "form-feriado";
const NOTE_ID = "form-feriado-nota";

interface HolidayDraft {
  date: string;
  name: string;
  scope: HolidayScope;
}

interface FieldErrors {
  date?: string;
  name?: string;
  region?: string;
  team?: string;
}

const readDraft = (): HolidayDraft | null => {
  try {
    const raw = sessionStorage.getItem(HOLIDAY_DRAFT_KEY);
    if (!raw) return null;
    sessionStorage.removeItem(HOLIDAY_DRAFT_KEY);
    const parsed = JSON.parse(raw) as Partial<HolidayDraft>;
    return {
      date: typeof parsed.date === "string" ? parsed.date : "",
      name: typeof parsed.name === "string" ? parsed.name : "",
      scope: parsed.scope === "region" || parsed.scope === "team" ? parsed.scope : "company",
    };
  } catch {
    return null;
  }
};

const parseId = (raw: string | null): number | null => {
  if (!raw || !/^\d+$/.test(raw)) return null;
  const value = Number(raw);
  return value > 0 ? value : null;
};

const parseYear = (raw: string | null): number | null => (raw && /^\d{4}$/.test(raw) ? Number(raw) : null);

const byName = <T extends { name: string }>(a: T, b: T): number => a.name.localeCompare(b.name, "pt-BR");

/** Nota do `FormActionBar` e estado da primária. */
const useOfflineNote = () => {
  const { isOnline } = useConnectivity();
  return !isOnline;
};

// ---------------------------------------------------------------------------
// Criar
// ---------------------------------------------------------------------------

const CreateHolidayForm = ({ backTo, currentYear }: { backTo: string; currentYear: number }) => {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const [searchParams] = useSearchParams();
  const offline = useOfflineNote();
  const { create } = useHolidays();
  const { regions, loading: regionsLoading, error: regionsError, load: loadRegions } = useRegions();
  const { teams, load: loadTeams } = useTeam();

  const initial = useMemo(() => {
    const draft = readDraft();
    const regionId = parseId(searchParams.get(QUERY.regionId));
    const teamId = parseId(searchParams.get(QUERY.teamId));
    const queryDate = searchParams.get(QUERY.date);
    const scope: HolidayScope = regionId !== null ? "region" : teamId !== null ? "team" : (draft?.scope ?? "company");
    return {
      date: draft?.date || (isValidYmd(queryDate) ? queryDate : ""),
      name: draft?.name ?? "",
      scope,
      regionId: regionId !== null ? String(regionId) : "",
      teamId: teamId !== null ? String(teamId) : "",
    };
    // Lido uma vez ao abrir (o rascunho é apagado na leitura)
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  const [date, setDate] = useState(initial.date);
  const [name, setName] = useState(initial.name);
  const [scope, setScope] = useState<HolidayScope>(initial.scope);
  const [regionId, setRegionId] = useState(initial.regionId);
  const [teamId, setTeamId] = useState(initial.teamId);
  const [errors, setErrors] = useState<FieldErrors>({});
  const [formError, setFormError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);
  const [regionsLoaded, setRegionsLoaded] = useState(false);
  const dateRef = useRef<HTMLInputElement>(null);
  const nameRef = useRef<HTMLInputElement>(null);
  const regionRef = useRef<HTMLSelectElement>(null);
  const teamRef = useRef<HTMLSelectElement>(null);

  useEffect(() => {
    void loadRegions().finally(() => setRegionsLoaded(true));
    void loadTeams();
  }, [loadRegions, loadTeams]);

  const sortedRegions = useMemo(() => [...regions].sort(byName), [regions]);
  const sortedTeams = useMemo(() => [...teams].sort(byName), [teams]);
  const selectedRegion = sortedRegions.find((region) => String(region.regionId) === regionId) ?? null;
  const selectedTeam = sortedTeams.find((team) => String(team.teamId) === teamId) ?? null;
  const noRegions = scope === "region" && regionsLoaded && !regionsLoading && !regionsError && regions.length === 0;
  const trimmed = name.trim();
  const length = trimmed.length;

  const changeScope = (next: HolidayScope) => {
    setScope(next);
    // O `Select` da outra abrangência some e seu valor é descartado (§24.4 item 4)
    if (next !== "region") setRegionId("");
    if (next !== "team") setTeamId("");
    setErrors((previous) => ({ ...previous, region: undefined, team: undefined }));
  };

  const validate = (): FieldErrors => {
    const next: FieldErrors = {};
    if (!isValidYmd(date)) next.date = t("feriados:form.errors.date");
    if (trimmed.length === 0 || trimmed.length > HOLIDAY_NAME_MAX_LENGTH) next.name = t("feriados:form.errors.name");
    if (scope === "region" && !selectedRegion) next.region = t("feriados:form.errors.region");
    if (scope === "team" && !selectedTeam) next.team = t("feriados:form.errors.team");
    return next;
  };

  const focusFirst = (found: FieldErrors) => {
    if (found.date) dateRef.current?.focus();
    else if (found.name) nameRef.current?.focus();
    else if (found.region) regionRef.current?.focus();
    else if (found.team) teamRef.current?.focus();
  };

  const targetText = (): string => {
    if (scope === "region" && selectedRegion) return t("feriados:scopeTarget.region", { name: selectedRegion.name });
    if (scope === "team" && selectedTeam) return t("feriados:scopeTarget.team", { name: selectedTeam.name });
    return t("feriados:scopeTarget.company");
  };

  const blocked = offline || noRegions;

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (saving || blocked) return;
    const found = validate();
    setErrors(found);
    setFormError(null);
    if (Object.keys(found).length > 0) {
      focusFirst(found);
      return;
    }
    const input: HolidayInput = {
      date,
      name: trimmed,
      scope,
      regionId: scope === "region" ? (selectedRegion?.regionId ?? null) : null,
      teamId: scope === "team" ? (selectedTeam?.teamId ?? null) : null,
    };
    setSaving(true);
    try {
      const holiday = await create(input);
      notifySuccess(
        t("feriados:form.created"),
        t("feriados:form.createdText", { name: holiday.name, date: formatYmdShort(holiday.date) }),
      );
      const year = yearOfYmd(holiday.date);
      navigate(paths.holidays(year === currentYear ? null : year));
    } catch (err) {
      if (isApiError(err) && err.status === 409) {
        setErrors({ date: t("feriados:form.errors.duplicate", { date: formatYmdNumeric(date), target: targetText() }) });
        dateRef.current?.focus();
      } else if (isApiError(err) && err.status === 400) {
        const fields = fieldErrorsOf(err);
        const mapped: FieldErrors = {
          date: fields.date,
          name: fields.name,
          region: fields.regionid ?? (scope === "region" ? fields.scope : undefined),
          team: fields.teamid ?? (scope === "team" ? fields.scope : undefined),
        };
        if (Object.values(mapped).some(Boolean)) {
          setErrors(mapped);
          focusFirst(mapped);
        } else setFormError(toErrorMessage(err));
      } else if (isApiError(err) && err.status === 403) {
        setFormError(t("feriados:form.errors.forbidden"));
      } else if (isApiError(err) && err.status === 0) {
        setFormError(t("feriados:form.errors.network"));
      } else {
        setFormError(toErrorMessage(err));
      }
    } finally {
      setSaving(false);
    }
  };

  const goCreateRegion = () => {
    try {
      sessionStorage.setItem(HOLIDAY_DRAFT_KEY, JSON.stringify({ date, name, scope: "region" } satisfies HolidayDraft));
    } catch {
      // Sem `sessionStorage` (modo privado restrito): segue sem rascunho
    }
  };

  const scopeOptions = (["company", "region", "team"] as const).map((value) => ({
    value,
    label: t(`feriados:form.scopeOptions.${value}`),
  }));

  const note = offline ? t("comum:availableOnline") : noRegions ? t("feriados:form.pickRegionNote") : undefined;

  return (
    <>
      <div className="rounded-card border border-separator bg-surface p-4 shadow-sm lg:p-6">
        <form id={FORM_ID} noValidate className="flex flex-col gap-5" onSubmit={(event) => void handleSubmit(event)}>
          {formError && (
            <Notice variant="danger" role="alert">
              {formError}
            </Notice>
          )}
          <TextField
            ref={dateRef}
            type="date"
            label={t("feriados:form.date")}
            value={date}
            onChange={(event) => {
              setDate(event.target.value);
              if (errors.date) setErrors((previous) => ({ ...previous, date: undefined }));
            }}
            error={errors.date}
            readOnly={saving}
            required
          />
          <TextField
            ref={nameRef}
            label={t("feriados:form.name")}
            placeholder={t("feriados:form.namePlaceholder")}
            autoComplete="off"
            value={name}
            maxLength={HOLIDAY_NAME_MAX_LENGTH}
            onChange={(event) => {
              setName(event.target.value);
              if (errors.name) setErrors((previous) => ({ ...previous, name: undefined }));
            }}
            error={errors.name}
            readOnly={saving}
            required
            help={
              <span className="block text-right tabular-nums">
                <span aria-hidden="true">{t("comum:counter", { count: length, max: HOLIDAY_NAME_MAX_LENGTH })}</span>
                <span className="sr-only">{t("comum:counterLabel", { count: length, max: HOLIDAY_NAME_MAX_LENGTH })}</span>
              </span>
            }
          />
          <fieldset className="flex min-w-0 flex-col gap-3">
            <legend className="mb-1.5 text-label text-text">{t("feriados:form.scope")}</legend>
            <SegmentedControl
              label={t("feriados:form.scope")}
              value={scope}
              options={scopeOptions}
              onChange={changeScope}
            />
            {scope === "company" && <p className="text-caption text-muted">{t("feriados:form.scopeHelp.company")}</p>}
            {scope === "region" &&
              (noRegions ? (
                <Notice variant="info" icon={MapPin}>
                  <span className="flex flex-col items-start gap-2">
                    <span>
                      <Trans i18nKey="feriados:form.noRegions" components={{ strong: <strong className="font-bold" /> }} />
                    </span>
                    <Link
                      to={paths.regionNew({ returnTo: QUERY_VALUES.returnHoliday })}
                      onClick={goCreateRegion}
                      className={buttonClasses({ variant: "secondary", size: "sm" })}
                    >
                      <Plus aria-hidden="true" className="size-5" />
                      {t("feriados:form.createRegion")}
                    </Link>
                  </span>
                </Notice>
              ) : (
                <>
                  <Select
                    ref={regionRef}
                    label={t("feriados:form.region")}
                    value={regionsLoaded ? regionId : ""}
                    disabled={!regionsLoaded || regionsLoading || saving}
                    onChange={(event) => {
                      setRegionId(event.target.value);
                      if (errors.region) setErrors((previous) => ({ ...previous, region: undefined }));
                    }}
                    error={errors.region ?? (regionsError && regionsLoaded ? regionsError : null)}
                    help={t("feriados:form.scopeHelp.region")}
                  >
                    <option value="">{t("feriados:form.regionPlaceholder")}</option>
                    {sortedRegions.map((region) => (
                      <option key={region.regionId} value={String(region.regionId)}>
                        {region.name}
                      </option>
                    ))}
                  </Select>
                  {selectedRegion && selectedRegion.teamCount === 0 && (
                    <Notice variant="warning" icon={TriangleAlert}>
                      <span className="flex flex-col items-start gap-1">
                        <span>
                          <Trans
                            i18nKey="feriados:form.regionNoTeams"
                            values={{ name: selectedRegion.name }}
                            components={{ strong: <strong className="font-bold" /> }}
                          />
                        </span>
                        <Link to={paths.teams()} className="font-semibold text-primary underline">
                          {t("feriados:form.goTeams")}
                        </Link>
                      </span>
                    </Notice>
                  )}
                </>
              ))}
            {scope === "team" &&
              (sortedTeams.length === 0 ? (
                <Notice variant="info">
                  <span className="flex flex-col items-start gap-1">
                    <span>{t("feriados:form.noTeams")}</span>
                    <Link to={paths.teams()} className="font-semibold text-primary underline">
                      {t("feriados:form.goTeams")}
                    </Link>
                  </span>
                </Notice>
              ) : (
                <Select
                  ref={teamRef}
                  label={t("feriados:form.team")}
                  value={teamId}
                  disabled={saving}
                  onChange={(event) => {
                    setTeamId(event.target.value);
                    if (errors.team) setErrors((previous) => ({ ...previous, team: undefined }));
                  }}
                  error={errors.team}
                  help={t("feriados:form.scopeHelp.team")}
                >
                  <option value="">{t("feriados:form.teamPlaceholder")}</option>
                  {sortedTeams.map((team) => (
                    <option key={team.teamId} value={String(team.teamId)}>
                      {team.region
                        ? t("feriados:form.teamWithRegion", { team: team.name, region: team.region.name })
                        : team.name}
                    </option>
                  ))}
                </Select>
              ))}
          </fieldset>
        </form>
      </div>
      <FormActionBar aboveTabBar note={note} noteId={note ? NOTE_ID : undefined}>
        <Button
          variant="tertiary"
          aria-disabled={saving || undefined}
          onClick={() => {
            if (!saving) navigate(backTo);
          }}
        >
          {t("feriados:form.cancel")}
        </Button>
        <Button
          type="submit"
          form={FORM_ID}
          loading={saving}
          loadingText={t("feriados:form.saving")}
          aria-disabled={blocked || undefined}
          aria-describedby={note ? NOTE_ID : undefined}
          onClick={(event) => {
            if (blocked) event.preventDefault();
          }}
          icon={<Flag aria-hidden="true" className="size-5" />}
        >
          {t("feriados:form.submitCreate")}
        </Button>
      </FormActionBar>
    </>
  );
};

// ---------------------------------------------------------------------------
// Renomear
// ---------------------------------------------------------------------------

const RenameHolidayForm = ({ holiday, backTo }: { holiday: Holiday; backTo: string }) => {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const offline = useOfflineNote();
  const { rename } = useHolidays();
  const [name, setName] = useState(holiday.name);
  const [error, setError] = useState<string | null>(null);
  const [formError, setFormError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);
  const nameRef = useRef<HTMLInputElement>(null);
  const trimmed = name.trim();
  const length = trimmed.length;

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (saving || offline) return;
    if (trimmed.length === 0 || trimmed.length > HOLIDAY_NAME_MAX_LENGTH) {
      setError(t("feriados:form.errors.name"));
      nameRef.current?.focus();
      return;
    }
    setFormError(null);
    setSaving(true);
    try {
      await rename(holiday.holidayId, trimmed);
      notifySuccess(t("feriados:form.renamed"));
      navigate(backTo);
    } catch (err) {
      if (isApiError(err) && err.status === 400 && fieldErrorsOf(err).name) {
        setError(fieldErrorsOf(err).name ?? null);
        nameRef.current?.focus();
      } else if (isApiError(err) && err.status === 403) setFormError(t("feriados:form.errors.forbidden"));
      else if (isApiError(err) && err.status === 0) setFormError(t("feriados:form.errors.network"));
      else setFormError(toErrorMessage(err));
    } finally {
      setSaving(false);
    }
  };

  const note = offline ? t("comum:availableOnline") : undefined;
  const longDate = formatYmdLong(holiday.date);

  return (
    <>
      <div className="rounded-card border border-separator bg-surface p-4 shadow-sm lg:p-6">
        <form id={FORM_ID} noValidate className="flex flex-col gap-5" onSubmit={(event) => void handleSubmit(event)}>
          {formError && (
            <Notice variant="danger" role="alert">
              {formError}
            </Notice>
          )}
          <dl className="grid gap-2 rounded-md bg-surface-2 p-3 text-body-sm">
            <div className="flex flex-wrap gap-x-2">
              <dt className="text-muted">{t("feriados:form.summaryDate")}</dt>
              <dd className="font-semibold text-text">
                {t("feriados:form.summaryDateValue", {
                  date: longDate.charAt(0).toLocaleLowerCase("pt-BR") + longDate.slice(1),
                  year: yearOfYmd(holiday.date),
                })}
              </dd>
            </div>
            <div className="flex flex-wrap gap-x-2">
              <dt className="text-muted">{t("feriados:form.summaryScope")}</dt>
              <dd className="font-semibold text-text">{holidayScopeLabel(t, holiday)}</dd>
            </div>
          </dl>
          <TextField
            ref={nameRef}
            label={t("feriados:form.name")}
            autoComplete="off"
            value={name}
            maxLength={HOLIDAY_NAME_MAX_LENGTH}
            onChange={(event) => {
              setName(event.target.value);
              if (error) setError(null);
            }}
            error={error}
            readOnly={saving}
            required
            help={
              <span className="block text-right tabular-nums">
                <span aria-hidden="true">{t("comum:counter", { count: length, max: HOLIDAY_NAME_MAX_LENGTH })}</span>
                <span className="sr-only">{t("comum:counterLabel", { count: length, max: HOLIDAY_NAME_MAX_LENGTH })}</span>
              </span>
            }
          />
          <p className="text-caption text-muted">{t("feriados:form.renameHint")}</p>
        </form>
      </div>
      <FormActionBar aboveTabBar note={note} noteId={note ? NOTE_ID : undefined}>
        <Button
          variant="tertiary"
          aria-disabled={saving || undefined}
          onClick={() => {
            if (!saving) navigate(backTo);
          }}
        >
          {t("feriados:form.cancel")}
        </Button>
        <Button
          type="submit"
          form={FORM_ID}
          loading={saving}
          loadingText={t("feriados:form.saving")}
          aria-disabled={offline || undefined}
          aria-describedby={note ? NOTE_ID : undefined}
          onClick={(event) => {
            if (offline) event.preventDefault();
          }}
          icon={<Save aria-hidden="true" className="size-5" />}
        >
          {t("feriados:form.submitRename")}
        </Button>
      </FormActionBar>
    </>
  );
};

// ---------------------------------------------------------------------------
// Página
// ---------------------------------------------------------------------------

/**
 * "Novo feriado" / "Renomear feriado" em página própria (feature 014, components.md §24.4, mockups
 * 10–13): `/company/holidays/new` e `/company/holidays/:holidayId/edit?year=`. Moldura da
 * `JustifyDayPage` (card + `FormActionBar`). A API não tem `GET holidays/{id}`: renomear acha o
 * feriado na lista do ano (`?year=`, padrão o ano corrente).
 */
const HolidayFormContent = () => {
  const { t } = useTranslation();
  const { holidayId: rawId } = useParams();
  const [searchParams] = useSearchParams();
  const { activeCompany } = useCompany();
  const { holidays, year: loadedYear, loading, error, loadYear } = useHolidays();
  const timeZone = activeCompany?.timeZone ?? DEFAULT_TIME_ZONE;
  const currentYear = yearOfYmd(todayInZone(timeZone));
  const year = parseYear(searchParams.get(QUERY.year)) ?? currentYear;
  const holidayId = rawId === undefined ? null : parseId(rawId);
  const renaming = rawId !== undefined;
  const backTo = paths.holidays(year === currentYear ? null : year);

  useEffect(() => {
    if (renaming && holidayId !== null) void loadYear(year);
  }, [renaming, holidayId, year, loadYear]);

  const title = renaming ? t("feriados:form.renameTitle") : t("feriados:form.createTitle");
  const header = <PageHeader title={title} backTo={backTo} backLabel={t("feriados:title")} />;

  if (!renaming)
    return (
      <div className="flex max-w-form flex-col">
        {header}
        <CreateHolidayForm backTo={backTo} currentYear={currentYear} />
      </div>
    );

  const ready = loadedYear === year && !loading;
  const holiday = holidays.find((item) => item.holidayId === holidayId) ?? null;
  let body;
  if (holidayId !== null && !ready && !error) body = <LoadingState lines={3} label={t("feriados:loading")} />;
  else if (holiday) body = <RenameHolidayForm holiday={holiday} backTo={backTo} />;
  else if (error && holidayId !== null)
    body = (
      <Notice variant="danger" role="alert">
        {error}
      </Notice>
    );
  else
    body = (
      <EmptyState
        icon={Flag}
        title={t("feriados:form.notFound")}
        action={
          <Link to={backTo} className={buttonClasses({ variant: "secondary" })}>
            {t("feriados:form.backToList")}
          </Link>
        }
      />
    );

  return (
    <div className="flex max-w-form flex-col">
      {header}
      {body}
    </div>
  );
};

const HolidayFormPage = () => (
  <HolidayProvider>
    <RegionProvider>
      <HolidayFormContent />
    </RegionProvider>
  </HolidayProvider>
);

export default HolidayFormPage;
