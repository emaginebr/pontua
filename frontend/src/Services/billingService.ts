import type { BillingProfileInfo, BillingProfileInsertInfo } from "../types/billing";
import type { SavedCardInfo, SavedCardRemovedInfo } from "../types/payment";
import { apiFetch, isApiError } from "./apiClient";

const companyPath = (companyId: number): string => `/api/companies/${companyId}`;
const profilePath = (companyId: number): string => `${companyPath(companyId)}/billing-profile`;
const savedCardPath = (companyId: number): string => `${companyPath(companyId)}/saved-card`;

/**
 * Dados de cobrança e cartão salvo da empresa (contracts/api.md › Dados de cobrança e Cartão
 * salvo; só o responsável). Sem cache offline: dados de pagamento nunca vão para o
 * `offlineCache`. O `apiClient` faz o papel do `handleResponse` da skill `react-architecture`
 * (401 → sessão encerrada; ≠ 2xx → `ApiError` com `codigo`) e envia o Bearer.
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
   * Cria ou atualiza (400 por campo; 400 `payer_invalid` quando o documento é recusado ao gerar o
   * cadastro de pagador; 503 `payment_unavailable`). `cpfCnpj` vazio na edição mantém o documento
   * atual; trocar o CPF/CNPJ apaga o cartão salvo (`savedCardRemoved: true`).
   */
  async saveProfile(companyId: number, data: BillingProfileInsertInfo): Promise<BillingProfileInfo> {
    return apiFetch<BillingProfileInfo>(profilePath(companyId), { method: "PUT", body: data });
  }

  /** Cartão salvo (bandeira, final e data), ou `null` sem cartão (a API responde 204). */
  async getSavedCard(companyId: number): Promise<SavedCardInfo | null> {
    const card = await apiFetch<SavedCardInfo | undefined>(savedCardPath(companyId));
    return card ?? null;
  }

  /** Remove o cartão salvo (200 "Cartão removido." mesmo sem cartão; permitido no bloqueio). */
  async deleteSavedCard(companyId: number): Promise<SavedCardRemovedInfo> {
    return apiFetch<SavedCardRemovedInfo>(savedCardPath(companyId), { method: "DELETE" });
  }
}

export const billingService = new BillingService();
export default BillingService;
