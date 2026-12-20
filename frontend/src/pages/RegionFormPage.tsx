import { useEffect, useRef, useState } from "react";
import type { FormEvent } from "react";
import { Link, useNavigate, useParams, useSearchParams } from "react-router-dom";
import { useTranslation } from "react-i18next";
import "../i18n/feriados";
import { MapPin, Plus, Save } from "lucide-react";
import { Button } from "../components/Button";
import { buttonClasses } from "../components/buttonStyles";
import { EmptyState } from "../components/EmptyState";
import { FormActionBar } from "../components/FormActionBar";
import { LoadingState } from "../components/LoadingState";
import { Notice } from "../components/Notice";
import { PageHeader } from "../components/PageHeader";
import { TextField } from "../components/TextField";
import { RegionProvider } from "../Contexts/RegionContext";
import { useConnectivity } from "../hooks/useConnectivity";
import { useRegions } from "../hooks/useRegions";
import { QUERY, QUERY_VALUES, paths } from "../routes/paths";
import { fieldErrorsOf, isApiError, toErrorMessage } from "../Services/apiClient";
import type { Region } from "../types/holiday";
import { notifySuccess } from "../utils/notify";

/** Tamanho máximo do nome da região (contrato: 1..80). */
export const REGION_NAME_MAX_LENGTH = 80;

const FORM_ID = "form-regiao";
const NOTE_ID = "form-regiao-nota";

interface RegionFormProps {
  region: Region | null;
  returnToHoliday: boolean;
  backTo: string;
}

const RegionForm = ({ region, returnToHoliday, backTo }: RegionFormProps) => {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const { isOnline } = useConnectivity();
  const { create, rename } = useRegions();
  const [name, setName] = useState(region?.name ?? "");
  const [error, setError] = useState<string | null>(null);
  const [formError, setFormError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);
  const inputRef = useRef<HTMLInputElement>(null);
  const offline = !isOnline;
  const trimmed = name.trim();
  const length = trimmed.length;

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (saving || offline) return;
    if (trimmed.length === 0 || trimmed.length > REGION_NAME_MAX_LENGTH) {
      setError(t("feriados:regions.form.nameRequired"));
      inputRef.current?.focus();
      return;
    }
    setFormError(null);
    setSaving(true);
    try {
      if (region) {
        await rename(region.regionId, trimmed);
        notifySuccess(t("feriados:regions.form.renamed"));
        navigate(backTo);
      } else {
        const created = await create(trimmed);
        notifySuccess(t("feriados:regions.form.created"));
        navigate(returnToHoliday ? paths.holidayNew({ regionId: created.regionId }) : backTo);
      }
    } catch (err) {
      if (isApiError(err) && err.status === 409) {
        setError(t("feriados:regions.form.duplicate"));
        inputRef.current?.focus();
      } else if (isApiError(err) && err.status === 400 && fieldErrorsOf(err).name) {
        setError(fieldErrorsOf(err).name ?? null);
        inputRef.current?.focus();
      } else if (isApiError(err) && err.status === 403) setFormError(t("feriados:form.errors.forbidden"));
      else if (isApiError(err) && err.status === 0) setFormError(t("feriados:form.errors.network"));
      else setFormError(toErrorMessage(err));
    } finally {
      setSaving(false);
    }
  };

  const note = offline ? t("comum:availableOnline") : undefined;
  const submitLabel = region
    ? t("feriados:regions.form.submitRename")
    : returnToHoliday
      ? t("feriados:regions.form.submitReturn")
      : t("feriados:regions.form.submitCreate");

  return (
    <>
      <div className="rounded-card border border-separator bg-surface p-4 shadow-sm lg:p-6">
        <form id={FORM_ID} noValidate className="flex flex-col gap-4" onSubmit={(event) => void handleSubmit(event)}>
          {formError && (
            <Notice variant="danger" role="alert">
              {formError}
            </Notice>
          )}
          <TextField
            ref={inputRef}
            label={t("feriados:regions.form.name")}
            placeholder={t("feriados:regions.form.namePlaceholder")}
            autoComplete="off"
            value={name}
            maxLength={REGION_NAME_MAX_LENGTH}
            onChange={(event) => {
              setName(event.target.value);
              if (error) setError(null);
            }}
            error={error}
            readOnly={saving}
            required
            help={
              <span className="block text-right tabular-nums">
                <span aria-hidden="true">{t("comum:counter", { count: length, max: REGION_NAME_MAX_LENGTH })}</span>
                <span className="sr-only">{t("comum:counterLabel", { count: length, max: REGION_NAME_MAX_LENGTH })}</span>
              </span>
            }
          />
          {!region && <p className="text-caption text-muted">{t("feriados:regions.form.help")}</p>}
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
          icon={region ? <Save aria-hidden="true" className="size-5" /> : <Plus aria-hidden="true" className="size-5" />}
        >
          {submitLabel}
        </Button>
      </FormActionBar>
    </>
  );
};

const parseId = (raw: string | undefined): number | null => (raw && /^\d+$/.test(raw) && Number(raw) > 0 ? Number(raw) : null);

/**
 * "Nova região" / "Renomear região" (feature 014, components.md §24.5): `/company/regions/new`
 * (`?returnTo=holiday` volta ao "Novo feriado" com a região escolhida) e
 * `/company/regions/:regionId/edit`. Moldura da `JustifyDayPage`.
 */
const RegionFormContent = () => {
  const { t } = useTranslation();
  const { regionId: rawId } = useParams();
  const [searchParams] = useSearchParams();
  const { regions, loaded, error, load } = useRegions();
  const renaming = rawId !== undefined;
  const regionId = parseId(rawId);
  const returnToHoliday = !renaming && searchParams.get(QUERY.returnTo) === QUERY_VALUES.returnHoliday;
  const backTo = returnToHoliday ? paths.holidayNew() : paths.regions();
  const backLabel = returnToHoliday ? t("feriados:regions.form.backToHoliday") : t("feriados:regions.title");

  useEffect(() => {
    if (renaming && regionId !== null) void load();
  }, [renaming, regionId, load]);

  const title = renaming ? t("feriados:regions.form.renameTitle") : t("feriados:regions.form.createTitle");
  let body;
  if (!renaming) body = <RegionForm region={null} returnToHoliday={returnToHoliday} backTo={backTo} />;
  else {
    const region = regions.find((item) => item.regionId === regionId) ?? null;
    if (regionId !== null && !loaded && !error) body = <LoadingState lines={2} label={t("feriados:regions.loading")} />;
    else if (region) body = <RegionForm region={region} returnToHoliday={false} backTo={backTo} />;
    else if (error && regionId !== null)
      body = (
        <Notice variant="danger" role="alert">
          {error}
        </Notice>
      );
    else
      body = (
        <EmptyState
          icon={MapPin}
          title={t("feriados:regions.form.notFound")}
          action={
            <Link to={paths.regions()} className={buttonClasses({ variant: "secondary" })}>
              {t("feriados:regions.form.backToList")}
            </Link>
          }
        />
      );
  }

  return (
    <div className="flex max-w-form flex-col">
      <PageHeader title={title} backTo={backTo} backLabel={backLabel} />
      {body}
    </div>
  );
};

const RegionFormPage = () => (
  <RegionProvider>
    <RegionFormContent />
  </RegionProvider>
);

export default RegionFormPage;
