using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Pontua.DTO.Settings;
using Pontua.Infra.Interfaces.AppServices;

namespace Pontua.Infra.AppServices;

/// <summary>
/// AES-256-GCM (008, research R-10): nonce aleatório de 12 bytes por cifra, tag de 16 bytes e o resultado em
/// <c>base64(nonce|tag|cifra)</c>. A chave (32 bytes em base64) vem de <c>Security:SecretEncryptionKey</c>
/// (<see cref="SecuritySettings"/>); a subida já recusa chave inválida. Sem estado mutável: pode ser singleton.
/// </summary>
public sealed class AesGcmSecretProtector : ISecretProtector
{
    public const int NONCE_BYTES = 12;
    public const int TAG_BYTES = 16;

    private readonly byte[] _key;

    public AesGcmSecretProtector(IOptions<SecuritySettings> settings)
        : this(settings.Value.DecodeEncryptionKey()
               ?? throw new InvalidOperationException(
                   "Security:SecretEncryptionKey ausente ou inválida: o cartão salvo não pode ser ligado."))
    {
    }

    public AesGcmSecretProtector(byte[] key)
    {
        if (key == null || key.Length != SecuritySettings.ENCRYPTION_KEY_BYTES)
            throw new ArgumentException($"A chave deve ter {SecuritySettings.ENCRYPTION_KEY_BYTES} bytes.", nameof(key));
        _key = (byte[])key.Clone();
    }

    public string Protect(string plaintext)
    {
        ArgumentNullException.ThrowIfNull(plaintext);
        var plain = Encoding.UTF8.GetBytes(plaintext);
        var output = new byte[NONCE_BYTES + TAG_BYTES + plain.Length];
        var nonce = output.AsSpan(0, NONCE_BYTES);
        var tag = output.AsSpan(NONCE_BYTES, TAG_BYTES);
        var cipher = output.AsSpan(NONCE_BYTES + TAG_BYTES);
        RandomNumberGenerator.Fill(nonce);

        using var aes = new AesGcm(_key, TAG_BYTES);
        aes.Encrypt(nonce, plain, cipher, tag);
        CryptographicOperations.ZeroMemory(plain);
        return Convert.ToBase64String(output);
    }

    public bool TryUnprotect(string protectedValue, out string plaintext)
    {
        plaintext = string.Empty;
        if (string.IsNullOrWhiteSpace(protectedValue))
            return false;

        byte[] input;
        try
        {
            input = Convert.FromBase64String(protectedValue.Trim());
        }
        catch (FormatException)
        {
            return false;
        }

        if (input.Length <= NONCE_BYTES + TAG_BYTES)
            return false;

        var plain = new byte[input.Length - NONCE_BYTES - TAG_BYTES];
        try
        {
            using var aes = new AesGcm(_key, TAG_BYTES);
            aes.Decrypt(input.AsSpan(0, NONCE_BYTES), input.AsSpan(NONCE_BYTES + TAG_BYTES), input.AsSpan(NONCE_BYTES, TAG_BYTES), plain);
            plaintext = Encoding.UTF8.GetString(plain);
            return true;
        }
        catch (CryptographicException)
        {
            // Adulterado ou de outra chave: a autenticação do GCM falhou.
            return false;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
        }
    }
}
