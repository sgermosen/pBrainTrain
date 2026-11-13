using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BrainTrain.App.Core.ViewModels;

// ---------------------------------------------------------------- Perfil
public partial class ProfileViewModel(ApiClient api, INavigationService nav) : ObservableObject
{
    [ObservableProperty] private ProfileDto? _profile;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string? _error;
    [ObservableProperty] private string? _message;

    public ObservableCollection<SkillDto> Skills { get; } = [];
    public ObservableCollection<AvatarShopItemDto> AvatarShop { get; } = [];

    public double LevelProgress => Profile is null || Profile.XpForNextLevel == 0
        ? 0 : Math.Clamp((double)Profile.XpIntoLevel / Profile.XpForNextLevel, 0, 1);
    public string Accuracy => Profile is null || Profile.Totals.Answered == 0
        ? "—" : $"{100.0 * Profile.Totals.Correct / Profile.Totals.Answered:F0}%";

    [RelayCommand]
    public async Task LoadAsync()
    {
        IsBusy = true;
        Error = null;
        try
        {
            Profile = await api.GetProfileAsync();
            var skills = await api.GetSkillsAsync();
            Skills.Clear();
            foreach (var s in skills.Skills) Skills.Add(s);
            AvatarShop.Clear();
            foreach (var a in await api.GetAvatarShopAsync())
                AvatarShop.Add(a);
            OnPropertyChanged(nameof(LevelProgress));
            OnPropertyChanged(nameof(Accuracy));
        }
        catch (ApiException e) { Error = e.Message; }
        catch (HttpRequestException) { Error = "Sin conexión."; }
        finally { IsBusy = false; }
    }

    /// <summary>Compra un avatar premium con monedas (queda equipado al instante).</summary>
    [RelayCommand]
    private async Task BuyAvatarAsync(AvatarShopItemDto item)
    {
        if (item.Owned) { await ChangeAvatarAsync(item.Code); return; }
        try
        {
            Profile = await api.BuyAvatarAsync(item.Code);
            Message = $"🎉 ¡Avatar nuevo! Te quedan {Profile.Coins} 🪙";
            var i = AvatarShop.IndexOf(item);
            if (i >= 0) AvatarShop[i] = item with { Owned = true };
        }
        catch (ApiException e) { Error = e.Message; }
        catch (HttpRequestException) { Error = "Sin conexión."; }
    }

    [RelayCommand]
    private async Task ChangeAvatarAsync(string avatarCode)
    {
        try { Profile = await api.UpdateProfileAsync(new UpdateProfileRequest(null, avatarCode)); }
        catch (ApiException e) { Error = e.Message; }
    }

    [RelayCommand] private Task GoSettingsAsync() => nav.GoToAsync("settings");
}

// ---------------------------------------------------------------- Logros
public partial class AchievementsViewModel(ApiClient api) : ObservableObject
{
    public ObservableCollection<AchievementDto> Achievements { get; } = [];
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string? _error;
    [ObservableProperty] private int _unlockedCount;
    [ObservableProperty] private int _totalCount;

    [RelayCommand]
    public async Task LoadAsync()
    {
        IsBusy = true;
        Error = null;
        try
        {
            var list = await api.GetAchievementsAsync();
            Achievements.Clear();
            // Desbloqueados primero, luego por cercanía a completarse (motiva el "casi lo tengo").
            foreach (var a in list
                         .OrderByDescending(a => a.Unlocked)
                         .ThenByDescending(a => a.Threshold == 0 ? 0 : (double)a.Progress / a.Threshold))
                Achievements.Add(a);
            UnlockedCount = list.Count(a => a.Unlocked);
            TotalCount = list.Count;
        }
        catch (ApiException e) { Error = e.Message; }
        catch (HttpRequestException) { Error = "Sin conexión."; }
        finally { IsBusy = false; }
    }
}

// ---------------------------------------------------------------- Leaderboard
public partial class LeaderboardViewModel(ApiClient api) : ObservableObject
{
    public ObservableCollection<LeaderboardEntryDto> Top { get; } = [];
    [ObservableProperty] private int? _myRank;
    [ObservableProperty] private int _myWeeklyXp;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string? _error;

