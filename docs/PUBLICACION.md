# Guía de publicación paso a paso

> Cómo llevar el juego a Google Play y al App Store, y cómo montar el servidor el día que haga falta. Cada paso trae sus
> comandos exactos.
>
> **Lo primero que se publica es el juego, y no necesita servidor**: se juega, se guarda y vuelve a preguntar dentro del
> teléfono. Las secciones 1, 4, 7, 8.1 y 8.2 son de las pantallas de la primera versión (cuenta, duelos, tienda y
> PayPal), que salen de la app antes de publicar. Se quedan aquí porque el servidor vuelve más adelante: el orden está
> en `game/PLAN.md`.

---

## 0. Checklist rápido

### Para publicar el juego

- [ ] **El nombre definitivo**, revisado por un abogado antes de crear las fichas: el identificador del paquete no se puede cambiar después
- [ ] Fuera de la app las pantallas de la primera versión, y fuera `<meta name="demo">` de `game/index.html`
- [ ] Política de privacidad publicada en una página con dirección propia (el borrador es `docs/PRIVACIDAD.md`)
- [ ] Keystore de Android creado y respaldado (sección 2.2)
- [ ] Cuenta de Google Play ($25 una vez) o de Apple ($99 al año)
- [ ] App compilada con `-p:PrivacyUrl=https://…` y `-p:WebStoreLink=false` (secciones 2.3 y 3.3)
- [ ] Icono, gráfico destacado y capturas del juego nuevo (sección 5)
- [ ] Ficha llena (sección 2.4 o 3.4), con «Contiene anuncios»: **No**
- [ ] Prueba cerrada: 12 personas durante 14 días seguidos, si tu cuenta de Google es personal y se creó después del 13 de noviembre de 2023 (sección 2.7)

### Para encender los anuncios y las compras del juego

- [ ] Todo `docs/DINERO.md`, en orden, y la sección 6

### Para montar el servidor

- [ ] VPS con Ubuntu 24.04 y un dominio que apunte a él (por ejemplo, `api.tudominio.com`)
- [ ] PostgreSQL instalado y ajustado (sección 1.3)
- [ ] `Jwt__Key` generada, y todos los secretos en `/etc/braintrain/braintrain.env` (sección 1.5; nunca en git)
- [ ] API publicada con systemd, nginx y HTTPS (secciones 1.4 a 1.6)
- [ ] `Store:AllowTestReceipts=false` en producción (es el valor por defecto)
- [ ] `Store__TestPlayerIds` solo con los jugadores de prueba, y sin ellos al terminar (sección 4.1)
- [ ] App compilada con `-p:ApiBaseUrl` y la dirección de producción (secciones 2.3 y 3.3)
- [ ] Credenciales de Google Play y del App Store en el servidor, con sus avisos de reembolso (sección 4)
- [ ] PayPal: app creada en developer.paypal.com con su webhook, y `PayPal__ClientId`, `PayPal__Secret` y `PayPal__WebhookId` en el servidor (sección 7)
- [ ] Portal de pagos accesible en `https://api.tudominio.com/portal`

---

## 1. Servidor (VPS 2 cores / 4 GB)

### 1.1 Preparación del sistema

```bash
# Como root en Ubuntu 24.04
adduser braintrain --disabled-password
apt update && apt upgrade -y
apt install -y nginx postgresql postgresql-contrib ufw

# Firewall: solo SSH y web
ufw allow OpenSSH && ufw allow 'Nginx Full' && ufw enable
```

### 1.2 Instalar el runtime de .NET 10

```bash
curl -sSL https://dot.net/v1/dotnet-install.sh | bash /dev/stdin \
  --channel 10.0 --runtime aspnetcore --install-dir /usr/share/dotnet
ln -s /usr/share/dotnet/dotnet /usr/bin/dotnet
```

### 1.3 PostgreSQL: crear base y ajustar para 4 GB de RAM

```bash
sudo -u postgres psql <<'SQL'
CREATE USER braintrain WITH PASSWORD 'CAMBIA-ESTA-CONTRASEÑA';
CREATE DATABASE braintrain OWNER braintrain;
SQL
```

Edita `/etc/postgresql/16/main/postgresql.conf` (valores para 4 GB compartidos
con la API — deja ~2.5 GB a PostgreSQL):

```conf
shared_buffers = 768MB          # ~25% de la RAM disponible para PG
effective_cache_size = 2GB
work_mem = 8MB
maintenance_work_mem = 128MB
max_connections = 60            # la API usa pooling; no necesitas más
wal_compression = on
random_page_cost = 1.1          # SSD
```

```bash
systemctl restart postgresql
```

> Con este diseño (1 fila por usuario, agregados, catálogo en RAM) una tabla de
> 1M de usuarios ocupa ~300–500 MB con índices: cabe cómodamente en cache.

