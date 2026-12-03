import { useContext } from "react";
import PlanContext from "../Contexts/PlanContext";

/** Acesso ao `PlanContext`. Lança fora do `PlanProvider`. */
export const usePlan = () => {
  const context = useContext(PlanContext);
  if (!context) throw new Error("usePlan must be used within a PlanProvider");
  return context;
};

export default usePlan;
