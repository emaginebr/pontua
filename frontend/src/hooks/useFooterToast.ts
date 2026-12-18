import { useEffect, useRef, useState } from "react";
import type { ReactNode } from "react";
import { toast } from "sonner";
import { FOOTER_TOASTER_ID } from "../components/Toaster";
import { useIsDesktop } from "./useMediaQuery";

const readSeen = (key: string): boolean => {
  try {
    return sessionStorage.getItem(key) === "1";
  } catch {
    return false;
  }
};

const writeSeen = (key: string): void => {
  try {
    sessionStorage.setItem(key, "1");
  } catch {
    // Armazenamento indisponível (modo privado): o toast só não fica lembrado na sessão
  }
};

/** Marca o toast como fechado pelo usuário (para ações dentro do conteúdo, ex.: "Fazer upgrade"). */
export type CloseFooterToast = () => void;

/** Conteúdo fixo ou montado com o `close` do toast (ações que também contam como "fechei"). */
type FooterToastContent = ReactNode | ((close: CloseFooterToast) => ReactNode);

export interface FooterToastOptions {
  /** Id fixo do toast no sonner: reemitir atualiza o mesmo toast em vez de duplicar. */
  id: string;
  /** Condições de exibição decididas pela tela. */
  show: boolean;
  /** Chave do `sessionStorage` lembrada quando o usuário fecha; `null` = não exibe. */
  hintKey: string | null;
  title: string;
  description?: FooterToastContent;
  /** `info` (faixa primary + `Info`) ou o toast padrão (cor dada por `className`/`icon`). */
  variant?: "default" | "info";
  icon?: ReactNode;
  className?: string;
  action?: FooterToastContent;
}

const render = (content: FooterToastContent | undefined, close: CloseFooterToast): ReactNode =>
  typeof content === "function" ? content(close) : content;

/**
 * Aviso persistente como toast do sonner no rodapé (components.md §13.3.1 / §13.3.2): sem expirar,
 * com fechar. Abaixo de 1024 px vai para o Toaster `footer` do `AppShell` (acima da BottomNav); a
 * partir de 1024 px, para o Toaster global. Ao cruzar o breakpoint é reemitido com o mesmo `id`.
 *
 * - Sair da tela, `show` virar `false` ou mudar `hintKey` dispensa o toast sem gravar nada
 *   (mudar `hintKey` dispensa e reemite para o novo alvo).
 * - Fechar pelo usuário (X, deslizar ou `close` chamado pelo conteúdo) grava
 *   `sessionStorage[hintKey] = "1"` e o toast não volta na sessão. O `onDismiss` do sonner também
 *   dispara no dismiss programático: o fechamento pelo código é marcado antes e ignorado.
 * - `description`/`action` em função ou `ReactNode` ficam num ref (não reemitem a cada render);
 *   `title` e `description` em texto reemitem quando mudam.
 *
 * Devolve `true` enquanto o toast está (ou deveria estar) visível — a tela reserva espaço no fim
 * da página no celular.
 */
export const useFooterToast = ({
  id,
  show,
  hintKey,
  title,
  description,
  variant = "default",
  icon,
  className,
  action,
}: FooterToastOptions): boolean => {
  const isDesktop = useIsDesktop();
  /** Chave cujo toast o usuário fechou nesta montagem (re-renderiza; o storage não avisa). */
  const [closedKey, setClosedKey] = useState<string | null>(null);
  const seen = hintKey !== null && (closedKey === hintKey || readSeen(hintKey));
  const active = show && hintKey !== null && !seen;

  const content = useRef({ description, action, icon, className, variant });
  content.current = { description, action, icon, className, variant };
  // Textos simples entram nas dependências: mudou, o toast é atualizado
  const descriptionText = typeof description === "string" ? description : null;

  useEffect(() => {
    if (!active || hintKey === null) return undefined;
    let closedByCode = false;
    const closedByUser = () => {
      if (closedByCode) return;
      writeSeen(hintKey);
      setClosedKey(hintKey);
    };
    const current = content.current;
    const emit = current.variant === "info" ? toast.info : toast;
    emit(title, {
      id,
      description: render(current.description, closedByUser),
      action: render(current.action, closedByUser),
      icon: current.icon,
      className: current.className,
      duration: Number.POSITIVE_INFINITY,
      closeButton: true,
      // Explícito também no desktop: a atualização do mesmo `id` precisa limpar o "footer"
      toasterId: isDesktop ? undefined : FOOTER_TOASTER_ID,
      onDismiss: closedByUser,
    });
    return () => {
      closedByCode = true;
      toast.dismiss(id);
    };
  }, [active, hintKey, id, isDesktop, title, descriptionText]);

  return active;
};

export default useFooterToast;
