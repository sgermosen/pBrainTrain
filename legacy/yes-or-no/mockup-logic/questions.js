// The questions of the mock-up: four folders of three. Nobody needs to know anything, only to read and think.
//   text, ask  what the bird says; the question itself goes in `ask`
//   clue       the words that gave it away: the verdict shows them marked
//   answers    [text, caption]: the right one has no caption, and each wrong one has its own, about that very trap
//   says       what each bird answers to a wrong one. It has to work with every wrong answer of the question
// Rules: only one answer is possible, one line explains it, and the joke is on the answer, never on how a person is.
const FOLDERS = [
  { id: 'read', name: 'Lee bien', color: '#FF7566', need: 2, prize: 'glasses', won: 'Se ganó unas gafas. Ahora sí lee.', questions: [
    { text: 'Un gallo pone un huevo en la punta del techo.', ask: '¿Para qué lado rueda?', clue: 'Un gallo',
      answers: [['A la derecha', '¡El gallo puso un huevo!'], ['Depende del viento', '¡Gallo ponedor, y con viento!'], ['A ninguno']],
      why: 'Los gallos no ponen huevos.',
      says: { pio: 'Es mi papá. Créeme que no pone huevos.', rosa: 'Los huevos los pongo yo, mi amor. Él, ni la mesa.', paco: 'Gallo. Decía gallo.' } },
    { text: 'El papá de Ana tiene cinco hijas: Lala, Lele, Lili, Lolo y…', ask: '¿Cómo se llama la quinta?', clue: 'El papá de Ana',
      answers: [['Ana'], ['Lulú', '¡Te olvidaste de Ana!']],
      why: 'Es el papá de Ana. La quinta es ella.',
      says: { pio: 'Está en la primera línea, saludándote.', rosa: 'La nombraron primero, y ni así.', paco: 'El papá de Ana. De Ana.' } },
    { text: 'Manejas un autobús vacío. En la primera parada suben diez personas. En la segunda bajan tres y suben cinco.', ask: '¿De qué color son los ojos del chofer?', clue: 'Manejas',
      answers: [['No se puede saber', '¡Pero si manejas tú!'], ['Como los míos']],
      why: 'Lo manejas tú. Los ojos del chofer son los tuyos.',
      says: { pio: 'Ibas al volante y contando gente. Yo me bajo.', rosa: '¿Y tú manejas así? Yo sigo a pie.', paco: 'Frena.' } },
  ] },
  { id: 'sense', name: 'Sentido común', color: '#FFAE2B', need: 2, prize: 'pencil', won: 'Se ganó un lápiz para la oreja. Impone.', questions: [
    { text: 'Tienes un solo fósforo, una vela y una fogata.', ask: '¿Qué enciendes primero?', clue: 'un solo fósforo',
      answers: [['La vela', '¿Con la mirada?'], ['El fósforo'], ['La fogata', '¿Soplándole?']],
      why: 'Sin encender el fósforo no enciendes nada más.',
      says: { pio: 'Cuéntame cómo la prendiste. Tengo tiempo.', rosa: 'Así cocinaba mi primer marido.', paco: 'Tenías un fósforo.' } },
    { text: '', ask: '¿Cuántos meses tienen 28 días?', clue: 'tienen',
      answers: [['Uno', '¿Y enero qué?'], ['Depende del año', '¡Ni el año te salva!'], ['Los doce']],
      why: 'Todos llegan al día 28. Casi todos siguen de largo.',
      says: { pio: 'Enero te manda saludos. Él también los tiene.', rosa: 'Dile eso al que me cobra la renta.', paco: 'Los demás también.' } },
    { text: 'Estás durmiendo. A las tres de la mañana tocan a la puerta y te piden un vaso de leche.', ask: '¿Qué abres primero?', clue: 'Estás durmiendo',
      answers: [['Los ojos'], ['La puerta', '¡Llegaste sin despertarte!'], ['La nevera', '¡Ni en sueños dejas de comer!']],
      why: 'Estabas durmiendo. Lo primero que se abre son los ojos.',
      says: { pio: 'Despiértate primero. Después hablamos.', rosa: 'Con los ojos cerrados, a esa hora y sin preguntar quién es.', paco: 'Estabas durmiendo.' } },
  ] },
  { id: 'numbers', name: 'Números', color: '#22B79A', need: 2, prize: 'beard', won: 'Le salió barba de tanto pensar.', questions: [
    { text: '', ask: '¿Qué pesa más: un kilo de plumas o un kilo de hierro?', clue: 'un kilo',
      answers: [['Un kilo de hierro', '¡Un kilo es un kilo!'], ['Pesan lo mismo'], ['Un kilo de plumas', '¡Tanto pensar para esto!']],
      why: 'Las dos cosas pesan un kilo.',
      says: { pio: 'Las plumas eran mías y me ofendí.', rosa: 'Con esa balanza no me vendas nada.', paco: 'Un kilo. Y un kilo.' } },
    { text: 'Tres gallinas ponen tres huevos en tres días.', ask: '¿Cuántas gallinas hacen falta para tener cien huevos en cien días?', clue: 'en cien días',
      answers: [['Tres'], ['Cien', '¡97 gallinas de más!']],
      why: 'Entre las tres ponen un huevo al día. En cien días, cien.',
      says: { pio: 'Ahora tengo 97 tías nuevas.', rosa: '¿Y quién les da de comer a las otras 97?', paco: 'Con tres bastaba.' } },
    { text: 'Un ladrillo pesa un kilo más medio ladrillo.', ask: '¿Cuánto pesa el ladrillo?', clue: 'más medio ladrillo',
      answers: [['Un kilo', '¡Se perdió medio ladrillo!'], ['Kilo y medio', '¡Te cayó encima!'], ['Dos kilos']],
      why: 'Si medio ladrillo pesa un kilo, el entero pesa dos.',
      says: { pio: 'Ese ladrillo te estaba esperando.', rosa: 'Tú a mí no me levantas una pared.', paco: 'Dos. Dos kilos.' } },
  ] },
  { id: 'steps', name: 'Paso a paso', color: '#8B5CF6', need: 3, prize: 'cap', won: 'Se graduó. Y tú también.', questions: [
    { text: 'Vas en una carrera y pasas al que va segundo.', ask: '¿En qué puesto quedas?', clue: 'al que va segundo',
      answers: [['Primero', '¡Te colgaste el oro!'], ['Segundo'], ['Tercero', '¡Lo pasaste para atrás!']],
      why: 'Ocupas el puesto que él tenía.',
      says: { pio: 'El que va primero ni se enteró.', rosa: 'Ese escalón del podio no es el tuyo, mi amor.', paco: 'Quedas donde estaba él.' } },
    { text: 'María tiene cuatro hermanos. Cada uno de ellos tiene una sola hermana.', ask: '¿Cuántos hijos son en total?', clue: 'una sola hermana',
      answers: [['Ocho', '¡Le inventaste tres hermanas!'], ['Cinco']],
      why: 'La hermana de los cuatro es la misma: María.',
      says: { pio: 'Su mamá se acaba de enterar.', rosa: '¿Y dónde van a dormir esas tres muchachas?', paco: 'María. Siempre fue María.' } },
    { text: 'Un caracol sube una pared de diez metros. Cada día sube tres y cada noche resbala dos.', ask: '¿Qué día llega arriba?', clue: 'Cada día sube tres',
      answers: [['El día 8'], ['El día 10', '¡Dos días más en la pared!']],
      why: 'El día 8 amanece en el metro siete, sube tres y ya llegó.',
      says: { pio: 'Ya estaba arriba. Te esperó dos días.', rosa: 'Dos días de más ahí colgado, el pobre.', paco: 'Ya había llegado.' } },
  ] },
];

