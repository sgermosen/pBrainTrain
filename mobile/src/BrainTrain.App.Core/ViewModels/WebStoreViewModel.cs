using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BrainTrain.App.Core.ViewModels;

/// <summary>
/// «Comprar en la web» (B2): pide al servidor un código de un solo uso (8 caracteres, 10 minutos) con el
/// que el portal web abre la sesión de esta cuenta, también de un invitado, y muestra la dirección del
/// portal. Lo que se compre allí con PayPal llega a esta misma cuenta.
/// </summary>
public partial class WebStoreViewModel(
    ApiClient api, AppLinks links, INavigationService nav,
    ILinkOpener? opener = null, IClipboardService? clipboard = null, TimeProvider? clock = null) : ObservableObject
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    /// <summary>Código tal como lo acepta el portal (sin separadores).</summary>
    [ObservableProperty] private string? _code;
    [ObservableProperty] private DateTimeOffset? _expiresAt;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string? _error;
    [ObservableProperty] private string? _message;

    /// <summary>Dirección del portal ({ApiBaseUrl}portal).</summary>
    public Uri PortalUrl => links.PortalUrl;
    public string PortalUrlText => links.PortalUrl.AbsoluteUri;

    /// <summary>El código en dos grupos de 4 ("ABCD 2345"): más fácil de copiar a mano.</summary>
    public string? CodeDisplay => Code is { Length: 8 } c ? $"{c[..4]} {c[4..]}" : Code;

    public bool HasCode => Code is not null;

    /// <summary>"Vence a las 14:35 y sirve una sola vez." (hora local) o el aviso de que ya venció.</summary>
    public string? ExpiresText => ExpiresAt is not { } at ? null
        : IsExpired ? L.WebStore_Expired
        : L.WebStore_ExpiresAt(TimeZoneInfo.ConvertTime(at, _clock.LocalTimeZone)
            .ToString("HH:mm", CultureInfo.InvariantCulture));

    public bool IsExpired => ExpiresAt is { } at && _clock.GetUtcNow() >= at;

    partial void OnCodeChanged(string? value)
    {
        OnPropertyChanged(nameof(CodeDisplay));
        OnPropertyChanged(nameof(HasCode));
    }

    partial void OnExpiresAtChanged(DateTimeOffset? value)
    {
        OnPropertyChanged(nameof(ExpiresText));
        OnPropertyChanged(nameof(IsExpired));
    }

    /// <summary>Al abrir la pantalla: un código nuevo si no hay uno vigente (vuelve a pedirlo si venció).</summary>
    [RelayCommand]
    public async Task LoadAsync()
    {
        if (Code is not null && !IsExpired)
        {
            OnPropertyChanged(nameof(ExpiresText));
            return;
        }
        await RequestCodeAsync();
    }

    /// <summary>Otro código (el anterior deja de valer).</summary>
    [RelayCommand]
    private Task NewCodeAsync() => RequestCodeAsync();

    private async Task RequestCodeAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        Error = null;
        Message = null;
        try
        {
            var portal = await api.CreatePortalCodeAsync();
            Code = portal.Code;
            ExpiresAt = _clock.GetUtcNow().AddSeconds(Math.Max(0, portal.ExpiresInSeconds));
        }
        catch (ApiException e) { Error = ApiErrors.Message(e); }
        catch (HttpRequestException) { Error = L.Common_Offline; }
        catch (TaskCanceledException) { Error = L.Common_Offline; }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task OpenPortalAsync()
    {
        Error = null;
        if (opener is null || !await opener.OpenAsync(PortalUrl))
            Error = L.WebStore_OpenFailed;
    }

    [RelayCommand]
    private async Task CopyCodeAsync()
    {
        if (Code is null || clipboard is null) return;
        await clipboard.SetTextAsync(Code);
        Message = L.WebStore_Copied;
    }

    [RelayCommand]
    private Task CloseAsync() => nav.GoBackAsync();
}
