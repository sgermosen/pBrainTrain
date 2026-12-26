using System.Text;

namespace BrainTrain.Api.Services;

/// <summary>
/// The light page behind the link of a duel (GET /d/{CODE}): a button that opens the app (braintrain://duel/{CODE}),
/// the code in sight to type it by hand, and links to the stores (App:PlayStoreUrl / App:AppStoreUrl; hidden when
/// empty). It has no scripts, does not ask the database and says nothing of who sent it: children play too, and their
/// names are not for the web. In Spanish, English or Portuguese, as Accept-Language says.
/// </summary>
public static class DuelLinkPage
{
    /// <summary>Cabecera CSP: la página no carga nada externo ni ejecuta scripts.</summary>
    public const string ContentSecurityPolicy =
        "default-src 'none'; style-src 'unsafe-inline'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'";

    private sealed record Texts(
        string Title, string Heading, string Sub, string Open, string Hint, string GetApp,
        string OgTitle, string OgCode, string InvalidHeading, string InvalidSub);

    private static readonly Dictionary<string, Texts> ByLanguage = new()
    {
        ["es"] = new("Duelo en BrainTrain", "¡Te retaron a un duelo!",
            "Responde las mismas preguntas que tu rival y comparen el puntaje.", "Abrir en BrainTrain",
            "¿No se abre? Instala BrainTrain, entra a Duelos y escribe este código.", "Descarga BrainTrain",
            "¡Te reto a un duelo en BrainTrain!", "Código del duelo", "Enlace de duelo no válido",
            "Revisa el enlace o pide que te lo compartan de nuevo."),
        ["en"] = new("BrainTrain duel", "You've been challenged to a duel!",
            "Answer the same questions as your rival and compare scores.", "Open in BrainTrain",
            "Doesn't open? Install BrainTrain, go to Duels and type this code.", "Get BrainTrain",
            "I challenge you to a duel in BrainTrain!", "Duel code", "Invalid duel link",
            "Check the link or ask for it to be shared again."),
        ["pt"] = new("Duelo no BrainTrain", "Você foi desafiado para um duelo!",
            "Responda as mesmas perguntas que seu rival e comparem a pontuação.", "Abrir no BrainTrain",
            "Não abriu? Instale o BrainTrain, entre em Duelos e digite este código.", "Baixe o BrainTrain",
            "Desafio você para um duelo no BrainTrain!", "Código do duelo", "Link de duelo inválido",
            "Confira o link ou peça para compartilharem de novo.")
    };

    /// <summary>Código en mayúsculas si tiene la forma de un código de duelo (4 a 12 caracteres del alfabeto); si no, null.</summary>
    public static string? NormalizeCode(string? code)
    {
        var upper = (code ?? string.Empty).Trim().ToUpperInvariant();
        return upper.Length is >= 4 and <= 12 && upper.All(c => DuelService.CodeAlphabet.Contains(c)) ? upper : null;
    }

    /// <summary>La URL de la tienda solo si es absoluta http(s); cualquier otra cosa se oculta.</summary>
    public static string? SafeStoreUrl(string? url) =>
        Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
            ? uri.AbsoluteUri
            : null;

    public static string Render(string code, AppOptions app, string language)
    {
        var t = ByLanguage.GetValueOrDefault(language) ?? ByLanguage["es"];
        var play = SafeStoreUrl(app.PlayStoreUrl);
        var appStore = SafeStoreUrl(app.AppStoreUrl);
        var c = E(code);

        var body = new StringBuilder()
            .Append("<div class=\"logo\">🧠⚔️</div>")
            .Append("<h1>").Append(E(t.Heading)).Append("</h1>")
            .Append("<p class=\"sub\">").Append(E(t.Sub)).Append("</p>")
            .Append("<div class=\"code\" aria-label=\"").Append(E(t.OgCode)).Append("\">").Append(c).Append("</div>")
            .Append("<a class=\"btn primary\" href=\"braintrain://duel/").Append(c).Append("\">").Append(E(t.Open)).Append("</a>")
            .Append("<p class=\"hint\">").Append(E(t.Hint)).Append("</p>");
        if (play is not null || appStore is not null)
        {
            body.Append("<p class=\"get\">").Append(E(t.GetApp)).Append("</p><div class=\"stores\">");
            if (play is not null)
                body.Append("<a class=\"btn store\" href=\"").Append(E(play)).Append("\" rel=\"noopener\">Google Play</a>");
            if (appStore is not null)
                body.Append("<a class=\"btn store\" href=\"").Append(E(appStore)).Append("\" rel=\"noopener\">App Store</a>");
            body.Append("</div>");
        }

        return Page(language, t.Title, t.OgTitle, $"{t.OgCode}: {code}", body.ToString());
    }

    public static string RenderInvalid(string language)
    {
        var t = ByLanguage.GetValueOrDefault(language) ?? ByLanguage["es"];
        var body = $"<div class=\"logo\">🧠</div><h1>{E(t.InvalidHeading)}</h1><p class=\"sub\">{E(t.InvalidSub)}</p>";
        return Page(language, t.Title, t.Title, t.InvalidHeading, body);
    }

    /// <summary>Escapa lo justo para HTML y atributos (WebUtility.HtmlEncode convertiría también las tildes en entidades).</summary>
    private static string E(string text) => text
        .Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal)
        .Replace(">", "&gt;", StringComparison.Ordinal).Replace("\"", "&quot;", StringComparison.Ordinal)
        .Replace("'", "&#39;", StringComparison.Ordinal);

    private static string Page(string language, string title, string ogTitle, string ogDescription, string body) =>
        $$"""
        <!DOCTYPE html>
        <html lang="{{E(language)}}">
        <head>
        <meta charset="utf-8">
        <meta name="viewport" content="width=device-width, initial-scale=1">
        <meta name="robots" content="noindex">
        <title>{{E(title)}}</title>
        <meta property="og:title" content="{{E(ogTitle)}}">
        <meta property="og:description" content="{{E(ogDescription)}}">
        <style>
          :root { --primary:#6C4DF4; --bg:#F7F5FF; --card:#fff; --text:#241F45; --muted:#7A748F; }
          * { box-sizing:border-box; margin:0; }
          body { font-family:'Segoe UI',system-ui,sans-serif; background:var(--bg); color:var(--text); min-height:100vh;
                 display:flex; align-items:center; justify-content:center; padding:24px 16px; }
          main { background:var(--card); border-radius:24px; padding:28px 22px; max-width:420px; width:100%;
                 text-align:center; box-shadow:0 4px 18px rgba(60,40,150,.10); }
          .logo { font-size:44px; }
          h1 { font-size:24px; margin-top:8px; }
          .sub { color:var(--muted); font-size:15px; margin-top:8px; line-height:1.4; }
          .code { font-family:ui-monospace,Consolas,monospace; font-size:34px; font-weight:700; letter-spacing:6px;
                  margin:22px 0 6px; color:var(--primary); overflow-wrap:anywhere; }
          .btn { display:block; padding:14px; border-radius:14px; font-size:16px; font-weight:600; text-decoration:none; margin-top:12px; }
          .btn.primary { background:var(--primary); color:#fff; }
          .btn.store { background:#EEE9FF; color:var(--primary); flex:1; }
          .hint { color:var(--muted); font-size:13px; margin-top:12px; line-height:1.4; }
          .get { font-weight:600; margin-top:22px; }
          .stores { display:flex; gap:10px; flex-wrap:wrap; }
        </style>
        </head>
        <body>
        <main>{{body}}</main>
        </body>
        </html>
        """;
}
