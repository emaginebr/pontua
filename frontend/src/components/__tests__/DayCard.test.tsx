import { render, screen, within } from "@testing-library/react";
import { axe } from "vitest-axe";
import { DayCard, DaysOffCard } from "../DayCard";
import type { PunchChip } from "../DayCard";
import { TIME_ZONE, TODAY, YESTERDAY, dayJustification, dayRecord, punch } from "../../test/fixtures";
import type { DayRecord, PunchInfo } from "../../types/punch";
import { addDays } from "../../utils/dateTime";
import { buildDayRows, daysOffLabel, groupDays, isMissingDay } from "../../utils/dayRows";

/** Dia da revisão T070 (B-02): Entrada 19:03 válida, correção pendente 08:01 e inclusão pendente 13:02. */
const original = punch({ punchId: 5, localTime: "19:03", periodName: "Retorno", workDate: TODAY });
const correction = punch({
  punchId: 29,
  kind: "manual",
  status: "pending",
  pendingReason: "manual",
  localTime: "08:01",
  periodName: "Entrada",
  replacesPunchId: 5,
  countsAsWorked: false,
  justification: "Marquei errado na entrada.",
  workDate: TODAY,
});
const inclusion = punch({
  punchId: 30,
  kind: "manual",
  status: "pending",
  pendingReason: "manual",
  localTime: "13:02",
  periodName: "Pausa",
  countsAsWorked: false,
  justification: "Esqueci de marcar a pausa.",
  workDate: TODAY,
});

const periods = (ids: Array<number | null>): DayRecord["periods"] =>
  ["Entrada", "Pausa", "Retorno", "Saída"].map((name, index) => ({
    sequence: index + 1,
    name,
    expectedTime: ["08:00", "12:00", "13:00", "17:00"][index] ?? null,
    punchId: ids[index] ?? null,
  }));

const today = (periodIds: Array<number | null>, punches: PunchInfo[] = [correction, inclusion, original]): DayRecord =>
  dayRecord({ date: TODAY, hasPending: true, periods: periods(periodIds), punches });

const renderCard = (day: DayRecord) =>
  render(
    <DayCard
      day={day}
      today={TODAY}
      timeZone={TIME_ZONE}
      renderPunchAction={(item, name) => <button type="button">{`Ações da marcação ${name} ${item.localTime}`}</button>}
    />,
  );

describe("DayCard — par original/correção (B-02)", () => {
  it("desenha o par uma única vez, mesmo quando a API aponta dois períodos para ele", () => {
    // Resposta antiga da API: a correção pendente ocupa "Entrada" e a original foi para "Retorno"
    renderCard(today([29, 30, 5, null]));

    const card = screen.getByRole("article");
    expect(within(card).getAllByText("Correção pedida")).toHaveLength(1);
    expect(within(card).getAllByText("19:03")).toHaveLength(1);
    expect(within(card).getAllByText("08:01")).toHaveLength(1);
    expect(within(card).getAllByText("Original")).toHaveLength(1);
    // O par fica na linha do período da original
    const rows = within(card).getAllByRole("listitem");
    const retorno = rows.find((row) => within(row).queryByText("Retorno"));
    expect(retorno).toBeDefined();
    expect(within(retorno as HTMLElement).getByText("Correção pedida")).toBeInTheDocument();
    // Um único "⋯" na linha do par (o da correção pendente)
    expect(within(retorno as HTMLElement).getAllByRole("button")).toHaveLength(1);
    expect(within(retorno as HTMLElement).getByRole("button", { name: "Ações da marcação Retorno 08:01" })).toBeInTheDocument();
  });

  it("com a API corrigida (correção sem período) o par continua na linha da original", () => {
    renderCard(today([5, 30, null, null], [original, correction, inclusion]));

    const card = screen.getByRole("article");
    expect(within(card).getAllByText("Correção pedida")).toHaveLength(1);
    const entrada = within(card)
      .getAllByRole("listitem")
      .find((row) => within(row).queryByText("Entrada"));
    expect(within(entrada as HTMLElement).getByText("08:01")).toBeInTheDocument();
  });

  it("ordena os períodos pela sequência da jornada, não pelo horário das pendentes", () => {
    const rows = buildDayRows(today([29, 30, 5, null]));
    expect(rows.map((row) => row.name)).toEqual(["Entrada", "Pausa", "Retorno", "Saída"]);
    // A original aparece numa linha só
    expect(rows.filter((row) => row.punch?.punchId === 5)).toHaveLength(1);
  });

  it("extras entram pelo horário entre os períodos", () => {
    const extra = punch({ punchId: 40, localTime: "12:30", periodName: null, workDate: TODAY });
    const day = dayRecord({
      date: TODAY,
      periods: periods([41, 42, null, null]),
      punches: [
        punch({ punchId: 41, localTime: "08:00", periodName: "Entrada", workDate: TODAY }),
        punch({ punchId: 42, localTime: "12:00", periodName: "Pausa", workDate: TODAY }),
        extra,
      ],
    });
    expect(buildDayRows(day).map((row) => row.name ?? "Extra")).toEqual(["Entrada", "Pausa", "Extra", "Retorno", "Saída"]);
  });

  it("correção aprovada: original riscada com 'Substituída' na linha do período", () => {
    const superseded = { ...original, status: "superseded" as const, countsAsWorked: false };
    const approved = { ...correction, status: "approved" as const, countsAsWorked: true };
    renderCard(today([29, null, null, null], [approved, superseded]));

    const card = screen.getByRole("article");
    expect(within(card).getAllByText("Correção pedida")).toHaveLength(1);
    expect(within(card).getByText("Substituída")).toBeInTheDocument();
    expect(within(card).getByText("19:03")).toHaveClass("line-through");
  });
});