### 1.4 Publicar la API

En tu máquina de desarrollo (o CI):

```bash
cd backend/src/BrainTrain.Api
dotnet publish -c Release -o publish
rsync -av publish/ braintrain@TU-SERVIDOR:/home/braintrain/api/
```

### 1.5 Secretos, variables de entorno y systemd

Genera la clave JWT (una sola vez, guárdala en un gestor de contraseñas):

```bash
openssl rand -base64 48
```

Los secretos van en un archivo aparte, fuera del repositorio y con permisos 600, porque la unidad de
systemd la puede leer cualquier usuario del servidor:

```bash
install -d -m 700 /etc/braintrain
install -m 600 /dev/null /etc/braintrain/braintrain.env
nano /etc/braintrain/braintrain.env
```

```ini
# Sin comentarios al final de una línea. Lo que lleve \ o comillas (JSON, PEM) va entre comillas simples.
ConnectionStrings__Postgres=Host=localhost;Database=braintrain;Username=braintrain;Password=CAMBIA-ESTA-CONTRASEÑA;Maximum Pool Size=40
Jwt__Key=PEGA-AQUI-LA-CLAVE-GENERADA
```

Las demás secciones añaden ahí sus líneas; después de cada cambio, `systemctl restart braintrain`.

Crea `/etc/systemd/system/braintrain.service`:

```ini
[Unit]
Description=BrainTrain API
After=network.target postgresql.service

[Service]
WorkingDirectory=/home/braintrain/api
ExecStart=/usr/bin/dotnet /home/braintrain/api/BrainTrain.Api.dll
Restart=always
RestartSec=5
User=braintrain
Environment=ASPNETCORE_ENVIRONMENT=Production
Environment=ASPNETCORE_URLS=http://127.0.0.1:5000
Environment=Database__Provider=postgres
EnvironmentFile=/etc/braintrain/braintrain.env
# Límite de memoria de seguridad para el proceso de la API
MemoryMax=1200M

[Install]
WantedBy=multi-user.target
```

```bash
systemctl daemon-reload
systemctl enable --now braintrain
curl http://127.0.0.1:5000/health   # → Healthy (aplica migraciones y seed solo)
```

### 1.6 nginx + HTTPS (certbot)

`/etc/nginx/sites-available/braintrain`:

```nginx
# Corta las avalanchas de una sola dirección antes de que lleguen a la API.
limit_req_zone $binary_remote_addr zone=braintrain:10m rate=50r/s;

server {
    server_name api.tudominio.com;

    proxy_http_version 1.1;
    proxy_set_header Host $host;
    proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
    proxy_set_header X-Forwarded-Proto $scheme;

    location / {
        limit_req zone=braintrain burst=300 nodelay;
        limit_req_status 429;
        proxy_pass http://127.0.0.1:5000;
    }

    # Los avisos de AdMob llegan todos desde unas pocas direcciones de Google.
    location = /api/v1/ads/ssv {
        proxy_pass http://127.0.0.1:5000;
    }
}
```

```bash
ln -s /etc/nginx/sites-available/braintrain /etc/nginx/sites-enabled/
nginx -t && systemctl reload nginx
apt install -y certbot python3-certbot-nginx
certbot --nginx -d api.tudominio.com     # HTTPS automático + renovación
```

Los límites finos los pone la API, por jugador y por dirección (IMPLEMENTACION.md §3.4). Si un
colegio o un evento entero sale a internet por una sola dirección, súbelos mientras dure en
`/etc/braintrain/braintrain.env` (entre paréntesis, los de siempre):

```ini
# Peticiones por minuto de una dirección (1200)
RateLimiting__AddressPerMinute=5000
# Entradas y cuentas nuevas por minuto (15), y cuentas nuevas al día (200)
RateLimiting__AuthPerMinute=100
RateLimiting__NewAccountsPerDay=1000
```

> Con Cloudflare u otro proxy delante de nginx, todos los jugadores llegarían desde las direcciones
> de ese proxy y se repartirían los límites de una sola. En ese caso, dile a nginx de quién es cada
> petición: `set_real_ip_from` con los rangos del proxy y `real_ip_header CF-Connecting-IP`.

### 1.7 Respaldos y monitoreo

```bash
# Respaldo diario 03:00 (crontab -e como braintrain)
0 3 * * * pg_dump -Fc braintrain > /home/braintrain/backups/braintrain-$(date +\%F).dump && find /home/braintrain/backups -mtime +14 -delete

# Logs y estado
journalctl -u braintrain -f
# Monitoreo externo gratuito: apunta UptimeRobot/BetterStack a https://api.tudominio.com/health
```

### 1.8 Actualizaciones

```bash
dotnet publish -c Release -o publish && rsync -av publish/ braintrain@SERVIDOR:/home/braintrain/api/
ssh braintrain@SERVIDOR 'sudo systemctl restart braintrain'
# Las migraciones EF Core se aplican solas al arrancar (Database:AutoMigrate=true)
```

