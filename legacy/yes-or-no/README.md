# Dos juegos que se burlan de ti

Dos juegos de preguntas cortas con la misma gracia: si fallas, un personaje se burla; si aciertas, te premia. Los temas vienen en carpetas cerradas que se abren a medida que ganas.

- **«¿Sí o no?»**: un dato, y solo se contesta sí o no. Sale de una app que se hizo a mano en 2019.
- **«Piénsalo bien»**: lógica y sentido común. No hay que saber nada: hay que leer y pensar.

Los dos nombres son de trabajo.

> **Pendiente con fecha: se construyen después de mayo de 2027.** Hasta entonces, aquí solo se guardan ideas y maquetas.

| Qué hay | Para qué |
|---|---|
| `mockup/index.html` | La maqueta de «¿Sí o no?». Se abre con doble clic, sin instalar nada ni tener internet. |
| `mockup-logic/index.html` | La maqueta de «Piénsalo bien». Igual: doble clic. |
| `app/` | El código de 2019, en Xamarin.Forms. Es de consulta: no compila. |

## Para quien lo retome

Esta página basta para empezar. Primero juega las dos maquetas (unos cinco minutos); después lee esto.

**Lo que ya está decidido** (Starling, 29 de diciembre de 2026)

- El concepto gusta: preguntas rápidas, carpetas que se abren, burla y premio.
- **Los personajes de `mockup/` no gustan: se cambian todos.**
- **La maqueta de «Piénsalo bien» (`mockup-logic/`) no gustó.** La idea del juego sigue en pie; de cómo se ve no hay nada aprobado. Se retoma cuando llegue su fecha.
- La burla no se anuncia a cada rato. Se dice una vez y queda claro: «¿Contestas sin pensar? Te sale el pollito burlón».

**Lo que falta decidir**

1. Qué no gustó de `mockup-logic/`: el dibujo, las preguntas, la manera de jugar o todo. Se pregunta antes de tocarla.
2. Quién se burla. Los tres que salen ahí (**Pío**, el pollito que todo lo sabe; **Doña Rosa**, la gallina del barrio; y **Paco**, un pato que nunca se ríe) sirven para conversar, no como base.
3. Los nombres de los juegos.
4. Si son dos apps, una con dos modos, o modos de Chispas Mentales.

**Por dónde empezar**

1. Traer dos o tres personajes de estilos distintos entre sí y esperar a que uno guste, antes de armar más pantallas. El elenco de Chispas Mentales (`game/js/art/`) sí gusta, pero dibujar como él no bastó en `mockup-logic/`.
2. Escribir 40 preguntas de «Piénsalo bien» con sus burlas. Las maquetas repiten siempre las mismas, y así la burla pierde la gracia al segundo día.
3. Llevarlo al teléfono con lo que ya existe en este repositorio: `mobile/` (la app que carga un juego web), `tools/release/` (firmar y ensayar una actualización) y `content/` (datos comprobados, cada uno con su verdad y su mentira, para «¿Sí o no?»).

**Las reglas**

- **La burla va a la respuesta, nunca a cómo es la persona.** Además de ser lo correcto, las tiendas y las redes castigan lo que parezca acoso.
- Cada respuesta mala tiene su propia burla. En estas preguntas se sabe por qué cayó la persona, y ahí está el chiste.
- Una sola respuesta posible, explicada en una línea. En «Piénsalo bien», nada que dependa de saber datos.
- Sin vidas, sin esperas y sin anuncios que corten la partida: si pierdes, juegas otra vez.
- No se dice que el juego vuelve a nadie más inteligente.
- Todo propio: ni memes, ni series, ni sonidos de otros autores.

## «Piénsalo bien»: cómo funciona la maqueta

Cuatro carpetas de tres preguntas: Lee bien, Sentido común, Números y Paso a paso. Se pasa con dos aciertos; la última pide los tres.

- Si fallas, sale la burla de esa trampa, lo que te dice el personaje y la pregunta otra vez, con las palabras que lo decían marcadas en amarillo.
- Si fallas en menos de dos segundos, te dice en cuánto tiempo la «leíste».
- Cada carpeta ganada vuelve más sabio al personaje: gafas, lápiz en la oreja, barba y birrete.

| Archivo | Qué trae |
|---|---|
| `questions.js` | Las preguntas, sus burlas y lo que dice cada personaje. Para agregar una pregunta basta con este archivo. |
| `cast.js` | Los tres personajes, con seis posturas y los cuatro premios. |
| `index.html` | Las pantallas, los sonidos y el orden del juego. |

## «¿Sí o no?»: cómo funciona la maqueta

Cinco carpetas (Animales, Comida, Tele y cine, Deportes, Historia) con 40 datos ya comprobados del juego principal. Cada dato sale unas veces como es y otras cambiado por su mentira, así que son 80 preguntas.

- Cada partida trae cinco preguntas. Se pasa con 3, 3, 4, 4 y 5 aciertos, según la carpeta.
- Si aciertas, de un huevo nace un pollito. Si fallas, queda un huevo frito y sale una de las seis burlas.
- Siempre se dice la respuesta y su porqué.

### De dónde salió: la app de 2019

- Una pantalla de carpetas con tres estados: cerrada, abierta y ganada. Para abrir una había que ganar la anterior.
- Cada pregunta llevaba una animación, un sonido y dos animaciones para contestar: la del sí y la del no. Todo salía de un archivo, `app/QestionaryApp/document.json`.
- Ganar daba 10 puntos. Si fallabas, esperabas 5 minutos o pagabas 10 puntos para volver a entrar; ver un anuncio daba otros 10.

La maqueta conserva las carpetas, el sí y el no animados, la burla y el premio. Deja fuera la espera y los anuncios.

**Lo que no está aquí:** las imágenes y los sonidos de 2019, porque son de otros autores (series, películas, pegatinas y un video) y este repositorio es público. Tampoco los identificadores de anuncios: en el código quedan los de prueba, que Google publica para todos.

## Ideas sueltas

- **Videos de burla para una página**, con mundos y puntajes: una pregunta en la que casi todos caen, el tiempo corriendo y el personaje riéndose de la respuesta. Se ve después de los juegos.
- **Un puntaje para compartir** al terminar cada carpeta, que haga caer a los amigos.
- Antes de empezar, mirar los juegos parecidos que ya existen: The Moron Test, Stupid Test!, Dumb Test! y Brain Test: Tricky Puzzles.
