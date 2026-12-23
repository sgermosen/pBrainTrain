namespace BrainTrain.App.Core.Host;

/// <summary>
/// The pages of the first version were the root of the app. Now the game is, and they go over it: changing the root
/// would destroy the page of the game, and pushing over it does not.
/// </summary>
public static class ClassicRoutes
{
    public const string Game = "//game";
    public const string Home = "//game/home";
    public const string Welcome = "//game/onboarding";

    /// <summary>Their view models still ask for «//home»: the same place, over the game.</summary>
    public static string OverTheGame(string route) =>
        route.StartsWith("//", StringComparison.Ordinal) && !route.StartsWith(Game, StringComparison.Ordinal) ? Game + route[1..] : route;
}
