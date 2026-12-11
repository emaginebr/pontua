namespace Pontua.Domain.Exceptions;

/// <summary>Erro de um campo de entrada (vira <c>{ campo, mensagem }</c> no envelope de erro).</summary>
public sealed record FieldError(string Field, string Message);

/// <summary>Base das exceções de domínio mapeadas pelos controllers para 4xx (R-15).</summary>
public abstract class DomainException : Exception
{
    protected DomainException(string message, IEnumerable<FieldError>? errors = null) : base(message)
    {
        Errors = errors?.ToList() ?? new List<FieldError>();
    }

    public IReadOnlyList<FieldError> Errors { get; }
}

/// <summary>Entrada inválida → 400.</summary>
public class ValidationException : DomainException
{
    public ValidationException(string message, IEnumerable<FieldError>? errors = null) : base(message, errors) { }

    public ValidationException(string field, string message) : base(message, new[] { new FieldError(field, message) }) { }
}

/// <summary>Não autenticado ou credenciais inválidas → 401.</summary>
public class UnauthorizedException : DomainException
{
    public UnauthorizedException(string message = "Não autenticado.") : base(message) { }
}

/// <summary>Membro sem permissão para a operação → 403.</summary>
public class ForbiddenException : DomainException
{
    public ForbiddenException(string message = "Você não tem permissão para esta operação.") : base(message) { }
}

/// <summary>Recurso inexistente ou empresa sem vínculo ativo → 404.</summary>
public class NotFoundException : DomainException
{
    public NotFoundException(string message) : base(message) { }
}

/// <summary>Conflito de estado → 409.</summary>
public class ConflictException : DomainException
{
    public ConflictException(string message) : base(message) { }
}

/// <summary>Regra de negócio violada → 422.</summary>
public class BusinessRuleException : DomainException
{
    public BusinessRuleException(string message) : base(message) { }
}

/// <summary>Recusa (422) com <c>codigo</c> legível pelo app no envelope de erro (004).</summary>
public interface ICodedException
{
    /// <summary>Valor de <c>codigo</c> no envelope de erro.</summary>
    string Code { get; }
}

/// <summary>
/// Ação sobre cargo arquivado (renomear, jornada, convite, troca de cargo, reativar membro do cargo) → 422 com
/// <c>codigo = position_archived</c> (004 › R-11).
/// </summary>
public class PositionArchivedException : BusinessRuleException, ICodedException
{
    public const string POSITION_ARCHIVED = "position_archived";

    public PositionArchivedException(string message) : base(message) { }

    public string Code => POSITION_ARCHIVED;
}

/// <summary>
/// Recusa por plano (004, R-07) → 422 com <c>codigo</c> no envelope de erro (e <c>gap</c> no downgrade bloqueado).
/// </summary>
public class PlanLimitException : BusinessRuleException, ICodedException
{
    public const string PLAN_LIMIT_TEAMS = "plan_limit_teams";
    public const string PLAN_LIMIT_MEMBERS = "plan_limit_members";
    public const string PLAN_LIMIT_POSITIONS = "plan_limit_positions";
    public const string PLAN_DOWNGRADE_BLOCKED = "plan_downgrade_blocked";

    public PlanLimitException(string code, string message, Pontua.DTO.Plans.DowngradeGapInfo? gap = null) : base(message)
    {
        Code = code;
        Gap = gap;
    }

    /// <summary>Valor de <c>codigo</c> no envelope de erro.</summary>
    public string Code { get; }

    /// <summary>Diferença para caber no destino (só em <see cref="PLAN_DOWNGRADE_BLOCKED"/>).</summary>
    public Pontua.DTO.Plans.DowngradeGapInfo? Gap { get; }
}

