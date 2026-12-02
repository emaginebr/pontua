import { useTranslation } from "react-i18next";
import { Link2, ShieldMinus, Trash2, Users } from "lucide-react";
import { ConfirmModal } from "./ConfirmModal";

export interface DeleteTeamModalProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  /** Equipe a excluir (nome e contagens para as consequências) */
  team: { name: string; collaborators: number; managers: number } | null;
  /** Exclui; rejeitar mantém o modal aberto (o chamador avisa o erro) */
  onConfirm: () => Promise<void>;
}

/**
 * Confirmação destrutiva da exclusão de equipe (components.md §12.11 `DeleteTeamConfirm`, mockup
 * teams.html 3; FR-009): lista as consequências; foco inicial em "Cancelar".
 */
export const DeleteTeamModal = ({ open, onOpenChange, team, onConfirm }: DeleteTeamModalProps) => {
  const { t } = useTranslation();
  return (
    <ConfirmModal
      open={open}
      onOpenChange={onOpenChange}
      onConfirm={onConfirm}
      title={t("equipes:delete.title", { name: team?.name ?? "" })}
      confirmLabel={t("equipes:delete.confirm")}
      confirmLoadingLabel={t("equipes:delete.deleting")}
      confirmIcon={<Trash2 aria-hidden="true" className="size-5" />}
      variant="danger"
    >
      <ul className="flex flex-col gap-2 text-body-sm text-text">
        <li className="flex items-start gap-2">
          <Users aria-hidden="true" className="mt-0.5 size-4 shrink-0 text-muted" />
          <span>{t("equipes:delete.collaborators", { count: team?.collaborators ?? 0 })}</span>
        </li>
        <li className="flex items-start gap-2">
          <ShieldMinus aria-hidden="true" className="mt-0.5 size-4 shrink-0 text-muted" />
          <span>{t("equipes:delete.managers", { count: team?.managers ?? 0 })}</span>
        </li>
        <li className="flex items-start gap-2">
          <Link2 aria-hidden="true" className="mt-0.5 size-4 shrink-0 text-muted" />
          <span>{t("equipes:delete.invitations")}</span>
        </li>
      </ul>
      <p className="text-caption text-muted">{t("equipes:delete.history")}</p>
    </ConfirmModal>
  );
};

export default DeleteTeamModal;
