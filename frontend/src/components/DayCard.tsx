import { useId, useState } from "react";
import type { ReactNode } from "react";
import { Link } from "react-router-dom";
import { useTranslation } from "react-i18next";
import {
  Ban,
  CalendarCheck,
  CalendarX,
  ChevronDown,
  CircleCheck,
  CircleX,
  Clock,
  CloudOff,
  Flag,
  Hourglass,
  PenLine,
  Plus,
  Trash2,
  TriangleAlert,
  Undo2,
} from "lucide-react";
import type { LucideIcon } from "lucide-react";
import { useIsDesktop } from "../hooks/useMediaQuery";
import type { DayJustification } from "../types/justification";
import type { DayRecord, PunchInfo } from "../types/punch";
import { cn } from "../utils/cn";
import { formatDateTimeShortInZone, formatYmdShort } from "../utils/dateTime";
import {
  actionPunchOf,
  buildDayRows,
  dayIssueFlags,
  daysOffLabel,
  effectivePunchOf,
  isNoPunchDay,
  isStruckPunch,
} from "../utils/dayRows";
import type { DayRow } from "../utils/dayRows";
import { JUSTIFICATION_ICON, canJustifyDay, formatJustificationRange } from "../utils/justification";
import { punchBadgeSpecs } from "../utils/punchBadges";
import { Button } from "./Button";
import { CorrectionPair } from "./CorrectionPair";
import { DaySituationBadge } from "./DaySituationBadge";
import { HoursBalance, WorkedOfExpected } from "./HoursBalance";
import { PunchBadge } from "./PunchBadge";

/**
 * Ficha de horário da variante compacta (components.md §3.3a): com ela, a tela renderiza o mesmo
 * gatilho de sempre com `className`, conteúdo `children` (horário + selo) e o nome acessível a
 * partir de `label` ("Entrada, previsto 08:00, marcado às 08:02").
 */
export interface PunchChip {
  label: string;
  className: string;
  children: ReactNode;
}

export interface DayCardProps {
  day: DayRecord;
  /** Hoje no fuso da empresa */
  today: string;
  timeZone: string;
  /** "Incluir marcação" no rodapé (só quando a data está dentro do limite) */
  onInclude?: (date: string) => void;
  /** Ações indisponíveis (sem conexão) */
  actionsDisabled?: boolean;
  /**
   * Ação de uma marcação (menu "Mais ações" ou link de detalhe); `name` = nome da linha ("Saída",
   * "Extra"). Na variante compacta (§3.3a) vem `chip`: a ficha inteira vira o gatilho.
   */
  renderPunchAction?: (punch: PunchInfo, name: string, chip?: PunchChip) => ReactNode;
  /**
   * Análise de uma marcação **pendente** (feature 003, components.md §12.12): renderizado abaixo
   * da marcação (ou do pedido de correção), em largura total; a linha ganha fundo `warning-soft`.
   */
  renderReview?: (punch: PunchInfo, name: string) => ReactNode;
  /** Abre (ou não) o cartão no celular; padrão: hoje, com pendência ou dia útil sem marcação */
  defaultExpanded?: boolean;
  /**
   * "Justificar" (feature 012, components.md §22.3c) em dia de trabalho sem justificativa ativa; a
   * tela só passa quando o dia está na janela dela (ex.: data de entrada, empresa não bloqueada).
   */
  onJustify?: (date: string) => void;
  /** "Justificar" também em dia futuro (responsável, spec US1 cenário 4); padrão: só até hoje */
  justifyFuture?: boolean;
  /** "Cancelar pedido" no pedido `pending` feito por quem está vendo (`viewerMemberId`) */
  onCancelJustification?: (justification: DayJustification) => void;
  /** "Remover justificativa" (`pending`/`approved`) — responsável que supervisiona o membro */
  onRemoveJustification?: (justification: DayJustification) => void;
  /** `memberId` de quem está vendo: "você" nas linhas e quem pode cancelar o pedido */
  viewerMemberId?: number;
  /** Link "Abrir Aprovações" no bloco do pedido pendente (vista do responsável) */
  approvalsHref?: string;
}