---

## 2. Google Play (Android)

### 2.1 Cuenta

1. https://play.google.com/console → registro de desarrollador (**$25 una sola vez**).
2. Verifica identidad (1–3 días la primera vez).

### 2.2 Keystore de firma (¡respáldalo!)

```bash
keytool -genkeypair -v -keystore braintrain-release.keystore \
  -alias braintrain -keyalg RSA -keysize 4096 -validity 10000
```

> **Si pierdes este archivo o su contraseña no podrás actualizar la app.**
> Guarda copia cifrada fuera del servidor y NUNCA lo subas a git.

### 2.3 Configurar la app para Release

Todo lo que cambia entre compilaciones se pasa por línea de comandos (la lista completa está en los
comentarios de `BrainTrain.App.csproj`): así ni los secretos ni los IDs quedan en el repositorio.
`WebStoreLink=false` quita de la app el enlace al portal de PayPal, que las tiendas no permiten. `PrivacyUrl` pone la
política de privacidad dentro del juego, que las tiendas exigen. `ApiBaseUrl` solo hace falta mientras la app lleve las
pantallas de la primera versión: el juego no habla con ningún servidor.

```bash
cd mobile/src/BrainTrain.App
dotnet publish -f net10.0-android -c Release \
  -p:AndroidKeyStore=true \
  -p:AndroidSigningKeyStore=/ruta/braintrain-release.keystore \
  -p:AndroidSigningKeyAlias=braintrain \
  -p:AndroidSigningKeyPass=env:KEY_PASS \
  -p:AndroidSigningStorePass=env:STORE_PASS \
  -p:PrivacyUrl=https://tudominio.com/privacidad \
  -p:WebStoreLink=false
# Resultado: bin/Release/net10.0-android/publish/com.sgrysoft.braintrain-Signed.aab
```

El paquete lleva tres procesadores: ARM de 64 bits, ARM de 32 bits (el Android de muchos teléfonos
baratos) y x64 (emuladores y Chromebooks). Google Play le manda a cada teléfono solo el suyo.

Si `game/index.html` todavía tiene la línea `<meta name="demo"`, la compilación se detiene: con ella el juego enseña una
tienda de mentira, el botón de adelantar días y las pantallas viejas. Para un paquete de prueba, `-p:GameDemo=true`.

Antes de subirlo, instala el `-Signed.apk` que sale al lado en un emulador sin Play Store (los que la traen no aceptan
`adb root`), ábrelo y hazle la pregunta que Android le hace a una app que tarda en responder. Tiene que seguir abierta
y con el mismo número: con un motor de .NET anterior al 10.0.4 se cerraba sola, sobre todo en Xiaomi y Redmi.

```bash
adb root
adb shell 'P=$(pidof com.sgrysoft.braintrain); for i in 1 2 3 4 5 6 7 8 9 10; do kill -3 $P; sleep 3; done; echo $P, $(pidof com.sgrysoft.braintrain)'
```

El `.aab` también lo compila y lo firma GitHub, cuando se lo pidas (sección 8.3).

### 2.4 Crear la ficha en Play Console

1. **Crear app** → nombre: el que escojas (30 letras como máximo); idioma: español (Latinoamérica); gratis; es un juego.
   El nombre se puede cambiar después; el identificador `com.sgrysoft.braintrain`, no.
2. **Ficha de la tienda.** Textos sugeridos:
   - *Categoría:* Juegos → Preguntas y respuestas.
   - *Descripción corta (80):* «Preguntas con tren: acierta, engancha vagones y llega a la estación.»
   - *Descripción larga:*

     > Tu tren se mueve con lo que sabes.
     >
     > Cada pregunta gasta un carbón. Si aciertas, enganchas el vagón. Tú escoges de qué vía sale el próximo: música, deporte, historia, cocina, cine, ciencia, mundo, palabras o ingenio. Engancha tres seguidos del mismo tema y se funden en un vagón de oro. Completa el pedido antes de que se acabe el carbón y llegas a la estación.
     >
     > • Más de 700 preguntas escritas en español, con cosas del Caribe y del mundo entero.
     > • Cada respuesta te dice el porqué.
     > • Lo que fallas vuelve otro día, hasta que lo ganas.
     > • Doce estaciones en la Costa de Coco. En la última te espera un loro que dice mentiras.
     > • Un viaje distinto cada día, para compararte con tu gente.
     > • Se juega sin conexión y sin crear una cuenta.
     > • Sin esperar vidas: si pierdes, sales otra vez cuando quieras.
     >
     > Para toda la familia. Hoy no tiene anuncios ni compras. Más adelante se financiará con anuncios que tú decides ver y con compras opcionales; los niños jugarán sin unos ni otras.

     No se promete memoria, inteligencia ni atención: no está probado, y en Estados Unidos multaron a otro juego por decirlo.
   - *Icono, gráfico destacado y capturas:* sección 5.
