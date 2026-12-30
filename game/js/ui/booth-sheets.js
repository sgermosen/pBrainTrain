// Whatever has to do with money on the screen: how the game is paid for, the shop, the question about the age and the
// offers of a platform. Nothing here rushes anybody: no countdowns, no crossed-out prices, no «last chance to buy».
import { coin, clip, loco, svg, ticket, wheel } from '../art/sprites.js';
import { lump } from '../art/yard.js';
import { HELP_COINS } from '../engine/world.js';
import { announce, h, isOnTop, number, plural, redraw, refuse } from './dom.js';
import { askShape, chispaFace, coinArt, dialog, FUNDING, go, quiet } from './sheets.js';

const MONTHS = ['enero', 'febrero', 'marzo', 'abril', 'mayo', 'junio', 'julio', 'agosto', 'septiembre', 'octubre', 'noviembre', 'diciembre'];
const box = (w, h) => ({ x: -w / 2, y: -h / 2, w, h });
const clipArt = () => h('span', { class: 'coin', svg: svg(clip(), box(28, 28)) });
const golden = () => ticket('#FFC531', '#E08A00');

/* ---------- How the game is paid for ---------- */

/**
 * It says what this app has today, and in the future what it will have. That children get neither is told in the
 * privacy policy and not here: whoever read it before the question about the age would know what to answer.
 * @param ads whether there are videos in this app @param shop whether something is sold
 * @param onPolicy opens the privacy policy, in an app that has one
 */
export function fundingSheet(root, { ads, shop, onPolicy, onContribute }) {
  const say = (lead, text) => h('p', {}, h('b', {}, lead), ` ${text}`);
  const how = [ads ? 'anuncios' : null, shop ? 'compras' : null].filter(Boolean).join(' y ');
  return dialog(root, { cls: 'ask-sheet funding', title: FUNDING }, (done, title) => askShape(chispaFace('happy'), [title,
    say('Jugar es gratis.', 'Todas las estaciones, el Expreso del día y la revancha.'),
    how ? say(`Se financia con ${how}.`, ads ? 'Los anuncios son videos que solo salen si los pides: nunca cortan una pregunta.' : 'No hay ninguna que haga falta para avanzar.')
      : say('Hoy no hay anuncios ni compras.', 'Se financia con fondos personales de su creador.'),
    shop ? say('Comprar es opcional.', 'Lo que se vende da monedas, carbón o pintura. Las estaciones se ganan respondiendo.') : null,
    onContribute ? say('¿Te gusta el juego?', 'Hay varias formas de ayudarlo a crecer, con dinero o sin él.') : null],
    [go(done, null, 'Entendido'), onContribute ? h('button', { class: 'btn soft', onclick: onContribute }, 'Ver cómo contribuir') : null, onPolicy ? quiet('Política de privacidad', onPolicy) : null]));
}

/* ---------- The age ---------- */

/**
 * Asks for the month and the year of birth, without saying what the answer changes nor suggesting any. It is answered
 * with buttons, so that the keyboard of the phone covers nothing, and read back once: afterwards it cannot be changed.
 * @param onAge({ year, month }) keeps it; it throws if that date cannot be
 */
