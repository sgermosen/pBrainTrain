// Sheets that rise over the screen: the order of a station, the daily express, the rematch, the player's
// train, the week, the pause and the end of the day.
import { figure, nameOf } from '../art/cast.js';
import { logo, LOGO_BOX } from '../art/logo.js';
import { RIVAL_BOX, rival } from '../art/rivals.js';
import { chispa, coin, FLAVORS, loco, soleno, star, svg, wagon } from '../art/sprites.js';
import { lump, slotArt, steelWagon, TOOLS, wagonArt } from '../art/yard.js';
import { orderOf } from '../core/yard.js';
import { sameLine } from '../engine/dare.js';
import { COINS } from '../engine/world.js';
import { dayStrip, teaserCard, weekText } from './day.js';
import { announce, h, hop, number, openSheet, plural, pulse, redraw, reducedMotion, refuse } from './dom.js';
import { RIVALS } from './rivals.js';
import { dayName, shareDiary, shareStrip, versusTable } from './share.js';

const stars = (n) => h('div', { class: 'ticket-stars', role: 'img', 'aria-label': `${n} de 3 estrellas`, svg: [0, 1, 2].map((i) => svg(i < n ? star() : star('#EFE4D2', '#D8C6A8'), { x: -16, y: -16, w: 32, h: 32 })).join('') });
export const coinArt = () => h('span', { class: 'coin', svg: svg(coin(), { x: -13, y: -13, w: 26, h: 26 }) });
const who = (inner, box, wide = '') => h('div', { class: `ask-face ${wide}`, svg: svg(inner, box) });
export const chispaFace = (mood) => who(chispa(mood), { x: -42, y: -84, w: 84, h: 90 });

/** Opens a dialog and gives its content a way to close it. */
export function dialog(root, { cls, title, role = 'dialog', onClose, held }, content) {
  let close = () => {};
  const id = `sheet-${cls.split(' ')[0]}`;
  /** A tap on what is only read shows what can be done: the main button or, without one, all of them. */
  const nudge = ({ target }) => {
    if (target.closest('button, a, summary, .teaser')) return;
    const main = sheet.querySelectorAll('[data-focus]');
    hop(main.length ? main : sheet.querySelectorAll('button:not(:disabled)'));
  };
  const sheet = h('div', { class: `sheet ${cls}`, role, 'aria-modal': 'true', 'aria-labelledby': id, onclick: nudge }, content((after) => { if (close()) after?.(); }, h('h2', { id }, title)));
  close = openSheet(root, sheet, { onClose, held });
  return { close, sheet };
}

export const ticketShape = (done, head, body, foot) => [h('div', { class: 'ticket-head' }, head, h('button', { class: 'close', 'aria-label': 'Ahora no', onclick: () => done(), svg: CROSS })), h('div', { class: 'tear', 'aria-hidden': true }), h('div', { class: 'ticket-body' }, body), h('div', { class: 'ticket-foot' }, foot)];
/** Somebody looks over the edge of the sheet; the words roll and the buttons stay in sight, whatever the size of the text. */
export const askShape = (face, body, foot) => [face, h('div', { class: 'sheet-roll' }, body), h('div', { class: 'sheet-foot' }, foot)];
export const quiet = (text, onclick) => h('button', { class: 'btn quiet', onclick }, text);
export const say = (lead, text) => h('p', {}, h('b', {}, lead), ` ${text}`);
export const go = (done, action, text = '¡Súbete!') => h('button', { class: 'btn sun big', 'data-focus': true, onclick: () => done(action) }, text);
const back = (done) => h('button', { class: 'btn soft', 'data-focus': true, onclick: () => done() }, 'Volver al mapa');
const CROSS = '<svg viewBox="-12 -12 24 24" aria-hidden="true"><path d="M-6,-6 L6,6 M6,-6 L-6,6" stroke="currentColor" stroke-width="4" stroke-linecap="round"/></svg>';
/** Every way in has a way out in sight: these words, or the cross of a ticket. */
const notNow = (done, action) => quiet('Ahora no', () => done(action));

const ABOUT = 'Acerca del juego';
/** The same words at every door of the declaration. «¿Cómo se paga?» would ask what playing costs. */
export const FUNDING = '¿De qué vive este juego?';