    [RelayCommand]
    public async Task LoadAsync()
    {
        IsBusy = true;
        Error = null;
        try
        {
            var board = await api.GetLeaderboardAsync();
            Top.Clear();
            foreach (var e in board.Top) Top.Add(e);
            MyRank = board.MyRank;
            MyWeeklyXp = board.MyWeeklyXp;
        }
        catch (ApiException e) { Error = e.Message; }
        catch (HttpRequestException) { Error = "Sin conexión."; }
        finally { IsBusy = false; }
    }
}

// ---------------------------------------------------------------- Tienda
/// <summary>
/// Tienda: paquetes con el precio local de la tienda, compra nativa con canje verificado en el
/// servidor (la compra se cierra en la tienda solo después de que el servidor la acreditó), recuperación
/// de compras que quedaron a medias y vida gratis por anuncio recompensado (SSV).
/// </summary>
public partial class StoreViewModel(
    ApiClient api, IPlatformPurchaser purchaser, IAdService ads,
    AdRewardRetry? adRewardRetry = null, PurchaseRedeemer? redeemer = null) : ObservableObject
{
    // En la app es el mismo PurchaseRedeemer (singleton) que usa la recuperación al arrancar.
    private readonly PurchaseRedeemer _redeemer = redeemer ?? new PurchaseRedeemer(api, purchaser);
    private readonly AdRewardRetry _retry = adRewardRetry ?? AdRewardRetry.Default;

    public ObservableCollection<StoreProductDto> Products { get; } = [];
    [ObservableProperty] private ProfileDto? _profile;
    [ObservableProperty] private int _refillCoinCost;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string? _error;
    [ObservableProperty] private string? _message;
    [ObservableProperty] private int? _adLivesRemaining;

    /// <summary>
    /// Se vio un anuncio completo pero el servidor todavía no recibió el aviso SSV de AdMob:
    /// se puede reclamar la vida sin ver otro anuncio.
    /// </summary>
    [ObservableProperty] private bool _hasPendingAdReward;

    /// <summary>"Vida gratis" visible solo si hay anuncios configurados y el usuario los ve (no Premium).</summary>
    public bool CanWatchAds => ads.RewardedEnabled && Profile?.ShowAds == true;

    partial void OnProfileChanged(ProfileDto? value) => OnPropertyChanged(nameof(CanWatchAds));

    [RelayCommand]
    public async Task LoadAsync()
    {
        IsBusy = true;
        Error = null;
        try
        {
            var catalog = await api.GetStoreCatalogAsync();
            // Precio local de la tienda (moneda e impuestos del usuario); si no hay, el PriceHint del servidor.
            var localPrices = await purchaser.GetLocalizedPricesAsync(catalog.Products.Select(p => p.ProductId));
            Products.Clear();
            foreach (var p in catalog.Products)
                Products.Add(localPrices.TryGetValue(p.ProductId, out var price) && !string.IsNullOrWhiteSpace(price)
                    ? p with { PriceHint = price }
                    : p);
            RefillCoinCost = catalog.RefillCoinCost;
            Profile = await api.GetProfileAsync();

            // Compras pagadas que quedaron sin canjear (app cerrada o sin red a mitad de la compra).
            var recovered = await _redeemer.RecoverUnfinishedAsync();
            if (recovered.Count > 0)
            {
                Profile = recovered.LastOrDefault(r => r.Response is not null)?.Response?.Profile
                          ?? await api.GetProfileAsync();
                Message = L.Store_PurchasesRecovered(recovered.Count);
            }
        }
        catch (ApiException e) { Error = e.Message; }
        catch (HttpRequestException) { Error = L.Common_Offline; }
        catch (TaskCanceledException) { Error = L.Common_Offline; }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task BuyAsync(StoreProductDto product)
    {
        if (IsBusy) return;
        IsBusy = true;
        Error = null;
        Message = null;
        try
        {
            if (await BuyAndRedeemAsync(product))
                await RedeemLeftoverPurchaseAsync();
        }
        finally { IsBusy = false; }
    }

    /// <summary>Compra y canje. Devuelve true si la tienda dijo que ya hay una compra igual sin cerrar.</summary>
    private async Task<bool> BuyAndRedeemAsync(StoreProductDto product)
    {
        PlatformPurchase? purchase = null;
        try
        {
            // 1) Compra nativa en la tienda de la plataforma.
            purchase = await purchaser.BuyAsync(product.ProductId);
            if (purchase is null) return false; // el usuario canceló
            if (string.IsNullOrEmpty(purchase.ProductId))
                purchase = purchase with { ProductId = product.ProductId };
            if (purchase.IsPending)
            {
                Message = L.Store_PurchasePending; // se acredita cuando la tienda lo confirme
                return false;
            }

            // 2) Canje verificado en el servidor; 3) solo entonces se consume/termina en la tienda.
            var redeemed = await _redeemer.RedeemAsync(purchase);
            if (redeemed.Response is { } result)
            {
                Profile = result.Profile;
                Message = DescribeGrant(result);
            }
            else
            {
                Profile = await api.GetProfileAsync();
                Message = L.Store_AlreadyCredited;
            }
        }
        catch (PurchaseFailedException e) when (e.Reason == PurchaseFailure.AlreadyOwned) { return true; }
        catch (PurchaseFailedException e) { Error = Describe(e.Reason); }
        catch (ApiException e) { Error = e.Message; } // recibo rechazado: la compra NO se cierra en la tienda
        catch (HttpRequestException) { Error = purchase is null ? L.Common_Offline : L.Store_PurchaseSavedOffline; }
        catch (TaskCanceledException) { Error = purchase is null ? L.Common_Offline : L.Store_PurchaseSavedOffline; }
        return false;
    }

    /// <summary>Una compra anterior de este producto quedó sin cerrar: se canjea ahora para poder recomprar.</summary>
    private async Task RedeemLeftoverPurchaseAsync()
    {
        try
        {
            var recovered = await _redeemer.RecoverUnfinishedAsync();
            if (recovered.Count == 0)
            {
                Error = L.Store_PurchaseFailed;
                return;
            }
            Profile = await api.GetProfileAsync();
            Message = L.Store_PurchasesRecovered(recovered.Count);
        }
        catch (ApiException e) { Error = e.Message; }
        catch (HttpRequestException) { Error = L.Common_Offline; }
        catch (TaskCanceledException) { Error = L.Common_Offline; }
    }

    /// <summary>Ver un anuncio recompensado a cambio de una vida (tope diario en el servidor).</summary>
    [RelayCommand]
    private async Task WatchAdForLifeAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        Error = null;
        Message = null;
        var earned = false;
        try
        {
            Profile ??= await api.GetProfileAsync();
            if (!Profile.ShowAds)
            {
                Message = L.Store_PremiumNoAds; // Premium: nada de anuncios
                return;
            }
            if (Profile.Lives.Current >= Profile.Lives.Max)
            {
                Message = L.Store_LivesFull; // el servidor no daría la vida: no se gasta un anuncio
                return;
            }

            // SSV: AdMob avisa al servidor con user_id = id del perfil; el servidor guarda la recompensa.
            var result = await ads.ShowRewardedAdAsync(Profile.Id.ToString(CultureInfo.InvariantCulture));
            if (result == RewardedAdResult.Dismissed) { Message = L.Store_AdDismissed; return; }
            if (result == RewardedAdResult.Unavailable) { Error = L.Store_AdUnavailable; return; }

            earned = true;
            await ClaimAdRewardAsync();
        }
        catch (ApiException e) { Error = e.Message; }
        catch (HttpRequestException) { OnClaimOffline(earned); }
        catch (TaskCanceledException) { OnClaimOffline(earned); }
        finally { IsBusy = false; }
    }

    /// <summary>Reclama una recompensa ya vista cuya verificación SSV tardó (sin ver otro anuncio).</summary>
    [RelayCommand]
    private async Task ClaimPendingAdRewardAsync()
    {
        if (IsBusy || !HasPendingAdReward) return;
        IsBusy = true;
        Error = null;
        Message = null;
        try { await ClaimAdRewardAsync(); }
        catch (ApiException e) { HasPendingAdReward = false; Error = e.Message; }
        catch (HttpRequestException) { OnClaimOffline(true); }
        catch (TaskCanceledException) { OnClaimOffline(true); }
        finally { IsBusy = false; }
    }

    /// <summary>
    /// POST reward-life. Con Ads:RequireSsv el servidor responde 409 ad_not_verified_yet mientras no le
    /// llega el aviso de AdMob: se reintenta (por defecto 3 veces cada 2 s) y, si sigue sin llegar,
    /// queda "pendiente" para reclamarla con un toque.
    /// </summary>
    private async Task ClaimAdRewardAsync()
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                var reward = await api.ClaimAdRewardAsync();
                Profile = reward.Profile;
                AdLivesRemaining = reward.RemainingToday;
                HasPendingAdReward = false;
                Message = L.Store_AdLifeGranted(reward.RemainingToday);
                return;
            }
            catch (ApiException e) when (e.Status == 409 && e.Code == "ad_not_verified_yet")
            {
                if (attempt >= _retry.Retries)
                {
                    HasPendingAdReward = true;
                    Message = L.Store_AdPendingReward;
                    return;
                }
                Message = L.Store_AdVerifying;
                await Task.Delay(_retry.Delay);
            }
        }
    }

    private void OnClaimOffline(bool earned)
    {
        // Si el anuncio ya se vio, la recompensa sigue guardada en el servidor: se reclama al volver la red.
        HasPendingAdReward |= earned;
        Error = L.Common_Offline;
    }

    [RelayCommand]
    private async Task RefillWithCoinsAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        Error = null;
        Message = null;
        try
        {
            Profile = await api.RefillWithCoinsAsync();
            Message = L.Store_RefillDone;
        }
        catch (ApiException e) { Error = e.Message; }
        catch (HttpRequestException) { Error = L.Common_Offline; }
        catch (TaskCanceledException) { Error = L.Common_Offline; }
        finally { IsBusy = false; }
    }

    private static string DescribeGrant(PurchaseResponse result) =>
        result.LivesGranted > 0 ? L.Store_LivesGranted(result.LivesGranted)
        : result.CoinsGranted > 0 ? L.Store_CoinsGranted(result.CoinsGranted)
        : result.Profile.IsPremium ? L.Store_PremiumGranted
        : L.Store_AlreadyCredited;

    private static string Describe(PurchaseFailure reason) => reason switch
    {
        PurchaseFailure.StoreUnavailable => L.Store_StoreUnavailable,
        PurchaseFailure.ProductUnavailable => L.Store_ProductUnavailable,
        PurchaseFailure.NotAllowed => L.Store_NotAllowed,
        PurchaseFailure.Network => L.Common_Offline,
        _ => L.Store_PurchaseFailed
    };
}

