import { Link } from "react-router-dom";
import { Trans, useTranslation } from "react-i18next";
import "../i18n/gestao";
import { useRole } from "../hooks/useRole";
import { paths } from "../routes/paths";

/**
 * Ajuda do campo de cargo quando não há cargo ativo (escolha de cargo lista só `status=active` —
 * components.md §13.12): "Nenhum cargo ativo. Desarquive ou crie um cargo em Cargos." com link
 * para o responsável (a tela de cargos é só dele).
 */
export const NoActivePositionsHelp = () => {
  const { t } = useTranslation();
  const { isOwner } = useRole();
  if (!isOwner) return <>{t("cargos:noActive.text")}</>;
  return (
    <Trans
      t={t}
      i18nKey="cargos:noActive.withLink"
      components={{ link: <Link to={paths.positions()} className="inline-hit font-[650] text-primary underline underline-offset-2 active:bg-primary-soft" /> }}
    />
  );
};

export default NoActivePositionsHelp;
