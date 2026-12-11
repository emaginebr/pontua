import { Navigate, useLocation } from "react-router-dom";
import NotFoundPage from "../pages/NotFoundPage";
import { translateLegacyPath } from "./legacy";

/**
 * Endereço antigo (feature 009, contracts/ui-routes.md §2, research R-02): troca pelo endereço
 * novo com `replace` (o antigo não fica no histórico), preservando o fragmento (`#token=…`) e o
 * `state`. Montado fora das guardas: a guarda roda no endereço novo (antigo protegido sem sessão →
 * novo → `/login` com `state.from` novo). Sem regra para o caminho → página não encontrada. Chunk
 * próprio, fora do precache (`vite.config.ts`).
 */
const LegacyRedirect = () => {
  const location = useLocation();
  const target = translateLegacyPath(`${location.pathname}${location.search}${location.hash}`);
  if (target === null) return <NotFoundPage />;
  return <Navigate to={target} replace state={location.state as unknown} />;
};

export default LegacyRedirect;
