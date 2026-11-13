using BrainTrain.App.Core;
using BrainTrain.App.Pages;

namespace BrainTrain.App;

public partial class AppShell : Shell
{
    private readonly ApiClient _api;
    private readonly DuelInviteInbox _invites;

    /// <summary>Ya terminó la navegación de arranque (sesión guardada → Home).</summary>
    private bool _started;

    /// <summary>Se está mostrando el aviso de sesión vencida.</summary>
    private bool _sessionExpiredShown;

    public AppShell(ApiClient api, PurchaseRedeemer purchases, DuelInviteInbox invites)
    {
        InitializeComponent();
        _api = api;
        _invites = invites;

        Routing.RegisterRoute("auth", typeof(AuthPage));
        Routing.RegisterRoute("quiz", typeof(QuizPage));
        Routing.RegisterRoute("results", typeof(ResultsPage));
        Routing.RegisterRoute("profile", typeof(ProfilePage));
        Routing.RegisterRoute("achievements", typeof(AchievementsPage));
        Routing.RegisterRoute("leaderboard", typeof(LeaderboardPage));
        Routing.RegisterRoute("store", typeof(StorePage));
        Routing.RegisterRoute("webstore", typeof(WebStorePage));
        Routing.RegisterRoute("settings", typeof(SettingsPage));
        Routing.RegisterRoute("training", typeof(TrainingPage));
        Routing.RegisterRoute("game2048", typeof(Game2048Page));
        Routing.RegisterRoute("mathsprint", typeof(MathSprintPage));
        Routing.RegisterRoute("wordsearch", typeof(WordSearchPage));
        Routing.RegisterRoute("memorypairs", typeof(MemoryPairsPage));
        Routing.RegisterRoute("simon", typeof(SimonPage));
        Routing.RegisterRoute("spotdiff", typeof(SpotDiffPage));
        Routing.RegisterRoute("rubikguide", typeof(RubikGuidePage));
        Routing.RegisterRoute("duels", typeof(DuelsPage));
        Routing.RegisterRoute("practice", typeof(PracticePage));
        Routing.RegisterRoute("stroop", typeof(StroopPage));
        Routing.RegisterRoute("chaincalc", typeof(ChainCalcPage));
        Routing.RegisterRoute("nback", typeof(NBackPage));
        Routing.RegisterRoute("focus", typeof(FocusPage));
        Routing.RegisterRoute("focustimer", typeof(FocusTimerPage));
        Routing.RegisterRoute("breathe", typeof(BreathingPage));
        Routing.RegisterRoute("focusscience", typeof(FocusSciencePage));

        // Si hay sesión guardada, entra directo al juego.
        Dispatcher.Dispatch(async () =>
        {
            await api.InitializeAsync();
            if (api.HasSession)
            {
                // Si un enlace de duelo abrió la app, OnNavigated sigue de Home a Duelos.
                await GoToAsync("//home");
                // Compras pagadas que quedaron sin canjear (app cerrada o sin red a mitad de la compra):
                // se acreditan ya, sin esperar a que el usuario vuelva a la tienda (Play reembolsa a los 3 días
                // las compras que no se consumen). Nunca lanza.
                _ = purchases.RecoverUnfinishedAsync();
            }
            _started = true;
        });
    }

    /// <summary>
    /// El servidor ya no acepta la sesión (contraseña cambiada, sesiones cerradas en otro dispositivo o
    /// cuenta borrada desde la web): de vuelta a la entrada, con un aviso, en vez de quedarse con errores.
    /// </summary>
    internal void OnSessionExpired() => Dispatcher.Dispatch(async () =>
    {
        if (_sessionExpiredShown)
            return; // varias peticiones pueden descubrirlo a la vez: un solo aviso
        _sessionExpiredShown = true;
        try
        {
            await GoToAsync("//onboarding");
            await DisplayAlertAsync(L.Auth_TitleLogin, L.Session_Expired, L.Common_GotIt);
        }
        catch (Exception e)
        {
            System.Diagnostics.Debug.WriteLine($"[Sesión] No se pudo volver a la entrada: {e.Message}");
        }
        finally
        {
            _sessionExpiredShown = false;
        }
    });

    /// <summary>
    /// Llegó un enlace braintrain://duel/{CODE} con la app abierta (<see cref="Services.DeepLinkRouter"/>).
    /// Con sesión abre Duelos ya, o carga el código si Duelos está a la vista. En plena partida no
    /// interrumpe (ya se gastó la vida): Duelos se abre al volver a Home. Sin sesión, Home lo abre al entrar.
    /// </summary>
    internal void OnDuelInviteArrived()
    {
        if (!_started || !_api.HasSession)
            return;
        switch (CurrentPage)
        {
            case DuelsPage duels:
                duels.ShowPendingInvite();
                break;
            case QuizPage:
                break;
            case HomePage:
                OpenDuels("duels");
                break;
            default:
                OpenDuels("//home/duels");
                break;
        }
    }

    protected override void OnNavigated(ShellNavigatedEventArgs args)
    {
        base.OnNavigated(args);
        // De vuelta en Home (al arrancar, al iniciar sesión o al terminar una partida): si un enlace dejó
        // un duelo pendiente, ahora sí se abre Duelos.
        if (CurrentPage is HomePage)
            OpenDuels("duels");
    }

    private void OpenDuels(string route)
    {
        if (!_invites.TryClaimRoute())
            return; // no hay código pendiente, o ya se está abriendo Duelos para él
        Dispatcher.Dispatch(async () =>
        {
            try
            {
                await GoToAsync(route);
            }
            catch (Exception e)
            {
                _invites.ReleaseRoute(); // el código sigue pendiente: Home lo vuelve a intentar
                System.Diagnostics.Debug.WriteLine($"[Enlaces] No se pudo abrir Duelos: {e.Message}");
            }
        });
    }
}