describe("DayCard — variante compacta, até 4 horários numa linha (components.md §3.3a)", () => {
  /** Entrada 08:02 e Pausa 12:01 feitas, Retorno 13:05 manual pendente, Saída prevista 17:00 sem marcação. */
  const fourPunches = (extra: PunchInfo[] = []): DayRecord =>
    dayRecord({
      date: TODAY,
      periods: periods([61, 62, 63, null]),
      punches: [
        punch({ punchId: 61, localTime: "08:02", periodName: "Entrada", workDate: TODAY }),
        punch({ punchId: 62, localTime: "12:01", periodName: "Pausa", workDate: TODAY }),
        punch({
          punchId: 63,
          localTime: "13:05",
          periodName: "Retorno",
          kind: "manual",
          status: "pending",
          pendingReason: "manual",
          countsAsWorked: false,
          workDate: TODAY,
        }),
        ...extra,
      ],
    });

  const compactList = () => screen.queryByRole("list", { name: "Marcações do dia" });

  it("4 previstas → um 'ol' 'Marcações do dia' com 4 fichas, só horários, sem violações", async () => {
    const { container } = render(<DayCard day={fourPunches()} today={TODAY} timeZone={TIME_ZONE} />);

    const list = compactList();
    expect(list).toBeInTheDocument();
    expect(within(list as HTMLElement).getAllByRole("listitem")).toHaveLength(4);
    // Sem rótulos visíveis: o nome completo fica só para o leitor de tela
    expect(screen.queryByText("Entrada")).not.toBeInTheDocument();
    expect(screen.queryByText("Saída")).not.toBeInTheDocument();
    expect(within(list as HTMLElement).getByText("08:02")).toHaveAttribute("aria-hidden", "true");
    // Não marcada: o previsto esmaecido, nome "Saída, previsto 17:00, sem marcação"
    expect(within(list as HTMLElement).getByText("17:00")).toHaveClass("text-subtle");
    expect(screen.getByText("Saída, previsto 17:00, sem marcação")).toHaveClass("sr-only");
    expect(screen.getByText("Retorno, previsto 13:00, marcado às 13:05, Manual, Pendente")).toHaveClass("sr-only");
    // Pontos do colaborador sem ação: todas estáticas
    expect(within(list as HTMLElement).queryByRole("button")).not.toBeInTheDocument();
    expect(await axe(container)).toHaveNoViolations();
  });

  it("5 linhas → lista completa", () => {
    const extra = punch({ punchId: 64, localTime: "19:10", periodName: null, workDate: TODAY });
    render(<DayCard day={fourPunches([extra])} today={TODAY} timeZone={TIME_ZONE} />);
    expect(compactList()).not.toBeInTheDocument();
    expect(screen.getByText("Entrada")).toBeInTheDocument();
  });

  it("correção (par original/correção) → lista completa", () => {
    renderCard(today([5, null, null, null], [original, correction]));
    expect(compactList()).not.toBeInTheDocument();
    expect(screen.getByText("Correção pedida")).toBeInTheDocument();
  });

  it("pendente com renderReview → lista completa, com a análise embaixo da linha", () => {
    render(
      <DayCard
        day={fourPunches()}
        today={TODAY}
        timeZone={TIME_ZONE}
        renderReview={(item, name) => <button type="button">{`Aprovar ${name} ${item.localTime}`}</button>}
      />,
    );
    expect(compactList()).not.toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Aprovar Retorno 13:05" })).toBeInTheDocument();
  });

  it("sem ação, marcação com justificativa → lista completa (o texto não se perde)", () => {
    const justified = punch({ punchId: 65, localTime: "08:00", justification: "Esqueci.", workDate: TODAY });
    render(
      <DayCard
        day={dayRecord({ date: TODAY, periods: periods([65, null, null, null]), punches: [justified] })}
        today={TODAY}
        timeZone={TIME_ZONE}
      />,
    );
    expect(compactList()).not.toBeInTheDocument();
    expect(screen.getByText(/Esqueci\./)).toBeInTheDocument();
  });

  it("ficha clicável: renderPunchAction recebe 'chip' e a ficha inteira é o gatilho; não marcada fica estática", async () => {
    const renderPunchAction = vi.fn((_item: PunchInfo, _name: string, chip?: PunchChip) =>
      chip ? (
        <button type="button" className={chip.className} aria-label={`Ações da marcação ${chip.label}`}>
          {chip.children}
        </button>
      ) : null,
    );
    const { container } = render(
      <DayCard day={fourPunches()} today={TODAY} timeZone={TIME_ZONE} renderPunchAction={renderPunchAction} />,
    );

    expect(renderPunchAction).toHaveBeenCalledWith(
      expect.objectContaining({ punchId: 61 }),
      "Entrada",
      expect.objectContaining({ label: "Entrada, previsto 08:00, marcado às 08:02" }),
    );
    const list = compactList() as HTMLElement;
    expect(within(list).getAllByRole("button")).toHaveLength(3);
    expect(
      within(list).getByRole("button", { name: "Ações da marcação Entrada, previsto 08:00, marcado às 08:02" }),
    ).toHaveTextContent("08:02");
    expect(screen.getByText("Saída, previsto 17:00, sem marcação")).toHaveClass("sr-only");
    expect(await axe(container)).toHaveNoViolations();
  });
});

