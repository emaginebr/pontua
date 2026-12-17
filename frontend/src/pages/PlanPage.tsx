import { useEffect, useId, useRef, useState } from "react";
import type { RefObject } from "react";
import { useLocation, useNavigate, useSearchParams } from "react-router-dom";
import { useTranslation } from "react-i18next";
import "../i18n/plano";
import {
  Ban,
  Calendar,
  CalendarClock,
  ChevronDown,
  CircleCheck,
  CircleX,
  CloudOff,
  History,
  Info,
  Lock,
  Minus,
  RefreshCw,
  Undo2,
} from "lucide-react";
import type { LucideIcon } from "lucide-react";
import { BillingPeriodToggle } from "../components/BillingPeriodToggle";
import { Button } from "../components/Button";
import { ErrorState } from "../components/ErrorState";
import { LoadingState } from "../components/LoadingState";
import { Notice } from "../components/Notice";
import { PageHeader } from "../components/PageHeader";
import { PlanCard } from "../components/PlanCard";
import { PlanChangeModal } from "../components/PlanChangeModal";
import type { PlanChangeTarget } from "../components/PlanChangeModal";
import { PlanUsage } from "../components/PlanUsage";
import { PAYMENT_DISABLED_NOTICE_ID, PaymentModeNotice } from "../components/PaymentModeNotice";
import { PaymentsSection } from "../components/PaymentsList";
import { SavedCardPanel } from "../components/SavedCardPanel";
import {
  BillingProfileCard,
  PendingPaymentCard,
  RenewalMethod,
  RenewalNotice,
  RenewalRequiredNotice,
} from "../components/PlanBillingBlocks";
import { BillingProvider } from "../Contexts/BillingContext";
import { QUERY, QUERY_VALUES, ROUTE_PATTERNS, paths } from "../routes/paths";
import { useCompany } from "../hooks/useCompany";
import { useConnectivity } from "../hooks/useConnectivity";
import { usePlan } from "../hooks/usePlan";
import { toErrorMessage } from "../Services/apiClient";
import type { PaymentInfo } from "../types/payment";
import { isPayableStatus } from "../types/payment";
import type { BillingPeriod, PaymentResult, PlanCatalogItem, PlanChangeInfo, PlanCode, PlanOverview } from "../types/plan";
import { cn } from "../utils/cn";
import { DEFAULT_TIME_ZONE, formatYmdNumeric, toYmdInZone } from "../utils/dateTime";
import { notifyError, notifyInfo, notifySuccess } from "../utils/notify";
import { isPaymentOff } from "../utils/payment";
import { formatCents, isCompanyBlocked, maxDiscountPercent } from "../utils/plan";
import { clearPlanIntent, isBillingPeriod, isPaidPlanCode, readPlanIntent } from "../utils/planIntent";

const SECTION = "rounded-card border border-separator bg-surface p-4 shadow-sm";

const PAYMENT_BADGE: Record<PaymentResult, { icon: LucideIcon; className: string }> = {
  approved: { icon: CircleCheck, className: "bg-success-soft text-success" },
  declined: { icon: CircleX, className: "bg-danger-soft text-danger" },
  notApplicable: { icon: Minus, className: "bg-neutral-soft text-neutral" },
};

/**
 * Plano da empresa (`/company/plan`, components.md §13.8, mockup plan.html; US2/US3, FR-023):
 * aviso de ambiente de pagamento, "Seu plano" (vigência, uso e troca agendada), seletor de
 * periodicidade, os quatro cartões e o histórico de trocas (responsável). Só o responsável troca
 * o plano; os demais veem tudo sem ações. Sem conexão: aviso, sem cache. Feature 005 (pagamento
 * real, só o responsável): "Cobrança pendente" e "Dados de cobrança" (components.md §15.6). O chunk desta
 * página fica fora do precache (`vite.config.ts`): plano e pagamento só funcionam com conexão.
 */
