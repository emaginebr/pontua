import { useEffect } from "react";
import { Link } from "react-router-dom";
import { useTranslation } from "react-i18next";
import {
  BriefcaseBusiness,
  CalendarClock,
  ChevronRight,
  CreditCard,
  Flag,
  MapPin,
  Settings,
  UserPlus,
  Users,
  UsersRound,
} from "lucide-react";
import type { LucideIcon } from "lucide-react";
import { buttonClasses } from "../components/buttonStyles";
import { Notice } from "../components/Notice";
import { OverLimitBanner } from "../components/OverLimitBanner";
import { PageHeader } from "../components/PageHeader";
import { PlanIntentNoticeSlot } from "../components/PlanIntentNoticeSlot";
import { StaleDataNotice } from "../components/StaleDataNotice";
import { useCompany } from "../hooks/useCompany";
import { useConnectivity } from "../hooks/useConnectivity";
import { usePlan } from "../hooks/usePlan";
import { useRole } from "../hooks/useRole";
import { formatYmdDayMonth, formatYmdNumeric } from "../utils/dateTime";
import { paths } from "../routes/paths";
import { formatCents, isCompanyBlocked, planOf } from "../utils/plan";
import { findBrazilTimeZone } from "../utils/timeZones";

interface Shortcut {
  key: "positions" | "invitations" | "members" | "teams" | "holidays" | "regions" | "plan" | "settings";
  to: string;
  icon: LucideIcon;
  /** `owner` = só responsável; `supervisor` = responsável ou gerente de equipe; `all` = todo membro */
  role: "owner" | "supervisor" | "all";
}

const SHORTCUTS: Shortcut[] = [
  { key: "positions", to: paths.positions(), icon: BriefcaseBusiness, role: "owner" },
  { key: "invitations", to: paths.invitations(), icon: UserPlus, role: "owner" },
  { key: "members", to: paths.members(), icon: Users, role: "supervisor" },
  { key: "teams", to: paths.teams(), icon: UsersRound, role: "supervisor" },
  // Feature 014 (components.md §24.2): feriados e regiões, só o responsável
  { key: "holidays", to: paths.holidays(), icon: Flag, role: "owner" },
  { key: "regions", to: paths.regions(), icon: MapPin, role: "owner" },
  // Feature 004: entre "Convites" (ou "Equipes") e "Configurações", para todos
  { key: "plan", to: paths.plan(), icon: CreditCard, role: "all" },
  { key: "settings", to: paths.settings(), icon: Settings, role: "owner" },
];

/**
 * Hub "Empresa" (`/company`; US3, FR-011): informações para todos e atalhos de configuração só
 * para quem pode usá-los (cargos, convites e configurações: responsável; membros e equipes: também
 * gerente de equipe — feature 003). Feature 004: item "Plano" para todos e, para o responsável,
 * o aviso de limite excedido (`OverLimitBanner`).
 */
