import { screen, within } from "@testing-library/react";
import MembersPage from "../MembersPage";
import { jsonResponse, mockFetch } from "../../test/fetchMock";
import { setMatchMedia } from "../../test/matchMedia";
import {
  axeInAct,
  companyInfo,
  companySummary,
  memberInfo,
  myAccessInfo,
  renderRouteReady,
  seedSession,
} from "../../test/renderWithProviders";
import { DESKTOP_QUERY } from "../../hooks/useMediaQuery";
import type { MyAccessInfo } from "../../types/company";
import type { MemberInfo } from "../../types/member";
import { ROUTE_PATTERNS, paths } from "../../routes/paths";

const members = [
  memberInfo(),
  memberInfo({
    memberId: 15,
    userId: 22,
    name: "Bruno Carvalho de Albuquerque Figueiredo",
    email: "bruno@ex.com",
    isOwner: false,
    position: { positionId: 4, name: "Atendente" },
    joinedAt: "2026-11-03T12:00:00Z",
  }),
];

const setup = async (list: MemberInfo[] = members, access?: MyAccessInfo) => {
  seedSession();
  mockFetch([
    {
      method: "GET",
      url: "/api/companies",
      response: jsonResponse([
        companySummary(access ? { isOwner: access.isOwner, managesTeams: access.managedTeams.length > 0, memberId: access.memberId } : {}),
      ]),
    },
    { method: "GET", url: "/api/companies/3", response: jsonResponse(companyInfo(access ? { myAccess: access } : {})) },
    { method: "GET", url: "/api/companies/3/members/me", response: jsonResponse(memberInfo()) },
    { method: "GET", url: "/api/companies/3/members", response: jsonResponse(list) },
    { method: "GET", url: "/api/companies/3/positions", response: jsonResponse([]) },
    { method: "GET", url: "/api/companies/3/teams", response: jsonResponse([]) },
  ]);
  const view = await renderRouteReady(<MembersPage />, { path: ROUTE_PATTERNS.members, initialEntry: paths.members() });
  await screen.findByText("Bruno Carvalho de Albuquerque Figueiredo");
  return view;
};

describe("MembersPage", () => {
  it("celular: nome quebra linha (sem reticências), mostra (você), papel e 'desde' em linha própria (B-03)", async () => {
    const view = await setup();

    expect(screen.queryByRole("table")).not.toBeInTheDocument();
    const name = screen.getByText("Bruno Carvalho de Albuquerque Figueiredo");
    expect(name).toHaveClass("break-words");
    expect(name).not.toHaveClass("truncate");
    expect(screen.getByText("(você)")).toBeInTheDocument();
    expect(screen.getByText("desde 03/11/2026")).toBeInTheDocument();
    expect(view.container.querySelector(".truncate")).toBeNull();
    expect(screen.getByRole("link", { name: /Bruno Carvalho de Albuquerque Figueiredo/ })).toHaveAttribute(
      "href",
      paths.member(15),
    );
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("celular: legenda \"Cargo · Equipes\" (equipes unidas por vírgula; sem equipe: \"sem equipe\") (A-9)", async () => {
    const [owner, bruno] = members as [MemberInfo, MemberInfo];
    await setup([
      owner,
      {
        ...bruno,
        teams: [
          { teamId: 3, name: "Suporte" },
          { teamId: 7, name: "Vendas" },
        ],
      },
    ]);

    const item = screen.getByRole("link", { name: /Bruno Carvalho de Albuquerque Figueiredo/ });
    expect(within(item).getByText("Atendente · Suporte, Vendas")).toBeInTheDocument();
    const ownerItem = screen.getByRole("link", { name: /Ana Silva/ });
    expect(within(ownerItem).getByText("Responsável · sem equipe")).toBeInTheDocument();
    // Só o gerente ganha o subtítulo "Colaboradores da …"
    expect(screen.queryByText(/^Colaboradores da/)).not.toBeInTheDocument();
  });

  it("gerente de duas equipes: subtítulo \"Colaboradores da Loja Centro e da Loja Norte\", sem violações (A-9)", async () => {
    const [, bruno] = members as [MemberInfo, MemberInfo];
    const access = myAccessInfo({
      memberId: 30,
      isOwner: false,
      managedTeams: [
        { teamId: 3, name: "Loja Centro" },
        { teamId: 7, name: "Loja Norte" },
      ],
    });
    const view = await setup([{ ...bruno, teams: [{ teamId: 7, name: "Loja Norte" }] }], access);

    expect(screen.getByText("Colaboradores da Loja Centro e da Loja Norte")).toBeInTheDocument();
    expect(screen.getByText("Atendente · Loja Norte")).toBeInTheDocument();
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("computador: tabela Nome · Cargo · Equipes · Papel · Desde · Situação com link para o detalhe (I-17, A-9)", async () => {
    setMatchMedia((query) => query === DESKTOP_QUERY);
    const [owner, bruno] = members as [MemberInfo, MemberInfo];
    const view = await setup([owner, { ...bruno, teams: [{ teamId: 3, name: "Suporte" }] }]);

    const table = screen.getByRole("table", { name: "Membros da empresa" });
    const headers = within(table)
      .getAllByRole("columnheader")
      .map((cell) => cell.textContent);
    expect(headers).toEqual(["Nome", "Cargo", "Equipes", "Papel", "Desde", "Situação"]);
    const rows = within(table).getAllByRole("row").slice(1);
    expect(rows).toHaveLength(2);
    const brunoRow = rows.find((item) => within(item).queryByText("Atendente"));
    expect(brunoRow).toBeDefined();
    const row = within(brunoRow as HTMLElement);
    expect(row.getByRole("link", { name: "Bruno Carvalho de Albuquerque Figueiredo" })).toHaveAttribute(
      "href",
      paths.member(15),
    );
    expect(row.getByText("Suporte")).toBeInTheDocument();
    expect(row.getByText("Membro")).toBeInTheDocument();
    expect(row.getByText("03/11/2026")).toBeInTheDocument();
    expect(row.getByText("Ativo")).toBeInTheDocument();
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("quem gerencia ao menos uma equipe aparece com o papel \"Gerente\"", async () => {
    const [owner, bruno] = members as [MemberInfo, MemberInfo];
    await setup([owner, { ...bruno, managedTeams: [{ teamId: 3, name: "Suporte" }] }]);

    const item = screen.getByRole("link", { name: /Bruno Carvalho de Albuquerque Figueiredo/ });
    expect(within(item).getByText("Gerente")).toBeInTheDocument();
    expect(within(item).queryByText("Membro")).not.toBeInTheDocument();
  });
});
