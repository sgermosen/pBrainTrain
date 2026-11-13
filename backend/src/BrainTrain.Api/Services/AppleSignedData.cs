using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;

namespace BrainTrain.Api.Services;

/// <summary>
/// Raíces en las que se confía para los datos que firma Apple (JWS de la App Store Server API y de
/// las App Store Server Notifications). En producción, la Apple Root CA - G3 incluida en el
/// ensamblado (Resources/AppleRootCA-G3.cer); las pruebas inyectan una raíz propia.
/// </summary>
public sealed class AppleRootCertificates
{
    public const string AppleRootCaG3Resource = "BrainTrain.Api.AppleRootCA-G3.cer";

    public AppleRootCertificates(IEnumerable<X509Certificate2> roots) => Roots = roots.ToArray();

    public IReadOnlyList<X509Certificate2> Roots { get; }

    /// <summary>La Apple Root CA - G3 (https://www.apple.com/certificateauthority/) incluida en el ensamblado.</summary>
    public static AppleRootCertificates AppleRootCaG3()
    {
        using var stream = typeof(AppleRootCertificates).Assembly.GetManifestResourceStream(AppleRootCaG3Resource)
                           ?? throw new InvalidOperationException($"Falta el recurso {AppleRootCaG3Resource}.");
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return new AppleRootCertificates([X509CertificateLoader.LoadCertificate(buffer.ToArray())]);
    }
}

/// <summary>Transacción firmada por Apple (JWSTransactionDecodedPayload): lo que se verifica de ella.</summary>
public sealed record AppleTransaction(
    string TransactionId, string? OriginalTransactionId, string BundleId, string ProductId,
    string? Environment, DateTimeOffset? RevocationDate, int Quantity);

/// <summary>Notificación V2 del App Store (responseBodyV2DecodedPayload): lo que se usa de ella.</summary>
public sealed record AppleNotification(
    string NotificationType, string? Subtype, string? BundleId, string? Environment, string? SignedTransactionInfo);

/// <summary>
/// Verifica los JWS que firma Apple igual que su App Store Server Library: alg ES256; cadena x5c de
/// 3 certificados: la hoja con el OID de StoreKit (1.2.840.113635.100.6.11.1), el intermedio WWDR
/// (1.2.840.113635.100.6.2.1) y una raíz de <see cref="AppleRootCertificates"/> (la raíz que trae
/// el propio JWS no cuenta y no se descarga nada); vigente en la fecha de firma (signedDate) y
/// firma ECDSA P-256 de la hoja. Sin consulta OCSP en línea, como el modo sin conexión de esa librería.
/// </summary>
public sealed class AppleSignedDataVerifier(AppleRootCertificates trust, ILogger<AppleSignedDataVerifier> logger)
{
    internal const string LeafMarkerOid = "1.2.840.113635.100.6.11.1";
    internal const string IntermediateMarkerOid = "1.2.840.113635.100.6.2.1";

    /// <summary>La transacción de un signedTransactionInfo auténtico; null si no lo es o le faltan datos.</summary>
    public AppleTransaction? VerifyTransaction(string jws)
    {
        if (Verify(jws) is not { } p)
            return null;
        if (Str(p, "transactionId") is not { Length: > 0 } transactionId
            || Str(p, "bundleId") is not { Length: > 0 } bundleId
            || Str(p, "productId") is not { Length: > 0 } productId)
            return null;
        // Con revocationDate presente la compra está revocada, aunque la fecha no se pueda leer.
        DateTimeOffset? revoked = p.TryGetProperty("revocationDate", out var r) && r.ValueKind != JsonValueKind.Null
            ? Millis(p, "revocationDate") ?? DateTimeOffset.UnixEpoch
            : null;
        return new AppleTransaction(
            transactionId, Str(p, "originalTransactionId"), bundleId, productId, Str(p, "environment"),
            revoked, Int(p, "quantity") ?? 1);
    }

    /// <summary>La notificación de un signedPayload auténtico; null si no lo es.</summary>
    public AppleNotification? VerifyNotification(string signedPayload)
    {
        if (Verify(signedPayload) is not { } p || Str(p, "notificationType") is not { Length: > 0 } type)
            return null;
        var data = p.TryGetProperty("data", out var d) && d.ValueKind == JsonValueKind.Object ? d : default;
        return new AppleNotification(type, Str(p, "subtype"), Str(data, "bundleId"), Str(data, "environment"),
            Str(data, "signedTransactionInfo"));
    }

