# Cómo está hecho

> **Chispas Mentales** es un juego HTML5 (`game/`) dentro de una app .NET MAUI (`mobile/`). Se juega sin conexión y no habla
> con ningún servidor.
> La API de la primera versión (`legacy/backend/`, .NET 10) sigue en el repositorio con sus pruebas, pero la app no la usa.
> La sección 3 es suya.

---

## 1. Las piezas

| Pieza | Tecnología | Dónde |
|---|---|---|
| El juego | HTML, CSS y JavaScript, sin dependencias | `game/` |
| Las preguntas | JSON, en un repositorio privado. Aquí están cómo se escriben, sus comprobaciones y unas de mentira | `content/` |
| La app | .NET MAUI (Android; iOS se compila en una Mac) | `mobile/src/BrainTrain.App` |
| Lo de la app que se prueba sin teléfono | net10.0 | `mobile/src/BrainTrain.App.Core` |
| Hacer y ensayar una versión | Node 22 y JDK 17 | `tools/release` |
| El icono y las imágenes de las tiendas | Node 22 y un navegador | `tools/brand` |
| La API de la primera versión | ASP.NET Core 10 y EF Core 10 (SQLite o PostgreSQL) | `legacy/backend/` |

«BrainTrain» es el nombre del repositorio y de los proyectos de C#. También está en las claves con las que la página guarda el
progreso, y ahí **no se cambia**: quien ya juega lo perdería. El jugador no lo ve en ninguna parte.

Los proyectos antiguos (Xamarin y netcoreapp3.1) quedan como referencia histórica en `legacy/jmo/`.

---

## 2. Quién hace qué

- **El juego** tiene las reglas, las preguntas y todo lo que se ve. Funciona igual en un navegador.
- **La app** le da lo que una página sola no tiene: guarda el progreso en el teléfono, vibra, comparte, atiende el botón de
  atrás y, cuando se enciendan, trae los anuncios y las compras.
- **La API** es de la primera versión: ahí el servidor decide las respuestas, los puntos, las vidas y las compras, y quien la
  llama solo presenta.

---

## 3. Backend

### 3.1 Modelo de dominio

- **User** — una sola fila contiene todo el estado "caliente" del jugador (vidas,
  XP, nivel, monedas, racha, contadores agregados). El perfil completo se
  resuelve con **una lectura por clave primaria**: decisión clave para escalar.
- **Category / Question / Choice** — contenido del juego (161 preguntas seed en
  6 categorías, con `explanation` didáctica y `funFact`). Una partida o un
  duelo guardan los ids de sus preguntas y se corrigen por los ids de las opciones,
  así que **un id nunca cambia de significado**: al corregir textos en el panel se
  edita la misma fila, con las mismas opciones; al añadir o quitar una opción, o
  cambiar la correcta, se crea otra pregunta que toma su lugar (`ReplacedById`;
  regla pura en `QuestionEditRules`) y la anterior queda desactivada, solo para las
  partidas que ya la tenían.
- **GameSession** — una fila por partida; las preguntas servidas van como CSV en
  la misma fila (sin tabla detalle → menos IO).
- **UserCategoryStat** — agregado por usuario+categoría. Evita guardar cada
  respuesta individual (a 1M de usuarios sería una tabla de miles de millones de filas).
- **Achievement / UserAchievement** — catálogo de 26 logros + desbloqueos.
- **DailyChallengeEntry** — PK compuesta (usuario, fecha): imposible repetir el reto.
- **PurchaseReceipt** — índice único (plataforma, transactionId): anti-replay. `IsTest` marca las
  compras con dinero de mentira (sandbox o probadores de las tiendas): no son ventas.
- **RefreshToken** — solo hash SHA-256, rotación en cada refresh.
- **DeviceToken** — tokens push de FCM (Android) y APNs (iOS).

### 3.2 Endpoints (v1)