3. **Contenido de la app.** Se contesta lo que la app trae ese día, no lo que traerá:

   | Pregunta | Respuesta de la primera versión |
   |---|---|
   | Política de privacidad | La dirección de tu página. También va dentro del juego |
   | Anuncios | **No** |
   | Acceso a la app | Todo se puede usar sin entrar con una cuenta |
   | Clasificación del contenido | Cuestionario de juego: sin violencia, sin sustos, sin apuestas, sin chat. En Europa puede salir 7 en vez de 3, porque el juego premia volver cada día |
   | Público objetivo | 9 a 12, 13 a 15, 16 a 17 y 18 o más. Al incluir niños se aplica la política de familias |
   | Seguridad de los datos | «No se recoge ningún dato», siempre que las pantallas de la primera versión ya no estén: esas recogen correo e identificador del teléfono |
   | ¿Comerciante? | Se contesta para toda la cuenta, antes del 1 de febrero de 2027 (`docs/DINERO.md`) |

4. **Países:** República Dominicana y América Latina en español. Los demás, cuando `docs/DINERO.md` diga.

### 2.5 Productos dentro de la app

**Los del juego.** Se crean solo cuando se vaya a encender `GameMoney` (sección 6), en Play Console → Monetizar →
Productos → Productos únicos, con estos identificadores exactos. No van en `appsettings.json`: los entrega el propio
juego, sin servidor.

| ID | Nombre | Precio para empezar | Google Play | App Store |
|---|---|---|---|---|
| `coins_300` | 300 monedas | $0.99 | Producto único | Consumible |
| `coins_1000` | 1,000 monedas | $2.99 | Producto único | Consumible |
| `golden_ticket` | Boleto dorado | $2.99 | Producto único | **No consumible** |

En Google Play cada uno lleva **una sola opción de compra**, de tipo «Comprar». La primera que se crea queda marcada como
compatible con versiones anteriores, y así se queda: sin esa marca el producto llega sin precio, y el juego no enseña un
producto sin precio. La compra de varias unidades se deja apagada: el juego entrega una por compra.

**Los de la primera versión.** Seis productos que empiezan por `braintrain.` y coinciden con `Store:Products` de
`appsettings.json`. No se crean: sus pantallas salen de la app. Uno nuevo del juego no puede empezar así, porque la app
lo tomaría por uno de esos.

### 2.6 La compra en la app (ya implementada)

La app separa los productos por su identificador:

- **Los del juego** los cobra la tienda, los entrega el juego y nunca se mandan al servidor. La compra se cierra en la
  tienda cuando el juego la entregó y su progreso ya está guardado en el teléfono. Si algo falla en medio, sigue abierta
  y el juego la recibe otra vez la próxima vez que abre.
- **Los que empiezan por `braintrain.`** son de las pantallas de la primera versión: el recibo va al servidor, y la compra
  se cierra cuando el servidor la acredita. En Debug compran en el sandbox del backend, salvo con
  `-p:UseStoreBilling=true`.

### 2.7 Lanzamiento

1. **Prueba interna** → sube el `.aab` → agrega tu correo como probador e instálala desde el enlace.
2. **Prueba cerrada.** Si tu cuenta es personal y se creó después del 13 de noviembre de 2023, Google la exige antes de
   dejarte publicar: 12 probadores apuntados durante 14 días seguidos. El que se sale deja de contar, y si vuelve
   empieza de cero. Invita a 15 o 20. Esos 14 días son también la segunda prueba de `game/PLAN.md`.
3. **Solicita la producción.** Google pregunta qué usaron los probadores, qué te dijeron y qué cambiaste: ve anotándolo.
   Suele contestar en siete días o menos.
4. Cada versión nueva sube `ApplicationVersion` en `BrainTrain.App.csproj`.

---

## 3. App Store (iOS)

### 3.1 Requisitos

- Mac con el Xcode que pide .NET 10: hoy, el 26. La versión exacta con la que compila está en `.github/workflows/ci.yml`.
- Cuenta Apple Developer (**$99/año**): https://developer.apple.com.
- En la Mac: `dotnet workload install maui-ios`.

### 3.2 Identidad y perfiles

1. developer.apple.com → Identifiers → App ID `com.sgrysoft.braintrain`
   (capability: In-App Purchase).
2. Xcode → Settings → Accounts → tu Apple ID → "Manage Certificates" →
   crea el certificado de distribución (o usa firma automática).

### 3.3 Compilar y subir

