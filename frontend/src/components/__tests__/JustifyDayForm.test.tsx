import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { axe } from "vitest-axe";
import { JustifyDayForm } from "../JustifyDayForm";
import type { JustifyDayFormProps, JustifyDayInput } from "../JustifyDayForm";
import { Toaster } from "../Toaster";
import { ConnectivityProvider } from "../../Contexts/ConnectivityContext";
import { ApiError, NETWORK_ERROR_STATUS } from "../../Services/apiClient";
import type { DayJustification } from "../../types/justification";

const DATE = "2026-12-15";
const FORM_ID = "justify-test";

const justification = (overrides: Partial<DayJustification> = {}): DayJustification => ({
  justificationId: 42,
  memberId: 7,
  date: DATE,
  type: "medical",
  status: "pending",
  note: null,
  createdBy: { memberId: 7, name: "Ana Souza" },
  createdAt: "2026-12-16T10:40:00Z",
  reviewedBy: null,
  reviewedAt: null,
  reviewNote: null,
  ...overrides,
});

const setup = (props: Partial<JustifyDayFormProps> = {}) => {
  const submit = vi.fn<(input: JustifyDayInput) => Promise<DayJustification>>().mockResolvedValue(justification());
  const onDone = vi.fn<(result: DayJustification) => void>();
  const onConflict = vi.fn<() => void>();
  const onSendingChange = vi.fn<(sending: boolean) => void>();
  render(
    <ConnectivityProvider>
      <main>
        <JustifyDayForm
          id={FORM_ID}
          mode="request"
          submit={submit}
          onDone={onDone}
          onConflict={onConflict}
          onSendingChange={onSendingChange}
          {...props}
        />
        {/* A ação primária fica fora do formulário (FormActionBar), ligada por `form` */}
        <button type="submit" form={FORM_ID}>
          Enviar
        </button>
      </main>
      <Toaster />
    </ConnectivityProvider>,
  );
  return { submit, onDone, onConflict, onSendingChange, user: userEvent.setup() };
};

