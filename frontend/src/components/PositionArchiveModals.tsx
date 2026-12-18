import { useState } from "react";
import type { ReactNode } from "react";
import { Link } from "react-router-dom";
import { Trans, useTranslation } from "react-i18next";
import "../i18n/gestao";
import { Archive, ArchiveRestore, Ban, CircleArrowDown, EyeOff, History, Trash2, TriangleAlert, Users } from "lucide-react";
import type { LucideIcon } from "lucide-react";
import { usePositions } from "../hooks/usePositions";
import { paths } from "../routes/paths";
import { isApiError, toErrorMessage } from "../Services/apiClient";
import { notifySuccess } from "../utils/notify";
import { ConfirmModal } from "./ConfirmModal";
import { Notice } from "./Notice";

/** Uso de cargos para o item "de 3 de 3 para 2 de 3 cargos" (`null` = ilimitado/desconhecido: omitido). */
export interface PositionLimitUsage {
  used: number;
  limit: number;
}

/** Cargo alvo de arquivar/excluir. */
export interface PositionActionTarget {
  positionId: number;
  name: string;
  /** Já arquivado (exclusão pela aba "Arquivados") */
  archived: boolean;
}

const MEMBERS_LINK =
  "inline-flex min-h-touch items-center gap-1.5 self-start rounded-sm text-body-sm font-[650] text-primary underline underline-offset-2 active:bg-primary-soft";

/** Lista explicativa dos modais: ícone 20 px `text-muted` por item, 10 px entre itens. */
const ConsequenceList = ({ items }: { items: Array<{ key: string; icon: LucideIcon; content: ReactNode }> }) => (
  <ul className="flex flex-col gap-2.5 text-body-sm text-text">
    {items.map(({ key, icon: Icon, content }) => (
      <li key={key} className="flex items-start gap-2.5">
        <Icon aria-hidden="true" className="mt-0.5 size-5 shrink-0 text-muted" />
        <span className="min-w-0 flex-1">{content}</span>
      </li>
    ))}
  </ul>
);

/** Recusa do arquivar (422 com membros): mensagem da API + atalho para Membros. */
const ArchiveRefusal = ({ message }: { message: string }) => {
  const { t } = useTranslation();
  return (
    <Notice variant="danger" role="alert">
      <p className="font-semibold">{message}</p>
      <Link to={paths.members()} className={MEMBERS_LINK}>
        <Users aria-hidden="true" className="size-4 shrink-0" />
        {t("cargos:archive.goMembers")}
      </Link>
    </Notice>
  );
};

/** Item "Deixa de contar no limite do plano: de 3 de 3 para 2 de 3 cargos." */
const limitItem = (usage: PositionLimitUsage | null, short: boolean) =>
  usage
    ? [
        {
          key: "limit",
          icon: CircleArrowDown,
          content: (
            <Trans
              i18nKey={short ? "cargos:archive.limitShort" : "cargos:archive.limit"}
              values={{ before: usage.used, after: Math.max(0, usage.used - 1), limit: usage.limit }}
              components={{ strong: <strong /> }}
            />
          ),
        },
      ]
    : [];

// ---------------------------------------------------------------------------------------------
// Arquivar
// ---------------------------------------------------------------------------------------------

export interface ArchivePositionModalProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  target: PositionActionTarget | null;
  usage: PositionLimitUsage | null;
  /** Arquivado com sucesso (o toast já foi mostrado) */
  onArchived: () => void;
}

/**
 * Confirmação de arquivar (components.md §13.12, skill `react-modal`): tom `primary`, foco
 * inicial em "Arquivar cargo", lista do que acontece. 422 (membro vigente ou agendado) fica no
 * modal, com a mensagem da API e o atalho "Ir para Membros".
 */
export const ArchivePositionModal = ({ open, onOpenChange, target, usage, onArchived }: ArchivePositionModalProps) => {
  const { t } = useTranslation();
  const { archive } = usePositions();
  const [refusal, setRefusal] = useState<string | null>(null);
  const [trackedOpen, setTrackedOpen] = useState(open);
  const name = target?.name ?? "";

  if (trackedOpen !== open) {
    setTrackedOpen(open);
    if (open) setRefusal(null);
  }

  const handleConfirm = async () => {
    if (!target) return;
    setRefusal(null);
    try {
      await archive(target.positionId);
      notifySuccess(t("cargos:archive.done", { name }));
      onArchived();
    } catch (err) {
      setRefusal(toErrorMessage(err));
      throw err;
    }
  };

  return (
    <ConfirmModal
      open={open}
      onOpenChange={onOpenChange}
      onConfirm={handleConfirm}
      title={t("cargos:archive.title", { name })}
      confirmLabel={t("cargos:archive.confirm")}
      confirmLoadingLabel={t("cargos:archive.archiving")}
      confirmIcon={<Archive aria-hidden="true" className="size-5" />}
      variant="primary"
    >
      <ConsequenceList
        items={[
          ...limitItem(usage, false),
          { key: "hidden", icon: EyeOff, content: t("cargos:archive.hidden") },
          { key: "invites", icon: Ban, content: t("cargos:archive.invites") },
          { key: "history", icon: History, content: t("cargos:archive.history", { name }) },
          { key: "restore", icon: ArchiveRestore, content: t("cargos:archive.restore") },
        ]}
      />
      {refusal && <ArchiveRefusal message={refusal} />}
    </ConfirmModal>
  );
};

