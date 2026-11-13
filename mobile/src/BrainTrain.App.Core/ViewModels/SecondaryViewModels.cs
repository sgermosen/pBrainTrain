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

    /// <summary>Liga de la semana: meta para subir, mínimo para no bajar y puesto en la división (D2).</summary>
    [ObservableProperty] private LeagueStatusDto? _league;

    /// <summary>Editando el nombre visible (PATCH /me, moderado en el servidor).</summary>
    [ObservableProperty] private bool _isEditingName;
    [ObservableProperty] private string _newName = string.Empty;

    public ObservableCollection<SkillDto> Skills { get; } = [];
    public ObservableCollection<AvatarShopItemDto> AvatarShop { get; } = [];

    public double LevelProgress => Profile is null || Profile.XpForNextLevel == 0
        ? 0 : Math.Clamp((double)Profile.XpIntoLevel / Profile.XpForNextLevel, 0, 1);
    public string Accuracy => Profile is null || Profile.Totals.Answered == 0
        ? "—" : $"{100.0 * Profile.Totals.Correct / Profile.Totals.Answered:F0}%";

    public string? LeagueTitle => League is null ? null : L.League_Label(LeagueGoals.LeagueName(League));
    public string? LeaguePromotion => League is null ? null : LeagueGoals.PromotionLine(League);
    public string? LeagueStay => League is null ? null : LeagueGoals.StayLine(League);
    public string? LeagueRank => League is null ? null : LeagueGoals.RankLine(League);
    public string? LeagueEnds => League is null ? null : LeagueGoals.EndsLine(League, DateTime.UtcNow);
    public double LeagueProgress => League is null ? 0 : LeagueGoals.Progress(League);

    partial void OnLeagueChanged(LeagueStatusDto? value)
    {
        OnPropertyChanged(nameof(LeagueTitle));
        OnPropertyChanged(nameof(LeaguePromotion));
        OnPropertyChanged(nameof(LeagueStay));
        OnPropertyChanged(nameof(LeagueRank));
        OnPropertyChanged(nameof(LeagueEnds));
        OnPropertyChanged(nameof(LeagueProgress));
    }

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
            League = await LeagueLoader.TryLoadAsync(api);
        }
        catch (ApiException e) { Error = e.Message; }
        catch (HttpRequestException) { Error = "Sin conexión."; }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private void EditName()
    {
        NewName = Profile?.DisplayName ?? string.Empty;
        Error = null;
        Message = null;
        IsEditingName = true;
    }

    [RelayCommand]
    private void CancelEditName() => IsEditingName = false;

    /// <summary>Guarda el nombre visible. El servidor lo modera (app para niños): 400 name_not_allowed.</summary>
    [RelayCommand]
    private async Task SaveNameAsync()
    {
        var name = NewName.Trim();
        if (name.Length == 0 || name == Profile?.DisplayName)
        {
            IsEditingName = false;
            return;
        }
        Error = null;
        Message = null;
        try
        {
            Profile = await api.UpdateProfileAsync(new UpdateProfileRequest(name, null));
            IsEditingName = false;
            Message = L.Profile_NameSaved;
        }
        catch (ApiException e) { Error = ApiErrors.Message(e); }
        catch (HttpRequestException) { Error = L.Common_Offline; }
        catch (TaskCanceledException) { Error = L.Common_Offline; }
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
/// <summary>
/// Liga semanal: el top 50 global o el de la división del jugador (los de su misma liga esta semana),
/// con la meta de la liga arriba (D2).
/// </summary>
public partial class LeaderboardViewModel(ApiClient api) : ObservableObject
{
    private int _loadSeq;

    public ObservableCollection<LeaderboardEntryDto> Top { get; } = [];
    [ObservableProperty] private int? _myRank;
    [ObservableProperty] private int _myWeeklyXp;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string? _error;

    /// <summary>true = solo la división del jugador; false = todos (global).</summary>
    [ObservableProperty] private bool _isDivision;

    [ObservableProperty] private LeagueStatusDto? _league;

    public string? MyRankText => MyRank is { } rank ? L.Leaderboard_MyRank(rank) : null;
    public string EmptyText => IsDivision ? L.Leaderboard_EmptyDivision : L.Leaderboard_EmptyGlobal;
    public string? LeagueTitle => League is null ? null : L.League_Label(LeagueGoals.LeagueName(League));
    public string? LeagueGoal => League is null ? null : LeagueGoals.MainGoal(League);
    public string? LeagueRank => League is null ? null : LeagueGoals.RankLine(League);
    public string? LeagueEnds => League is null ? null : LeagueGoals.EndsLine(League, DateTime.UtcNow);

    partial void OnMyRankChanged(int? value) => OnPropertyChanged(nameof(MyRankText));
    partial void OnIsDivisionChanged(bool value) => OnPropertyChanged(nameof(EmptyText));

    partial void OnLeagueChanged(LeagueStatusDto? value)
    {
        OnPropertyChanged(nameof(LeagueTitle));
        OnPropertyChanged(nameof(LeagueGoal));
        OnPropertyChanged(nameof(LeagueRank));
        OnPropertyChanged(nameof(LeagueEnds));
    }

    [RelayCommand]
    public async Task LoadAsync()
    {
        // Cambiar de pestaña con una carga en curso: solo vale la última (la anterior se descarta).
        var seq = ++_loadSeq;
        IsBusy = true;
        Error = null;
        try
        {
            var board = await api.GetLeaderboardAsync(IsDivision ? LeaderboardScopes.Division : LeaderboardScopes.Global);
            var league = await LeagueLoader.TryLoadAsync(api);
            if (seq != _loadSeq) return;
            Top.Clear();
            foreach (var e in board.Top) Top.Add(e);
            MyRank = board.MyRank;
            MyWeeklyXp = board.MyWeeklyXp;
            League = league;
        }
        catch (ApiException e) { if (seq == _loadSeq) Error = e.Message; }
        catch (HttpRequestException) { if (seq == _loadSeq) Error = L.Common_Offline; }
        catch (TaskCanceledException) { if (seq == _loadSeq) Error = L.Common_Offline; }
        finally { if (seq == _loadSeq) IsBusy = false; }
    }

    [RelayCommand]
    private Task ShowGlobalAsync() => SwitchAsync(division: false);

    [RelayCommand]
    private Task ShowDivisionAsync() => SwitchAsync(division: true);

    private Task SwitchAsync(bool division)
    {
        if (IsDivision == division && Top.Count > 0)
            return Task.CompletedTask;
        IsDivision = division;
        return LoadAsync();
    }
}

/// <summary>El estado de la liga es un extra en las pantallas: si no carga, la pantalla sigue sin él.</summary>
internal static class LeagueLoader
{
    public static async Task<LeagueStatusDto?> TryLoadAsync(ApiClient api)
    {
        try
        {
            return await api.GetLeagueStatusAsync();
        }
        catch (Exception e) when (e is ApiException or HttpRequestException or TaskCanceledException)
        {
            return null;
        }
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
    AdRewardRetry? adRewardRetry = null, PurchaseRedeemer? redeemer = null,
    INavigationService? nav = null, AppLinks? links = null) : ObservableObject
{
    // En la app es el mismo PurchaseRedeemer (singleton) que usa la recuperación al arrancar.
    private readonly PurchaseRedeemer _redeemer = redeemer ?? new PurchaseRedeemer(api, purchaser);
    private readonly AdRewardRetry _retry = adRewardRetry ?? AdRewardRetry.Default;

    /// <summary>«Comprar en la web» (portal con PayPal y el código de la app), si esta compilación lo ofrece.</summary>
    public bool ShowWebStore => nav is not null && links?.WebStoreEnabled == true;

    [RelayCommand]
    private Task GoWebStoreAsync() => nav?.GoToAsync("webstore") ?? Task.CompletedTask;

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
/// <summary>
/// Ajustes: recordatorio diario, idioma y la cuenta (guardar el progreso, comprar en la web, política de
/// privacidad, cerrar sesión y borrar la cuenta).
/// </summary>
public partial class SettingsViewModel(
    ApiClient api, IReminderScheduler reminders, IAppPreferences prefs, INavigationService nav,
    AccountSession? session = null, AppLinks? links = null, ILinkOpener? opener = null) : ObservableObject
{
    public const string ReminderEnabledKey = "reminder.enabled";
    public const string ReminderHourKey = "reminder.hour";

    // En la app viene de DI (con la caché de imágenes y el recordatorio); en pruebas, uno básico.
    private AccountSession Session => session ??= new AccountSession(api, prefs);

    [ObservableProperty] private bool _remindersEnabled;
    [ObservableProperty] private TimeSpan _reminderTime = new(19, 0, 0);
    [ObservableProperty] private ProfileDto? _profile;
    [ObservableProperty] private string? _error;
    [ObservableProperty] private string? _message;
    [ObservableProperty] private bool _isBusy;

    /// <summary>Se mostró la confirmación de «Borrar mi cuenta» (con contraseña si la cuenta tiene email).</summary>
    [ObservableProperty] private bool _isConfirmingDelete;
    [ObservableProperty] private string _deletePassword = string.Empty;

    /// <summary>Correo de la cuenta, o «Jugando como invitado».</summary>
    public string AccountLabel => Profile?.Email ?? L.Settings_Guest;
    public bool IsGuest => Profile?.IsGuest == true;

    /// <summary>Con email, borrar la cuenta exige su contraseña; un invitado solo confirma.</summary>
    public bool DeleteNeedsPassword => Profile?.Email is not null;

    /// <summary>Enlace a la política de privacidad: solo si la app se compiló con PrivacyUrl.</summary>
    public bool HasPrivacyPolicy => links?.PrivacyUrl is not null;

    /// <summary>«Comprar en la web» (código de la app para el portal), si esta compilación lo ofrece.</summary>
    public bool ShowWebStore => links?.WebStoreEnabled == true;

    partial void OnProfileChanged(ProfileDto? value)
    {
        OnPropertyChanged(nameof(AccountLabel));
        OnPropertyChanged(nameof(IsGuest));
        OnPropertyChanged(nameof(DeleteNeedsPassword));
    }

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
        catch (TaskCanceledException) { Error = L.Common_Offline; }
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

    /// <summary>Comprar en la web: la pantalla con el código de la app y la dirección del portal (B2).</summary>
    [RelayCommand]
    private Task GoWebStoreAsync() => nav.GoToAsync("webstore");

    [RelayCommand]
    private async Task OpenPrivacyAsync()
    {
        if (links?.PrivacyUrl is not { } url || opener is null)
            return;
        if (!await opener.OpenAsync(url))
            Error = L.WebStore_OpenFailed;
    }

    /// <summary>
    /// Cierra la sesión en el servidor y en el teléfono. Si la cuenta tenía email, el identificador del
    /// dispositivo rota para que «Jugar como invitado» cree un invitado nuevo (A4).
    /// </summary>
    [RelayCommand]
    private async Task LogoutAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            var profile = Profile;
            if (profile is null)
            {
                try { profile = await api.GetProfileAsync(); }
                catch (Exception e) when (e is ApiException or HttpRequestException or TaskCanceledException)
                {
                    // Sin saber si la cuenta tenía email se conserva el identificador: así un invitado
                    // nunca pierde su cuenta (una cuenta con email ya soltó el dispositivo al ascender).
                }
            }
            await Session.LogoutAsync(accountHadEmail: profile?.Email is not null);
            IsConfirmingDelete = false;
            await nav.GoToAsync("//onboarding");
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private void AskDeleteAccount()
    {
        Error = null;
        Message = null;
        DeletePassword = string.Empty;
        IsConfirmingDelete = true;
    }

    [RelayCommand]
    private void CancelDeleteAccount()
    {
        IsConfirmingDelete = false;
        DeletePassword = string.Empty;
        Error = null;
    }

    /// <summary>Borra la cuenta y todo lo suyo (B1). Con email pide la contraseña; si es incorrecta, no se borra nada.</summary>
    [RelayCommand]
    private async Task ConfirmDeleteAccountAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        Error = null;
        try
        {
            // Ajustes pudo abrirse sin red: sin el perfil no se sabe si la cuenta tiene email (y contraseña).
            Profile ??= await api.GetProfileAsync();
            if (DeleteNeedsPassword && string.IsNullOrEmpty(DeletePassword))
            {
                Error = L.Settings_DeletePasswordRequired;
                return;
            }
            await Session.DeleteAccountAsync(DeleteNeedsPassword ? DeletePassword : null);
            IsConfirmingDelete = false;
            DeletePassword = string.Empty;
            await nav.GoToAsync("//onboarding");
        }
        catch (ApiException e) { Error = ApiErrors.Message(e); }
        catch (HttpRequestException) { Error = L.Common_Offline; }
        catch (TaskCanceledException) { Error = L.Common_Offline; }
        finally { IsBusy = false; }
    }
}

// ---------------------------------------------------------------- Auth (login/registro/ascenso/recuperar)
/// <summary>
/// Iniciar sesión, crear cuenta, ascender un invitado y recuperar la contraseña (A6): pedir el código
/// por correo ("forgot") y después el código con la contraseña nueva ("reset"), que inicia sesión.
/// </summary>
public partial class AuthViewModel(ApiClient api, INavigationService nav) : ObservableObject
{
    public const string LoginMode = "login";
    public const string RegisterMode = "register";
    public const string UpgradeMode = "upgrade";
    public const string ForgotMode = "forgot";
    public const string ResetMode = "reset";

    /// <summary>login, register, upgrade (invitado → cuenta completa), forgot o reset.</summary>
    [ObservableProperty] private string _mode = LoginMode;
    [ObservableProperty] private string _email = string.Empty;
    [ObservableProperty] private string _password = string.Empty;
    [ObservableProperty] private string _displayName = string.Empty;
    /// <summary>Código de 6 dígitos del correo de recuperación.</summary>
    [ObservableProperty] private string _code = string.Empty;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string? _error;
    [ObservableProperty] private string? _message;

    public bool IsLogin => Mode == LoginMode;
    public bool IsRegister => Mode == RegisterMode;
    public bool IsUpgrade => Mode == UpgradeMode;
    public bool IsForgot => Mode == ForgotMode;
    public bool IsReset => Mode == ResetMode;

    /// <summary>La contraseña se pide en todos los modos menos al pedir el código (en reset es la nueva).</summary>
    public bool ShowPassword => !IsForgot;
    /// <summary>Volver a iniciar sesión desde la recuperación.</summary>
    public bool ShowBackToLogin => IsForgot || IsReset;

    public string Title => Mode switch
    {
        RegisterMode => L.Auth_TitleRegister,
        UpgradeMode => L.Auth_TitleUpgrade,
        ForgotMode => L.Auth_TitleForgot,
        ResetMode => L.Auth_TitleReset,
        _ => L.Auth_TitleLogin
    };

    public string? Description => Mode switch
    {
        UpgradeMode => L.Auth_UpgradeDesc,
        ForgotMode => L.Auth_ForgotDesc,
        _ => null
    };

    public string PasswordPlaceholder => IsReset ? L.Auth_NewPasswordPlaceholder : L.Auth_PasswordPlaceholder;

    public string SubmitText => Mode switch
    {
        ForgotMode => L.Auth_SendCode,
        ResetMode => L.Auth_ChangePassword,
        _ => L.Auth_Continue
    };

    partial void OnModeChanged(string value)
    {
        OnPropertyChanged(nameof(IsLogin));
        OnPropertyChanged(nameof(IsRegister));
        OnPropertyChanged(nameof(IsUpgrade));
        OnPropertyChanged(nameof(IsForgot));
        OnPropertyChanged(nameof(IsReset));
        OnPropertyChanged(nameof(ShowPassword));
        OnPropertyChanged(nameof(ShowBackToLogin));
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Description));
        OnPropertyChanged(nameof(PasswordPlaceholder));
        OnPropertyChanged(nameof(SubmitText));
        Error = null;
    }

    [RelayCommand]
    private void SwitchMode(string mode)
    {
        if (mode is ForgotMode or ResetMode)
            Password = string.Empty; // nunca se manda la contraseña vieja como "nueva"
        Message = null;
        Mode = mode;
    }

    [RelayCommand]
    private async Task SubmitAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        Error = null;
        try
        {
            switch (Mode)
            {
                case ForgotMode:
                    await RequestCodeAsync();
                    return; // sigue en la misma pantalla, ahora para escribir el código
                case ResetMode:
                    await api.ResetPasswordAsync(Email.Trim(), Code.Trim(), Password);
                    break;
                case RegisterMode:
                    await api.RegisterAsync(Email.Trim(), Password, DisplayName.Trim());
                    break;
                case UpgradeMode:
                    await api.UpgradeAsync(Email.Trim(), Password);
                    break;
                default:
                    await api.LoginAsync(Email.Trim(), Password);
                    break;
            }
            await nav.GoToAsync("//home");
        }
        catch (ApiException e)
        {
            // Al ascender, el servidor modera el nombre que ya tenía el invitado.
            Error = IsUpgrade && e.Code == "name_not_allowed" ? L.Auth_UpgradeNameNotAllowed : ApiErrors.Message(e);
        }
        catch (HttpRequestException) { Error = L.Common_Offline; }
        catch (TaskCanceledException) { Error = L.Common_Offline; }
        finally { IsBusy = false; }
    }

    /// <summary>Pide otro código (el anterior deja de valer; el servidor envía como mucho uno por minuto).</summary>
    [RelayCommand]
    private async Task ResendCodeAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        Error = null;
        try { await RequestCodeAsync(); }
        catch (ApiException e) { Error = ApiErrors.Message(e); }
        catch (HttpRequestException) { Error = L.Common_Offline; }
        catch (TaskCanceledException) { Error = L.Common_Offline; }
        finally { IsBusy = false; }
    }

    private async Task RequestCodeAsync()
    {
        var email = Email.Trim();
        await api.ForgotPasswordAsync(email); // 202 siempre: no revela si el correo es de una cuenta
        Code = string.Empty;
        Password = string.Empty;
        Mode = ResetMode;
        Message = L.Auth_CodeSent(email);
    }

    [RelayCommand]
    private Task BackAsync() => nav.GoBackAsync();
}