const KINDS = { yard: 'Pedido', rocks: 'Derrumbe en la vía', till: 'La caja de la tienda', pairs: 'Contra reloj', cards: 'Parejas contra reloj', boss: 'El gran embustero' };
/** What waits at a station, in a few words. */
export const kindOf = ({ type, free, brave }) => (brave ? (free ? 'Pedido bravo' : 'Estación brava') : KINDS[type]);

/** What a station asks for, drawn when it can be drawn. */
function task(level) {
  const { type, need, coal, goal, seconds, waves, picks, marks, rounds, record } = level;
  if (type === 'yard') {
    return [h('div', { class: 'ticket-order' }, orderOf(need).map(({ kind }, i, { length }) => h('span', { style: { '--n': length }, svg: slotArt(kind) }))),
      h('p', { class: 'ticket-goal' }, h('span', { class: 'ticket-lump', svg: lump() }), `${coal} de carbón`), h('p', { class: 'small' }, 'Cada pregunta gasta uno, aciertes o no.')];
  }
  const more = marks && `Con ${marks[0]}, dos estrellas. Con ${marks[1]}, tres.`;
  const [title, hint] = {
    rocks: [`${waves} derrumbes`, `Rompe solo las piedras que te pidan. Si fallas ${picks} veces, se acaba.`],
    till: [`Cobra bien a ${goal} clientes`, `En ${seconds} segundos. ${more}`],
    cards: [`${goal} parejas en ${seconds} segundos`, `Voltea dos: si son iguales, se quedan. ${more}`],
    pairs: [`${goal} aciertos en ${seconds} segundos`, `Dos opciones: toca la correcta. ${more}`],
    boss: ['¿Verdad o embuste?', `Si aciertas, el vagón de oro viene hacia ti. Si te engaña, se va con él. Tienes ${rounds} turnos.`],
  }[type];
  return [h('p', { class: 'ticket-goal' }, title), h('p', { class: 'small' }, hint), record ? h('p', { class: 'record' }, `Tu récord: ${record}`) : null];
}

const lacks = (coins) => `Te ${coins === 1 ? 'falta' : 'faltan'} ${plural(coins, 'moneda', 'monedas')}`;
const EARN = `Una estación nueva te da ${COINS.arrive} y cada estrella nueva, ${COINS.star}.`;

/** The only shop of tools is here, before getting on: inside a station nothing is sold. @param way what brings the coins that are missing: the ride */
function toolbox({ tools, news }, { profile, shop, deps, onBuy }, way) {
  if (news) {
    const { name, hint, art } = TOOLS[news.tool];
    return h('div', { class: 'new-tool' }, h('span', { svg: art }), h('p', {}, h('b', {}, `Estrenas el ${name}`), `${hint}. Te regalan ${news.gift}.`));
  }
  if (!tools.length) return null;
  const box = h('div', { class: 'toolbox', role: 'group', 'aria-label': 'Tus herramientas' });
  const draw = ({ tools: mine, coins }) => redraw(box, tools.map((key) => {
    const short = shop[key] - coins;
    const price = h('small', {}, '+1', coinArt(), number(shop[key]));
    const kit = h('button', {
      class: `kit${short > 0 ? ' rest' : ''}`, 'aria-disabled': String(short > 0), 'aria-label': `${TOOLS[key].name}: tienes ${mine[key]}. Otro cuesta ${shop[key]} monedas${short > 0 ? `. ${lacks(short)}` : ''}`,
      onclick: async () => {
        if (short > 0) {
          deps.sound.tick();
          deps.haptics.light();
          price.replaceChildren(short === 1 ? 'Falta' : 'Faltan', coinArt(), String(short));
          refuse(kit, way(), price, `${lacks(short)}.`);
          return;
        }
        const next = await onBuy(key);
        if (next) draw(next);
      },
    }, h('span', { class: 'kit-art', svg: TOOLS[key].art }), h('b', {}, String(mine[key])), price);
    return kit;
  }));
  draw(profile);
  return box;
}

