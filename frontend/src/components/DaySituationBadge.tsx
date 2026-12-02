import { useTranslation } from "react-i18next";
import { CalendarOff, CalendarX, CircleCheck, Timer, TimerOff } from "lucide-react";
import type { LucideIcon } from "lucide-react";
import type { DaySituation } from "../types/team";
import { cn } from "../utils/cn";

interface SituationSpec {
  icon: LucideIcon;
  tone: string;
}

/** Ícone com forma própria + cor de cada situação (components.md §12.6; contraste AA no REVIEW). */
const SPECS: Record<DaySituation, SituationSpec> = {
  working: { icon: Timer, tone: "bg-primary-soft text-primary" },
  missing: { icon: CalendarX, tone: "bg-danger-soft text-danger" },
  complete: { icon: CircleCheck, tone: "bg-success-soft text-success" },
  dayOff: { icon: CalendarOff, tone: "bg-neutral-soft text-neutral" },
  noPunch: { icon: TimerOff, tone: "bg-exempt-soft text-exempt" },
};

export interface DaySituationBadgeProps {
  situation: DaySituation;
  className?: string;
}

/**
 * Selo da situação do dia (components.md §12.6): texto sempre visível + ícone decorativo + cor.
 * Com `noPunch` é o selo "Não registra ponto" usado na lista de cargos, no Histórico e no
 * resumo da equipe.
 */
export const DaySituationBadge = ({ situation, className }: DaySituationBadgeProps) => {
  const { t } = useTranslation();
  const { icon: Icon, tone } = SPECS[situation];
  return (
    <span
      className={cn(
        "inline-flex h-6 w-fit shrink-0 items-center gap-1 rounded-sm px-2 text-caption font-semibold",
        tone,
        className,
      )}
    >
      <Icon aria-hidden="true" className="size-3.5 shrink-0" strokeWidth={2.25} />
      {t(`equipes:situation.${situation}`)}
    </span>
  );
};

export default DaySituationBadge;