export function ageSheet(root, { onAge, onClose }) {
  let month = 0;
  let digits = '';
  const step = h('div', { class: 'age-step' });
  /** The first thing of each step is what it asks or reads back. */
  const put = (...content) => { step.replaceChildren(...content); step.querySelector('button')?.focus({ preventScroll: true }); announce(content[0].textContent); };
  const opened = dialog(root, { cls: 'ask-sheet age', title: '¿Cuándo naciste?', onClose }, (done, title) => {
    const askMonth = () => put(h('p', {}, 'Primero, el mes.'), h('div', { class: 'months' }, MONTHS.map((name, i) => h('button', { onclick: () => { month = i + 1; digits = ''; askYear(); } }, name))));
    const askYear = (note = 'Ahora, el año.') => {
      const shown = h('p', { class: 'year', role: 'status' });
      const write = () => shown.replaceChildren(digits, h('span', { 'aria-hidden': true }, '–'.repeat(4 - digits.length)));
      const press = (key) => {
        digits = key === '⌫' ? digits.slice(0, -1) : digits + key;
        if (digits.length === 4) confirm(); else write();
      };
      write();
      put(h('p', {}, note), shown, h('div', { class: 'keypad' }, [...'123456789', '⌫', '0'].map((key) => h('button', { 'aria-label': key === '⌫' ? 'Borrar' : null, onclick: () => press(key) }, key))));
    };
    const confirm = () => put(h('p', { class: 'year' }, `${MONTHS[month - 1]} de ${digits}`), h('button', { class: 'btn sun big', onclick: async () => {
      try { await onAge({ year: Number(digits), month }); done(); } catch { digits = ''; askYear('Esa fecha no puede ser. ¿En qué año?'); }
    } }, 'Así es'), quiet('Corregir', askMonth));
    askMonth();
    return askShape(chispaFace('happy'), [title, h('p', { class: 'small' }, 'No le mandamos esta fecha a nadie.'), step], quiet('Ahora no', () => done()));
  });
  step.querySelector('button')?.focus({ preventScroll: true });
  return opened;
}

/* ---------- While the app looks for a video or the store answers ---------- */

const WAITS = { video: 'Buscando un anuncio…', buy: 'Abriendo la tienda…', restore: 'Preguntando en la tienda…' };
const PATIENCE = 12;

/**
 * Covers the page: a video that takes long must not find the player in the middle of a question. Only when it takes too
 * long there is a way out, and what was paid for comes all the same.
 * @param away() nobody is looking: the video has begun, the store asks something, or the phone is in a pocket
 * @returns what takes it away
 */
export function waitSheet(root, { type, onLeave, away }) {
  let left = PATIENCE;
  const { close, sheet } = dialog(root, { cls: 'wait', title: WAITS[type], onClose: onLeave, held: () => left > 0 }, (done, title) => {
    title.setAttribute('tabindex', '-1');
    return [h('span', { class: 'wait-wheel', 'aria-hidden': true, svg: svg(wheel(20), box(44, 44)) }), title];
  });
  sheet.querySelector('h2').focus();
  const timer = setInterval(() => {
    if (away?.() || !isOnTop(close)) return;
    left -= 1;
    if (left) return;
    clearInterval(timer);
    sheet.append(h('p', {}, 'Está tardando más de la cuenta.'), quiet('Dejarlo', close));
    sheet.querySelector('button').focus();
  }, 1000);
  return () => { clearInterval(timer); close(); };
}

/* ---------- The shop ---------- */

const ENDS = {
  pending: 'La tienda todavía no confirma el pago. Cuando lo haga, tu compra llega sola.', left: 'La tienda no contestó. Si llegaste a pagar, tu compra llega sola.',
  failed: 'La compra no se hizo. Inténtalo más tarde.', back: 'Listo: lo que compraste está aquí.',
  none: 'No hay compras que recuperar. Las monedas se entregan una sola vez.', lost: 'La tienda no contestó. Inténtalo más tarde.',
};
const THANKS = { golden_ticket: '¡Gracias! Tu locomotora ya es dorada. La cambias cuando quieras en «Mi tren».' };
const PACK = { coins_300: 300, coins_1000: 1000 };
/** What has arrived, as it is told to whoever bought it. */
export const yours = (product) => (PACK[product] ? `tus ${number(PACK[product])} monedas` : 'tu boleto dorado');

/**
 * @param booth what is for sale and how a help would be paid (js/booth.js)
 * @param look() the player as they are now
 * @param onHelp() gives the coins of a video, or null @param onBuy(product) tells how it ended @param onRestore() how many were found, or null
 */