export function ticketSheet(root, { level, world, active, onRide, ...till }) {
  const [key, line] = level.says;
  const left = active?.kind === 'level' && active.level !== level.number ? h('p', { class: 'left-ride' }, `Dejaste un viaje a medias en ${active.title}. Si subes aquí, se pierde.`) : null;
  const open = dialog(root, { cls: `ticket${level.brave ? ' brave' : ''}`, title: level.title }, (done, title) => [
    h('div', { class: 'ticket-who', svg: figure(key) }),
    ticketShape(done, [h('small', {}, `${world.name} · ${level.free ? 'Vía libre' : `Estación ${level.number}`}`), title, h('span', {}, kindOf(level))],
      [left, level.stars ? stars(level.stars) : null, h('p', { class: 'ticket-says' }, h('b', {}, nameOf(key)), `«${line}»`), task(level), toolbox(level, till, () => [open.sheet.querySelector('[data-focus]')])], go(done, onRide))]);
  // When not everything fits, the order and the coal come before the joke.
  const body = open.sheet.querySelector('.ticket-body');
  body.classList.toggle('tight', body.scrollHeight > body.clientHeight + 4);
  return open;
}

export function dailySheet(root, { daily, deps, onRide }) {
  return dialog(root, { cls: 'ticket daily', title: 'Expreso del día' }, (done, title) => ticketShape(done,
    [h('small', {}, dayName(daily.day)), title, h('span', {}, `${daily.questions} preguntas, iguales para todo el mundo`)],
    daily.result
      ? [h('p', { class: 'ticket-goal' }, 'Ya hiciste el de hoy'), shareStrip(daily.result, deps), h('p', { class: 'small' }, 'Mañana sale otro.')]
      : [h('div', { class: 'ticket-order' }, daily.topics.map((topic) => h('span', { title: FLAVORS[topic].name, svg: wagonArt(topic) }))),
        h('p', { class: 'ticket-says' }, 'Uno de los vagones vale doble. Tú eliges cuál: guárdalo para la que te sepas.'), h('p', { class: 'small' }, 'Un solo intento. Al llegar puedes retar a tu gente.')],
    daily.result ? back(done) : go(done, onRide)));
}

/** Whoever comes from a chat may not know where they are. */
const brand = (line) => h('div', { class: 'brand' }, h('span', { svg: svg(logo(), LOGO_BOX) }), h('p', { class: 'small' }, line));

/** Somebody has sent a link. @param dare what the engine read in it */
export function dareSheet(root, { dare, deps, onRide }) {
  const { kind, day, topics, points, mine } = dare;
  if (kind === 'one') {
    return dialog(root, { cls: 'ask-sheet', title: 'Te mandaron una pregunta' }, (done, title) => askShape(chispaFace('happy'),
      [title, h('p', {}, `A ver si tú la sabes. Tema: ${FLAVORS[topics[0]].name}.`), brand('Un tren, preguntas cortas y ninguna prisa.')], [go(done, onRide, 'Ver la pregunta'), notNow(done)]));
  }
  const best = topics.length + 1;
  const same = Boolean(mine) && sameLine(mine, dare);
  return dialog(root, { cls: 'ticket daily', title: same ? 'Este reto te suena' : '¡Te retaron!' }, (done, title) => ticketShape(done,
    [h('small', {}, `Expreso del ${dayName(day)}`), title, h('span', {}, same ? `${points} de ${best} vagones` : `Trajo ${points} de ${best} vagones. ¿Y tú?`)],
    same ? [h('p', { class: 'ticket-goal' }, 'Igual que tú, vagón por vagón'), h('p', { class: 'small' }, 'Si es el enlace que mandaste, funciona.'), shareStrip(mine, deps)]
      : mine ? [h('p', { class: 'ticket-goal' }, mine.points > points ? `¡Ganaste ${mine.points} a ${points}!` : mine.points === points ? `Empate a ${points}` : `Te ganó ${points} a ${mine.points}`), versusTable(mine, dare), shareStrip({ ...mine, versus: dare }, deps)]
      : [h('div', { class: 'ticket-order' }, topics.map((topic) => h('span', { title: FLAVORS[topic].name, svg: wagonArt(topic) }))),
        h('p', { class: 'ticket-says' }, 'Te tocan las mismas cinco preguntas. Uno de los vagones vale doble: guárdalo para la que te sepas.'), brand('Un tren, cinco preguntas, dos minutos.')],
    mine ? back(done) : go(done, onRide)));
}

/** Who is bringing wagons back today. */
export function rematchSheet(root, { profile, onRide, onLater }) {
  const here = Object.entries(profile.rivals).filter(([, n]) => n > 0);
  return dialog(root, { cls: 'ask-sheet', title: 'La revancha' }, (done, title) => askShape(
    h('div', { class: 'gang' }, here.map(([key]) => h('span', { svg: svg(rival(key), RIVAL_BOX) }))),
    [title, h('p', {}, `Hoy te ${profile.due === 1 ? 'traen 1 vagón' : `traen ${profile.due} vagones`} de vuelta. El vagón que ganes en varios días distintos se vuelve de acero.`)],
    [go(done, onRide, profile.due === 1 ? 'Quitárselo' : 'Quitárselos'), notNow(done, onLater)]));
}

