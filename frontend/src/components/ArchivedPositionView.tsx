import type { ReactNode } from "react";
import { Trans, useTranslation } from "react-i18next";
import { ArchiveRestore, Trash2 } from "lucide-react";
import type { PositionInfo } from "../types/position";
import type { ScheduleDayInfo } from "../types/schedule";
import { formatYmdNumeric } from "../utils/dateTime";
import { canDeletePosition } from "../utils/position";
import { WEEK_ORDER, formatDayRanges, formatHours, shapeFromInfo } from "../utils/schedule";
import { Button } from "./Button";
import { Notice } from "./Notice";
import { PlanLimitError } from "./PlanLimitError";
import { ScheduleSummary } from "./ScheduleSummary";

const SECTION = "flex flex-col gap-3 rounded-card border border-separator bg-surface p-4 shadow-sm";

export interface ArchivedPositionViewProps {
  position: PositionInfo;
  /** Uso de cargos ativos ("hoje 3 de 3 cargos"); `null` = sem limite ou desconhecido */
  usage: { used: number; limit: number } | null;
  /** É o responsável (link de upgrade na recusa) */
  canManage: boolean;
  offline: boolean;
  unarchiving: boolean;
  /** Recusa por limite ao desarquivar (`mensagem` do 422) */
  limitError: string | null;
  /** Outra falha ao desarquivar */
  error: string | null;
  onUnarchive: () => void;
  onDelete: () => void;
}

interface PeriodGroup {
  days: number[];
  day: ScheduleDayInfo;
}

/** Agrupa os dias com os mesmos períodos e carga (um bloco por grupo no modo diário). */
const groupDays = (days: ScheduleDayInfo[]): PeriodGroup[] => {
  const groups = new Map<string, PeriodGroup>();
  [...days]
    .sort((a, b) => WEEK_ORDER.indexOf(a.dayOfWeek) - WEEK_ORDER.indexOf(b.dayOfWeek))
    .forEach((day) => {
      const key = JSON.stringify([day.dailyMinutes, day.periods.map((period) => [period.name, period.expectedTime])]);
      const group = groups.get(key);
      if (group) group.days.push(day.dayOfWeek);
      else groups.set(key, { days: [day.dayOfWeek], day });
    });
  return [...groups.values()];
};

/**
 * Editor de cargo arquivado em modo só leitura (components.md §13.12, plan-limits.html 20): aviso
 * neutro com a data, dados em **texto** (não campos desabilitados), períodos e histórico; a única
 * ação principal é "Desarquivar" (e "Excluir" se o cargo nunca teve colaborador).
 */