```bash
cd mobile/src/BrainTrain.App
dotnet publish -f net10.0-ios -c Release \
  -p:ArchiveOnBuild=true \
  -p:CodesignKey="Apple Distribution: TU NOMBRE (TEAMID)" \
  -p:CodesignProvision="BrainTrain AppStore" \
  -p:PrivacyUrl=https://tudominio.com/privacidad \
  -p:WebStoreLink=false
# Sube el .ipa con Transporter (App Store Connect → apps de macOS)
```

### 3.4 App Store Connect

1. Crear app → bundle `com.sgrysoft.braintrain`, el nombre que escojas, español (México).
2. Textos: los de la sección 2.4. Capturas: sección 5.
3. **Clasificación por edad:** se contesta el cuestionario completo. La pregunta de los concursos nombra los juegos de
   preguntas y puede subir la edad a 13: lee su definición. El juego de hoy no tiene ligas ni clasificaciones entre
   personas.
4. **No la pongas en la categoría Niños:** ahí no se permiten anuncios de terceros, y el juego los traerá para mayores de 13.
5. **Privacidad:** «No se recogen datos», con la misma condición que en la sección 2.4. La dirección de la política es
   obligatoria.
6. **Compras:** ninguna en la primera versión. Cuando se vaya a encender `GameMoney`, los tres productos de la sección
   2.5: las monedas como *Consumable* y el boleto dorado como *Non-Consumable*. Apple exige que lo comprado para siempre
   se pueda recuperar, y el juego trae ese botón.

---

## 4. Recibos y reembolsos en el servidor (producción)

El backend pregunta a cada tienda antes de acreditar una compra
(`Services/PurchaseVerifiers.cs`) y retira lo que la tienda reembolsa. Sin sus
credenciales, las compras de esa tienda responden 503 y quedan sin acreditar. Van en
`/etc/braintrain/braintrain.env` (sección 1.5):

```ini
# JSON de la service account, en una sola línea
Store__GooglePlay__ServiceAccountJson='{"type":"service_account", ... }'
Store__GooglePlay__PackageName=com.sgrysoft.braintrain
# Lo que imprima: openssl rand -hex 32
Store__GooglePlay__RtdnToken=PEGA-AQUI

Store__AppStore__IssuerId=TU-ISSUER-ID
Store__AppStore__KeyId=TU-KEY-ID
# Contenido del .p8, con \n en cada salto de línea
Store__AppStore__PrivateKeyP8='-----BEGIN PRIVATE KEY-----\n...\n-----END PRIVATE KEY-----'
Store__AppStore__BundleId=com.sgrysoft.braintrain
```

- **Google, compras:** crea una *service account* en Google Cloud con la *Google Play
  Android Developer API* activada e invítala en Play Console → Usuarios y permisos,
  con permiso para ver datos financieros y para gestionar pedidos y suscripciones.
- **Google, reembolsos:** crea un tema de Pub/Sub, dale el rol *Pub/Sub Publisher* a
  `google-play-developer-notifications@system.gserviceaccount.com`, ponlo en Play
  Console → Monetizar → Configuración de la monetización → Notificaciones en tiempo
  real, y suscríbelo por *push* a
  `https://api.tudominio.com/api/v1/store/notifications/google?token=EL-RTDN-TOKEN`.
- **Apple, compras:** App Store Connect → Usuarios y acceso → Integraciones →
  Compras dentro de la app → genera la clave. El `.p8` solo se descarga una vez.
- **Apple, reembolsos:** App Store Connect → tu app → Información de la app →
  App Store Server Notifications (versión 2), con la URL
  `https://api.tudominio.com/api/v1/store/notifications/apple`.

### 4.1 Compras de prueba

Estas compras no las paga nadie, y para las tiendas son como las demás: las de los
probadores de licencia de Google Play, las del sandbox del App Store (TestFlight y la
revisión de Apple) y las del sandbox de PayPal. En el servidor publicado solo se
acreditan a los jugadores de esta lista; a los demás les dice que es una compra de
prueba y no suma nada:

```ini
Store__TestPlayerIds__0=1234
Store__TestPlayerIds__1=1240
```

El número es el id del jugador: sale en el panel (sección 8.2), en «Usuarios», al
buscarlo por su nombre o su correo. Sus recibos quedan marcados y no cuentan como
ventas. Quita las líneas al terminar la prueba: lo que compren ahí es Premium de verdad.

---

## 5. Iconos, splash y capturas

- Los dibujos de la app salen de `mobile/src/BrainTrain.App/Resources/AppIcon/appicon.svg`, `appiconfg.svg` y
  `Resources/Splash/splash.svg`. MAUI genera todos los tamaños al compilar.
- Las tiendas piden aparte un icono de 512×512 (Google) y de 1024×1024 (Apple), y Google un gráfico destacado de
  1024×500. Los de `docs/store-assets/` son de la primera versión, con el cerebro y el nombre viejo: **se rehacen cuando
  haya nombre**, con el tren.