// What each bird says outside the questions
const VOICE = {
  pio: { warns: 'el pollito burlón', hello: 'Son fáciles. Si las piensas.', hasty: 'Ni la leíste. Yo tampoco leería con esa prisa.',
    right: ['Bueno. Una.', 'Esa te la sabías.', 'Ok, esa no me la esperaba.'], lost: 'Respira, lee y vuelve. Yo de aquí no me muevo.', won: 'Está bien. Te subestimé.', all: 'Ya no tengo por dónde agarrarte.' },
  rosa: { warns: 'la gallina burlona', hello: 'Léela dos veces, mi amor.', hasty: '¿Y esa prisa? ¿Dejaste algo en la estufa?',
    right: ['Mira qué cabecita.', 'Así es, mi amor.', 'En esa se cayó mi cuñado.'], lost: 'Tómate un cafecito y vuelve.', won: 'Yo siempre lo dije. Bueno, casi siempre.', all: 'Se lo voy a contar a todo el barrio.' },
  paco: { warns: 'el pato burlón', hello: 'Lee.', hasty: 'Perdón. Yo nunca me río.',
    right: ['Bien.', 'Correcto.', 'Hm. Bien.'], lost: 'Otra vez.', won: 'Aceptable.', all: 'Me quitaría el birrete. Pero me gusta.' },
};
