# BrainTrain — Guía de Publicación Paso a Paso

> Todo lo que hay que hacer para poner BrainTrain en producción: servidor VPS,
> Google Play y App Store. Cada paso incluye los comandos exactos.

---

## 0. Checklist rápido (imprime esto)

- [ ] VPS con Ubuntu 24.04, dominio apuntando al servidor (ej. `api.tudominio.com`)
- [ ] PostgreSQL instalado y ajustado (sección 1.3)
- [ ] `Jwt__Key` generada, y todos los secretos en `/etc/braintrain/braintrain.env` (sección 1.5; ¡nunca en git!)
- [ ] API publicada con systemd + nginx + HTTPS (secciones 1.4–1.6)
- [ ] `Store:AllowTestReceipts=false` en producción (es el valor por defecto)
- [ ] `Store__TestPlayerIds` solo con los jugadores de prueba, y sin ellos al terminar (sección 4.1)
- [ ] App compilada con `-p:ApiBaseUrl` (la URL de producción) y `-p:WebStoreLink=false` (secciones 2.3 y 3.3)
- [ ] Keystore Android creado y respaldado (sección 2.2)
- [ ] Cuenta Google Play ($25 una vez) y/o Apple Developer ($99/año)
- [ ] Productos IAP creados con los IDs exactos de `appsettings.json` (incluye `braintrain.premium.month` y `braintrain.premium.year`)
- [ ] Credenciales de Google Play y del App Store en el servidor, con sus avisos de reembolso (sección 4)
- [ ] AdMob configurado: IDs al compilar la app y verificación del servidor (sección 6)
- [ ] PayPal: app creada en developer.paypal.com con su webhook, y `PayPal__ClientId`/`PayPal__Secret`/`PayPal__WebhookId` en el servidor (sección 7)
- [ ] Portal de pagos accesible en `https://api.tudominio.com/portal`
- [ ] Política de privacidad publicada en una URL (obligatoria en ambas tiendas; menciona anuncios y compras)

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
`WebStoreLink=false` quita de la app el enlace al portal de PayPal, que las tiendas no permiten.

```bash
cd mobile/src/BrainTrain.App
dotnet publish -f net10.0-android -c Release \
  -p:AndroidKeyStore=true \
  -p:AndroidSigningKeyStore=/ruta/braintrain-release.keystore \
  -p:AndroidSigningKeyAlias=braintrain \
  -p:AndroidSigningKeyPass=env:KEY_PASS \
  -p:AndroidSigningStorePass=env:STORE_PASS \
  -p:ApiBaseUrl=https://api.tudominio.com/ \
  -p:WebStoreLink=false
# Resultado: bin/Release/net10.0-android/publish/com.sgrysoft.braintrain-Signed.aab
```

El paquete lleva tres procesadores: ARM de 64 bits, ARM de 32 bits (el Android de muchos teléfonos
baratos) y x64 (emuladores y Chromebooks). Google Play le manda a cada teléfono solo el suyo.

Antes de subirlo, instala el `-Signed.apk` que sale al lado en un emulador sin Play Store (los que la traen no aceptan
`adb root`), ábrelo y hazle la pregunta que Android le hace a una app que tarda en responder. Tiene que seguir abierta
y con el mismo número: con un motor de .NET anterior al 10.0.4 se cerraba sola, sobre todo en Xiaomi y Redmi.

```bash
adb root
adb shell 'P=$(pidof com.sgrysoft.braintrain); for i in 1 2 3 4 5 6 7 8 9 10; do kill -3 $P; sleep 3; done; echo $P, $(pidof com.sgrysoft.braintrain)'
```

El job manual de CI hace lo mismo (sección 8.3).

### 2.4 Crear la ficha en Play Console

