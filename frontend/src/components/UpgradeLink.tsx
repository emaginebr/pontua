import { Link } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { CircleArrowUp, MessageCircle } from "lucide-react";
import { cn } from "../utils/cn";
import { PLAN_ROUTE } from "../utils/plan";
import { buttonClasses } from "./buttonStyles";

export interface UpgradeLinkProps {
  /** É o responsável pela empresa (só ele troca o plano) */
  canManage: boolean;
  /** `inline` (padrão): link em linha · `button`: link com aparência de botão primário */
  variant?: "inline" | "button";
  /**
   * Alinhamento do link `inline` num pai `flex-col`: `start` (padrão) ou `end` (≥ 1024 px, à
   * direita, junto de uma ação bloqueada do cabeçalho). Prop em vez de className porque o `cn`
   * não resolve conflito de classes (REVIEW T050, A-4)
   */
  align?: "start" | "end";
  className?: string;
  id?: string;
  /** Clique no link (ex.: marcar como visto o toast que o contém — §13.3.1); continua navegando */
  onClick?: () => void;
}

/**
 * Caminho de upgrade em toda recusa por limite (components.md §13.3): o responsável recebe o
 * link "Fazer upgrade" para `/company/plan` (sempre `<a>`, nunca `button`); os demais, o texto
 * "Fale com o responsável…" (não é link).
 */
export const UpgradeLink = ({
  canManage,
  variant = "inline",
  align = "start",
  className,
  id,
  onClick,
}: UpgradeLinkProps) => {
  const { t } = useTranslation();

  if (!canManage) {
    return (
      <p id={id} className={cn("flex items-start gap-1.5 text-body-sm text-muted", className)}>
        <MessageCircle aria-hidden="true" className="mt-0.5 size-4 shrink-0" />
        <span>{t("plano:upgrade.askOwner")}</span>
      </p>
    );
  }

  if (variant === "button") {
    // Largura total < 1024 px; do tamanho do conteúdo ≥ 1024, mesmo num pai `flex-col` que
    // estica os filhos (components.md §13.3/§13.5, REVIEW T050, A-1)
    return (
      <Link
        id={id}
        to={PLAN_ROUTE}
        onClick={onClick}
        className={buttonClasses({ className: cn("w-full lg:w-auto lg:self-start", className) })}
      >
        <CircleArrowUp aria-hidden="true" className="size-5" />
        {t("plano:upgrade.link")}
      </Link>
    );
  }

  return (
    <Link
      id={id}
      to={PLAN_ROUTE}
      onClick={onClick}
      className={cn(
        "inline-flex min-h-touch items-center gap-1.5 self-start rounded-sm text-body-sm font-[650] text-primary underline underline-offset-2 active:bg-primary-soft",
        align === "end" && "lg:self-end",
        className,
      )}
    >
      <CircleArrowUp aria-hidden="true" className="size-4 shrink-0" />
      {t("plano:upgrade.link")}
    </Link>
  );
};

export default UpgradeLink;
