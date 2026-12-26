using BrainTrain.App.Core;
using BrainTrain.App.Core.Host;
using BrainTrain.App.Host;
using BrainTrain.App.Pages;

namespace BrainTrain.App;

/// <summary>
/// The game is the root of the app and stays alive under everything else. The pages of the first version (account,
/// duels, the other games) go over it, and only when somebody asks for them.
/// </summary>
public partial class AppShell : Shell
{
    private readonly ApiClient _api;
    private readonly PurchaseRedeemer _purchases;
    private readonly DuelInviteInbox _invites;

    /// <summary>The stored session, being read or already read.</summary>
    private Task? _session;

    /// <summary>The notice of the expired session is on the screen.</summary>
    private bool _sessionExpiredShown;

    public AppShell(GamePage game, ApiClient api, PurchaseRedeemer purchases, DuelInviteInbox invites)
    {
        InitializeComponent();
        _api = api;
        _purchases = purchases;
        _invites = invites;

        Routing.RegisterRoute("onboarding", typeof(OnboardingPage));
        Routing.RegisterRoute("home", typeof(HomePage));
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

        Game.Content = game;
        game.ClassicAsked += () => _ = OpenClassicAsync();
        game.Drawn += () => _ = RestoreSessionAsync();
    }

    /// <summary>Whoever played the first version keeps the account. The game does not need it, so it waits for its first screen.</summary>
    private Task RestoreSessionAsync()
    {
        return _session ??= Restore();

        async Task Restore()
        {
            try
            {
                await _api.InitializeAsync();
            }
            catch (Exception e)
            {
                System.Diagnostics.Debug.WriteLine($"[Session] Could not read it: {e.Message}");
            }
            // Purchases that were paid and never redeemed (the app closed, no network) are redeemed now, without waiting
            // for the player to visit the store: Play refunds what is not consumed in 3 days. It never throws.
            if (_api.HasSession)
                _ = _purchases.RecoverUnfinishedAsync();
        }
    }

    private async Task OpenClassicAsync()
    {
        await RestoreSessionAsync();
        if (CurrentPage is GamePage)
            await TryGoToAsync(_api.HasSession ? ClassicRoutes.Home : ClassicRoutes.Welcome);
    }

    /// <summary>
    /// The server no longer accepts the session (another password, sessions closed from another device, the account
    /// deleted on the web): the old pages go back to their entrance with a notice. The game goes on without one.
    /// </summary>
    internal void OnSessionExpired() => Dispatcher.Dispatch(async () =>
    {
        if (_sessionExpiredShown || CurrentPage is GamePage)
            return; // several requests may find out at once: a single notice
        _sessionExpiredShown = true;
        try
        {
            if (await TryGoToAsync(ClassicRoutes.Welcome))
                await DisplayAlertAsync(L.Auth_TitleLogin, L.Session_Expired, L.Common_GotIt);
        }
        finally
        {
            _sessionExpiredShown = false;
        }
    });

    /// <summary>
    /// A link braintrain://duel/{CODE} arrived (<see cref="Services.DeepLinkRouter"/>). It opens Duels, or gives it the
    /// code if it is already there. It does not interrupt an old game (its life is already spent): Duels opens on the way
    /// back to Home. Without a session it leads to the entrance, and Home opens it afterwards.
    /// </summary>
    internal async void OnDuelInviteArrived()
    {
        await RestoreSessionAsync();
        switch (CurrentPage)
        {
            case GamePage when !_api.HasSession:
                await TryGoToAsync(ClassicRoutes.Welcome);
                break;
            case DuelsPage duels:
                duels.ShowPendingInvite();
                break;
            case QuizPage:
                break;
            case HomePage:
                OpenDuels("duels");
                break;
            default:
                if (_api.HasSession)
                    OpenDuels(ClassicRoutes.Home + "/duels");
                break;
        }
    }

    protected override void OnNavigated(ShellNavigatedEventArgs args)
    {
        base.OnNavigated(args);
        // Back in Home (after logging in or finishing a game): if a link left a duel waiting, now is the time.
        if (CurrentPage is HomePage)
            OpenDuels("duels");
    }

    private void OpenDuels(string route)
    {
        if (!_invites.TryClaimRoute())
            return; // there is no code waiting, or Duels is already opening for it
        Dispatcher.Dispatch(async () =>
        {
            if (!await TryGoToAsync(route))
                _invites.ReleaseRoute(); // the code is still waiting: Home tries again
        });
    }

    private async Task<bool> TryGoToAsync(string route)
    {
#if ADMOB
        Services.AdMobSetup.Start(AdAudience.Child);
#endif
        try
        {
            await GoToAsync(route);
            return true;
        }
        catch (Exception e)
        {
            System.Diagnostics.Debug.WriteLine($"[Shell] Could not go to {route}: {e.Message}");
            return false;
        }
    }
}