1. **Crear app** → Nombre: `BrainTrain — Juegos Mentales`; idioma: español (Latinoamérica); Gratis; Es un juego.
2. **Ficha de la tienda** (textos sugeridos, edítalos a gusto):
   - *Descripción corta (80):* «Acertijos, lógica y preguntas capciosas. Entrena tu ingenio jugando.»
   - *Descripción larga:* explica reto diario, rachas, logros, liga semanal, 6
     categorías, apto para niños y adultos, y que fallar enseña (cada pregunta
     trae su explicación).
   - *Icono 512×512 PNG:* `docs/store-assets/icon-512.png` (generado en este repo).
   - *Gráfico destacado 1024×500:* `docs/store-assets/feature-1024x500.png`.
   - *Capturas (mín. 2, 1080×1920):* usa los renders de `docs/renders/` o capturas reales del emulador.
3. **Clasificación de contenido:** cuestionario → categoría "Trivia", sin violencia → normalmente PEGI 3 / Everyone.
4. **Seguridad de datos:** declara: email (opcional, solo cuentas registradas),
   identificador de dispositivo (cuentas invitadas), compras. Si compilas con AdMob (§6), declara también la
   publicidad y los datos que recoge su SDK, que se comparten con Google; si no, «sin publicidad» y nada compartido.
5. **Público objetivo:** si marcas "incluye niños", Play exige política familiar: BrainTrain no tiene chat ni
   contenido de usuarios, y con AdMob los anuncios tienen que ser los aptos para niños (§6).
6. **Política de privacidad:** URL obligatoria (publícala en tu dominio).

### 2.5 Productos dentro de la app

Play Console → Monetizar → Productos → Productos integrados → crea **exactamente estos IDs**
(deben coincidir con `appsettings.json` del backend):

| ID | Nombre | Precio sugerido |
|---|---|---|
| `braintrain.lives.refill` | Tanque lleno (5 vidas) | $0.99 |
| `braintrain.lives.pack15` | Reserva de energía (15 vidas) | $1.99 |
| `braintrain.coins.pack300` | Bolsa de monedas (300) | $1.99 |
| `braintrain.coins.pack1000` | Cofre de monedas (1000) | $4.99 |
| `braintrain.premium.month` | Premium mensual (30 días) | $2.99 |
| `braintrain.premium.year` | Premium anual (365 días) | $19.99 |

Deja desactivada la compra de varias unidades: el servidor acredita una por compra.

### 2.6 La compra en la app (ya implementada)

En Release la app compra con Google Play Billing (`StorePurchaser`, con
`Plugin.InAppBilling`): cobra, manda el recibo al servidor y solo consume la compra
cuando el servidor la acredita. Si algo falla entre medias, la compra queda abierta y
se vuelve a mandar al abrir la app. En Debug compra en el sandbox del backend, salvo
con `-p:UseStoreBilling=true`.

### 2.7 Lanzamiento

1. **Pruebas internas** → sube el `.aab` → agrega tu email como tester → prueba una compra sin cobro real: ponlo también en los probadores de licencia de Play, y a su jugador en `Store__TestPlayerIds` (sección 4.1).
2. Corrige, sube versión (`ApplicationVersion` +1 en el csproj) y pasa a **Producción**.
3. Primera revisión: 1–7 días.

---

## 3. App Store (iOS)

### 3.1 Requisitos

- Mac con Xcode 16+ (obligatorio para compilar iOS).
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
  -p:ApiBaseUrl=https://api.tudominio.com/ \
  -p:WebStoreLink=false