describe("JustifyDayForm (feature 012, components.md §22.2/§23.3)", () => {
  it("modo request: três tipos, observação com contador e aviso de aprovação, sem violações", async () => {
    setup();
    const group = screen.getByRole("group", { name: "Tipo" });
    expect(within(group).getAllByRole("radio")).toHaveLength(3);
    expect(screen.getByRole("radio", { name: /Dispensa/ })).toBeInTheDocument();
    expect(screen.getByRole("radio", { name: /Feriado/ })).toBeInTheDocument();
    expect(screen.getByRole("radio", { name: /Justificativa médica/ })).toBeInTheDocument();
    expect(group).toBeInTheDocument();
    expect(screen.getByText(/aguardando aprovação/)).toBeInTheDocument();
    expect(screen.getByText("O responsável verá a observação ao analisar o pedido.")).toBeInTheDocument();
    expect(screen.getByText("0/500")).toBeInTheDocument();
    expect(await axe(document.body)).toHaveNoViolations();
  });

  it("modo direct com nome: ajuda com o primeiro nome e aviso do efeito imediato", () => {
    setup({ mode: "direct", memberName: "Bia Souza" });
    expect(screen.getByText("Bia verá a observação no histórico.")).toBeInTheDocument();
    expect(screen.getByText(/As horas previstas do dia são zeradas/)).toBeInTheDocument();
  });

  it("enviar sem tipo mostra o erro no grupo, foca o primeiro rádio e não chama a API", async () => {
    const { submit, user } = setup();
    await user.click(screen.getByRole("button", { name: "Enviar" }));

    expect(await screen.findByText("Escolha o tipo da justificativa.")).toBeInTheDocument();
    expect(screen.getAllByRole("radio")[0]).toHaveFocus();
    expect(submit).not.toHaveBeenCalled();
    expect(await axe(document.body)).toHaveNoViolations();
  });

  it("envia tipo e observação aparada; 201 mostra o toast e chama onDone", async () => {
    const { submit, onDone, onSendingChange, user } = setup();
    await user.click(screen.getByRole("radio", { name: /Justificativa médica/ }));
    await user.type(screen.getByLabelText(/Observação/), "  Consulta às 10h  ");
    await user.click(screen.getByRole("button", { name: "Enviar" }));

    await waitFor(() => expect(submit).toHaveBeenCalledWith({ type: "medical", note: "Consulta às 10h" }));
    await waitFor(() => expect(onDone).toHaveBeenCalledTimes(1));
    expect(await screen.findByText("Pedido enviado")).toBeInTheDocument();
    expect(onSendingChange).toHaveBeenCalledWith(true);
  });

  it("observação vazia vai como null e o campo limita a 500", async () => {
    const { submit, user } = setup();
    expect(screen.getByLabelText(/Observação/)).toHaveAttribute("maxLength", "500");
    await user.click(screen.getByRole("radio", { name: /Feriado/ }));
    await user.click(screen.getByRole("button", { name: "Enviar" }));
    await waitFor(() => expect(submit).toHaveBeenCalledWith({ type: "holiday", note: null }));
  });

  it.each([
    [400, "Não foi possível justificar este dia. Ele pode não ser um dia de trabalho ou estar fora do período do vínculo."],
    [403, "Você não tem permissão para justificar este dia."],
  ])("%i mostra o aviso de erro no topo, com foco, e não sai da tela", async (status, text) => {
    const { submit, onDone, user } = setup();
    submit.mockRejectedValueOnce(new ApiError(status, ""));
    await user.click(screen.getByRole("radio", { name: /Dispensa/ }));
    await user.click(screen.getByRole("button", { name: "Enviar" }));

    const alert = await screen.findByRole("alert");
    expect(alert).toHaveTextContent(text);
    await waitFor(() => expect(alert).toHaveFocus());
    expect(onDone).not.toHaveBeenCalled();
    expect(await axe(document.body)).toHaveNoViolations();
  });

  it("falha de rede mostra 'Sem conexão' e preserva tipo e observação", async () => {
    const { submit, user } = setup();
    submit.mockRejectedValueOnce(new ApiError(NETWORK_ERROR_STATUS, "rede", [], true));
    await user.click(screen.getByRole("radio", { name: /Dispensa/ }));
    await user.type(screen.getByLabelText(/Observação/), "Troca de turno");
    await user.click(screen.getByRole("button", { name: "Enviar" }));

    expect(await screen.findByRole("alert")).toHaveTextContent(/Sem conexão/);
    expect(screen.getByRole("radio", { name: /Dispensa/ })).toBeChecked();
    expect(screen.getByLabelText(/Observação/)).toHaveValue("Troca de turno");
  });

  it("409 avisa em toast e chama onConflict", async () => {
    const { submit, onConflict, onDone, user } = setup();
    submit.mockRejectedValueOnce(new ApiError(409, "Já existe."));
    await user.click(screen.getByRole("radio", { name: /Dispensa/ }));
    await user.click(screen.getByRole("button", { name: "Enviar" }));

    await waitFor(() => expect(onConflict).toHaveBeenCalledTimes(1));
    expect(await screen.findByText("Este dia já tem uma justificativa")).toBeInTheDocument();
    expect(onDone).not.toHaveBeenCalled();
  });
});