export function boothSheet(root, { booth, look, onHelp, onBuy, onRestore, onFunding }) {
  let busy = false;
  // With only ads there is nothing to recover, and with only purchases the ticket spares nobody a video.
  const { ads, shop } = booth.funding;
  const purse = h('p', { class: 'booth-purse' });
  const news = h('p', { class: 'booth-news', role: 'status', tabindex: '-1' });
  const list = h('div', { class: 'offers' });
  const offer = ({ art, name, hint, price, wide, rest = false }, act) => {
    const el = h('button', { class: `offer${wide ? ' wide' : ''}${rest ? ' rest' : ''}`, disabled: busy, 'aria-disabled': rest ? 'true' : null, onclick: () => (rest ? refuse(el, [opened.sheet.querySelector('[data-focus]')]) : run(act)) },
      h('span', { class: 'offer-art', svg: art }), h('span', { class: 'offer-words' }, h('b', {}, name), hint ? h('small', {}, hint) : null), price ? h('i', {}, price) : null);
    return el;
  };
  const draw = () => {
    const player = look();
    purse.replaceChildren(coinArt(), number(player.coins));
    const how = booth.pays(player);
    const priceOf = (id) => booth.products.find((one) => one.id === id)?.price;
    redraw(list, [
      how || booth.videos || player.ticket ? offer({ art: how === 'ticket' ? svg(golden(), box(34, 26)) : svg(clip(), box(30, 24)), name: `${HELP_COINS} monedas`, wide: true, rest: !how,
        hint: how ? `${how === 'ticket' ? 'Con tu boleto dorado' : 'Viendo un anuncio'}. Hoy te ${player.helps === 1 ? 'queda' : 'quedan'} ${plural(player.helps, 'ayuda', 'ayudas')}.` : 'Mañana hay más.' }, help) : null,
      ...Object.entries(PACK).filter(([id]) => priceOf(id)).map(([id, coins]) => offer({ art: svg(coin(), box(26, 26)), name: `${number(coins)} monedas`, price: priceOf(id) }, () => buy(id))),
      player.ticket ? h('div', { class: 'offer wide mine' }, h('span', { class: 'offer-art', svg: svg(golden(), box(34, 26)) }), h('span', {}, h('b', {}, 'Boleto dorado'), h('small', {}, 'Ya lo tienes.')))
        : priceOf('golden_ticket') ? offer({ art: svg(loco('happy', 'dorada'), { x: -4, y: -84, w: 122, h: 88 }), name: 'Boleto dorado', price: priceOf('golden_ticket'), wide: true,
          hint: `${ads ? 'Tus tres ayudas de cada día, monedas o carbón, sin ver anuncios' : 'Tres ayudas cada día, monedas o carbón'}. Y la locomotora dorada. Se paga una sola vez.` }, () => buy('golden_ticket')) : null,
    ].filter(Boolean));
  };
  /** One thing at a time, and nothing can be pressed twice. How it ended is said, and the focus goes there. @param act tells what to say */
  const run = async (act) => {
    if (busy) return;
    const at = [...list.children].indexOf(document.activeElement);
    busy = true;
    news.textContent = '';
    draw();
    const end = await act();
    busy = false;
    // A purchase of another day may have arrived meanwhile, and that is told too.
    news.textContent = [news.textContent, end].filter(Boolean).join(' ');
    draw();
    const pressed = list.children[at];
    const next = news.textContent ? news : pressed && !pressed.disabled ? pressed : list.querySelector('button:not([disabled])');
    next?.focus({ preventScroll: true });
    // What was pressed may be at the bottom of the list.
    if (next === news) news.scrollIntoView({ block: 'nearest' });
  };
  const help = async () => { const given = await onHelp(); return given && `¡${given.coins} monedas más!`; };
  const buy = async (id) => { const end = await onBuy(id); return end === 'done' ? THANKS[id] ?? '¡Gracias! Ya son tuyas.' : ENDS[end]; };
  const restore = async () => { const found = await onRestore(); return ENDS[found === null ? 'lost' : found ? 'back' : 'none']; };
  draw();
  const opened = dialog(root, { cls: 'train booth', title: 'Taquilla' }, (done, title) => [
    h('div', { class: 'sheet-roll' }, title, purse, news, list, h('p', { class: 'small' }, `Nada de esto hace falta para avanzar.${shop ? ' El boleto dorado se recupera en otro teléfono con la misma cuenta de la tienda; las monedas, no.' : ''}`),
      shop ? quiet('Recuperar mis compras', () => run(restore)) : null, quiet(FUNDING, () => done(onFunding))),
    h('div', { class: 'sheet-foot' }, go(done, null, 'Volver al mapa'))]);
  return { ...opened, refresh: draw, tell: (text) => { news.textContent = text; news.scrollIntoView({ block: 'nearest' }); } };
}

