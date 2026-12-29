// Costa de Coco, station by station. Each one brings a single new thing. The boards were chosen with bots
// (game/dev/bots.mjs) and test/world.test.js guards them: coal is the fewest questions of a flawless run plus the
// spare, taking what the order asks for is enough to arrive, and thinking ahead is what earns the stars and, in the
// brave ones, the way in.
//
// lanes: wagons of each siding, front first (shorthand in core/yard.js). bag: what refills them.
// ask: difficulty of the questions, 1 to 5. brave: a hard station, and it says so. inspector: Don Soleno comes.
export const STATIONS = [
  // Three of the same topic: the first golden wagon arrives before the first minute is over.
  { number: 1, title: 'Boca de Coco', type: 'yard', ask: 1, coal: 5, spare: 2, need: { any: 3 }, lanes: ['S S S M W'],
    says: ['chispa', 'Toca el vagón y responde. Así de fácil.', '¡Qué buen equipo hacemos!'] },
  { number: 2, title: 'Playa Acertijo', type: 'yard', ask: 1, coal: 6, spare: 2, need: { any: 4 }, lanes: ['S D M W', 'M W S D'],
    says: ['tata', 'Mándame cuatro, mi amor, de lo que aparezca.', '¡Ay, qué rápido! Ven acá, que te sirvo un plato.'] },
  // The two free places are the Deporte that cover the third Música: then there is one in front of every siding.
  { number: 3, title: 'El Cruce', type: 'yard', ask: 1, coal: 7, spare: 2, need: { musica: 3, any: 2 }, lanes: ['D D M M', 'M W S W', 'M S M D'], bag: 'M S D W',
    says: ['guirero', 'Tres de Música, que se me enfría la fiesta. Si van seguidos, te los pago en oro.', '¡Ahora sí hay fiesta! ¡Suelta la güira!'] },
  { number: 4, title: 'Paso de la Brisa', type: 'rocks', waves: 3, picks: 3,
    says: ['soleno', 'Se cayó medio cerro. Quita solo lo que yo te diga.', 'Vía despejada. Lo anoto en mi libreta.'] },
  // Serving the two of Sabor first and moving one Música leaves a Palabras at the front of every siding.
  { number: 5, title: 'Puerto Refrán', type: 'yard', ask: 1, coal: 8, spare: 2, need: { palabras: 3, sabor: 2 }, lanes: ['S P M P', 'P S M W', 'S M P P'], bag: 'P S M P S W', inspector: true,
    says: ['refran', 'Palabra dada, palabra cargada.', 'A buen maquinista, pocas palabras bastan.'] },
  { number: 6, title: 'Cayo Cuentas', type: 'till', goal: 8, seconds: 60, marks: [12, 15],
    says: ['cajera', 'Aquí se cobra rápido. ¿Cuánto es?', '¿Y si te quedas con el turno de la tarde?'] },
  // A Ciencia covers two Pantalla: whoever takes it before the one in front has the three in a row.
  { number: 7, title: 'Ensenada Merengue', type: 'yard', ask: 1, coal: 7, spare: 2, need: { any: 5, gold: 1 }, lanes: ['W C V C', 'C V V V', 'V I C C'], bag: 'V C W I', inspector: true,
    says: ['diva', 'Yo solo viajo en vagón de oro, cariño.', 'Por fin alguien con clase.'] },
  // A Sabor that nobody asked for covers a Deporte and a double: in a row they are gold, and with the other double they are the five.
  { number: 8, title: 'El Diamante', type: 'yard', brave: true, ask: 2, coal: 7, spare: 1, need: { deporte: 5, mundo: 2 }, lanes: ['S D D2 S', 'D2 W S D', 'W D D S2'], bag: 'S D W',
    says: ['manager', 'Cinco de Deporte y dos de Mundo, que hoy juega la selección.', '¡Jonrón! Te quiero en mi equipo.'] },
  { number: 9, title: 'Punta Lucero', type: 'pairs', goal: 8, seconds: 60, marks: [10, 13],
    says: ['farero', 'Date prisa, que dentro de poco apago la luz.', 'Llegaste a tiempo. Ahora sí, a dormir.'] },
  // The three Historia that cover the chests are the gold: all three go before the first chest.
  { number: 10, title: 'Cueva del Pirata', type: 'yard', ask: 1, coal: 7, spare: 2, need: { chest: 2, gold: 1 }, lanes: ['H Cg W I', 'H H Cg C', 'C C H H'], bag: 'H C W I', inspector: true,
    says: ['pirata', 'Un vagón de oro y dos cofres. No mires dentro, que es mi merienda.', '¡Mis galletas! Digo… ¡mi tesoro!'] },
  // The chest rides in a Mundo: with the double, two questions give the three of Mundo, the chest and gold, and leave a Música in front.
  { number: 11, title: 'El Faro', type: 'yard', brave: true, ask: 2, coal: 6, spare: 1, need: { mundo: 3, musica: 2, chest: 1 }, lanes: ['S Wg M M', 'W2 M M S', 'D W M2 S'], bag: 'W M S W M D', inspector: true,
    says: ['capitana', 'Tres de Mundo, dos de Música y un cofre. Así no me duermo en la guardia.', '¡A la orden! Guardia salvada.'] },
  { number: 12, title: 'Gran Estación', type: 'boss', boss: 'embuste', win: 6, lose: 3, rounds: 10,
    says: ['embuste', 'Yo nunca miento. Esa fue la primera.', 'Me voy… pero yo también gané, ¿eh?'] },
];

