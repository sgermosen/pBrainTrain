using System.Globalization;
using System.Text;

namespace BrainTrain.Api.Services;

/// <summary>
/// Reglas de los nombres visibles (registro, invitado, ascenso, edición de perfil y admin):
/// limpieza, longitud y moderación (<see cref="NameModeration"/>).
/// </summary>
public static class DisplayNames
{
    public const int MinLength = 2;
    public const int MaxLength = 40;

    /// <summary>Cómo ven los demás (p. ej. en sus duelos) a un jugador que borró su cuenta.</summary>
    public const string DeletedPlayer = "Jugador eliminado";

    /// <summary>Limpia y valida un nombre elegido por el usuario. Lanza GameError 400 bad_name / name_not_allowed.</summary>
    public static string Validate(string? name)
    {
        var clean = Clean(name);
        if (clean.Length is < MinLength or > MaxLength)
            throw new GameError(400, "bad_name", "El nombre debe tener entre 2 y 40 caracteres.");
        EnsureAllowed(clean);
        return clean;
    }

    /// <summary>Rechaza (400 name_not_allowed) un nombre con groserías, insultos, enlaces o datos de contacto.</summary>
    public static void EnsureAllowed(string name, string? detail = null)
    {
        if (!NameModeration.IsAllowed(name))
            throw new GameError(400, "name_not_allowed", detail ??
                "Ese nombre no está permitido. Elige otro sin groserías, insultos, enlaces ni datos de contacto.");
    }

    /// <summary>
    /// Quita caracteres de control, surrogados sueltos e invisibles de formato (zero-width, marcas
    /// de dirección que invierten el texto) salvo el ZWJ que une emojis compuestos, y colapsa
    /// los espacios.
    /// </summary>
    public static string Clean(string? name)
    {
        if (string.IsNullOrEmpty(name)) return string.Empty;

        var sb = new StringBuilder(name.Length);
        var lastWasSpace = false;
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (char.IsHighSurrogate(c) && i + 1 < name.Length && char.IsLowSurrogate(name[i + 1]))
            {
                sb.Append(c).Append(name[++i]); // par válido (emoji, letras fuera del plano básico)
                lastWasSpace = false;
                continue;
            }
            if (char.IsSurrogate(c) || char.IsControl(c)
                || (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.Format && c != '‍'))
                continue;
            if (char.IsWhiteSpace(c))
            {
                if (!lastWasSpace) sb.Append(' ');
                lastWasSpace = true;
                continue;
            }
            sb.Append(c);
            lastWasSpace = false;
        }
        return sb.ToString().Trim();
    }

    /// <summary>Nombre neutro ("Jugador1234"): invitados sin nombre y reseteos desde el admin.</summary>
    public static string RandomPlayerName() =>
        string.Create(CultureInfo.InvariantCulture, $"Jugador{Random.Shared.Next(1000, 10000)}");
}
