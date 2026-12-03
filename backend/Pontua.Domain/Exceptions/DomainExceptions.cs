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
    public const string PAYMENT_DECLINED = "payment_declined";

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
/// Serviço de pagamento fora do ar, timeout, 429/5xx ou recusando a configuração (005) → 503
/// <c>payment_gateway_unavailable</c>. Nada fica pendente pela metade (plan.md › Fluxos-chave).
/// </summary>
public class PaymentGatewayException : DomainException, ICodedException
{
    public const string PAYMENT_GATEWAY_UNAVAILABLE = "payment_gateway_unavailable";
    public const string DEFAULT_MESSAGE = "Não foi possível falar com o serviço de pagamento. Tente de novo em instantes.";

    public PaymentGatewayException(string message = DEFAULT_MESSAGE) : base(message) { }

    public string Code => PAYMENT_GATEWAY_UNAVAILABLE;
}