/** The nine topics, as the customers call them. */
export const NAMES = { sabor: 'Sabor', musica: 'Música', deporte: 'Deporte', mundo: 'Mundo', palabras: 'Palabras', ingenio: 'Ingenio', ciencia: 'Ciencia', historia: 'Historia', pantalla: 'Pantalla' };

/** The same five questions for everybody, once a day. One of them, the player chooses which, counts as two. */
export const DAILY = { title: 'Expreso del día', questions: 5, points: 6, hardest: 3 };

/** Up to this station the sidings say why their wagon is a good choice; after that, choosing is the game. */
export const HINTS_UNTIL = 4;

/** What was missed in a lost ride comes in the next one, the last ones only. */
export const MISSED_BACK = 3;

/** What each loss from the second on adds to a station against the clock. */
export const EXTRA_SECONDS = 15;

/** The first ride that reaches its end makes the day, won or lost. This many make a great one. */
export const GREAT_DAY = 3;
/** After this many the game itself offers to leave it here for today, once. The first day has more to discover. */
export const DAY_LIMIT = 5;
export const FIRST_DAY_LIMIT = 10;
/** Days without playing after which the train goes easy on whoever comes back. */
export const LONG_AWAY = 3;

/** Coins come only from first times and from steel: repeating an easy station pays nothing. */
export const COINS = { arrive: 10, boss: 50, star: 5, steel: 10, inspector: 5 };

/**
 * Each tool arrives as a gift with the problem that it solves. The joker is `whistle` in the code because that is its
 * name in the progress of every player: in the first versions it was one, and removed two options.
 */
export const TOOLS_FROM = { whistle: { station: 2, gift: 3 }, brake: { station: 8, gift: 2 }, shunt: { station: 10, gift: 2 } };
export const TOOLS_PER_RUN = 3;
/** A joker leaves this many options at least. */
export const OPTIONS_LEFT = 2;
export const PRICES = { whistle: 30, brake: 80, shunt: 50 };
export const PAINTS = [
  { key: 'uva', name: 'Uva', price: 0 }, { key: 'fresa', name: 'Fresa', price: 150 }, { key: 'menta', name: 'Menta', price: 250 },
  { key: 'mango', name: 'Mango', price: 400 }, { key: 'cielo', name: 'Cielo', price: 600 }, { key: 'noche', name: 'Medianoche', price: 900 },
  { key: 'dorada', name: 'Dorada', ticket: true },
];

/**
 * A ride that ran out of coal goes on with some more, once: what the best way still needs and a little to spare. If
 * that is over `reach`, it is better to begin again. Whoever fell short without a single miss gets it for nothing.
 */
export const RESCUE = { price: 60, spare: 2, reach: 4 };

/**
 * What is sold for money, by the names that the stores know. Nobody needs any of it to go on. The prices are the
 * store's: the game only shows them.
 */
export const PRODUCTS = { coins_300: { coins: 300 }, coins_1000: { coins: 1000 }, golden_ticket: { ticket: true } };
/** A video that the player asks for gives one of these, so many times a day. The golden ticket gives them without the video. */
export const HELPS_PER_DAY = 3;
export const HELP_COINS = 25;
/** Under the first age there are neither videos nor purchases. */
export const AGES = { teen: 13, adult: 18 };
