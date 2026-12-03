/** Dados de exemplo para os testes das telas de histórico, aprovações e membros. */
import type { PendingPanelDay, PendingPanelMember } from "../types/approval";
import type { PaymentDetailInfo, PaymentInfo } from "../types/payment";
import type { DayRecord, PunchInfo } from "../types/punch";
import type { HoursSummary } from "../types/summary";
import { addDays, todayInZone } from "../utils/dateTime";

export const TIME_ZONE = "America/Sao_Paulo";
/** Hoje e ontem no fuso da empresa de teste */
export const TODAY = todayInZone(TIME_ZONE);
export const YESTERDAY = addDays(TODAY, -1);

let nextPunchId = 5000;

export const punch = (overrides: Partial<PunchInfo> = {}): PunchInfo => ({
  punchId: overrides.punchId ?? ++nextPunchId,
  nsr: 1000,
  memberId: 12,
  kind: "normal",
  punchedAt: "2020-01-01T11:00:00Z",
  workDate: YESTERDAY,
  localTime: "08:00",
  receivedAt: "2020-01-01T11:00:00Z",
  status: "valid",
  pendingReason: null,
  justification: null,
  replacesPunchId: null,
  periodName: "Entrada",
  countsAsWorked: true,
  review: null,
  ...overrides,
});

export const dayRecord = (overrides: Partial<DayRecord> = {}): DayRecord => ({
  date: YESTERDAY,
  recordsPunches: true,
  isWorkDay: true,
  expectedMinutes: 528,
  workedMinutes: 0,
  balanceMinutes: -528,
  incomplete: true,
  hasPending: false,
  periods: [],
  punches: [],
  ...overrides,
});

export const hoursSummary = (overrides: Partial<HoursSummary> = {}): HoursSummary => ({
  start: addDays(TODAY, -6),
  end: TODAY,
  totals: { workedMinutes: 528, expectedMinutes: 1056, balanceMinutes: -528, pendingPunches: 2 },
  weeks: [],
  days: [],
  ...overrides,
});

export const panelMember = (overrides: Partial<PendingPanelMember> = {}): PendingPanelMember => ({
  memberId: 15,
  name: "Ana Souza",
  position: "Atendente",
  situation: "pending",
  isWorkDay: true,
  punches: [],
  ...overrides,
});

export const panelDay = (members: PendingPanelMember[], date: string = YESTERDAY): PendingPanelDay => ({ date, members });

/** Cobrança de troca (feature 005): Empresa mensal por PIX, aguardando pagamento. */
export const paymentInfo = (overrides: Partial<PaymentInfo> = {}): PaymentInfo => ({
  paymentId: 41,
  kind: "change",
  plan: "business",
  billingPeriod: "monthly",
  amountCents: 9990,
  method: "pix",
  status: "pending",
  dueDate: "2026-12-04",
  confirmedAt: null,
  periodStart: null,
  periodEnd: null,
  invoiceUrl: "https://sandbox.asaas.com/i/abc123",
  failureReason: null,
  ...overrides,
});

export const PIX_PAYLOAD = "00020126580014br.gov.bcb.pix0136a3f1c2d4-7e8b-4c19-9a0f-2b6d5e8c1f475204000053039865406099.90";

/** Cobrança com as instruções do meio (PIX ou boleto). */
export const paymentDetail = (overrides: Partial<PaymentDetailInfo> = {}): PaymentDetailInfo => {
  const base = paymentInfo(overrides);
  return {
    ...base,
    pix:
      base.method === "pix"
        ? { payload: PIX_PAYLOAD, qrCodeImage: "data:image/png;base64,iVBORw0KGgo=", expiresAt: "2026-12-04T23:59:59" }
        : null,
    boleto:
      base.method === "boleto"
        ? { identificationField: "23793.38128 60082.677132 47000.063306 1 12340000009990", bankSlipUrl: "https://sandbox.asaas.com/b/pdf/abc" }
        : null,
    ...overrides,
  };
};