export function confirmSheet(root, { title, text, yes, no, face = 'oops', onYes, onClose }) {
  return dialog(root, { cls: 'ask-sheet', title, role: 'alertdialog', onClose }, (done, heading) => askShape(
    chispaFace(face), [heading, h('p', {}, text)], [go(done, onYes, yes), no ? quiet(no, () => done()) : null]));
}

/** How the player likes it. @param answers whether a miss tells the answer; undefined where nothing hides it */
function switches({ sound, answers, onSettings }) {
  const now = { music: sound.music, effects: sound.effects, answers };
  const toggle = (key, name) => {
    const el = h('button', { class: `switch is-${key}`, role: 'switch', onclick: () => {
      now[key] = !now[key];
      if (key in sound) sound[key] = now[key];
      draw();
      sound.tap();
      onSettings({ [key]: now[key] });
    } }, name, h('i'));
    const draw = () => el.setAttribute('aria-checked', String(now[key]));
    draw();
    return el;
  };
  return h('div', { class: 'switches' }, toggle('music', 'Música'), toggle('effects', 'Efectos'), answers === undefined ? null : toggle('answers', 'Decir la respuesta al fallar'));
}

/** From the map: nobody has to get on a ride to turn the music off. */
export function settingsSheet(root, { onAbout, ...likes }) {
  return dialog(root, { cls: 'ask-sheet settings', title: 'Ajustes' }, (done, title) => askShape(chispaFace('happy'), [title, switches(likes)], [go(done, null, 'Listo'), quiet(ABOUT, () => done(onAbout))]));
}

/**
 * What the game is, who makes it and what it is made of.
 * @param version of the app: a browser has none
 * @param onSource, onPolicy open the code and the privacy policy, which also says how to write to us, in an app that knows where they are
 */
export function aboutSheet(root, { version, onSource, onPolicy }) {
  return dialog(root, { cls: 'ask-sheet about', title: ABOUT }, (done, title) => askShape(chispaFace('happy'), [title, brand(version ? `Versión ${version}` : 'Versión de navegador'),
    say('Un juego de preguntas en español.', 'Se juega sin conexión y sin crear una cuenta.'),
    say('Lo hace Starling Germosen', 'desde Santo Domingo, República Dominicana, con más de 16 años creando software.'),
    say('Es de código abierto.', 'Puedes ver cómo está hecho, usar el código y mejorarlo, siempre que menciones a su autor.'),
    h('p', { class: 'small' }, 'Usa las letras Lilita One y Nunito, y otras piezas libres. Sus licencias están junto al código.')],
    [go(done, null, 'Entendido'), onSource ? h('button', { class: 'btn soft', onclick: onSource }, 'Ver el código en GitHub') : null, onPolicy ? quiet('Privacidad y contacto', onPolicy) : null]));
}

/** Leaving costs nothing: the run waits where it was. */
export function pauseSheet(root, { keeps, onClose, onRestart, onExit, ...likes }) {
  return dialog(root, { cls: 'ask-sheet pause', title: 'En pausa', onClose }, (done, title) => askShape(
    chispaFace('think'), [title, switches(likes)],
    [go(done, null, 'Seguir'), onRestart ? h('button', { class: 'btn soft', onclick: () => done(onRestart) }, 'Empezar de nuevo') : null,
      quiet(keeps ? 'Salir al mapa (el viaje te espera)' : 'Salir al mapa', () => done(onExit))]));
}

export function weekSheet(root, { profile, teaser }) {
  return dialog(root, { cls: 'ask-sheet', title: 'Tu semana' }, (done, title) => askShape(
    chispaFace(profile.today.rides ? 'joy' : 'happy'), [title, dayStrip(profile), h('p', {}, weekText(profile)), teaserCard(teaser)], go(done, null, 'Volver al mapa')));
}

