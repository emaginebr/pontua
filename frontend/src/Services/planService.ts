import type {
  PaymentMethodInsertInfo,
  PlanChangeInfo,
  PlanChangeInsertInfo,
  PlanChangeResult,
  PlanOverview,
} from "../types/plan";
import { apiFetch } from "./apiClient";

const planPath = (companyId: number): string => `/api/companies/${companyId}/plan`;

/**
 * Plano de assinatura da empresa (feature 004, contracts/api.md › Plano). Sem cache offline: os
 * planos e o uso precisam de conexão (ui-routes.md › Offline). O `apiClient` faz o papel do
 * `handleResponse` da skill `react-architecture` (401 → sessão encerrada; ≠ 2xx → `ApiError`
 * com `codigo`/`gap`) e envia o Bearer em toda chamada autenticada.
 */
class PlanService {
  /** Catálogo, assinatura, uso, limites efetivos e `canManage` (todo membro ativo). */
  async getOverview(companyId: number): Promise<PlanOverview> {
    return apiFetch<PlanOverview>(planPath(companyId));
  }

  /**
   * Troca de plano (só o responsável): upgrade/mensal → anual cobra e vale agora (`applied`);
   * downgrade/anual → mensal fica para o fim do período (`scheduled`). 005: com o Asaas, a troca
   * imediata responde 202 `pending` com `payment` (o plano muda na confirmação). 422
   * `payment_declined`, `billing_profile_required`, `company_blocked` ou `plan_downgrade_blocked`
   * (com `gap`); 409 (o plano mudou enquanto a cobrança era criada); 503
   * `payment_gateway_unavailable`.
   */
  async change(companyId: number, data: PlanChangeInsertInfo): Promise<PlanChangeResult> {
    return apiFetch<PlanChangeResult>(`${planPath(companyId)}/change`, { method: "POST", body: data });
  }

  /**
   * Meio das próximas renovações (005; permitido no bloqueio): 204. 422 no Grátis; 400 no campo
   * `paymentMethod`.
   */
  async changePaymentMethod(companyId: number, data: PaymentMethodInsertInfo): Promise<void> {
    await apiFetch<undefined>(`${planPath(companyId)}/payment-method`, { method: "PUT", body: data });
  }

  /** Cancela a troca agendada (idempotente, 204). */
  async cancelScheduled(companyId: number): Promise<void> {
    await apiFetch<undefined>(`${planPath(companyId)}/scheduled-change/cancel`, { method: "POST" });
  }

  /** Histórico de trocas, mais recentes primeiro (máx. 50; só o responsável — 403 para os demais). */
  async getHistory(companyId: number): Promise<PlanChangeInfo[]> {
    return apiFetch<PlanChangeInfo[]>(`${planPath(companyId)}/history`);
  }
}

export const planService = new PlanService();
export default PlanService;
