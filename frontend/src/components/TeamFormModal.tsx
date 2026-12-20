import { useCallback, useEffect, useRef, useState } from "react";
import type { FormEvent } from "react";
import { Link } from "react-router-dom";
import { useTranslation } from "react-i18next";
import "../i18n/gestao";
import { Plus, Save } from "lucide-react";
import { RegionProvider } from "../Contexts/RegionContext";
import { useConnectivity } from "../hooks/useConnectivity";
import { useRegions } from "../hooks/useRegions";
import { useRole } from "../hooks/useRole";
import { paths } from "../routes/paths";
import { isApiError, isPlanLimitError, toErrorMessage } from "../Services/apiClient";
import { Button } from "./Button";
import { Modal, ModalBody, ModalClose, ModalContent, ModalDescription, ModalFooter, ModalHeader, ModalTitle } from "./Modal";
import { Notice } from "./Notice";
import { PlanLimitError } from "./PlanLimitError";
import { Select } from "./Select";
import { TextField } from "./TextField";

/** Tamanho máximo do nome da equipe (validador do backend). */
export const TEAM_NAME_MAX_LENGTH = 80;

/** Valor do `<select>` para "Sem região". */
const NO_REGION = "";

/** Dados gravados pelo formulário. `regionId` só vem no modo `rename` e só quando mudou. */
export interface TeamFormValues {
  name: string;
  /** Ausente = não muda; `null` = tira a região (feature 014) */
  regionId?: number | null;
}

export interface TeamFormModalProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  /** `create` = "Nova equipe"; `rename` = "Editar equipe" (nome + região, feature 014) */
  mode: "create" | "rename";
  /** Nome atual (editar) */
  initialName?: string;
  /** Região atual (editar); `null` = sem região */
  initialRegionId?: number | null;
  /** Grava os dados (nome já sem espaços nas pontas); rejeitar com 409 mostra o erro no campo */
  onSubmit: (values: TeamFormValues) => Promise<void>;
}

/** Campo "Região (opcional)" do "Editar equipe" (components.md §24.6). */
const RegionField = ({
  open,
  value,
  onChange,
  disabled,
  onNavigate,
}: {
  open: boolean;
  value: string;
  onChange: (value: string) => void;
  disabled: boolean;
  onNavigate: () => void;
}) => {
  const { t } = useTranslation();
  const { regions, loading, error, load } = useRegions();
  const [loaded, setLoaded] = useState(false);

  const fetchRegions = useCallback(async () => {
    try {
      await load();
    } catch {
      // O erro fica em `error` (mensagem no lugar do select)
    } finally {
      setLoaded(true);
    }
  }, [load]);

  // Regiões carregam a cada abertura (a lista pode ter mudado na tela de Regiões)
  useEffect(() => {
    if (open) void fetchRegions();
  }, [open, fetchRegions]);

  const label = (
    <>
      {t("equipes:form.region")} <span className="font-medium text-muted">{t("equipes:form.regionOptional")}</span>
    </>
  );

  if (loaded && !loading && error)
    return (
      <div className="flex flex-col gap-1.5">
        <p className="text-label text-text">{label}</p>
        <p className="text-caption text-danger">{t("equipes:form.regionsError")}</p>
        <Button type="button" variant="tertiary" size="sm" className="self-start" onClick={() => void fetchRegions()}>
          {t("equipes:form.retry")}
        </Button>
      </div>
    );

  if (loaded && !loading && regions.length === 0)
    return (
      <div className="flex flex-col gap-1.5">
        <p className="text-label text-text">{label}</p>
        <p className="text-caption text-muted">
          {t("equipes:form.noRegions")}{" "}
          <Link to={paths.regionNew()} onClick={onNavigate} className="font-semibold text-primary underline">
            {t("equipes:form.createRegion")}
          </Link>
        </p>
      </div>
    );

  const busy = !loaded || loading;
  const sorted = [...regions].sort((a, b) => a.name.localeCompare(b.name, "pt-BR"));
  return (
    <Select
      label={label}
      value={busy ? NO_REGION : value}
      onChange={(event) => onChange(event.target.value)}
      disabled={busy || disabled}
      help={
        <>
          {t("equipes:form.regionHelp")}{" "}
          <Link to={paths.regions()} onClick={onNavigate} className="font-semibold text-primary underline">
            {t("equipes:form.manageRegions")}
          </Link>
        </>
      }
    >
      {busy ? (
        <option value={NO_REGION}>{t("equipes:form.regionsLoading")}</option>
      ) : (
        <>
          <option value={NO_REGION}>{t("equipes:form.noRegion")}</option>
          {sorted.map((region) => (
            <option key={region.regionId} value={String(region.regionId)}>
              {region.name}
            </option>
          ))}
        </>
      )}
    </Select>
  );
};

/**
 * "Nova equipe" / "Editar equipe" (components.md §12.11 e §24.6 `TeamFormModal`): nome obrigatório
 * até 80 caracteres com contador; nome repetido (409) aparece no próprio campo. No modo `rename`
 * ("Editar equipe") tem o select "Região (opcional)"; `regionId` só vai quando mudou.
 */
