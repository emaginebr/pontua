import { useContext } from "react";
import TeamContext from "../Contexts/TeamContext";

/** Acesso ao `TeamContext`. Lança fora do `TeamProvider`. */
export const useTeam = () => {
  const context = useContext(TeamContext);
  if (!context) throw new Error("useTeam must be used within a TeamProvider");
  return context;
};

export default useTeam;
