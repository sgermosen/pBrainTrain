namespace BrainTrain.App.Core;

/// <summary>Resultado de canjear una compra nativa en el servidor.</summary>
public enum RedeemStatus
{
    /// <summary>El servidor acreditó la compra en este intento.</summary>
    Credited,
    /// <summary>El servidor ya la tenía acreditada (se perdió la respuesta de un intento anterior).</summary>
    AlreadyCredited
}

public sealed record RedeemResult(RedeemStatus Status, PlatformPurchase Purchase, PurchaseResponse? Response);

/// <summary>
/// Canje seguro de compras nativas: primero el servidor (que verifica el recibo con la tienda) y,
/// solo si el servidor la acreditó o ya la tenía, se cierra en la tienda. Si el canje falla (red,
/// recibo rechazado) la compra queda abierta y se recupera más tarde con <see cref="RecoverUnfinishedAsync"/>.
/// </summary>
public sealed class PurchaseRedeemer(ApiClient api, IPlatformPurchaser purchaser)
{
    private readonly SemaphoreSlim _recovering = new(1, 1);

    /// <exception cref="ApiException">El servidor no acreditó la compra (recibo inválido, tienda sin configurar...).</exception>
    /// <exception cref="HttpRequestException">Sin conexión con el servidor.</exception>
    public async Task<RedeemResult> RedeemAsync(PlatformPurchase purchase, CancellationToken ct = default)
    {
        PurchaseResponse response;
        try
        {
            response = await api.PurchaseAsync(new PurchaseRequest(
                purchase.Platform, purchase.ProductId, purchase.TransactionId, purchase.Receipt), ct);
        }
        catch (ApiException e) when (e.Status == 409 && e.Code == "duplicate_receipt")
        {
            await FinalizeQuietlyAsync(purchase, ct);
            return new RedeemResult(RedeemStatus.AlreadyCredited, purchase, null);
        }

        await FinalizeQuietlyAsync(purchase, ct);
        return new RedeemResult(RedeemStatus.Credited, purchase, response);
    }

    /// <summary>
    /// Redeems the purchases of the old pages that were paid and never closed. Never throws: what cannot be redeemed now
    /// is left for the next time. With another recovery on its way it does nothing.
    /// </summary>
    public async Task<IReadOnlyList<RedeemResult>> RecoverUnfinishedAsync(CancellationToken ct = default)
    {
        if (!await _recovering.WaitAsync(0, ct))
            return [];
        try
        {
            var results = new List<RedeemResult>();
            foreach (var purchase in await purchaser.GetUnfinishedPurchasesAsync(ct))
            {
                if (purchase.IsPending || !ClassicProducts.Has(purchase.ProductId))
                    continue; // the payment is not confirmed yet, or the page of the game gives it and not the server
                try
                {
                    results.Add(await RedeemAsync(purchase, ct));
                }
                catch (ApiException)
                {
                    // Recibo rechazado o tienda sin configurar en el servidor: no se cierra la compra
                    // (si nunca se acredita, la tienda la reembolsa sola).
                }
                catch (HttpRequestException)
                {
                    break; // sin servidor: se reintenta en la próxima apertura
                }
                catch (TaskCanceledException) when (!ct.IsCancellationRequested)
                {
                    break; // tiempo de espera agotado
                }
            }
            return results;
        }
        finally
        {
            _recovering.Release();
        }
    }

    private async Task FinalizeQuietlyAsync(PlatformPurchase purchase, CancellationToken ct)
    {
        try
        {
            await purchaser.FinalizeAsync(purchase, ct);
        }
        catch (PurchaseFailedException)
        {
            // Ya está acreditada en el servidor; si la tienda no la cerró ahora, la próxima
            // recuperación la vuelve a mandar, el servidor responde duplicate_receipt y se cierra.
        }
    }
}

/// <summary>Reintentos al reclamar la recompensa de un anuncio mientras llega el aviso SSV de AdMob.</summary>
public sealed record AdRewardRetry(int Retries, TimeSpan Delay)
{
    /// <summary>3 reintentos cada 2 s (~6 s en total), lo que suele tardar AdMob en avisar al servidor.</summary>
    public static AdRewardRetry Default { get; } = new(3, TimeSpan.FromSeconds(2));
}

/// <summary>Frecuencia de intersticiales.</summary>
/// <param name="EveryGames">Partidas entre un intersticial y el siguiente.</param>
/// <param name="MinInterval">Tiempo mínimo entre dos intersticiales (aunque se jueguen partidas muy cortas).</param>
public sealed record InterstitialPolicy(int EveryGames, TimeSpan MinInterval)
{
    public static InterstitialPolicy Default { get; } = new(3, TimeSpan.FromMinutes(3));
}

/// <summary>
/// What the ads services share: it counts the games of the old pages for the interstitial, shows no ads to who does not
/// see any (Premium), and lets no failure of the SDK out. The subclasses only show what the platform has.
/// </summary>
public abstract class AdServiceBase(InterstitialPolicy? policy = null, TimeProvider? clock = null) : IAdService
{
    private readonly InterstitialPolicy _policy = policy ?? InterstitialPolicy.Default;
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private DateTimeOffset? _lastInterstitial;
    private int _videoOn;

    /// <summary>Partidas terminadas desde el último intersticial mostrado.</summary>
    public int GamesSinceInterstitial { get; private set; }

    public abstract bool BannerEnabled { get; }
    public abstract bool RewardedEnabled { get; }
    protected abstract bool InterstitialEnabled { get; }

