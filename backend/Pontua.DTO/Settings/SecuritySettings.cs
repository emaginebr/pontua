namespace Pontua.DTO.Settings;

/// <summary>
/// Seção <c>Security</c> (008, research R-10). <c>SecretEncryptionKey</c> (variável <c>Security__SecretEncryptionKey</c>,
/// só em secrets) é a chave AES-256 em base64 (32 bytes) que cifra o token do cartão salvo. Opcional: vazia = cartão
/// salvo desligado; presente e inválida = a API não sobe. As mensagens nunca mostram o valor.
/// </summary>
public class SecuritySettings
{
    public const string SECTION_NAME = "Security";
    public const int ENCRYPTION_KEY_BYTES = 32;

    public string SecretEncryptionKey { get; set; } = string.Empty;

    /// <summary>Há chave de cifragem: o cartão salvo fica disponível.</summary>
    public bool IsSavedCardEnabled => !string.IsNullOrWhiteSpace(SecretEncryptionKey);

    /// <summary>Bytes da chave (válida) ou nulo quando ausente/inválida.</summary>
    public byte[]? DecodeEncryptionKey()
    {
        if (!IsSavedCardEnabled)
            return null;
        try
        {
            var bytes = Convert.FromBase64String(SecretEncryptionKey.Trim());
            return bytes.Length == ENCRYPTION_KEY_BYTES ? bytes : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    /// <summary>Erros de configuração; as mensagens nomeiam o item, nunca o valor.</summary>
    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (IsSavedCardEnabled && DecodeEncryptionKey() == null)
            errors.Add($"Security:SecretEncryptionKey deve ser uma chave de {ENCRYPTION_KEY_BYTES} bytes em base64 " +
                       "(use a variável Security__SecretEncryptionKey).");
        return errors;
    }
}
