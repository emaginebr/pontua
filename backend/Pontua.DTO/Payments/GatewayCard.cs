namespace Pontua.DTO.Payments;

// Porta de pagamento (008, R-01/R-09/R-10): dados de cartão neutros. Passam pela API só na requisição — nunca gravados,
// logados ou devolvidos. ToString() devolve "***" em tudo que carrega cartão, titular ou token.

/// <summary>Resultado de uma cobrança no cartão (008).</summary>
public enum GatewayCardOutcome
{
    /// <summary>Capturada na hora.</summary>
    Approved = 1,

    /// <summary>Em análise (ex.: risco): confirmação depois, por aviso ou consulta.</summary>
    Pending = 2,

    /// <summary>Cartão recusado (operadora/emissor) → 402 <c>payment_refused</c>.</summary>
    Refused = 3,

    /// <summary>Dados recusados pelo provedor sem ser recusa do cartão → 400 <c>card_invalid</c> (nunca reenviar).</summary>
    Invalid = 4
}

/// <summary>Cartão digitado.</summary>
public class GatewayCreditCard
{
    public string HolderName { get; set; } = string.Empty;
    public string Number { get; set; } = string.Empty;
    public string ExpiryMonth { get; set; } = string.Empty;
    public string ExpiryYear { get; set; } = string.Empty;
    public string Ccv { get; set; } = string.Empty;

    public override string ToString() => "***";
}

/// <summary>Titular do cartão (dados pessoais).</summary>
public class GatewayCardHolder
{
    public string Name { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string CpfCnpj { get; set; } = string.Empty;
    public string PostalCode { get; set; } = string.Empty;
    public string AddressNumber { get; set; } = string.Empty;
    public string? AddressComplement { get; set; }
    public string? Phone { get; set; }

    public override string ToString() => "***";
}

/// <summary>Cartão para uma cobrança: digitado (<see cref="CreditCard"/> + <see cref="Holder"/>) ou token salvo.</summary>
public class GatewayCardPayment
{
    public GatewayCreditCard? CreditCard { get; set; }
    public GatewayCardHolder? Holder { get; set; }

    /// <summary>Token do cartão salvo (já decifrado, só nesta requisição).</summary>
    public string? Token { get; set; }

    /// <summary>IP do comprador (obrigatório no provedor).</summary>
    public string RemoteIp { get; set; } = string.Empty;

    public bool UsesToken => !string.IsNullOrWhiteSpace(Token);

    public override string ToString() => "***";
}

/// <summary>Pedido de tokenização (cartão salvo, R-10).</summary>
public class GatewayTokenizeRequest
{
    /// <summary>Cliente no provedor: o token só vale com ele.</summary>
    public string CustomerId { get; set; } = string.Empty;

    public GatewayCreditCard CreditCard { get; set; } = new();
    public GatewayCardHolder Holder { get; set; } = new();
    public string RemoteIp { get; set; } = string.Empty;

    public override string ToString() => "***";
}

/// <summary>Token gerado pelo provedor, com bandeira e final. O token só é gravado cifrado.</summary>
public class GatewayCardToken
{
    public string Token { get; set; } = string.Empty;
    public string? CardBrand { get; set; }
    public string? CardLast4 { get; set; }

    public override string ToString() => "***";
}

/// <summary>Resultado de pagar uma cobrança existente ou trocar o cartão da assinatura.</summary>
public class GatewayCardResult
{
    public GatewayCardOutcome Outcome { get; set; }

    /// <summary>Cobrança atualizada (pagar cobrança); nula na troca de cartão ou na recusa.</summary>
    public GatewayPaymentInfo? Payment { get; set; }

    public string? CardBrand { get; set; }
    public string? CardLast4 { get; set; }
}
