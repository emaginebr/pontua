import { useCallback, useEffect, useRef, useState } from "react";
import { useConnectivity } from "./useConnectivity";
import { toErrorMessage } from "../Services/apiClient";
import type { PaymentDetailInfo, PaymentInfo } from "../types/payment";

/**
 * Tempos da espera do pagamento (components.md §19.8): consulta a cada 3 s por até 30 min com o
 * passo aberto. Objeto mutável só para os testes encurtarem os tempos.
 */
export const PAYMENT_STATUS_TIMING = {
  intervalMs: 3_000,
  limitMs: 30 * 60 * 1_000,
};

/**
 * A cobrança ainda pode mudar sozinha: aguardando, em análise (cartão) ou renovação vencida (que
 * continua pagável). Confirmada, recusada, cancelada, estornada ou troca vencida encerram a espera.
 */
export const isAwaitingPayment = (payment: Pick<PaymentInfo, "status" | "kind">): boolean =>
  payment.status === "pending" ||
  payment.status === "review" ||
  (payment.status === "overdue" && payment.kind === "renewal");

export interface UsePaymentStatusOptions {
  /** Cobrança acompanhada (`null` = nada a consultar) */
  paymentId: number | null;
  /** Passo de espera aberto (modal/seção visível) */
  active: boolean;
  /** Leitura da cobrança (`GET payments/{id}`, via `useBilling().getPayment`) */
  load: (paymentId: number) => Promise<PaymentDetailInfo>;
}

export interface PaymentStatusState {
  /** Última leitura da cobrança (com as instruções) */
  detail: PaymentDetailInfo | null;
  /** Falha da última consulta (a leitura anterior continua valendo) */
  error: string | null;
  /** Passaram 30 min sem confirmação: as consultas pararam até "Verificar de novo" */
  expired: boolean;
  /** Consulta agora e recomeça os 30 min ("Verificar de novo"/"Tentar de novo") */
  refresh: () => void;
}

/**
 * Espera do pagamento (T033): `GET payments/{id}` ao começar e a cada 3 s, só com `active`, a aba
 * visível e conexão; voltar para a aba ou reconectar consulta na hora. Para quando a cobrança sai
 * da espera ou depois de 30 min (`expired`). As consultas não mexem no DOM: quem usa mostra um
 * texto por mudança numa região `role="status"`.
 */
export const usePaymentStatus = ({ paymentId, active, load }: UsePaymentStatusOptions): PaymentStatusState => {
  const { isOnline } = useConnectivity();
  const [detail, setDetail] = useState<PaymentDetailInfo | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [expired, setExpired] = useState(false);
  const [trackedId, setTrackedId] = useState(paymentId);
  const [trackedActive, setTrackedActive] = useState(active);
  const [nonce, setNonce] = useState(0);
  const onlineRef = useRef(isOnline);
  const loadRef = useRef(load);

  useEffect(() => {
    onlineRef.current = isOnline;
  }, [isOnline]);

  useEffect(() => {
    loadRef.current = load;
  }, [load]);

  // Outra cobrança, ou a espera recomeçou (ex.: o mesmo cartão enviado de novo): a leitura
  // anterior não vale
  if (trackedId !== paymentId || trackedActive !== active) {
    setTrackedId(paymentId);
    setTrackedActive(active);
    if (trackedId !== paymentId || active) {
      setDetail(null);
      setError(null);
      setExpired(false);
    }
  }

  const finished = detail !== null && !isAwaitingPayment(detail);

  useEffect(() => {
    if (!active || paymentId === null || finished || expired) return;
    let cancelled = false;
    let timer: ReturnType<typeof setTimeout> | undefined;
    const startedAt = Date.now();

    const schedule = () => {
      clearTimeout(timer);
      timer = setTimeout(() => void tick(), PAYMENT_STATUS_TIMING.intervalMs);
    };

    const tick = async () => {
      if (cancelled) return;
      if (Date.now() - startedAt >= PAYMENT_STATUS_TIMING.limitMs) {
        setExpired(true);
        return;
      }
      if (document.visibilityState === "visible" && onlineRef.current) {
        try {
          const data = await loadRef.current(paymentId);
          if (cancelled) return;
          setDetail(data);
          setError(null);
        } catch (err) {
          if (cancelled) return;
          // Falha numa consulta não apaga as instruções já mostradas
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
  }, [active, paymentId, finished, expired, nonce]);

  const refresh = useCallback(() => {
    setExpired(false);
    setNonce((value) => value + 1);
  }, []);

  return { detail, error, expired, refresh };
};

export default usePaymentStatus;
