import { screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { BareLayout } from "../BareLayout";
import { BrandHomeLink } from "../BrandHomeLink";
import { PublicLayout } from "../PublicLayout";
import { SignupLayout } from "../../pages/signup/SignupLayout";
import { ROUTE_PATTERNS, paths } from "../../routes/paths";
import { jsonResponse, mockFetch } from "../../test/fetchMock";
import { axeInAct, renderRouteReady, seedSession } from "../../test/renderWithProviders";

const APP_NAME = "Pontua — início do app";
const SITE_NAME = "Pontua — página inicial";

/** Com sessão o `CompanyProvider` carrega as empresas; sem sessão nenhuma chamada é feita. */
const withSession = (session: boolean) => {
  if (session) {
    seedSession();
    mockFetch([{ url: "/api/companies", response: jsonResponse([]) }]);
  } else {
    mockFetch([]);
  }
};

const SESSIONS: Array<[string, boolean, string, string]> = [
  ["sem sessão", false, SITE_NAME, paths.home()],
  ["com sessão", true, APP_NAME, paths.app()],
];

describe("BrandHomeLink (components.md §21.1, FR-005/FR-006)", () => {
  it.each(SESSIONS)("%s: destino e nome acessível conforme a sessão", async (_label, session, name, href) => {
    withSession(session);
    await renderRouteReady(<BrandHomeLink />, { path: ROUTE_PATTERNS.login, initialEntry: paths.login() });

    const link = screen.getByRole("link", { name });
    expect(link).toHaveAttribute("href", href);
    expect(link).not.toHaveAttribute("aria-current");
    // A imagem é decorativa: o nome vem só do `aria-label` do link
    expect(link.querySelector("img")).toHaveAttribute("alt", "");
  });

  it("marca a página atual quando já está no destino", async () => {
    withSession(false);
    await renderRouteReady(<BrandHomeLink />, { path: ROUTE_PATTERNS.home, initialEntry: paths.home() });

    expect(screen.getByRole("link", { name: SITE_NAME })).toHaveAttribute("aria-current", "page");
  });
});

describe("Logomarca-link nos layouts (feature 010)", () => {
  it.each(SESSIONS)("PublicLayout %s: logo do celular e selo do painel são links, sem violações de axe", async (_label, session, name, href) => {
    withSession(session);
    const { container } = await renderRouteReady(
      <PublicLayout headline="Ponto no celular" text="Texto" bullets={["Funciona sem internet"]}>
        <h1>Entrar</h1>
      </PublicLayout>,
      { path: ROUTE_PATTERNS.login, initialEntry: paths.login() },
    );

    const links = screen.getAllByRole("link", { name });
    // Celular (topo) + computador (selo do painel navy): o `aside` deixou de ser `aria-hidden`
    expect(links).toHaveLength(2);
    links.forEach((link) => expect(link).toHaveAttribute("href", href));
    expect(await axeInAct(container)).toHaveNoViolations();
  });

  it.each(SESSIONS)("SignupLayout %s: logomarca-link com o nome do produto dentro", async (_label, session, name, href) => {
    withSession(session);
    const { container } = await renderRouteReady(
      <SignupLayout step={1}>
        <h1 id="titulo-passo">Crie sua conta</h1>
      </SignupLayout>,
      { path: ROUTE_PATTERNS.signup, initialEntry: paths.signup() },
    );

    const links = screen.getAllByRole("link", { name });
    expect(links.length).toBeGreaterThan(0);
    links.forEach((link) => expect(link).toHaveAttribute("href", href));
    expect(await axeInAct(container)).toHaveNoViolations();
  });

  it("BareLayout com sessão: logomarca-link vai ao início do app", async () => {
    withSession(true);
    const { container } = await renderRouteReady(
      <BareLayout>
        <h1>Olá</h1>
      </BareLayout>,
      { path: ROUTE_PATTERNS.welcome, initialEntry: paths.welcome() },
    );

    expect(screen.getByRole("link", { name: APP_NAME })).toHaveAttribute("href", paths.app());
    expect(await axeInAct(container)).toHaveNoViolations();
  });
});
