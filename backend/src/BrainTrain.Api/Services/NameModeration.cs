using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace BrainTrain.Api.Services;

/// <summary>Por qué se rechaza un nombre (para pruebas y registros; al usuario siempre se le responde name_not_allowed).</summary>
public enum NameRejection
{
    None = 0,
    Profanity = 1,
    Url = 2,
    Email = 3,
    Phone = 4
}

/// <summary>
/// Moderación de nombres visibles. BrainTrain es una app para niños y los nombres salen en
/// ligas, duelos y el leaderboard: se rechazan groserías, insultos, contenido sexual y de odio
/// (ES/EN/PT) y cualquier dato de contacto (URLs, emails y teléfonos de 7 o más dígitos).
///
/// Normalización: minúsculas, sin acentos (NFKD), sin invisibles, homóglifos cirílicos/griegos
/// a latinos y leetspeak (0→o 1→i 3→e 4→a 5→s 7→t @→a $→s !→i) en dígitos sueltos (1–2
/// seguidos; 3 o más son un número: "Jugador2455" no es "ass"); lo que no es letra separa.
/// Se revisan tres lecturas: con el 1 como "i", con el 1 como "l" ("cu1o") y con los dígitos
/// como separadores ("Puta1"). Luego:
///  • palabras inequívocas (<see cref="Anywhere"/>): en cualquier parte del texto sin
///    separadores, uniendo las palabras a través de trocitos de 1–2 letras ("f u c k",
///    "mier da", "hijo de puta") pero sin pegar palabras largas entre sí ("Heidi Otazu" no se
///    lee "heidiotazu");
///  • palabras que también viven dentro de palabras inocentes (<see cref="Whole"/>: "puta" en
///    "computadora", "anal" en "Analía", "cono" en "Conor"): solo como palabra completa, o
///    formada por trocitos de 1–2 letras ("p u t a", "pu ta"), con plural y adornos "xX…Xx";
///  • frases de odio de varias palabras (<see cref="Phrases"/>: "white power").
/// En todos los casos se toleran letras estiradas ("puuuta"), comparando corridas de letras:
/// "Niger" no es "nigger". Es una red de seguridad, no un filtro perfecto: desde el admin se
/// puede resetear cualquier nombre.
/// </summary>
public static partial class NameModeration
{
    // ------------------------------------------------------------------ listas (ya normalizadas)

    /// <summary>Inequívocas: se buscan como parte de cualquier palabra.</summary>
    private static readonly string[] Anywhere =
    [
        // Español
        "mierd", "pendej", "cabron", "gilipoll", "hijodeput", "hijueput", "hijoeput", "hijadeput", "jueputa",
        "putamadre", "putamare", "hijodeperra", "hijadeperra", "malparid", "careverga", "carechimba", "carepicha",
        "mamaguevo", "mamahuevo", "mamaverga", "mamabicho", "chupaverga", "chupamela", "verga", "chinga",
        "culero", "culera", "culiao", "culiado", "culeado", "maricon", "marimacho", "gonorrea",
        "conchetumare", "conchetumadre", "conchatumadre", "conchatumare", "conchesumadre", "conchasumadre",
        "idiota", "imbecil", "estupid", "subnormal", "mongolic", "negrata", "sudaca", "sidoso",
        "follar", "follad", "follando", "masturb", "orgasm", "pedofil", "violador", "violacion", "prostitut",
        "zoofil", "eyacul", "desgraciad", "huevon", "guevon", "joder", "puneta", "singar", "singao", "singad",
        // English
        "fuck", "phuck", "bitch", "bastard", "asshole", "asswipe", "jackass", "dumbass", "fatass", "cunt",
        "pussy", "whore", "slut", "nigger", "nigga", "faggot", "retard", "wanker", "bollocks", "cocksuck",
        "douchebag", "blowjob", "handjob", "rimjob", "porn", "dildo", "rapist", "hitler", "siegheil",
        "whitepower", "killyourself", "killurself", "bullshit", "shithead", "dipshit", "shitface", "shitty",
        "dickhead", "vagina",
        // Português
        "caralho", "merda", "buceta", "boceta", "punheta", "xoxota", "xereca", "piroca", "arromb",
        "filhodaput", "filhadaput", "putaquepariu", "boiola", "baitola", "sapatao", "desgracad", "fodase",
        "fodid", "tomarnocu"
    ];