describe("DayCard — recolhido no celular (I-09) e folgas (I-08)", () => {
  it("dia passado sem pendência começa recolhido; hoje começa aberto", () => {
    const past = dayRecord({
      date: YESTERDAY,
      periods: periods([50, null, null, null]),
      punches: [punch({ punchId: 50, localTime: "08:00" })],
    });
    const { unmount } = render(<DayCard day={past} today={TODAY} timeZone={TIME_ZONE} />);
    expect(screen.getByRole("button", { expanded: false })).toBeInTheDocument();
    unmount();

    render(<DayCard day={today([5, null, null, null], [original])} today={TODAY} timeZone={TIME_ZONE} />);
    expect(screen.getByRole("button", { expanded: true })).toBeInTheDocument();
  });

  it("folgas: 2 dias listados, 3 ou mais viram intervalo", () => {
    const off = (date: string) => dayRecord({ date, isWorkDay: false });
    expect(daysOffLabel([off("2026-11-22"), off("2026-11-21")])).toBe("dom, 22 nov · sáb, 21 nov");
    expect(daysOffLabel([off("2026-11-17"), off("2026-11-16"), off("2026-11-01")])).toBe("1–17 nov");
  });
});

describe("DayCard — dia em que o cargo não registra ponto (feature 003)", () => {
  /** Dia sem ponto como a API devolve: `isWorkDay` false, previsto 0, sem períodos. */
  const noPunchDay = (overrides: Partial<DayRecord> = {}): DayRecord =>
    dayRecord({
      recordsPunches: false,
      isWorkDay: false,
      expectedMinutes: 0,
      balanceMinutes: 0,
      incomplete: false,
      periods: [],
      ...overrides,
    });

  it("mostra 'Não registra ponto', nunca 'Sem marcação', e esconde 'Incluir marcação', sem violações", async () => {
    const onInclude = vi.fn();
    const { container } = render(
      <DayCard
        day={noPunchDay({ date: YESTERDAY, punches: [punch({ punchId: 70, periodName: null, localTime: "09:00" })] })}
        today={TODAY}
        timeZone={TIME_ZONE}
        onInclude={onInclude}
        defaultExpanded
      />,
    );

    const card = screen.getByRole("article");
    expect(within(card).getByText("Não registra ponto")).toBeInTheDocument();
    expect(within(card).queryByText("Sem marcação")).not.toBeInTheDocument();
    expect(within(card).queryByText("Folga")).not.toBeInTheDocument();
    expect(within(card).queryByRole("button", { name: /Incluir marcação/ })).not.toBeInTheDocument();
    expect(await axe(container)).toHaveNoViolations();
  });

  it("dia útil passado sem ponto não vira 'Sem marcação' (SC-004)", () => {
    // Mesmo que a API marcasse dia útil, `recordsPunches=false` prevalece
    expect(isMissingDay(noPunchDay({ date: YESTERDAY, isWorkDay: true }), TODAY)).toBe(false);
  });

  it("dias seguidos sem ponto viram um cartão próprio, separado das folgas", async () => {
    const days = [
      noPunchDay({ date: "2026-11-27" }),
      noPunchDay({ date: "2026-11-26" }),
      dayRecord({ date: "2026-11-25", isWorkDay: false, periods: [] }),
      dayRecord({ date: "2026-11-24", isWorkDay: false, periods: [] }),
    ];
    const items = groupDays(days, "2026-11-28");
    expect(items).toEqual([
      { kind: "off", noPunch: true, days: [days[0], days[1]] },
      { kind: "off", noPunch: false, days: [days[2], days[3]] },
    ]);

    const { container } = render(
      <ul>
        <li>
          <DaysOffCard days={[days[0] as DayRecord, days[1] as DayRecord]} noPunch />
        </li>
      </ul>,
    );
    expect(screen.getByRole("article", { name: "sex, 27 nov · qui, 26 nov" })).toHaveTextContent("Não registra ponto");
    expect(screen.queryByText("Folga")).not.toBeInTheDocument();
    expect(await axe(container)).toHaveNoViolations();
  });
});

