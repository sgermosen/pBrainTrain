# ¿Sí o no?: el juego que se burla de ti

Un juego de preguntas simple y tonto a propósito. Sale una pregunta y solo se contesta sí o no: si fallas, un pollito se burla; si aciertas, te premia. Hay carpetas de temas cerradas que se abren a medida que ganas. La primera versión se hizo a mano en 2019; aquí están su código, una maqueta nueva que se puede jugar y las dos ideas que salen de ella.

> **Pendiente con fecha: después de mayo de 2027** se retoman las dos ideas del final de esta página, «¿Sí o no?» y «Piénsalo bien» (los dos nombres son de trabajo).

| Qué hay | Para qué |
|---|---|
| `mockup/index.html` | La maqueta. Se abre con doble clic: no hay que instalar nada ni tener internet. |
| `app/` | El código de 2019, en Xamarin.Forms. Es un archivo de consulta: no compila. |

## La maqueta

Cinco carpetas (Animales, Comida, Tele y cine, Deportes, Historia) con 40 datos ya comprobados del juego principal. Cada dato sale unas veces como es y otras cambiado por su mentira, así que son 80 preguntas.

- Cada partida trae cinco preguntas. Se pasa con 3, 3, 4, 4 y 5 aciertos, según la carpeta.
- Si aciertas, de un huevo nace un pollito. Si fallas, queda un huevo frito y sale una de las seis burlas.
- Cada carpeta ganada le pone algo al pollito: gafas, corbatín, capa, medalla y corona.
- Siempre se dice la respuesta y su porqué. Si pierdes, vuelves a jugar enseguida.

Los pollitos, las burlas y los sonidos son propios.

## Cómo era el de 2019

- Una pantalla de carpetas en dos columnas, con tres estados: cerrada, abierta y ganada. Para abrir una había que ganar la anterior.
- Cada pregunta llevaba una animación en el centro, un sonido y dos animaciones para contestar: la del sí y la del no.
- Cada carpeta decía cuántas preguntas tenía y cuántas había que acertar (3 con 2, 3 con 3, 2 con 2). Todo salía de un archivo, `app/QestionaryApp/document.json`.
- Ganar daba 10 puntos y dejaba seguir. Si fallabas, esperabas 5 minutos o pagabas 10 puntos para volver a entrar; ver un anuncio, uno por hora, daba otros 10.

La maqueta conserva las carpetas, el sí y el no animados, la burla y el premio. Deja fuera la espera y los anuncios.

## Lo que no está aquí

- **Las imágenes y los sonidos de 2019.** Son de otros autores (series, películas, pegatinas y un video), y este repositorio es público. Se guardan aparte y no se usan en nada que se publique.
- **Los identificadores de anuncios.** En el código quedan los de prueba, que Google publica para todos.
- Por eso, y porque Xamarin.Forms dejó de tener soporte en 2024, `app/` se lee pero no se compila.

## Ideas para después de mayo de 2027

### 1. «¿Sí o no?», la competencia propia

Hacer de la maqueta un juego completo, aparte de Chispas Mentales y con su propio nombre.

- **Lo que lo hace distinto:** no castiga con esperas ni con vidas. Castiga con risa, y dan ganas de fallar para ver la siguiente burla.
- **Lo que falta decidir:** el nombre, si es una app aparte o un modo del juego principal, y cuántas burlas hacen falta para que no se repitan en una semana.
- **Lo que ya sirve:** los datos comprobados de `content/`, que traen su verdad y su mentira, y la app que lleva el juego al teléfono.

### 2. «Piénsalo bien», de lógica y sentido común

El mismo pollito y las mismas carpetas, pero aquí no hay que saber nada: hay que pensar. Son preguntas de lógica pura o de sentido común, de las que se fallan por contestar rápido.

**La regla que la hace graciosa: cada respuesta mala tiene su propia burla.** En estas preguntas se sabe por qué cayó la persona, así que la burla va con la trampa.

```text
┌────────────────────────┐   ┌────────────────────────┐   ┌────────────────────────┐
│  huevos: o o o o o     │   │  huevos: o x o o o     │   │   ¡LO PENSASTE!        │
│                        │   │ ┌────────────────────┐ │   │                        │
│ «Pasas al que va       │   │ │  TE COLGASTE EL ORO│ │   │   (el pollito se quita │
│  segundo. ¿En qué      │   │ │  (el pollito, con  │ │   │    el birrete y te     │
│  puesto quedas?»       │   │ │   medalla de plata)│ │   │    lo pone)            │
│                        │   │ │  Y ERA DE PLATA    │ │   │                        │
│   (pollito con lupa)   │   │ └────────────────────┘ │   │                        │
│                        │   │ Quedas segundo: ocupas │   │  Se abrió «Números»    │
│ [Primero]  [Segundo]   │   │ el puesto que él tenía.│   │                        │
│ [Tercero]              │   │ [ Ya, ya. Siguiente ]  │   │  [ Abrir ]             │
└────────────────────────┘   └────────────────────────┘   └────────────────────────┘
        pregunta                       burla                        premio
```

| Carpeta | Pregunta | Respuesta | Si cae en… | El pollito le dice |
|---|---|---|---|---|
| Lee bien | Un gallo pone un huevo en la punta del techo. ¿Para qué lado cae? | Para ninguno: los gallos no ponen huevos. | «A la derecha» | Es mi papá. Créeme que no pone huevos. |
| Lee bien | El papá de Ana tiene cinco hijas: Lala, Lele, Lili, Lolo y… | Ana. | «Lulu» | Ana está en la primera línea, saludándote. |
| Sentido común | Tienes un solo fósforo, una vela y una hoguera. ¿Qué enciendes primero? | El fósforo. | «La vela» | ¿Con la mirada? |
| Sentido común | ¿Cuántos meses tienen 28 días? | Los doce. | «Uno» | Enero te manda saludos. Él también los tiene. |
| Números | ¿Qué pesa más: un kilo de plumas o un kilo de hierro? | Pesan lo mismo. | «El hierro» | Las plumas son mías y me ofendí. |
| Números | Tres gallinas ponen tres huevos en tres días. ¿Cuántas ponen cien huevos en cien días? | Tres. | «Cien» | Contrataste 97 gallinas de más. |
| Números | Un ladrillo pesa un kilo más medio ladrillo. ¿Cuánto pesa? | Dos kilos. | «Kilo y medio» | Te cayó encima. |
| Órdenes | Pasas al que va segundo en una carrera. ¿En qué puesto quedas? | Segundo. | «Primero» | Te colgaste el oro, y era de plata. |

- **Cómo se juega:** dos o tres respuestas por pregunta, sin reloj. Si alguien contesta en menos de dos segundos y falla, la burla lo dice: «Ni la leíste».
- **El premio:** el pollito empieza despeinado y termina de sabio: lupa, lápiz en la oreja, pizarra, birrete y barba.
- **Las reglas de las preguntas:** una sola respuesta posible, que se explica en una línea; nada que dependa de saber datos; nada que se burle de cómo es una persona, solo de lo que contestó.
- **Por dónde empezar:** 40 preguntas y sus burlas sobre esta misma maqueta. Cambian el archivo de preguntas y los dibujos; las carpetas, los huevos y los premios ya están hechos.