- Las capturas tienen que enseñar lo que la app hace. Los renders de `docs/renders/` son de la primera versión y no
  sirven. Las del juego se hacen solas:

```bash
# Google (1080×2160; no acepta más del doble de alto que de ancho)
SCALE=3 node game/dev/tour.mjs capturas 360x720 first 3 5:miss daily
# Apple, 6.9 pulgadas (1320×2868) y 6.5 (1284×2778)
SCALE=3 node game/dev/tour.mjs capturas 440x956 first 3 5:miss daily
SCALE=3 node game/dev/tour.mjs capturas 428x926 first 3 5:miss daily
```

## 6. Anuncios y compras del juego

El juego trae sus videos con premio y sus compras, **apagados**. Se encienden al compilar:

| `-p:GameMoney=` | Qué enciende |
|---|---|
| `false`, o nada (también en Debug) | Nada: el juego no se conecta a la tienda ni arranca el SDK de anuncios |
| `videos` | Los videos con premio |
| `true` | Los videos y las compras |

Los videos necesitan además los identificadores de AdMob de esa plataforma. Sin ellos la app ni siquiera lleva el SDK de
anuncios, y con `true` el juego solo vende. Qué da cada cosa, cuánto puede dejar y qué se contesta en la ficha está en
`docs/DINERO.md`.

### 6.1 Verlo sin tienda ni servidor

- **Sin compilar nada:** en la versión de prueba, «Mi tren» → «Probar anuncios y compras (de mentira)».
- **Con las piezas de verdad del teléfono:** compila en Debug con `-p:GameMoney=true`. Los anuncios son los de prueba de
  Google. Las compras son de mentira y sus precios dicen «(prueba)», pero se portan como las de verdad: lo pagado queda
  abierto hasta que el juego lo entrega, y el boleto dorado se recupera. Con `-p:UseStoreBilling=true` además, compra en
  la tienda.

### 6.2 Encenderlo, en orden

1. Los tres productos de la sección 2.5.
2. Los videos, cuando la app ya esté publicada:
   1. En https://admob.google.com registra la app, enlázala con su ficha y copia el **App ID** (`ca-app-pub-XXXX~YYYY`).
      **No** la marques entera como dirigida a niños: cada petición ya dice si quien va a ver el anuncio es adolescente o
      adulto, y a un niño no se le pide ninguno.
   2. Crea una sola unidad, **Recompensado**, y copia su ID (`ca-app-pub-XXXX/ZZZZ`). Apaga en ella los anuncios largos
      («high engagement») y los de dos en dos. La verificación del servidor (SSV) no hace falta.
   3. Pon `app-ads.txt` en la página web de la ficha.
3. Compila la versión con sus propiedades:

   ```bash
   # solo los videos (en iOS, AdMobAppIdIos y la unidad de iOS)
   -p:GameMoney=videos -p:AdMobAppIdAndroid=ca-app-pub-XXXX~YYYY -p:AdMobRewardedId=ca-app-pub-XXXX/ZZZZ
   # solo las compras
   -p:GameMoney=true
   # los videos y las compras
   -p:GameMoney=true -p:AdMobAppIdAndroid=ca-app-pub-XXXX~YYYY -p:AdMobRewardedId=ca-app-pub-XXXX/ZZZZ
   ```

   No pases `AdMobBannerId` ni `AdMobInterstitialId`: son los carteles y los anuncios que saltan solos de la primera
   versión.
4. Prueba las compras con una cuenta de prueba de la tienda: comprar; cerrar la app a mitad de una compra y abrirla otra
   vez; un pago pendiente; recuperar el boleto dorado en otro teléfono. Prueba los videos en Debug y **sin** pasar
   identificadores, que así salen los de prueba de Google: ver uno entero y dejar otro a la mitad. Con los tuyos son
   anuncios de verdad, y probar con ellos puede costar la cuenta de AdMob.
5. En esa misma versión, y no antes: «Contiene anuncios» pasa a **Sí** (si hay videos), se rehace el formulario de
   seguridad de los datos y cambia la política de privacidad.

### 6.3 Cómo trata al jugador y a su dinero

- **A quién.** La biblioteca de anuncios no arranca hasta que el jugador dice que tiene 13 años o más. A la tienda sí se
  le piden antes los precios y lo que quedó por entregar; por quien dijo que tiene menos de 13, ni eso. Los anuncios nunca
  son personalizados y llevan siempre la clasificación G. De 13 a 17 van con la marca de menor de la edad de consentimiento.
- **Lo pagado llega.** El juego solo entrega lo que la tienda dice que está cobrado, y la compra se cierra cuando el
  progreso ya está guardado en el teléfono. Si algo falla en medio, el juego la recibe otra vez la próxima vez que abre.
  Google devuelve el dinero de lo que pasa tres días sin cerrarse.
