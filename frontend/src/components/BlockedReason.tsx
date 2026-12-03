import { useTranslation } from "react-i18next";
import { cn } from "../utils/cn";

export interface BlockedReasonProps {
  id: string;
  /**
   * `false` (padrão): ao lado da ação do cabeçalho (à direita ≥ 1024). `true`: linha própria na
   * página, apontada por várias ações (aprovar/rejeitar, incluir marcação…)
   */
  inline?: boolean;
  className?: string;
}

/**
 * Motivo de uma ação de criação indisponível com a empresa bloqueada (components.md §15.9): o
 * botão fica visível com `aria-disabled` e `aria-describedby` apontando para este texto.
 */
export const BlockedReason = ({ id, inline = false, className }: BlockedReasonProps) => {
  const { t } = useTranslation();
  return (
    <p
      id={id}
      className={cn("text-caption text-muted", inline ? "text-left" : "lg:max-w-[320px] lg:text-right", className)}
    >
      {t("empresa:blocked.createReason")}
    </p>
  );
};

export default BlockedReason;
