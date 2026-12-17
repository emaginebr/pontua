import type { ReactNode } from "react";
import { useVirtualKeyboardOpen } from "../hooks/useVirtualKeyboardOpen";
import { cn } from "../utils/cn";

export interface FormActionBarProps {
  /** Botões — secundária ANTES da primária no DOM (a primária fica à direita / em cima). */
  children: ReactNode;
  /** Texto curto acima dos botões (ex.: "Disponível com conexão"); ligue à primária por `noteId`. */
  note?: ReactNode;
  /** `id` do `note`, para o `aria-describedby` da ação primária. */
  noteId?: string;
  /**
   * Dentro do `AppShell` (com BottomNav no celular): a barra gruda acima da BottomNav, que já
   * cuida da área segura. Fora dele (cadastro, sem empresa): gruda no fim da tela + área segura.
   */
  aboveTabBar?: boolean;
  className?: string;
}

/**
 * Ação principal ao alcance do polegar (components.md §21.5). < 1024 px: barra grudada no fim da
 * coluna de conteúdo (último filho, não `fixed`), botões de 48 px em largura total; some enquanto
 * o teclado virtual está aberto (o formulário continua enviável pela tecla do teclado).
 * ≥ 1024 px: em linha à direita, sem fundo.
 */
export const FormActionBar = ({ children, note, noteId, aboveTabBar = false, className }: FormActionBarProps) => {
  const keyboardOpen = useVirtualKeyboardOpen();
  return (
    <div
      data-action-bar=""
      data-keyboard-open={keyboardOpen || undefined}
      className={cn(
        "sticky z-(--z-sticky) -mx-4 mt-6 flex flex-col gap-2 bg-surface px-4 pt-3 shadow-nav",
        aboveTabBar
          ? "bottom-[calc(var(--pt-tabbar-h)+env(safe-area-inset-bottom))] pb-3"
          : "bottom-0 pb-[calc(12px+env(safe-area-inset-bottom))]",
        "lg:static lg:mx-0 lg:bg-transparent lg:p-0 lg:shadow-none",
        keyboardOpen && "max-lg:hidden",
        className,
      )}
    >
      {note && (
        <p id={noteId} className="text-center text-caption text-muted lg:text-right">
          {note}
        </p>
      )}
      <div className="flex flex-wrap-reverse gap-2 *:flex-[1_1_auto] *:last:flex-[1_1_12rem] lg:flex-nowrap lg:justify-end lg:gap-3 lg:*:flex-none lg:*:last:flex-none">
        {children}
      </div>
    </div>
  );
};

export default FormActionBar;
