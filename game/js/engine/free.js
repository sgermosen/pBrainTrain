// «Vía libre»: after the last station the line goes on, one order after another. The boards were chosen with bots
// (game/dev/boards.mjs); here each one goes to a customer who likes what it asks for, and says it their own way.
import { BOARDS } from './boards.js';
import { NAMES, STATIONS } from './world.js';

/** {o} is the order, {O} the same with a capital. Each customer asks for it in three ways, and says thanks. */
const VOICES = {
  tata: { likes: ['sabor'], lines: [
    ['{O}, mi amor, que tengo la olla puesta.', 'Dios te lo pague. Llévate un platico.'],
    ['Tráeme {o} y te guardo el concón.', 'Aquí está tu concón, calientico.'],
    ['¿Ya comiste? {O}, y te sirvo.', 'Siéntate, que esto se enfría.'],
  ] },
  guirero: { likes: ['musica'], lines: [
    ['{O}, y que no se enfríe la fiesta.', '¡Eso! ¡Que suene hasta mañana!'],
    ['Para completar la orquesta me faltan {o}.', '¡Orquesta completa! ¡Un, dos, tres!'],
    ['Al ritmo de la güira: {o}.', '¡Qué oído tienes!'],
  ] },
  refran: { likes: ['palabras'], lines: [
    ['El que pide, recibe: {o}.', 'Obras son amores, y tú cumpliste.'],
    ['Poco a poco se llena el tren: {o}.', 'Vagón a vagón, se hace el camino.'],
    ['Lo prometido es deuda: {o}.', 'Aquí ya nadie debe nada.'],
  ] },
  cajera: { likes: ['ingenio'], lines: [
    ['{O}. ¿Efectivo o tarjeta?', 'Cuadró perfecto. ¿Necesitas funda?'],
    ['Siguiente… {O}, por favor.', 'Gracias por su compra. ¡Siguiente!'],
    ['Anota: {o}. Y sin redondear.', 'Cuentas claras. Da gusto contigo.'],
  ] },
  diva: { likes: ['pantalla', 'gold'], lines: [
    ['{O}. Y sin arrugas, cariño.', 'Divino. Casi tanto como yo.'],
    ['En mi camerino faltan {o}.', 'Ya puedo salir a escena.'],
    ['{O}, y que alguien aplauda.', 'Los aplausos son para ti. Esta vez.'],
  ] },
  manager: { likes: ['deporte'], lines: [
    ['La alineación de hoy: {o}.', '¡Cuadrangular! Te subo el sueldo.'],
    ['{O}, y sin dejar gente en base.', '¡Qué jugada! Eso se repite en cámara lenta.'],
    ['Novena entrada. Necesito {o}.', '¡Se acabó el juego! ¡Ganamos!'],
  ] },
  farero: { likes: ['ciencia'], lines: [
    ['{O}, antes de que me duerma.', '¿Dormido yo? Qué va. Estaba pensando.'],
    ['Desde arriba veo {o}. Tráemelos.', 'Te guiñé la luz. ¿La viste?'],
    ['Noche de guardia: {o} y un café.', 'Con esto aguanto hasta que amanezca.'],
  ] },
  pirata: { likes: ['historia', 'chest'], lines: [
    ['{O}, o caminas por la tabla… de planchar.', '¡Ja! Ya nadie me tiene miedo.'],
    ['El mapa dice {o}. La X soy yo.', '¡Tesoro completo! La mitad es tuya. La mitad de la mitad.'],
    ['Cuando yo navegaba, pedía {o}.', 'En mis tiempos te hacía contramaestre.'],
  ] },
  capitana: { likes: ['mundo'], lines: [
    ['Órdenes del día: {o}.', 'Misión cumplida. Descansa.'],
    ['{O}, y a toda máquina.', 'Buen pulso. Te presto el timón un rato.'],
    ['Viento a favor y {o}. Zarpamos.', 'Carga completa. ¡Leven anclas!'],
  ] },
};

const COUNT = ['cero', 'uno', 'dos', 'tres', 'cuatro', 'cinco', 'seis', 'siete', 'ocho', 'nueve'];
const PIECE = { any: (n) => `${COUNT[n]} de lo que sea`, gold: (n) => `${COUNT[n]} de oro`, chest: (n) => (n === 1 ? 'un cofre' : `${COUNT[n]} cofres`) };

/** An order as people say it: «tres de Música, uno de oro y un cofre». */
export function inWords(need) {
  const parts = Object.entries(need).map(([kind, n]) => PIECE[kind]?.(n) ?? `${COUNT[n]} de ${NAMES[kind]}`);
  return parts.length > 1 ? `${parts.slice(0, -1).join(', ')} y ${parts.at(-1)}` : parts[0];
}
const say = (line, order) => line.replace('{o}', order).replace('{O}', order[0].toUpperCase() + order.slice(1));

/** Who asks for each board: somebody who likes it, the one who has asked the least, and nobody twice in a row. */
const GUESTS = BOARDS.reduce((guests, { need }) => {
  const last = guests.at(-1)?.who;
  const all = Object.keys(VOICES).filter((who) => who !== last);
  const fans = all.filter((who) => VOICES[who].likes.some((kind) => need[kind]));
  const turns = (who) => guests.filter((g) => g.who === who).length;
  const [who] = (fans.length ? fans : all).sort((a, b) => turns(a) - turns(b));
  return [...guests, { who, turn: turns(who) }];
}, []);

/** The station number `number`, past the last one of the map. The boards start over when they run out. */
export function freeStation(number) {
  const free = number - STATIONS.length;
  const i = (free - 1) % BOARDS.length;
  const lap = Math.floor((free - 1) / BOARDS.length);
  const { who, turn } = GUESTS[i];
  const [ask, thanks] = VOICES[who].lines[(turn + lap) % 3];
  return { number, free, title: `Tramo ${free}`, type: 'yard', inspector: free % 2 === 0, ...BOARDS[i], says: [who, say(ask, inWords(BOARDS[i].need)), thanks] };
}