const CompanyPage = () => {
  const { t } = useTranslation();
  const { activeCompany, me, stale, fetchedAt } = useCompany();
  const { isOwner, canSupervise, role } = useRole();
  const { isOnline } = useConnectivity();
  const { overview, loadOverview } = usePlan();
  const plan = planOf(activeCompany);
  // Feature 005 (US2): renovação a vencer — só o responsável de plano pago consulta o plano
  const paidOwner = isOwner && Boolean(plan?.billingPeriod);

  useEffect(() => {
    if (paidOwner && isOnline) void loadOverview();
  }, [paidOwner, isOnline, loadOverview]);

  if (!activeCompany) return null;

  const zone = findBrazilTimeZone(activeCompany.timeZone);
  const renewal = paidOwner && overview && overview.paymentMode !== "simulated" ? overview.pendingPayment : null;
  const upcomingRenewal = renewal && renewal.kind === "renewal" && renewal.status === "pending" ? renewal : null;
  const shortcuts = SHORTCUTS.filter((item) =>
    item.role === "all" ? true : item.role === "owner" ? isOwner : canSupervise,
  );

  const planText = (): string => {
    if (!plan) return "";
    if (isCompanyBlocked(activeCompany)) {
      // "Equipe · mensal · pagamento vencido" (REVIEW T044, A-10)
      const name = plan.billingPeriod
        ? t("empresa:hub.shortcuts.plan.withPeriod", { plan: plan.name, period: t(`plano:periodsLower.${plan.billingPeriod}`) })
        : plan.name;
      return t("empresa:hub.shortcuts.plan.blocked", { plan: name });
    }
    if (!plan.scheduledChange) {
      // "Equipe · anual"; Grátis ou cache antigo sem `billingPeriod`: só o nome
      return plan.billingPeriod
        ? t("empresa:hub.shortcuts.plan.withPeriod", {
            plan: plan.name,
            period: t(`plano:periodsLower.${plan.billingPeriod}`),
          })
        : plan.name;
    }
    return t("empresa:hub.shortcuts.plan.scheduled", {
      plan: plan.name,
      target: t(`plano:names.${plan.scheduledChange.plan}`),
      date: formatYmdNumeric(plan.scheduledChange.effectiveAt),
    });
  };

  const shortcutText = (key: Shortcut["key"]): string =>
    key === "plan" ? planText() : t(`empresa:hub.shortcuts.${key}.text`);

  const info: Array<{ key: string; label: string; value: string }> = [
    { key: "owner", label: t("empresa:hub.owner"), value: activeCompany.owner.name },
    {
      key: "document",
      label: t("empresa:hub.document"),
      value: activeCompany.document ?? t("empresa:hub.noDocument"),
    },
    {
      key: "timeZone",
      label: t("empresa:hub.timeZone"),
      value: zone ? t(`empresa:timeZones.${zone.key}.label`) : activeCompany.timeZone,
    },
    {
      key: "retro",
      label: t("empresa:hub.manualRetro"),
      value: t("empresa:hub.days", { count: activeCompany.manualRetroDays }),
    },
    { key: "role", label: t("empresa:hub.myRole"), value: t(`comum:roles.${role}`) },
    { key: "position", label: t("empresa:hub.myPosition"), value: me?.position?.name ?? t("empresa:hub.noPosition") },
  ];

  return (
    <>
      {/* Feature 006 (§16.6): acima do `PageHeader`, antes do `OverLimitBanner` */}
      <PlanIntentNoticeSlot />
      <PageHeader title={t("empresa:title")} subtitle={activeCompany.name} />
      <StaleDataNotice stale={stale} fetchedAt={fetchedAt} timeZone={activeCompany.timeZone} className="mb-4" />
      {isOwner && plan?.overLimit && <OverLimitBanner plan={plan} className="mb-4" />}
      {upcomingRenewal && (
        <Notice variant="info" icon={CalendarClock} role={null} className="mb-4 flex-wrap items-center">
          <div className="flex flex-wrap items-center gap-x-3 gap-y-2">
            <span className="flex-1 tabular-nums">
              {t(upcomingRenewal.method === "creditCard" ? "empresa:renewal.dueCard" : "empresa:renewal.due", {
                value: formatCents(upcomingRenewal.amountCents),
                date: formatYmdDayMonth(upcomingRenewal.dueDate),
              })}
            </span>
            {upcomingRenewal.method !== "creditCard" && (
              <Link
                to={paths.planPay()}
                aria-label={t("empresa:renewal.payLabel", { value: formatCents(upcomingRenewal.amountCents) })}
                className={buttonClasses({ variant: "secondary", size: "sm" })}
              >
                {t("empresa:renewal.pay")}
              </Link>
            )}
          </div>
        </Notice>
      )}
      <div className="grid gap-4 lg:grid-cols-2 lg:items-start lg:gap-6">
        {shortcuts.length > 0 && (
          <section aria-labelledby="empresa-atalhos">
            <h2 id="empresa-atalhos" className="mb-2 text-title-sm text-text">
              {t("empresa:hub.manage")}
            </h2>
            <ul className="divide-y divide-separator overflow-hidden rounded-card border border-separator bg-surface shadow-sm">
              {shortcuts.map(({ key, to, icon: Icon }) => (
                <li key={key}>
                  <Link to={to} className="flex min-h-16 items-center gap-3 px-4 py-2.5 text-text hover:bg-surface-2 active:bg-pressed">
                    <span className="grid size-10 shrink-0 place-items-center rounded-[12px] bg-primary-soft text-primary">
                      <Icon aria-hidden="true" className="size-5" />
                    </span>
                    <span className="flex min-w-0 flex-1 flex-col">
                      <span className="text-title-sm">{t(`empresa:hub.shortcuts.${key}.title`)}</span>
                      <span className="text-body-sm text-muted">{shortcutText(key)}</span>
                    </span>
                    <ChevronRight aria-hidden="true" className="size-5 shrink-0 text-muted" />
                  </Link>
                </li>
              ))}
            </ul>
          </section>
        )}
        <section aria-labelledby="empresa-info">
          <h2 id="empresa-info" className="mb-2 text-title-sm text-text">
            {t("empresa:hub.info")}
          </h2>
          <dl className="divide-y divide-separator rounded-card border border-separator bg-surface px-4 shadow-sm">
            {info.map((item) => (
              <div key={item.key} className="flex flex-col gap-0.5 py-3">
                <dt className="text-caption text-muted">{item.label}</dt>
                <dd className="text-body text-text">{item.value}</dd>
              </div>
            ))}
          </dl>
        </section>
      </div>
    </>
  );
};

export default CompanyPage;