export const ArchivedPositionView = ({
  position,
  usage,
  canManage,
  offline,
  unarchiving,
  limitError,
  error,
  onUnarchive,
  onDelete,
}: ArchivedPositionViewProps) => {
  const { t } = useTranslation();
  const schedule = position.currentSchedule ?? position.scheduleHistory?.[0] ?? null;
  const records = position.recordsPunches !== false && schedule?.recordsPunches !== false;
  const deletable = canDeletePosition(position);
  const groups = records && schedule ? groupDays(schedule.days) : [];
  const archivedDate = position.archivedAt ? formatYmdNumeric(position.archivedAt) : "";

  const data: Array<{ key: string; label: string; value: ReactNode }> = [
    { key: "name", label: t("cargos:readOnly.name"), value: position.name },
    { key: "records", label: t("cargos:readOnly.records"), value: records ? t("cargos:readOnly.yes") : t("cargos:readOnly.no") },
  ];
  if (records && schedule) {
    data.push(
      { key: "mode", label: t("cargos:readOnly.mode"), value: t(`cargos:editor.mode.${schedule.mode}`) },
      {
        key: "days",
        label: t("cargos:readOnly.workDays"),
        value: schedule.days.length > 0 ? formatDayRanges(schedule.days.map((day) => day.dayOfWeek)) : t("cargos:summary.noWorkDays"),
      },
      { key: "weekly", label: t("cargos:readOnly.weekly"), value: formatHours(schedule.weeklyMinutes) },
    );
  }
  if (schedule) {
    data.push({ key: "since", label: t("cargos:readOnly.since"), value: formatYmdNumeric(schedule.effectiveFrom) });
  }

  const actionHint = [
    usage ? t("cargos:readOnly.countsAgain", { used: usage.used, limit: usage.limit }) : t("cargos:readOnly.countsAgainNoLimit"),
    deletable ? "" : t("cargos:readOnly.cannotDelete"),
  ]
    .filter(Boolean)
    .join(" ");

  return (
    <div className="flex flex-col gap-4">
      <Notice variant="neutral" role={null}>
        <Trans
          i18nKey="cargos:readOnly.notice"
          values={{ date: archivedDate }}
          components={{ strong: <strong className="font-bold" /> }}
        />
      </Notice>

      <div className="grid gap-4 lg:grid-cols-[minmax(0,1fr)_320px] lg:items-start lg:gap-6">
        <div className="flex flex-col gap-4">
          <section aria-labelledby="cargo-dados" className={SECTION}>
            <h2 id="cargo-dados" className="text-title-sm text-text">
              {t("cargos:readOnly.dataTitle")}
            </h2>
            <dl className="grid grid-cols-[auto_1fr] gap-x-4 gap-y-2 text-body-sm">
              {data.map((item) => (
                <div key={item.key} className="contents">
                  <dt className="text-muted">{item.label}</dt>
                  <dd className="font-[650] text-text tabular-nums">{item.value}</dd>
                </div>
              ))}
            </dl>
          </section>

          {groups.length > 0 && (
            <section aria-labelledby="cargo-periodos" className={SECTION}>
              <h2 id="cargo-periodos" className="text-title-sm text-text">
                {t("cargos:readOnly.periodsTitle")}
              </h2>
              {groups.map((group) => (
                <div key={group.days.join("-")} className="flex flex-col gap-1">
                  <h3 className="text-body-sm font-[650] text-muted">
                    {t("cargos:readOnly.periodsDays", {
                      days: formatDayRanges(group.days),
                      hours: formatHours(group.day.dailyMinutes),
                    })}
                  </h3>
                  <ol className="flex flex-col divide-y divide-separator">
                    {group.day.periods.map((period) => (
                      <li key={period.sequence} className="flex min-h-touch items-center gap-3 text-body-sm text-text">
                        <span
                          aria-hidden="true"
                          className="grid size-6 shrink-0 place-items-center rounded-full bg-surface-2 text-caption font-bold"
                        >
                          {period.sequence}
                        </span>
                        <span className="min-w-0 flex-1 break-words">{period.name}</span>
                        <span className="tabular-nums text-muted">{period.expectedTime ?? t("cargos:readOnly.noTime")}</span>
                      </li>
                    ))}
                  </ol>
                </div>
              ))}
            </section>
          )}

          {position.hasMemberHistory === true && (
            <section aria-labelledby="cargo-historico-membros" className={SECTION}>
              <h2 id="cargo-historico-membros" className="text-title-sm text-text">
                {t("cargos:readOnly.historyTitle")}
              </h2>
              <p className="text-body-sm text-text">{t("cargos:readOnly.historyText", { name: position.name })}</p>
            </section>
          )}
        </div>

        <aside className="flex flex-col gap-3 rounded-card border border-separator bg-surface p-4 shadow-sm lg:sticky lg:top-6">
          <h2 className="text-title-sm text-text">{t("cargos:summary.title")}</h2>
          {records && schedule ? (
            <ScheduleSummary schedule={shapeFromInfo(schedule)} variant="card" />
          ) : (
            <p className="text-body-sm text-muted">{t("cargos:noPunch.summary")}</p>
          )}
          <Button
            fullWidth
            loading={unarchiving}
            loadingText={t("cargos:unarchive.loading")}
            disabled={offline}
            aria-describedby="cargo-desarquivar-ajuda"
            onClick={onUnarchive}
            icon={<ArchiveRestore aria-hidden="true" className="size-5" />}
          >
            {t("cargos:unarchive.button")}
          </Button>
          <p id="cargo-desarquivar-ajuda" className="text-body-sm text-muted">
            {offline ? t("comum:availableOnline") : actionHint}
          </p>
          {limitError && <PlanLimitError message={limitError} canManage={canManage} />}
          {error && (
            <Notice variant="danger" role="alert">
              {error}
            </Notice>
          )}
          {deletable && (
            <Button
              variant="danger-ghost"
              fullWidth
              disabled={offline || unarchiving}
              onClick={onDelete}
              icon={<Trash2 aria-hidden="true" className="size-5" />}
            >
              {t("cargos:delete.button")}
            </Button>
          )}
        </aside>
      </div>
    </div>
  );
};

export default ArchivedPositionView;