    /// <summary>Ambiguas: solo cuentan como palabra completa (aparecen dentro de palabras inocentes).</summary>
    private static readonly string[] Whole =
    [
        // Español
        "puta", "puto", "putita", "putito", "putona", "puton", "putazo", "putaso", "culo", "culito", "culon",
        "culona", "cono", "pene", "pinga", "teta", "tetona", "tetuda", "mamada", "perra", "zorra", "marica",
        "joto", "travelo", "bollera", "carajo", "jodete", "jodido", "jodida", "pajero", "pajera", "chupala",
        "tarado", "tarada", "retrasado", "retrasada", "mongolo", "mongola", "weon", "ctm", "csm", "ptm", "hdp",
        "lpm", "hpta", "sexo", "violar", "nazi",
        // English
        "ass", "arse", "dick", "cock", "cum", "tit", "tits", "titty", "boob", "boobs", "penis", "anus", "anal",
        "rape", "shit", "fag", "prick", "twat", "douche", "horny", "nude", "naked", "milf", "sex", "sexy", "xxx",
        "kkk", "heil", "kys", "stfu", "wtf", "fck", "fuk", "fvck",
        // Português
        "caraio", "foda", "foder", "viado", "bicha", "corno", "vadia", "otario", "otaria", "babaca", "fdp",
        "pqp", "vsf", "vtnc"
    ];

    /// <summary>Frases de varias palabras largas (se comparan uniendo palabras vecinas).</summary>
    private static readonly string[] Phrases = ["whitepower", "siegheil", "heilhitler", "killyourself", "killurself"];

    /// <summary>Palabras inocentes que contienen una inequívoca: se quitan antes de buscar.</summary>
    private static readonly string[] AllowedInside =
        ["vergara", "scunthorpe", "cuntis", "retardar", "retardant", "bastardilla", "therapist", "terapist"];

    private static readonly HashSet<string> EmailWords =
        ["gmail", "hotmail", "outlook", "yahoo", "icloud", "protonmail", "arroba"];

    private static readonly HashSet<string> UrlWords = ["www", "http", "https"];

    /// <summary>Dominios que delatan una URL escrita con palabras ("pepe punto com").</summary>
    private static readonly HashSet<string> TopLevelDomains =
    [
        "com", "net", "org", "io", "gg", "xyz", "me", "tv", "co", "es", "mx", "br", "ar", "cl", "pe", "do",
        "info", "app", "site", "online", "link", "ru", "ly"
    ];

    /// <summary>Letras cirílicas y griegas (minúsculas) que se ven iguales a las latinas.</summary>
    private static readonly Dictionary<char, char> Homoglyphs = new()
    {
        ['а'] = 'a', ['в'] = 'b', ['е'] = 'e', ['к'] = 'k', ['м'] = 'm',
        ['н'] = 'h', ['о'] = 'o', ['р'] = 'p', ['с'] = 'c', ['т'] = 't',
        ['у'] = 'y', ['х'] = 'x', ['і'] = 'i', ['ј'] = 'j', ['ѕ'] = 's',
        ['ԁ'] = 'd', ['ɡ'] = 'g', ['α'] = 'a', ['β'] = 'b', ['ε'] = 'e',
        ['η'] = 'n', ['ι'] = 'i', ['κ'] = 'k', ['ν'] = 'v', ['ο'] = 'o',
        ['ρ'] = 'p', ['τ'] = 't', ['υ'] = 'u', ['χ'] = 'x'
    };

    private static readonly Runs[] AnywhereRuns = [.. Anywhere.Select(w => new Runs(w))];
    private static readonly Runs[] WholeRuns = [.. Whole.Select(w => new Runs(w))];
    private static readonly Runs[] PhraseRuns = [.. Phrases.Select(w => new Runs(w))];

    [GeneratedRegex(@"[\w.+-]+@[\w-]+\.[\w.-]+", RegexOptions.CultureInvariant)]
    private static partial Regex EmailPattern();

