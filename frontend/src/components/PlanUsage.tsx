import { useTranslation } from "react-i18next";
import { CircleAlert, InfinityIcon, TriangleAlert } from "lucide-react";
import { cn } from "../utils/cn";

export type PlanUsageKind = "members" | "teams" | "positions";

/** Chaves i18n por tipo (`plano:usage.*`). */
const KEYS: Record<PlanUsageKind, { main: string; label: string; unlimited: string; unlimitedLabel: string }> = {
  members: {
    main: "plano:usage.members",
    label: "plano:usage.membersLabel",
    unlimited: "plano:usage.membersUnlimited",
    unlimitedLabel: "plano:usage.membersUnlimitedLabel",
  },
  teams: {
    main: "plano:usage.teams",
    label: "plano:usage.teamsLabel",
    unlimited: "plano:usage.teamsUnlimited",
    unlimitedLabel: "plano:usage.teamsUnlimitedLabel",
  },
  positions: {
    main: "plano:usage.positions",
    label: "plano:usage.positionsLabel",
    unlimited: "plano:usage.positionsUnlimited",
    unlimitedLabel: "plano:usage.positionsUnlimitedLabel",
  },
};

export interface PlanUsageProps {
  /** `positions` = cargos ativos (adendo; sem reserva) */
  kind: PlanUsageKind;
  used: number;
  /** `null` = ilimitado */
  limit: number | null;
  /** Vagas em convites pendentes (só `members`) */
  reserved?: number;
  /** Barra visual (redundante com o texto) */
  showBar?: boolean;
  className?: string;
}

type UsageState = "ok" | "atLimit" | "over";

const usageState = (used: number, reserved: number, limit: number): UsageState => {
  if (used > limit) return "over";
  if (used + reserved >= limit) return "atLimit";
  return "ok";
};

const HATCH = "repeating-linear-gradient(135deg, var(--pt-primary) 0 3px, var(--pt-surface-2) 3px 6px)";

const percent = (value: number, limit: number): number => (limit <= 0 ? 0 : Math.min(100, (value / limit) * 100));

/**
 * Uso do plano (components.md §13.2): "8 de 10 colaboradores · 2 vagas em convites", com o
 * estado escrito ("limite atingido"/"acima do limite") e barra opcional — nunca só cor. Grupo
 * com `aria-label` completo; o texto visível fica `aria-hidden` para não ser lido duas vezes.
 * Equipes com limite 0 (Grátis) não renderizam (a tela mostra o estado vazio próprio). Cargos
 * (adendo): "3 de 3 cargos", sem reserva.
 */
export const PlanUsage = ({ kind, used, limit, reserved = 0, showBar = true, className }: PlanUsageProps) => {
  const { t } = useTranslation();
  const reservedShown = kind === "members" ? reserved : 0;
  const keys = KEYS[kind];

  if (limit === 0 && kind === "teams") return null;

  if (limit === null) {
    const text = t(keys.unlimited, { count: used });
    const label = t(keys.unlimitedLabel, { used });
    return (
      <div role="group" aria-label={label} className={cn("flex flex-col gap-1.5", className)}>
        <p aria-hidden="true" className="flex items-center gap-1.5 text-body-sm font-semibold text-text tabular-nums">
          <InfinityIcon aria-hidden="true" className="size-4 shrink-0 text-muted" />
          {text}
        </p>
      </div>
    );
  }

  const state = usageState(used, reservedShown, limit);
  const main = t(keys.main, { used, count: limit });
  const label = [
    t(keys.label, { used, limit }),
    reservedShown > 0 ? t("plano:usage.reservedLabel", { count: reservedShown }) : "",
    state === "atLimit" ? t("plano:usage.atLimitLabel") : state === "over" ? t("plano:usage.overLimitLabel") : "",
  ].join("");
  const StateIcon = state === "over" ? CircleAlert : state === "atLimit" ? TriangleAlert : null;

  return (
    <div role="group" aria-label={label} className={cn("flex flex-col gap-1.5", className)}>
      <p aria-hidden="true" className="flex flex-wrap items-center gap-x-1.5 text-body-sm font-semibold text-text tabular-nums">
        {StateIcon && (
          <StateIcon
            aria-hidden="true"
            className={cn("size-4 shrink-0", state === "over" ? "text-danger" : "text-warning")}
          />
        )}
        <span>{main}</span>
        {reservedShown > 0 && <span className="font-normal text-muted">{t("plano:usage.reserved", { count: reservedShown })}</span>}
        {state === "atLimit" && <span className="font-[650] text-warning">{t("plano:usage.atLimit")}</span>}
        {state === "over" && <span className="font-[650] text-danger">{t("plano:usage.overLimit")}</span>}
      </p>
      {showBar && (
        <div aria-hidden="true" className="flex h-2 w-full overflow-hidden rounded-full bg-surface-2">
          <span
            className={cn(
              "h-full",
              state === "over" ? "bg-danger" : state === "atLimit" ? "bg-warning" : "bg-primary",
            )}
            style={{ width: `${state === "over" ? 100 : percent(used, limit)}%` }}
          />
          {state !== "over" && reservedShown > 0 && (
            <span className="h-full" style={{ width: `${percent(reservedShown, limit)}%`, backgroundImage: HATCH }} />
          )}
        </div>
      )}
    </div>
  );
};

export default PlanUsage;
