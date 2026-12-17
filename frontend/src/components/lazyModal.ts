import { Suspense, createElement, lazy, useEffect } from "react";
import type { ComponentType, LazyExoticComponent } from "react";
import { useTranslation } from "react-i18next";
import { notifyError } from "../utils/notify";

/** Props mínimas de um modal controlado (Radix Dialog). */
interface ControlledModalProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
}

/**
 * Modal de ação que só funciona com conexão (ex.: gerar convite, incluir membros na equipe),
 * carregado sob demanda e **fora do precache** do PWA (`vite.config.ts`, `ONLINE_ONLY_PAGES`):
 * o botão que o abre fica desabilitado offline, então a casca não precisa dele.
 *
 * - O chunk só é pedido na primeira abertura; depois de carregado o modal continua montado
 *   (animação de fechar e estado iguais aos do import estático).
 * - Falhou o download: avisa com toast, fecha o modal e tenta de novo na próxima abertura.
 */
export const lazyModal = <P extends ControlledModalProps>(
  load: () => Promise<ComponentType<P>>,
): ComponentType<P> => {
  let loaded = false;

  const LoadFailed = ({ onOpenChange }: P) => {
    const { t } = useTranslation();
    useEffect(() => {
      notifyError(t("erros:generico"));
      onOpenChange(false);
    }, [onOpenChange, t]);
    return null;
  };

  const create = (): LazyExoticComponent<ComponentType<P>> =>
    lazy(async () => {
      try {
        const Component = await load();
        loaded = true;
        return { default: Component };
      } catch {
        // Próxima abertura monta um `lazy` novo e baixa de novo
        Lazy = create();
        return { default: LoadFailed };
      }
    });

  let Lazy = create();

  const LazyModal = (props: P) => {
    // Fechado e ainda não baixado: nada a montar (nem pedir o chunk). O cast só contorna o
    // `PropsWithRef<P>` do `LazyExoticComponent` genérico; as props são as mesmas do modal.
    if (!props.open && !loaded) return null;
    return createElement(Suspense, { fallback: null }, createElement(Lazy as unknown as ComponentType<P>, props));
  };

  return LazyModal;
};