const dotClass = (punch: PunchInfo | null): string => {
  switch (punch?.status) {
    case "valid":
    case "approved":
      return "border-success bg-success";
    case "pending":
      return "border-warning bg-warning-solid";
    case "rejected":
      return "border-danger bg-danger";
    case "cancelled":
    case "superseded":
      return "border-neutral bg-neutral-soft";
    default:
      return "border-border bg-surface";
  }
};

type TagTone = "danger" | "warning" | "primary" | "success" | "neutral";

const Tag = ({ icon, tone, children }: { icon?: ReactNode; tone: TagTone; children: ReactNode }) => (
  <span
    className={cn(
      "inline-flex h-6 items-center gap-1 self-start rounded-sm px-2 text-caption font-semibold whitespace-nowrap",
      tone === "danger" && "bg-danger-soft text-danger",
      tone === "warning" && "bg-warning-soft text-warning",
      tone === "primary" && "bg-primary-soft text-primary",
      tone === "success" && "bg-success-soft text-success",
      tone === "neutral" && "bg-neutral-soft text-neutral",
    )}
  >
    {icon}
    {children}
  </span>
);

/**
 * Etiqueta "Feriado · {nome}" (feature 014, components.md §24.8): tom `success` com `Flag`; quebra
 * linha em nomes longos (não trunca), por isso não usa a `Tag` de altura fixa.
 */
export const HolidayTag = ({ name }: { name: string }) => {
  const { t } = useTranslation();
  return (
    <span className="inline-flex min-h-6 items-start gap-1 self-start rounded-sm bg-success-soft px-2 py-0.5 text-caption font-semibold text-success">
      <Flag aria-hidden="true" className="mt-px size-3.5 shrink-0" />
      <span className="min-w-0 [overflow-wrap:anywhere]">{t("historico:day.holiday", { name })}</span>
    </span>
  );
};

/** Até quantas linhas o corpo vira uma faixa de fichas (components.md §3.3a). */
const COMPACT_MAX_ROWS = 4;

/** Selo de canto da ficha: um por ficha, na prioridade pendente > recusada > cancelada/substituída > manual > offline > extra. */
const chipCorner = (punch: PunchInfo, extra: boolean): { icon: LucideIcon; tone: string } | null => {
  if (punch.status === "pending") return { icon: Hourglass, tone: "text-warning" };
  if (punch.status === "rejected") return { icon: CircleX, tone: "text-danger" };
  if (punch.status === "cancelled") return { icon: Ban, tone: "text-neutral" };
  if (punch.status === "superseded") return { icon: Undo2, tone: "text-neutral" };
  if (punch.kind === "manual") return { icon: PenLine, tone: "text-primary" };
  if (punch.kind === "offline") return { icon: CloudOff, tone: "text-offline" };
  if (extra) return { icon: Plus, tone: "text-neutral" };
  return null;
};

const CHIP_BASE =
  "relative flex w-full min-h-touch items-center justify-center rounded-control border text-[1.0625rem] " +
  "tabular-nums whitespace-nowrap";

/** Ficha que é o gatilho da ação (≥ 44 px; foco com anel; pressionada). */
const CHIP_INTERACTIVE =
  "cursor-pointer no-underline focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-focus " +
  "focus-visible:ring-offset-2 active:bg-pressed";

/**
 * Dia do histórico (components.md §3.3, mockup history.html): cabeçalho com data, horas e saldo
 * (expande/recolhe no celular, sempre aberto ≥ 1024 px), períodos previstos com a marcação de cada
 * um, extras, pedidos de correção com a original **lado a lado**, e "Incluir marcação".
 */
