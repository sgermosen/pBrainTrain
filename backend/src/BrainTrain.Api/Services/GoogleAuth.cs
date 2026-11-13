using System.Security.Cryptography;
using System.Text.Json;

namespace BrainTrain.Api.Services;

/// <summary>Cuenta de servicio de Google (el JSON que se descarga de Google Cloud).</summary>
public sealed record GoogleServiceAccount(string ClientEmail, string PrivateKeyPem, string? ProjectId, string TokenUri)
{
    public const string DefaultTokenUri = "https://oauth2.googleapis.com/token";

    /// <summary>Lee el JSON y comprueba que la clave privada RSA se pueda usar. Null si falta o no sirve.</summary>
    public static GoogleServiceAccount? TryParse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var email = root.GetProperty("client_email").GetString();
            var key = root.GetProperty("private_key").GetString();
            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(key))
                return null;
            using (var rsa = RSA.Create())
                rsa.ImportFromPem(key);
            var projectId = root.TryGetProperty("project_id", out var p) ? p.GetString() : null;
            var tokenUri = root.TryGetProperty("token_uri", out var t) && t.GetString() is { Length: > 0 } uri
                ? uri
                : DefaultTokenUri;
            return new GoogleServiceAccount(email, key, projectId, tokenUri);
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException
                                      or ArgumentException or CryptographicException)
        {
            return null;
        }
    }
}

/// <summary>
/// Access token OAuth2 de una cuenta de servicio: un JWT RS256 firmado con su clave se cambia en
/// token_uri por un token de una hora, que se reutiliza hasta poco antes de vencer. Cualquier
/// fallo (red, respuesta inesperada) llega como <see cref="HttpRequestException"/>.
/// </summary>
public sealed class GoogleAccessTokenSource(HttpClient http, GoogleServiceAccount account, string scope)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private string? _token;
    private DateTime _expiresUtc;

    public async Task<string> GetTokenAsync(CancellationToken ct)
    {
        if (Current() is { } cached)
            return cached;

        await _gate.WaitAsync(ct);
        try
        {
            if (Current() is { } fresh)
                return fresh;

            var now = DateTimeOffset.UtcNow;
            string assertion;
            using (var rsa = RSA.Create())
            {
                rsa.ImportFromPem(account.PrivateKeyPem);
                assertion = Jose.SignRs256(rsa, h => h.WriteString("typ", "JWT"), c =>
                {
                    c.WriteString("iss", account.ClientEmail);
                    c.WriteString("scope", scope);
                    c.WriteString("aud", account.TokenUri);
                    c.WriteNumber("iat", now.ToUnixTimeSeconds());
                    c.WriteNumber("exp", now.AddHours(1).ToUnixTimeSeconds());
                });
            }

            using var resp = await http.PostAsync(account.TokenUri, new FormUrlEncodedContent(
            [
                new KeyValuePair<string, string>("grant_type", "urn:ietf:params:oauth:grant-type:jwt-bearer"),
                new KeyValuePair<string, string>("assertion", assertion)
            ]), ct);
            if (!resp.IsSuccessStatusCode)
                throw new HttpRequestException(
                    $"Google rechazó la cuenta de servicio {account.ClientEmail}: HTTP {(int)resp.StatusCode}", null, resp.StatusCode);
            try
            {
                using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
                var token = doc.RootElement.GetProperty("access_token").GetString();
                if (string.IsNullOrEmpty(token))
                    throw new HttpRequestException("Google no devolvió access_token");
                var seconds = doc.RootElement.TryGetProperty("expires_in", out var e) && e.TryGetInt32(out var s) ? s : 3600;
                _expiresUtc = DateTime.UtcNow.AddSeconds(seconds);
                _token = token;
                return token;
            }
            catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException)
            {
                throw new HttpRequestException("Respuesta inesperada del servidor de tokens de Google", e);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Descarta el token (Google respondió 401): el próximo pedido trae uno nuevo.</summary>
    public void Invalidate() => _token = null;

    private string? Current() =>
        _token is { } token && _expiresUtc > DateTime.UtcNow.AddMinutes(2) ? token : null;
}