const PlanPage = () => {
  const { t } = useTranslation();
  const [searchParams, setSearchParams] = useSearchParams();
  const location = useLocation();
  const navigate = useNavigate();
  const { activeCompany } = useCompany();
  const { isOnline } = useConnectivity();
  const { overview, loading, error, offline: loadOffline, loadOverview, cancelScheduled } = usePlan();
  const timeZone = activeCompany?.timeZone ?? DEFAULT_TIME_ZONE;
  const offline = !isOnline;
  const myPlanRef = useRef<HTMLHeadingElement>(null);
  const [target, setTarget] = useState<PlanChangeTarget | null>(null);
  const [modalOpen, setModalOpen] = useState(false);
  /** "Pagar" uma cobrança pendente: o modal abre direto nas instruções */
  const [payment, setPayment] = useState<PaymentInfo | null>(null);
  /** Pagar a renovação de assinatura sem cobrança no provedor (R-10) */
  const [renewal, setRenewal] = useState(false);
  const [canceling, setCanceling] = useState(false);
  /** Contratação vinda do cadastro (006, `origem=cadastro`): modal em modo boas-vindas */
  const [welcome, setWelcome] = useState(false);

  useEffect(() => {
    void loadOverview();
  }, [loadOverview]);

  // Ponte da feature 009 (T007/T012, até T044): a troca de plano e o "pagar" têm rota própria
  // (`/company/plan/change`, `/company/plan/pay`) e, por ora, abrem o modal desta página. Fechar o
  // modal volta para `/company/plan`.
  const onPayRoute = location.pathname === ROUTE_PATTERNS.planPay;
  const onChangeRoute = location.pathname === ROUTE_PATTERNS.planChange;
  const changeModalOpen = (open: boolean) => {
    setModalOpen(open);
    if (!open) {
      setWelcome(false);
      if (onPayRoute || onChangeRoute) navigate(paths.plan(), { replace: true });
    }
  };

  // Cada entrada do histórico nessas rotas é tratada uma vez (o `overview` recarrega durante o
  // pagamento e não pode reabrir nem trocar o alvo do modal)
  const handledKey = useRef<string | null>(null);

  // `/company/plan/pay` (aviso de bloqueio, renovação em `/company`, aviso de pagamento pendente):
  // abre as instruções da cobrança aberta; sem cobrança a pagar, fica no plano
  useEffect(() => {
    if (!overview || !onPayRoute || handledKey.current === location.key) return;
    handledKey.current = location.key;
    const pending = overview.pendingPayment;
    if (overview.canManage && pending && isPayableStatus(pending.status)) {
      const plan = overview.plans.find((item) => item.code === pending.plan) ?? null;
      setTarget(pending.kind !== "renewal" && plan ? { plan, billingPeriod: pending.billingPeriod } : null);
      setPayment(pending);
      setRenewal(false);
      setModalOpen(true);
    } else {
      navigate(paths.plan(), { replace: true });
    }
  }, [overview, onPayRoute, location.key, navigate]);

  // `/company/plan/change?plan=<code>&period=<p>[&origin=signup]`: `plan=free` abre a troca para o
  // Grátis (aviso de bloqueio). Plano pago (006 R-04, vindo do cadastro ou do aviso de contratação
  // adiada): só o responsável; plano superior ao atual abre a contratação nesse plano/periodicidade;
  // igual ou inferior só mostra a página (FR-012). Sem troca possível, volta para `/company/plan`.
  useEffect(() => {
    if (!overview || !onChangeRoute || handledKey.current === location.key) return;
    handledKey.current = location.key;
    const code = searchParams.get(QUERY.plan);
    const blockedNow = overview.subscription.blocked !== null || isCompanyBlocked(activeCompany);
    let opened = false;
    if (overview.canManage && code === "free") {
      const free = overview.plans.find((item) => item.code === "free") ?? null;
      if (free) {
        setTarget({ plan: free, billingPeriod: null });
        setPayment(null);
        setRenewal(false);
        setModalOpen(true);
        opened = true;
      }
    } else if (overview.canManage && isPaidPlanCode(code) && !blockedNow) {
      const chosen = overview.plans.find((item) => item.code === code) ?? null;
      const currentOrder = overview.plans.find((item) => item.code === overview.subscription.plan)?.order ?? 0;
      if (chosen && chosen.order > currentOrder) {
        setTarget({ plan: chosen, billingPeriod: searchParams.get(QUERY.period) === "yearly" ? "yearly" : "monthly" });
        setPayment(null);
        setRenewal(false);
        setWelcome(searchParams.get(QUERY.origin) === QUERY_VALUES.originSignup);
        setModalOpen(true);
        opened = true;
      } else if (chosen) {
        if (readPlanIntent()) clearPlanIntent();
        notifyInfo(t("pagamento:welcome.alreadyOnPlan", { company: activeCompany?.name ?? "", plan: chosen.name }));
      }
    }
    if (!opened) navigate(paths.plan(), { replace: true });
  }, [overview, onChangeRoute, location.key, searchParams, activeCompany, navigate, t]);

  // `?period=monthly|yearly` só vale em `/company/plan` (nas rotas da ponte é a periodicidade da troca)
  const rawPeriod = onChangeRoute ? null : searchParams.get(QUERY.period);
  const period: BillingPeriod = isBillingPeriod(rawPeriod) ? rawPeriod : (overview?.subscription.billingPeriod ?? "monthly");

  const setPeriod = (value: BillingPeriod) => {
    setSearchParams(
      (previous) => {
        const params = new URLSearchParams(previous);
        params.set(QUERY.period, value);
        return params;
      },
      { replace: true },
    );
  };

  const focusMyPlan = () => requestAnimationFrame(() => myPlanRef.current?.focus());

  const handleCancelScheduled = async () => {
    if (offline || canceling) return;
    setCanceling(true);
    try {
      await cancelScheduled();
      notifySuccess(t("plano:toasts.canceled"));
      focusMyPlan();
    } catch (err) {
      notifyError(toErrorMessage(err));
    } finally {
      setCanceling(false);
    }
  };

  const openChange = (plan: PlanCatalogItem, billingPeriod: BillingPeriod | null) => {
    setTarget({ plan, billingPeriod });
    setPayment(null);
    setRenewal(false);
    setModalOpen(true);
  };

  /** Troca pendente: o alvo permite "Gerar nova cobrança"; renovação não tem alvo. */
  const openPay = (pending: PaymentInfo) => {
    const plan = overview?.plans.find((item) => item.code === pending.plan) ?? null;
    setTarget(pending.kind !== "renewal" && plan ? { plan, billingPeriod: pending.billingPeriod } : null);
    setPayment(pending);
    setRenewal(false);
    setModalOpen(true);
  };

  /** Renovação exigida (R-10): mesmo plano e periodicidade, direto na forma de pagamento. */
  const openRenewal = () => {
    const current = overview?.plans.find((item) => item.code === overview.subscription.plan) ?? null;
    if (!current || !overview?.subscription.billingPeriod) return;
    setTarget({ plan: current, billingPeriod: overview.subscription.billingPeriod });
    setPayment(null);
    setRenewal(true);
    setModalOpen(true);
  };

  const openFree = () => {
    const free = overview?.plans.find((item) => item.code === "free") ?? null;
    if (free) openChange(free, null);
  };

  const header = <PageHeader title={t("plano:title")} backTo={paths.company()} backLabel={t("empresa:title")} />;

  if (!overview) {
    return (
      <>
        {header}
        {loading || (!error && !offline) ? (
          <LoadingState lines={8} label={t("plano:loading")} />
        ) : loadOffline || offline ? (
          <OfflinePlan onRetry={() => void loadOverview()} retrying={loading} />
        ) : (
          <ErrorState message={error} onRetry={() => void loadOverview()} retrying={loading} />
        )}
      </>
    );
  }

  const canManage = overview.canManage;
  // 005: cobrança real — o simulado segue a 004, sem dados de cobrança nem pendências
  const billing = canManage && overview.paymentMode !== "simulated";
  const pending = overview.pendingPayment;
  // Renovação ainda não vencida é só um aviso discreto (US2); troca pendente ou renovação vencida
  // exigem ação e ganham o bloco "Cobrança pendente"
  const showPending = billing && pending !== null && (pending.kind !== "renewal" || pending.status === "overdue");
  const upcomingRenewal =
    billing && pending !== null && pending.kind === "renewal" && pending.status === "pending" ? pending : null;
  // US3: empresa bloqueada — a cobrança vencida sobe ao topo e só o Grátis fica selecionável
  const companyBlocked = overview.subscription.blocked !== null || isCompanyBlocked(activeCompany);
  const pendingOnTop = showPending && companyBlocked && pending?.status === "overdue";
  const renewalRequired =
    billing && overview.subscription.renewalPaymentRequired && pending === null && !companyBlocked;
  const currentName =
    overview.plans.find((item) => item.code === overview.subscription.plan)?.name ?? t(`plano:names.${overview.subscription.plan}`);
  // 008 (§19.10, FR-028): pagamento desligado — só o que cobra ("Pagar", "Alterar" o cartão/meio,
  // upgrade e mensal → anual) fica `aria-disabled` apontando para o aviso no primeiro bloco da
  // página; downgrade, cancelar agendamento, Grátis e cancelar cobrança continuam
  const paymentDisabledId = canManage && isPaymentOff(overview) ? PAYMENT_DISABLED_NOTICE_ID : null;
  const showSavedCard = billing && overview.payments.savedCardEnabled;
  const pendingCard =
    showPending && pending ? (
      <PendingPaymentCard
        overview={overview}
        payment={pending}
        offline={offline}
        onPay={() => openPay(pending)}
        onFree={pendingOnTop ? openFree : undefined}
        payDisabledReasonId={paymentDisabledId}
      />
    ) : null;

  return (
    <>
      {header}
      <div className="flex flex-col gap-5">
        {paymentDisabledId && <PaymentModeNotice mode="disabled" id={paymentDisabledId} showDisabled />}

        {pendingOnTop && pendingCard}

        <PaymentModeNotice mode={overview.paymentMode} />

        {upcomingRenewal && <RenewalNotice payment={upcomingRenewal} onPay={() => openPay(upcomingRenewal)} />}

        {renewalRequired && (
          <RenewalRequiredNotice
            planLabel={
              overview.subscription.billingPeriod
                ? t("plano:planWithPeriod", {
                    plan: currentName,
                    period: t(`plano:periodsLower.${overview.subscription.billingPeriod}`),
                  })
                : currentName
            }
            periodEnd={overview.subscription.currentPeriodEnd}
            offline={offline}
            onPay={openRenewal}
            payDisabledReasonId={paymentDisabledId}
          />
        )}

        <MyPlan
          overview={overview}
          headingRef={myPlanRef}
          offline={offline}
          canceling={canceling}
          onCancelScheduled={() => void handleCancelScheduled()}
          showMethod={billing}
          paymentDisabledId={paymentDisabledId}
        />

        {billing && !pendingOnTop && pendingCard}

        {billing && (
          // §19.11: "Dados de cobrança | Cartão salvo" lado a lado ≥ 1024; sozinho, "Dados de
          // cobrança" ocupa a largura toda (A-3)
          <div className={showSavedCard ? "grid grid-cols-1 gap-5 lg:grid-cols-2" : "grid grid-cols-1 gap-5"}>
            <BillingProfileCard offline={offline} />
            {showSavedCard && <SavedCardPanel offline={offline} />}
          </div>
        )}

        <section aria-labelledby="plano-escolha" className="flex flex-col gap-3">
          <h2 id="plano-escolha" className="text-title text-text">
            {canManage ? t("plano:page.choose") : t("plano:page.plans")}
          </h2>
          <BillingPeriodToggle value={period} onChange={setPeriod} maxDiscountPercent={maxDiscountPercent(overview.plans)} />
          {!canManage && (
            <Notice variant="info" icon={Info}>
              {t("plano:page.ownerOnly")}
            </Notice>
          )}
          {canManage && companyBlocked && (
            <Notice id="plano-bloqueado" variant="danger" icon={Lock} role={null}>
              {t("pagamento:blocked.gridNotice")}
            </Notice>
          )}
          <ul
            aria-label={t("plano:page.gridLabel")}
            className="grid grid-cols-1 gap-3 lg:grid-cols-4"
          >
            {[...overview.plans]
              .sort((a, b) => a.order - b.order)
              .map((plan) => (
                <li key={plan.code}>
                  <PlanCard
                    plan={plan}
                    period={period}
                    subscription={overview.subscription}
                    catalog={overview.plans}
                    canManage={canManage}
                    offline={offline}
                    onSelect={openChange}
                    lockedReasonId={canManage && companyBlocked ? "plano-bloqueado" : undefined}
                    chargeLockedReasonId={paymentDisabledId ?? undefined}
                  />
                </li>
              ))}
          </ul>
        </section>

        {canManage && (
          <PaymentsSection
            plans={overview.plans}
            timeZone={timeZone}
            onPay={openPay}
            offline={offline}
            payDisabledReasonId={paymentDisabledId}
          />
        )}

        {canManage && <PlanHistory overview={overview} timeZone={timeZone} />}
      </div>

      <PlanChangeModal
        open={modalOpen}
        onOpenChange={changeModalOpen}
        target={target}
        overview={overview}
        timeZone={timeZone}
        onDone={focusMyPlan}
        payment={payment}
        renewal={renewal}
        companyBlocked={companyBlocked}
        welcome={welcome}
      />
    </>
  );
};

