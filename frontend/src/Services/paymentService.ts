import type { PaymentDetailInfo, PaymentInfo } from "../types/payment";
import { apiFetch } from "./apiClient";

const paymentsPath = (companyId: number): string => `/api/companies/${companyId}/payments`;

/**
 * Cobranças da empresa (feature 005, contracts/api.md › Cobranças; só o responsável). Sem cache
 * offline: a situação e as instruções (PIX, boleto) precisam ser sempre as do servidor.
 */
class PaymentService {
  /** Cobranças da empresa, mais recentes primeiro (máx. 50; 403 para quem não é o responsável). */
  async list(companyId: number): Promise<PaymentInfo[]> {
    return apiFetch<PaymentInfo[]>(paymentsPath(companyId));
  }

  /** Cobrança com as instruções de pagamento; a leitura reconcilia com o Asaas (R-05). */
  async get(companyId: number, paymentId: number): Promise<PaymentDetailInfo> {
    return apiFetch<PaymentDetailInfo>(`${paymentsPath(companyId)}/${paymentId}`);
  }

  /**
   * Cancela a tentativa de troca aguardando pagamento (204, idempotente). 422 para renovação ou
   * cobrança já paga.
   */
  async cancel(companyId: number, paymentId: number): Promise<void> {
    await apiFetch<undefined>(`${paymentsPath(companyId)}/${paymentId}/cancel`, { method: "POST" });
  }
}

export const paymentService = new PaymentService();
export default PaymentService;
