import { PENDING_WINDOW_DAYS, pendingWindow } from "../pendingWindow";

describe("pendingWindow (feature 011, R-04)", () => {
  it("vai de hoje-30 a ontem", () => {
    expect(pendingWindow("2026-12-17")).toEqual({ start: "2026-11-17", end: "2026-12-16" });
    expect(PENDING_WINDOW_DAYS).toBe(30);
  });

  it("atravessa virada de mês e de ano", () => {
    expect(pendingWindow("2027-01-01")).toEqual({ start: "2026-12-02", end: "2026-12-31" });
  });

  it("atravessa fevereiro (ano bissexto e comum)", () => {
    expect(pendingWindow("2028-03-01")).toEqual({ start: "2028-01-31", end: "2028-02-29" });
    expect(pendingWindow("2027-03-01")).toEqual({ start: "2027-01-30", end: "2027-02-28" });
  });

  it("não depende do fuso do aparelho (aritmética de calendário)", () => {
    const { start, end } = pendingWindow("2026-03-08");
    expect(start).toBe("2026-02-06");
    expect(end).toBe("2026-03-07");
  });
});