/* ---------- On the platform ---------- */

const lumps = (n) => h('span', { class: 'rescue-art', 'aria-hidden': true }, Array.from({ length: n }, () => h('i', { svg: lump() })));

/**
 * Runs one of the ways of an offer, once. When it comes to nothing the offer is made again, if it still can be, and the
 * focus stays on the same way: on another one the next key would pay with something else.
 */
const once = (card, act, again) => async ({ currentTarget }) => {
  const pressed = currentTarget.textContent;
  card.querySelectorAll('button').forEach((el) => el.setAttribute('disabled', ''));
  if (await act()) return;
  const next = again();
  card.replaceWith(next ?? '');
  const ways = [...(next?.querySelectorAll('button') ?? [])];
  (ways.find((el) => el.textContent === pressed) ?? ways[0])?.focus({ preventScroll: true });
};

/** A lost ride that still arrives with some more coal. The free way out keeps the big button, at the foot of the platform. */
export function rescueCard({ rescue, profile }, deps) {
  const { booth, onRefuel, api } = deps;
  if (!rescue || !onRefuel) return null;
  const { coal, price } = rescue;
  const card = h('div', { class: 'rescue' }, lumps(coal), h('p', {}, price ? `Con ${coal} de carbón más todavía puedes completar el pedido y ganar una estrella.` : 'Quien las acierta todas no se queda a pie: toma más carbón, completa el pedido y gana una estrella.'));
  const way = (by, words, label = null) => h('button', { class: 'btn soft', 'aria-label': label, onclick: once(card, () => onRefuel(by), () => rescueCard({ rescue, profile: api.profile() }, deps)) }, words);
  const how = price ? booth?.pays(profile) : null;
  const ways = [
    price ? null : way('gift', 'Seguir el viaje'),
    price && profile.coins >= price ? way('coins', ['Seguir', h('i', {}, coinArt(), number(price))], `Seguir por ${price} monedas`) : null,
    how ? way('help', how === 'ticket' ? 'Seguir con tu boleto' : [clipArt(), 'Ver un anuncio y seguir']) : null,
  ].filter(Boolean);
  if (!ways.length) return null;
  card.append(...ways);
  return card;
}

/** The coins of an arrival, twice. */
export function doubleUp({ coins, profile }, deps) {
  const { booth, onDouble, api } = deps;
  const how = coins && onDouble ? booth?.pays(profile) : null;
  if (!how) return null;
  const card = h('div', { class: 'double' });
  card.append(h('button', { class: 'btn soft', onclick: once(card, async () => {
    const given = await onDouble();
    if (!given) return false;
    const told = h('p', { class: 'record', tabindex: '-1' }, `¡${number(given.coins)} monedas más! Ya tienes ${number(given.profile.coins)}.`);
    card.replaceChildren(told);
    told.focus({ preventScroll: true });
    announce(told.textContent);
    return true;
  }, () => doubleUp({ coins, profile: api.profile() }, deps)) }, how === 'ticket' ? `${number(coins)} monedas más con tu boleto` : [clipArt(), `${number(coins)} monedas más con un anuncio`]));
  return card;
}