// ---------------------------------------------------------------------------------------------
// Excluir (com o estado de recusa 409 → arquivar)
// ---------------------------------------------------------------------------------------------

export interface DeletePositionModalProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  target: PositionActionTarget | null;
  usage: PositionLimitUsage | null;
  /** Excluído (toast já mostrado) */
  onDeleted: () => void;
  /** Arquivado a partir da recusa 409 (toast já mostrado) */
  onArchived: () => void;
}

/**
 * Confirmação de excluir (components.md §13.12): tom `danger`, foco inicial em "Cancelar". O 409
 * ("já teve colaboradores") **não fecha** o modal: o título muda, a mensagem da API aparece com
 * `role="alert"` e o botão principal vira "Arquivar cargo" (um toque), com o foco nele. Cargo já
 * arquivado: texto do cliente e só "Fechar".
 */
export const DeletePositionModal = ({ open, onOpenChange, target, usage, onDeleted, onArchived }: DeletePositionModalProps) => {
  const { t } = useTranslation();
  const { remove, archive } = usePositions();
  const [blocked, setBlocked] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [trackedOpen, setTrackedOpen] = useState(open);
  const name = target?.name ?? "";
  const archived = target?.archived ?? false;

  if (trackedOpen !== open) {
    setTrackedOpen(open);
    if (open) {
      setBlocked(null);
      setError(null);
    }
  }

  const handleDelete = async () => {
    if (!target) return;
    setError(null);
    try {
      await remove(target.positionId);
      notifySuccess(t("cargos:deleted", { name }));
      onDeleted();
    } catch (err) {
      if (isApiError(err) && err.status === 409) setBlocked(err.mensagem);
      else setError(toErrorMessage(err));
      throw err;
    }
  };

  const handleArchive = async () => {
    if (!target) return;
    setError(null);
    try {
      await archive(target.positionId);
      notifySuccess(t("cargos:archive.done", { name }));
      onArchived();
    } catch (err) {
      setError(toErrorMessage(err));
      throw err;
    }
  };

  // --- Recusado (409), cargo já arquivado: só explica -------------------------------------------
  if (blocked !== null && archived) {
    return (
      <ConfirmModal
        open={open}
        onOpenChange={onOpenChange}
        onConfirm={() => undefined}
        title={t("cargos:delete.blockedTitle", { name })}
        cancelLabel={t("comum:close")}
        hideConfirm
        focusKey="blocked"
      >
        <Notice variant="danger" role="alert">
          <p className="font-semibold">{t("cargos:delete.blockedArchived")}</p>
        </Notice>
      </ConfirmModal>
    );
  }

  // --- Recusado (409), cargo ativo: sugestão de arquivar com o botão ----------------------------
  if (blocked !== null) {
    return (
      <ConfirmModal
        open={open}
        onOpenChange={onOpenChange}
        onConfirm={handleArchive}
        title={t("cargos:delete.blockedTitle", { name })}
        confirmLabel={t("cargos:archive.confirm")}
        confirmLoadingLabel={t("cargos:archive.archiving")}
        confirmIcon={<Archive aria-hidden="true" className="size-5" />}
        variant="primary"
        focusTarget="confirm"
        focusKey="blocked"
      >
        <Notice variant="danger" role="alert">
          <p className="font-semibold">{blocked}</p>
        </Notice>
        <p className="text-body-sm font-[650] text-text">{t("cargos:delete.whenArchiving")}</p>
        <ConsequenceList
          items={[
            ...limitItem(usage, true),
            { key: "invites", icon: Ban, content: t("cargos:delete.archiveInvites") },
            { key: "history", icon: History, content: t("cargos:delete.archiveHistory", { name }) },
          ]}
        />
        {error && <ArchiveRefusal message={error} />}
      </ConfirmModal>
    );
  }

  // --- Confirmação --------------------------------------------------------------------------
  return (
    <ConfirmModal
      open={open}
      onOpenChange={onOpenChange}
      onConfirm={handleDelete}
      title={t("cargos:delete.title", { name })}
      confirmLabel={t("cargos:delete.confirm")}
      confirmLoadingLabel={t("cargos:delete.deleting")}
      confirmIcon={<Trash2 aria-hidden="true" className="size-5" />}
      variant="danger"
      focusKey="confirm"
    >
      <ConsequenceList
        items={[
          { key: "removed", icon: Trash2, content: t("cargos:delete.removed") },
          { key: "invites", icon: Ban, content: t("cargos:delete.invites") },
          {
            key: "undo",
            icon: TriangleAlert,
            content: archived ? t("cargos:delete.undoArchived") : t("cargos:delete.undo"),
          },
        ]}
      />
      {error && (
        <Notice variant="danger" role="alert">
          {error}
        </Notice>
      )}
    </ConfirmModal>
  );
};
