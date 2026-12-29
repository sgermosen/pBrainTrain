# Chispas Mentales

Un juego de preguntas en español para toda la familia. Tu tren se mueve con lo que sabes: cada acierto engancha un vagón, y con el pedido completo llegas a la estación. Cada respuesta trae su porqué, y lo que fallas vuelve otro día, hasta que lo ganas. Se juega sin conexión.

```bash
node game/dev/serve.mjs     # y abre http://localhost:5180 (solo hace falta Node 22)
```

| Carpeta | Qué es |
|---|---|
| `game/` | **El juego**, en HTML, CSS y JavaScript sin dependencias. Sus reglas están en `game/README.md`. |
| `content/` | Las 783 preguntas y sus comprobaciones. |
| `mobile/` | La app **.NET MAUI** que lleva el juego al teléfono, con sus pruebas. |
| `tools/release/` | Hacer una versión firmada, revisarla y ensayar su actualización. |
| `tools/brand/` | El icono, la pantalla de arranque y las imágenes de las tiendas. |
| `docs/PUBLICACION.md` | Cómo publicarlo, paso a paso. |
| `docs/PRIVACIDAD.md` | La política de privacidad: dónde está y cuándo se cambia. |
| `docs/IMPLEMENTACION.md` | Cómo está hecho por dentro: la app y la API de la primera versión. |
| `docs/store-assets/` | Las imágenes para Google Play. |
| `docs/renders/` | Imágenes de la primera versión. |
| `legacy/` | El servidor de la primera versión, en **.NET 10**, con sus pruebas (`legacy/backend/`) y los guiones que hacían sus imágenes. El juego no lo usa. |
| `legacy/yes-or-no/` | **Dos juegos que se burlan de ti si fallas**, guardados para después: sus maquetas, que se abren con doble clic, las ideas escritas y el código de 2019. |
| `legacy/jmo/` | Los proyectos de 2019 y 2020 (Xamarin.Forms y .NET Core 3.1). Solo de referencia. |

«BrainTrain» fue el primer nombre del juego: queda en el repositorio y en el código, no en lo que ve el jugador.

## Arranque rápido

```bash
# Pruebas del juego (Node 22)
cd game && npm test

# La app en el emulador o en un teléfono conectado (.NET 10 SDK: https://dot.net)
cd mobile/src/BrainTrain.App && dotnet build -f net10.0-android -t:Run

# Pruebas de la app y de las herramientas de publicación
dotnet test mobile/tests/BrainTrain.App.Core.Tests
(cd tools/release && node --test)

# API de la primera versión, con SQLite y contenido de ejemplo: http://localhost:5116
cd legacy/backend/src/BrainTrain.Api && dotnet run
dotnet test legacy/backend
node --test legacy/backend/tests/portal/order.test.js   # página de pagos
```

## Con qué se paga

Con fondos personales de su creador: no muestra anuncios ni vende nada.

## La primera versión

Tenía partidas por categoría, reto del día, siete minijuegos, bloques de enfoque con audio y respiración guiada, duelos por turnos, ligas semanales, misiones, logros, cuentas de invitado o con correo, tienda y portal de pagos con PayPal. Su API sigue en `legacy/backend/`; sus pantallas salieron de la app y están en la historia de git, hasta el commit `9813387`.

## Ideas guardadas

Para después de **mayo de 2027**, dos juegos que se burlan de ti si fallas: «¿Sí o no?», de datos, y «Piénsalo bien», de lógica y sentido común. Los dos tienen una maqueta que ya se puede jugar. Qué está decidido, qué falta y por dónde empezar: [`legacy/yes-or-no/README.md`](legacy/yes-or-no/README.md).