export const DayCard = ({
  day,
  today,
  timeZone,
  onInclude,
  actionsDisabled = false,
  renderPunchAction,
  renderReview,
  defaultExpanded,
  onJustify,
  justifyFuture = false,
  onCancelJustification,
  onRemoveJustification,
  viewerMemberId,
  approvalsHref,
}: DayCardProps) => {
  const { t } = useTranslation();
  const isDesktop = useIsDesktop();
  const bodyId = useId();
  const isToday = day.date === today;
  // Feature 003: dia em que o cargo não registra ponto — selo e sem "Incluir marcação"
  const noPunchDay = isNoPunchDay(day);
  // Feature 011 (R-06): "Sem marcação"/"Incompleto" vêm de `day.issue` (regra única do servidor);
  // o cálculo local só vale para dado antigo do cache, sem o campo (`issue` ausente).
  const { missing, incomplete } = dayIssueFlags(day, today);
  const pendingCount = day.punches.filter((punch) => punch.status === "pending").length;
  // Feature 012: a ativa (`pending`/`approved`) ou a última recusada; `cancelled` não aparece
  const dayJustification =
    day.justification && day.justification.status !== "cancelled" ? day.justification : null;
  const requestPending = dayJustification?.status === "pending";
  // < 1024 px: abertos por padrão só hoje, dias com pendência e dias úteis sem marcação (I-09)
  const [expanded, setExpanded] = useState(
    () => defaultExpanded ?? (isToday || pendingCount > 0 || missing || requestPending),
  );
  const open = isDesktop || expanded;
  const rows = buildDayRows(day);
  const dateLabel = formatYmdShort(day.date);

  const rowName = (row: DayRow): string => row.name ?? t("ponto:extra");

  const reviewLine = (punch: PunchInfo): string | null => {
    if (!punch.review || (punch.status !== "approved" && punch.status !== "rejected")) return null;
    const { date, time } = formatDateTimeShortInZone(punch.review.at, timeZone);
    const base = t("historico:day.reviewed", { by: punch.review.by, date, time });
    return punch.review.note ? `${base} · ${t("historico:day.reviewNote", { note: punch.review.note })}` : base;
  };

  const justification = (punch: PunchInfo) =>
    punch.justification ? (
      <p className="mt-1.5 rounded-sm bg-surface-2 px-2.5 py-2 text-body-sm text-text">
        <span className="sr-only">{t("historico:day.justification")}: </span>“{punch.justification}”
      </p>
    ) : null;

  const reviewText = (punch: PunchInfo) => {
    const text = reviewLine(punch);
    return text ? <span className="mt-1 block text-caption text-muted">{text}</span> : null;
  };

  // --- Variante compacta (components.md §3.3a): até 4 horários numa linha, só os horários ---
  const compact =
    rows.length >= 1 &&
    rows.length <= COMPACT_MAX_ROWS &&
    rows.every(
      (row) =>
        row.corrections.length === 0 &&
        !(renderReview !== undefined && row.punch?.status === "pending") &&
        (renderPunchAction !== undefined || !row.punch || (!row.punch.justification && !reviewLine(row.punch))),
    );

  const chipLabel = (row: DayRow, punch: PunchInfo | null): string => {
    const parts = [rowName(row)];
    if (row.expectedTime) parts.push(t("ponto:today.expected", { time: row.expectedTime }));
    if (!punch) {
      parts.push(t("historico:day.chip.notPunched"));
      return parts.join(", ");
    }
    parts.push(t("historico:day.chip.punchedAt", { time: punch.localTime }));
    punchBadgeSpecs(punch, null, !row.isPeriod).forEach((spec) => parts.push(t(`ponto:badges.${spec.key}`)));
    if (punch.pendingReason === "outsideWorkday") parts.push(t("ponto:today.outsideWorkday"));
    return parts.join(", ");
  };

  const renderChip = (row: DayRow) => {
    const punch = effectivePunchOf(row);
    const label = chipLabel(row, punch);
    const extra = punch !== null && punchBadgeSpecs(punch, null, !row.isPeriod).some((spec) => spec.key === "extra");
    const corner = punch ? chipCorner(punch, extra) : null;
    const pending = punch?.status === "pending";
    const struck = punch !== null && isStruckPunch(punch);
    const className = cn(
      CHIP_BASE,
      !punch
        ? "border-dashed border-border bg-transparent"
        : pending
          ? "border-warning bg-warning-soft"
          : "border-separator bg-surface",
    );
    const CornerIcon = corner?.icon;
    const children = (
      <>
        <span
          aria-hidden="true"
          className={cn(
            !punch ? "font-medium text-subtle" : "font-bold",
            punch && (struck ? "text-muted line-through" : "text-text"),
          )}
        >
          {punch ? punch.localTime : (row.expectedTime ?? "—")}
        </span>
        {corner && CornerIcon && (
          <span
            aria-hidden="true"
            className={cn(
              "absolute -top-1.5 -right-1.5 grid size-4 place-items-center rounded-full bg-surface ring-1 ring-current",
              corner.tone,
            )}
          >
            <CornerIcon className="size-3" />
          </span>
        )}
      </>
    );
    const actionPunch = actionPunchOf(row);
    if (renderPunchAction && actionPunch) {
      return renderPunchAction(actionPunch, rowName(row), {
        label,
        className: cn(className, CHIP_INTERACTIVE, !pending && "hover:bg-surface-2"),
        children,
      });
    }
    return (
      <span className={className}>
        {children}
        <span className="sr-only">{label}</span>
      </span>
    );
  };

  // --- Feature 012: justificativa do dia (components.md §22.3) ---
  const typeLabel = dayJustification ? t(`justificativa:types.${dayJustification.type}`) : "";
  // Feature 013: parte do dia, "08:00–12:00 (4 h)"; nulo = dia inteiro
  const partialRange = dayJustification ? formatJustificationRange(dayJustification) : null;

  const statusTag = (item: DayJustification) => {
    if (item.status === "pending")
      return (
        <Tag tone="warning" icon={<Hourglass aria-hidden="true" className="size-3.5" />}>
          {t("justificativa:status.pending")}
        </Tag>
      );
    if (item.status === "approved")
      return (
        <Tag tone="success" icon={<CircleCheck aria-hidden="true" className="size-3.5" />}>
          {t("justificativa:status.approved")}
        </Tag>
      );
    return (
      <Tag tone="danger" icon={<CircleX aria-hidden="true" className="size-3.5" />}>
        {t("justificativa:status.rejected")}
      </Tag>
    );
  };

  const justificationTags = dayJustification
    ? (() => {
        const TypeIcon = JUSTIFICATION_ICON[dayJustification.type];
        return (
          <span className="flex flex-wrap gap-1.5">
            <Tag
              tone={dayJustification.status === "rejected" ? "neutral" : "primary"}
              icon={<TypeIcon aria-hidden="true" className="size-3.5" />}
            >
              {typeLabel}
            </Tag>
            {partialRange && (
              <Tag tone="neutral" icon={<Clock aria-hidden="true" className="size-3.5" />}>
                <span className="tabular-nums">{partialRange}</span>
              </Tag>
            )}
            {statusTag(dayJustification)}
          </span>
        );
      })()
    : null;

  const createdLine = (item: DayJustification): string => {
    const { date, time } = formatDateTimeShortInZone(item.createdAt, timeZone);
    const mine = viewerMemberId !== undefined && item.createdBy.memberId === viewerMemberId;
    // Registro direto: aprovada sem decisão de outra pessoa (`reviewedBy` nulo ou o próprio autor)
    const direct =
      item.status === "approved" && (item.reviewedBy === null || item.reviewedBy.memberId === item.createdBy.memberId);
    if (!direct)
      return mine
        ? t("justificativa:requestedByYou", { date, time })
        : t("justificativa:requestedBy", { name: item.createdBy.name, date, time });
    return mine
      ? t("justificativa:registeredByYou", { date, time })
      : t("justificativa:registeredBy", { name: item.createdBy.name, date, time });
  };

  const decisionLine = (item: DayJustification): string | null => {
    if (!item.reviewedBy || !item.reviewedAt || item.reviewedBy.memberId === item.createdBy.memberId) return null;
    if (item.status !== "approved" && item.status !== "rejected") return null;
    const { date, time } = formatDateTimeShortInZone(item.reviewedAt, timeZone);
    const key = item.status === "approved" ? "justificativa:approvedBy" : "justificativa:rejectedBy";
    const base = t(key, { name: item.reviewedBy.name, date, time });
    return item.reviewNote ? `${base} · ${t("justificativa:reviewNote", { note: item.reviewNote })}` : base;
  };

  // Nome da região com a data: único por dia (axe `landmark-unique` com vários dias justificados)
  const justificationBlock = dayJustification
    ? (() => {
        const TypeIcon = JUSTIFICATION_ICON[dayJustification.type];
        const decision = decisionLine(dayJustification);
        return (
          <section
            aria-label={`${t("justificativa:blockLabel")} · ${dateLabel}`}
            className="mx-4 mt-3 flex gap-3 rounded-control bg-surface-2 p-3"
          >
            <span
              aria-hidden="true"
              className={cn(
                "flex size-9 shrink-0 items-center justify-center rounded-full bg-surface",
                dayJustification.status === "rejected" ? "text-neutral" : "text-primary",
              )}
            >
              <TypeIcon className="size-5" />
            </span>
            <div className="min-w-0 flex-1 text-body-sm">
              <p className="flex flex-wrap items-center gap-1.5">
                <span className="font-[650] text-text">{typeLabel}</span>
                {statusTag(dayJustification)}
              </p>
              {partialRange && (
                <p className="mt-1 flex items-center gap-1.5 text-body-sm font-[550] text-text">
                  <Clock aria-hidden="true" className="size-4 shrink-0 text-muted" />
                  <span className="tabular-nums">{partialRange}</span>
                </p>
              )}
              <p className="mt-1 text-caption text-muted">{createdLine(dayJustification)}</p>
              {dayJustification.note && (
                <p className="mt-1.5 rounded-sm bg-surface px-2.5 py-2 text-body-sm text-text">
                  <span className="sr-only">{t("justificativa:noteLabel")}: </span>“{dayJustification.note}”
                </p>
              )}
              {decision && <p className="mt-1 text-caption text-muted">{decision}</p>}
              {requestPending &&
                (approvalsHref ? (
                  <p className="mt-1 text-caption text-muted">
                    {t("justificativa:pendingHintManager")}{" "}
                    <Link
                      to={approvalsHref}
                      className="inline-flex min-h-touch items-center font-semibold text-primary"
                    >
                      {t("justificativa:openApprovals")}
                    </Link>
                  </p>
                ) : (
                  <p className="mt-1 text-caption text-muted">{t("justificativa:pendingHintMember")}</p>
                ))}
            </div>
          </section>
        );
      })()
    : null;

  // Rodapé: "Incluir marcação" · "Justificar" · ação destrutiva por último (§22.3c)
  const showInclude = onInclude !== undefined && !noPunchDay;
  const showJustify = onJustify !== undefined && canJustifyDay(day, today, justifyFuture);
  const showCancel =
    onCancelJustification !== undefined &&
    requestPending &&
    viewerMemberId !== undefined &&
    dayJustification?.createdBy.memberId === viewerMemberId;
  const showRemove =
    !showCancel &&
    onRemoveJustification !== undefined &&
    (dayJustification?.status === "pending" || dayJustification?.status === "approved");

  const header = (
    <>
      <span className="flex min-w-0 flex-col gap-1">
        <span className="flex flex-wrap items-center gap-1.5">
          <span
            className={cn(
              "text-[1.0625rem]",
              !day.isWorkDay && day.punches.length === 0 ? "font-semibold text-muted" : "font-bold",
            )}
          >
            {dateLabel}
          </span>
          {isToday && <Tag tone="primary">{t("historico:day.today")}</Tag>}
        </span>
        {day.holiday && <HolidayTag name={day.holiday.name} />}
        {justificationTags}
        {noPunchDay && <DaySituationBadge situation="noPunch" />}
        {missing && (
          <Tag tone="danger" icon={<CalendarX aria-hidden="true" className="size-3.5" />}>
            {t("historico:day.missing")}
          </Tag>
        )}
        {incomplete && (
          <Tag tone="warning" icon={<TriangleAlert aria-hidden="true" className="size-3.5" />}>
            {t("historico:day.incomplete")}
          </Tag>
        )}
        {pendingCount > 0 && (
          <Tag tone="warning" icon={<Hourglass aria-hidden="true" className="size-3.5" />}>
            {t("historico:day.pending", { count: pendingCount })}
          </Tag>
        )}
      </span>
      <span className="ml-auto flex flex-col items-end text-right text-body-sm">
        {day.isWorkDay || day.workedMinutes > 0 ? (
          <>
            <WorkedOfExpected worked={day.workedMinutes} expected={day.expectedMinutes} />
            {isToday ? (
              <span className="text-caption text-muted">{t("historico:day.inProgress")}</span>
            ) : (
              <HoursBalance minutes={day.balanceMinutes} />
            )}
          </>
        ) : noPunchDay ? null : (
          <span className="text-muted">{t("historico:day.dayOff")}</span>
        )}
      </span>
    </>
  );

  return (
    <article
      aria-label={dateLabel}
      className={cn(
        "overflow-hidden rounded-card border border-separator bg-surface shadow-sm",
        missing && "shadow-[inset_4px_0_0_var(--pt-danger)]",
      )}
    >
      <h2 className="text-body text-text">
        {isDesktop ? (
          <span className="flex min-h-14 items-center gap-2.5 py-2.5 pr-4 pl-4">{header}</span>
        ) : (
          <button
            type="button"
            aria-expanded={open}
            aria-controls={bodyId}
            onClick={() => setExpanded((value) => !value)}
            className="flex min-h-14 w-full items-center gap-2.5 py-2.5 pr-3.5 pl-4 text-left"
          >
            {header}
            <ChevronDown
              aria-hidden="true"
              className={cn("size-4 shrink-0 text-muted transition-transform", open && "rotate-180")}
            />
          </button>
        )}
      </h2>

      {open && (
        <div id={bodyId}>
          <div className="border-t border-separator">
            {justificationBlock}
            {rows.length === 0 ? (
              <p className="px-4 pt-3 pb-2 text-body-sm text-muted">
                {missing ? t("historico:day.missingText") : t("historico:day.noPunches")}
              </p>
            ) : compact ? (
              <ol
                aria-label={t("historico:day.punchesLabel")}
                className="grid grid-flow-col auto-cols-fr gap-2 px-4 py-3 lg:auto-cols-[6rem] lg:justify-start lg:gap-3"
              >
                {rows.map((row) => (
                  <li key={row.key} className="flex min-w-0">
                    {renderChip(row)}
                  </li>
                ))}
              </ol>
            ) : (
              <ol className="divide-y divide-separator">
                {rows.map((row) => {
                  const punch = row.punch;
                  const hasCorrections = row.corrections.length > 0;
                  const actionPunch = actionPunchOf(row);
                  const meta =
                    punch?.pendingReason === "outsideWorkday"
                      ? t("ponto:today.outsideWorkday")
                      : row.expectedTime
                        ? t("ponto:today.expected", { time: row.expectedTime })
                        : null;
                  const singleBadge = !hasCorrections && punch ? (
                    <PunchBadge punch={punch} showExtra={!row.isPeriod} />
                  ) : null;
                  const reviewFor = (item: PunchInfo) =>
                    renderReview && item.status === "pending" ? renderReview(item, rowName(row)) : null;
                  const singleReview = punch && !hasCorrections ? reviewFor(punch) : null;
                  const highlighted =
                    renderReview !== undefined &&
                    [punch, ...row.corrections].some((item) => item?.status === "pending");
                  // Grade (I-07): linha 1 = marcador · nome · horário · ⋯; o resto ocupa a largura toda
                  return (
                    <li
                      key={row.key}
                      className={cn(
                        "grid items-center gap-x-3 py-2.5 pl-4",
                        renderPunchAction
                          ? "grid-cols-[12px_minmax(0,1fr)_auto_44px] pr-2"
                          : "grid-cols-[12px_minmax(0,1fr)_auto] pr-4",
                        highlighted && "bg-warning-soft",
                      )}
                    >
                      <span aria-hidden="true" className={cn("size-3 rounded-full border-2", dotClass(punch))} />
                      <span className="min-w-0">
                        <span className="block font-[650] break-words text-text">{rowName(row)}</span>
                        {meta && <span className="block text-caption font-medium text-muted">{meta}</span>}
                      </span>
                      {hasCorrections ? (
                        <span aria-hidden="true" />
                      ) : punch ? (
                        <span
                          className={cn(
                            "text-right text-[1.0625rem] font-bold tabular-nums",
                            isStruckPunch(punch) && "text-muted line-through",
                          )}
                        >
                          {punch.localTime}
                        </span>
                      ) : (
                        <span className="text-right text-[1.0625rem] font-bold text-subtle">
                          <span aria-hidden="true">—</span>
                          <span className="sr-only">{t("historico:day.notPunched")}</span>
                        </span>
                      )}
                      {renderPunchAction &&
                        (actionPunch ? (
                          <span className="justify-self-end">{renderPunchAction(actionPunch, rowName(row))}</span>
                        ) : (
                          <span aria-hidden="true" />
                        ))}

                      {(singleBadge || hasCorrections || (punch && (punch.justification || reviewLine(punch)))) && (
                        <div className="col-[2/-1] min-w-0">
                          {singleBadge && <div className="mt-1">{singleBadge}</div>}
                          {hasCorrections && punch && (
                            <CorrectionPair
                              className="mt-1.5"
                              original={punch}
                              corrections={row.corrections}
                              renderDetails={(correction) => (
                                <>
                                  {justification(correction)}
                                  {reviewText(correction)}
                                  {reviewFor(correction)}
                                </>
                              )}
                            />
                          )}
                          {punch && !hasCorrections && justification(punch)}
                          {punch && !hasCorrections && reviewText(punch)}
                          {singleReview}
                        </div>
                      )}
                    </li>
                  );
                })}
              </ol>
            )}
          </div>
          {(showInclude || showJustify || showCancel || showRemove) && (
            <div className="flex flex-wrap gap-2 border-t border-separator px-2 py-1.5">
              {showInclude && onInclude && (
                <Button
                  variant={missing ? "secondary" : "tertiary"}
                  size="sm"
                  disabled={actionsDisabled}
                  onClick={() => onInclude(day.date)}
                  aria-label={t("historico:includeOn", { date: dateLabel })}
                  icon={<Plus aria-hidden="true" className="size-4" />}
                >
                  {t("historico:include")}
                </Button>
              )}
              {showJustify && onJustify && (
                <Button
                  variant="secondary"
                  size="sm"
                  disabled={actionsDisabled}
                  onClick={() => onJustify(day.date)}
                  aria-label={t("justificativa:actions.justifyOn", { date: dateLabel })}
                  icon={<CalendarCheck aria-hidden="true" className="size-4" />}
                >
                  {t("justificativa:actions.justify")}
                </Button>
              )}
              {showCancel && dayJustification && onCancelJustification && (
                <Button
                  variant="danger-ghost"
                  size="sm"
                  disabled={actionsDisabled}
                  onClick={() => onCancelJustification(dayJustification)}
                  aria-label={t("justificativa:actions.cancelOn", { date: dateLabel })}
                  icon={<Undo2 aria-hidden="true" className="size-4" />}
                >
                  {t("justificativa:actions.cancel")}
                </Button>
              )}
              {showRemove && dayJustification && onRemoveJustification && (
                <Button
                  variant="danger-ghost"
                  size="sm"
                  disabled={actionsDisabled}
                  onClick={() => onRemoveJustification(dayJustification)}
                  aria-label={t("justificativa:actions.removeOn", { date: dateLabel })}
                  icon={<Trash2 aria-hidden="true" className="size-4" />}
                >
                  {t("justificativa:actions.remove")}
                </Button>
              )}
            </div>
          )}
        </div>
      )}
    </article>
  );
};