/// <summary>
/// Empresa bloqueada por falta de pagamento (005, R-06) → 422 com <c>codigo = company_blocked</c>. A mensagem depende
/// do papel: o responsável pode pagar ou ir para o Grátis; os demais falam com ele.
/// </summary>
public class CompanyBlockedException : BusinessRuleException, ICodedException
{
    public const string COMPANY_BLOCKED = "company_blocked";
    public const string OWNER_MESSAGE =
        "A empresa está bloqueada por falta de pagamento. Pague a cobrança pendente ou mude para o plano Grátis.";
    public const string MEMBER_MESSAGE =
        "A empresa está bloqueada por falta de pagamento. Fale com o responsável pela empresa.";

    public CompanyBlockedException(bool isOwner) : base(isOwner ? OWNER_MESSAGE : MEMBER_MESSAGE) { }

    public string Code => COMPANY_BLOCKED;
}

/// <summary>Contratar ou trocar para plano pago sem dados de cobrança (005) → 422 <c>billing_profile_required</c>.</summary>
public class BillingProfileRequiredException : BusinessRuleException, ICodedException
{
    public const string BILLING_PROFILE_REQUIRED = "billing_profile_required";
    public const string DEFAULT_MESSAGE = "Informe os dados de cobrança antes de contratar.";

    public BillingProfileRequiredException() : base(DEFAULT_MESSAGE) { }

    public string Code => BILLING_PROFILE_REQUIRED;
}

/// <summary>
/// Pagamento desligado ou serviço de pagamento fora do ar, timeout, 429/5xx ou recusando a configuração (005; 008 renomeia
/// <c>payment_gateway_unavailable</c>) → 503 <c>payment_unavailable</c> com mensagem fixa. Nada fica pendente pela metade.
/// </summary>
public class PaymentUnavailableException : DomainException, ICodedException
{
    public const string PAYMENT_UNAVAILABLE = "payment_unavailable";
    public const string DEFAULT_MESSAGE = "Pagamento temporariamente indisponível. Tente de novo mais tarde.";

    public PaymentUnavailableException() : base(DEFAULT_MESSAGE) { }

    public string Code => PAYMENT_UNAVAILABLE;
}

/// <summary>
/// Cartão recusado (008; substitui <c>payment_declined</c>) → 402 <c>payment_refused</c>, com a cobrança recusada em
/// <c>dados</c> quando disponível. Mensagem fixa conforme o cartão: digitado ou salvo.
/// </summary>
public class PaymentRefusedException : DomainException, ICodedException, IDataException
{
    public const string PAYMENT_REFUSED = "payment_refused";
    public const string CARD_MESSAGE = "O cartão foi recusado. Use outro cartão.";
    public const string SAVED_CARD_MESSAGE = "O cartão salvo foi recusado. Use outro cartão.";

    public PaymentRefusedException(Pontua.DTO.Billing.PaymentDetailInfo? payment = null, bool savedCard = false)
        : base(savedCard ? SAVED_CARD_MESSAGE : CARD_MESSAGE)
    {
        Payment = payment;
        SavedCard = savedCard;
    }

    public string Code => PAYMENT_REFUSED;

    /// <summary>Cobrança recusada (status <c>declined</c>).</summary>
    public Pontua.DTO.Billing.PaymentDetailInfo? Payment { get; }

    /// <summary>A recusa foi do cartão salvo (o cartão continua salvo).</summary>
    public bool SavedCard { get; }

    public object? ErrorData => Payment;
}

/// <summary>
/// Dados do cartão rejeitados pelo provedor sem ser recusa (008) → 400 <c>card_invalid</c>. Nunca reenviado
/// automaticamente; a mensagem do provedor não é repassada.
/// </summary>
public class CardInvalidException : ValidationException, ICodedException
{
    public const string CARD_INVALID = "card_invalid";
    public const string DEFAULT_MESSAGE = "Não foi possível processar o cartão. Confira os dados.";

    public CardInvalidException() : base(DEFAULT_MESSAGE) { }

    public string Code => CARD_INVALID;
}

