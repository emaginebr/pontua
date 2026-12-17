/**
 * Janela do aviso "N dias com pendência" (feature 011, research R-04): de 30 dias atrás até
 * ontem, em datas de calendário `yyyy-MM-dd` no fuso da empresa. Hoje nunca entra (um dia ainda em
 * andamento não é "sem marcação" nem "incompleto").
 */
import { addDays } from "./dateTime";

/** Dias para trás a partir de hoje (o início da janela é `hoje - PENDING_WINDOW_DAYS`). */
export const PENDING_WINDOW_DAYS = 30;

export interface PendingWindow {
  /** `hoje - 30` */
  start: string;
  /** `hoje - 1` */
  end: string;
}

/** Janela `[hoje - 30, hoje - 1]` a partir de `today` (`yyyy-MM-dd` no fuso da empresa). */
export const pendingWindow = (today: string): PendingWindow => ({
  start: addDays(today, -PENDING_WINDOW_DAYS),
  end: addDays(today, -1),
});

export default pendingWindow;