/** A long day has a place to stop, with something for tomorrow. It closes nothing: the main button goes on. */
export function closingSheet(root, { profile, teaser, onDone, onStay }) {
  return dialog(root, { cls: 'ask-sheet closing-day', title: '¡Qué buen día!' }, (done, title) => askShape(
    who(soleno('happy'), { x: -52, y: -100, w: 118, h: 106 }, 'wide'),
    [title, h('p', {}, `${profile.today.learned ? `Hoy viste ${plural(profile.today.learned, 'cosa nueva', 'cosas nuevas')}. ` : ''}Puedes seguir todo lo que quieras.`),
    teaserCard(teaser, 'Te dejo una para pensar. Mañana la contestas:')],
    [go(done, onStay, 'Seguir jugando'), quiet('Hasta mañana', () => done(onDone))]));
}

/** The progress lives in the phone: this is how it leaves with its owner. @param onKeep, onBring do it, and return what there is to say */
function luggage({ onKeep, onBring }) {
  const line = h('p', { class: 'small', role: 'status' }, 'Se guarda en este teléfono, sin que hagas nada. Si te cambias a otro, llévate una copia.');
  const button = (text, action) => h('button', { class: 'btn soft', onclick: async () => {
    const said = await action();
    if (!said) return;
    line.textContent = said;
    pulse(line, 'lit');
  } }, text);
  return [h('h3', {}, 'Tu progreso'), line, h('div', { class: 'copies' }, button('Guardar una copia', onKeep), button('Traer una copia', onBring))];
}

const holds = ({ stations, stars, coins }) => {
  const all = [stations && plural(stations, 'estación', 'estaciones'), stars && plural(stars, 'estrella', 'estrellas'), coins && `${number(coins)} ${coins === 1 ? 'moneda' : 'monedas'}`].filter(Boolean);
  return all.length ? new Intl.ListFormat('es').format(all) : null;
};
/** Bringing a copy erases what there is: both are told before. @param copy, mine what `readCopy()` and `sums()` say */
export function copySheet(root, { copy, mine, onYes }) {
  const [theirs, ours] = [holds(copy), holds(mine)];
  const text = `${copy.day ? `Es del ${dayName(copy.day)}. ` : ''}${theirs ? `Tiene ${theirs}.` : 'Está vacía.'}${ours ? ` Borra lo que hay aquí: ${ours}.` : ''}`;
  return confirmSheet(root, { title: '¿Traer esta copia?', text, face: 'think', yes: 'Traerla', no: 'Ahora no', onYes });
}

/** The list rolls up by itself to show a paint, and a finger that comes again this soon does not know what is under it now. */
const ROLL_MS = 900;

/**
 * The train belongs to the player: its colour, what is theirs for good and who is keeping the rest.
 * @param diary, onSkip, onPretend only while the game is being tried out. pretending: the shop of that trial is open
 */