describe("JustifyDayForm — parte do dia (feature 013, T010)", () => {
  const choosePartial = async (user: ReturnType<typeof userEvent.setup>) => {
    await user.click(screen.getByRole("radio", { name: "Parte do dia" }));
  };
  /** `input type="time"` no jsdom: troca o valor direto (o seletor nativo não existe) */
  const setTime = (label: string, value: string) => fireEvent.change(screen.getByLabelText(label), { target: { value } });

  it("padrão é Dia inteiro, sem campos de horário, e envia sem intervalo", async () => {
    const { submit, user } = setup();
    expect(screen.getByRole("radiogroup", { name: "Abrangência" })).toBeInTheDocument();
    expect(screen.getByRole("radio", { name: "Dia inteiro" })).toBeChecked();
    expect(screen.queryByLabelText("Início")).not.toBeInTheDocument();
    await user.click(screen.getByRole("radio", { name: /Dispensa/ }));
    await user.click(screen.getByRole("button", { name: "Enviar" }));
    await waitFor(() => expect(submit).toHaveBeenCalledWith({ type: "dayOff", note: null }));
  });

  it("parte do dia: campos Início/Fim, duração calculada e texto de apoio, sem violações", async () => {
    const { user } = setup();
    await choosePartial(user);
    expect(screen.getByLabelText("Início")).toHaveAttribute("type", "time");
    expect(screen.getByLabelText("Fim")).toHaveAttribute("type", "time");
    expect(screen.getByText(/O restante do dia continua sendo marcado/)).toBeInTheDocument();
    setTime("Início", "08:00");
    setTime("Fim", "09:30");
    expect(screen.getByText("Duração justificada: 1 h 30 min")).toBeInTheDocument();
    expect(await axe(document.body)).toHaveNoViolations();
  });

  it("envia o intervalo da parte do dia", async () => {
    const { submit, user } = setup({ mode: "direct" });
    await user.click(screen.getByRole("radio", { name: /Justificativa médica/ }));
    await choosePartial(user);
    setTime("Início", "08:00");
    setTime("Fim", "12:00");
    expect(screen.getByText("Duração justificada: 4 h")).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Enviar" }));
    await waitFor(() =>
      expect(submit).toHaveBeenCalledWith({ type: "medical", note: null, startTime: "08:00", endTime: "12:00" }),
    );
  });

  it("pedido do colaborador (modo request, T011): envia o intervalo e explica a aprovação", async () => {
    const { submit, user } = setup();
    await user.click(screen.getByRole("radio", { name: /Dispensa/ }));
    await choosePartial(user);
    setTime("Início", "14:00");
    setTime("Fim", "16:00");
    expect(screen.getByText(/Depois de aprovado, as horas previstas do dia diminuem/)).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Enviar" }));
    await waitFor(() =>
      expect(submit).toHaveBeenCalledWith({ type: "dayOff", note: null, startTime: "14:00", endTime: "16:00" }),
    );
  });

  it("fim antes do início: erro ligado ao campo Fim, foco nele e não chama a API", async () => {
    const { submit, user } = setup();
    await user.click(screen.getByRole("radio", { name: /Justificativa médica/ }));
    await choosePartial(user);
    setTime("Início", "12:00");
    setTime("Fim", "08:00");
    await user.click(screen.getByRole("button", { name: "Enviar" }));

    const end = screen.getByLabelText("Fim");
    expect(end).toHaveAttribute("aria-invalid", "true");
    expect(end).toHaveAccessibleDescription(/O fim precisa ser depois do início/);
    expect(end).toHaveFocus();
    expect(submit).not.toHaveBeenCalled();
    expect(await axe(document.body)).toHaveNoViolations();
  });

  it("horários vazios: erro em Início, com foco", async () => {
    const { submit, user } = setup();
    await user.click(screen.getByRole("radio", { name: /Feriado/ }));
    await choosePartial(user);
    await user.click(screen.getByRole("button", { name: "Enviar" }));
    expect(screen.getByLabelText("Início")).toHaveAccessibleDescription(/Informe o horário de início/);
    expect(screen.getByLabelText("Início")).toHaveFocus();
    expect(submit).not.toHaveBeenCalled();
  });

  it("400 do servidor em endTime vai para o campo Fim", async () => {
    const { submit, user } = setup();
    submit.mockRejectedValueOnce(
      new ApiError(400, "Dados inválidos", [{ campo: "endTime", mensagem: "O fim deve ser depois do início." }]),
    );
    await user.click(screen.getByRole("radio", { name: /Dispensa/ }));
    await choosePartial(user);
    setTime("Início", "08:00");
    setTime("Fim", "10:00");
    await user.click(screen.getByRole("button", { name: "Enviar" }));

    await waitFor(() =>
      expect(screen.getByLabelText("Fim")).toHaveAccessibleDescription(/O fim deve ser depois do início\./),
    );
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
  });
});
