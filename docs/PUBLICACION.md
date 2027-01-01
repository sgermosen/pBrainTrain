# Guía de publicación paso a paso

> Cómo llevar **Chispas Mentales** a Google Play y al App Store, y cómo montar el servidor el día que haga falta. Cada
> paso trae sus comandos exactos.
>
> **El juego no necesita servidor**: se juega, se guarda y vuelve a preguntar dentro del teléfono. Las secciones 1, 4, 7,
> 8.1 y 8.2 son del servidor de la primera versión (cuentas, duelos, tienda y PayPal), que la app de hoy no usa. Se quedan
> aquí para cuando vuelva.

---

## 0. Checklist rápido

### Para publicar el juego en Google Play

- [x] Nombre e identificador: «Chispas Mentales», `com.sgrysoft.chispasmentales`. El identificador ya no se puede cambiar
- [x] La llave de firma creada (sección 2.2)
- [ ] La llave **respaldada en dos sitios** (sección 2.2)
- [x] La versión hecha con `tools/release`, y su actualización ensayada (sección 2.3)
- [x] La política de privacidad publicada en su dirección (sección 2.4)
- [x] La app creada en Play Console y sus declaraciones guardadas, con «Contiene anuncios»: **No** (sección 2.5)
- [x] La ficha llena, con sus imágenes (sección 2.5)
- [x] **La llave entregada a Google antes del primer lanzamiento** (sección 2.6)
- [x] Los tres productos creados: Google no deja hasta que se sube un paquete con el permiso de cobro (sección 2.9)
- [ ] La actualización probada en un teléfono que tenga el APK enviado a mano (sección 2.7)
- [ ] Una compra de prueba, en ese mismo teléfono (sección 2.7)
- [x] Publicada: la 1.4.0, el 31 de diciembre de 2026, en https://play.google.com/store/apps/details?id=com.sgrysoft.chispasmentales
- [ ] La condición de comerciante, declarada antes del 1 de febrero de 2027 (sección 2.5)

### Para encender los anuncios del juego

- [ ] La sección 6, en orden, con la política de privacidad y las respuestas de la ficha ya cambiadas

### Para montar el servidor

- [ ] VPS con Ubuntu 24.04 y un dominio que apunte a él (por ejemplo, `api.tudominio.com`)
- [ ] PostgreSQL instalado y ajustado (sección 1.3)
- [ ] `Jwt__Key` generada, y todos los secretos en `/etc/braintrain/braintrain.env` (sección 1.5; nunca en git)
- [ ] API publicada con systemd, nginx y HTTPS (secciones 1.4 a 1.6)
- [ ] `Store:AllowTestReceipts=false` en producción (es el valor por defecto)
- [ ] `Store__TestPlayerIds` solo con los jugadores de prueba, y sin ellos al terminar (sección 4.1)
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
cd legacy/backend/src/BrainTrain.Api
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

### 2.1 Por qué hay una sola llave

Android instala una versión encima de otra, y conserva el avance, solo si se cumplen tres cosas:

1. El mismo identificador: `com.sgrysoft.chispasmentales`.
2. La misma firma.
3. Un número de versión mayor.

La segunda es la que se rompe sin que nadie lo note. Si Google firma con una llave suya, quien instaló el APK que le
mandaste tendría que desinstalar para pasar a la versión de la tienda, y al desinstalar pierde su avance. Por eso **una
sola llave** firma el APK, firma el `.aab` y se le entrega a Google (sección 2.6).

En los comandos, `<llaves>` es la carpeta de la llave y `<versiones>` la de las versiones hechas. Las dos están fuera del
repositorio.

### 2.2 La llave (una vez en la vida de la app)

```bash
node tools/release/new-key.mjs --keys <llaves> \
  --name "CN=Chispas Mentales, OU=Desarrollo, O=SgrySoft, L=Santo Domingo, C=DO"
```

Deja en esa carpeta el almacén, un `.env` con lo que lo abre y un `LEEME.txt`. La clave no se enseña en ningún momento.

> **Copia la carpeta entera en dos sitios fuera de esta computadora antes de seguir.** Sin ella no se puede actualizar la
> app. Nunca va a git.

### 2.3 Hacer una versión

Con todo en un commit, también las preguntas, que viven en su repositorio privado (`content/README.md`):

```bash
node tools/release/build.mjs --keys <llaves> --out <versiones>
```