| Método | Ruta | Auth | Notas |
|---|---|---|---|
| POST | `/api/v1/auth/guest` | — | Cuenta invitada por deviceId (entrada sin fricción); tope diario de cuentas nuevas por dirección |
| POST | `/api/v1/auth/register` / `login` / `refresh` | — | Rate limit estricto (15/min por dirección) y espera tras 10 contraseñas malas |
| POST | `/api/v1/auth/upgrade` | ✔ | Invitado → cuenta completa conservando progreso |
| GET/PATCH | `/api/v1/me` | ✔ | Perfil + edición validada (avatares locales) |
| GET | `/api/v1/me/lives` | ✔ | Vidas con regeneración perezosa |
| GET | `/api/v1/me/achievements` | ✔ | Con progreso hacia cada logro |
| POST | `/api/v1/me/devices` | ✔ | Registro de token push (se guardan los 10 usados más recientemente) |
| GET | `/api/v1/categories` | — | OutputCache 5 min |
| POST | `/api/v1/game/start` | ✔ | Quick/Category consumen 1 vida; Daily no |
| POST | `/api/v1/game/{id}/submit` | ✔ | Corrección server-side, XP, logros, racha |
| GET | `/api/v1/daily` | ✔ | Estado del reto del día |
| GET | `/api/v1/leaderboard/weekly` | opcional | Top 50 + mi posición |
| GET | `/api/v1/store/catalog` | — | OutputCache 5 min (incluye productos Premium) |
| POST | `/api/v1/store/purchase` | ✔ | Verificación de recibo + anti-replay (20/min por dirección, junto con las órdenes y los cobros de PayPal) |
| POST | `/api/v1/store/notifications/google` / `apple` | secreto de la URL / firma de Apple | Reembolsos de las tiendas: retiran lo acreditado o anulan lo que aún no se canjeó |
| POST | `/api/v1/store/refill-with-coins` | ✔ | Economía blanda: monedas → vidas |
| POST | `/api/v1/ads/reward-life` | ✔ | Rewarded ad → +1 vida (tope 5/día) |
| GET | `/api/v1/minigames` | — | Catálogo de minijuegos (OutputCache) |
| POST | `/api/v1/minigames/submit` | ✔ | XP con topes por sesión y por día (anti-farmeo) |
| POST | `/api/v1/focus/complete` | ✔ | Sesión de enfoque: XP simbólico (10, tope 30/día), cuenta racha |
| GET | `/api/v1/practice/pack` | ✔ | Pack de práctica offline CON respuestas (no da XP → feedback instantáneo seguro) |
| GET | `/api/v1/paypal/config` | — | Config pública del portal (client-id) |
| POST | `/api/v1/duels` (`/join`, `/random`, `/mine`) | ✔ | Duelos 1v1: mismas preguntas, código de 6 letras (sale en `/mine` cuando el retador ya jugó) o rival al azar; +20 XP al ganador |
| GET/POST | `/api/v1/quests` / `{code}/claim` | ✔ | 3 misiones diarias deterministas con cofres (contadores en la fila del usuario) |
| GET/POST | `/api/v1/avatars` / `buy` | ✔ | Tienda de avatares premium con monedas (cosméticos, no pay-to-win) |
| GET | `/api/v1/me/skills` | ✔ | Radar de precisión por categoría (perfil cerebral) |
| GET/POST/PUT/DELETE | `/api/admin/*` | X-Admin-Key | Métricas + CRUD de preguntas (panel en `/admin`) |
| POST | `/api/v1/paypal/create-order` | ✔ | Crea orden PayPal server-side |
| POST | `/api/v1/paypal/capture` | ✔ | Valida monto/usuario, cobra la orden y acredita |
| POST | `/api/v1/paypal/webhook` | firma de PayPal | Avisos de PayPal: acredita el cobro que quedó sin acreditar y retira lo reembolsado o negado |
| GET | `/portal` | — | Portal web de pagos (PayPal JS SDK). Se entra con la contraseña o con un código de la app (`/api/v1/auth/portal-code`, `portal-login`) |
| GET | `/health` | — | Health check para monitoreo |

Errores uniformes como `ProblemDetails` (`title` = código estable, `detail` = mensaje humano).
`try_again` (409 con `Retry-After`) es el de cualquier operación que no se pudo guardar, porque otra
petición cambió lo mismo a la vez o porque falló la base: se puede repetir tal cual.
`bad_request` (400) es el de una petición que no se pudo leer: sin cuerpo, mal formada o con un valor que
no existe. Los enums viajan por su nombre, nunca por su número, y uno obligatorio que falte no se adivina.

### 3.3 Reglas de gamificación (fórmulas)

- **Niveles:** XP acumulado para nivel *n* = `50·n·(n−1)` → 100, 300, 600, 1000…
  (progreso rápido al inicio, aspiracional después).
