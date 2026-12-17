import { Link, useLocation } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { useRole } from "../hooks/useRole";
import { cn } from "../utils/cn";
import { homeNavIsClock, isNavItemActive, navItemDisplay, visibleNavItems } from "./navItems";
import { PendingCounter } from "./PendingCounter";

export interface BottomNavProps {
  /** Pendências a aprovar (só aparece para quem pode aprovar) */
  pendingCount?: number;
  className?: string;
}

/** Barra inferior (< 1024 px, components.md §1.1): até 4 destinos, 64 px + safe-area. */
export const BottomNav = ({ pendingCount = 0, className }: BottomNavProps) => {
  const { t } = useTranslation();
  const { canSupervise, hasClock, hasTeamsView } = useRole();
  const items = visibleNavItems(canSupervise);
  const homeIsClock = homeNavIsClock(hasClock, hasTeamsView);
  // Aba "Equipes" (`/app/teams`) e pontos do colaborador (`/teams/…`) deixam "Início" ativo (A-1)
  const { pathname } = useLocation();

  return (
    <nav
      aria-label={t("comum:nav.bottomLabel")}
      className={cn(
        "fixed inset-x-0 bottom-0 z-(--z-nav) bg-surface shadow-nav pb-[env(safe-area-inset-bottom)]",
        className,
      )}
    >
      <ul className="flex h-tabbar">
        {items.map((item) => {
          const { labelKey, icon: Icon } = navItemDisplay(item, homeIsClock);
          const showCount = item.key === "approvals" && pendingCount > 0;
          const isActive = isNavItemActive(item, pathname, false);
          return (
            <li key={item.key} className="flex flex-1">
              <Link
                to={item.to}
                aria-current={isActive ? "page" : undefined}
                className={cn(
                  "flex min-h-touch flex-1 flex-col items-center justify-center gap-0.5 text-caption active:bg-pressed",
                  isActive ? "font-bold text-primary" : "font-semibold text-muted",
                )}
              >
                <span
                  className={cn("relative grid h-8 w-14 place-items-center rounded-full", isActive && "bg-primary-soft")}
                >
                  <Icon aria-hidden="true" className="size-6" strokeWidth={isActive ? 2.25 : 2} />
                  {showCount && <PendingCounter count={pendingCount} className="absolute -right-0.5 -top-1" />}
                </span>
                {/* I-06: sem `aria-label` — o nome é o rótulo visível + o total em `sr-only`
                    DEPOIS dele ("Aprovações, 2 pendências"); o número da pílula é `aria-hidden` */}
                <span>
                  {t(labelKey)}
                  {showCount && (
                    <span className="sr-only">{t("comum:nav.pendingSuffix", { count: pendingCount })}</span>
                  )}
                </span>
              </Link>
            </li>
          );
        })}
      </ul>
    </nav>
  );
};

export default BottomNav;
