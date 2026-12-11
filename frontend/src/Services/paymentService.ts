import type { PaymentCheckoutResult, PaymentDetailInfo, PaymentInfo, PaymentInsertInfo } from "../types/payment";
import { apiFetch, apiFetchBlob } from "./apiClient";

const paymentsPath = (companyId: number): string => `/api/companies/${companyId}/payments`;

/**
 * Cobranças da empresa (contracts/api.md › Cobranças; só o responsável). Sem cache offline: a
 * situação e as instruções (PIX, boleto) precisam ser sempre as do servidor. O `apiClient` faz o
 * papel do `handleResponse` da skill `react-architecture` (401 → sessão encerrada; ≠ 2xx →
 * `ApiError` com `codigo`/`dados`) e envia o Bearer. O corpo com dados do cartão vai direto no
 * `fetch`: nada é guardado nem registrado.
 */
class PaymentService {
  /** Cobranças da empresa, mais recentes primeiro (máx. 50; 403 para quem não é o responsável). */
  async list(companyId: number): Promise<PaymentInfo[]> {
    return apiFetch<PaymentInfo[]>(paymentsPath(companyId));
  }

  /**
   * Cobrança com as instruções de pagamento (usado no polling a cada 3 s); a leitura reconcilia
   * com o provedor quando pendente.
   */
  async get(companyId: number, paymentId: number): Promise<PaymentDetailInfo> {
    return apiFetch<PaymentDetailInfo>(`${paymentsPath(companyId)}/${paymentId}`);
  }

  /**
   * Paga uma renovação pendente/vencida (permitido no bloqueio). Cartão (digitado ou salvo): 200
   * `applied` ou 202 `pending` (em análise); PIX/boleto: 202 com as instruções da própria
   * cobrança. Erros: 402 `payment_refused` (`dados` = cobrança recusada), 400 `card_invalid` /
   * `saved_card_unavailable` / `payer_invalid` / por campo, 422 `payment_not_payable`, 503
   * `payment_unavailable`.
   */
  async pay(companyId: number, paymentId: number, data: PaymentInsertInfo): Promise<PaymentCheckoutResult> {
    return apiFetch<PaymentCheckoutResult>(`${paymentsPath(companyId)}/${paymentId}/pay`, { method: "POST", body: data });
  }

  /**
   * Cancela a tentativa de troca aguardando pagamento (204, idempotente; permitido no bloqueio).
   * 422 para renovação ou cobrança já paga.
   */
  async cancel(companyId: number, paymentId: number): Promise<void> {
    await apiFetch<undefined>(`${paymentsPath(companyId)}/${paymentId}/cancel`, { method: "POST" });
  }

  /**
   * PDF do boleto, baixado com o token (`application/pdf`, `no-store`); 404 se a cobrança não for
   * um boleto em aberto. Quem chama cria a URL com `URL.createObjectURL` e a revoga depois.
   */
  async downloadBoleto(companyId: number, paymentId: number): Promise<Blob> {
    return apiFetchBlob(`${paymentsPath(companyId)}/${paymentId}/boleto.pdf`);
  }
}

export const paymentService = new PaymentService();
export default PaymentService;
