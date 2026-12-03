import { CircleAlert } from "lucide-react";
import { cn } from "../utils/cn";
import { UpgradeLink } from "./UpgradeLink";

export interface PlanLimitErrorProps {
  /** `mensagem` da API, sem reescrever */
  message: string;
  /** É o responsável (link de upgrade) ou não ("Fale com o responsável…") */
  canManage: boolean;
  className?: string;
  /** Para `aria-describedby` da ação bloqueada (ex.: "Salvar cargo" no limite) */
  id?: string;
}

/**
 * Recusa por limite do plano em linha (components.md §13.4, SC-002): `role="alert"` com a
 * mensagem do 422 e o caminho de upgrade logo abaixo — nunca só toast. Não move o foco.
 * Visual do `Notice` `danger` (sem herdar a cor do ícone para o link de upgrade).
 */
export const PlanLimitError = ({ message, canManage, className, id }: PlanLimitErrorProps) => (
  <div id={id} role="alert" className={cn("flex items-start gap-2.5 rounded-control bg-danger-soft px-3.5 py-3 text-body-sm", className)}>
    <CircleAlert aria-hidden="true" className="mt-0.5 size-5 shrink-0 text-danger" />
    <div className="flex min-w-0 flex-1 flex-col gap-0.5">
      <p className="font-semibold text-text">{message}</p>
      <UpgradeLink canManage={canManage} />
    </div>
  </div>
);

export default PlanLimitError;