export interface DaysOffCardProps {
  days: DayRecord[];
  /** Dias em que o cargo não registra ponto: selo "Não registra ponto" no lugar de "Folga" (§12.12) */
  noPunch?: boolean;
}

/**
 * Folgas seguidas sem marcação: um cartão recolhido "dom, 22 nov · sáb, 21 nov — Folga" (ou
 * "1–17 nov"). Com `noPunch`, o mesmo cartão para dias sem ponto, sem "Incluir marcação".
 */
export const DaysOffCard = ({ days, noPunch = false }: DaysOffCardProps) => {
  const { t } = useTranslation();
  const label = daysOffLabel(days);
  // Feature 014 (§24.8): feriado sem marcação é sempre um item de 1 dia (`groupDays` não o agrupa)
  const holiday = !noPunch && days.length === 1 ? (days[0]?.holiday ?? null) : null;
  if (holiday)
    return (
      <article
        aria-label={label}
        className="flex min-h-14 flex-col justify-center gap-1 rounded-card border border-separator bg-surface px-4 py-2.5 shadow-sm"
      >
        <h2 className="text-body font-semibold text-muted">{label}</h2>
        <HolidayTag name={holiday.name} />
      </article>
    );
  return (
    <article
      aria-label={label}
      className="flex min-h-14 items-center gap-2.5 rounded-card border border-separator bg-surface px-4 py-2.5 shadow-sm"
    >
      <h2 className="min-w-0 flex-1 text-body font-semibold text-muted">{label}</h2>
      {noPunch ? (
        <DaySituationBadge situation="noPunch" />
      ) : (
        <span className="text-body-sm text-muted">{t("historico:day.dayOff")}</span>
      )}
    </article>
  );
};

export default DayCard;
