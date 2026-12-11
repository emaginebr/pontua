namespace Pontua.Domain.Models;

/// <summary>
/// Dados de cobrança da empresa (005, FR-001/FR-002), 1:1. CPF/CNPJ só com dígitos; nunca em log (FR-024). Pertence à
/// empresa, não à pessoa: um novo responsável pode alterá-los.
/// </summary>
public class CompanyBillingProfile
{
    public const int CPF_LENGTH = 11;
    public const int CNPJ_LENGTH = 14;

    public long CompanyBillingProfileId { get; set; }
    public long CompanyId { get; set; }

    /// <summary>Nome ou razão social.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>CPF (11) ou CNPJ (14), só dígitos.</summary>
    public string CpfCnpj { get; set; } = string.Empty;

    public string Email { get; set; } = string.Empty;

    /// <summary>Cliente no provedor de pagamento, preenchido na 1ª cobrança; limpo quando o CPF/CNPJ muda (008).</summary>
    public string? ProviderCustomerId { get; set; }

    /// <summary>
    /// Quando o cadastro no provedor teve as notificações desligadas (008, R-06); nulo = pendente para a rotina diária.
    /// </summary>
    public DateTime? ProviderNotificationsDisabledAt { get; set; }

    public long? UpdatedByUserId { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public bool IsCompany => CpfCnpj.Length == CNPJ_LENGTH;
}
