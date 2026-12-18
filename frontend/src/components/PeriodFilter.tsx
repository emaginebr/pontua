import { useState } from "react";
import type { FormEvent } from "react";
import { useTranslation } from "react-i18next";
import { Check, ChevronLeft, ChevronRight, SlidersHorizontal, X } from "lucide-react";
import type { PeriodFilterState } from "../hooks/usePeriodFilter";
import { addDays, dayOfWeek, isValidYmd } from "../utils/dateTime";
import { periodBounds, validateRange } from "../utils/period";
import type { RangeError } from "../utils/period";
import { cn } from "../utils/cn";
import { Button } from "./Button";
import { Modal, ModalBody, ModalContent, ModalDescription, ModalFooter, ModalHeader, ModalTitle } from "./Modal";
import { SegmentedControl } from "./SegmentedControl";
import { TextField } from "./TextField";

export interface PeriodFilterProps {
  /** Estado de `usePeriodFilter()` (a tela também usa `query` para carregar os dados) */
  filter: PeriodFilterState;
  className?: string;
}

interface RangeErrors {
  start?: string;
  end?: string;
}

/** "Um dia" (envia `start = end`) ou "Intervalo" (decisão de design da feature 003). */
type RangeMode = "day" | "range";

interface Shortcut {
  key: string;
  from: string;
  to: string;
}

/** Segunda-feira da semana de `ymd`. */
const mondayOf = (ymd: string): string => addDays(ymd, -((dayOfWeek(ymd) + 6) % 7));

/** Última segunda-feira antes de `ymd` (hoje sendo segunda → a da semana passada). */
const lastMondayBefore = (ymd: string): string => addDays(ymd, -(((dayOfWeek(ymd) + 6) % 7) || 7));

/**
 * Filtro de período (components.md §4.1–4.2, §12.12): mês com ‹ ›, rótulo anunciado
 * (`aria-live`) e "Filtro avançado" em modal com "Um dia · Intervalo" — um dia vira
 * `start = end`; intervalo tem início/fim (máx. 366 dias).
 */
