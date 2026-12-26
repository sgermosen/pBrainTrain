# BrainTrain

Un juego de preguntas en español para toda la familia. Tu tren se mueve con lo que sabes: cada acierto engancha un vagón, y con el pedido completo llegas a la estación. Cada respuesta trae su porqué, y lo que fallas vuelve otro día, hasta que lo ganas. Se juega sin conexión.

```bash
node game/dev/serve.mjs     # y abre http://localhost:5180 (solo hace falta Node 22)
```

| Carpeta | Qué es |
|---|---|
| `game/` | **El juego**, en HTML, CSS y JavaScript sin dependencias. Sus reglas están en `game/README.md`, y a dónde va, en `game/PLAN.md`. |
| `content/` | Las 717 preguntas y sus comprobaciones. |
| `mobile/` | La app **.NET MAUI** que lleva el juego al teléfono, con sus pruebas. Todavía trae las pantallas de la primera versión. |
| `backend/` | La API de la primera versión, en **.NET 10**, y sus pruebas. El juego no la usa. |
| `docs/PUBLICACION.md` | Cómo publicarlo, paso a paso. |
| `docs/DINERO.md` | Cómo gana dinero el juego: está hecho y apagado. |
| `docs/PRIVACIDAD.md` | Borrador de la política de privacidad. |
| `docs/PRUEBA_CON_DIEZ_PERSONAS.md` | Cómo probarlo con gente que no lo conoce. |
| `docs/IMPLEMENTACION.md` | Cómo está hecha la primera versión: API, app y panel. |
| `docs/renders/`, `docs/store-assets/` | Imágenes de la primera versión. |
| `Jmo.*`, `jmo_flutapp/` | Los proyectos de 2018 a 2020 (Xamarin y .NET Core 3.1). Solo de referencia. |

## Arranque rápido

```bash
# Pruebas del juego (Node 22)
cd game && npm test

# App Android en el emulador (.NET 10 SDK: https://dot.net)
cd mobile/src/BrainTrain.App && dotnet build -f net10.0-android -t:Run

# Pruebas de la app, contra la API de verdad
cd mobile/tests/BrainTrain.App.Core.Tests && dotnet test

# API de la primera versión, con SQLite y contenido de ejemplo: http://localhost:5116
cd backend/src/BrainTrain.Api && dotnet run
cd backend && dotnet test
node --test backend/tests/portal/order.test.js   # página de pagos
```

## Con qué se paga

Hoy, con nada: no muestra anuncios ni vende. Más adelante se financiará con anuncios que el jugador decide ver y con compras opcionales. Los menores de 13 años jugarán sin unos ni otras.

## La primera versión

Sus pantallas siguen dentro de la app, en «Mi tren» → «Más juegos y mi cuenta», y solo en la versión de prueba. Tienen partidas por categoría, reto del día, siete minijuegos, bloques de enfoque con audio y respiración guiada, duelos por turnos, ligas semanales, misiones, logros, cuentas de invitado o con correo, tienda y portal de pagos con PayPal. Salen de la app antes de publicar el juego.
