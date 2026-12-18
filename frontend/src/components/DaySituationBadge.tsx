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
  /**
   * Linha de selos do `CollaboratorRow` (components.md §12.5): < 1024 usa o rótulo curto
   * (`equipes:situationShort.*`, cortado com reticências se faltar espaço) e `px-1.5`; ≥ 1024
   * volta ao rótulo longo com `px-2`.
   */
  compact?: boolean;
  className?: string;
}

/**
 * Selo da situação do dia (components.md §12.6): texto sempre visível + ícone decorativo + cor.
 * Com `noPunch` é o selo "Não registra ponto" usado na lista de cargos, no Histórico e no
 * resumo da equipe.
 */
export const DaySituationBadge = ({ situation, compact = false, className }: DaySituationBadgeProps) => {
  const { t } = useTranslation();
  const { icon: Icon, tone } = SPECS[situation];
  const long = t(`equipes:situation.${situation}`);
  return (
    <span
      className={cn(
        "inline-flex h-6 w-fit items-center gap-1 rounded-sm text-caption font-semibold",
        compact ? "max-w-full min-w-0 px-1.5 whitespace-nowrap lg:max-w-none lg:shrink-0 lg:px-2" : "shrink-0 px-2",
        tone,
        className,
      )}
    >
      <Icon aria-hidden="true" className="size-3.5 shrink-0" strokeWidth={2.25} />
      {compact ? (
        <>
          <span className="min-w-0 truncate lg:hidden">{t(`equipes:situationShort.${situation}`)}</span>
          <span className="hidden lg:inline">{long}</span>
        </>
      ) : (
        long
      )}
    </span>
  );
};

export default DaySituationBadge;
