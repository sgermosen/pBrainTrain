// The boards of «Vía libre», the line that goes on after the last station. The bots chose them (dev/boards.mjs) and
// test/world.test.js guards them: following the order is enough to arrive, thinking ahead earns the stars and, in the
// brave ones (one of each five), the way in. The line above each board is the idea it hides.
export const BOARDS = [
  // One Ciencia more than the order asks makes gold, and leaves an Ingenio in front of every siding.
  { ask: 1, coal: 8, spare: 2, need: { ingenio: 3, ciencia: 2 }, lanes: ['I H H I', 'C I C H', 'C C I W'], bag: 'I C I H C W' },
  // The two Música of the order have no third in sight, and the Historia have four: the gold is theirs.
  { ask: 1, coal: 8, spare: 2, need: { musica: 2, historia: 2, gold: 1 }, lanes: ['M M H C', 'C H I M', 'C H H H'], bag: 'M H C I' },
  // Behind the Mundo there is a double of Sabor: with the plain one it serves both places and makes gold.
  { ask: 1, coal: 8, spare: 2, need: { ciencia: 4, sabor: 2 }, lanes: ['C C H S', 'W S2 W S', 'S C C2 H'], bag: 'C S C H S W' },
  // The pair of Música can wait: the two free places dig out the third one.
  { ask: 1, coal: 7, spare: 2, need: { musica: 3, any: 2 }, lanes: ['I I D M', 'M M W I', 'W D M M'], bag: 'M I D M W' },
  // One topic at a time: a plain Mundo with its double is gold, and the Deporte that it covered make the other trio.
  { ask: 2, coal: 6, spare: 1, need: { deporte: 3, mundo: 3 }, lanes: ['D W C D', 'W2 C I W', 'W D D D2'], bag: 'D W C I', brave: true },
  // Three Deporte for the three free places: in a row they are gold too, and every front turns Música.
  { ask: 1, coal: 8, spare: 2, need: { musica: 3, any: 3 }, lanes: ['D M S M', 'M P S P', 'D D M M'], bag: 'D M S P' },
  // Finish one topic before touching the other: the third Ciencia uncovers the third Pantalla.
  { ask: 1, coal: 8, spare: 2, need: { pantalla: 3, ciencia: 3 }, lanes: ['C C S V', 'V V W W', 'C V W C'], bag: 'V C C S V W' },
  // Two Ingenio in front are not three in a row: first the Música that covers two more.
  { ask: 1, coal: 7, spare: 2, need: { ingenio: 3, any: 2, gold: 1 }, lanes: ['I M I D', 'M I I M', 'I C C M'], bag: 'I I M D C' },
  // One Música is enough, and not the one that comes in a pair: the other is on the way to two Sabor.
  { ask: 1, coal: 7, spare: 2, need: { sabor: 3, musica: 1, gold: 1 }, lanes: ['M D S S', 'M M P P', 'S S D S'], bag: 'M D S P' },
  // Each double of Palabras with a plain one: two golden wagons, and the double of Deporte does the rest.
  { ask: 2, coal: 6, spare: 1, need: { palabras: 5, deporte: 2 }, lanes: ['P P2 P D', 'P2 P D2 I', 'I D I I'], bag: 'P D I', brave: true },
  // The Palabras that cover the two chests are three: there is the gold.
  { ask: 1, coal: 7, spare: 2, need: { chest: 2, gold: 1 }, lanes: ['W W M D', 'P Dg D D', 'P P Dg M'], bag: 'W M D P' },
  // The double covers the chest: keep it until a plain Mundo comes out, and both together are gold.
  { ask: 1, coal: 7, spare: 2, need: { mundo: 3, historia: 1, chest: 1 }, lanes: ['V H W W', 'W2 Vg H H', 'S S V S'], bag: 'V H W S' },
  // The Palabras and the Ingenio of the order cover the third Deporte: take them first and every front is Deporte.
  { ask: 1, coal: 7, spare: 2, need: { deporte: 3, palabras: 1, ingenio: 1 }, lanes: ['D I M D', 'D M P I', 'P I D D'], bag: 'D I M P' },
  // Two Pantalla in front and the third behind an Ingenio: open first, then the three in a row.
  { ask: 1, coal: 7, spare: 2, need: { any: 5, gold: 1 }, lanes: ['V I V I', 'V C H H', 'I V V H'], bag: 'V I C H' },
  // The Palabras in sight are six, two golden wagons, and only one Deporte is in the way.
  { ask: 2, coal: 7, spare: 1, need: { gold: 2 }, lanes: ['P P P2 D', 'D P D M', 'P D M D'], bag: 'P D M', brave: true },
  // Three doubles of Historia are two golden wagons: the free places come first, to put them together.
  { ask: 1, coal: 7, spare: 2, need: { historia: 3, any: 4 }, lanes: ['C M H2 H2', 'H2 S C C', 'S S M S'], bag: 'H C M H S' },
  // The chest rides in a Música: dig it out and the pair completes the three.
  { ask: 1, coal: 7, spare: 2, need: { musica: 3, chest: 1 }, lanes: ['D C Mg D', 'M M W C', 'M C D D'], bag: 'M D C M W' },
  // The chest rides in a Pantalla: take only one before it and keep the other place.
  { ask: 1, coal: 7, spare: 2, need: { mundo: 2, pantalla: 2, chest: 1 }, lanes: ['W V W V', 'P Vg S W', 'V P S W'], bag: 'W V P S' },
  // The pair of Deporte in front is not needed: both chests ride in Deporte, with another one between them.
  { ask: 1, coal: 7, spare: 2, need: { deporte: 3, chest: 2 }, lanes: ['D D W M', 'P Dg P M', 'W D Dg W'], bag: 'D W M P' },
  // The chest at the bottom goes first: it covers the Mundo that the pair needs.
  { ask: 2, coal: 7, spare: 1, need: { chest: 2, gold: 1 }, lanes: ['W W Hg H', 'H H M H', 'M Pg W W'], bag: 'W H M P', brave: true },
  // Dig out the chest before touching the Mundo: it rides in one, and makes the gold with the two that wait.
  { ask: 1, coal: 7, spare: 2, need: { mundo: 2, gold: 1, chest: 1 }, lanes: ['V S Wg V', 'W S W S', 'W W C S'], bag: 'W V S W C' },
  // Take both Pantalla from the same siding: two Sabor come out, and there was one waiting already.
  { ask: 1, coal: 7, spare: 2, need: { sabor: 3, pantalla: 2 }, lanes: ['S V H S', 'V V S S', 'S V P H'], bag: 'S V S V H P' },
  // The Ingenio at the bottom covers a line of Palabras: take it before the pair, and the gold leaves the other Ingenio in front.
  { ask: 1, coal: 7, spare: 2, need: { ingenio: 2, palabras: 2, gold: 1 }, lanes: ['P P I D', 'D D I S', 'I P P P'], bag: 'I P P I D S' },
  // One Ciencia more than asked is gold, and uncovers the double that makes the next one.
  { ask: 1, coal: 9, spare: 2, need: { pantalla: 4, ciencia: 2 }, lanes: ['W C V V', 'V W S S', 'C C V2 C'], bag: 'W C V S' },
  // The siding of the chest has everything but the Deporte, and gold: dig it whole while the Deporte wait in front.
  { ask: 2, coal: 8, spare: 1, need: { deporte: 3, palabras: 2, chest: 1 }, lanes: ['D P D M', 'D M P M', 'W M Pg P2'], bag: 'D P M', brave: true },
  // One free place uncovers a Sabor for the pair; the other can wait until the gold is made.
  { ask: 1, coal: 7, spare: 2, need: { sabor: 3, any: 2 }, lanes: ['H P H S', 'P S H S', 'S S P P'], bag: 'S H P S' },
  // The Música in front can wait: the free places are the Deporte and the two Palabras that cover the others.
  { ask: 1, coal: 8, spare: 2, need: { musica: 3, any: 3 }, lanes: ['D M D M', 'P P M M', 'M I I I'], bag: 'D M P I' },
  // One Palabras that nobody asked for completes both trios.
  { ask: 1, coal: 9, spare: 2, need: { mundo: 3, deporte: 3 }, lanes: ['D D W W', 'P D D P', 'W W S D'], bag: 'D W P S' },
  // The three Pantalla make gold too, but the gold of the Ingenio fills its own places: one Pantalla away and it is at hand.
  { ask: 1, coal: 7, spare: 2, need: { ingenio: 3, any: 2, gold: 1 }, lanes: ['V V I C', 'I I V C', 'V I I S'], bag: 'I V I C S' },
  // Behind one Ciencia there are a Pantalla for the double and the third Historia: the pair in front can wait.
  { ask: 2, coal: 7, spare: 1, need: { historia: 3, pantalla: 3 }, lanes: ['C V H H', 'H H V C', 'V2 C I V'], bag: 'C V H I', brave: true },
  // The Música make gold, but nobody asked for Música: the gold of the Ingenio fills both parts of the order.
  { ask: 1, coal: 7, spare: 2, need: { ingenio: 3, mundo: 1, gold: 1 }, lanes: ['M I I P', 'M M W I', 'W I P W'], bag: 'I W M I P W' },
  // The double fills two places on the way to a Mundo: another one waits in front, and the third comes right behind.
  { ask: 1, coal: 7, spare: 2, need: { any: 4, gold: 1 }, lanes: ['V W H H', 'W H V C', 'V C2 W W'], bag: 'V W H C' },
  // Both chests ride in Historia: uncover the two and the Historia that waits in front makes the three.
  { ask: 1, coal: 7, spare: 2, need: { chest: 2, gold: 1 }, lanes: ['M Hg P S', 'P Hg H H', 'H M P M'], bag: 'M H P S' },
  // The chest rides in an Ingenio, and there are two more at hand: in a row, gold that nobody asked for.
  { ask: 1, coal: 8, spare: 2, need: { musica: 3, deporte: 1, chest: 1 }, lanes: ['P M D P', 'M2 I Ig M', 'I M D D'], bag: 'P M D I' },
  // Two doubles of Historia behind the Ingenio: a plain Historia and only one of them are the whole trio.
  { ask: 2, coal: 7, spare: 1, need: { ciencia: 3, historia: 3 }, lanes: ['I H2 H2 H', 'C H C C', 'C M M H'], bag: 'C H I H C M', brave: true },
  // Behind the Deporte that nobody wants comes most of the order: a Música, and then the Palabras in a row.
  { ask: 1, coal: 8, spare: 2, need: { palabras: 3, musica: 2 }, lanes: ['D M P P', 'P M P I', 'M I D M'], bag: 'D M P I' },
  // One Música away there is the third Ingenio, and under the Ingenio wait both Sabor.
  { ask: 1, coal: 8, spare: 2, need: { sabor: 2, ingenio: 2, gold: 1 }, lanes: ['M I H S', 'I I S M', 'M I S S'], bag: 'S I M I H S' },
  // Keep a plain one of each topic for its double: Palabras with Palabras, Pantalla with Pantalla, two golden wagons.
  { ask: 1, coal: 8, spare: 2, need: { palabras: 4, pantalla: 2 }, lanes: ['P I P2 V', 'P V V2 W', 'V I I W'], bag: 'P I V W' },
  // Two Ciencia in front, and only one of them covers Historia: that is the one to take.
  { ask: 1, coal: 7, spare: 2, need: { historia: 3, ingenio: 1, ciencia: 1 }, lanes: ['C V V H', 'H H I I', 'C H H V'], bag: 'H I C C V H I' },
  // The double in front waits for the one behind the Ingenio and the Sabor: in a row, they are gold after gold.
  { ask: 2, coal: 7, spare: 1, need: { palabras: 5, sabor: 2 }, lanes: ['I S P2 P2', 'P2 I S S', 'S P P I'], bag: 'I S P', brave: true },
  // The Historia in the middle covers the third Mundo: it goes first, and then the pair.
  { ask: 1, coal: 7, spare: 2, need: { any: 5, gold: 1 }, lanes: ['W W H W', 'H W W V', 'P H H V'], bag: 'W H V P' },
  // The three Palabras in front make gold and leave the double next to a plain Mundo.
  { ask: 1, coal: 8, spare: 2, need: { mundo: 3, any: 4 }, lanes: ['P P D W2', 'P W2 P S', 'W D D S'], bag: 'P D W S' },
  // Nobody asks for Palabras, but three of them are gold, and under them are the chest and the rest of the Ingenio.
  { ask: 1, coal: 9, spare: 2, need: { ingenio: 3, chest: 1 }, lanes: ['P V Ig V', 'P P I I', 'I V H P'], bag: 'I P V I H' },
  // A third Sabor is not in the order, but it makes gold, and the chest is right under the pair.
  { ask: 1, coal: 9, spare: 2, need: { sabor: 2, pantalla: 2, chest: 1 }, lanes: ['S S Hg H', 'V W S V', 'S H V W'], bag: 'S V S H V W' },
  // The double and a plain one are the first gold; one Mundo away wait three Ciencia for the second.
  { ask: 2, coal: 7, spare: 1, need: { gold: 2 }, lanes: ['V2 V C W', 'V W C W', 'W C C W2'], bag: 'V C W', brave: true },
  // The chests are one behind the other and the first rides in a Historia: start there, and the pair makes the three.
  { ask: 1, coal: 7, spare: 2, need: { historia: 3, chest: 2 }, lanes: ['V Hg Sg V', 'H H V I', 'H V S H'], bag: 'H V H S I' },
  // Two sidings hide Pantalla behind one wagon: open both, and the last of the three covers the chest.
  { ask: 1, coal: 8, spare: 2, need: { pantalla: 2, gold: 1, chest: 1 }, lanes: ['C H I V', 'I V V V', 'C V Ig C'], bag: 'V C H I V' },
  // Both free places go to the middle siding: the Mundo under them is the one that the pair needs.
  { ask: 1, coal: 7, spare: 2, need: { mundo: 3, any: 2 }, lanes: ['M D M W', 'D M W D', 'W W C M'], bag: 'M D W C' },
  // Two Ciencia in front and the third under two wagons: they fill free places, and one is left for the end.
  { ask: 1, coal: 8, spare: 2, need: { ciencia: 3, any: 3 }, lanes: ['V S C C', 'C V V C', 'C W S V'], bag: 'V S C W' },
  // On the way to the chest at the bottom is the third Música: with the pair of the middle, it is the gold.
  { ask: 2, coal: 7, spare: 1, need: { chest: 2, gold: 1 }, lanes: ['D2 D M C', 'M M Dg M', 'C M Cg S'], bag: 'D M C S', brave: true },
  // One Historia uncovers the pair of Ciencia: the three Ciencia go in a row and the other Historia come out behind them.
  { ask: 1, coal: 8, spare: 2, need: { historia: 3, ciencia: 3 }, lanes: ['H C C H', 'W C V H', 'C H H C'], bag: 'H C W V' },
  // Two Deporte in front, and the good one is the one that covers the Sabor.
  { ask: 1, coal: 7, spare: 2, need: { sabor: 3, any: 2, gold: 1 }, lanes: ['D D P P', 'D S S S', 'S P S D'], bag: 'D P S' },
  // One Mundo more than the order asks, and every front is Historia.
  { ask: 1, coal: 7, spare: 2, need: { historia: 3, mundo: 1, gold: 1 }, lanes: ['H W S W', 'H S C S', 'W W H H'], bag: 'H W H W S C' },
  // On the way to the two chests there are three Pantalla, and the last one carries a chest: in a row, they are the gold.
  { ask: 1, coal: 7, spare: 2, need: { chest: 2, gold: 1 }, lanes: ['V Hg C V', 'C V Vg V', 'C S C C'], bag: 'V H C S' },
  // The double of Ciencia with a plain one, and the double of Música with the one of the chest: two golden wagons.
  { ask: 2, coal: 7, spare: 1, need: { ciencia: 3, musica: 2, chest: 1 }, lanes: ['D C2 Mg D', 'C D M M', 'C D M2 C'], bag: 'D C M', brave: true },
  // The three Pantalla are gold and uncover the chest; behind it waits the Sabor for the double.
  { ask: 1, coal: 9, spare: 2, need: { sabor: 3, ingenio: 1, chest: 1 }, lanes: ['V Hg S S', 'S2 V H I', 'V V I H'], bag: 'S I V H S I' },
  // The pair of Música can wait: the middle siding gives a Palabras and then the Música that was missing.
  { ask: 1, coal: 8, spare: 2, need: { musica: 3, palabras: 2 }, lanes: ['D W M P', 'P D M M', 'M M P P'], bag: 'M P D W M P' },
  // The three Ingenio in front make gold too, but nobody asked for Ingenio: with the Deporte, the gold serves the order.
  { ask: 1, coal: 8, spare: 2, need: { sabor: 2, deporte: 2, gold: 1 }, lanes: ['I D S S', 'I I P D', 'D D S D'], bag: 'I D S P' },
  // Two doubles in front: the Ingenio has its partner right behind, and the Pantalla gets one when the Palabras is gone.
  { ask: 1, coal: 8, spare: 2, need: { pantalla: 4, ingenio: 2 }, lanes: ['I2 I V I', 'P V P V', 'V2 S P S'], bag: 'V I I V P S' },
  // Both Ciencia away: a Mundo with its double, and then a Deporte in front of each siding.
  { ask: 2, coal: 8, spare: 1, need: { deporte: 3, mundo: 3 }, lanes: ['C D W W', 'C W2 D C', 'W D C D'], bag: 'C D W', brave: true },
];
