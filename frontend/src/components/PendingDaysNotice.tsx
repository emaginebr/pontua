import { useEffect } from "react";
import { Link } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { ArrowRight, CalendarClock } from "lucide-react";
import { useConnectivity } from "../hooks/useConnectivity";
import { usePunch } from "../hooks/usePunch";
import { usePunchQueue } from "../hooks/usePunchQueue";
import { QUERY, paths } from "../routes/paths";
import type { PunchDayFilter } from "../types/punch";
import { cn } from "../utils/cn";
import { Notice } from "./Notice";

const ISSUES_FILTER: PunchDayFilter = "issues";

export interface PendingDaysNoticeProps {
  /** Muda na virada do dia (`yyyy-MM-dd` no fuso da empresa) e refaz a contagem */
  todayYmd: string;
  className?: string;
}

/**
 * Aviso "N dias com pendência" na tela de ponto (feature 011, FR-001–FR-005, research R-04/R-08):
 * conta os dias de `punches/me?filter=issues` na janela de 30 dias até ontem (network-first: sem
 * conexão usa o último dado guardado; sem dado nenhum, não aparece). Com 0 não aparece. O link leva
 * ao histórico já filtrado em "Com pendência" na mesma janela. Recarrega na virada do dia, depois
 * do envio da fila offline e ao reconectar; o registro online já recarrega pelo `PunchContext`.
 */
export const PendingDaysNotice = ({ todayYmd, className }: PendingDaysNoticeProps) => {
  const { t } = useTranslation();
  const { pendingDays, pendingWindow, loadPendingDays } = usePunch();
  const { lastSyncedAt } = usePunchQueue();
  const { onReconnected } = useConnectivity();

  useEffect(() => {
    void loadPendingDays();
  }, [loadPendingDays, todayYmd, lastSyncedAt]);

  useEffect(() => onReconnected(() => void loadPendingDays()), [onReconnected, loadPendingDays]);

  if (pendingDays === null || pendingDays <= 0 || pendingWindow === null) return null;

  const to = paths.history({
    [QUERY.filter]: ISSUES_FILTER,
    [QUERY.start]: pendingWindow.start,
    [QUERY.end]: pendingWindow.end,
  });

  return (
    <Notice variant="warning" icon={CalendarClock} className={className} data-testid="pending-days-notice">
      <p>
        <strong className="font-bold">{t("ponto:pendingDays", { count: pendingDays })}</strong>{" "}
        {t("ponto:pendingDaysText")}
      </p>
      <Link
        to={to}
        className={cn(
          "-mx-2 mt-1 inline-flex min-h-touch items-center gap-1.5 rounded-sm px-2 font-semibold text-primary",
          "underline-offset-2 hover:underline active:bg-pressed",
          "focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-primary",
        )}
      >
        {t("ponto:pendingDaysLink")}
        <ArrowRight aria-hidden="true" className="size-4 shrink-0" />
      </Link>
    </Notice>
  );
};

export default PendingDaysNotice;
