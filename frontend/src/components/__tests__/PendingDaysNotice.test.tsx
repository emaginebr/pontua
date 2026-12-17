import { screen, waitFor } from "@testing-library/react";
import { PendingDaysNotice } from "../PendingDaysNotice";
import { QUERY, paths } from "../../routes/paths";
import { jsonResponse, mockFetch, networkError } from "../../test/fetchMock";
import type { MockHandler } from "../../test/fetchMock";
import { TODAY, dayRecord } from "../../test/fixtures";
import { axeInAct, companyInfo, companySummary, memberInfo, renderRouteReady, seedSession } from "../../test/renderWithProviders";
import type { DayIssue, DayRecord } from "../../types/punch";
import { addDays } from "../../utils/dateTime";
import { pendingWindow } from "../../utils/pendingWindow";

const WINDOW = pendingWindow(TODAY);

const issueDays = (...issues: DayIssue[]): DayRecord[] =>
  issues.map((issue, index) => dayRecord({ date: addDays(TODAY, -(index + 1)), issue }));

const setup = async (response: MockHandler | ReturnType<typeof jsonResponse>) => {
  seedSession();
  const api = mockFetch([
    { method: "GET", url: "/api/companies", response: jsonResponse([companySummary()]) },
    { method: "GET", url: "/api/companies/3", response: jsonResponse(companyInfo()) },
    { method: "GET", url: "/api/companies/3/members/me", response: jsonResponse(memberInfo()) },
    { method: "GET", url: "/api/companies/3/punches/me", response },
  ]);
  const view = await renderRouteReady(<PendingDaysNotice todayYmd={TODAY} />);
  await waitFor(() => expect(api.requestsTo("/api/companies/3/punches/me", "GET").length).toBeGreaterThan(0));
  return { api, view };
};

describe("PendingDaysNotice (feature 011)", () => {
  it("pede punches/me com filter=issues na janela de 30 dias até ontem", async () => {
    const { api } = await setup(jsonResponse([]));
    const path = api.requestsTo("/api/companies/3/punches/me", "GET")[0]?.path ?? "";
    const query = new URLSearchParams(path.split("?")[1]);
    expect(query.get("filter")).toBe("issues");
    expect(query.get("start")).toBe(WINDOW.start);
    expect(query.get("end")).toBe(WINDOW.end);
  });

  it("não renderiza com 0 dias", async () => {
    await setup(jsonResponse([]));
    // Dá tempo da resposta chegar antes de afirmar a ausência
    await new Promise((resolve) => setTimeout(resolve, 20));
    expect(screen.queryByTestId("pending-days-notice")).not.toBeInTheDocument();
    expect(screen.queryByText(/com pendência/)).not.toBeInTheDocument();
  });

  it("não renderiza sem dado (falha de rede e sem cache)", async () => {
    await setup(networkError);
    await new Promise((resolve) => setTimeout(resolve, 20));
    expect(screen.queryByTestId("pending-days-notice")).not.toBeInTheDocument();
  });

  it("1 dia → singular", async () => {
    await setup(jsonResponse(issueDays("missing")));
    expect(await screen.findByText("1 dia com pendência")).toBeInTheDocument();
  });

  it("3 dias → plural, link para o histórico filtrado com a janela e alvo de 44 px, sem violações", async () => {
    const { view } = await setup(jsonResponse(issueDays("missing", "incomplete", "pending")));
    expect(await screen.findByText("3 dias com pendência")).toBeInTheDocument();

    const link = screen.getByRole("link", { name: /Ver dias com pendência/ });
    expect(link).toHaveAttribute(
      "href",
      paths.history({ [QUERY.filter]: "issues", [QUERY.start]: WINDOW.start, [QUERY.end]: WINDOW.end }),
    );
    expect(link.className).toMatch(/min-h-touch|min-h-control-sm/);
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });
});