describe("DayCard — etiquetas a partir de day.issue (feature 011, R-06)", () => {
  const entry = punch({ punchId: 701, localTime: "08:00", workDate: YESTERDAY });

  it("issue 'incomplete' → Incompleto (servidor manda, sem recálculo local)", async () => {
    // `incomplete: false` no dado: o cálculo antigo não marcaria; o `issue` do servidor marca
    const { container } = renderCard(dayRecord({ issue: "incomplete", incomplete: false, punches: [entry] }));
    expect(screen.getByText("Incompleto")).toBeInTheDocument();
    expect(screen.queryByText("Sem marcação")).not.toBeInTheDocument();
    expect(await axe(container)).toHaveNoViolations();
  });

  it("issue 'missing' → Sem marcação", () => {
    renderCard(dayRecord({ issue: "missing" }));
    expect(screen.getByText("Sem marcação")).toBeInTheDocument();
    expect(screen.queryByText("Incompleto")).not.toBeInTheDocument();
  });

  it("issue null → nenhuma etiqueta de pendência, mesmo sem marcação em dia útil", () => {
    renderCard(dayRecord({ issue: null }));
    expect(screen.queryByText("Sem marcação")).not.toBeInTheDocument();
    expect(screen.queryByText("Incompleto")).not.toBeInTheDocument();
  });

  it("issue 'pending' → só o selo de pendentes, sem etiqueta duplicada", () => {
    const pendingPunch = punch({ punchId: 702, status: "pending", kind: "manual", pendingReason: "manual", workDate: YESTERDAY });
    renderCard(dayRecord({ issue: "pending", hasPending: true, punches: [pendingPunch] }));
    expect(screen.getByText("1 pendente")).toBeInTheDocument();
    expect(screen.queryByText("Incompleto")).not.toBeInTheDocument();
    expect(screen.queryByText("Sem marcação")).not.toBeInTheDocument();
  });

  it("sem o campo (cache antigo) → cálculo local de antes", () => {
    renderCard(dayRecord());
    expect(screen.getByText("Sem marcação")).toBeInTheDocument();
  });
});

