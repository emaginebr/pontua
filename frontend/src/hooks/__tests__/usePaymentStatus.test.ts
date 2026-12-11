import { act, renderHook } from "@testing-library/react";
import { createElement } from "react";
import type { ReactNode } from "react";
import { ConnectivityProvider } from "../../Contexts/ConnectivityContext";
import { paymentDetail } from "../../test/fixtures";
import type { PaymentDetailInfo } from "../../types/payment";
import { PAYMENT_STATUS_TIMING, usePaymentStatus } from "../usePaymentStatus";
import type { UsePaymentStatusOptions } from "../usePaymentStatus";

const wrapper = ({ children }: { children: ReactNode }) => createElement(ConnectivityProvider, null, children);

/** Deixa as promessas resolverem depois de avançar o relógio. */
const advance = async (ms: number) => {
  await act(async () => {
    await vi.advanceTimersByTimeAsync(ms);
  });
};

const setup = (load: (id: number) => Promise<PaymentDetailInfo>, options: Partial<UsePaymentStatusOptions> = {}) =>
  renderHook((props: UsePaymentStatusOptions) => usePaymentStatus(props), {
    wrapper,
    initialProps: { paymentId: 41, active: true, load, ...options },
  });

describe("usePaymentStatus (components.md §19.8, T033)", () => {
  beforeEach(() => {
    vi.useFakeTimers({ shouldAdvanceTime: false });
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  it("consulta ao começar e a cada 3 s enquanto aguarda", async () => {
    expect(PAYMENT_STATUS_TIMING.intervalMs).toBe(3_000);
    const load = vi.fn().mockResolvedValue(paymentDetail());
    const { result } = setup(load);

    await advance(0);
    expect(load).toHaveBeenCalledTimes(1);
    expect(load).toHaveBeenCalledWith(41);
    expect(result.current.detail?.status).toBe("pending");

    await advance(2_999);
    expect(load).toHaveBeenCalledTimes(1);
    await advance(1);
    expect(load).toHaveBeenCalledTimes(2);
    await advance(3_000);
    expect(load).toHaveBeenCalledTimes(3);
  });

  it("para quando a cobrança chega a um estado final (confirmada)", async () => {
    const load = vi
      .fn()
      .mockResolvedValueOnce(paymentDetail())
      .mockResolvedValue(paymentDetail({ status: "confirmed", confirmedAt: "2026-12-10T13:00:00Z" }));
    const { result } = setup(load);

    await advance(0);
    await advance(3_000);
    expect(result.current.detail?.status).toBe("confirmed");
    const calls = load.mock.calls.length;

    await advance(30_000);
    expect(load).toHaveBeenCalledTimes(calls);
  });

  it("cartão em análise continua aguardando; recusado encerra", async () => {
    const load = vi
      .fn()
      .mockResolvedValueOnce(paymentDetail({ method: "creditCard", status: "review", pix: null }))
      .mockResolvedValue(paymentDetail({ method: "creditCard", status: "declined", pix: null }));
    const { result } = setup(load);

    await advance(0);
    expect(result.current.detail?.status).toBe("review");
    await advance(3_000);
    expect(result.current.detail?.status).toBe("declined");
    const calls = load.mock.calls.length;
    await advance(9_000);
    expect(load).toHaveBeenCalledTimes(calls);
  });

  it("depois de 30 min sem confirmação para (`expired`) e \"Verificar de novo\" recomeça", async () => {
    expect(PAYMENT_STATUS_TIMING.limitMs).toBe(30 * 60 * 1_000);
    const load = vi.fn().mockResolvedValue(paymentDetail());
    const { result } = setup(load);

    await advance(0);
    await advance(PAYMENT_STATUS_TIMING.limitMs);
    expect(result.current.expired).toBe(true);
    const calls = load.mock.calls.length;
    await advance(60_000);
    expect(load).toHaveBeenCalledTimes(calls);

    act(() => result.current.refresh());
    await advance(0);
    expect(result.current.expired).toBe(false);
    expect(load).toHaveBeenCalledTimes(calls + 1);
  });

  it("para ao desmontar e quando o passo fecha (`active = false`)", async () => {
    const load = vi.fn().mockResolvedValue(paymentDetail());
    const { rerender, unmount } = setup(load);

    await advance(0);
    expect(load).toHaveBeenCalledTimes(1);
    rerender({ paymentId: 41, active: false, load });
    await advance(9_000);
    expect(load).toHaveBeenCalledTimes(1);

    rerender({ paymentId: 41, active: true, load });
    await advance(0);
    expect(load).toHaveBeenCalledTimes(2);
    unmount();
    await advance(9_000);
    expect(load).toHaveBeenCalledTimes(2);
  });

  it("aba escondida não consulta; voltar para a aba consulta na hora", async () => {
    const load = vi.fn().mockResolvedValue(paymentDetail());
    const visibility = vi.spyOn(document, "visibilityState", "get").mockReturnValue("hidden");
    setup(load);

    await advance(9_000);
    expect(load).not.toHaveBeenCalled();

    visibility.mockReturnValue("visible");
    await act(async () => {
      document.dispatchEvent(new Event("visibilitychange"));
    });
    await advance(0);
    expect(load).toHaveBeenCalledTimes(1);
    visibility.mockRestore();
  });

  it("falha numa consulta mantém a última leitura e expõe o erro", async () => {
    const load = vi.fn().mockResolvedValueOnce(paymentDetail()).mockRejectedValue(new Error("Falha de rede."));
    const { result } = setup(load);

    await advance(0);
    await advance(3_000);
    expect(result.current.detail?.status).toBe("pending");
    expect(result.current.error).toBe("Falha de rede.");
  });
});
