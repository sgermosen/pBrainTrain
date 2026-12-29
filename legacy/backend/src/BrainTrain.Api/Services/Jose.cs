using System.Buffers;
using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace BrainTrain.Api.Services;

/// <summary>
/// Lo mínimo de JWT/JWS para hablar con Google (RS256) y Apple (ES256): firmar las credenciales
/// del servidor y leer lo que firma Apple. Sin dependencias: base64url y System.Security.Cryptography.
/// </summary>
internal static class Jose
{
    public static string Base64UrlEncode(ReadOnlySpan<byte> data) => Base64Url.EncodeToString(data);

    /// <summary>Decodifica base64url, con o sin relleno "=". false si no es base64url válido.</summary>
    public static bool TryBase64UrlDecode(string? value, out byte[] bytes)
    {
        bytes = [];
        if (string.IsNullOrEmpty(value))
            return false;
        try
        {
            bytes = Base64Url.DecodeFromChars(value.AsSpan().TrimEnd('='));
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    /// <summary>Un objeto JSON escrito por <paramref name="write"/> (sin reflexión: el orden y los tipos quedan explícitos).</summary>
    public static byte[] Json(Action<Utf8JsonWriter> write)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            write(writer);
            writer.WriteEndObject();
        }
        return buffer.WrittenSpan.ToArray();
    }

    /// <summary>JWT ES256 (ECDSA P-256 + SHA-256, firma r||s de 64 bytes).</summary>
    public static string SignEs256(ECDsa key, Action<Utf8JsonWriter> header, Action<Utf8JsonWriter> claims) =>
        Sign("ES256", header, claims,
            data => key.SignData(data, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));

    /// <summary>JWT RS256 (RSA PKCS#1 v1.5 + SHA-256).</summary>
    public static string SignRs256(RSA key, Action<Utf8JsonWriter> header, Action<Utf8JsonWriter> claims) =>
        Sign("RS256", header, claims,
            data => key.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));

    private static string Sign(string alg, Action<Utf8JsonWriter> header, Action<Utf8JsonWriter> claims, Func<byte[], byte[]> sign)
    {
        var signingInput = Base64UrlEncode(Json(w =>
                           {
                               w.WriteString("alg", alg);
                               header(w);
                           }))
                           + "." + Base64UrlEncode(Json(claims));
        return signingInput + "." + Base64UrlEncode(sign(Encoding.ASCII.GetBytes(signingInput)));
    }

    /// <summary>
    /// Clave privada EC P-256 de un .p8 de Apple: PEM PKCS#8, o su base64 sin encabezados. Acepta
    /// los saltos de línea escritos como "\n" (así suelen viajar en una variable de entorno).
    /// Null si falta o no es una clave P-256 válida.
    /// </summary>
    public static ECDsa? TryImportP8(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        var text = value.Replace("\\n", "\n", StringComparison.Ordinal).Trim();
        var key = ECDsa.Create();
        try
        {
            if (text.Contains("-----BEGIN", StringComparison.Ordinal))
                key.ImportFromPem(text);
            else
                key.ImportPkcs8PrivateKey(Convert.FromBase64String(text), out _);
            if (key.KeySize == 256)
                return key;
        }
        catch (Exception e) when (e is CryptographicException or ArgumentException or FormatException)
        {
            // clave inválida: se descarta abajo
        }
        key.Dispose();
        return null;
    }
}