    [GeneratedRegex(
        @"://|\bwww\.|\b[a-z0-9-]+\.(com|net|org|io|gg|xyz|me|tv|co|es|mx|br|ar|cl|pe|do|info|app|site|online|link|ru|ly)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UrlPattern();

    // ------------------------------------------------------------------ API

    public static bool IsAllowed(string? name) => Check(name) == NameRejection.None;

    public static NameRejection Check(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return NameRejection.None;

        // 1) Datos de contacto, sobre el texto tal cual (antes de convertir números en letras).
        if (EmailPattern().IsMatch(name)) return NameRejection.Email;
        if (UrlPattern().IsMatch(name)) return NameRejection.Url;
        if (name.Count(char.IsDigit) >= 7) return NameRejection.Phone;

        // 2) Las tres lecturas normalizadas del texto.
        foreach (var reading in (ReadOnlySpan<Reading>)[Reading.OneAsI, Reading.OneAsL, Reading.DigitsApart])
        {
            var verdict = CheckWords(Words(name, reading));
            if (verdict != NameRejection.None) return verdict;
        }
        return NameRejection.None;
    }

    // ------------------------------------------------------------------ normalización

    internal enum Reading { OneAsI, OneAsL, DigitsApart }

    /// <summary>Palabras normalizadas (solo letras a–z) del texto, según la lectura de los dígitos.</summary>
    internal static List<string> Words(string text, Reading reading = Reading.OneAsI)
    {
        string decomposed;
        try
        {
            decomposed = text.Normalize(NormalizationForm.FormKD);
        }
        catch (ArgumentException)
        {
            decomposed = text; // surrogados sueltos (texto inválido): se revisa tal cual
        }

        // El leetspeak cambia dígitos sueltos dentro de una palabra ("p0rn", "m13rda", "a55hole");
        // 3 o más dígitos seguidos son un número y no se leen como letras: si no, "Jugador2455"
        // o "Lucas 717" se leerían "ass" y "tit".
        var inNumber = new bool[decomposed.Length];
        for (var i = 0; i < decomposed.Length;)
        {
            var end = i;
            while (end < decomposed.Length && char.IsAsciiDigit(decomposed[end])) end++;
            if (end - i >= 3) Array.Fill(inNumber, true, i, end - i);
            i = Math.Max(end, i + 1);
        }

        var sb = new StringBuilder(decomposed.Length);
        for (var i = 0; i < decomposed.Length; i++)
        {
            var raw = decomposed[i];
            var category = CharUnicodeInfo.GetUnicodeCategory(raw);
            if (category is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark
                or UnicodeCategory.EnclosingMark or UnicodeCategory.Format)
                continue; // acentos (á→a, ñ→n, ç→c) e invisibles (zero-width): no separan

            var c = char.ToLowerInvariant(raw);
            if ((reading == Reading.DigitsApart || inNumber[i]) && char.IsAsciiDigit(c))
                c = ' ';
            c = c switch
            {
                '0' => 'o', '1' => reading == Reading.OneAsL ? 'l' : 'i', '3' => 'e', '4' => 'a', '5' => 's',
                '7' => 't', '@' => 'a', '$' => 's', '!' => 'i',
                _ => Homoglyphs.GetValueOrDefault(c, c)
            };
            sb.Append(c is >= 'a' and <= 'z' ? c : ' ');
        }
        return [.. sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries)];
    }

    private static NameRejection CheckWords(List<string> words)
    {
        if (words.Count == 0) return NameRejection.None;

        // Contacto escrito con palabras: "pepe arroba gmail", "pepe punto com", "www".
        for (var i = 0; i < words.Count; i++)
        {
            if (EmailWords.Contains(words[i])) return NameRejection.Email;
            if (UrlWords.Contains(words[i])) return NameRejection.Url;
            if (words[i] is "punto" or "dot" && i + 1 < words.Count && TopLevelDomains.Contains(words[i + 1]))
                return NameRejection.Url;
        }

        foreach (var segment in Segments(words))
        {
            var text = segment;
            foreach (var innocent in AllowedInside)
                text = text.Replace(innocent, " ", StringComparison.Ordinal);
            var runs = new Runs(text);
            if (AnywhereRuns.Any(runs.Contains)) return NameRejection.Profanity;
        }

        foreach (var candidate in WholeCandidates(words))
        {
            var runs = new Runs(candidate);
            if (WholeRuns.Any(runs.IsElongationOf)) return NameRejection.Profanity;
        }

        for (var i = 0; i < words.Count; i++)
        {
            var joined = new StringBuilder();
            for (var j = i; j < Math.Min(words.Count, i + 4); j++)
            {
                joined.Append(words[j]);
                var runs = new Runs(joined.ToString());
                if (PhraseRuns.Any(runs.IsElongationOf)) return NameRejection.Profanity;
            }
        }
        return NameRejection.None;
    }

    /// <summary>
    /// Une cada palabra con su vecina cuando alguna de las dos es un trocito de 1–2 letras
    /// ("f u c k", "mier da", "hijo de puta"), sin pegar palabras largas entre sí.
    /// </summary>
    private static List<string> Segments(List<string> words)
    {
        var segments = new List<string>();
        var current = new StringBuilder(words[0]);
        for (var i = 1; i < words.Count; i++)
        {
            if (words[i - 1].Length <= 2 || words[i].Length <= 2)
            {
                current.Append(words[i]);
                continue;
            }
            segments.Add(current.ToString());
            current.Clear().Append(words[i]);
        }
        segments.Add(current.ToString());
        return segments;
    }

    /// <summary>Cada palabra y cada unión de trocitos vecinos de 1–2 letras ("p u t a", "pu ta"), con sus variantes.</summary>
    private static IEnumerable<string> WholeCandidates(List<string> words)
    {
        foreach (var word in words)
            foreach (var variant in Variants(word))
                yield return variant;

        for (var i = 0; i < words.Count; i++)
        {
            if (words[i].Length > 2) continue;
            var joined = new StringBuilder(words[i]);
            for (var j = i + 1; j < words.Count && words[j].Length <= 2; j++)
            {
                joined.Append(words[j]);
                foreach (var variant in Variants(joined.ToString()))
                    yield return variant;
            }
        }
    }

    /// <summary>La palabra tal cual, sin adornos de "x" ("xXputaXx") y sin plural ("putas", "penes").</summary>
    private static IEnumerable<string> Variants(string word)
    {
        var trimmed = word.Trim('x');
        var bases = trimmed.Length >= 3 && trimmed != word ? new[] { word, trimmed } : new[] { word };
        foreach (var w in bases)
        {
            yield return w;
            if (w.Length > 3 && w.EndsWith('s')) yield return w[..^1];
            if (w.Length > 4 && w.EndsWith("es", StringComparison.Ordinal)) yield return w[..^2];
        }
    }

    /// <summary>
    /// Texto en corridas de letras iguales ("puuuta" = p·u³·t·a): una palabra "estirada" tiene
    /// las mismas letras en el mismo orden y cada corrida al menos tan larga como la original.
    /// </summary>
    private sealed class Runs
    {
        private readonly string _letters;
        private readonly int[] _counts;

        public Runs(string text)
        {
            var letters = new StringBuilder(text.Length);
            var counts = new List<int>(text.Length);
            foreach (var c in text)
            {
                if (letters.Length > 0 && letters[^1] == c)
                    counts[^1]++;
                else
                {
                    letters.Append(c);
                    counts.Add(1);
                }
            }
            _letters = letters.ToString();
            _counts = [.. counts];
        }

        /// <summary>¿Es exactamente <paramref name="word"/>, quizá con letras estiradas?</summary>
        public bool IsElongationOf(Runs word) => _letters == word._letters && Fits(word, 0);

        /// <summary>¿Contiene <paramref name="word"/> (quizá con letras estiradas)?</summary>
        public bool Contains(Runs word)
        {
            for (var start = _letters.IndexOf(word._letters, StringComparison.Ordinal);
                 start >= 0;
                 start = _letters.IndexOf(word._letters, start + 1, StringComparison.Ordinal))
            {
                if (Fits(word, start)) return true;
            }
            return false;
        }

        private bool Fits(Runs word, int start)
        {
            for (var k = 0; k < word._counts.Length; k++)
                if (_counts[start + k] < word._counts[k]) return false;
            return true;
        }
    }
}
