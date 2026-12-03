import type { ReactNode } from "react";
import { cn } from "../../utils/cn";

export interface SectionHeadingProps {
  /** Id do `h2` (alvo do `aria-labelledby` da seção) */
  id: string;
  /** Rótulo pequeno em caixa-alta acima do título (`section-t`) */
  label: string;
  title: string;
  children?: ReactNode;
  centered?: boolean;
}

/** Cabeçalho de seção da landing (components.md §14.5/§14.6): rótulo, `h2` e texto de apoio. */
export const SectionHeading = ({ id, label, title, children, centered = false }: SectionHeadingProps) => (
  <div className={cn("mb-6 flex max-w-[640px] flex-col gap-2 lg:mb-8", centered && "mx-auto items-center text-center")}>
    <p className="text-[0.8125rem] font-bold tracking-caps text-muted uppercase">{label}</p>
    <h2 id={id} className="text-title-lg font-[750] tracking-tight text-text lg:text-[2rem] lg:leading-10">
      {title}
    </h2>
    {children && <p className="text-muted">{children}</p>}
  </div>
);

export default SectionHeading;
