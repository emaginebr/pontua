import {
  Ban,
  CircleCheck,
  CircleX,
  CloudOff,
  CloudUpload,
  Hourglass,
  PenLine,
  Plus,
  TriangleAlert,
  Undo2,
} from "lucide-react";
import type { LucideIcon } from "lucide-react";
import type { PunchInfo, QueueState } from "../types/punch";

export type BadgeTone = "primary" | "offline" | "warning" | "success" | "danger" | "neutral";

/** Selo de uma marcação: chave i18n (`ponto:badges.<key>`), ícone e tom. */
export interface BadgeSpec {
  key: string;
  icon: LucideIcon;
  tone: BadgeTone;
}

/** Marcação efetiva sem período previsto = "Extra". */
const isExtraPunch = (punch: Pick<PunchInfo, "status" | "periodName">): boolean =>
  punch.periodName === null && (punch.status === "valid" || punch.status === "pending" || punch.status === "approved");

/**
 * Selos de uma marcação (components.md §3.1) — usados pelo `PunchBadge` e pelo nome acessível
 * das fichas compactas do `DayCard` (§3.3a).
 */
export const punchBadgeSpecs = (
  punch: Pick<PunchInfo, "kind" | "status" | "periodName"> | null | undefined,
  queueState: QueueState | null | undefined,
  showExtra: boolean,
): BadgeSpec[] => {
  if (queueState === "waiting" || queueState === "sending") return [{ key: "queued", icon: CloudUpload, tone: "offline" }];
  if (queueState === "rejected") return [{ key: "queueRejected", icon: TriangleAlert, tone: "danger" }];
  if (!punch) return [];
  const specs: BadgeSpec[] = [];
  // "Extra" só sem outro selo de tipo (manual/offline): máximo de dois selos (components.md §3.1, A-07)
  if (showExtra && punch.kind === "normal" && isExtraPunch(punch)) specs.push({ key: "extra", icon: Plus, tone: "neutral" });
  if (punch.kind === "manual") specs.push({ key: "manual", icon: PenLine, tone: "primary" });
  if (punch.kind === "offline") specs.push({ key: "offline", icon: CloudOff, tone: "offline" });
  switch (punch.status) {
    case "pending":
      specs.push({ key: "pending", icon: Hourglass, tone: "warning" });
      break;
    case "approved":
      specs.push({ key: "approved", icon: CircleCheck, tone: "success" });
      break;
    case "rejected":
      specs.push({ key: "rejected", icon: CircleX, tone: "danger" });
      break;
    case "cancelled":
      specs.push({ key: "cancelled", icon: Ban, tone: "neutral" });
      break;
    case "superseded":
      specs.push({ key: "superseded", icon: Undo2, tone: "neutral" });
      break;
    case "valid":
      break;
  }
  return specs;
};
