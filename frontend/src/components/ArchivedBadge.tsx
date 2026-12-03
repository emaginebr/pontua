import { useTranslation } from "react-i18next";
import { Archive } from "lucide-react";
import { cn } from "../utils/cn";

/**
 * Selo "Arquivado" (components.md §13.12): `neutral-soft`/`neutral` com `Archive` — mesma família
 * de "Inativo" e "Esgotado"; o texto escrito garante que não depende só da cor.
 */
export const ArchivedBadge = ({ className }: { className?: string }) => {
  const { t } = useTranslation();
  return (
    <span
      className={cn(
        "inline-flex h-6 w-fit shrink-0 items-center gap-1 rounded-sm bg-neutral-soft px-2 text-caption font-semibold text-neutral",
        className,
      )}
    >
      <Archive aria-hidden="true" className="size-3.5" />
      {t("cargos:archived.badge")}
    </span>
  );
};

export default ArchivedBadge;