Corre las pruebas, compila, firma y revisa. Tarda unos 20 minutos y deja una carpeta con el nombre y el número de la
versión (`1.0.0-2`), con dos archivos hechos de la misma compilación:

- El **`.apk`**, para mandarlo a mano.
- El **`.aab`**, para Google Play.

El número lo pone solo, uno más que el último, y lo anota en `tools/release/versions.json`: esa línea va en un commit. Todo
lo que mira, lo que la detiene y cómo se ensaya la actualización antes de entregarla está en `tools/release/README.md`.

> **Un APK enviado a mano nunca puede llevar un número mayor que el de Google Play**: quien lo tenga no volvería a recibir
> nada de la tienda hasta que ella lo alcance.

### 2.4 La política de privacidad

Google la pide en la ficha y dentro del juego, y tiene que estar en su dirección antes de mandar la versión a revisión:
`https://jsmentales.com/privacidad-chispas-mentales/`. Qué dice, y cuándo hay que cambiarla, está en `PRIVACIDAD.md`.

### 2.5 Crear la app y su ficha

1. **Crear app** → nombre: Chispas Mentales; idioma predeterminado: español (Latinoamérica); juego; gratis. Marca las dos
   declaraciones.
2. **Configura tu app.** Se contesta lo que la app trae ese día, no lo que traerá:

   | Tarea | Respuesta de la primera versión |
   |---|---|
   | Política de privacidad | `https://jsmentales.com/privacidad-chispas-mentales/` |
   | Detalles de acceso | **No**: nada pide cuenta. Decir «Sí» obliga a declarar que Google ve gratis también lo que se paga |
   | Creación de cuentas | Mi app no permite que los usuarios creen una cuenta |
   | Eliminación de datos | `https://jsmentales.com/privacidad-chispas-mentales/#borrar` |
   | Anuncios | **No** |
   | Clasificación de contenido | Cuestionario de juego. Las preguntas nombran guerras, vino y puros, y eso se dice: violencia contra personas, solo «se hace referencia»; alcohol y tabaco, «referencia» y «casi nunca». Compras digitales, **Sí**; nada al azar por dinero. Lo demás, **No**. Sale 3+ en América Latina, «Todos» en Estados Unidos y PEGI 3 |
   | Público objetivo | 13 a 15, 16 a 17 y 18 o más. Sin menores de 13 no se aplica la política de familias, y entonces la ficha no puede parecer de una app infantil |
   | Seguridad de los datos | No recopila ni comparte ningún dato |
   | ID de publicidad | **No** |
   | Apps de salud, funciones financieras y programa gubernamental | **No** |

