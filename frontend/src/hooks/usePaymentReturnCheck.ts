import { useEffect, useRef, useState } from "react";
import { useBilling } from "./useBilling";
import { useConnectivity } from "./useConnectivity";
import { isApiError } from "../Services/apiClient";
import type { PaymentDetailInfo } from "../types/payment";

/**
 * Tempos da conferência na volta do Asaas (components.md §18.4): consulta na hora e a cada 3 s,
 * por até 30 s de tela visível e com conexão; a região viva troca para "Falta pouco" aos 12 s.
 * Objeto mutável só para os testes encurtarem a espera.
 */
export const PAYMENT_RETURN_TIMING = {
  intervalMs: 3_000,
  limitMs: 30_000,
  slowMs: 12_000,
};

/** Desfecho da conferência. */
export type PaymentReturnOutcome =
  /** Paga: segue para o passo 6 ou para `/empresa/plano` */
  | { kind: "confirmed"; payment: PaymentDetailInfo }
  /** Ainda `pending` depois de 30 s (ou todas as consultas falharam) */
  | { kind: "waiting" }
  /** Estado C: cartão recusado */
  | { kind: "declined" }
  /** Estado D: cancelada, estornada ou (troca) vencida */
  | { kind: "invalid" }
  /** Estado E: cobrança não encontrada ou sem acesso (404/403) */
  | { kind: "unknown" };

export interface PaymentReturnCheckState {
  /** `null` enquanto confere */
  outcome: PaymentReturnOutcome | null;
  /** Passou de 12 s conferindo (troca o texto da região viva uma vez) */
  slow: boolean;
}

/** Situação lida → desfecho; `null` = continua conferindo. */
const outcomeOf = (payment: PaymentDetailInfo): PaymentReturnOutcome | null => {
  switch (payment.status) {
    case "confirmed":
      return { kind: "confirmed", payment };
    case "declined":
      return { kind: "declined" };
    case "canceled":
    case "refunded":
      return { kind: "invalid" };
    case "overdue":
      // Renovação vencida ainda pode ser paga (a confirmação pode chegar); troca vencida não vale mais
      return payment.kind === "renewal" ? null : { kind: "invalid" };
    default:
      return null;
  }
};

/**
 * Conferência da cobrança na página `/pagamento/retorno`: `GET payments/{id}` na hora e a cada
 * 3 s, contando só o tempo com a aba visível e com conexão (pausa e retoma sozinha). Erro de
 * rede/5xx numa consulta é ignorado; 404/403 = "sem informação". As consultas não mudam nada na
 * tela até o desfecho (o texto "Falta pouco" depende só do tempo).
 */
export const usePaymentReturnCheck = (paymentId: number | null, active: boolean): PaymentReturnCheckState => {
  const { getPayment } = useBilling();
  const { isOnline } = useConnectivity();
  const [outcome, setOutcome] = useState<PaymentReturnOutcome | null>(null);
  const [slow, setSlow] = useState(false);
  const onlineRef = useRef(isOnline);
  /** Tempo de tela visível já conferido (sobrevive a reexecuções do efeito) */
  const elapsedRef = useRef(0);
  const finished = outcome !== null;

  useEffect(() => {
    onlineRef.current = isOnline;
  }, [isOnline]);

  useEffect(() => {
    if (!active || paymentId === null || finished) return;
    let cancelled = false;
    let timer: ReturnType<typeof setTimeout> | undefined;
    const { intervalMs, limitMs, slowMs } = PAYMENT_RETURN_TIMING;
    const counting = () => document.visibilityState === "visible" && onlineRef.current;

    /** Uma consulta; `true` = desfecho definido. */
    const query = async (): Promise<boolean> => {
      try {
        const data = await getPayment(paymentId);
        if (cancelled) return true;
        const next = outcomeOf(data);
        if (next) {
          setOutcome(next);
          return true;
        }
      } catch (err) {
        if (cancelled) return true;
        if (isApiError(err) && (err.status === 404 || err.status === 403)) {
          setOutcome({ kind: "unknown" });
          return true;
        }
        // Rede/5xx: tenta na próxima
      }
      return false;
    };

    const step = async () => {
      if (cancelled) return;
      if (counting()) {
        if (await query()) return;
        if (cancelled) return;
        if (elapsedRef.current >= limitMs) {
          setOutcome({ kind: "waiting" });
          return;
        }
      }
      timer = setTimeout(() => {
        if (counting()) {
          elapsedRef.current += intervalMs;
          if (elapsedRef.current >= slowMs) setSlow(true);
        }
        void step();
      }, intervalMs);
    };

    void step();
    return () => {
      cancelled = true;
      clearTimeout(timer);
    };
  }, [active, paymentId, finished, getPayment]);

  return { outcome, slow };
};

export default usePaymentReturnCheck;
