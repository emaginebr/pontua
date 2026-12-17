import type { MemberPickerModalProps } from "./MemberPickerModal";
import type { NewInvitationModalProps } from "./NewInvitationModal";
import { lazyModal } from "./lazyModal";

/**
 * Modais de gestão que só funcionam com conexão (o botão que os abre fica desabilitado offline):
 * chunks próprios, fora do precache (`vite.config.ts`, `ONLINE_ONLY_PAGES`). Importar sempre por
 * aqui — um import estático de `NewInvitationModal`/`MemberPickerModal` numa tela da casca os
 * traria de volta para o precache.
 */
export const LazyNewInvitationModal = lazyModal<NewInvitationModalProps>(() =>
  import("./NewInvitationModal").then((module) => module.NewInvitationModal),
);

export const LazyMemberPickerModal = lazyModal<MemberPickerModalProps>(() =>
  import("./MemberPickerModal").then((module) => module.MemberPickerModal),
);