3. **Ficha de la tienda.** Categoría: Juegos → Preguntas y respuestas. Correo: el de la política de privacidad.
   - *Descripción breve (80):* «Preguntas con tren: acierta, engancha vagones y llega a la estación.»
   - *Descripción completa:*

     > Tu tren se mueve con lo que sabes.
     >
     > Cada pregunta gasta un carbón. Si aciertas, enganchas el vagón. Tú escoges de qué vía sale el próximo: música, deporte, historia, cocina, cine, ciencia, mundo, palabras o ingenio. Engancha tres seguidos del mismo tema y se funden en un vagón de oro. Completa el pedido antes de que se acabe el carbón y llegas a la estación.
     >
     > • Más de 750 preguntas escritas en español, con cosas del Caribe y del mundo entero.
     > • Cada respuesta te dice el porqué.
     > • Lo que fallas vuelve otro día, preguntado de otra manera, hasta que lo ganas.
     > • Un vagón de juegos: voltea cartas y encuentra las parejas, en cuatro mundos cada vez más difíciles. Y además, cuentas rápidas, derrumbes y un mentiroso.
     > • Doce estaciones en la Costa de Coco. En la última te espera un loro que dice mentiras.
     > • Un viaje distinto cada día, para compararte con tu gente.
     > • Tu progreso es tuyo: guarda una copia y llévala a otro teléfono.
     > • Se juega sin conexión y sin crear una cuenta.
     > • Sin esperar vidas: si pierdes, sales otra vez cuando quieras.
     >
     > No tiene anuncios. Las compras son opcionales, y ninguna hace falta para avanzar.

     No se promete memoria, inteligencia ni atención: no está probado, y en Estados Unidos multaron a otro juego por decirlo.
     Tampoco se habla de donar, ni aquí, ni en la página de privacidad, ni en el README del repositorio, que el juego enlaza
     desde «Acerca del juego»: la [norma de pagos](https://support.google.com/googleplay/android-developer/answer/9858738)
     de Google no deja que un juego lleve a nadie a pagar fuera de su tienda, tampoco a través de una página que termine en otra
     forma de pago. En 2026 le rechazó una actualización a [AnkiDroid](https://gigazine.net/gsc_news/en/20260902-ankidroid-google-play-policy-violation/)
     por un enlace de donación. El botón «Ver cómo contribuir» está hecho y apagado: solo lo trae una versión compilada con
     `-p:ContributeUrl=https://…`, que no se sube a Google Play.
   - *Imágenes*, todas en `docs/store-assets/`: `icon-512.png`, `feature-1024x500.png` y las ocho de `phone/`, en orden
     (sección 5).
4. **Países:** casi todo el mundo, con Europa. Estados Unidos y Brasil, desde la 1.4.0: allí la app tiene que pedirle a la
   tienda la edad de quien juega
   ([Texas ya; California y Brasil, desde enero de 2027](https://developer.android.com/distribute/age-appropriate-experiences/regional-protections)),
   y esa es la primera que lo hace (sección 6.3). Fuera quedan tres, hasta que tengan lo que piden: Japón,
   [el nombre, el teléfono y la dirección de quien vende](https://support.google.com/googleplay/android-developer/answer/6223646);
   China y Vietnam, una licencia para publicar juegos. A quien ya tiene el APK con una cuenta de Google de uno de esos tres,
   Play no se lo actualiza: solo actualiza lo que está disponible en el país de la cuenta.
5. **Comerciante:** se contesta para toda la cuenta, antes del 1 de febrero de 2027. Con compras y en Europa,
   [la respuesta es «sí»](https://support.google.com/googleplay/android-developer/answer/17594752). Pide un teléfono, que se
   verifica por mensaje y se enseña en la tienda, y muestra la dirección del perfil de pagos: se declara cuando esa sea la
   dirección que se quiere enseñar. Después, cada app lo confirma en «Contenido de la app», con el enlace a sus condiciones
   de uso.

### 2.6 Entregarle la llave a Google, antes del primer lanzamiento

Se hace una vez, al subir la primera versión. Después de lanzarla en producción ya no se puede.

1. Play Console → **Probar y publicar → Prueba interna → Crear nueva versión**.
2. En **Preferencias de firma de apps** escoge **«Exportar y subir una clave desde un almacén de claves Java»**. Las otras
   tres opciones firman con otra llave.
3. Esa pantalla da dos archivos: `pepk.jar` y `encryption_public_key.pem`. Con ellos:

   ```bash
   node tools/release/play-key.mjs --keys <llaves> \
     --pepk <descargas>/pepk.jar --pem <descargas>/encryption_public_key.pem
   ```

4. Sube el archivo que sale. La clave de carga nueva es opcional: sáltala.
5. **Compara.** En **Firma de apps**, la huella SHA-256 del certificado de la clave de firma tiene que ser la que imprimió la
   herramienta. Si es otra, no lances nada: a quien tenga el APK no le serviría la versión de la tienda.

### 2.7 Probar la actualización, y publicar

1. En esa misma versión de la prueba interna, sube el `.aab`. Deja apagada la **Protección automática**: el juego también se
   reparte a mano.
2. Añade tu correo en **Verificadores**, abre el enlace de participación en un teléfono **que tenga el APK enviado a mano** y
   algo jugado, y toca **Actualizar**. Tiene que seguir el mismo avance. No necesita revisión de Google: sale en minutos.
   Con ese correo también en **Administrar cuenta → Prueba de licencia**, las compras salen con una tarjeta de prueba y no
   cobran: compra monedas y el boleto, y cierra la app a mitad de una.
3. **Producción → Crear nueva versión → Añadir de la biblioteca**, la misma. Escoge los países, revisa y lanza. La revisión
   puede tardar unos días. Con la **publicación administrada** encendida, lo aprobado espera hasta que se pulse publicar.
   Enciéndela la primera vez: con productos a la venta, la ficha enseña la
   [dirección completa](https://support.google.com/googleplay/android-developer/answer/13628312) del perfil de pagos.
4. Si Google pide antes una prueba cerrada (12 personas durante 14 días), es porque la cuenta es personal y se creó después
   del 13 de noviembre de 2023.

Quien tiene el APK pasa a la versión de la tienda la primera vez **a mano**: abre la ficha en Google Play y toca
**Actualizar**. Desde ahí se actualiza sola. Las condiciones de Google: https://developer.android.com/google/play/app-updates

### 2.8 Cada versión nueva

Sube `ApplicationDisplayVersion` en `BrainTrain.App.csproj` (por ejemplo, `1.1.0`), haz la versión (2.3), ensáyala, súbela a
la prueba interna y de ahí a producción. Lo ya jugado no se pierde: `tools/release` abre con el juego nuevo el avance de una
versión anterior.

### 2.9 Los productos del juego

La versión de las tiendas vende desde la 1.3.0 (`GameMoney`, sección 6). Se crean en Play Console → Monetizar →
Productos → Productos únicos, cuando ya se subió un paquete con el permiso de cobro, y con estos identificadores exactos. No van en `appsettings.json`: los entrega el propio
juego, sin servidor.

| ID | Nombre | Precio para empezar | Google Play | App Store |
|---|---|---|---|---|
| `coins_300` | 300 monedas | $0.99 | Producto único | Consumible |
| `coins_1000` | 1,000 monedas | $2.99 | Producto único | Consumible |
| `golden_ticket` | Boleto dorado | $2.99 | Producto único | **No consumible** |

En Google Play cada uno lleva **una sola opción de compra**, de tipo «Comprar». La primera que se crea queda marcada como
compatible con versiones anteriores, y así se queda: sin esa marca el producto llega sin precio, y el juego no enseña un
producto sin precio. La compra de varias unidades se deja apagada: el juego entrega una por compra. El precio se pone de una
vez para todos los países, en dólares, y Google lo pasa a cada moneda.

Cada uno lleva su descripción, que Google pide de 50 caracteres o más, y su dibujo, en `docs/store-assets/products/`:

- *300 monedas:* «300 monedas del juego. Úsalas en comodines, colores para tu locomotora o carbón para seguir un viaje.»
- *1,000 monedas:* «1,000 monedas del juego. Úsalas en comodines, colores para tu locomotora o carbón para seguir un viaje.»
- *Boleto dorado:* «Tres ayudas cada día, monedas o carbón, y la locomotora dorada para tu tren. Se paga una sola vez.»

La **clasificación por edad** de los tres es 13+, la del juego. Se pone en «Editar detalles del producto único» → «Impuestos,
cumplimiento y programas», y Google se la enseña a los padres en los estados de Estados Unidos
[cuya ley la pide](https://support.google.com/googleplay/android-developer/answer/16569691).

La [tarifa del 15 %](https://support.google.com/googleplay/android-developer/answer/10632485) de Google se pide aparte, en
«Cuentas de desarrollador asociadas», y solo cuenta desde ese día. Esta cuenta ya la tiene.

### 2.10 La compra en la app (ya implementada)

La cobra la tienda, la entrega el juego y no pasa por ningún servidor. Se cierra en la tienda cuando el juego la entregó y
su progreso ya está guardado en el teléfono. Si algo falla en medio, sigue abierta y el juego la recibe otra vez la próxima
vez que abre. En Debug las compras son de mentira, salvo con `-p:UseStoreBilling=true`.

---

## 3. App Store (iOS)

### 3.1 Requisitos

- Mac con el Xcode que pide .NET 10: hoy, el 26. La versión exacta con la que compila está en `.github/workflows/ci.yml`.
- Cuenta Apple Developer (**$99/año**): https://developer.apple.com.
- En la Mac: `dotnet workload install maui-ios`.

### 3.2 Identidad y perfiles

1. developer.apple.com → Identifiers → App ID `com.sgrysoft.chispasmentales`
   (capability: In-App Purchase).
2. Xcode → Settings → Accounts → tu Apple ID → "Manage Certificates" →
   crea el certificado de distribución (o usa firma automática).

### 3.3 Compilar y subir

```bash
cd mobile/src/BrainTrain.App
dotnet publish -f net10.0-ios -c Release \
  -p:ArchiveOnBuild=true \
  -p:CodesignKey="Apple Distribution: TU NOMBRE (TEAMID)" \
  -p:CodesignProvision="Chispas Mentales AppStore"
# Sube el .ipa con Transporter (App Store Connect → apps de macOS)
```

### 3.4 App Store Connect

1. Crear app → bundle `com.sgrysoft.chispasmentales`, «Chispas Mentales», español (México).
2. Textos: los de la sección 2.5. Capturas: sección 5.
3. **Clasificación por edad:** se contesta el cuestionario completo. La pregunta de los concursos nombra los juegos de
   preguntas y puede subir la edad a 13: lee su definición. El juego de hoy no tiene ligas ni clasificaciones entre
   personas.
4. **No la pongas en la categoría Niños:** ahí no se permiten anuncios de terceros, y el juego los traerá para mayores de 13.
5. **Privacidad:** «No se recogen datos», mientras el juego no tenga anuncios: lo que hace falta para cobrar lo recoge la
   tienda. La dirección de la política es obligatoria.
6. **Compras:** los tres productos de la sección
   2.9: las monedas como *Consumable* y el boleto dorado como *Non-Consumable*. Apple exige que lo comprado para siempre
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
Store__GooglePlay__PackageName=com.sgrysoft.chispasmentales
# Lo que imprima: openssl rand -hex 32
Store__GooglePlay__RtdnToken=PEGA-AQUI

Store__AppStore__IssuerId=TU-ISSUER-ID
Store__AppStore__KeyId=TU-KEY-ID
# Contenido del .p8, con \n en cada salto de línea
Store__AppStore__PrivateKeyP8='-----BEGIN PRIVATE KEY-----\n...\n-----END PRIVATE KEY-----'
Store__AppStore__BundleId=com.sgrysoft.chispasmentales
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

## 5. Icono, pantalla de arranque y capturas

Todo sale de los dibujos del juego. Si cambian el logo, Chispa o las pantallas, se hace otra vez, con el juego servido
(`node game/dev/serve.mjs`):

```bash
# El icono, el de un solo color de Android 13, la pantalla de arranque y los iconos de las tiendas (512 y 1024)
node tools/brand/icons.mjs
# El gráfico destacado de Google Play (1024×500)
node tools/brand/feature.mjs
# Las ocho capturas de Google Play, con su título (1080×1920)
SCALE=3 node game/dev/tour.mjs capturas 360x640 first 5:miss week games
node tools/brand/screens.mjs capturas
# Los dibujos de lo que se vende (512×512), y el tren y los personajes del README
node tools/brand/products.mjs
node tools/brand/readme.mjs
# Las pantallas para Apple, sin título: 6.9 pulgadas (1320×2868) y 6.5 (1284×2778)
SCALE=3 node game/dev/tour.mjs capturas 440x956 first 3 5:miss daily
SCALE=3 node game/dev/tour.mjs capturas 428x926 first 3 5:miss daily
```

Las de las tiendas quedan en `docs/store-assets/`. Los renders de `docs/renders/` son de la primera versión y no sirven.

## 6. Anuncios y compras del juego

El juego trae sus videos con premio y sus compras. Se encienden al compilar, y la versión de las tiendas lleva **solo las
compras**:

| `-p:GameMoney=` | Qué enciende |
|---|---|
| `false`, o nada (también en Debug) | Nada: el juego no se conecta a la tienda ni arranca el SDK de anuncios |
| `videos` | Los videos con premio |
| `true` | Los videos y las compras |

Los videos necesitan además los identificadores de AdMob de esa plataforma. Sin ellos la app ni siquiera lleva el SDK de
anuncios, y con `true` el juego solo vende. Qué da cada cosa está en `game/README.md` («Money»).

### 6.1 Verlo sin tienda ni servidor

- **Sin compilar nada:** en la versión de prueba, «Mi tren» → «Probar anuncios y compras (de mentira)».
- **Con las piezas de verdad del teléfono:** compila en Debug con `-p:GameMoney=true`. Los anuncios son los de prueba de
  Google. Las compras son de mentira y sus precios dicen «(prueba)», pero se portan como las de verdad: lo pagado queda
  abierto hasta que el juego lo entrega, y el boleto dorado se recupera. Con `-p:UseStoreBilling=true` además, compra en
  la tienda.

### 6.2 Encenderlo, en orden

1. Los tres productos de la sección 2.9.
2. Los videos, cuando la app ya esté publicada. Antes se comprueba que la cuenta puede entrar en AdMob, que es la red que la
   app trae hoy:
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

   Van en `properties` de `tools/release/release.json`, que es de donde `build.mjs` toma las opciones de una versión. Ese
   archivo también lista los permisos que la app puede llevar: las compras añaden dos (`com.android.vending.BILLING` y
   `ACCESS_NETWORK_STATE`), y los anuncios, varios.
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
- **La edad que sabe la tienda.** Donde la ley obliga a Google Play a decírsela a las apps, el juego se la pregunta cada vez
  que abre ([Play Age Signals](https://developer.android.com/google/play/age-signals/overview)). Solo vende si la tienda dice
  que tiene 13 años o más: si dice menos, si todavía no la ha comprobado o si no contesta, no se ofrece nada, y lo que ya se
  pagó se entrega igual. En los demás lugares ni la pide, porque a la persona le saldría una pregunta, y vale lo que ella
  misma le dijo al juego. Las condiciones de Google prohíben usarla para anuncios o estadísticas: el juego no la guarda ni la
  manda a ningún sitio.
- **Lo pagado llega.** El juego solo entrega lo que la tienda dice que está cobrado, y la compra se cierra cuando el
  progreso ya está guardado en el teléfono. Si algo falla en medio, el juego la recibe otra vez la próxima vez que abre.
  Google devuelve el dinero de lo que pasa tres días sin cerrarse.
- **Los videos.** El que se vio hasta ganar el premio se paga siempre. Si Android cierra mientras tanto la página del
  juego, o la app entera, el premio llega la próxima vez que se abre.
- **Lo que no hace.** Sin servidor, nadie comprueba el recibo ni le quita el boleto dorado a quien la tienda le devolvió
  el dinero. En Europa y el Reino Unido, los anuncios a adultos necesitan un formulario de consentimiento, que el
  complemento de anuncios solo trae con licencia (`-p:AdMobLicense`).

---

## 7. Pagos: Google Pay / Play Billing, suscripciones y PayPal

### 7.1 ¿"Google Pay" o "Play Billing"?

Para **bienes digitales dentro de la app** (monedas, el boleto dorado, Premium) Google **obliga** a usar **Google Play
Billing**, no la API de Google Pay, que es para bienes físicos y servicios. «Pagar con Google» le sale solo al usuario
dentro de Play Billing, con sus tarjetas guardadas. El juego ya compra así (secciones 2.9 y 2.10).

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
   (`dotnet run` en `legacy/backend/src/BrainTrain.Api`). El portal no crea cuentas y la base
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

> Nota de políticas: vender bienes digitales por web (portal) es válido; lo que las tiendas prohíben es ofrecer *dentro de
> la app* enlaces para pagar por fuera. La app de hoy no trae ninguno.

## 8. Notificaciones push (FCM), panel admin y CI

### 8.1 Push con Firebase Cloud Messaging (ya implementado en el servidor)

El backend trae la integración FCM HTTP v1 completa (`FcmPushSender`) y un
barrido diario que avisa a quien tiene la **racha en riesgo** (jugó ayer, hoy
no; el día cambia a medianoche de Santo Domingo). La hora del aviso va en UTC:
23 son las 7 p.m. en Santo Domingo. Para activarlo:

1. https://console.firebase.google.com → crea el proyecto y agrega la app
   Android (`com.sgrysoft.chispasmentales`).
2. Configuración del proyecto → Cuentas de servicio → **Generar clave privada**
   (JSON de service account).
3. En `/etc/braintrain/braintrain.env` (sección 1.5), con el JSON completo en una sola línea:

```ini
Push__ServiceAccountJson='{"type":"service_account", ... }'
Push__StreakReminderEnabled=true
Push__StreakReminderHourUtc=23
```


La app de hoy no recibe avisos: esa parte salió con las pantallas de la primera versión.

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

`.github/workflows/ci.yml` corre en cada PR y en cada push a `master`: pruebas del backend con SQLite y con PostgreSQL (ahí
se prueban las migraciones), de la app, del juego, de las herramientas de publicación y de la página de pagos, y la app de
Android compilada como la de la tienda.

A mano (Actions → CI → *Run workflow*) hace además dos cosas:

- Guarda el APK 3 días. Lo firma una llave de prueba: no actualiza a la app de la tienda ni ella lo actualiza a él.
- Compila para iOS (simulador), si marcas la casilla «ios». Con el repositorio privado, un minuto de Mac cuesta como diez de
  Linux y los gratuitos son pocos: márcala antes de publicar en el App Store y después de tocar `mobile/` o las versiones de
  .NET.

De ahí no sale ninguna versión para las tiendas: se hacen en la computadora del dueño (sección 2.3), y la llave no va a
GitHub.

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