# Sube el .ipa con Transporter (App Store Connect → apps de macOS)
```

### 3.4 App Store Connect

1. Crear app → bundle `com.sgrysoft.braintrain`, nombre `BrainTrain — Juegos Mentales`, español (México/Latam).
2. Capturas: 6.9" (1320×2868) y 6.5" (1284×2778) — usa los renders como base o el simulador.
3. Clasificación: 4+. Privacidad: igual que en Play (email opcional, deviceId, compras).
4. **IAP**: crea los mismos 6 productos (tipo *Consumable*) con los mismos IDs.
5. Notas para revisión: indica que se puede jugar como invitado (sin login) —
   Apple lo exige y BrainTrain ya lo cumple. **Apple prueba las compras en su
   sandbox**: crea un jugador con correo para la revisión, ponlo en
   `Store__TestPlayerIds` (sección 4.1), da su correo y su contraseña en esa misma
   página y escribe en las notas que las compras se prueban con él. A cualquier otro
   jugador la compra le da error, y eso es motivo de rechazo.

### 3.5 StoreKit en la app

El mismo `StorePurchaser` compra con StoreKit en iOS: no hay nada que añadir.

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

## 5. Iconos, splash y assets

- Fuente de verdad: `mobile/src/BrainTrain.App/Resources/AppIcon/appicon.svg` +
  `appiconfg.svg` y `Resources/Splash/splash.svg`. **MAUI genera automáticamente
  todos los tamaños** (mipmaps Android, AppIcon iOS, splash) al compilar.
- Para las fichas de tienda: `docs/store-assets/icon-512.png` (Play),
  `icon-1024.png` (App Store) y `feature-1024x500.png` (gráfico destacado Play).
- Renders de la app en uso (mockups de las pantallas reales): `docs/renders/*.png`
  — útiles directamente como material de marketing o base para capturas.

## 6. Anuncios con AdMob (banner + rewarded)

La app ya trae la abstracción `IAdService` y el flujo completo funcionando en
sandbox: el botón «Ver anuncio» de la tienda muestra el rewarded y el servidor
acredita **+1 vida con tope de 5/día** (`POST /api/v1/ads/reward-life`).
Los usuarios Premium no ven anuncios (`profile.showAds == false` oculta la UI).

### 6.1 Crear las unidades de anuncio

1. https://admob.google.com → registra la app (Android y/o iOS) → copia el
   **App ID** (`ca-app-pub-XXXX~YYYY`).
2. Crea 2 unidades: **Recompensado** (vida gratis) y **Banner** (opcional, en Home).
   Guarda sus IDs (`ca-app-pub-XXXX/ZZZZ`).
3. Vincula AdMob con la ficha de Play cuando la app esté publicada (mejora eCPM).

### 6.2 Activarlos (la app ya los trae)

1. Compila la app con los IDs: `-p:AdMobAppIdAndroid=ca-app-pub-XXXX~YYYY`
   (`AdMobAppIdIos` en iOS), `-p:AdMobRewardedId=ca-app-pub-XXXX/ZZZZ` y, si los usas,
   `AdMobBannerId` y `AdMobInterstitialId`. Sin App ID, la app se compila sin
   anuncios. En Debug usa sola los IDs de prueba de Google.
2. En la unidad recompensada, activa la **verificación del servidor (SSV)** con la URL
   `https://api.tudominio.com/api/v1/ads/ssv`. En producción la vida solo se acredita
   cuando AdMob firma ese aviso (`Ads:RequireSsv`): sin este paso, los anuncios no dan nada.

### 6.3 Reglas importantes

- App dirigida también a niños → en AdMob marca **tratamiento para menores**
  (TFCD) y usa solo anuncios aptos; en Play declara "sí muestra anuncios".
- No pongas banner dentro del quiz (política de UX y de Google: nada de clics accidentales).

## 7. Pagos: Google Pay / Play Billing, suscripciones y PayPal

### 7.1 ¿"Google Pay" o "Play Billing"? (importante)

Para **bienes digitales dentro de la app** (vidas, monedas, Premium) Google
**obliga** a usar **Google Play Billing** — no la API de Google Pay (esa es para
bienes físicos/servicios). "Pagar con Google" les aparece automáticamente a los
usuarios dentro del flujo de Play Billing con sus tarjetas guardadas. Los pasos
completos ya están en la sección 2.5–2.6. En resumen:

1. Play Console → Monetizar → Productos integrados → crea los 6 IDs de la tabla 2.5.
2. App: nada que hacer, ya compra con Play Billing (sección 2.6).
3. Backend: las credenciales de la service account (sección 4).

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
