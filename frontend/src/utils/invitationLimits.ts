/**
 * Limites do convite (validade 1–30 dias; vagas 1–500, feature 004). Ficam fora do
 * `NewInvitationModal` porque o modal é carregado sob demanda (`components/lazyModals.ts`) e a
 * gestão da equipe usa `INVITE_MAX_DAYS` no período da lista de convites.
 */
export const INVITE_MIN_DAYS = 1;
export const INVITE_MAX_DAYS = 30;
/** Vagas por convite (feature 004): 1–500, padrão 1. */
export const INVITE_MIN_USES = 1;
export const INVITE_MAX_USES = 500;