/// <summary>
/// Pagador recusado pelo provedor (CPF/CNPJ, e-mail…) (008; substitui o repasse da descrição do provedor) → 400
/// <c>payer_invalid</c> com mensagem fixa; quando o campo é conhecido, o erro vai nele com a mesma mensagem.
/// </summary>
public class PayerInvalidException : ValidationException, ICodedException
{
    public const string PAYER_INVALID = "payer_invalid";
    public const string DEFAULT_MESSAGE =
        "Não foi possível gerar a cobrança. Confira o CPF ou CNPJ e os dados de cobrança.";

    public PayerInvalidException(string? field = null)
        : base(DEFAULT_MESSAGE, string.IsNullOrWhiteSpace(field) ? null : new[] { new FieldError(field!, DEFAULT_MESSAGE) }) { }

    public string Code => PAYER_INVALID;
}

/// <summary>Cartão salvo ausente ou que não vale mais para o pagador atual (008, R-10) → 400 <c>saved_card_unavailable</c>.</summary>
public class SavedCardUnavailableException : ValidationException, ICodedException
{
    public const string SAVED_CARD_UNAVAILABLE = "saved_card_unavailable";
    public const string NO_CARD_MESSAGE = "Não há cartão salvo. Use outro cartão.";
    public const string OTHER_PAYER_MESSAGE =
        "O cartão salvo não vale mais para estes dados de cobrança. Use outro cartão.";

    public SavedCardUnavailableException(bool otherPayer = false) : base(otherPayer ? OTHER_PAYER_MESSAGE : NO_CARD_MESSAGE) { }

    public string Code => SAVED_CARD_UNAVAILABLE;
}

/// <summary>
/// Mesma tentativa de troca PIX/boleto já aguardando pagamento (008, R-11) → 409 <c>payment_pending</c>, com a pendente em
/// <c>dados</c>.
/// </summary>
public class PaymentPendingException : ConflictException, ICodedException, IDataException
{
    public const string PAYMENT_PENDING = "payment_pending";
    public const string DEFAULT_MESSAGE = "Já existe um pagamento aguardando para esta contratação.";

    public PaymentPendingException(Pontua.DTO.Billing.PaymentDetailInfo? payment = null) : base(DEFAULT_MESSAGE)
    {
        Payment = payment;
    }

    public string Code => PAYMENT_PENDING;

    public Pontua.DTO.Billing.PaymentDetailInfo? Payment { get; }

    public object? ErrorData => Payment;
}

/// <summary>Pagar cobrança que não é renovação pendente/vencida (008) → 422 <c>payment_not_payable</c>.</summary>
public class PaymentNotPayableException : BusinessRuleException, ICodedException
{
    public const string PAYMENT_NOT_PAYABLE = "payment_not_payable";
    public const string DEFAULT_MESSAGE = "Só é possível pagar uma cobrança pendente.";

    public PaymentNotPayableException() : base(DEFAULT_MESSAGE) { }

    public string Code => PAYMENT_NOT_PAYABLE;
}

/// <summary>Exceção que leva um objeto em <c>dados</c> no envelope de erro (008: <c>payment_refused</c>, <c>payment_pending</c>).</summary>
public interface IDataException
{
    object? ErrorData { get; }
}

/// <summary>
/// Conta com validação de email exigida e ainda não validada (007, R-05) → 403 <c>email_not_verified</c>. Lançada pelo
/// <c>EmailVerificationFilter</c> (rotas fora de <c>api/auth/*</c>) e no aceite de convite com outro email.
/// </summary>
public class EmailNotVerifiedException : ForbiddenException, ICodedException
{
    public const string EMAIL_NOT_VERIFIED = "email_not_verified";
    public const string DEFAULT_MESSAGE = "Valide seu email para continuar.";

    public EmailNotVerifiedException() : base(DEFAULT_MESSAGE) { }

    public string Code => EMAIL_NOT_VERIFIED;
}

/// <summary>Conflito (409) com <c>codigo</c> legível pelo app (007: <c>email_in_use</c>, <c>email_already_verified</c>).</summary>
public class CodedConflictException : ConflictException, ICodedException
{
    public const string EMAIL_IN_USE = "email_in_use";
    public const string EMAIL_ALREADY_VERIFIED = "email_already_verified";
    public const string EMAIL_ALREADY_VERIFIED_MESSAGE = "Seu email já está validado.";

