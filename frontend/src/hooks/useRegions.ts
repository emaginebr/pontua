import { useContext } from "react";
import RegionContext from "../Contexts/RegionContext";

/** Acesso ao `RegionContext`. Lança fora do `RegionProvider`. */
export const useRegions = () => {
  const context = useContext(RegionContext);
  if (!context) throw new Error("useRegions must be used within a RegionProvider");
  return context;
};

export default useRegions;
