import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import PlanPage from "../PlanPage";
import { codedErrorResponse, emptyResponse, jsonResponse, mockFetch } from "../../test/fetchMock";
import type { MockRoute } from "../../test/fetchMock";
import {
  axeInAct,
  companyInfo,
  companySummary,
  memberInfo,
  myAccessInfo,
  planSummary,
  renderRouteReady,
  seedSession,
} from "../../test/renderWithProviders";
import { paymentsCapability } from "../../test/fixtures";
import type { PlanCatalogItem, PlanChangeInfo, PlanOverview, SubscriptionInfo } from "../../types/plan";
import { attachCompany, readPlanIntent, savePlanIntent } from "../../utils/planIntent";
import { QUERY_VALUES, ROUTE_PATTERNS, paths } from "../../routes/paths";

const PLANS: PlanCatalogItem[] = [
  { code: "free", name: "Grátis", order: 0, maxTeams: 0, maxMembers: 10, monthlyCents: 0, yearlyCents: 0, yearlyDiscountPercent: 0 },
  { code: "team", name: "Equipe", order: 1, maxTeams: 5, maxMembers: 30, monthlyCents: 3990, yearlyCents: 39900, yearlyDiscountPercent: 16.7 },
  { code: "business", name: "Empresa", order: 2, maxTeams: 15, maxMembers: 100, monthlyCents: 9990, yearlyCents: 95900, yearlyDiscountPercent: 20 },
  { code: "unlimited", name: "Ilimitado", order: 3, maxTeams: null, maxMembers: null, monthlyCents: 24990, yearlyCents: 224900, yearlyDiscountPercent: 25 },
];

/** Catálogo com o limite de cargos (adendo 2026-12-02): 3, 10, 25, ilimitado. */
const PLANS_WITH_POSITIONS: PlanCatalogItem[] = PLANS.map((plan, index) => ({
  ...plan,
  maxPositions: [3, 10, 25, null][index] ?? null,
}));

const FREE_SUBSCRIPTION: SubscriptionInfo = {
  plan: "free",
  billingPeriod: null,
  currentPeriodStart: "2026-12-01",
  currentPeriodEnd: null,
  paymentMethod: null,
  card: null,
  renewalPaymentRequired: false,
  blocked: null,
  scheduledChange: null,
};

const BUSINESS_MONTHLY: SubscriptionInfo = {
  plan: "business",
  billingPeriod: "monthly",
  currentPeriodStart: "2026-12-02",
  currentPeriodEnd: "2027-01-02",
  paymentMethod: "pix",
  card: null,
  renewalPaymentRequired: false,
  blocked: null,
  scheduledChange: null,
};

const overview = (overrides: Partial<PlanOverview> = {}): PlanOverview => ({
  paymentMode: "simulated",
  payments: paymentsCapability(),
  plans: PLANS,
  subscription: FREE_SUBSCRIPTION,
  usage: { members: 7, reservedSeats: 1, teams: 0 },
  limits: { maxTeams: 0, maxMembers: 10 },
  overLimit: false,
  canManage: true,
  pendingPayment: null,
  savedCard: null,
  billingProfileComplete: true,
  ...overrides,
});

/** Troca vinda do cadastro: `/company/plan/change?plan=…&period=…&origin=signup`. */
const signupChange = (plan: string, period: string): string =>
  paths.planChange({ plan, period, origin: QUERY_VALUES.originSignup });

