using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BrainTrain.App.Core.ViewModels;

/// <summary>
/// Duelos 1v1: crear (código para compartir con enlace), unirse por código o al azar, y
/// lista de duelos con sus resultados. La partida en sí reutiliza el quiz. Un enlace
/// braintrain://duel/{CODE} abre esta pantalla con el código ya cargado (<see cref="DuelInviteInbox"/>).
/// </summary>
public partial class DuelsViewModel(
    ApiClient api, GameFlow flow, INavigationService nav, IShareService share,
    ShareLinks? links = null, DuelInviteInbox? invites = null) : ObservableObject
{
    // En la app viene de DI (BuildConfig); sin él, la página del duelo se arma con la URL de la API.
    private ShareLinks Links => links ??= new ShareLinks(new Uri(api.BaseUrl));

    public ObservableCollection<DuelDto> Duels { get; } = [];

    [ObservableProperty] private string _joinCode = string.Empty;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string? _error;
    [ObservableProperty] private string? _createdCode;

    /// <summary>Aviso de que un enlace de duelo cargó su código (null si no llegó ninguno).</summary>
    [ObservableProperty] private string? _inviteMessage;

    [RelayCommand]
    public async Task LoadAsync()
    {
        ApplyPendingInvite(); // antes de la red: el código aparece al instante
        try
        {
            Duels.Clear();
            foreach (var d in await api.MyDuelsAsync())
                Duels.Add(d);
        }
        catch (ApiException e) { Error = e.Message; }
        catch (HttpRequestException) { Error = "Sin conexión."; }
    }

    /// <summary>
    /// Toma el código que dejó un enlace braintrain://duel/{CODE} y lo pone en la casilla. No se une solo:
    /// unirse gasta una vida, así que el jugador decide con «Unirme».
    /// </summary>
    public bool ApplyPendingInvite()
    {
        if (invites?.Take() is not { } code)
            return false;
        JoinCode = code;
        Error = null;
        InviteMessage = L.Duels_InviteLoaded(code);
        return true;
    }

    [RelayCommand]
    private Task CreateAsync() => StartAsync(() => api.CreateDuelAsync(openToPublic: false));

    [RelayCommand]
    private Task RandomAsync() => StartAsync(() => api.RandomDuelAsync());

    [RelayCommand]
    private Task JoinAsync() =>
        string.IsNullOrWhiteSpace(JoinCode)
            ? Task.CompletedTask
            : StartAsync(() => api.JoinDuelAsync(JoinCode.Trim().ToUpperInvariant()));

    private async Task StartAsync(Func<Task<DuelStartResponse>> starter)
    {
        if (IsBusy) return;
        IsBusy = true;
        Error = null;
        try
        {
            var start = await starter();
            CreatedCode = start.Duel.Status == DuelStatuses.WaitingOpponent ? start.Duel.Code : null;
            InviteMessage = null;

            // La partida del duelo se juega con el quiz normal.
            flow.CurrentGame = new StartGameResponse(start.SessionId, start.Questions, start.Lives);
            flow.Mode = GameModes.Duel;
            flow.Category = null;
            flow.LastResult = null;
            await nav.GoToAsync("quiz");
        }
        catch (ApiException e) when (e.Code == "no_lives")
        {
            Error = e.Message;
            await nav.GoToAsync("store");
        }
        catch (ApiException e) when (e.Code == "duel_expired")
        {
            // Unirse a un duelo vencido no cobra vida (A5): se avisa y se limpia el código que ya no sirve.
            Error = ApiErrors.Message(e);
            JoinCode = string.Empty;
            InviteMessage = null;
        }
        catch (ApiException e) { Error = e.Message; }
        catch (HttpRequestException) { Error = "Sin conexión."; }
        finally { IsBusy = false; }
    }

    /// <summary>
    /// Comparte el código con la página del duelo (<c>{ApiBaseUrl}d/{CODE}</c>): las apps de chat la
    /// enlazan y desde ahí se abre BrainTrain en el duelo, o la tienda si no está instalada.
    /// </summary>
    [RelayCommand]
    private Task ShareCodeAsync(DuelDto duel) =>
        share.ShareTextAsync(L.Duels_ShareTitle, L.Duels_ShareText(duel.Code, Links.DuelPage(duel.Code)));

    [RelayCommand]
    private Task ExitAsync() => nav.GoBackAsync();
}
