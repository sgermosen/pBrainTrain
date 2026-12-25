// The boards of «Vía libre», the line that goes on after the last station. The bots chose them (dev/boards.mjs) and
// test/world.test.js guards them: following the order is enough to arrive, thinking ahead earns the stars and, in the
// brave ones (one of each five), the way in. The line above each board is the idea it hides.
export const BOARDS = [
  // The chest rides in a Música: dig it out and the pair completes the three.
  { ask: 1, coal: 7, spare: 2, need: { musica: 3, chest: 1 }, lanes: ['P H Mg P', 'M M I H', 'M H P P'], bag: 'M P H M I' },
  // The pair of Ingenio in front is not needed: both chests ride in Ingenio, with another one between them.
  { ask: 1, coal: 7, spare: 2, need: { ingenio: 3, chest: 2 }, lanes: ['I I H M', 'S Ig S M', 'H I Ig H'], bag: 'I H M S' },
  // The Deporte in front waits for a double, and either of them is under two free places: together they are the whole trio.
  { ask: 1, coal: 8, spare: 2, need: { deporte: 3, any: 4 }, lanes: ['P M D2 W', 'D P P M', 'W M D2 M'], bag: 'W P M D W' },
  // The double and the plain Ciencia are gold, one more than asked, and leave a Sabor in front of every siding: gold again, and the fourth is next.
  { ask: 1, coal: 8, spare: 2, need: { sabor: 4, ciencia: 2 }, lanes: ['C2 S H C', 'C S V S', 'S S V H'], bag: 'C S H V' },
  // The three Ciencia at hand fill the free places and leave a Historia in front of every siding: gold after gold.
  { ask: 2, coal: 7, spare: 1, need: { historia: 3, gold: 1, any: 2 }, lanes: ['H I S H2', 'C H C S', 'C C H C2'], bag: 'H H I S C', brave: true },
  // One Mundo more than the order asks makes gold, and leaves a Ciencia in front of every siding.
  { ask: 1, coal: 8, spare: 2, need: { ciencia: 3, mundo: 2 }, lanes: ['C I I C', 'W C W I', 'W W C V'], bag: 'C W C I W V' },
  // Three Historia for the three free places: in a row they are gold too, and every front turns Ingenio.
  { ask: 1, coal: 8, spare: 2, need: { ingenio: 3, any: 3 }, lanes: ['H I C I', 'I W C W', 'H H I I'], bag: 'H I C W' },
  // The chest rides in a Historia: take only one before it and keep the other place.
  { ask: 1, coal: 7, spare: 2, need: { pantalla: 2, historia: 2, chest: 1 }, lanes: ['V H V H', 'S Hg I V', 'H S I V'], bag: 'V H S I' },
  // One Ciencia that nobody asked for completes both trios.
  { ask: 1, coal: 9, spare: 2, need: { sabor: 3, deporte: 3 }, lanes: ['D D S S', 'C D D C', 'S S I D'], bag: 'D S C I' },
  // One Deporte uncovers the third Sabor: nobody asks for them, but the three are gold, and under two of them wait the chests.
  { ask: 2, coal: 7, spare: 1, need: { chest: 2, gold: 1 }, lanes: ['D S D D', 'S Ig D S2', 'S Dg D C2'], bag: 'D S I C', brave: true },
  // The three Sabor are gold and uncover the chest; behind it waits the Pantalla for the double.
  { ask: 1, coal: 9, spare: 2, need: { pantalla: 3, historia: 1, chest: 1 }, lanes: ['S Cg V V', 'V2 S C H', 'S S H C'], bag: 'V H S C V H' },
  // The Ingenio and the Ciencia of the order cover the third Música: take them first and every front is Música.
  { ask: 1, coal: 7, spare: 2, need: { musica: 3, ingenio: 1, ciencia: 1 }, lanes: ['M C W M', 'M W I C', 'I C M M'], bag: 'M C W I' },
  // Dig out the chest before touching the Pantalla: it rides in one, and makes the gold with the two that wait.
  { ask: 1, coal: 7, spare: 2, need: { pantalla: 2, gold: 1, chest: 1 }, lanes: ['P H Vg P', 'V H V H', 'V V S H'], bag: 'V P H V S' },
  // One free place uncovers a Ciencia for the pair; the other can wait until the gold is made.
  { ask: 1, coal: 7, spare: 2, need: { ciencia: 3, any: 2 }, lanes: ['H V H C', 'V C H C', 'C C V V'], bag: 'C H V C' },
  // A double and a Deporte are gold, and leave a Música in front of every siding: gold again.
  { ask: 2, coal: 6, spare: 1, need: { gold: 2 }, lanes: ['D M W2 M', 'M D2 D M', 'D2 M M P'], bag: 'D M W P', brave: true },
  // The Palabras in the middle covers the third Pantalla: it goes first, and then the pair.
  { ask: 1, coal: 7, spare: 2, need: { any: 5, gold: 1 }, lanes: ['V V P V', 'P V V S', 'I P P S'], bag: 'V P S I' },
  // One Deporte and both Ciencia of the last siding away, and three Mundo go in a row: they serve the order and the gold.
  { ask: 1, coal: 8, spare: 2, need: { mundo: 3, ciencia: 1, gold: 1 }, lanes: ['C D M W', 'D W W D', 'C C W W'], bag: 'C D M W' },
  // The Mundo of the last siding goes first: then there is a Historia in front of every siding.
  { ask: 1, coal: 7, spare: 2, need: { historia: 3, any: 2, gold: 1 }, lanes: ['H W C C', 'H W V W', 'W H H H'], bag: 'H W C V' },
  // The first chest rides in a Música: with the two that wait it is the gold, and the other chest is right behind.
  { ask: 1, coal: 7, spare: 2, need: { chest: 2, gold: 1 }, lanes: ['M M W M', 'W Mg Dg M', 'D M W D'], bag: 'M W D' },
  // One Sabor away: the chest rides in an Ingenio behind another, and with the one in front they are gold; the Palabras are the other.
  { ask: 2, coal: 6, spare: 1, need: { palabras: 3, ingenio: 2, chest: 1 }, lanes: ['S I Ig I', 'I P2 M M', 'P2 P P S'], bag: 'S I M P', brave: true },
  // Two pairs, and each covers the third of the other: finish one, and the second is the gold.
  { ask: 1, coal: 7, spare: 2, need: { any: 4, gold: 1 }, lanes: ['M S M2 D2', 'W W D D', 'D D W D'], bag: 'M S D W' },
  // The chest rides in a Deporte behind another one, and the third is under a Mundo: open both sidings, and then the three in a row.
  { ask: 1, coal: 7, spare: 2, need: { deporte: 3, chest: 1 }, lanes: ['S D Dg W', 'W S D S', 'W D D C'], bag: 'D S D W C' },
  // The chests are one behind the other and the first rides in a Palabras: start there, and the pair makes the three.
  { ask: 1, coal: 7, spare: 2, need: { palabras: 3, chest: 2 }, lanes: ['D Pg Wg D', 'P P D M', 'P D W P'], bag: 'P D P W M' },
  // One Ciencia and three Historia are the four free places: the Historia go in a row, and a double comes out for the Mundo that waits.
  { ask: 1, coal: 8, spare: 2, need: { mundo: 3, any: 4 }, lanes: ['H H W2 V', 'C H W2 H', 'W V V W'], bag: 'H W V C' },
  // Every Deporte is at hand: the double with one, and then three more. The two doubles of Música are bait.
  { ask: 2, coal: 6, spare: 1, need: { gold: 2 }, lanes: ['D2 D D M', 'W M2 M2 S', 'D D S W'], bag: 'D M W S', brave: true },
  // The last siding has a plain one for each double: two golden wagons, and the fourth Música is behind them.
  { ask: 1, coal: 7, spare: 2, need: { musica: 4, mundo: 2 }, lanes: ['W2 I M C', 'M2 C I I2', 'M W M W'], bag: 'W I M C' },
  // The pair of Ciencia can wait: the middle siding has an Ingenio and, behind a Mundo, the Ciencia that is missing.
  { ask: 1, coal: 8, spare: 2, need: { ciencia: 3, ingenio: 2 }, lanes: ['W V C I', 'I W C C', 'C C I I'], bag: 'C I W V C I' },
  // One wagon of the first siding and one of the last put four Música at hand: the third free place can wait.
  { ask: 1, coal: 8, spare: 2, need: { musica: 3, any: 3 }, lanes: ['I M M I', 'I I P P', 'P M M D'], bag: 'M I M P D' },
  // Two Sabor in front, and behind one of them the chest, in a Ciencia: that is the one to take.
  { ask: 1, coal: 7, spare: 2, need: { sabor: 2, ciencia: 2, chest: 1 }, lanes: ['S D Cg D', 'C S C M', 'S M S D'], bag: 'S D C M' },
  // Three Sabor in a row in the first siding, but the chest at the bottom rides in another: the gold is made with that one.
  { ask: 2, coal: 7, spare: 1, need: { chest: 2, gold: 1 }, lanes: ['S S S M', 'D Pg M M', 'D S Sg D'], bag: 'S M D P', brave: true },
  // The Deporte at the bottom covers a line of Ciencia: take it before the pair, and the gold leaves the other Deporte in front.
  { ask: 1, coal: 7, spare: 2, need: { deporte: 2, ciencia: 2, gold: 1 }, lanes: ['C C D I', 'I I D M', 'D C C C'], bag: 'D C C D I M' },
  // The three Palabras at hand, and only them, leave a Historia in front of every siding: gold after gold.
  { ask: 1, coal: 8, spare: 2, need: { palabras: 3, historia: 3 }, lanes: ['P P H P', 'H H M I', 'P H M P'], bag: 'P H M I' },
  // The middle siding has two Ciencia, one with the chest, and the Sabor of the order: the third Ciencia is under the Historia of the last one, so it is uncovered first.
  { ask: 1, coal: 7, spare: 2, need: { ciencia: 3, sabor: 1, chest: 1 }, lanes: ['H V C S2', 'C Cg S H', 'H C S H'], bag: 'H V C S' },
  // The chest and one Ingenio first, while the Pantalla wait: then there are four at hand, and three go in a row.
  { ask: 1, coal: 9, spare: 2, need: { pantalla: 3, chest: 1 }, lanes: ['C I Hg C', 'I V V C', 'V V I V'], bag: 'V C I H V' },
  // One Ingenio away and every front is Historia: gold, and behind them wait an Ingenio and its double, gold again.
  { ask: 2, coal: 6, spare: 1, need: { ingenio: 3, historia: 3 }, lanes: ['H I I M', 'I H I2 M', 'H P2 P H'], bag: 'I H H I M P', brave: true },
  // One chest rides in a Mundo and the other is under one: that Mundo closes the three, and uncovers the last chest.
  { ask: 1, coal: 7, spare: 2, need: { mundo: 3, chest: 2 }, lanes: ['W P W I', 'S W Wg P', 'W Pg I S'], bag: 'W P I S' },
  // The Palabras covers the Música that the double needs: gold, and then there is a Mundo in front of every siding, and gold again.
  { ask: 1, coal: 8, spare: 2, need: { musica: 3, any: 4 }, lanes: ['W D D D', 'P M W P', 'M2 W D P'], bag: 'W D P M' },
  // The three Historia at hand are gold and uncover a Palabras and a double: gold again, and the fourth Historia comes out.
  { ask: 1, coal: 8, spare: 2, need: { historia: 4, palabras: 2 }, lanes: ['H H P2 P', 'H P H M', 'M H M W'], bag: 'H P M W' },
  // Away with the Historia that nobody asked for, and with the Pantalla and the Sabor of the order: every front is Ingenio.
  { ask: 1, coal: 8, spare: 2, need: { ingenio: 3, sabor: 1, pantalla: 1 }, lanes: ['V I V I', 'I S H H', 'H S I I'], bag: 'I S V V I S H' },
  // The two Palabras at hand are the free places: one uncovers the third Deporte, and the other a double of Ingenio for the gold.
  { ask: 2, coal: 7, spare: 1, need: { deporte: 3, gold: 1, any: 2 }, lanes: ['P I2 M I', 'D2 P D P', 'I P M P'], bag: 'D P I M D', brave: true },
  // The Ciencia are for the order and the Pantalla for the gold: both Ciencia first, and three Pantalla come out in a row.
  { ask: 1, coal: 8, spare: 2, need: { ciencia: 2, gold: 1, chest: 1 }, lanes: ['C W V C', 'V Wg V H', 'C V V C'], bag: 'C W V H' },
  // Each free place opens a siding: one Palabras comes out in the first, two in the last, and they go in a row.
  { ask: 1, coal: 7, spare: 2, need: { palabras: 3, any: 2 }, lanes: ['S P D P', 'S M P S', 'M P P S'], bag: 'P S P D M' },
  // Two Mundo in front and the third behind a Deporte: open first, and the line is not broken.
  { ask: 1, coal: 7, spare: 2, need: { any: 5, gold: 1 }, lanes: ['M M D W', 'D W C M', 'W W D D'], bag: 'M D W C' },
  // One Deporte that nobody asked for and the Palabras of the order cover the third Mundo: then every front is Mundo.
  { ask: 1, coal: 7, spare: 2, need: { mundo: 3, palabras: 1, gold: 1 }, lanes: ['W D P P', 'D P W W', 'W P W D'], bag: 'W P W D P' },
  // One Historia away: the chest rides in a Sabor with another behind, and with the one in front they are gold and leave a double of Pantalla.
  { ask: 2, coal: 6, spare: 1, need: { sabor: 3, pantalla: 2, chest: 1 }, lanes: ['S V2 V V', 'H Sg S V', 'H P P2 S2'], bag: 'S V H P', brave: true },
  // Two Pantalla in front, and only one of them covers Mundo: two, for the one that waits.
  { ask: 1, coal: 7, spare: 2, need: { mundo: 3, any: 2, gold: 1 }, lanes: ['W V V W', 'V W W W', 'V H H S'], bag: 'W V H S' },
  // The three Pantalla that cover the chests are the gold, once the Palabras of the last siding is away.
  { ask: 1, coal: 8, spare: 2, need: { chest: 2, gold: 1 }, lanes: ['V V Pg V', 'P P V P', 'P V Pg W'], bag: 'V P W' },
  // Both Palabras in front away, and there are three Pantalla in a row.
  { ask: 1, coal: 7, spare: 2, need: { any: 4, gold: 1 }, lanes: ['I S V P2', 'P V V P2', 'P V I I'], bag: 'I S V P' },
  // One Deporte that nobody asked for, and the Sabor behind it goes with the pair that the Ingenio covers.
  { ask: 1, coal: 8, spare: 2, need: { sabor: 3, ingenio: 2 }, lanes: ['W I I S', 'I S S D', 'D S I S'], bag: 'S I W I S D' },
  // One Música uncovers two Deporte for the double, and under the double comes the other Música.
  { ask: 2, coal: 6, spare: 1, need: { deporte: 4, musica: 2 }, lanes: ['D2 M C D', 'M D D C', 'M M2 C2 D'], bag: 'D D M C', brave: true },
  // The Sabor in front can wait: the three free places are the wagons that cover the other two.
  { ask: 1, coal: 8, spare: 2, need: { sabor: 3, any: 3 }, lanes: ['H S V S', 'V H S S', 'S V H V'], bag: 'S H S V' },
  // Under one Ciencia are the chest, in a Historia, and a Mundo: the last siding has the other two, and nothing more is needed.
  { ask: 1, coal: 7, spare: 2, need: { historia: 2, mundo: 2, chest: 1 }, lanes: ['C Hg W C', 'M W H M', 'W H W H'], bag: 'H W C H W M' },
  // One Palabras uncovers the Pantalla that the pair needs, and the three in a row uncover the rest of the Palabras.
  { ask: 1, coal: 8, spare: 2, need: { palabras: 3, pantalla: 3 }, lanes: ['S P V I', 'V V P V', 'P V P P'], bag: 'S P V I' },
  // The Historia that covers the double makes the trio with it: the other one is left where it is.
  { ask: 1, coal: 7, spare: 2, need: { historia: 3, ciencia: 1, chest: 1 }, lanes: ['H C I I', 'I Ig C H2', 'H H2 V C'], bag: 'H C I V' },
  // The Palabras in front can wait: the three Música are gold, and leave another one and its double in a row.
  { ask: 2, coal: 6, spare: 1, need: { palabras: 3, musica: 3 }, lanes: ['P D M I', 'M P P2 P2', 'M M I D'], bag: 'P D M I', brave: true },
  // One Mundo and one Ciencia away put a Pantalla in front of every siding, and under one of them is the chest.
  { ask: 1, coal: 8, spare: 2, need: { pantalla: 3, chest: 1 }, lanes: ['C V Hg C', 'V C V C', 'W V V H'], bag: 'V C V H W' },
  // The three Ingenio that cover the chests are gold, and the chests ride in Sabor: with one more, gold again.
  { ask: 1, coal: 9, spare: 2, need: { sabor: 3, chest: 2 }, lanes: ['V I Sg H', 'S S I V', 'I I Sg H'], bag: 'S V I S H' },
  // Every Palabras helps: one uncovers the double for the Música in front, and the others go into the free places.
  { ask: 1, coal: 8, spare: 2, need: { musica: 3, any: 4 }, lanes: ['M P M S', 'H S S P', 'P M2 P P'], bag: 'M P S H' },
  // The double and the plain Ingenio are gold and uncover a Pantalla with a double behind: gold again.
  { ask: 1, coal: 7, spare: 2, need: { ingenio: 4, pantalla: 2 }, lanes: ['I V V2 I', 'V P P W', 'I2 V I W'], bag: 'I V P W' },
  // One Ciencia that nobody asked for covers a Deporte and a double: with the other double they are the five, and gold.
  { ask: 2, coal: 7, spare: 1, need: { deporte: 5, mundo: 2 }, lanes: ['C D D2 C', 'D2 W C D', 'W D D C2'], bag: 'C D W', brave: true },
];
