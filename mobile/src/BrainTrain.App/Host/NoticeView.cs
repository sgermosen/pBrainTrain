namespace BrainTrain.App.Host;

/// <summary>What the player sees when the page of the game cannot be shown. Native, because the web view is what fails.</summary>
public sealed class NoticeView : ScrollView
{
    /// <summary>The web view of the phone is missing, or too old.</summary>
    public static NoticeView OldEngine(Action update) => new(
        "Tu teléfono necesita una actualización",
        "El juego se dibuja con una pieza de Android («Android System WebView» o Chrome), y la de este teléfono es muy vieja o está apagada.\n\nActualízala en la tienda y vuelve: tu progreso te espera.",
        "Actualizar en la tienda", update);

    /// <summary>The system has killed the page several times in a row.</summary>
    public static NoticeView Stopped(Action again) => new(
        "El juego se detuvo",
        "Tu progreso está guardado. Si vuelve a pasar, cierra otras apps: al teléfono le falta memoria.",
        "Volver a abrirlo", again);

    private NoticeView(string title, string text, string button, Action action)
    {
        var heading = new Label { Text = title, TextColor = Colors.White, FontAttributes = FontAttributes.Bold, FontSize = 28, HorizontalTextAlignment = TextAlignment.Center };
        SemanticProperties.SetHeadingLevel(heading, SemanticHeadingLevel.Level1);
        Content = new VerticalStackLayout
        {
            Padding = new Thickness(32, 72),
            Spacing = 24,
            VerticalOptions = LayoutOptions.Center,
            Children =
            {
                heading,
                new Label { Text = text, TextColor = Colors.White, FontSize = 18, HorizontalTextAlignment = TextAlignment.Center },
                new Button
                {
                    Text = button, Command = new Command(action), FontAttributes = FontAttributes.Bold, FontSize = 18, CornerRadius = 18, MinimumHeightRequest = 56,
                    BackgroundColor = Color.FromArgb("#FFC531"), TextColor = Color.FromArgb("#4B2400"),
                },
            },
        };
    }
}
