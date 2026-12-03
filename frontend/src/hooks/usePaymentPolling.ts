import { useCallback, useEffect, useRef, useState } from "react";
import { useBilling } from "./useBilling";
import { useConnectivity } from "./useConnectivity";
import { toErrorMessage } from "../Services/apiClient";
import type { PaymentDetailInfo } from "../types/payment";

/** Intervalo da consulta da cobrança com o modal aberto (components.md §15.4). */
export const PAYMENT_POLL_INTERVAL_MS = 5_000;

export interface PaymentPollingState {
  /** Última leitura da cobrança (com as instruções) */
  detail: PaymentDetailInfo | null;
  /** Falha da primeira leitura (sem `detail`) */
  error: string | null;
  /** Consulta de novo agora (ex.: "Tentar de novo") */
  refresh: () => void;
}

/**
 * Espera do pagamento: lê `GET payments/{id}` ao começar e a cada 5 s, **só** com `active`
 * (modal aberto), a aba visível e conexão. Ao voltar para a aba (ex.: depois de pagar a fatura do
 * cartão em outra aba) ou ao reconectar, consulta na hora. Para quando a cobrança sai de
 * `pending`/`overdue` — quem usa decide o que fazer com o resultado.
 */
export const usePaymentPolling = (paymentId: number | null, active: boolean): PaymentPollingState => {
  const { getPayment } = useBilling();
  const { isOnline } = useConnectivity();
  const [detail, setDetail] = useState<PaymentDetailInfo | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [trackedId, setTrackedId] = useState(paymentId);
  const [nonce, setNonce] = useState(0);
  const onlineRef = useRef(isOnline);

  useEffect(() => {
    onlineRef.current = isOnline;
  }, [isOnline]);

  // Outra cobrança: a leitura anterior não vale
  if (trackedId !== paymentId) {
    setTrackedId(paymentId);
    setDetail(null);
    setError(null);
  }

  const finished = detail !== null && detail.status !== "pending" && detail.status !== "overdue";

  useEffect(() => {
    if (!active || paymentId === null || finished) return;
    let cancelled = false;
    let timer: ReturnType<typeof setTimeout> | undefined;

    const schedule = () => {
      clearTimeout(timer);
      timer = setTimeout(() => void tick(), PAYMENT_POLL_INTERVAL_MS);
    };

    const tick = async () => {
      if (cancelled) return;
      if (document.visibilityState === "visible" && onlineRef.current) {
        try {
          const data = await getPayment(paymentId);
          if (cancelled) return;
          setDetail(data);
          setError(null);
        } catch (err) {
          if (cancelled) return;
          // Falha numa consulta seguinte não apaga as instruções já mostradas
          setError(toErrorMessage(err));
        }
      }
      if (!cancelled) schedule();
    };

    const checkNow = () => {
      if (document.visibilityState !== "visible") return;
      clearTimeout(timer);
      void tick();
    };

    void tick();
    document.addEventListener("visibilitychange", checkNow);
    window.addEventListener("online", checkNow);
    return () => {
      cancelled = true;
      clearTimeout(timer);
      document.removeEventListener("visibilitychange", checkNow);
      window.removeEventListener("online", checkNow);
    };
  }, [active, paymentId, finished, getPayment, nonce]);

  const refresh = useCallback(() => setNonce((value) => value + 1), []);

  return { detail, error, refresh };
};

export default usePaymentPolling;