describe("DayCard — justificativa do dia (feature 012, components.md §22.3)", () => {
  const VIEWER = 12;

  /** Textos das etiquetas do cabeçalho, na ordem */
  const headerTags = (card: HTMLElement): string[] => {
    const header = within(card).getAllByRole("button")[0] ?? card;
    return Array.from(header.querySelectorAll("span.rounded-sm")).map((tag) => tag.textContent ?? "");
  };

  it("pedido aguardando: tipo + 'Aguardando aprovação' antes de 'Sem marcação', bloco e 'Cancelar pedido', sem violações", async () => {
    const onCancel = vi.fn();
    const pending = dayJustification({ note: "Consulta às 10h" });
    const { container } = render(
      <DayCard
        day={dayRecord({ issue: "pending", justification: pending })}
        today={TODAY}
        timeZone={TIME_ZONE}
        onInclude={vi.fn()}
        onJustify={vi.fn()}
        onCancelJustification={onCancel}
        viewerMemberId={VIEWER}
      />,
    );

    const card = screen.getByRole("article");
    expect(headerTags(card)).toEqual(["Justificativa médica", "Aguardando aprovação", "Sem marcação"]);
    const block = within(card).getByRole("region", { name: /^Justificativa · / });
    expect(within(block).getByText(/Pedida por você em/)).toBeInTheDocument();
    expect(within(block).getByText(/Consulta às 10h/)).toBeInTheDocument();
    expect(within(block).getByText(/Aguardando a análise do responsável/)).toBeInTheDocument();

    // Com justificativa ativa não há "Justificar"; o autor pode cancelar o pedido
    expect(within(card).queryByRole("button", { name: /^Justificar o dia/ })).not.toBeInTheDocument();
    const cancel = within(card).getByRole("button", { name: /Cancelar o pedido de justificativa de/ });
    cancel.click();
    expect(onCancel).toHaveBeenCalledWith(pending);
    expect(await axe(container)).toHaveNoViolations();
  });

  it("parte do dia (feature 013, T010): horário e duração na etiqueta e no bloco, sem violações", async () => {
    const partial = dayJustification({
      status: "approved",
      startTime: "08:00",
      endTime: "12:00",
      partialMinutes: 240,
      reviewedBy: { memberId: 3, name: "Carlos Mendes" },
      reviewedAt: "2026-12-16T11:15:00Z",
    });
    const { container } = render(
      <DayCard
        day={dayRecord({ issue: "incomplete", justification: partial })}
        today={TODAY}
        timeZone={TIME_ZONE}
        viewerMemberId={VIEWER}
        defaultExpanded
      />,
    );

    const card = screen.getByRole("article");
    expect(headerTags(card).slice(0, 3)).toEqual(["Justificativa médica", "08:00–12:00 (4 h)", "Aprovada"]);
    const block = within(card).getByRole("region", { name: /^Justificativa · / });
    expect(within(block).getByText("08:00–12:00 (4 h)")).toBeInTheDocument();
    expect(await axe(container)).toHaveNoViolations();
  });

  it("parte do dia com minutos: '1 h 30 min'; dia inteiro não mostra horário", () => {
    const { unmount } = render(
      <DayCard
        day={dayRecord({
          justification: dayJustification({ startTime: "13:00", endTime: "14:30", partialMinutes: 90 }),
        })}
        today={TODAY}
        timeZone={TIME_ZONE}
        viewerMemberId={VIEWER}
      />,
    );
    expect(screen.getAllByText("13:00–14:30 (1 h 30 min)").length).toBeGreaterThan(0);
    unmount();

    render(
      <DayCard day={dayRecord({ justification: dayJustification() })} today={TODAY} timeZone={TIME_ZONE} viewerMemberId={VIEWER} />,
    );
    expect(screen.queryByText(/–.*\(\d+ h/)).not.toBeInTheDocument();
  });

  it("aprovada: tipo + 'Aprovada', sem etiquetas de pendência, decisão de outra pessoa no bloco", async () => {
    const approved = dayJustification({
      type: "dayOff",
      status: "approved",
      reviewedBy: { memberId: 3, name: "Carlos Mendes" },
      reviewedAt: "2026-12-16T11:15:00Z",
    });
    const { container } = render(
      <DayCard
        day={dayRecord({ issue: null, expectedMinutes: 0, balanceMinutes: 0, justification: approved })}
        today={TODAY}
        timeZone={TIME_ZONE}
        viewerMemberId={VIEWER}
        defaultExpanded
      />,
    );

    const card = screen.getByRole("article");
    expect(headerTags(card)).toEqual(["Dispensa", "Aprovada"]);
    expect(within(card).getByText(/Aprovada por Carlos Mendes em/)).toBeInTheDocument();
    expect(await axe(container)).toHaveNoViolations();
  });

  it("recusada: tipo apagado + 'Recusado', 'Sem marcação' de volta e 'Justificar' disponível de novo", async () => {
    const onJustify = vi.fn();
    const rejected = dayJustification({
      status: "rejected",
      reviewedBy: { memberId: 3, name: "Carlos Mendes" },
      reviewedAt: "2026-12-16T11:15:00Z",
      reviewNote: "Sem atestado",
    });
    const { container } = render(
      <DayCard
        day={dayRecord({ issue: "missing", justification: rejected })}
        today={TODAY}
        timeZone={TIME_ZONE}
        onJustify={onJustify}
        viewerMemberId={VIEWER}
      />,
    );

    const card = screen.getByRole("article");
    expect(headerTags(card)).toEqual(["Justificativa médica", "Recusado", "Sem marcação"]);
    expect(within(card).getByText(/Recusado por Carlos Mendes em .* · Motivo: “Sem atestado”/)).toBeInTheDocument();
    within(card).getByRole("button", { name: /^Justificar o dia/ }).click();
    expect(onJustify).toHaveBeenCalledWith(YESTERDAY);
    expect(await axe(container)).toHaveNoViolations();
  });

  it("'Justificar' só em dia de trabalho até hoje (folga, cargo sem ponto e futuro ficam sem)", () => {
    const onJustify = vi.fn();
    const justifyButton = () => screen.queryByRole("button", { name: /^Justificar o dia/ });

    const { rerender } = render(
      <DayCard day={dayRecord({ issue: "missing" })} today={TODAY} timeZone={TIME_ZONE} onJustify={onJustify} />,
    );
    expect(justifyButton()).toBeInTheDocument();

    rerender(
      <DayCard
        day={dayRecord({ isWorkDay: false, issue: null, punches: [punch({ workDate: YESTERDAY })] })}
        today={TODAY}
        timeZone={TIME_ZONE}
        onJustify={onJustify}
        defaultExpanded
      />,
    );
    expect(justifyButton()).not.toBeInTheDocument();

    rerender(
      <DayCard
        day={dayRecord({ recordsPunches: false, issue: null })}
        today={TODAY}
        timeZone={TIME_ZONE}
        onJustify={onJustify}
        defaultExpanded
      />,
    );
    expect(justifyButton()).not.toBeInTheDocument();

    const tomorrow = addDays(TODAY, 1);
    rerender(
      <DayCard
        day={dayRecord({ date: tomorrow, issue: null })}
        today={TODAY}
        timeZone={TIME_ZONE}
        onJustify={onJustify}
        defaultExpanded
      />,
    );
    expect(justifyButton()).not.toBeInTheDocument();

    // O responsável pode registrar dia futuro (spec US1 cenário 4)
    rerender(
      <DayCard
        day={dayRecord({ date: tomorrow, issue: null })}
        today={TODAY}
        timeZone={TIME_ZONE}
        onJustify={onJustify}
        justifyFuture
        defaultExpanded
      />,
    );
    expect(justifyButton()).toBeInTheDocument();
  });

  it("responsável: 'Remover justificativa' em aprovada; pedido de outra pessoa não mostra 'Cancelar pedido'", () => {
    const onRemove = vi.fn();
    const onCancel = vi.fn();
    const approved = dayJustification({ status: "approved", createdBy: { memberId: 3, name: "Carlos Mendes" } });
    render(
      <DayCard
        day={dayRecord({ issue: null, justification: approved })}
        today={TODAY}
        timeZone={TIME_ZONE}
        onCancelJustification={onCancel}
        onRemoveJustification={onRemove}
        viewerMemberId={3}
        defaultExpanded
      />,
    );

    expect(screen.getByText(/Registrada por você em/)).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /Cancelar o pedido/ })).not.toBeInTheDocument();
    screen.getByRole("button", { name: /Remover a justificativa de/ }).click();
    expect(onRemove).toHaveBeenCalledWith(approved);
  });

  it("ações ficam desabilitadas sem rede (actionsDisabled)", () => {
    render(
      <DayCard
        day={dayRecord({ issue: "pending", justification: dayJustification() })}
        today={TODAY}
        timeZone={TIME_ZONE}
        onCancelJustification={vi.fn()}
        viewerMemberId={VIEWER}
        actionsDisabled
      />,
    );
    expect(screen.getByRole("button", { name: /Cancelar o pedido de justificativa de/ })).toBeDisabled();

    render(
      <DayCard
        day={dayRecord({ date: addDays(TODAY, -3), issue: "missing" })}
        today={TODAY}
        timeZone={TIME_ZONE}
        onJustify={vi.fn()}
        actionsDisabled
      />,
    );
    expect(screen.getByRole("button", { name: /^Justificar o dia/ })).toBeDisabled();
  });

  it("pedido aguardando abre o cartão no celular", () => {
    render(
      <DayCard
        day={dayRecord({ issue: "pending", punches: [punch({ workDate: YESTERDAY })], justification: dayJustification() })}
        today={TODAY}
        timeZone={TIME_ZONE}
      />,
    );
    expect(screen.getByRole("button", { expanded: true })).toBeInTheDocument();
  });
});