const setup = async (data: PlanOverview, routes: MockRoute[] = [], isOwner = true, entry: string = paths.plan()) => {
  seedSession();
  const api = mockFetch([
    ...routes,
    { method: "GET", url: "/api/companies", response: jsonResponse([companySummary({ isOwner })]) },
    {
      method: "GET",
      url: "/api/companies/3",
      response: jsonResponse(
        companyInfo({ myAccess: myAccessInfo({ isOwner }), plan: planSummary({ code: "free", name: "Grátis" }) }),
      ),
    },
    { method: "GET", url: "/api/companies/3/members/me", response: jsonResponse(memberInfo({ isOwner })) },
    { method: "GET", url: "/api/companies/3/plan", response: jsonResponse(data) },
  ]);
  const user = userEvent.setup();
  // A `PlanPage` atende as três rotas do plano (como em `routes.tsx`): a troca e o "pagar" abrem o modal
  const view = await renderRouteReady(<PlanPage />, {
    path: ROUTE_PATTERNS.plan,
    initialEntry: entry,
    extraRoutes: [
      { path: ROUTE_PATTERNS.planChange, element: <PlanPage /> },
      { path: ROUTE_PATTERNS.planPay, element: <PlanPage /> },
    ],
  });
  // `hidden`: em `/company/plan/change` o modal pode abrir junto e esconder a página dos leitores de tela
  await screen.findByRole("heading", { level: 2, name: isOwner ? "Seu plano" : "Plano da empresa", hidden: true });
  return { api, user, view };
};

const card = (name: string): HTMLElement => screen.getByRole("article", { name });

