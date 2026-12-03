namespace Pontua.DTO.Payments;

/// <summary>Cliente da empresa no provedor (FR-002, R-07). CPF/CNPJ só com dígitos; nunca logar.</summary>
public class GatewayCustomerRequest
{
    public long CompanyId { get; set; }

    /// <summary>Cliente já criado (<c>cus_…</c>): é atualizado e reaproveitado.</summary>
    public string? ExistingCustomerId { get; set; }

    public string Name { get; set; } = string.Empty;
    public string CpfCnpj { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
}