- **XP por respuesta:** `10 × dificultad (1–5)`. Bonus: partida perfecta +25 XP
  +5 🪙; reto diario +50 XP +10 🪙; subir de nivel +20 🪙 por nivel, venga de donde
  venga el XP (partidas, entrenamiento, enfoque, misiones, logros o duelos). Todo
  premio pasa por `RewardService` (reglas puras en `RewardRules`): suma, sube de
  nivel y desbloquea en cadena los logros que se completen.
- **Día del juego:** cambia para todos a medianoche de Santo Domingo
  (`Game:DayOffsetHours`, −4 h respecto a UTC) y lo decide solo `GameClock`. Por él
  se rigen la racha, las misiones, los topes diarios, el reto y la semana de la liga.
- **Vidas (combustible):** máx. 5, regeneración perezosa 1 cada 30 min
  (calculada al leer, sin cron). Las compradas pueden superar el máximo (no caducan,
  pero por encima del tope no regeneran). Recarga con 100 monedas ganadas jugando.
- **Racha:** crece al completar actividad en días del juego consecutivos; el reto
  diario no gasta vidas precisamente para que la racha siempre sea alcanzable.
- **Dificultad adaptativa:** el selector de preguntas centra la dificultad según
  la precisión histórica del jugador (empieza fácil; sube al 88%+ de acierto).
  Muestreo ponderado gaussiano — variedad garantizada.
- **Reto diario determinista:** mismas 7 preguntas para todo el mundo cada día
  (semilla = fecha), rejugable socialmente ("¿cuánto sacaste hoy?"). Cuenta para el
  día en que se sirvió, aunque se termine pasada la medianoche.
- **Liga semanal:** `WeeklyXp` con reinicio perezoso al cambiar de semana (el lunes a
  medianoche de Santo Domingo); sin jobs nocturnos.
- **Premium (no pay-to-win):** `PremiumUntilUtc` en la fila del usuario. Beneficios
  de *conveniencia*: sin anuncios, 8 vidas máx. y regeneración cada 20 min. Cero
  multiplicadores de XP: el leaderboard sigue siendo justo. Se otorga por días
  (`StoreProduct.PremiumDays`) desde Play/App Store/PayPal; compras sucesivas
  extienden el vencimiento.
- **Anuncios recompensados:** ver un anuncio da +1 vida, máximo 5/día
  (contador `AdRewardsToday` con reinicio perezoso por fecha). Los Premium no ven
  anuncios (`ShowAds=false` en el perfil).
- **Minijuegos de entrenamiento** (estilo Lumosity/Peak/2048/Math Master/sopa de
  letras): el cliente juega, el servidor acredita `XP = score × factor` con tope
  por sesión y **tope diario de 300 XP** (`MinigameXpToday`), duración mínima y
  puntaje máximo por juego (anti-bots). Entrenar también cuenta para la racha.
- **Ligas por divisiones** (Bronce→Plata→Oro→Diamante→Leyenda): al cerrar cada
  semana (evaluación perezosa, sin jobs) subes si tu XP semanal superó el umbral
  del tier (150/300/500/800) y bajas si no llegaste al mínimo. Metas claras tipo
  "gana 300 XP esta semana para subir a Oro".
- **Misiones diarias con cofres**: 3 por día, deterministas por usuario+fecha
  (de un pool de 6: partidas, perfectas, aciertos, minijuegos, reto diario,
  enfoque). Progreso desde contadores diarios en la fila del usuario; recompensa
  al reclamar (monedas + XP). Cero tablas nuevas.
- **Duelos 1v1 asíncronos**: mismas 7 preguntas para ambos, por código
  compartible o emparejamiento aleatorio (pool de duelos públicos). Cuestan 1
  vida, +20 XP al ganador. La partida reutiliza el flujo del quiz. **El retador
  juega primero**: hasta que envía su partida nadie puede entrar, ni por código ni
  al azar, y ni él ve el código. Si otra cuenta pudiera entrar y enviar antes,
  recibiría las respuestas correctas y se las podría pasar. Por lo mismo, de los
  duelos entre los mismos dos jugadores solo suma a la liga el primero del día,
  según la hora a la que entra el rival: desde el segundo, lo que gana el rival y
  el premio son XP para el nivel.
- **Test inicial de calibración**: 10 preguntas variadas, gratis y una sola vez
  (empezarlo de nuevo devuelve el que quedó abierto); siembra `UserCategoryStat`
  (dificultad adaptativa afinada desde el minuto 1) y alimenta el radar de
  habilidades del perfil.
