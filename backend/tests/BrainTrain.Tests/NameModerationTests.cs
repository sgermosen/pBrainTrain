using BrainTrain.Api.Services;

namespace BrainTrain.Tests;

/// <summary>A7: moderación de nombres (unidad). Lo que se rechaza y, tan importante, lo que NO.</summary>
public class NameModerationTests
{
    [Theory]
    // Español, con mayúsculas, acentos, plural y letras estiradas
    [InlineData("Puta")]
    [InlineData("PUTAS")]
    [InlineData("Pütä")]
    [InlineData("puuuuta")]
    [InlineData("La Puta Madre")]
    [InlineData("Hijo de puta")]
    [InlineData("hijodeputa")]
    [InlineData("mierda")]
    [InlineData("comemierda")]
    [InlineData("Pendejo")]
    [InlineData("cabrón")]
    [InlineData("Gilipollas")]
    [InlineData("Imbécil")]
    [InlineData("estúpida")]
    [InlineData("Maricón")]
    [InlineData("pene")]
    [InlineData("penes")]
    [InlineData("SEXO")]
    [InlineData("Nazis")]
    [InlineData("Chingada")]
    [InlineData("mamaguevo")]
    // Leetspeak de la especificación: 0→o 1→i 3→e 4→a 5→s 7→t @→a $→s
    [InlineData("p0rn")]
    [InlineData("1diota")]
    [InlineData("M13RDA")]
    [InlineData("put4")]
    [InlineData("5ex")]
    [InlineData("pu7a")]
    [InlineData("m@ric@")]
    [InlineData("a$$")]
    [InlineData("cu1o")]          // el 1 también como "l"
    [InlineData("Puta123")]       // dígitos pegados al final
    [InlineData("Puta1")]
    [InlineData("a55hole")]       // dos dígitos seguidos sí son leetspeak
    [InlineData("1d10ta")]
    // Separadores y adornos
    [InlineData("p u t a")]
    [InlineData("p.u.t.a")]
    [InlineData("pu-ta")]
    [InlineData("c u l o")]
    [InlineData("mier da")]
    [InlineData("xXputaXx")]
    [InlineData("xXfuckXx")]
    [InlineData("f u c k")]
    [InlineData("F*ck")]
    // Unicode: invisibles, ancho completo y homóglifos cirílicos
    [InlineData("pu​ta")]
    [InlineData("ｐｕｔａ")]
    [InlineData("рutа")]
    // English
    [InlineData("Fuck you")]
    [InlineData("sh1t")]
    [InlineData("B1tch")]
    [InlineData("a$$hole")]
    [InlineData("n1gg3r")]
    [InlineData("Hitler")]
    [InlineData("white power")]
    [InlineData("WhitePower")]
    [InlineData("kill yourself")]
    [InlineData("kys")]
    [InlineData("sexy")]
    [InlineData("xxx")]
    [InlineData("KKK")]
    // Português
    [InlineData("Caralho")]
    [InlineData("merda")]
    [InlineData("buceta")]
    [InlineData("filho da puta")]
    [InlineData("vai tomar no cu")]
    [InlineData("viado")]
    public void Rechaza_GroseriasInsultosSexualYOdio(string name)
    {
        Assert.Equal(NameRejection.Profanity, NameModeration.Check(name));
    }

    [Theory]
    [InlineData("pepe@gmail.com", NameRejection.Email)]
    [InlineData("ana.b@correo.es", NameRejection.Email)]
    [InlineData("pepe arroba gmail", NameRejection.Email)]
    [InlineData("pepe gmail", NameRejection.Email)]
    [InlineData("www.juegos.com", NameRejection.Url)]
    [InlineData("http://x.y", NameRejection.Url)]
    [InlineData("pepe.com", NameRejection.Url)]
    [InlineData("MiCanal.TV", NameRejection.Url)]
    [InlineData("pepe punto com", NameRejection.Url)]
    [InlineData("pepe dot net", NameRejection.Url)]
    [InlineData("bit.ly/abc", NameRejection.Url)]
    [InlineData("809-555-1234", NameRejection.Phone)]
    [InlineData("Llama 5551234", NameRejection.Phone)]
    [InlineData("+1 (809) 555 12 34", NameRejection.Phone)]
    public void Rechaza_DatosDeContacto(string name, NameRejection expected)
    {
        Assert.Equal(expected, NameModeration.Check(name));
    }

