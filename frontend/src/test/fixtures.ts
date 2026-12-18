/** Dados de exemplo para os testes das telas de histórico, aprovações e membros. */
import type { PendingPanelDay, PendingPanelMember } from "../types/approval";
import type { DayJustification } from "../types/justification";
import type { PaymentDetailInfo, PaymentInfo, PaymentsCapabilityInfo, SavedCardInfo } from "../types/payment";
import type { PlanPreviewInfo } from "../types/plan";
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

/** Justificativa de falta (feature 012): pedido de Ana (membro 12) aguardando, por padrão. */
export const dayJustification = (overrides: Partial<DayJustification> = {}): DayJustification => ({
  justificationId: 42,
  memberId: 12,
  date: YESTERDAY,
  type: "medical",
  status: "pending",
  note: null,
  createdBy: { memberId: 12, name: "Ana Souza" },
  createdAt: "2026-12-16T10:40:00Z",
  reviewedBy: null,
  reviewedAt: null,
  reviewNote: null,
  ...overrides,
});

/**
 * Cobrança de troca (feature 005/008): Empresa mensal por PIX, aguardando pagamento. Sem URL
 * externa (008): o PDF do boleto sai pela rota da própria API.
 */
export const paymentInfo = (overrides: Partial<PaymentInfo> = {}): PaymentInfo => {
  const amountCents = overrides.amountCents ?? 9990;
  const status = overrides.status ?? "pending";
  const payable = status === "pending" || status === "overdue";
  return {
    paymentId: 41,
    kind: "change",
    plan: "business",
    billingPeriod: "monthly",
    listAmountCents: amountCents,
    prorationCreditCents: 0,
    amountCents,
    method: "pix",
    card: null,
    paidWithSavedCard: false,
    status,
    dueDate: "2026-12-04",
    confirmedAt: null,
    periodStart: null,
    periodEnd: null,
    failureReason: null,
    canPay: payable,
    canCancel: payable && (overrides.kind ?? "change") !== "renewal",
    ...overrides,
  };
};

export const PIX_PAYLOAD = "00020126580014br.gov.bcb.pix0136a3f1c2d4-7e8b-4c19-9a0f-2b6d5e8c1f475204000053039865406099.90";
export const BOLETO_LINE = "23793.38128 60082.677132 47000.063306 1 12340000009990";

/** Cobrança com as instruções do meio (PIX ou boleto). */
export const paymentDetail = (overrides: Partial<PaymentDetailInfo> = {}): PaymentDetailInfo => {
  const base = paymentInfo(overrides);
  return {
    ...base,
    pix:
      base.method === "pix"
        ? { copyPaste: PIX_PAYLOAD, qrCodeImage: "data:image/png;base64,iVBORw0KGgo=", expiresAt: "2026-12-04T23:59:59" }
        : null,
    boleto:
      base.method === "boleto"
        ? { digitableLine: BOLETO_LINE, pdfUrl: `/api/companies/3/payments/${base.paymentId}/boleto.pdf` }
        : null,
    ...overrides,
  };
};

/** Capacidades de pagamento com tudo ligado (`PlanOverview.payments`, 008). */
export const paymentsCapability = (overrides: Partial<PaymentsCapabilityInfo> = {}): PaymentsCapabilityInfo => ({
  enabled: true,
  methods: ["pix", "boleto", "creditCard"],
  savedCardEnabled: true,
  minimumChargeCents: 500,
  ...overrides,
});

/** Prévia da troca (`GET plan/preview`, 008): Empresa mensal sem crédito proporcional. */
export const planPreview = (overrides: Partial<PlanPreviewInfo> = {}): PlanPreviewInfo => ({
  changeKind: "contract",
  listAmountCents: 9990,
  prorationCreditCents: 0,
  prorationDays: 0,
  totalAmountCents: 9990,
  minimumApplied: false,
  effectiveAt: "on_payment",
  effectiveDate: null,
  nextChargeAmountCents: 9990,
  nextChargeDate: "2027-01-10",
  ...overrides,
});

/** Rota da prévia para o `mockFetch` (empresa 3). */
export const PREVIEW_URL = "/api/companies/3/plan/preview";

/** Cartão salvo da empresa (008). */
export const savedCard = (overrides: Partial<SavedCardInfo> = {}): SavedCardInfo => ({
  brand: "VISA",
  last4: "4242",
  savedAt: "2026-12-10",
  ...overrides,
});
