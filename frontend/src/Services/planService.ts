import type {
  BillingPeriod,
  PaymentMethodInsertInfo,
  PlanChangeInfo,
  PlanChangeInsertInfo,
  PlanChangeResult,
  PlanCode,
  PlanOverview,
  PlanPreviewInfo,
} from "../types/plan";
import { apiFetch } from "./apiClient";

const planPath = (companyId: number): string => `/api/companies/${companyId}/plan`;

/**
 * Plano de assinatura da empresa (feature 004; deltas da 005 e da 008, contracts/api.md › Plano).
 * Sem cache offline: os planos e o uso precisam de conexão (ui-routes.md › Offline). O
 * `apiClient` faz o papel do `handleResponse` da skill `react-architecture` (401 → sessão
 * encerrada; ≠ 2xx → `ApiError` com `codigo`/`gap`/`dados`) e envia o Bearer em toda chamada
 * autenticada.
 */
class PlanService {
  /** Catálogo, assinatura, uso, limites efetivos, meios de pagamento e `canManage`. */
  async getOverview(companyId: number): Promise<PlanOverview> {
    return apiFetch<PlanOverview>(planPath(companyId));
  }

  /**
   * Cotação da troca (só o responsável): preço cheio, crédito proporcional, total, quando vale e
   * a próxima cobrança. 400 para plano/periodicidade inválidos ou iguais aos atuais.
   */
  async preview(companyId: number, plan: PlanCode, billingPeriod: BillingPeriod | null): Promise<PlanPreviewInfo> {
    return apiFetch<PlanPreviewInfo>(`${planPath(companyId)}/preview`, { query: { plan, billingPeriod } });
  }

  /**
   * Troca de plano (só o responsável) com o bloco `payment`. PIX/boleto: 202 `pending` com as
   * instruções; cartão aprovado: 200 `applied` (`cardSaved`/`cardSavedMessage` quando pediu para
   * salvar); cartão em análise: 202 `pending`; downgrade/anual → mensal: 200 `scheduled`. Erros:
   * 402 `payment_refused` (`dados` = cobrança recusada), 409 `payment_pending` (`dados` = a
   * pendente), 400 `card_invalid` / `saved_card_unavailable` / `payer_invalid` / por campo, 422
   * `billing_profile_required` / `company_blocked` / `plan_downgrade_blocked` (com `gap`), 503
   * `payment_unavailable`.
   */
  async change(companyId: number, data: PlanChangeInsertInfo): Promise<PlanChangeResult> {
    return apiFetch<PlanChangeResult>(`${planPath(companyId)}/change`, { method: "POST", body: data });
  }

  /**
   * Meio das próximas renovações (permitido no bloqueio): corpo = bloco de pagamento; com
   * `creditCard`, troca o cartão das renovações. 204; 402/400 como no pagamento; 422 no Grátis;
   * 503 `payment_unavailable`.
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