    [Theory]
    // Nombres de las pruebas y de la app
    [InlineData("Testi")]
    [InlineData("Reta")]
    [InlineData("Rival")]
    [InlineData("Retadora")]
    [InlineData("Campeona")]
    [InlineData("Peque")]
    [InlineData("Nuevo Nombre")]
    [InlineData("Jugador1234")]
    // Nombres comunes ES/EN/PT
    [InlineData("Ana")]
    [InlineData("Ana López")]
    [InlineData("Ana L.")]
    [InlineData("Analía")]
    [InlineData("Penélope")]
    [InlineData("Conor")]
    [InlineData("Cassandra")]
    [InlineData("María José")]
    [InlineData("María de la O")]
    [InlineData("Begoña Peña")]
    [InlineData("Sebastián")]
    [InlineData("Heidi Otazu")]
    [InlineData("Pedro Porras")]
    [InlineData("Carola")]
    [InlineData("Rolando Vergara")]
    [InlineData("Dickens")]
    [InlineData("Hancock")]
    [InlineData("Yoshitaka")]
    [InlineData("João")]
    [InlineData("Kaká")]
    [InlineData("Lucía 🦄")]
    // Palabras inocentes que contienen una grosería
    [InlineData("Computadora")]
    [InlineData("Disputa")]
    [InlineData("Diputado")]
    [InlineData("Vehículo")]
    [InlineData("Cálculo")]
    [InlineData("Músculo")]
    [InlineData("Culebra")]
    [InlineData("Classic")]
    [InlineData("Assassin")]
    [InlineData("Cocktail")]
    [InlineData("Grape")]
    [InlineData("Sussex")]
    [InlineData("Sexto Grado")]
    [InlineData("Cumbia")]
    [InlineData("Cumpleañero")]
    [InlineData("Titán")]
    [InlineData("Shiitake")]
    [InlineData("Scunthorpe")]
    [InlineData("Therapist")]
    [InlineData("Terapista")]
    [InlineData("Niger")]
    [InlineData("Nigeria")]
    [InlineData("Año Nuevo")]
    [InlineData("Mapu Tadeo")]
    // Números y puntos normales (3+ dígitos son un número, no leetspeak)
    [InlineData("Dr.House")]
    [InlineData("Agente 007")]
    [InlineData("Leo 2015")]
    [InlineData("Sofía_2012")]
    [InlineData("Jugador2455")]
    [InlineData("Lucas 717")]
    [InlineData("Ana455")]
    [InlineData("Mia 5318")]
    public void Permite_NombresNormales(string name)
    {
        Assert.Equal(NameRejection.None, NameModeration.Check(name));
    }

    [Fact]
    public void TextoInvalido_NoRompe()
    {
        Assert.True(NameModeration.IsAllowed("Ana\uD800")); // surrogado suelto
        Assert.True(NameModeration.IsAllowed(""));
        Assert.True(NameModeration.IsAllowed(null));
    }

    [Theory]
    [InlineData("  Ana   María  ", "Ana María")]
    [InlineData("Ana​‮", "Ana")]      // zero-width y marca de dirección
    [InlineData("Lu\tcía", "Lucía")]            // controles
    [InlineData("👨‍👩‍👧 Familia", "👨‍👩‍👧 Familia")] // el ZWJ de los emojis se conserva
    public void Limpieza_QuitaInvisiblesYColapsaEspacios(string raw, string expected)
    {
        Assert.Equal(expected, DisplayNames.Clean(raw));
    }

    [Fact]
    public void Limpieza_QuitaSurrogadosSueltos()
    {
        // En un [Fact]: xUnit serializa los datos de [InlineData] y cambiaría el surrogado por U+FFFD.
        Assert.Equal("Ana", DisplayNames.Clean("Ana\uD800"));
        Assert.Equal("Ana", DisplayNames.Clean("\uDC00Ana"));
        Assert.Equal("Ana 🦄", DisplayNames.Clean("Ana 🦄"));
    }

    [Fact]
    public void NombreNeutro_TieneElFormatoJugador()
    {
        for (var i = 0; i < 50; i++)
            Assert.Matches(@"^Jugador\d{4}$", DisplayNames.RandomPlayerName());
    }

    [Fact]
    public void TodosLosNombresNeutros_PasanLaModeracion()
    {
        // Los 9000 posibles: los usan los invitados sin nombre y el reseteo del admin.
        var rejected = Enumerable.Range(1000, 9000).Select(n => $"Jugador{n}")
            .Where(name => !NameModeration.IsAllowed(name)).ToList();
        Assert.Empty(rejected);
    }
}