// ---------------------------------------------------------------------------------------------
// Seu plano
// ---------------------------------------------------------------------------------------------

interface MyPlanProps {
  overview: PlanOverview;
  headingRef: RefObject<HTMLHeadingElement>;
  offline: boolean;
  canceling: boolean;
  onCancelScheduled: () => void;
  /** 005 (👑, pagamento real): linha "Renovação por PIX" + "Alterar" */
  showMethod?: boolean;
  /** Pagamento desligado: "Alterar" aponta para o aviso por este id */
  paymentDisabledId?: string | null;
}

const planNameOf = (overview: PlanOverview, code: PlanCode, fallback: string): string =>
  overview.plans.find((plan) => plan.code === code)?.name ?? fallback;

const MyPlan = ({
  overview,
  headingRef,
  offline,
  canceling,
  onCancelScheduled,
  showMethod = false,
  paymentDisabledId = null,
}: MyPlanProps) => {
  const { t } = useTranslation();
  const { subscription, usage, limits, canManage } = overview;
  const current = overview.plans.find((plan) => plan.code === subscription.plan) ?? null;
  const currentName = current?.name ?? t(`plano:names.${subscription.plan}`);
  const scheduled = subscription.scheduledChange;
  const period = subscription.billingPeriod;
  const end = subscription.currentPeriodEnd;

  const billing =
    !period || !current
      ? t("plano:page.noCharge")
      : period === "yearly"
        ? t("plano:page.billingYearly", { price: formatCents(current.yearlyCents) })
        : t("plano:page.billingMonthly", { price: formatCents(current.monthlyCents) });
  const validity = !end
    ? t("plano:page.noExpiry")
    : subscription.blocked
      ? t("pagamento:page.renewalOverdue", { date: formatYmdNumeric(end) })
      : scheduled
      ? t("plano:page.validUntil", { date: formatYmdNumeric(end) })
      : t("plano:page.renewsOn", { date: formatYmdNumeric(end) });

  const scheduledSamePlan = scheduled?.plan === subscription.plan;
  const scheduledLabel = scheduled
    ? scheduledSamePlan && scheduled.billingPeriod
      ? t("plano:planWithPeriod", {
          plan: currentName,
          period: t(`plano:periodsLower.${scheduled.billingPeriod}`),
        })
      : planNameOf(overview, scheduled.plan, t(`plano:names.${scheduled.plan}`))
    : "";

  return (
    <section aria-labelledby="plano-atual" className={SECTION}>
      <div className="grid gap-4 lg:grid-cols-2 lg:gap-6">
        <div className="flex flex-col gap-1.5">
          <h2
            ref={headingRef}
            id="plano-atual"
            tabIndex={-1}
            className="text-caption font-bold tracking-wide text-muted uppercase"
          >
            {canManage ? t("plano:page.myPlan") : t("plano:page.companyPlan")}
          </h2>
          <p className="text-title text-text">{currentName}</p>
          <p className="text-body-sm text-muted tabular-nums">{billing}</p>
          <p className="flex items-center gap-1.5 text-body-sm text-text tabular-nums">
            <Calendar aria-hidden="true" className="size-4 shrink-0 text-muted" />
            {validity}
          </p>
        </div>
        <div className="flex flex-col gap-3.5">
          <PlanUsage kind="members" used={usage.members} reserved={usage.reservedSeats} limit={limits.maxMembers} />
          {limits.maxTeams === 0 ? (
            <p className="flex items-center gap-1.5 text-body-sm text-text">
              <Ban aria-hidden="true" className="size-4 shrink-0 text-muted" />
              {t("plano:page.noTeamsInPlan")}
            </p>
          ) : (
            <PlanUsage kind="teams" used={usage.teams} limit={limits.maxTeams} />
          )}
          {/* Adendo de cargos: mesma ordem dos cartões (colaboradores, equipes, cargos) */}
          {limits.maxPositions !== undefined && (
            <PlanUsage kind="positions" used={usage.positions ?? 0} limit={limits.maxPositions} />
          )}
        </div>
      </div>

      {showMethod && subscription.plan !== "free" && subscription.paymentMethod && (
        <RenewalMethod
          method={subscription.paymentMethod}
          card={subscription.card}
          overview={overview}
          offline={offline}
          disabledReasonId={paymentDisabledId}
        />
      )}

      {scheduled && (
        <div className="mt-4 flex items-start gap-2.5 rounded-control bg-warning-soft px-3.5 py-3 text-body-sm text-text">
          <CalendarClock aria-hidden="true" className="mt-0.5 size-5 shrink-0 text-warning" />
          <div className="flex min-w-0 flex-1 flex-col gap-2">
            <p>
              <strong className="font-bold">
                {t("plano:page.scheduledTitle", { plan: scheduledLabel, date: formatYmdNumeric(scheduled.effectiveAt) })}
              </strong>{" "}
              {scheduledSamePlan
                ? t("plano:page.scheduledPeriodText", { current: currentName })
                : t("plano:page.scheduledText", { current: currentName, plan: scheduledLabel })}
            </p>
            {canManage && (
              <div className="flex flex-col items-start gap-1">
                <Button
                  variant="secondary"
                  size="sm"
                  loading={canceling}
                  loadingText={t("plano:page.canceling")}
                  aria-disabled={offline || undefined}
                  aria-describedby={offline ? "plano-cancelar-offline" : undefined}
                  onClick={onCancelScheduled}
                  icon={<Undo2 aria-hidden="true" className="size-4" />}
                >
                  {t("plano:page.cancelScheduled")}
                </Button>
                {offline && (
                  <p id="plano-cancelar-offline" className="text-caption text-muted">
                    {t("comum:availableOnline")}
                  </p>
                )}
              </div>
            )}
          </div>
        </div>
      )}
    </section>
  );
};

