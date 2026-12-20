import { useContext } from "react";
import HolidayContext from "../Contexts/HolidayContext";

/** Acesso ao `HolidayContext`. Lança fora do `HolidayProvider`. */
export const useHolidays = () => {
  const context = useContext(HolidayContext);
  if (!context) throw new Error("useHolidays must be used within a HolidayProvider");
  return context;
};

export default useHolidays;
