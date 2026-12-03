import type { BillingProfileInfo, BillingProfileInsertInfo } from "../types/billing";
import { apiFetch, isApiError } from "./apiClient";

const profilePath = (companyId: number): string => `/api/companies/${companyId}/billing-profile`;

/**
 * Dados de cobrança da empresa (feature 005, contracts/api.md › Dados de cobrança; só o
 * responsável). Sem cache offline: dados de pagamento nunca vão para o `offlineCache`. O
 * `apiClient` faz o papel do `handleResponse` da skill `react-architecture` (401 → sessão
 * encerrada; ≠ 2xx → `ApiError` com `codigo`) e envia o Bearer.
 */
class BillingService {
  /**
   * Dados de cobrança, ou `null` quando ainda não foram informados (a API responde 404 "Os dados
   * de cobrança ainda não foram informados." — tratado como "sem perfil").
   */
  async getProfile(companyId: number): Promise<BillingProfileInfo | null> {
    try {
      return await apiFetch<BillingProfileInfo>(profilePath(companyId));
    } catch (err) {
      if (isApiError(err) && err.status === 404) return null;
      throw err;
    }
  }

  /**
   * Cria ou atualiza (400 por campo — inclusive recusa do Asaas em `cpfCnpj`/`email`; 503
   * `payment_gateway_unavailable`). `cpfCnpj` vazio na edição mantém o documento atual.
   */
  async saveProfile(companyId: number, data: BillingProfileInsertInfo): Promise<BillingProfileInfo> {
    return apiFetch<BillingProfileInfo>(profilePath(companyId), { method: "PUT", body: data });
  }
}

export const billingService = new BillingService();
export default BillingService;