    public async Task<RewardedAdResult> ShowRewardedAdAsync(string ssvUserId, CancellationToken ct = default)
    {
        if (!RewardedEnabled || string.IsNullOrWhiteSpace(ssvUserId))
            return RewardedAdResult.Unavailable;
        try
        {
            return await PresentRewardedAsync(ssvUserId, ct);
        }
        catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            // Un fallo del SDK de anuncios nunca debe romper la tienda: simplemente no hubo anuncio.
            OnAdError(e);
            return RewardedAdResult.Unavailable;
        }
    }

    public void PrepareVideo(AdAudience audience)
    {
        if (!RewardedEnabled)
            return;
        try { LoadVideo(audience); }
        catch (Exception e) { OnAdError(e); }
    }

    public async Task<RewardedAdResult> ShowVideoAsync(AdAudience audience, Action showing, Action earned, CancellationToken hurry)
    {
        if (!RewardedEnabled || Interlocked.Exchange(ref _videoOn, 1) == 1)
            return RewardedAdResult.Unavailable;
        try
        {
            return await PresentVideoAsync(audience, showing, earned, hurry);
        }
        catch (Exception e)
        {
            if (!hurry.IsCancellationRequested)
                OnAdError(e);
            return RewardedAdResult.Unavailable;
        }
        finally
        {
            Volatile.Write(ref _videoOn, 0);
        }
    }

    public async Task ShowInterstitialIfDueAsync(bool userSeesAds, CancellationToken ct = default)
    {
        if (!userSeesAds || !InterstitialEnabled)
            return;

        GamesSinceInterstitial++;
        // Se carga una partida antes de tocar, para que el anuncio ya esté listo al salir de Resultados.
        if (GamesSinceInterstitial == _policy.EveryGames - 1)
            SafePrepareInterstitial();
        if (GamesSinceInterstitial < _policy.EveryGames)
            return;

        var now = _clock.GetUtcNow();
        if (_lastInterstitial is { } last && now - last < _policy.MinInterval)
            return;

        bool shown;
        try
        {
            shown = await PresentInterstitialAsync(ct);
        }
        catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            // Un fallo del SDK de anuncios nunca debe bloquear la navegación del juego.
            OnAdError(e);
            shown = false;
        }

        if (shown)
        {
            GamesSinceInterstitial = 0;
            _lastInterstitial = _clock.GetUtcNow();
        }
        else
        {
            SafePrepareInterstitial(); // no estaba listo: se intenta en la próxima partida
        }
    }

    private void SafePrepareInterstitial()
    {
        try { PrepareInterstitial(); }
        catch (Exception e) { OnAdError(e); }
    }

    /// <summary>Punto para registrar errores del SDK (por defecto, salida de depuración).</summary>
    protected virtual void OnAdError(Exception error) =>
        System.Diagnostics.Debug.WriteLine($"[Anuncios] {error.GetType().Name}: {error.Message}");

    /// <summary>Muestra el recompensado (solo se llama con la unidad configurada).</summary>
    protected abstract Task<RewardedAdResult> PresentRewardedAsync(string ssvUserId, CancellationToken ct);

    /// <summary>Muestra un intersticial ya cargado. Devuelve false si no había ninguno listo.</summary>
    protected abstract Task<bool> PresentInterstitialAsync(CancellationToken ct);

    /// <summary>Empieza a cargar el próximo intersticial (sin bloquear).</summary>
    protected virtual void PrepareInterstitial() { }

    /// <summary>Starts to load a video of the game, without waiting for it.</summary>
    protected virtual void LoadVideo(AdAudience audience) { }

    /// <summary>Shows a video of the game. See <see cref="ShowVideoAsync"/>, which is the only one that calls it.</summary>
    protected abstract Task<RewardedAdResult> PresentVideoAsync(AdAudience audience, Action showing, Action earned, CancellationToken hurry);
}

/// <summary>
/// Sin anuncios: Release compilado sin IDs de AdMob, o plataformas sin SDK de anuncios (Mac Catalyst).
/// </summary>
public sealed class NoAdsService : IAdService
{
    public bool BannerEnabled => false;
    public bool RewardedEnabled => false;
    public Task<RewardedAdResult> ShowRewardedAdAsync(string ssvUserId, CancellationToken ct = default) =>
        Task.FromResult(RewardedAdResult.Unavailable);
    public Task ShowInterstitialIfDueAsync(bool userSeesAds, CancellationToken ct = default) => Task.CompletedTask;
    public void PrepareVideo(AdAudience audience) { }
    public Task<RewardedAdResult> ShowVideoAsync(AdAudience audience, Action showing, Action earned, CancellationToken hurry) =>
        Task.FromResult(RewardedAdResult.Unavailable);
}

/// <summary>URL base de la API fijada al compilar (propiedad MSBuild ApiBaseUrl).</summary>
public static class ApiEndpoint
{
    /// <summary>
    /// Valida y normaliza: URL http(s) absoluta, sin query ni fragmento, y con "/" final (sin ella,
    /// HttpClient descartaría el último segmento de la ruta al combinar "api/v1/...").
    /// </summary>
    /// <exception cref="ArgumentException">La URL no es http(s) absoluta.</exception>
    public static Uri NormalizeBaseUrl(string? raw)
    {
        if (!Uri.TryCreate(raw?.Trim(), UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            || string.IsNullOrEmpty(uri.Host))
            throw new ArgumentException($"URL base de la API inválida: '{raw}'.", nameof(raw));

        var path = uri.GetLeftPart(UriPartial.Path);
        return new Uri(path.EndsWith('/') ? path : path + "/");
    }
}