// ---------------------------------------------------------------------------------------------
// Histórico
// ---------------------------------------------------------------------------------------------

const PlanHistory = ({ overview, timeZone }: { overview: PlanOverview; timeZone: string }) => {
  const { t } = useTranslation();
  const { history, historyLoading, historyError, loadHistory } = usePlan();
  const [open, setOpen] = useState(false);
  const listId = useId();

  // Aberto sem dados (primeira abertura ou depois de uma troca): carrega
  useEffect(() => {
    if (open && history === null && !historyLoading && !historyError) void loadHistory();
  }, [open, history, historyLoading, historyError, loadHistory]);

  const nameOf = (code: PlanCode): string => planNameOf(overview, code, t(`plano:names.${code}`));
  const withPeriod = (code: PlanCode, period: BillingPeriod | null): string =>
    period ? t("plano:planWithPeriod", { plan: nameOf(code), period: t(`plano:periodsLower.${period}`) }) : nameOf(code);

  const titleOf = (item: PlanChangeInfo): string => {
    const to = withPeriod(item.toPlan, item.toBillingPeriod);
    const from = item.fromPlan ? withPeriod(item.fromPlan, item.fromBillingPeriod) : "";
    switch (item.kind) {
      case "initial":
        return t("plano:history.kinds.initial", { to });
      case "upgrade":
        return t("plano:history.kinds.upgrade", { from: item.fromPlan ? nameOf(item.fromPlan) : from, to });
      case "periodChange":
        return t("plano:history.kinds.periodChange", {
          plan: nameOf(item.toPlan),
          fromPeriod: item.fromBillingPeriod ? t(`plano:periodsLower.${item.fromBillingPeriod}`) : "",
          toPeriod: item.toBillingPeriod ? t(`plano:periodsLower.${item.toBillingPeriod}`) : "",
        });
      case "downgradeScheduled":
        return t("plano:history.kinds.downgradeScheduled", { to });
      case "downgradeCanceled":
        return t("plano:history.kinds.downgradeCanceled", { to });
      case "downgradeApplied":
        return t("plano:history.kinds.downgradeApplied", { to });
      default:
        return t("plano:history.kinds.renewal", { to });
    }
  };

  return (
    <section className="rounded-card border border-separator bg-surface shadow-sm">
      <h2 className="m-0">
        <button
          type="button"
          aria-expanded={open}
          aria-controls={listId}
          onClick={() => setOpen((value) => !value)}
          className="flex min-h-14 w-full items-center gap-3 rounded-card px-4 text-left text-title-sm text-text hover:bg-surface-2 active:bg-pressed"
        >
          <History aria-hidden="true" className="size-5 shrink-0 text-muted" />
          <span className="flex-1">{t("plano:history.title")}</span>
          <ChevronDown
            aria-hidden="true"
            className={cn("size-5 shrink-0 text-muted transition-transform motion-reduce:transition-none", open && "rotate-180")}
          />
        </button>
      </h2>
      <div id={listId} hidden={!open} className="border-t border-separator px-4 pb-2">
        {open &&
          (historyLoading && history === null ? (
            <LoadingState lines={3} label={t("plano:history.loading")} />
          ) : historyError && history === null ? (
            <ErrorState message={historyError} onRetry={() => void loadHistory()} retrying={historyLoading} className="py-4" />
          ) : history && history.length === 0 ? (
            <p className="py-4 text-body-sm text-muted">{t("plano:history.empty")}</p>
          ) : (
            <ul aria-label={t("plano:history.listLabel")} className="divide-y divide-separator">
              {(history ?? []).map((item, index) => {
                const badge = PAYMENT_BADGE[item.paymentResult];
                const BadgeIcon = badge.icon;
                return (
                  <li key={`${item.createdAt}-${index}`} className="flex min-h-16 flex-wrap items-center gap-x-3 gap-y-1 py-2.5">
                    <span className="flex min-w-0 flex-1 flex-col gap-0.5">
                      <span className="text-body font-[650] break-words text-text">{titleOf(item)}</span>
                      <span className="text-caption text-muted">
                        {t(
                          item.kind === "downgradeScheduled" && item.effectiveAt
                            ? "plano:history.metaEffective"
                            : "plano:history.meta",
                          {
                            date: formatYmdNumeric(toYmdInZone(item.createdAt, timeZone)),
                            who: item.changedBy ?? t("plano:history.automatic"),
                            effective: item.effectiveAt ? formatYmdNumeric(item.effectiveAt) : "",
                          },
                        )}
                      </span>
                    </span>
                    <span className="flex items-center gap-2 text-body-sm text-text tabular-nums">
                      {item.amountCents > 0 && <span>{formatCents(item.amountCents)}</span>}
                      <span className={cn("inline-flex h-6 items-center gap-1 rounded-sm px-2 text-caption font-semibold", badge.className)}>
                        <BadgeIcon aria-hidden="true" className="size-3.5" />
                        {t(`plano:history.payment.${item.paymentResult}`)}
                      </span>
                    </span>
                  </li>
                );
              })}
            </ul>
          ))}
      </div>
    </section>
  );
};