    /// <summary>El contenido (payload) de un JWS auténtico de Apple; null si no lo es.</summary>
    public JsonElement? Verify(string? jws)
    {
        var parts = (jws ?? "").Split('.');
        if (parts.Length != 3 || Array.Exists(parts, string.IsNullOrEmpty))
            return Reject("no es un JWS compacto");
        if (!TryJson(parts[0], out var header) || !TryJson(parts[1], out var payload))
            return Reject("encabezado o contenido ilegible");
        if (Str(header, "alg") != "ES256")
            return Reject("alg distinto de ES256");
        if (!header.TryGetProperty("x5c", out var x5c) || x5c.ValueKind != JsonValueKind.Array || x5c.GetArrayLength() != 3)
            return Reject("x5c no trae hoja, intermedio y raíz");

        X509Certificate2? leaf = null;
        X509Certificate2? intermediate = null;
        try
        {
            leaf = LoadCertificate(x5c[0]);
            intermediate = LoadCertificate(x5c[1]);
            if (leaf is null || intermediate is null)
                return Reject("certificado ilegible");
            if (leaf.Extensions[LeafMarkerOid] is null || intermediate.Extensions[IntermediateMarkerOid] is null)
                return Reject("los certificados no son de StoreKit");
            if (!SignatureIsValid(leaf, parts))
                return Reject("firma inválida");
            if (SigningTime(payload) is not { } signedAt)
                return Reject("fecha de firma inválida");
            if (!ChainIsTrusted(leaf, intermediate, signedAt))
                return Reject("la cadena no llega a una raíz de Apple");
            return payload;
        }
        finally
        {
            leaf?.Dispose();
            intermediate?.Dispose();
        }
    }

    private JsonElement? Reject(string reason)
    {
        logger.LogDebug("JWS de Apple rechazado: {Reason}", reason);
        return null;
    }

    private static bool SignatureIsValid(X509Certificate2 leaf, string[] parts)
    {
        using var key = leaf.GetECDsaPublicKey();
        if (key is null || key.KeySize != 256 || !Jose.TryBase64UrlDecode(parts[2], out var signature) || signature.Length != 64)
            return false;
        return key.VerifyData(Encoding.ASCII.GetBytes(parts[0] + "." + parts[1]), signature,
            HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
    }

    private bool ChainIsTrusted(X509Certificate2 leaf, X509Certificate2 intermediate, DateTime verificationTimeUtc)
    {
        using var chain = new X509Chain();
        var policy = chain.ChainPolicy;
        policy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        foreach (var root in trust.Roots)
            policy.CustomTrustStore.Add(root);
        policy.ExtraStore.Add(intermediate);
        policy.RevocationMode = X509RevocationMode.NoCheck;
        policy.DisableCertificateDownloads = true;
        policy.VerificationTime = verificationTimeUtc;
        policy.VerificationTimeIgnored = false;
        try
        {
            if (!chain.Build(leaf))
                return false;
            // Exactamente hoja → ese intermedio → una raíz de confianza.
            var elements = chain.ChainElements;
            return elements.Count == 3
                   && elements[1].Certificate.RawDataMemory.Span.SequenceEqual(intermediate.RawDataMemory.Span)
                   && trust.Roots.Any(r => r.RawDataMemory.Span.SequenceEqual(elements[2].Certificate.RawDataMemory.Span));
        }
        finally
        {
            foreach (var element in chain.ChainElements)
                element.Certificate.Dispose();
        }
    }

    /// <summary>Cuándo se firmó (signedDate, o receiptCreationDate); sin fecha, ahora.</summary>
    private static DateTime? SigningTime(JsonElement payload)
    {
        if (!payload.TryGetProperty("signedDate", out var date) && !payload.TryGetProperty("receiptCreationDate", out date))
            return DateTime.UtcNow;
        return date.ValueKind == JsonValueKind.Number && date.TryGetInt64(out var ms) && ms is > 0 and < 253402300799999
            ? DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime
            : null;
    }

    private static X509Certificate2? LoadCertificate(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.String)
            return null;
        try
        {
            return X509CertificateLoader.LoadCertificate(Convert.FromBase64String(element.GetString()!));
        }
        catch (Exception e) when (e is FormatException or CryptographicException)
        {
            return null;
        }
    }

    private static bool TryJson(string base64Url, out JsonElement element)
    {
        element = default;
        if (!Jose.TryBase64UrlDecode(base64Url, out var bytes))
            return false;
        try
        {
            using var doc = JsonDocument.Parse(bytes);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                return false;
            element = doc.RootElement.Clone();
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    internal static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString()
            : null;

    private static int? Int(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : null;

    private static DateTimeOffset? Millis(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var ms)
        && ms is > 0 and < 253402300799999
            ? DateTimeOffset.FromUnixTimeMilliseconds(ms)
            : null;
}
