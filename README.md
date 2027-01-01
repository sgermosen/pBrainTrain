<div align="center">

<img src="docs/store-assets/feature-1024x500.png" alt="Chispas Mentales: un tren de colores junto al mar, con Chispa asomada a la locomotora" width="100%">

# Chispas Mentales

**El tren que se mueve con lo que sabes**

Cada acierto engancha un vagón. Cada fallo se lo lleva un rival. Cada respuesta trae su porqué.

[![CI](https://github.com/sgermosen/pBrainTrain/actions/workflows/ci.yml/badge.svg)](https://github.com/sgermosen/pBrainTrain/actions/workflows/ci.yml)
[![Licencia Apache 2.0](https://img.shields.io/badge/licencia-Apache_2.0-5B3FD6)](LICENSE)
![Dependencias del juego: 0](https://img.shields.io/badge/dependencias_del_juego-0-FFB21E)
![.NET MAUI](https://img.shields.io/badge/app-.NET_MAUI-512BD4?logo=dotnet&logoColor=white)
[![Google Play: descárgalo](https://img.shields.io/badge/Google_Play-desc%C3%A1rgalo-E8447F?logo=googleplay&logoColor=white)](https://play.google.com/store/apps/details?id=com.sgrysoft.chispasmentales)

[Cómo se juega](#cómo-se-juega) · [Los rivales](#quién-se-lleva-tus-vagones) · [Pruébalo](#pruébalo-en-un-minuto) · [Por dentro](#por-dentro) · [Colabora](#colabora) · [Licencia](#licencia) · [English](#in-english)

<img src="docs/readme/train.svg" alt="El tren en marcha, con nueve vagones: uno por cada sabor de pregunta" width="100%">

</div>

## Cómo se juega

Llevas un tren por doce estaciones junto al mar. En las vías esperan vagones de nueve sabores: música, comida, mundo, historia, deporte, pantalla, ciencia, palabras e ingenio. Tú escoges cuál sale, gastas un carbón y contestas su pregunta. Cuando completas el pedido, el tren llega.

Las primeras estaciones se ganan sabiendo. Después también hay que pensar: qué vía mover, cuándo gastar el freno, cómo juntar tres vagones iguales para que se fundan en oro.

<table>
  <tr>
    <td width="25%"><img src="docs/store-assets/phone/1.png" alt="Acierta y engancha el vagón"></td>
    <td width="25%"><img src="docs/store-assets/phone/2.png" alt="Tú escoges por qué vía sale"></td>
    <td width="25%"><img src="docs/store-assets/phone/3.png" alt="Voltea y encuentra las parejas"></td>
    <td width="25%"><img src="docs/store-assets/phone/4.png" alt="Tres iguales se funden en oro"></td>
  </tr>
  <tr>
    <td><img src="docs/store-assets/phone/5.png" alt="Si fallas, un rival se lo lleva"></td>
    <td><img src="docs/store-assets/phone/6.png" alt="Un vagón lleno de juegos"></td>
    <td><img src="docs/store-assets/phone/7.png" alt="Doce estaciones junto al mar"></td>
    <td><img src="docs/store-assets/phone/8.png" alt="Cada respuesta trae su porqué"></td>
  </tr>
</table>

- **Sin vidas ni esperas.** Perder te cuesta el viaje y nada más.
- **Lo que fallas vuelve.** Otro día y preguntado de otra forma, hasta que lo ganas.
- **Un vagón lleno de juegos.** Parejas de memoria, cuentas en la taquilla, rocas, cuál es más grande y cazar mentiras.
- **Sin conexión, sin cuenta y sin anuncios.** Se venden monedas y un boleto dorado, y nada de eso hace falta para avanzar.

No promete hacerte más inteligente. Promete un buen rato y un par de datos para la próxima sobremesa.

## Quién se lleva tus vagones

Cuando fallas, un rival carga con el vagón. Según cuál sea, sabes por qué fallaste.

<table>
  <tr>
    <td align="center" width="33%"><img src="docs/readme/chispa.svg" width="150" alt=""><br><b>Chispa</b><br>Maneja el tren y celebra contigo.</td>
    <td align="center" width="33%"><img src="docs/readme/laguna.svg" width="150" alt=""><br><b>La Laguna</b><br>Se lleva lo que no sabías.</td>
    <td align="center" width="33%"><img src="docs/readme/prisa.svg" width="150" alt=""><br><b>La Prisa</b><br>Se lleva lo que contestas sin leer.</td>
  </tr>
  <tr>
    <td align="center"><img src="docs/readme/despiste.svg" width="150" alt=""><br><b>El Despiste</b><br>Se lleva las que traían trampa.</td>
    <td align="center"><img src="docs/readme/embuste.svg" width="150" alt=""><br><b>Don Embuste</b><br>Se lleva lo que todos repiten y no es verdad.</td>
    <td align="center"><img src="docs/readme/olvido.svg" width="150" alt=""><br><b>El Olvido</b><br>Se lleva lo que ya sabías.</td>
  </tr>
</table>

## Pruébalo en un minuto

**En tu teléfono:** está en [Google Play](https://play.google.com/store/apps/details?id=com.sgrysoft.chispasmentales), gratis, con las preguntas de verdad y compras opcionales. Funciona desde Android 7.

**En tu computadora, con el código:** solo hace falta [Node 22](https://nodejs.org). No hay que instalar nada más.

```bash
git clone https://github.com/sgermosen/pBrainTrain.git
cd pBrainTrain
node game/dev/serve.mjs     # y abre http://localhost:5180
```

Aquí las preguntas son **de mentira**. Las de verdad, más de 750, viven en un repositorio privado: si estuvieran a la vista, no quedaría nada que adivinar. Con las de mentira funcionan igual el juego, sus pruebas y la app.

## Por dentro

<table>
  <tr><td align="right"><b>0</b></td><td>dependencias en el juego: HTML, CSS y JavaScript</td></tr>
  <tr><td align="right"><b>0</b></td><td>pasos de compilación: guardas el archivo y recargas</td></tr>
  <tr><td align="right"><b>0</b></td><td>imágenes y audios: cada dibujo es SVG escrito en código, y la banda toca en vivo con Web Audio</td></tr>
  <tr><td align="right"><b>8,000</b></td><td>líneas de JavaScript, más o menos</td></tr>
  <tr><td align="right"><b>600+</b></td><td>pruebas entre el juego, la app y las herramientas</td></tr>
</table>

Los tableros los prueban **bots** antes que tú: uno que acierta como un adulto, otro como un niño y otro que nunca falla. Un tablero entra si seguir el pedido basta para llegar, y si las estrellas se las gana el que piensa con adelanto.

```mermaid
flowchart LR
  banco["Preguntas"] --> motor
  subgraph telefono["El teléfono"]
    direction TB
    maui["App .NET MAUI<br>guarda el progreso, vibra y cobra"] <-- "host.js" --> ui["Pantallas"]
    ui --> motor["Motor"]
    motor --> reglas["Reglas puras"]
  end
  bots["Bots"] -. "prueban los tableros" .-> reglas
```

| Carpeta | Qué hay |
|---|---|
| [`game/`](game) | **El juego.** Sus reglas, una por una, están en [`game/README.md`](game/README.md) |
| [`content/`](content) | Cómo se escribe una buena pregunta, sus comprobaciones y las de mentira |
| [`mobile/`](mobile) | La app **.NET MAUI** que lleva el juego al teléfono, con sus pruebas |
| [`tools/release/`](tools/release) | Hacer una versión firmada, revisarla y ensayar su actualización |
| [`tools/brand/`](tools/brand) | Dibuja el icono, las imágenes de las tiendas y el tren de esta página, con el arte del juego |
| [`docs/`](docs) | [Cómo se publica](docs/PUBLICACION.md), [la privacidad](docs/PRIVACIDAD.md) y [cómo está hecha la app](docs/IMPLEMENTACION.md) |
| [`legacy/`](legacy) | Lo de antes: el servidor de la primera versión, en .NET 10, y los proyectos de 2019 y 2020 |

<details>
<summary><b>Los comandos para desarrollar</b></summary>

```bash
# Pruebas del juego (Node 22)
cd game && npm test

# La app en el emulador o en un teléfono conectado (.NET 10 SDK: https://dot.net)
cd mobile/src/BrainTrain.App && dotnet build -f net10.0-android -t:Run

# Pruebas de la app y de las herramientas de publicación
dotnet test mobile/tests/BrainTrain.App.Core.Tests
(cd tools/release && node --test)

# El servidor de la primera versión, con SQLite y contenido de ejemplo: http://localhost:5116
cd legacy/backend/src/BrainTrain.Api && dotnet run
dotnet test legacy/backend
node --test legacy/backend/tests/portal/order.test.js
```

</details>

## Colabora

- **¿Algo falla o un dato no cuadra?** [Abre un issue](https://github.com/sgermosen/pBrainTrain/issues/new) y cuéntalo. Si es un dato, con la fuente.
- **¿Quieres meterle mano?** Lee las reglas en [`game/README.md`](game/README.md), corre las pruebas y manda tu pull request. El código y sus comentarios van en inglés; lo que lee el jugador, en español. Lo que mandes entra con la misma licencia.
- **¿Tienes una pregunta buenísima?** En [`content/README.md`](content/README.md) está qué le pedimos a una.
- **¿Te gustó?** Déjale una estrella, que es el carbón de este tren.

## Licencia

[Apache 2.0](LICENSE). Usa el código como quieras: cámbialo, repártelo, véndelo. A cambio, **menciona a su autor**: conserva el archivo [NOTICE](NOTICE) en lo que publiques. Por ejemplo, así:

> Basado en [Chispas Mentales](https://github.com/sgermosen/pBrainTrain), de Starling Germosen.

La licencia no incluye el nombre «Chispas Mentales»: tu versión lleva el suyo. Lo que usamos de otros, con sus licencias, está en [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

## De dónde viene

Este repositorio nació en junio de 2018 como **pBrainTrain**, con Xamarin.Forms y .NET Core. Si llegaste buscando aquel proyecto, está en [`legacy/jmo/`](legacy/jmo). La primera versión en .NET MAUI tuvo duelos, ligas y siete minijuegos; sus pantallas están en la historia de git, hasta el commit `9813387`. En 2026 el juego se rehízo desde cero y se le puso su nombre.

## In English

**Chispas Mentales** ("Brain Sparks") is a trivia game in Spanish about a train that runs on what you know. The game is plain HTML, CSS and JavaScript, with no dependencies, no build step and no image or audio files; a .NET MAUI app carries it to the phone. Code, comments and tests are in English, so you can find your way around without speaking Spanish.

The game is on [Google Play](https://play.google.com/store/apps/details?id=com.sgrysoft.chispasmentales), in Spanish only for now. To try the code, run `node game/dev/serve.mjs` and open http://localhost:5180. It is Apache 2.0: do what you like with the code and keep the [NOTICE](NOTICE), which says who made it.

<div align="center">
<br>
<sub>Lo hace <a href="https://github.com/sgermosen">Starling Germosen</a> desde Santo Domingo, República Dominicana.</sub>
</div>