const TeamFormModalInner = ({
  open,
  onOpenChange,
  mode,
  initialName = "",
  initialRegionId = null,
  onSubmit,
}: TeamFormModalProps) => {
  const { t } = useTranslation();
  const { isOnline } = useConnectivity();
  const [name, setName] = useState(initialName);
  const initialRegionValue = initialRegionId === null ? NO_REGION : String(initialRegionId);
  const [regionValue, setRegionValue] = useState(initialRegionValue);
  const [error, setError] = useState<string | null>(null);
  const [formError, setFormError] = useState<string | null>(null);
  /** Recusa por limite do plano (422 `plan_limit_teams`) */
  const [limitError, setLimitError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);
  const { isOwner } = useRole();
  const [trackedOpen, setTrackedOpen] = useState(open);
  const inputRef = useRef<HTMLInputElement>(null);
  const editing = mode === "rename";

  // Cada abertura começa com os dados atuais e sem erros
  if (trackedOpen !== open) {
    setTrackedOpen(open);
    if (open) {
      setName(initialName);
      setRegionValue(initialRegionValue);
      setError(null);
      setFormError(null);
      setLimitError(null);
    }
  }

  const validate = (value: string): string | null => {
    const trimmed = value.trim();
    if (!trimmed) return t("equipes:form.errors.required");
    if (trimmed.length > TEAM_NAME_MAX_LENGTH) return t("equipes:form.errors.length", { max: TEAM_NAME_MAX_LENGTH });
    return null;
  };

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (saving) return;
    setFormError(null);
    setLimitError(null);
    const nextError = validate(name);
    setError(nextError);
    if (nextError) {
      inputRef.current?.focus();
      return;
    }
    const values: TeamFormValues = { name: name.trim() };
    if (editing && regionValue !== initialRegionValue)
      values.regionId = regionValue === NO_REGION ? null : Number(regionValue);
    setSaving(true);
    try {
      await onSubmit(values);
      onOpenChange(false);
    } catch (err) {
      if (isPlanLimitError(err)) {
        // Corrida com outro cadastro: a recusa aparece em linha, acima do rodapé (components.md §13.10)
        setLimitError(err.mensagem);
      } else if (isApiError(err) && err.status === 409) {
        setError(t("equipes:form.errors.duplicate"));
        inputRef.current?.focus();
      } else if (isApiError(err) && err.erros.length > 0) {
        setError(err.erros[0]?.mensagem ?? toErrorMessage(err));
        inputRef.current?.focus();
      } else {
        setFormError(toErrorMessage(err));
      }
    } finally {
      setSaving(false);
    }
  };

  const length = name.trim().length;
  const offline = !isOnline;

  return (
    <Modal open={open} onOpenChange={(next) => (!saving || next ? onOpenChange(next) : undefined)}>
      <ModalContent
        onOpenAutoFocus={(event) => {
          event.preventDefault();
          inputRef.current?.focus();
        }}
      >
        <form noValidate onSubmit={(event) => void handleSubmit(event)}>
          <ModalHeader>
            <ModalTitle>{editing ? t("equipes:form.editTitle") : t("equipes:form.createTitle")}</ModalTitle>
            <ModalDescription>
              {editing ? t("equipes:form.editDescription") : t("equipes:form.createDescription")}
            </ModalDescription>
          </ModalHeader>
          <ModalBody>
            {formError && (
              <Notice variant="danger" role="alert">
                {formError}
              </Notice>
            )}
            <TextField
              ref={inputRef}
              label={t("equipes:form.name")}
              autoComplete="off"
              value={name}
              maxLength={TEAM_NAME_MAX_LENGTH + 20}
              onChange={(event) => {
                setName(event.target.value);
                setLimitError(null);
                if (error) setError(validate(event.target.value));
              }}
              error={error}
              readOnly={saving}
              help={
                <span className={length > TEAM_NAME_MAX_LENGTH ? "block text-right text-danger" : "block text-right"}>
                  <span aria-hidden="true">{t("comum:counter", { count: length, max: TEAM_NAME_MAX_LENGTH })}</span>
                  <span className="sr-only">{t("comum:counterLabel", { count: length, max: TEAM_NAME_MAX_LENGTH })}</span>
                </span>
              }
            />
            {editing && (
              <RegionField
                open={open}
                value={regionValue}
                onChange={setRegionValue}
                disabled={saving}
                onNavigate={() => onOpenChange(false)}
              />
            )}
            {offline && <p className="text-caption text-muted">{t("comum:availableOnline")}</p>}
            {limitError && <PlanLimitError message={limitError} canManage={isOwner} />}
          </ModalBody>
          <ModalFooter>
            <ModalClose asChild>
              <Button variant="secondary" disabled={saving}>
                {t("comum:cancel")}
              </Button>
            </ModalClose>
            <Button
              type="submit"
              loading={saving}
              loadingText={t("comum:saving")}
              disabled={offline}
              icon={editing ? <Save aria-hidden="true" className="size-5" /> : <Plus aria-hidden="true" className="size-5" />}
            >
              {editing ? t("equipes:form.saveEdit") : t("equipes:form.create")}
            </Button>
          </ModalFooter>
        </form>
      </ModalContent>
    </Modal>
  );
};

/**
 * `RegionProvider` local: o contexto de regiões fica fora do `main.tsx` e do precache (este modal
 * já é carregado sob demanda por `lazyModals`).
 */
export const TeamFormModal = (props: TeamFormModalProps) => (
  <RegionProvider>
    <TeamFormModalInner {...props} />
  </RegionProvider>
);

export default TeamFormModal;