    /// <summary>007 (R-09): reenvio pedido para convite sem email do convidado.</summary>
    public const string INVITATION_WITHOUT_EMAIL = "invitation_without_email";

    /// <summary>007 (R-09): reenvio de convite revogado, expirado ou esgotado.</summary>
    public const string INVITATION_NOT_ACTIVE = "invitation_not_active";

    public CodedConflictException(string code, string message) : base(message)
    {
        Code = code;
    }

    public string Code { get; }
}

/// <summary>
/// Código de verificação recusado (007, FR-009) → 400 com <c>codigo</c>: <c>verification_code_invalid</c> (com
/// <see cref="AttemptsLeft"/>), <c>verification_code_expired</c> ou <c>verification_code_locked</c> (5 erros).
/// </summary>
public class VerificationCodeException : ValidationException, ICodedException
{
    public const string INVALID = "verification_code_invalid";
    public const string EXPIRED = "verification_code_expired";
    public const string LOCKED = "verification_code_locked";

    private VerificationCodeException(string code, string message, int? attemptsLeft) : base(message)
    {
        Code = code;
        AttemptsLeft = attemptsLeft;
    }

    public string Code { get; }

    /// <summary>Tentativas restantes (só em <see cref="INVALID"/>).</summary>
    public int? AttemptsLeft { get; }

    public static VerificationCodeException Invalid(int attemptsLeft) =>
        new(INVALID, "Código incorreto. Confira e tente de novo.", attemptsLeft);

    public static VerificationCodeException Expired() =>
        new(EXPIRED, "Este código expirou. Peça um código novo.", null);

    public static VerificationCodeException Locked() =>
        new(LOCKED, "Muitas tentativas erradas. Peça um código novo.", null);
}

/// <summary>Link de redefinição expirado, usado, substituído ou inexistente — sempre a mesma resposta (007, R-06) → 400.</summary>
public class PasswordResetInvalidException : ValidationException, ICodedException
{
    public const string PASSWORD_RESET_INVALID = "password_reset_invalid";
    public const string DEFAULT_MESSAGE = "Este link de redefinição não vale mais. Peça um novo.";

    public PasswordResetInvalidException() : base(DEFAULT_MESSAGE) { }

    public string Code => PASSWORD_RESET_INVALID;
}

/// <summary>
/// Limite de domínio contado no banco (007, R-07 camada 1) → 429 com <c>codigo</c> e <see cref="RetryAfterSeconds"/>:
/// <c>verification_resend_too_soon</c>, <c>verification_hourly_limit</c>.
/// </summary>
public class TooManyRequestsException : DomainException, ICodedException
{
    public const string VERIFICATION_RESEND_TOO_SOON = "verification_resend_too_soon";
    public const string VERIFICATION_HOURLY_LIMIT = "verification_hourly_limit";

    /// <summary>007 (R-09): reenvio do email do convite antes de 60 s do envio anterior.</summary>
    public const string INVITATION_EMAIL_TOO_SOON = "invitation_email_too_soon";

    public TooManyRequestsException(string code, string message, int retryAfterSeconds) : base(message)
    {
        Code = code;
        RetryAfterSeconds = Math.Max(1, retryAfterSeconds);
    }

    public string Code { get; }
    public int RetryAfterSeconds { get; }
}

/// <summary>Provedor de email não entregou o código (007, R-03) → 503 <c>email_unavailable</c>.</summary>
public class EmailUnavailableException : DomainException, ICodedException
{
    public const string EMAIL_UNAVAILABLE = "email_unavailable";
    public const string DEFAULT_MESSAGE = "Não foi possível enviar o código agora. Tente de novo em instantes.";

    public EmailUnavailableException() : base(DEFAULT_MESSAGE) { }

    public string Code => EMAIL_UNAVAILABLE;
}