// ---------------------------------------------------------------- Ajustes
public partial class SettingsViewModel(
    ApiClient api, IReminderScheduler reminders, IAppPreferences prefs, INavigationService nav) : ObservableObject
{
    public const string ReminderEnabledKey = "reminder.enabled";
    public const string ReminderHourKey = "reminder.hour";

    [ObservableProperty] private bool _remindersEnabled;
    [ObservableProperty] private TimeSpan _reminderTime = new(19, 0, 0);
    [ObservableProperty] private ProfileDto? _profile;
    [ObservableProperty] private string? _error;
    [ObservableProperty] private string? _message;

    [RelayCommand]
    public async Task LoadAsync()
    {
        RemindersEnabled = prefs.Get(ReminderEnabledKey) == "1";
        if (TimeSpan.TryParse(prefs.Get(ReminderHourKey), out var t))
            ReminderTime = t;
        var lang = prefs.Get(L.PrefKey, "es");
        LanguageIndex = Array.FindIndex(L.Languages, l => l.Code == lang) is var i and >= 0 ? i : 0;
        try { Profile = await api.GetProfileAsync(); }
        catch (ApiException e) { Error = e.Message; }
        catch (HttpRequestException) { Error = "Sin conexión."; }
    }

    [RelayCommand]
    public async Task ApplyRemindersAsync()
    {
        Error = null;
        if (RemindersEnabled)
        {
            if (!await reminders.RequestPermissionAsync())
            {
                RemindersEnabled = false;
                Error = "Activa el permiso de notificaciones para recibir recordatorios.";
                return;
            }
            await reminders.ScheduleDailyAsync(ReminderTime,
                "🧠 Tu reto diario te espera",
                "5 minutos de ingenio mantienen tu racha viva. ¡Hoy también puedes!");
            Message = $"Recordatorio diario a las {ReminderTime:hh\\:mm}.";
        }
        else
        {
            await reminders.CancelAllAsync();
            Message = "Recordatorios desactivados.";
        }
        prefs.Set(ReminderEnabledKey, RemindersEnabled ? "1" : "0");
        prefs.Set(ReminderHourKey, ReminderTime.ToString());
    }

    // ----- Idioma (ES/EN/PT) -----
    public IReadOnlyList<string> LanguageNames { get; } = L.Languages.Select(l => l.Name).ToList();

    [ObservableProperty] private int _languageIndex;

    /// <summary>El cambio del Picker aplica el idioma al instante (páginas nuevas).</summary>
    partial void OnLanguageIndexChanged(int value)
    {
        var code = L.Languages[Math.Clamp(value, 0, L.Languages.Length - 1)].Code;
        if (prefs.Get(L.PrefKey, "es") == code) return;
        prefs.Set(L.PrefKey, code);
        L.SetLanguage(code);
        Message = L.Settings_LanguageNote;
    }

    [RelayCommand]
    private Task GoUpgradeAsync() => nav.GoToAsync("auth?mode=upgrade");

    [RelayCommand]
    private async Task LogoutAsync()
    {
        await api.LogoutAsync();
        await nav.GoToAsync("//onboarding");
    }
}

