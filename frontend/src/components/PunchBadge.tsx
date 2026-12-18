import { useTranslation } from "react-i18next";
import type { PunchInfo, QueueState } from "../types/punch";
import { cn } from "../utils/cn";
import { punchBadgeSpecs } from "../utils/punchBadges";
import type { BadgeTone } from "../utils/punchBadges";

const TONES: Record<BadgeTone, string> = {
  primary: "bg-primary-soft text-primary",
  offline: "bg-offline-soft text-offline",
  warning: "bg-warning-soft text-warning",
  success: "bg-success-soft text-success",
  danger: "bg-danger-soft text-danger",
  neutral: "bg-neutral-soft text-neutral",
};

export interface PunchBadgeProps {
  /** Marcação do servidor (tipo + status + período) */
  punch?: Pick<PunchInfo, "kind" | "status" | "periodName"> | null;
  /** Estado da marcação na fila local (prevalece sobre `punch`) */
  queueState?: QueueState | null;
  /** Mostra o selo "Extra" quando a marcação efetiva não tem período */
  showExtra?: boolean;
  className?: string;
}

/**
 * Selo de tipo + status da marcação (components.md §3.1): texto real (lido pelo leitor de tela:
 * "Manual, Pendente"), ícone decorativo, cor complementar.
 */
export const PunchBadge = ({ punch, queueState, showExtra = true, className }: PunchBadgeProps) => {
  const { t } = useTranslation();
  const specs = punchBadgeSpecs(punch, queueState, showExtra);
  if (specs.length === 0) return null;
  return (
    <span className={cn("flex flex-wrap gap-1", className)}>
      {specs.map(({ key, icon: Icon, tone }) => (
        <span
          key={key}
          className={cn("inline-flex h-6 items-center gap-1 rounded-sm px-2 text-caption font-semibold", TONES[tone])}
        >
          <Icon aria-hidden="true" className="size-3.5 shrink-0" />
          {t(`ponto:badges.${key}`)}
        </span>
      ))}
    </span>
  );
};

export default PunchBadge;
