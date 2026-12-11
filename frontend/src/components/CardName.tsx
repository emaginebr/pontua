import { useTranslation } from "react-i18next";
import "../i18n/pagamento";
import type { CardInfo } from "../types/payment";
import { CARD_DOTS, brandName } from "../utils/cardDisplay";

/**
 * "Visa •••• 4242" lido como "Visa final 4242" (components.md §19.1): os pontos ficam fora da
 * leitura e o leitor de tela ouve "final".
 */
export const CardName = ({ card }: { card: CardInfo }) => {
  const { t } = useTranslation();
  return (
    <>
      {brandName(card.brand) ?? t("pagamento:card.genericBrand")}{" "}
      <span aria-hidden="true">{CARD_DOTS}</span>
      <span className="sr-only">{t("pagamento:card.lastDigits")}</span> <span className="tabular-nums">{card.last4}</span>
    </>
  );
};

export default CardName;