- **Los videos.** El que se vio hasta ganar el premio se paga siempre. Si Android cierra mientras tanto la página del
  juego, o la app entera, el premio llega la próxima vez que se abre.
- **Lo que no hace.** Sin servidor, nadie comprueba el recibo ni le quita el boleto dorado a quien la tienda le devolvió
  el dinero. En Europa y el Reino Unido, los anuncios a adultos necesitan un formulario de consentimiento, que el
  complemento de anuncios solo trae con licencia (`-p:AdMobLicense`).

### 6.4 Los anuncios de la primera versión

Las pantallas viejas tienen los suyos: un cartel, uno que salta cada varias partidas y un video que da una vida, con tope
de cinco al día. Los piden como para niños, y el servidor solo da la vida cuando AdMob firma el aviso
(`https://api.tudominio.com/api/v1/ads/ssv`, `Ads:RequireSsv`). Salen de la app con esas pantallas.

---

## 7. Pagos: Google Pay / Play Billing, suscripciones y PayPal

### 7.1 ¿"Google Pay" o "Play Billing"?

Para **bienes digitales dentro de la app** (monedas, el boleto dorado, Premium) Google **obliga** a usar **Google Play
Billing**, no la API de Google Pay, que es para bienes físicos y servicios. «Pagar con Google» le sale solo al usuario
dentro de Play Billing, con sus tarjetas guardadas. La app ya compra así (secciones 2.5 y 2.6).

Lo que sigue es de la primera versión: Premium y el portal de PayPal.

### 7.2 Premium: ¿producto consumible o suscripción real?

BrainTrain implementa Premium como **producto de días** (30/365): simple,
funciona igual en Play, App Store y PayPal, y no hay renovaciones que seguir. Si más
adelante quieres **suscripción auto-renovable** de Play/App Store:

1. Play Console → Monetizar → Suscripciones → crea `braintrain.premium.sub` con
   plan base mensual.
2. Los avisos de las tiendas ya llegan al backend (sección 4), pero solo atienden
   reembolsos: habría que añadir las renovaciones y cancelaciones, que mueven
   `PremiumUntilUtc`.

### 7.3 PayPal en el portal web (ya implementado)

El backend incluye la integración completa de **PayPal Orders v2** y un portal
web en `/portal`: el usuario inicia sesión con su cuenta del juego, elige
producto y paga con PayPal; el servidor crea la orden, valida monto y usuario,
la cobra y acredita con anti-replay (`PurchaseReceipts`). Si el cobro sale y la
acreditación falla, la página vuelve a mandar la misma orden y, si el comprador
ya se fue, la acredita el aviso de PayPal (webhook, paso 4). También acredita ese
aviso los pagos que PayPal retiene (una transferencia, un pago en revisión): hasta
que PayPal tenga el dinero, el jugador ve que su pago está pendiente.

Pasos para activarlo:

1. https://developer.paypal.com → **Apps & Credentials** → Create App (tipo
   Merchant). Copia **Client ID** y **Secret** de *Sandbox*.
2. **Prueba en tu PC**, no en el servidor: con los de *Sandbox* en las variables de
   entorno `PayPal__ClientId` y `PayPal__Secret`, arranca la API
   (`dotnet run` en `backend/src/BrainTrain.Api`). El portal no crea cuentas y la base
   local empieza sin ninguna. Crea la de la prueba en otra ventana de PowerShell:

```powershell
Invoke-RestMethod http://localhost:5116/api/v1/auth/register -Method Post -ContentType 'application/json' -Body '{"email":"prueba@example.com","password":"clave-de-prueba","displayName":"Prueba"}'
```

   Entra con ese correo y esa contraseña en `http://localhost:5116/portal` y paga con
   una cuenta sandbox de comprador (developer.paypal.com → Testing Tools → Sandbox
   Accounts). El dinero del sandbox es de mentira: en el servidor publicado solo sirve
   para los jugadores de `Store__TestPlayerIds` (sección 4.1), y los demás no pueden
   pagar con PayPal.
3. En el servidor van los de *Live* (en la misma página, al cambiar de *Sandbox* a
   *Live*), en `/etc/braintrain/braintrain.env` (sección 1.5):

```ini
PayPal__ClientId=TU-CLIENT-ID
PayPal__Secret=TU-SECRET
PayPal__Mode=live
# El del paso 4
PayPal__WebhookId=TU-WEBHOOK-ID
```

4. En la misma app, también en *Live*, **Webhooks → Add Webhook** con la URL
   `https://api.tudominio.com/api/v1/paypal/webhook` y estos cuatro eventos:
   `PAYMENT.CAPTURE.COMPLETED` (acredita un cobro que quedó sin acreditar) y
   `PAYMENT.CAPTURE.DENIED`, `PAYMENT.CAPTURE.REFUNDED` y
   `PAYMENT.CAPTURE.REVERSED` (retiran lo negado o reembolsado). Copia su
   **Webhook ID** en `PayPal__WebhookId`: sin él, el webhook responde 503.