- **Avatares premium**: 6 comprables con monedas — el destino cosmético de la
  economía blanda.
- **Push FCM** (opcional): `FcmPushSender` implementa HTTP v1 completo (OAuth de
  service account); `StreakReminderService` avisa una vez al día a quien tiene
  la racha en riesgo. Deshabilitado salvo configuración explícita.
- **Práctica offline**: `GET /practice/pack` entrega preguntas CON respuesta y
  explicación de las últimas 50 partidas terminadas del jugador (no otorga XP, así que
  exponerlas es seguro), para poder practicar sin internet.
- **Preguntas con imagen**: `Question.ImagePath` + imágenes de percepción
  generadas por código (`legacy/tools/generate_image_questions.py`: conteo de formas y
  "tono distinto", con la respuesta conocida por construcción) servidas desde wwwroot.

### 3.4 Seguridad

- JWT HS256 (60 min) + refresh tokens rotados (60 días), almacenados **solo como hash**.
- La clave JWT de producción **no existe en el repositorio**: fuera de `Development` la
  API se niega a arrancar sin `Jwt__Key` (variable de entorno), y también si es la de
  desarrollo, que está en el código. Por lo mismo, el token de ejemplo de la guía no
  enciende los avisos de Google Play (`RtdnTokenPolicy`), ni la clave de ejemplo el panel.
- Contraseñas con `PasswordHasher` (PBKDF2) de ASP.NET Identity.
- Anti-trampas: las respuestas correctas **nunca** viajan al cliente antes del
  submit; solo cuentan respuestas de preguntas servidas en esa sesión; sesiones
  expiran (60 min) y tienen edad mínima (4 s); anti-replay de partidas y de recibos.
- Límites (`RateLimiting:*`): cada jugador, 120 peticiones por minuto. Como una cuenta de
  invitado es gratis, además cada dirección (en IPv6, su /64) tiene los suyos: 1200 por
  minuto, 15 de credenciales, 20 de compras y órdenes, y 200 cuentas nuevas al día. Una
  cuenta con 10 contraseñas malas espera 15 minutos (`AccountLimits`). Se cuentan en la
  memoria del proceso: reiniciar la API los pone a cero.
- Verificación de compras en servidor (`IPurchaseVerifier`). El dinero de mentira (sandbox
  de PayPal y del App Store, probadores de Google Play, recibos de prueba) se acredita
  siempre en desarrollo y, fuera de él, solo a los jugadores de `Store:TestPlayerIds`
  (`TestPlayers`); a los demás, 403 `test_purchase`. Los recibos de prueba piden además
  `Store:AllowTestReceipts=true` (nunca en producción).
- Sin subida de contenido de usuario (avatares = catálogo local): superficie
  mínima y apto para niños.

### 3.5 Rendimiento para 1M de usuarios en VPS 2c/4GB

Presupuesto de recursos: con 1M de usuarios registrados y ~2–5% activos/día
(20–50k DAU, pico ~100 req/s), el diseño mantiene el p95 bajo:

1. **Catálogo de preguntas 100% en RAM** (`QuestionCatalog`, refresco 15 min):
   servir preguntas y corregir partidas **no toca la base de datos** para el contenido.
   Tiene todas por id, también las desactivadas (una partida abierta se corrige como
   se sirvió); para partidas nuevas solo se eligen las activas de categorías activas.
2. **Una fila por usuario** para el estado del juego → perfil/vidas = 1 SELECT por PK.
3. **Agregados, no eventos**: contadores en `User` y `UserCategoryStat` en vez de
   una tabla de respuestas individuales.
4. **`AddDbContextPool`** (reutiliza contextos), **`AsNoTracking`** en todas las lecturas.
5. **OutputCache** en contenido público; **compresión Brotli/Gzip** (~80% menos bytes).
6. **JSON source generators** (sin reflexión en serialización).
7. **Índices cubrientes**: `(WeekStartUtc, WeeklyXp DESC)` para leaderboard;
   `(CategoryId, IsActive, Difficulty)` para selección; `(StartedAtUtc, UserId)` para las
   partidas y los jugadores del día en el panel; únicos para email/device/tx.
8. **Workstation GC** (`ServerGarbageCollection=false`): ~150–250 MB estables de RAM
   para la API, dejando 3+ GB a PostgreSQL y SO.
