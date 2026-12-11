import type { ReactNode } from "react";
import { Link, useNavigate } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { LogIn, LogOut } from "lucide-react";
import "../../i18n/cadastro";
import { Button } from "../../components/Button";
import { buttonClasses } from "../../components/buttonStyles";
import { PublicLayout } from "../../components/PublicLayout";
import { SkipLink } from "../../components/SkipLink";
import { useAuth } from "../../hooks/useAuth";
import { useIsDesktop } from "../../hooks/useMediaQuery";
import { paths } from "../../routes/paths";
import { LOGO_HEIGHT, LOGO_SRC, LOGO_SYMBOL_SRC, LOGO_WIDTH } from "../../utils/assets";
import { cn } from "../../utils/cn";
import { SignupStepper } from "./SignupStepper";
import type { SignupStep } from "./SignupStepper";

export interface SignupLayoutProps {
  step: SignupStep;
  /** Grátis escolhido: passo 5 "Não se aplica" */
  skipPayment?: boolean;
  /**
   * Cadastro vindo de um convite (`/signup?invite=…`, R-09): moldura pública normal, sem
   * stepper (só passos 1–2)
   */
  invite?: boolean;
  /** Conteúdo até 720 px (passo 4) em vez de 480 px */
  wide?: boolean;
  /**
   * ≥ 1024 px: conteúdo alinhado ao topo em vez de centralizado na vertical (passos 4 e 5,
   * §17.1), para a tela não "pular" quando a altura do conteúdo muda
   */
  top?: boolean;
  /** Query preservada no "Entrar" do passo 1 (`?plan&period`, feature 006) */
  signInSearch?: string;
  children: ReactNode;
}

const ON_DARK_LINK = "inline-flex min-h-touch items-center gap-1.5 font-bold text-white underline underline-offset-2";

/**
 * Casca das rotas do assistente de cadastro (components.md §17.1). < 1024 px: barra superior
 * branca (logo, "Entrar"/"Sair") + `SignupStepper compact`. ≥ 1024 px: o painel navy das telas
 * públicas vira o trilho das etapas (`rail`), com "Entrar"/"Sair" no pé. "Sair" encerra a sessão
 * sem confirmação: a conta e o que já foi feito ficam salvos (FR-011).
 */
export const SignupLayout = ({
  step,
  skipPayment = false,
  invite = false,
  wide = false,
  top = false,
  signInSearch = "",
  children,
}: SignupLayoutProps) => {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const { isAuthenticated, logout } = useAuth();
  const desktop = useIsDesktop();

  if (invite) {
    return (
      <PublicLayout
        headline={t("convites:public.brandHeadline")}
        text={t("convites:public.brandText")}
        bullets={[t("auth:brand.offline"), t("convites:public.brandHistory")]}
      >
        {children}
      </PublicLayout>
    );
  }

  const signOut = () => {
    logout();
    navigate(paths.login(), { replace: true });
  };

  const account = isAuthenticated ? (
    desktop ? (
      <button type="button" className={ON_DARK_LINK} onClick={signOut}>
        <LogOut aria-hidden="true" className="size-4" />
        {t("cadastro:layout.signOut")}
      </button>
    ) : (
      <Button variant="tertiary" size="sm" icon={<LogOut aria-hidden="true" className="size-4" />} onClick={signOut}>
        {t("cadastro:layout.signOut")}
      </Button>
    )
  ) : (
    <Link
      to={{ pathname: paths.login(), search: signInSearch }}
      className={desktop ? ON_DARK_LINK : buttonClasses({ variant: "tertiary", size: "sm" })}
    >
      <LogIn aria-hidden="true" className="size-4" />
      {t("cadastro:layout.signIn")}
    </Link>
  );

  return (
    <div className="flex min-h-dvh bg-bg">
      <SkipLink />
      {desktop && (
        <aside className="on-dark flex w-[46%] flex-col gap-10 bg-[linear-gradient(160deg,var(--pt-brand-navy),var(--pt-brand-navy-2))] px-14 py-12 text-on-dark">
          <div className="self-start rounded-lg bg-surface px-[18px] py-3.5">
            <img src={LOGO_SRC} alt={t("comum:appName")} width={LOGO_WIDTH} height={LOGO_HEIGHT} className="block h-11 w-auto" />
          </div>
          <div>
            <h2 className="text-[1.5rem] leading-8 font-[750] text-white">{t("cadastro:stepper.railTitle")}</h2>
            <p className="mt-1 text-body-sm text-on-dark-muted">{t("cadastro:stepper.railLead")}</p>
          </div>
          <SignupStepper variant="rail" current={step} skipPayment={skipPayment} />
          <p className="mt-auto flex flex-wrap items-center gap-x-1.5 text-body-sm text-on-dark-muted">
            {!isAuthenticated && t("cadastro:layout.hasAccount")}
            {account}
          </p>
        </aside>
      )}
      <div className="flex min-w-0 flex-1 flex-col">
        {!desktop && (
          <>
            <header className="flex h-14 items-center gap-2 border-b border-separator bg-surface pr-2 pl-4">
              <img src={LOGO_SYMBOL_SRC} alt="" width={28} height={28} className="size-7" />
              <span className="flex-1 text-body-sm font-bold text-text">{t("comum:appName")}</span>
              {account}
            </header>
            <SignupStepper variant="compact" current={step} skipPayment={skipPayment} />
          </>
        )}
        <main
          id="conteudo"
          tabIndex={-1}
          className={cn(
            "flex flex-1 flex-col items-center px-4 pt-6 pb-8 lg:p-12",
            top ? "lg:justify-start" : "lg:justify-center",
          )}
        >
          <div className={cn("flex w-full flex-col gap-4", wide ? "max-w-[720px]" : "max-w-[480px]")}>{children}</div>
        </main>
      </div>
    </div>
  );
};

export default SignupLayout;
