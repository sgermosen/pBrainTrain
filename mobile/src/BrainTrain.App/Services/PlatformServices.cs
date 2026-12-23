using BrainTrain.App.Core;
using BrainTrain.App.Core.Host;

namespace BrainTrain.App.Services;

public sealed class ShellNavigationService : INavigationService
{
    public Task GoToAsync(string route) =>
        MainThread.InvokeOnMainThreadAsync(() => Shell.Current.GoToAsync(ClassicRoutes.OverTheGame(route)));

    public Task GoBackAsync() =>
        MainThread.InvokeOnMainThreadAsync(() => Shell.Current.GoToAsync(".."));
}

/// <summary>Tokens en el almacén cifrado del sistema (Keystore/Keychain).</summary>
public sealed class SecureStorageTokenStore : ITokenStore
{
    private const string AccessKey = "bt.access";
    private const string RefreshKey = "bt.refresh";

    public async Task<(string?, string?)> LoadAsync() =>
        (await SecureStorage.GetAsync(AccessKey), await SecureStorage.GetAsync(RefreshKey));

    public async Task SaveAsync(string access, string refresh)
    {
        await SecureStorage.SetAsync(AccessKey, access);
        await SecureStorage.SetAsync(RefreshKey, refresh);
    }

    public Task ClearAsync()
    {
        SecureStorage.Remove(AccessKey);
        SecureStorage.Remove(RefreshKey);
        return Task.CompletedTask;
    }
}

public sealed class MauiPreferences : IAppPreferences
{
    public string? Get(string key, string? fallback = null) => Preferences.Get(key, fallback);
    public void Set(string key, string? value)
    {
        if (value is null) Preferences.Remove(key);
        else Preferences.Set(key, value);
    }
}

/// <summary>Navegador del sistema (pestaña personalizada en Android, Safari en iOS).</summary>
public sealed class MauiLinkOpener : ILinkOpener
{
    public async Task<bool> OpenAsync(Uri url)
    {
        try
        {
            return await MainThread.InvokeOnMainThreadAsync(() =>
                Browser.Default.OpenAsync(url, BrowserLaunchMode.SystemPreferred));
        }
        catch (Exception e) when (e is FeatureNotSupportedException or InvalidOperationException
                                      or PermissionException)
        {
            System.Diagnostics.Debug.WriteLine($"[Enlaces] No se pudo abrir {url}: {e.Message}");
            return false;
        }
    }
}

/// <summary>Portapapeles del sistema.</summary>
public sealed class MauiClipboard : IClipboardService
{
    public Task SetTextAsync(string text) =>
        MainThread.InvokeOnMainThreadAsync(() => Clipboard.Default.SetTextAsync(text));
}

/// <summary>Hoja de compartir nativa del sistema.</summary>
public sealed class MauiShareService : IShareService
{
    public Task ShareTextAsync(string title, string text) =>
        Share.Default.RequestAsync(new ShareTextRequest { Title = title, Text = text });
}

/// <summary>Vibración de feedback; silenciosa si el dispositivo no la soporta.</summary>
public sealed class MauiHaptics : IHaptics
{
    public void Click()
    {
        try { HapticFeedback.Default.Perform(HapticFeedbackType.Click); }
        catch (Exception e) when (e is FeatureNotSupportedException or PermissionException) { }
    }

    public void Success()
    {
        try { HapticFeedback.Default.Perform(HapticFeedbackType.LongPress); }
        catch (Exception e) when (e is FeatureNotSupportedException or PermissionException) { }
    }
}

#if DEBUG
/// <summary>
/// Anuncios simulados (solo Debug, cuando la app se compila sin AdMob): el recompensado "dura"
/// un momento y se completa; no hay banner. El backend de desarrollo (Ads:RequireSsv=false)
/// acredita la vida sin aviso SSV.
/// </summary>
public sealed class SandboxAdService() : AdServiceBase(InterstitialPolicy.Default)
{
    public override bool BannerEnabled => false;
    public override bool RewardedEnabled => true;
    protected override bool InterstitialEnabled => true;

    protected override async Task<RewardedAdResult> PresentRewardedAsync(string ssvUserId, CancellationToken ct)
    {
        await Task.Delay(1200, ct); // simula la duración del anuncio
        return RewardedAdResult.Earned;
    }

    protected override Task<bool> PresentInterstitialAsync(CancellationToken ct)
    {
        System.Diagnostics.Debug.WriteLine("[Anuncios] Intersticial simulado.");
        return Task.FromResult(true);
    }
}

/// <summary>
/// Compra sandbox (solo Debug): el backend con Store:AllowTestReceipts=true acepta el recibo
/// "TEST-OK". La tienda real (Play Billing / StoreKit) es <see cref="StorePurchaser"/>.
/// </summary>
public sealed class SandboxPurchaser : IPlatformPurchaser
{
    public Task<PlatformPurchase?> BuyAsync(string productId, CancellationToken ct = default) =>
        Task.FromResult<PlatformPurchase?>(
            new PlatformPurchase(StorePlatforms.Test, $"sandbox-{Guid.NewGuid():N}", "TEST-OK") { ProductId = productId });

    public Task FinalizeAsync(PlatformPurchase purchase, CancellationToken ct = default) => Task.CompletedTask;

    public Task<IReadOnlyDictionary<string, string>> GetLocalizedPricesAsync(
        IEnumerable<string> productIds, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string>());

    public Task<IReadOnlyList<PlatformPurchase>> GetUnfinishedPurchasesAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<PlatformPurchase>>([]);
}
#endif
