import { useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { Trans, useTranslation } from "react-i18next";
import "../i18n/feriados";
import { ChevronRight, Ellipsis, MapPin, Pencil, Plus, Trash2 } from "lucide-react";
import { Button } from "../components/Button";
import { buttonClasses } from "../components/buttonStyles";
import { ConfirmModal } from "../components/ConfirmModal";
import { EmptyState } from "../components/EmptyState";
import { ErrorState } from "../components/ErrorState";
import { LoadingState } from "../components/LoadingState";
import { Modal, ModalBody, ModalContent, ModalHeader, ModalTitle } from "../components/Modal";
import { PageHeader } from "../components/PageHeader";
import { RegionProvider } from "../Contexts/RegionContext";
import { useConnectivity } from "../hooks/useConnectivity";
import { useRegions } from "../hooks/useRegions";
import { paths } from "../routes/paths";
import { isApiError, toErrorMessage } from "../Services/apiClient";
import type { Region } from "../types/holiday";
import { notifyError, notifyOffline, notifySuccess, notifyWarning } from "../utils/notify";

const INUSE_ID = "regiao-em-uso";

/**
 * Regiões da empresa (`/company/regions`, feature 014, components.md §24.5, mockups 14–17): lista
 * com contagens de uso, folha de ações (renomear/excluir — excluir bloqueado com o motivo visível
 * quando em uso). Só o responsável. Fora do precache, com o `RegionProvider` local.
 */
const RegionsContent = () => {
  const { t } = useTranslation();
  const { isOnline } = useConnectivity();
  const { regions, loaded, loading, error, load, remove } = useRegions();
  const [actionsFor, setActionsFor] = useState<Region | null>(null);
  const [deleteTarget, setDeleteTarget] = useState<Region | null>(null);
  const offline = !isOnline;

  useEffect(() => {
    void load();
  }, [load]);

  const usageText = (region: Region): string =>
    t("feriados:regions.usageJoin", {
      teams: t("feriados:regions.teams", { count: region.teamCount }),
      holidays: t("feriados:regions.holidays", { count: region.holidayCount }),
    });

  const inUseText = (region: Region): string | null => {
    const parts = [
      region.teamCount > 0 ? t("feriados:regions.inUseTeams", { count: region.teamCount }) : null,
      region.holidayCount > 0 ? t("feriados:regions.inUseHolidays", { count: region.holidayCount }) : null,
    ].filter((part): part is string => part !== null);
    if (parts.length === 0) return null;
    const usage = parts.length === 2 ? t("feriados:regions.and", { a: parts[0], b: parts[1] }) : parts[0];
    return t("feriados:regions.inUse", { usage });
  };

  const handleDelete = async () => {
    if (!deleteTarget) return;
    const target = deleteTarget;
    try {
      await remove(target.regionId);
      notifySuccess(t("feriados:regions.deleted"));
      setDeleteTarget(null);
    } catch (err) {
      if (isApiError(err) && err.status === 409) {
        // Corrida: passou a ser usada depois que a lista foi carregada
        notifyWarning(t("feriados:regions.inUseConflict"), toErrorMessage(err));
        setDeleteTarget(null);
        void load();
        return;
      }
      notifyError(toErrorMessage(err));
      throw err;
    }
  };

  const newButton = offline ? (
    <Button
      size="sm"
      aria-disabled
      onClick={() => notifyOffline(t("comum:availableOnline"))}
      icon={<Plus aria-hidden="true" className="size-5" />}
    >
      {t("feriados:regions.new")}
      <span className="sr-only">{` (${t("comum:availableOnline")})`}</span>
    </Button>
  ) : (
    <Link to={paths.regionNew()} className={buttonClasses({ size: "sm" })}>
      <Plus aria-hidden="true" className="size-5" />
      {t("feriados:regions.new")}
    </Link>
  );

  let body;
  if (!loaded && !error) body = <LoadingState lines={4} label={t("feriados:regions.loading")} />;
  else if (error && regions.length === 0)
    body = offline ? (
      <ErrorState message={t("erros:rede")} onRetry={() => void load()} retrying={loading} />
    ) : (
      <ErrorState
        title={t("feriados:regions.loadError")}
        message={error}
        onRetry={() => void load()}
        retrying={loading}
      />
    );
  else if (regions.length === 0)
    body = (
      <EmptyState
        icon={MapPin}
        title={t("feriados:regions.empty.title")}
        description={t("feriados:regions.empty.text")}
        action={
          offline ? (
            <Button
              variant="secondary"
              aria-disabled
              onClick={() => notifyOffline(t("comum:availableOnline"))}
              icon={<Plus aria-hidden="true" className="size-5" />}
            >
              {t("feriados:regions.new")}
            </Button>
          ) : (
            <Link to={paths.regionNew()} className={buttonClasses({ variant: "secondary" })}>
              <Plus aria-hidden="true" className="size-5" />
              {t("feriados:regions.new")}
            </Link>
          )
        }
      />
    );
  else
    body = (
      <>
        <ul
          aria-label={t("feriados:regions.list")}
          className="divide-y divide-separator rounded-card border border-separator bg-surface shadow-sm"
        >
          {regions.map((region) => {
            const actionLabel = t("feriados:regions.actions", { name: region.name });
            return (
              <li key={region.regionId} className="flex min-h-16 items-center gap-3 py-3 pr-1 pl-4">
                <span
                  aria-hidden="true"
                  className="grid size-10 shrink-0 place-items-center rounded-md bg-primary-soft text-primary"
                >
                  <MapPin className="size-5" />
                </span>
                <span className="flex min-w-0 grow flex-col gap-0.5">
                  <span className="font-semibold break-words text-text">{region.name}</span>
                  <span className="text-caption text-muted">{usageText(region)}</span>
                </span>
                <Button
                  variant="icon"
                  aria-label={offline ? t("feriados:actions.offline", { label: actionLabel }) : actionLabel}
                  aria-disabled={offline || undefined}
                  onClick={() => (offline ? notifyOffline(t("comum:availableOnline")) : setActionsFor(region))}
                  icon={<Ellipsis aria-hidden="true" className="size-5" />}
                />
              </li>
            );
          })}
        </ul>
        <p className="mt-3 text-caption text-muted">
          <Trans
            t={t}
            i18nKey="feriados:regions.hint"
            components={{ teamsLink: <Link to={paths.teams()} className="font-semibold text-primary underline" /> }}
          />
        </p>
      </>
    );

  const inUse = actionsFor ? inUseText(actionsFor) : null;

  return (
    <>
      <PageHeader
        title={t("feriados:regions.title")}
        subtitle={t("feriados:regions.subtitle")}
        backTo={paths.company()}
        backLabel={t("feriados:back")}
        actions={newButton}
      />
      {body}

      <Modal open={actionsFor !== null} onOpenChange={(open) => (open ? undefined : setActionsFor(null))}>
        <ModalContent>
          <ModalHeader>
            <ModalTitle>{actionsFor?.name ?? ""}</ModalTitle>
          </ModalHeader>
          {actionsFor && (
            <ModalBody>
              <Link
                to={paths.regionEdit(actionsFor.regionId)}
                className={buttonClasses({ variant: "secondary", fullWidth: true })}
              >
                <Pencil aria-hidden="true" className="size-5" />
                <span className="grow text-left">{t("feriados:regions.rename")}</span>
                <ChevronRight aria-hidden="true" className="size-5" />
              </Link>
              <div className="flex flex-col gap-1">
                <Button
                  variant="danger-ghost"
                  fullWidth
                  aria-disabled={inUse ? true : undefined}
                  aria-describedby={inUse ? INUSE_ID : undefined}
                  onClick={() => {
                    if (inUse) return;
                    setDeleteTarget(actionsFor);
                    setActionsFor(null);
                  }}
                  icon={<Trash2 aria-hidden="true" className="size-5" />}
                >
                  {t("feriados:regions.delete")}
                </Button>
                {inUse && (
                  <p id={INUSE_ID} className="px-3 text-caption text-muted">
                    {inUse}
                  </p>
                )}
              </div>
            </ModalBody>
          )}
        </ModalContent>
      </Modal>

      <ConfirmModal
        open={deleteTarget !== null}
        onOpenChange={(open) => (open ? undefined : setDeleteTarget(null))}
        onConfirm={handleDelete}
        variant="danger"
        title={t("feriados:regions.deleteTitle")}
        description={
          deleteTarget ? (
            <Trans
              i18nKey="feriados:regions.deleteText"
              values={{ name: deleteTarget.name }}
              components={{ strong: <strong className="font-bold text-text" /> }}
            />
          ) : undefined
        }
        confirmLabel={t("feriados:regions.deleteConfirm")}
        confirmLoadingLabel={t("feriados:regions.deleteLoading")}
        cancelLabel={t("feriados:remove.cancel")}
        confirmIcon={<Trash2 aria-hidden="true" className="size-5" />}
      />
    </>
  );
};

const RegionsPage = () => (
  <RegionProvider>
    <RegionsContent />
  </RegionProvider>
);

export default RegionsPage;