describe("DayCard — feriado (feature 014, components.md §24.8)", () => {
  const HOLIDAY = { name: "Dia Nacional de Zumbi e da Consciência Negra", scope: "company" as const };
  /** Feriado como a API devolve: `isWorkDay` false, previsto 0, sem pendência. */
  const holidayDay = (overrides: Partial<DayRecord> = {}): DayRecord =>
    dayRecord({ isWorkDay: false, expectedMinutes: 0, periods: [], punches: [], issue: null, holiday: HOLIDAY, ...overrides });

  it("feriado sem marcação não entra no agrupamento das folgas: item próprio de 1 dia", () => {
    const days = [
      dayRecord({ date: "2026-11-22", isWorkDay: false, expectedMinutes: 0, periods: [], punches: [] }),
      holidayDay({ date: "2026-11-20" }),
      dayRecord({ date: "2026-11-19", isWorkDay: false, expectedMinutes: 0, periods: [], punches: [] }),
      dayRecord({ date: "2026-11-18", isWorkDay: false, expectedMinutes: 0, periods: [], punches: [] }),
    ];
    const items = groupDays(days, "2026-11-28");
    expect(items).toEqual([
      { kind: "off", noPunch: false, days: [days[0]] },
      { kind: "off", noPunch: false, holiday: true, days: [days[1]] },
      { kind: "off", noPunch: false, days: [days[2], days[3]] },
    ]);
  });

  it("cartão do feriado sem marcação: data + 'Feriado · {nome}', sem 'Folga' nem ações, sem violações", async () => {
    const day = holidayDay({ date: "2026-11-20" });
    const { container } = render(<DaysOffCard days={[day]} />);

    const card = screen.getByRole("article", { name: daysOffLabel([day]) });
    expect(within(card).getByRole("heading", { level: 2 })).toHaveTextContent(daysOffLabel([day]));
    expect(within(card).getByText(`Feriado · ${HOLIDAY.name}`)).toBeInTheDocument();
    expect(within(card).queryByText("Folga")).not.toBeInTheDocument();
    expect(within(card).queryByRole("button")).not.toBeInTheDocument();
    expect(await axe(container)).toHaveNoViolations();
  });

  it("feriado com marcação: DayCard normal com a etiqueta antes das demais", async () => {
    const worked = punch({ punchId: 801, localTime: "09:00", status: "pending", pendingReason: "manual", workDate: YESTERDAY });
    const { container } = render(
      <DayCard
        day={holidayDay({ hasPending: true, punches: [worked], justification: dayJustification() })}
        today={TODAY}
        timeZone={TIME_ZONE}
      />,
    );

    const card = screen.getByRole("article");
    const header = within(card).getAllByRole("button")[0] ?? card;
    const tags = Array.from(header.querySelectorAll("span.rounded-sm")).map((tag) => tag.textContent ?? "");
    expect(tags[0]).toBe(`Feriado · ${HOLIDAY.name}`);
    expect(tags.length).toBeGreaterThan(1);
    expect(await axe(container)).toHaveNoViolations();
  });

  it("dia sem feriado não mostra a etiqueta", () => {
    renderCard(today([5, null, null, null], [original]));
    expect(screen.queryByText(/^Feriado ·/)).not.toBeInTheDocument();
  });
});
