import type { CSSProperties } from "react";
import { Toaster as SonnerToaster } from "sonner";
import { useTranslation } from "react-i18next";
import { CircleAlert, CircleCheck, Info, LoaderCircle, TriangleAlert } from "lucide-react";
import { useIsDesktop } from "../hooks/useMediaQuery";

/** Ícones por tipo (components.md §8.3), comuns às duas regiões de toasts. */
const TOAST_ICONS = {
  success: <CircleCheck aria-hidden="true" className="size-5" />,
  error: <CircleAlert aria-hidden="true" className="size-5" />,
  warning: <TriangleAlert aria-hidden="true" className="size-5" />,
  info: <Info aria-hidden="true" className="size-5" />,
  loading: <LoaderCircle aria-hidden="true" className="size-5 animate-spin motion-reduce:animate-none" />,
};

/**
 * Id da região de toasts do rodapé no celular (components.md §13.3.1): os toasts emitidos com
 * `toasterId: FOOTER_TOASTER_ID` aparecem só nela.
 */
export const FOOTER_TOASTER_ID = "footer";

/** Distância do rodapé: acima da BottomNav (+ área segura) com 8 px de folga. */
const FOOTER_BOTTOM = "calc(var(--pt-tabbar-h) + env(safe-area-inset-bottom) + 8px)";
const FOOTER_STYLE = { "--width": "calc(100vw - 16px)" } as CSSProperties;

/**
 * Região de toasts (skill `react-alert`; components.md §8.3): topo-centro no celular (não cobre
 * o botão de ponto nem a barra inferior), canto inferior direito ≥ 1024 px. O sonner anuncia
 * por `aria-live`; o rótulo da região vem do i18n.
 */
export const Toaster = () => {
  const { t } = useTranslation();
  const isDesktop = useIsDesktop();
  return (
    <SonnerToaster
      position={isDesktop ? "bottom-right" : "top-center"}
      closeButton
      visibleToasts={3}
      gap={8}
      containerAriaLabel={t("comum:toastRegion")}
      toastOptions={{ closeButtonAriaLabel: t("comum:close") }}
      icons={TOAST_ICONS}
    />
  );
};

/**
 * Segunda região de toasts, no rodapé do celular (components.md §13.3.1): `bottom-center`, acima
 * da BottomNav, largura da tela − 16 px. Montada pelo `AppShell` só abaixo de 1024 px; recebe
 * apenas avisos persistentes emitidos com `toasterId: "footer"` (os transitórios seguem no topo).
 */
export const FooterToaster = () => {
  const { t } = useTranslation();
  // `offset` vale de 600 a 1023 px; abaixo de 600 o sonner usa `mobileOffset`
  return (
    <SonnerToaster
      id={FOOTER_TOASTER_ID}
      position="bottom-center"
      closeButton
      visibleToasts={1}
      gap={8}
      offset={{ bottom: FOOTER_BOTTOM }}
      mobileOffset={{ bottom: FOOTER_BOTTOM, left: "8px", right: "8px" }}
      // Largura da tela − 16 px (o sonner fixa `--width` inline; `style` vem depois e prevalece)
      style={FOOTER_STYLE}
      // Rótulo próprio: duas regiões com o mesmo nome confundem a navegação por marcos (axe)
      containerAriaLabel={t("comum:noticeRegion")}
      toastOptions={{ closeButtonAriaLabel: t("comum:closeNotice") }}
      icons={TOAST_ICONS}
    />
  );
};

export default Toaster;
