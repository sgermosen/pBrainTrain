namespace BrainTrain.App.Host;

/// <summary>What the player sees when the page of the game cannot be shown. Native, because the web view is what fails.</summary>
public sealed class NoticeView : ScrollView
{
    public NoticeView(string title, string text, string button, Action action)
    {
        var heading = new Label { Text = title, TextColor = Colors.White, FontFamily = "OpenSansSemibold", FontSize = 28, HorizontalTextAlignment = TextAlignment.Center };
        SemanticProperties.SetHeadingLevel(heading, SemanticHeadingLevel.Level1);
        Content = new VerticalStackLayout
        {
            Padding = new Thickness(32, 72),
            Spacing = 24,
            VerticalOptions = LayoutOptions.Center,
            Children =
            {
                heading,
                new Label { Text = text, TextColor = Colors.White, FontFamily = "OpenSansRegular", FontSize = 18, HorizontalTextAlignment = TextAlignment.Center },
                new Button
                {
                    Text = button, Command = new Command(action), FontFamily = "OpenSansSemibold", FontSize = 18, CornerRadius = 18, MinimumHeightRequest = 56,
                    BackgroundColor = Color.FromArgb("#FFC531"), TextColor = Color.FromArgb("#4B2400"),
                },
            },
        };
    }
}