// ---------------------------------------------------------------------------------------------
// Offline
// ---------------------------------------------------------------------------------------------

const OfflinePlan = ({ onRetry, retrying }: { onRetry: () => void; retrying: boolean }) => {
  const { t } = useTranslation();
  return (
    <div className="flex flex-col items-center gap-3 px-4 py-8 text-center">
      <span className="grid size-[72px] place-items-center rounded-full bg-offline-soft text-offline">
        <CloudOff aria-hidden="true" className="size-10" strokeWidth={1.75} />
      </span>
      <h2 className="text-title-sm text-text">{t("plano:page.offlineTitle")}</h2>
      <p className="max-w-prose text-body-sm text-muted">{t("plano:page.offlineText")}</p>
      <Button
        variant="secondary"
        className="mt-1"
        loading={retrying}
        onClick={onRetry}
        icon={<RefreshCw aria-hidden="true" className="size-5" />}
      >
        {t("comum:retry")}
      </Button>
    </div>
  );
};

/**
 * `BillingProvider` registrado aqui (e no passo 5 do cadastro), não em `main.tsx`: o contexto e os
 * services de cobrança/pagamento ficam nos chunks de pagamento, fora do precache — só esta tela e o
 * `StepPayment` os usam e nada carrega ao montar (`vite.config.ts`, `PAYMENT_MODULES`).
 */
const PlanPageWithBilling = () => (
  <BillingProvider>
    <PlanPage />
  </BillingProvider>
);

export default PlanPageWithBilling;