describe("PlanPage", () => {
  it("responsável no Grátis: aviso simulado, uso, vigência e cartões mensais, sem violações", async () => {
    const { view } = await setup(overview());

    expect(screen.getByRole("note")).toHaveTextContent("Pagamento simulado: nenhuma cobrança é feita.");
    expect(screen.getByText("Sem vencimento")).toBeInTheDocument();
    expect(screen.getByRole("group", { name: "Colaboradores: 7 de 10 usados, 1 vaga reservada em convite" })).toBeInTheDocument();
    expect(screen.getByText("Sem equipes neste plano")).toBeInTheDocument();

    expect(within(card("Grátis")).getByText("Plano atual")).toBeInTheDocument();
    // Centralizado e com a altura do botão (REVIEW T050, A-5)
    expect(within(card("Grátis")).getByText("Seu plano hoje")).toHaveClass("text-center", "min-h-12");
    expect(screen.getByRole("heading", { level: 2, name: "Escolha o plano" })).toBeInTheDocument();
    expect(within(card("Equipe")).getByText("R$ 39,90")).toBeInTheDocument();
    expect(within(card("Ilimitado")).getByText("Colaboradores ilimitados")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Fazer upgrade para o plano Empresa, mensal" })).toBeInTheDocument();
    expect(screen.getByRole("radio", { name: /^Mensal/ })).toHaveAttribute("aria-checked", "true");
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("seletor de periodicidade operável por teclado mostra os preços anuais e o equivalente mensal", async () => {
    const { user } = await setup(overview());

    const monthly = screen.getByRole("radio", { name: /^Mensal/ });
    expect(monthly).toHaveAttribute("tabindex", "0");
    expect(screen.getByRole("radio", { name: /^Anual/ })).toHaveAttribute("tabindex", "-1");
    // Selo numa linha, embaixo do rótulo no celular (A-7)
    expect(within(screen.getByRole("radio", { name: /^Anual/ })).getByText("economize até 25%")).toHaveClass("whitespace-nowrap");
    monthly.focus();
    await user.keyboard("{ArrowRight}");

    const yearly = screen.getByRole("radio", { name: /^Anual/ });
    expect(yearly).toHaveAttribute("aria-checked", "true");
    expect(yearly).toHaveFocus();
    expect(screen.getByTestId("location")).toHaveTextContent(paths.plan({ period: "yearly" }));
    expect(within(card("Empresa")).getByText("R$ 959,00")).toBeInTheDocument();
    expect(within(card("Empresa")).getByText("equivale a R$ 79,92/mês")).toBeInTheDocument();
    expect(within(card("Empresa")).getByText("economize 20%")).toBeInTheDocument();
    expect(within(card("Ilimitado")).getByText("R$ 2.249,00")).toBeInTheDocument();
    expect(within(card("Equipe")).getByText("economize 16,7%")).toBeInTheDocument();
    // O Grátis não tem periodicidade
    expect(within(card("Grátis")).getByText("R$ 0")).toBeInTheDocument();

    // Circular: seta de novo volta ao mensal
    await user.keyboard("{ArrowRight}");
    expect(screen.getByRole("radio", { name: /^Mensal/ })).toHaveAttribute("aria-checked", "true");
  });

  it("upgrade: confirma no modal com o valor e o aviso simulado, avisa e recarrega a empresa", async () => {
    const upgraded = overview({
      subscription: {
        plan: "team",
        billingPeriod: "yearly",
        currentPeriodStart: "2026-12-02",
        currentPeriodEnd: "2027-12-02",
        paymentMethod: "pix",
        card: null,
        renewalPaymentRequired: false,
        blocked: null,
        scheduledChange: null,
      },
      limits: { maxTeams: 5, maxMembers: 30 },
    });
    const { api, user } = await setup(
      overview(),
      [{ method: "POST", url: "/api/companies/3/plan/change", response: jsonResponse({ result: "applied", overview: upgraded }) }],
      true,
      paths.plan({ period: "yearly" }),
    );
    const companyLoads = api.requestsTo("/api/companies/3", "GET").length;

    await user.click(screen.getByRole("button", { name: "Fazer upgrade para o plano Equipe, anual" }));
    const dialog = await screen.findByRole("dialog", { name: "Fazer upgrade para o plano Equipe" });
    // Resumo em bloco `surface-2` (A-6); a descrição fica só para leitores de tela (A-8)
    expect(within(dialog).getByLabelText("Resumo da troca")).toHaveClass("bg-surface-2", "rounded-control");
    expect(dialog).toHaveAccessibleDescription("O pagamento é feito agora e o novo plano vale na hora.");
    expect(within(dialog).getByText("O pagamento é feito agora e o novo plano vale na hora.")).toHaveClass("sr-only");
    expect(within(dialog).getByText("R$ 399,00 por ano")).toBeInTheDocument();
    expect(within(dialog).getByText("equivale a R$ 33,25/mês")).toBeInTheDocument();
    expect(within(dialog).getByText(/^Agora — vigência até \d{2}\/\d{2}\/\d{4}$/)).toBeInTheDocument();
    expect(within(dialog).getByText("Até 5 equipes e 30 colaboradores")).toBeInTheDocument();
    expect(within(dialog).getByRole("note")).toHaveTextContent("Pagamento simulado");
    const confirm = within(dialog).getByRole("button", { name: "Confirmar" });
    await waitFor(() => expect(confirm).toHaveFocus());
    expect(await axeInAct(dialog)).toHaveNoViolations();

    await user.click(confirm);

    expect(await screen.findByText("Plano alterado para Equipe.")).toBeInTheDocument();
    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(api.requestsTo("/api/companies/3/plan/change", "POST")[0]?.body).toEqual({ plan: "team", billingPeriod: "yearly" });
    expect(within(card("Equipe")).getByText("Plano atual")).toBeInTheDocument();
    expect(screen.getByText("Renova em 02/12/2027")).toBeInTheDocument();
    await waitFor(() => expect(api.requestsTo("/api/companies/3", "GET").length).toBeGreaterThan(companyLoads));
  });

  it("pagamento recusado: o modal continua aberto com o erro em linha", async () => {
    const { user } = await setup(overview(), [
      {
        method: "POST",
        url: "/api/companies/3/plan/change",
        response: codedErrorResponse(402, "Pagamento não aprovado. Tente novamente.", "payment_refused"),
      },
    ]);

    await user.click(screen.getByRole("button", { name: "Fazer upgrade para o plano Empresa, mensal" }));
    const dialog = await screen.findByRole("dialog", { name: "Fazer upgrade para o plano Empresa" });
    await user.click(within(dialog).getByRole("button", { name: "Confirmar" }));

    expect(await within(dialog).findByRole("alert")).toHaveTextContent("Pagamento não aprovado. Tente novamente.");
    expect(screen.getByRole("dialog", { name: "Fazer upgrade para o plano Empresa" })).toBeInTheDocument();
    expect(within(dialog).getByRole("button", { name: "Confirmar" })).toBeEnabled();
    // Nada mudou: o Grátis continua o plano atual (cartão atrás do modal, oculto para leitores de tela)
    expect(within(screen.getByRole("article", { name: "Grátis", hidden: true })).getByText("Plano atual")).toBeInTheDocument();
  });

  it("não responsável vê o plano sem ações, com a explicação e sem histórico", async () => {
    const { view } = await setup(overview({ canManage: false }), [], false);

    expect(screen.getByText("Só o responsável pela empresa pode trocar o plano.")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /^Fazer upgrade/ })).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /^Mudar/ })).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Histórico de trocas" })).not.toBeInTheDocument();
    // Título da grade sem convite a uma ação que esta pessoa não pode fazer (A-9)
    expect(screen.getByRole("heading", { level: 2, name: "Planos" })).toBeInTheDocument();
    expect(screen.queryByRole("heading", { level: 2, name: "Escolha o plano" })).not.toBeInTheDocument();
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("downgrade bloqueado: abre direto com a diferença e os links, sem chamar a API", async () => {
    const { api, user } = await setup(
      overview({ subscription: BUSINESS_MONTHLY, usage: { members: 37, reservedSeats: 3, teams: 7 }, limits: { maxTeams: 15, maxMembers: 100 } }),
    );

    await user.click(screen.getByRole("button", { name: "Mudar para o plano Equipe, mensal" }));
    const dialog = await screen.findByRole("dialog", { name: "Ainda não dá para mudar para o plano Equipe" });

    expect(within(dialog).getByRole("alert")).toHaveTextContent(
      "Exclua 2 equipes e desative 10 colaboradores ou revogue convites para mudar para o plano Equipe.",
    );
    expect(within(dialog).getByText("Hoje são 7; o plano Equipe permite 5.")).toBeInTheDocument();
    expect(within(dialog).getByText("Hoje são 37 e 3 vagas em convites; o plano permite 30.")).toBeInTheDocument();
    expect(within(dialog).getByRole("link", { name: "Ir para Equipes" })).toHaveAttribute("href", paths.teams());
    expect(within(dialog).getByRole("link", { name: "Ir para Membros" })).toHaveAttribute("href", paths.members());
    expect(within(dialog).getByRole("link", { name: "Revogar convites" })).toHaveAttribute("href", paths.invitations());
    expect(within(dialog).queryByRole("button", { name: "Confirmar" })).not.toBeInTheDocument();
    // Foco inicial no "Fechar" do rodapé (o último; o primeiro é o X do canto)
    const closeButtons = within(dialog).getAllByRole("button", { name: "Fechar" });
    await waitFor(() => expect(closeButtons[closeButtons.length - 1]).toHaveFocus());
    expect(await axeInAct(dialog)).toHaveNoViolations();
    expect(api.requestsTo("/api/companies/3/plan/change", "POST")).toHaveLength(0);
  });

  it("downgrade recusado pelo servidor (422 com gap) mostra o bloqueio no modal", async () => {
    const { user } = await setup(
      overview({ subscription: BUSINESS_MONTHLY, usage: { members: 20, reservedSeats: 0, teams: 3 }, limits: { maxTeams: 15, maxMembers: 100 } }),
      [
        {
          method: "POST",
          url: "/api/companies/3/plan/change",
          response: codedErrorResponse(422, "Desative 1 colaborador para mudar para o plano Equipe.", "plan_downgrade_blocked", {
            teamsToRemove: 0,
            membersToDeactivate: 1,
            seatsInInvitations: 0,
          }),
        },
      ],
    );

    await user.click(screen.getByRole("button", { name: "Mudar para o plano Equipe, mensal" }));
    const dialog = await screen.findByRole("dialog", { name: "Mudar para o plano Equipe" });
    await user.click(within(dialog).getByRole("button", { name: "Confirmar" }));

    expect(await screen.findByRole("dialog", { name: "Ainda não dá para mudar para o plano Equipe" })).toBeInTheDocument();
    expect(screen.getByRole("alert")).toHaveTextContent("Desative 1 colaborador para mudar para o plano Equipe.");
    expect(screen.getByRole("link", { name: "Ir para Membros" })).toBeInTheDocument();
    expect(screen.queryByRole("link", { name: "Revogar convites" })).not.toBeInTheDocument();
  });

  it("downgrade dentro dos limites fica agendado para o fim do período", async () => {
    const scheduled = overview({
      subscription: { ...BUSINESS_MONTHLY, scheduledChange: { plan: "team", billingPeriod: "monthly", effectiveAt: "2027-01-02" } },
      usage: { members: 8, reservedSeats: 0, teams: 3 },
      limits: { maxTeams: 5, maxMembers: 30 },
    });
    const { api, user } = await setup(
      overview({ subscription: BUSINESS_MONTHLY, usage: { members: 8, reservedSeats: 0, teams: 3 }, limits: { maxTeams: 15, maxMembers: 100 } }),
      [{ method: "POST", url: "/api/companies/3/plan/change", response: jsonResponse({ result: "scheduled", overview: scheduled }) }],
    );
    expect(screen.getByText("Renova em 02/01/2027")).toBeInTheDocument();
    // Rótulo visível curto, numa linha (A-5); o nome acessível traz plano e período
    const downgrade = screen.getByRole("button", { name: "Mudar para o plano Equipe, mensal" });
    expect(downgrade).toHaveTextContent("Mudar para Equipe");
    expect(within(downgrade).getByText("Mudar para Equipe")).toHaveClass("whitespace-nowrap");
    expect(screen.getByRole("button", { name: "Mudar para o plano Grátis" })).toHaveTextContent("Mudar para Grátis");

    await user.click(downgrade);
    const dialog = await screen.findByRole("dialog", { name: "Mudar para o plano Equipe" });
    expect(within(dialog).getByText("Em 02/01/2027, no fim do período já pago")).toBeInTheDocument();
    expect(within(dialog).getByText(/Novos cadastros já ficam limitados a 5 equipes e 30 colaboradores\./)).toBeInTheDocument();
    await user.click(within(dialog).getByRole("button", { name: "Confirmar" }));

    expect(await screen.findByText("Mudança agendada para 02/01/2027.")).toBeInTheDocument();
    expect(api.requestsTo("/api/companies/3/plan/change", "POST")[0]?.body).toEqual({ plan: "team", billingPeriod: "monthly" });
    expect(screen.getByText("Muda para Equipe em 02/01/2027.")).toBeInTheDocument();
    expect(screen.getByText("Vigente até 02/01/2027")).toBeInTheDocument();
    expect(within(card("Equipe")).getByText("Muda em 02/01/2027")).toBeInTheDocument();
    expect(within(card("Equipe")).getByText("Mudança já agendada")).toBeInTheDocument();
  });

  it("cancela a mudança agendada e volta a renovar", async () => {
    const withScheduled = overview({
      subscription: { ...BUSINESS_MONTHLY, scheduledChange: { plan: "free", billingPeriod: null, effectiveAt: "2027-01-02" } },
      usage: { members: 8, reservedSeats: 0, teams: 0 },
      limits: { maxTeams: 0, maxMembers: 10 },
    });
    const { api, user } = await setup(withScheduled, [
      { method: "GET", url: "/api/companies/3/plan", once: true, response: jsonResponse(withScheduled) },
      { method: "POST", url: "/api/companies/3/plan/scheduled-change/cancel", response: emptyResponse() },
      {
        method: "GET",
        url: "/api/companies/3/plan",
        response: jsonResponse(overview({ subscription: BUSINESS_MONTHLY, limits: { maxTeams: 15, maxMembers: 100 } })),
      },
    ]);
    expect(screen.getByText("Muda para Grátis em 02/01/2027.")).toBeInTheDocument();
    expect(screen.getByText("Vigente até 02/01/2027")).toBeInTheDocument();

    await user.click(screen.getByRole("button", { name: "Cancelar mudança" }));

    expect(await screen.findByText("Mudança cancelada.")).toBeInTheDocument();
    expect(api.requestsTo("/api/companies/3/plan/scheduled-change/cancel", "POST")).toHaveLength(1);
    expect(await screen.findByText("Renova em 02/01/2027")).toBeInTheDocument();
    expect(screen.queryByText("Muda para Grátis em 02/01/2027.")).not.toBeInTheDocument();
  });

  it("adendo de cargos: limite nos cartões e uso em \"Seu plano\", sem violações", async () => {
    const { view } = await setup(
      overview({
        plans: PLANS_WITH_POSITIONS,
        usage: { members: 7, reservedSeats: 1, teams: 0, positions: 3 },
        limits: { maxTeams: 0, maxMembers: 10, maxPositions: 3 },
      }),
    );

    // Ordem fixa dos limites: colaboradores, equipes, cargos
    const free = within(card("Grátis")).getByRole("list", { name: "Limites do plano Grátis" });
    expect(within(free).getAllByRole("listitem").map((item) => item.textContent)).toEqual([
      "Até 10 colaboradores",
      "Sem equipes",
      "Até 3 cargos",
    ]);
    expect(within(card("Empresa")).getByText("Até 25 cargos")).toBeInTheDocument();
    expect(within(card("Ilimitado")).getByText("Cargos ilimitados")).toBeInTheDocument();
    expect(screen.getByRole("group", { name: "Cargos: 3 de 3 usados, limite atingido" })).toBeInTheDocument();
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("downgrade bloqueado por cargos: passo \"Excluir ou arquivar\" com o link para Cargos", async () => {
    const { api, user } = await setup(
      overview({
        plans: PLANS_WITH_POSITIONS,
        subscription: BUSINESS_MONTHLY,
        usage: { members: 2, reservedSeats: 0, teams: 0, positions: 6 },
        limits: { maxTeams: 15, maxMembers: 100, maxPositions: 25 },
      }),
    );

    await user.click(screen.getByRole("button", { name: "Mudar para o plano Grátis" }));
    const dialog = await screen.findByRole("dialog", { name: "Ainda não dá para mudar para o plano Grátis" });

    expect(within(dialog).getByRole("alert")).toHaveTextContent("Exclua ou arquive 3 cargos para mudar para o plano Grátis.");
    const steps = within(dialog).getByRole("list", { name: "O que fazer" });
    expect(within(steps).getByText("Excluir ou arquivar 3 cargos")).toBeInTheDocument();
    expect(
      within(steps).getByText(
        "Hoje são 6 cargos ativos; o plano Grátis permite 3. Cargos arquivados não contam. Só cargos sem membros podem ser arquivados.",
      ),
    ).toBeInTheDocument();
    expect(within(steps).getByRole("link", { name: "Ir para Cargos" })).toHaveAttribute("href", paths.positions());
    expect(within(dialog).getByText("Nada foi alterado. O Pontua não arquiva nem exclui nada sozinho.")).toBeInTheDocument();
    expect(await axeInAct(dialog)).toHaveNoViolations();
    expect(api.requestsTo("/api/companies/3/plan/change", "POST")).toHaveLength(0);
  });

  it("downgrade bloqueado por equipes, cargos e colaboradores: mensagem \"a, b e c\" e passos nessa ordem", async () => {
    const { user } = await setup(
      overview({
        plans: PLANS_WITH_POSITIONS,
        subscription: BUSINESS_MONTHLY,
        usage: { members: 31, reservedSeats: 0, teams: 7, positions: 12 },
        limits: { maxTeams: 15, maxMembers: 100, maxPositions: 25 },
      }),
    );

    await user.click(screen.getByRole("button", { name: "Mudar para o plano Equipe, mensal" }));
    const dialog = await screen.findByRole("dialog", { name: "Ainda não dá para mudar para o plano Equipe" });

    expect(within(dialog).getByRole("alert")).toHaveTextContent(
      "Exclua 2 equipes, exclua ou arquive 2 cargos e desative 1 colaborador para mudar para o plano Equipe.",
    );
    const titles = within(within(dialog).getByRole("list", { name: "O que fazer" }))
      .getAllByRole("listitem")
      .map((item) => item.querySelector("p")?.textContent);
    expect(titles).toEqual(["Excluir 2 equipes", "Excluir ou arquivar 2 cargos", "Desativar 1 colaborador"]);
  });

  describe("contratação vinda do cadastro (/company/plan/change, feature 006)", () => {
    const TEAM_YEARLY = overview({
      subscription: {
        plan: "team",
        billingPeriod: "yearly",
        currentPeriodStart: "2026-12-03",
        currentPeriodEnd: "2027-12-03",
        paymentMethod: "pix",
        card: null,
        renewalPaymentRequired: false,
        blocked: null,
        scheduledChange: null,
      },
      limits: { maxTeams: 5, maxMembers: 30 },
    });

    it("origin=signup: abre o modal de boas-vindas no plano e periodicidade e fica na rota de troca enquanto ele está aberto", async () => {
      savePlanIntent({ plan: "team", period: "yearly" });
      attachCompany(3);
      await setup(overview(), [], true, signupChange("team", "yearly"));

      const dialog = await screen.findByRole("dialog", { name: "Contratar o plano Equipe" });
      expect(dialog).toHaveAccessibleDescription(
        "Conta e empresa criadas. O pagamento é feito agora e o novo plano vale na hora.",
      );
      expect(within(dialog).getByText("Conta e empresa criadas")).toBeInTheDocument();
      expect(within(dialog).getByText("R$ 399,00 por ano")).toBeInTheDocument();
      expect(within(dialog).getByText("Enquanto o pagamento não é confirmado, a empresa usa o plano Grátis.")).toBeInTheDocument();
      expect(within(dialog).getByRole("button", { name: "Pagar depois" })).toBeInTheDocument();
      expect(within(dialog).queryByRole("button", { name: "Cancelar" })).not.toBeInTheDocument();
      // A rota de troca é o estado do modal: só sai dela ao fechar (volta a `/company/plan`)
      expect(screen.getByTestId("location")).toHaveTextContent("/company/plan/change?plan=team&period=yearly&origin=signup");
      expect(await axeInAct(dialog)).toHaveNoViolations();
    });

    it("confirmado (simulado): \"Tudo pronto\", a intenção sai e \"Começar a usar\" leva ao app", async () => {
      savePlanIntent({ plan: "team", period: "yearly" });
      attachCompany(3);
      const { api, user } = await setup(
        overview(),
        [{ method: "POST", url: "/api/companies/3/plan/change", response: jsonResponse({ result: "applied", overview: TEAM_YEARLY }) }],
        true,
        signupChange("team", "yearly"),
      );

      const dialog = await screen.findByRole("dialog", { name: "Contratar o plano Equipe" });
      await user.click(within(dialog).getByRole("button", { name: "Confirmar" }));

      const done = await screen.findByRole("dialog", { name: "Pagamento confirmado" });
      expect(within(done).getByText("Tudo pronto: Padaria Sol já está no plano Equipe.")).toBeInTheDocument();
      expect(api.requestsTo("/api/companies/3/plan/change", "POST")[0]?.body).toEqual({ plan: "team", billingPeriod: "yearly" });
      expect(readPlanIntent()).toBeNull();
      const start = within(done).getByRole("button", { name: "Começar a usar" });
      await waitFor(() => expect(start).toHaveFocus());

      await user.click(start);
      await waitFor(() => expect(screen.getByTestId("location")).toHaveTextContent(/^\/app$/));
    });

    it("plano igual ou inferior ao atual: não abre o modal, avisa e descarta a intenção (FR-012)", async () => {
      savePlanIntent({ plan: "team", period: "monthly" });
      attachCompany(3);
      const { api } = await setup(
        overview({ subscription: BUSINESS_MONTHLY, limits: { maxTeams: 15, maxMembers: 100 } }),
        [],
        true,
        signupChange("team", "monthly"),
      );

      expect(await screen.findByText("Padaria Sol já está no plano Equipe ou acima. Nada foi cobrado.")).toBeInTheDocument();
      expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
      expect(readPlanIntent()).toBeNull();
      await waitFor(() => expect(screen.getByTestId("location")).toHaveTextContent(/^\/company\/plan$/));
      expect(api.requestsTo("/api/companies/3/plan/change", "POST")).toHaveLength(0);
    });

    it("sem origem (aviso de contratação adiada): modal normal, com \"Cancelar\"", async () => {
      await setup(overview(), [], true, paths.planChange({ plan: "business", period: "monthly" }));

      const dialog = await screen.findByRole("dialog", { name: "Fazer upgrade para o plano Empresa" });
      expect(within(dialog).getByRole("button", { name: "Cancelar" })).toBeInTheDocument();
      expect(within(dialog).queryByRole("button", { name: "Pagar depois" })).not.toBeInTheDocument();
    });

    it("não responsável: só mostra a página e volta para /company/plan", async () => {
      await setup(overview({ canManage: false }), [], false, signupChange("business", "monthly"));

      await waitFor(() => expect(screen.getByTestId("location")).toHaveTextContent(/^\/company\/plan$/));
      expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    });
  });

  it("histórico de trocas abre sob demanda com o resultado do pagamento", async () => {
    const history: PlanChangeInfo[] = [
      {
        kind: "downgradeScheduled",
        fromPlan: "team",
        fromBillingPeriod: "yearly",
        toPlan: "free",
        toBillingPeriod: null,
        amountCents: 0,
        paymentResult: "notApplicable",
        changedBy: "Ana Silva",
        createdAt: "2026-12-10T15:00:00Z",
        effectiveAt: "2027-12-02",
      },
      {
        kind: "upgrade",
        fromPlan: "free",
        fromBillingPeriod: null,
        toPlan: "team",
        toBillingPeriod: "yearly",
        amountCents: 39900,
        paymentResult: "approved",
        changedBy: "Ana Silva",
        createdAt: "2026-12-02T15:00:00Z",
        effectiveAt: null,
      },
      {
        kind: "initial",
        fromPlan: null,
        fromBillingPeriod: null,
        toPlan: "free",
        toBillingPeriod: null,
        amountCents: 0,
        paymentResult: "notApplicable",
        changedBy: null,
        createdAt: "2026-12-01T15:00:00Z",
      },
    ];
    const { api, user } = await setup(overview(), [
      { method: "GET", url: "/api/companies/3/plan/history", response: jsonResponse(history) },
    ]);
    expect(api.requestsTo("/api/companies/3/plan/history", "GET")).toHaveLength(0);

    const toggle = screen.getByRole("button", { name: "Histórico de trocas" });
    expect(toggle).toHaveAttribute("aria-expanded", "false");
    await user.click(toggle);

    expect(toggle).toHaveAttribute("aria-expanded", "true");
    const list = await screen.findByRole("list", { name: "Trocas de plano" });
    // Agendamento com a data em que a troca vale (contrato: `effectiveAt`, só em downgradeScheduled)
    expect(within(list).getByText("Mudança para Grátis agendada")).toBeInTheDocument();
    expect(within(list).getByText("10/12/2026 · Ana Silva · vale em 02/12/2027")).toBeInTheDocument();
    expect(within(list).getAllByText("Sem cobrança")).toHaveLength(2);
    expect(within(list).getByText("Upgrade de Grátis para Equipe anual")).toBeInTheDocument();
    expect(within(list).getByText("02/12/2026 · Ana Silva")).toBeInTheDocument();
    expect(within(list).getByText("Aprovado")).toBeInTheDocument();
    expect(within(list).getByText("Início no plano Grátis")).toBeInTheDocument();
    expect(within(list).getByText("01/12/2026 · automática")).toBeInTheDocument();
  });
});