5. Haz una compra real pequeña en `https://api.tudominio.com/portal` y reembólsala
   desde PayPal: se tiene que acreditar y después retirarse.
6. Los precios PayPal salen de `Store:Products[].PriceUsd` en `appsettings.json`.

> Nota de políticas: vender bienes digitales por web (portal) es válido; lo que
> las tiendas prohíben es ofrecer *dentro de la app* enlaces para pagar por
> fuera. La app trae ese enlace («Comprar en la web») y solo se quita al compilar
> con `-p:WebStoreLink=false`: hazlo en todo lo que subas a Play o al App Store.

## 8. Notificaciones push (FCM), panel admin y CI

### 8.1 Push con Firebase Cloud Messaging (ya implementado en el servidor)

El backend trae la integración FCM HTTP v1 completa (`FcmPushSender`) y un
barrido diario que avisa a quien tiene la **racha en riesgo** (jugó ayer, hoy
no; el día cambia a medianoche de Santo Domingo). La hora del aviso va en UTC:
23 son las 7 p.m. en Santo Domingo. Para activarlo:

1. https://console.firebase.google.com → crea el proyecto y agrega la app
   Android (`com.sgrysoft.braintrain`); descarga `google-services.json` para la app.
2. Configuración del proyecto → Cuentas de servicio → **Generar clave privada**
   (JSON de service account).
3. En `/etc/braintrain/braintrain.env` (sección 1.5), con el JSON completo en una sola línea:

```ini
Push__ServiceAccountJson='{"type":"service_account", ... }'
Push__StreakReminderEnabled=true
Push__StreakReminderHourUtc=23
```

4. Compila la app con `-p:GoogleServicesJsonPath=/ruta/google-services.json`: sin ese
   archivo arranca igual, pero no registra el dispositivo.

En iOS el push sale directo por APNs, sin Firebase: `Push__Apns__KeyId`, `Push__Apns__TeamId`,
`Push__Apns__PrivateKeyP8` y `Push__Apns__BundleId`.

### 8.2 Panel de administración

`https://api.tudominio.com/admin` — métricas (usuarios, DAU, partidas, premium,
compras sin las de prueba ni las reembolsadas), buscador de usuarios y CRUD de
preguntas con invalidación de caché automática. Actívalo en
`/etc/braintrain/braintrain.env` (sección 1.5) con:

```ini
Admin__Key=una-clave-larga-y-aleatoria-de-32+caracteres
```

La clave se ingresa en el propio panel (header `X-Admin-Key`). Sin clave
configurada, el área completa responde 503.

Los textos de una pregunta se corrigen cuando haga falta, también si alguien la está
jugando. Si cambias cuál es la opción correcta, o añades o quitas una opción, el panel
crea una pregunta nueva que reemplaza a la anterior. La anterior queda como «Reemplazada
por #N» y ya no se edita ni se reactiva: solo la usan las partidas que ya la tenían.

### 8.3 CI con GitHub Actions (ya incluido)

`.github/workflows/ci.yml` corre en cada PR y en cada push a `master`: pruebas del
backend con SQLite y con PostgreSQL (ahí se prueban las migraciones), pruebas
móviles, pruebas del juego nuevo y de la página de pagos (Node) y build Android.

A mano (Actions → CI → *Run workflow*) hace además tres cosas:

- Guarda el APK 3 días, para probarlo en un teléfono. Si solo quieres eso, desmarca «aab».
- Compila para iOS (simulador), si marcas la casilla «ios». Con el repositorio privado,
  un minuto de Mac cuesta como diez de Linux y los gratuitos son pocos: márcala antes
  de publicar en el App Store y después de tocar `mobile/` o las versiones de .NET.
- Genera el `.aab` firmado para Google Play (job «Release Android»), que se guarda 7
  días. Necesita los secretos del keystore (§2.3) y la variable `API_BASE_URL`, que se
  listan al principio de `ci.yml`, y falla mientras `game/index.html` tenga la línea
  `<meta name="demo"`, que enciende el modo de demostración.

## 9. Costos y capacidad (referencia)

| Concepto | Costo |
|---|---|
| VPS 2c/4GB (Hetzner/Contabo/DO) | ~$6–15/mes |
| Dominio + TLS (Let's Encrypt) | ~$12/año + gratis |
| Google Play | $25 una vez |
| Apple Developer | $99/año |

Capacidad estimada con esta arquitectura en ese VPS: ~100 req/s sostenidas
(20–50k usuarios activos/día) con p95 < 100 ms; el cuello de botella será
PostgreSQL en escrituras de partidas, mitigado por transacciones únicas por submit.