export function trainSheet(root, { journey, steel, diary, deps, pretending, onPaint, onFunding, onKeep, onBring, onSkip, onPretend }) {
  const total = journey.levels.reduce((sum, l) => sum + l.stars, 0);
  const shelf = journey.shop.paints;
  let { profile } = journey;
  /** What the drawing wears: the paint of the train or, until it is paid, one that is only being tried on. */
  let worn = profile.paint;
  const isMine = ({ key, ticket }) => ticket || profile.paints.includes(key);
  const art = h('div', { class: 'train-art' });
  const paints = h('div', { class: 'paints', role: 'group', 'aria-label': 'Pintura del tren' });
  const fact = (value, label) => h('li', {}, h('b', {}, number(value)), h('span', {}, label));
  const facts = h('ul', { class: 'facts' }, fact(total, `de ${journey.levels.length * 3} estrellas`), fact(profile.gold, 'de oro'), fact(profile.steel, 'de acero'));
  const till = h('div', { class: 'try-on' });
  const stand = h('div', { class: 'stand' }, facts, till);
  const cars = [...steel.slice(0, 2).map((f) => steelWagon(f.topic)), wagon('musica'), wagon('mundo')].slice(0, 2);
  const put = async (key) => {
    const next = await onPaint(key);
    if (!next) return;
    if (next.coins < profile.coins) announce('¡Pintado!');
    profile = next;
    worn = next.paint;
    draw();
    paints.children[shelf.findIndex((paint) => paint.key === key)].focus({ preventScroll: true });
  };
  let rolled = -ROLL_MS;
  /** The drawing and what the paint costs have to be in sight of whoever tries it on. @returns whether the list has to roll */
  const rollUp = () => {
    const roll = art.parentNode;
    const away = roll.scrollTop > 8;
    if (away) {
      rolled = performance.now();
      roll.scrollTo({ top: 0, behavior: reducedMotion() ? 'instant' : 'smooth' });
    }
    return away;
  };
  const buy = (key) => { if (performance.now() - rolled < ROLL_MS) hop(till.children); else put(key); };
  /** A paint that is not of the player yet is tried on: nothing is bought without the button of its price. */
  const wear = async (paint) => {
    if (isMine(paint)) { await put(paint.key); return; }
    deps.sound.tap();
    if (worn === paint.key) { hop(till.children, rollUp() ? { delay: 400 } : {}); till.querySelector('button')?.focus({ preventScroll: true }); return; }
    worn = paint.key;
    draw();
    const short = paint.price - profile.coins;
    announce(`Así queda de ${paint.name}. ${short > 0 ? `${lacks(short)}. ${EARN}` : `Pintarlo cuesta ${paint.price} monedas.`}`);
    rollUp();
  };
  const draw = () => {
    art.innerHTML = svg(`<g transform="translate(112 0)">${loco('joy', worn)}</g><g transform="translate(56 0)">${cars[0]}</g>${cars[1]}`, { x: -2, y: -84, w: 232, h: 90 });
    if (art.isConnected) pulse(art, 'bump');
    const tried = worn === profile.paint ? null : shelf.find(({ key }) => key === worn);
    // Where the figures take one row, what comes in their place is as tall, and nothing moves under the finger.
    const { offsetHeight: tall } = facts;
    if (tall) stand.style.setProperty('--row', `${tall > facts.firstElementChild.offsetHeight ? 0 : tall}px`);
    stand.classList.toggle('trying', Boolean(tried));
    till.replaceChildren(...(!tried ? [] : tried.price > profile.coins ? [h('b', {}, lacks(tried.price - profile.coins)), h('small', {}, EARN)]
      : [h('button', { class: 'btn sun', onclick: () => buy(tried.key) }, 'Pintarlo', coinArt(), number(tried.price))]));
    redraw(paints, shelf.map((paint) => {
      const { key, name, price } = paint;
      const on = key === profile.paint;
      return h('button', { class: `paint${on ? ' on' : ''}${tried === paint ? ' tried' : ''}`, 'aria-pressed': String(on), onclick: () => wear(paint) },
        h('span', { svg: svg(loco('happy', key), { x: -4, y: -84, w: 122, h: 88 }) }), h('b', {}, name), isMine(paint) ? h('small', {}, on ? 'puesta' : 'tuya') : h('small', {}, coinArt(), number(price)));
    }));
  };
  draw();
  const keepers = Object.entries(profile.rivals).filter(([, n]) => n > 0);
  const roll = (title, done) => h('div', { class: 'sheet-roll' }, art, title, stand, paints,
    keepers.length ? [h('h3', {}, 'Vagones que te deben'), h('ul', { class: 'keepers' }, keepers.map(([key, n]) => h('li', {}, h('span', { svg: svg(rival(key), RIVAL_BOX) }), h('span', {}, h('b', {}, `${RIVALS[key].name} · ${plural(n, 'vagón', 'vagones')}`), h('small', {}, RIVALS[key].does)))))] : null,
    h('h3', {}, 'Vagones de acero'),
    steel.length ? h('ul', { class: 'steel' }, steel.slice(0, 12).map((f) => h('li', { class: f.cloudy ? 'cloudy' : '' }, h('span', { svg: svg(steelWagon(f.topic), { x: -2, y: -56, w: 60, h: 58 }) }), h('span', {}, h('b', {}, f.right), h('small', {}, f.cloudy ? 'Nublado: se te escapó. Gánalo en días distintos y vuelve a brillar.' : f.text)))))
      : h('p', { class: 'small' }, 'Un vagón de acero es algo que fallaste y después acertaste en días distintos, con una semana de por medio.'),
    luggage({ onKeep, onBring }),
    quiet(FUNDING, () => done(onFunding)),
    onSkip ? quiet('Adelantar un día (solo en esta prueba)', () => done(onSkip)) : null,
    onPretend ? quiet(pretending ? 'Quitar los anuncios y las compras de mentira' : 'Probar anuncios y compras (de mentira)', () => done(onPretend)) : null);
  return dialog(root, { cls: 'train', title: 'Mi tren' }, (done, title) => [roll(title, done), h('div', { class: 'sheet-foot' }, go(done, null, 'Volver al mapa'),
    diary ? shareDiary(diary, deps) : null)]);
}