// ---------------------------------------------------------------- Auth (login/registro/ascenso)
public partial class AuthViewModel(ApiClient api, INavigationService nav) : ObservableObject
{
    /// <summary>"login", "register" o "upgrade" (invitado → cuenta completa).</summary>
    [ObservableProperty] private string _mode = "login";
    [ObservableProperty] private string _email = string.Empty;
    [ObservableProperty] private string _password = string.Empty;
    [ObservableProperty] private string _displayName = string.Empty;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string? _error;

    public bool IsLogin => Mode == "login";
    public bool IsRegister => Mode == "register";
    public bool IsUpgrade => Mode == "upgrade";
    public string Title => Mode switch
    {
        "register" => "Crear cuenta",
        "upgrade" => "Guarda tu progreso",
        _ => "Iniciar sesión"
    };

    partial void OnModeChanged(string value)
    {
        OnPropertyChanged(nameof(IsLogin));
        OnPropertyChanged(nameof(IsRegister));
        OnPropertyChanged(nameof(IsUpgrade));
        OnPropertyChanged(nameof(Title));
    }

    [RelayCommand]
    private void SwitchMode(string mode) => Mode = mode;

    [RelayCommand]
    private async Task SubmitAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        Error = null;
        try
        {
            _ = Mode switch
            {
                "register" => await api.RegisterAsync(Email.Trim(), Password, DisplayName.Trim()),
                "upgrade" => await api.UpgradeAsync(Email.Trim(), Password),
                _ => await api.LoginAsync(Email.Trim(), Password)
            };
            await nav.GoToAsync("//home");
        }
        catch (ApiException e) { Error = e.Message; }
        catch (HttpRequestException) { Error = "Sin conexión. Revisa tu internet."; }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private Task BackAsync() => nav.GoBackAsync();
}
