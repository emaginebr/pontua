import type { JustifyDayModalProps } from "./JustifyDayModal";
import type { MemberPickerModalProps } from "./MemberPickerModal";
import type { NewInvitationModalProps } from "./NewInvitationModal";
import type { ArchivePositionModalProps, DeletePositionModalProps } from "./PositionArchiveModals";
import type { RejectJustificationModalProps } from "./RejectJustificationModal";
import type { RemoveJustificationModalProps } from "./RemoveJustificationModal";
import type { TeamFormModalProps } from "./TeamFormModal";
import { lazyModal } from "./lazyModal";

/**
 * Modais de gestão que só funcionam com conexão (o botão que os abre fica desabilitado offline):
 * chunks próprios, fora do precache (`vite.config.ts`, `ONLINE_ONLY_PAGES`). Importar sempre por
 * aqui — um import estático de `NewInvitationModal`/`MemberPickerModal`/`TeamFormModal`/
 * `PositionArchiveModals` numa tela da casca os traria de volta para o precache (`import type`
 * pode, é apagado no build).
 */
export const LazyNewInvitationModal = lazyModal<NewInvitationModalProps>(() =>
  import("./NewInvitationModal").then((module) => module.NewInvitationModal),
);

export const LazyMemberPickerModal = lazyModal<MemberPickerModalProps>(() =>
  import("./MemberPickerModal").then((module) => module.MemberPickerModal),
);

/** Justificar dia (feature 012): Histórico e Pontos do colaborador; o botão fica desabilitado offline. */
export const LazyJustifyDayModal = lazyModal<JustifyDayModalProps>(() =>
  import("./JustifyDayModal").then((module) => module.JustifyDayModal),
);

/** Recusar pedido de justificativa no painel de Aprovações (feature 012). */
export const LazyRejectJustificationModal = lazyModal<RejectJustificationModalProps>(() =>
  import("./RejectJustificationModal").then((module) => module.RejectJustificationModal),
);

/** Cancelar pedido / remover justificativa (feature 012), com os toasts do resultado. */
export const LazyRemoveJustificationModal = lazyModal<RemoveJustificationModalProps>(() =>
  import("./RemoveJustificationModal").then((module) => module.RemoveJustificationModal),
);

/** "Nova equipe" / "Renomear equipe" (Equipes e detalhe da equipe); os botões ficam desabilitados offline. */
export const LazyTeamFormModal = lazyModal<TeamFormModalProps>(() =>
  import("./TeamFormModal").then((module) => module.TeamFormModal),
);

/**
 * Arquivar / excluir cargo (Cargos e editor de cargo); os botões ficam desabilitados offline. Os
 * dois saem do mesmo chunk (`PositionArchiveModals`).
 */
export const LazyArchivePositionModal = lazyModal<ArchivePositionModalProps>(() =>
  import("./PositionArchiveModals").then((module) => module.ArchivePositionModal),
);

export const LazyDeletePositionModal = lazyModal<DeletePositionModalProps>(() =>
  import("./PositionArchiveModals").then((module) => module.DeletePositionModal),
);