export const PeriodFilter = ({ filter, className }: PeriodFilterProps) => {
  const { t } = useTranslation();
  const [open, setOpen] = useState(false);
  const [mode, setMode] = useState<RangeMode>("range");
  const [start, setStart] = useState("");
  const [end, setEnd] = useState("");
  const [day, setDay] = useState("");
  const [errors, setErrors] = useState<RangeErrors>({});

  const openModal = () => {
    const bounds = periodBounds(filter.period);
    const singleDay = filter.isRange && bounds.start === bounds.end;
    setMode(singleDay ? "day" : "range");
    setStart(bounds.start);
    setEnd(bounds.end > filter.today && !filter.isRange ? filter.today : bounds.end);
    setDay(singleDay ? bounds.start : filter.today);
    setErrors({});
    setOpen(true);
  };

  const errorText = (code: RangeError): RangeErrors => {
    switch (code) {
      case "invalidStart":
        return { start: t("comum:period.errors.invalidStart") };
      case "invalidEnd":
        return { end: t("comum:period.errors.invalidEnd") };
      case "order":
        return { end: t("comum:period.errors.order") };
      case "tooLong":
        return { end: t("comum:period.errors.tooLong") };
    }
  };

  const apply = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (mode === "day") {
      if (!isValidYmd(day)) {
        setErrors({ start: t("comum:period.errors.invalidDay") });
        return;
      }
      filter.setRange(day, day);
      setOpen(false);
      return;
    }
    const code = validateRange(start, end);
    if (code) {
      setErrors(errorText(code));
      return;
    }
    filter.setRange(start, end);
    setOpen(false);
  };

  const applyShortcut = (shortcut: Shortcut) => {
    if (mode === "day") setDay(shortcut.from);
    else {
      setStart(shortcut.from);
      setEnd(shortcut.to);
    }
    setErrors({});
  };

  const changeMode = (next: RangeMode) => {
    setMode(next);
    setErrors({});
  };

  const thisMonday = mondayOf(filter.today);
  const yesterday = addDays(filter.today, -1);
  const lastMonday = lastMondayBefore(filter.today);
  const shortcuts: Shortcut[] =
    mode === "day"
      ? [
          { key: "today", from: filter.today, to: filter.today },
          { key: "yesterday", from: yesterday, to: yesterday },
          { key: "lastMonday", from: lastMonday, to: lastMonday },
        ]
      : [
          { key: "thisWeek", from: thisMonday, to: addDays(thisMonday, 6) },
          { key: "lastWeek", from: addDays(thisMonday, -7), to: addDays(thisMonday, -1) },
          { key: "last30", from: addDays(filter.today, -29), to: filter.today },
        ];

  return (
    // Quebra de linha: o grupo "‹ rótulo ›" tem base mínima para o intervalo caber; sem
    // espaço, a pílula/"Avançado" desce para a linha de baixo (bug do celular de 360 px).
    <div
      data-testid="period-filter"
      className={cn("flex min-h-control flex-wrap items-center gap-2", className)}
    >
      <div
        className={cn(
          "flex min-h-control min-w-0 flex-1 items-center gap-2",
          filter.isRange ? "basis-[17rem]" : "basis-[12rem]",
        )}
      >
        <Button
          variant="icon"
          aria-label={t("comum:period.previous")}
          onClick={filter.previousMonth}
          icon={<ChevronLeft aria-hidden="true" className="size-6" />}
        />
        {/* `wrap-normal` anula o `overflow-wrap: anywhere` global: só quebra nos espaços */}
        <p
          aria-live="polite"
          className="min-w-0 flex-1 text-center text-title-sm text-balance wrap-normal text-text tabular"
        >
          {filter.label}
        </p>
        <Button
          variant="icon"
          aria-label={t("comum:period.next")}
          onClick={filter.nextMonth}
          disabled={!filter.canGoNext}
          icon={<ChevronRight aria-hidden="true" className="size-6" />}
        />
      </div>
      {filter.isRange ? (
        <span className="mx-auto flex flex-none items-center gap-2 rounded-control bg-primary-soft text-primary">
          <button
            type="button"
            onClick={openModal}
            className="min-h-touch rounded-control px-3 text-body-sm font-semibold active:bg-pressed"
          >
            {t("comum:period.custom")}
          </button>
          <button
            type="button"
            onClick={filter.clearRange}
            aria-label={t("comum:period.clear")}
            className="inline-grid size-touch place-items-center rounded-control active:bg-pressed"
          >
            <X aria-hidden="true" className="size-5" />
          </button>
        </span>
      ) : (
        <Button
          variant="tertiary"
          onClick={openModal}
          icon={<SlidersHorizontal aria-hidden="true" className="size-5" />}
          className="mx-auto min-w-touch flex-none px-2"
        >
          <span className="sr-only min-[400px]:not-sr-only">{t("comum:period.advanced")}</span>
        </Button>
      )}

      <Modal open={open} onOpenChange={setOpen}>
        <ModalContent>
          <ModalHeader>
            <ModalTitle>{t("comum:period.modalTitle")}</ModalTitle>
            <ModalDescription>
              {mode === "day" ? t("comum:period.modalDescriptionDay") : t("comum:period.modalDescription")}
            </ModalDescription>
          </ModalHeader>
          <form noValidate onSubmit={apply}>
            <ModalBody>
              <SegmentedControl
                label={t("comum:period.mode")}
                value={mode}
                onChange={changeMode}
                options={[
                  { value: "day", label: t("comum:period.modeDay") },
                  { value: "range", label: t("comum:period.modeRange") },
                ]}
              />
              {mode === "day" ? (
                <TextField
                  label={t("comum:period.day")}
                  type="date"
                  value={day}
                  onChange={(event) => setDay(event.target.value)}
                  error={errors.start}
                />
              ) : (
                <div className="grid grid-cols-1 gap-3 min-[360px]:grid-cols-2">
                  <TextField
                    label={t("comum:period.start")}
                    type="date"
                    value={start}
                    onChange={(event) => setStart(event.target.value)}
                    error={errors.start}
                  />
                  <TextField
                    label={t("comum:period.end")}
                    type="date"
                    value={end}
                    onChange={(event) => setEnd(event.target.value)}
                    error={errors.end}
                  />
                </div>
              )}
              <div role="group" aria-label={t("comum:period.shortcuts")} className="flex flex-wrap gap-2">
                {shortcuts.map((shortcut) => {
                  const selected =
                    mode === "day" ? day === shortcut.from : start === shortcut.from && end === shortcut.to;
                  return (
                    <button
                      key={shortcut.key}
                      type="button"
                      aria-pressed={selected}
                      onClick={() => applyShortcut(shortcut)}
                      className={cn(
                        "inline-flex min-h-touch items-center gap-1.5 rounded-full border px-4 text-body-sm font-semibold",
                        selected ? "border-primary bg-primary-soft text-primary" : "border-border bg-surface text-text",
                      )}
                    >
                      {selected && <Check aria-hidden="true" className="size-4" />}
                      {t(`comum:period.${shortcut.key}`)}
                    </button>
                  );
                })}
              </div>
            </ModalBody>
            <ModalFooter>
              <Button
                variant="tertiary"
                onClick={() => {
                  filter.clearRange();
                  setOpen(false);
                }}
              >
                {t("comum:period.reset")}
              </Button>
              <Button type="submit">{t("comum:period.apply")}</Button>
            </ModalFooter>
          </form>
        </ModalContent>
      </Modal>
    </div>
  );
};

export default PeriodFilter;