9. **Rate limiting** como amortiguador de picos y abuso.
10. Todo el trabajo periódico es **perezoso** (vidas, semanas): cero cron jobs, cero
    barridos nocturnos sobre tablas de millones de filas.

### 3.6 Contenido seed

`legacy/backend/src/BrainTrain.Api/Data/Seed/questions.es.json` (161 preguntas es-LA,
6 categorías, dificultad 1–5, cada una con explicación didáctica) y
`achievements.es.json` (26 logros bronze→diamond). Se cargan automáticamente al
primer arranque con base vacía (`Database:SeedOnStartup`).

### 3.7 Configuración

Todo en `appsettings.json` (sin secretos) sobrescribible por variables de entorno:
`Database:Provider` (`sqlite`|`postgres`), `ConnectionStrings__Postgres`,
`Jwt__Key`, `Game:*` (todas las reglas del juego son ajustables sin recompilar),
`Store:Products` (catálogo IAP), `Store:TestPlayerIds` (quién puede comprar con dinero
de mentira), `RateLimiting:*`.

### 3.8 Escribir la fila del jugador (`Users`)

Casi todo cambia esa fila, y un jugador puede mandar dos peticiones a la vez. Para que
una no borre lo que guardó la otra:

- `User.Version` es un token de concurrencia: sube en cada guardado, y guardar sobre una
  fila que ya cambió falla. `ExecuteUpdate` no lo sabe: ahí hay que subirla a mano.
- Toda operación que escribe `Users` va dentro de `ConcurrencyRetry.RunAsync`, que la
  repite entera desde su primera lectura (5 intentos). Por eso **lee primero la fila del
  jugador**, y deja fuera las llamadas de red (tiendas, PayPal).
- Lo que ni así se pueda guardar responde `try_again`.

---

## 4. La app (.NET MAUI)

La app abre directo en el juego y no tiene otra pantalla. La carpeta `game/` entra en el paquete tal cual, sin `dev/` ni
`test/` (`MauiAsset` en `BrainTrain.App.csproj`): no se copia nada a mano.

### 4.1 El juego dentro de la app

- **Una sola página, siempre viva** (`Host/GamePage`). Si Android mata el proceso que la dibuja, la app la vuelve a construir.
  Si muere varias veces seguidas, un aviso le deja al jugador el botón de volver a abrirla.
- **La conversación** es JSON en los dos sentidos; el contrato está arriba de `game/js/host.js`. Del lado de la app vive en
  `BrainTrain.App.Core/Host`, sin MAUI y con pruebas: `PageMessage`, `HostMessage` y `GameBridge`.
- **El progreso** es del teléfono: `files/progress/progress.json` y su copia anterior (`ProgressFiles`, `ProgressKeeper`). La
  página cuenta sus guardados (`saves`), y la app nunca pone una copia con menos encima de una con más. Una página que borre el
  progreso tiene que seguir la cuenta, no volver a cero.
- **La copia de seguridad de Android** se lleva solo esa carpeta. Con ella, un teléfono nuevo recupera el progreso.
- **La copia del jugador** (en «Mi tren») es un archivo que guarda y trae él, con las pantallas de archivos de Android
  (`ACTION_CREATE_DOCUMENT`, `ACTION_OPEN_DOCUMENT`): la app solo ve ese archivo y no pide ningún permiso. La app no mira lo que
  trae; la página decide si es una copia, y le pone una cuenta de guardados más alta que la que había.
- **La página no sale de sus archivos**: la política de contenido de `game/index.html` y, en Android, `GameWebViewHandler`.
- **Motor web mínimo**: `WebEngine.Oldest`. Con uno más viejo, un aviso lleva a la tienda a actualizar el que usa ese teléfono:
  Android System WebView o, de Android 7 a 9, Chrome.
- En Debug, la página se inspecciona desde Chrome (`chrome://inspect`).

### 4.2 Lo que no puede cambiar

Una actualización tiene que encontrar lo que dejó la versión de antes. Por eso son para siempre:

| Qué | Si cambia | Quién lo vigila |
|---|---|---|
| El identificador, `com.sgrysoft.chispasmentales` | Es otra app: no actualiza a la que está puesta ni encuentra su progreso | `BtCheckManifest`, en el csproj |
| La llave de la firma | Android rechaza la actualización | `tools/release` |
| El nombre de la actividad, `com.sgrysoft.chispasmentales.MainActivity` | El icono desaparece de la pantalla de inicio | `BtCheckManifest` |
| `files/progress/` y sus nombres | El jugador empieza de cero | `ForeverTests` |
| La dirección de la página (`https://0.0.0.1`) | Se pierde la copia que guarda la vista web | `ForeverTests` |

