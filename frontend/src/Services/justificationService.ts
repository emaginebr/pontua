import "../i18n/justificativa";
import type { ReviewInput } from "../types/approval";
import type { DayJustification, DayJustificationInput } from "../types/justification";
import { apiFetch } from "./apiClient";

const companyPath = (companyId: number): string => `/api/companies/${companyId}`;
const justificationsPath = (companyId: number): string => `${companyPath(companyId)}/justifications`;

/**
 * Justificativa de falta (feature 012, specs/012-justificativa-falta/contracts/api.md). Só com
 * conexão: nada aqui entra na fila offline nem no cache de leitura. Fica fora do precache (teto de
 * 900 KiB): os contexts o carregam sob demanda com `loadJustificationService` e, junto, os textos
 * `justificativa` dos toasts do resultado (`i18n/justificativa`).
 */
class JustificationService {
  /** Pedido do próprio membro: nasce `pending` (ou `approved` para o dono). 409 se já há ativa no dia. */
  async createForSelf(companyId: number, data: DayJustificationInput): Promise<DayJustification> {
    return apiFetch<DayJustification>(`${justificationsPath(companyId)}/me`, { method: "POST", body: data });
  }

  /** Registro do responsável para um membro que supervisiona: nasce `approved`. */
  async createForMember(companyId: number, memberId: number, data: DayJustificationInput): Promise<DayJustification> {
    return apiFetch<DayJustification>(`${companyPath(companyId)}/members/${memberId}/justifications`, {
      method: "POST",
      body: data,
    });
  }

  /** Aprova um pedido `pending` (409 se já decidido). */
  async approve(companyId: number, justificationId: number, data: ReviewInput = {}): Promise<DayJustification> {
    return apiFetch<DayJustification>(`${justificationsPath(companyId)}/${justificationId}/approve`, {
      method: "POST",
      body: data,
    });
  }

  /** Recusa um pedido `pending` com motivo opcional (≤ 500). */
  async reject(companyId: number, justificationId: number, data: ReviewInput = {}): Promise<DayJustification> {
    return apiFetch<DayJustification>(`${justificationsPath(companyId)}/${justificationId}/reject`, {
      method: "POST",
      body: data,
    });
  }

  /** Autor cancela o próprio pedido; responsável remove `pending`/`approved`. Vira `cancelled`. */
  async remove(companyId: number, justificationId: number): Promise<DayJustification> {
    return apiFetch<DayJustification>(`${justificationsPath(companyId)}/${justificationId}`, { method: "DELETE" });
  }
}

export const justificationService = new JustificationService();
export default JustificationService;