### 4.3 Un APK para probar

Las versiones que se le dan a alguien salen de `tools/release` (PUBLICACION.md §2.3). Para mirar un cambio en el teléfono, este
se copia y se instala solo (Debug, con todo adentro). Desde la raíz:

```bash
dotnet build mobile/src/BrainTrain.App/BrainTrain.App.csproj -f net10.0-android -c Debug \
  -p:EmbedAssembliesIntoApk=true \
  -p:AndroidIncludeDebugSymbols=false \
  -p:AndroidEnableMarshalMethods=false
# Resultado: mobile/src/BrainTrain.App/bin/Debug/net10.0-android/com.sgrysoft.chispasmentales-Signed.apk
```

Lo firma la llave de prueba de esta computadora: no se instala encima de la app de verdad ni la app de verdad encima de él. Hay
que desinstalar una para poner la otra, y al desinstalar se pierde lo jugado.

- `EmbedAssembliesIntoApk` mete .NET y la app en el paquete. Sin él, Debug los copia aparte al teléfono que está conectado y el
  APK solo no abre.
- `AndroidIncludeDebugSymbols=false` hace que las librerías entren comprimidas en un solo archivo. Con símbolos va cada una por
  su lado y empaquetar tarda mucho más.
- **Nunca `AndroidUseAssemblyStore=true` con los símbolos de depuración.** Las librerías quedan sin comprimir y fuera de sitio
  en la memoria; .NET 10.0.2 no encuentra entonces ningún `catch` ni `finally`, ningún `lock` se suelta y la app se queda para
  siempre en la pantalla morada, sin un error.

---

## 5. Pruebas (cómo ejecutarlas)

```bash
# El juego y la página de pagos del portal (Node 22, sin instalar nada)
cd game && npm test
node --test legacy/backend/tests/portal/order.test.js

# La app: la conversación con la página, el progreso, el dinero y lo que no puede cambiar
dotnet test mobile/tests/BrainTrain.App.Core.Tests

# Las herramientas de publicación
(cd tools/release && node --test)

# La API: progresión, selección de preguntas y flujo HTTP completo (auth, partidas, vidas, tienda, reto diario, liga,
# duelos, premium, minijuegos con topes), con PayPal, Google Play, el App Store y AdMob simulados
dotnet test legacy/backend
```

Las pruebas de la API usan SQLite temporal con el seed completo, así que cada corrida ejercita también la carga del contenido.
Con la variable `BT_TEST_POSTGRES` usan PostgreSQL y prueban las migraciones: CI corre las dos.

## 6. Correr todo en local

```bash
# El juego: http://localhost:5180
node game/dev/serve.mjs

# La app, en el emulador o en un teléfono conectado
cd mobile/src/BrainTrain.App
dotnet build -f net10.0-android -t:Run

# La API (puerto 5116, entorno Development: SQLite + seed automático)
cd legacy/backend/src/BrainTrain.Api && dotnet run
curl http://localhost:5116/health
curl -X POST http://localhost:5116/api/v1/auth/guest \
  -H 'Content-Type: application/json' -d '{"deviceId":"mi-dispositivo-12345"}'
```

Las migraciones son de PostgreSQL. La base local (SQLite) nace con el esquema del modelo y no se actualiza: tras un cambio de
esquema se borra `braintrain-dev.db` y se vuelve a arrancar.

## 7. Lo que falta y lo que sigue

1. **Los anuncios del juego** están hechos y apagados. Las compras van encendidas en la versión de las tiendas: PUBLICACION.md §6.
2. **iOS**: el código está, pero hay que compilarlo y probarlo en una Mac.
3. **Desafíos nuevos.** Los juegos de la primera versión (memoria, secuencias, diferencias, 2048, cálculo, sopa de letras y la
   guía del cubo) y su sección Enfoque salieron de la app. Con sus motores, sus pruebas y los guiones que hacían sus sonidos y
   sus escenas, están en la historia de git hasta el commit `9813387`, por si alguno vuelve como estación del tren.
4. **La API**, si algún día hace falta: las credenciales de las tiendas (PUBLICACION.md §4), las de PayPal (§7.3) y las de los
   avisos (§8.1).
