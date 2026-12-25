// Whatever has to do with money on the screen: how the game is paid for, the shop, the question about the age and the
// offers of a platform. Nothing here rushes anybody: no countdowns, no crossed-out prices, no «last chance to buy».
import { coin, clip, loco, svg, ticket } from '../art/sprites.js';
import { lump } from '../art/yard.js';
import { HELP_COINS } from '../engine/world.js';
import { h, number, redraw } from './dom.js';
import { askShape, chispaFace, coinArt, dialog, go, quiet } from './sheets.js';

const MONTHS = ['enero', 'febrero', 'marzo', 'abril', 'mayo', 'junio', 'julio', 'agosto', 'septiembre', 'octubre', 'noviembre', 'diciembre'];
const box = (w, h) => ({ x: -w / 2, y: -h / 2, w, h });
const clipArt = () => h('span', { class: 'coin', svg: svg(clip(), box(28, 28)) });
const golden = () => ticket('#FFC531', '#E08A00');

/* ---------- How the game is paid for ---------- */

/** @param on whether there are videos and purchases already in this app */
export function fundingSheet(root, { on }) {
  const say = (lead, text) => h('p', {}, h('b', {}, lead), ` ${text}`);
  return dialog(root, { cls: 'ask-sheet funding', title: '¿Cómo se paga este juego?' }, (done, title) => askShape(chispaFace('happy'), [title,
    say('Jugar es gratis.', 'Todas las estaciones, el Expreso del día y la revancha.'),
    on ? say('Se financia con anuncios y compras.', 'Los anuncios son videos que tú decides ver a cambio de algo. Nunca cortan una pregunta ni salen solos.')
      : say('Se financiará con anuncios y compras.', 'Hoy no hay ninguno de los dos. Los anuncios serán videos que tú decides ver a cambio de algo: nunca cortarán una pregunta ni saldrán solos.'),
    say('Comprar es opcional.', `Lo que se vende ${on ? 'da' : 'dará'} monedas, carbón o pintura. Las estaciones se ganan respondiendo.`),
    h('p', {}, h('b', {}, 'Los niños no ven anuncios ni compras.'))], go(done, null, 'Entendido')));
}

/* ---------- The age ---------- */

/**
 * Asks for the month and the year of birth, without saying what the answer changes nor suggesting any. It is answered
 * with buttons, so that the keyboard of the phone covers nothing, and read back once: afterwards it cannot be changed.
 * @param onAge({ year, month }) keeps it; it throws if that date cannot be
 */
export function ageSheet(root, { onAge, onClose }) {
  let [month, digits] = [0, ''];
  const step = h('div', { class: 'age-step' });
  const put = (...content) => { step.replaceChildren(...content); step.querySelector('button')?.focus({ preventScroll: true }); };
  return dialog(root, { cls: 'ask-sheet age', title: '¿Cuándo naciste?', onClose }, (done, title) => {
    const askMonth = () => put(h('p', {}, 'Primero, el mes.'), h('div', { class: 'months' }, MONTHS.map((name, i) => h('button', { onclick: () => { month = i + 1; digits = ''; askYear(); } }, name))));
    const askYear = (note = 'Ahora, el año.') => {
      const shown = h('p', { class: 'year', role: 'status' }, digits.padEnd(4, '–'));
      const press = (key) => {
        digits = key === '⌫' ? digits.slice(0, -1) : digits + key;
        shown.textContent = digits.padEnd(4, '–');
        if (digits.length === 4) confirm();
      };
      put(h('p', {}, note), shown, h('div', { class: 'keypad' }, [...'123456789', '⌫', '0'].map((key) => h('button', { 'aria-label': key === '⌫' ? 'Borrar' : null, onclick: () => press(key) }, key))));
    };
    const confirm = () => put(h('p', { class: 'year' }, `${MONTHS[month - 1]} de ${digits}`), h('button', { class: 'btn sun big', onclick: async () => {
      try { await onAge({ year: Number(digits), month }); done(); } catch { digits = ''; askYear('Esa fecha no puede ser. ¿En qué año?'); }
    } }, 'Así es'), quiet('Corregir', askMonth));
    askMonth();
    return askShape(chispaFace('happy'), [title, h('p', { class: 'small' }, 'Se guarda solo en este teléfono.'), step], quiet('Ahora no', () => done()));
  });
}

/* ---------- The shop ---------- */

const ENDS = {
  done: '¡Gracias! Ya es tuyo.', pending: 'La tienda todavía no confirma el pago. Cuando lo haga, llega solo.', failed: 'La compra no se hizo. Inténtalo más tarde.',
  back: 'Listo: lo que compraste está aquí.', none: 'No hay compras que recuperar.', lost: 'La tienda no contestó. Inténtalo más tarde.',
};
const PACK = { coins_300: 300, coins_1000: 1000 };

/**
 * @param booth what is for sale and how a help would be paid (js/booth.js)
 * @param look() the player as they are now
 * @param onHelp() gives the coins of a video @param onBuy(product) tells how it ended @param onRestore() how many were found, or null
 */
export function boothSheet(root, { booth, look, onHelp, onBuy, onRestore, onFunding }) {
  let busy = false;
  const purse = h('p', { class: 'booth-purse' });
  const news = h('p', { class: 'booth-news', role: 'status' });
  const list = h('div', { class: 'offers' });
  const offer = ({ art, name, hint, price, wide, disabled = busy }, act) => h('button', { class: `offer${wide ? ' wide' : ''}`, disabled, onclick: () => run(act) },
    h('span', { class: 'offer-art', svg: art }), h('span', { class: 'offer-words' }, h('b', {}, name), hint ? h('small', {}, hint) : null), price ? h('i', {}, price) : null);
  const draw = () => {
    const player = look();
    purse.replaceChildren(coinArt(), number(player.coins));
    const how = booth.pays(player);
    const priceOf = (id) => booth.products.find((one) => one.id === id)?.price;
    redraw(list, [
      how || booth.videos ? offer({ art: how === 'ticket' ? svg(golden(), box(34, 26)) : svg(clip(), box(30, 24)), name: `${HELP_COINS} monedas`, wide: true, disabled: busy || !how,
        hint: how ? `${how === 'ticket' ? 'Con tu boleto dorado' : 'Con un video'}. Hoy te quedan ${player.helps}.` : 'Mañana hay más.' }, onHelp) : null,
      ...Object.entries(PACK).filter(([id]) => priceOf(id)).map(([id, coins]) => offer({ art: svg(coin(), box(26, 26)), name: `${number(coins)} monedas`, price: priceOf(id) }, () => onBuy(id))),
      player.ticket ? h('div', { class: 'offer wide mine' }, h('span', { class: 'offer-art', svg: svg(golden(), box(34, 26)) }), h('span', {}, h('b', {}, 'Boleto dorado'), h('small', {}, 'Ya lo tienes.')))
        : priceOf('golden_ticket') ? offer({ art: svg(loco('happy', 'dorada'), { x: -4, y: -84, w: 122, h: 88 }), name: 'Boleto dorado', price: priceOf('golden_ticket'), wide: true,
          hint: 'Se paga una sola vez: las ayudas de cada día sin ver videos, y tu locomotora dorada.' }, () => onBuy('golden_ticket')) : null,
    ].filter(Boolean));
  };
  /** One thing at a time, and nothing can be pressed twice. @param act what to do; it may tell how it ended */
  const run = async (act) => {
    if (busy) return;
    busy = true;
    news.textContent = '';
    draw();
    const end = await act();
    busy = false;
    news.textContent = ENDS[end] ?? '';
    draw();
  };
  const restore = async () => { const found = await onRestore(); return found === null ? 'lost' : found ? 'back' : 'none'; };
  draw();
  const opened = dialog(root, { cls: 'train booth', title: 'Taquilla' }, (done, title) => [
    h('div', { class: 'sheet-roll' }, title, purse, news, list, h('p', { class: 'small' }, 'Nada de esto hace falta para avanzar.'),
      quiet('Recuperar mis compras', () => run(restore)), quiet('¿Cómo se paga este juego?', () => done(onFunding))),
    h('div', { class: 'sheet-foot' }, go(done, null, 'Volver al mapa'))]);
  return { ...opened, refresh: draw };
}

/* ---------- On the platform ---------- */

const lumps = (n) => h('span', { class: 'rescue-art', 'aria-hidden': true }, Array.from({ length: n }, () => h('i', { svg: lump() })));

/** Runs one of the ways of an offer, once. When it comes to nothing the offer is made again, if it still can be. */
const once = (card, act, again) => async () => {
  card.querySelectorAll('button').forEach((el) => el.setAttribute('disabled', ''));
  if (!await act()) card.replaceWith(again() ?? '');
};

/** A lost ride that still arrives with some more coal. The free way out keeps the big button, at the foot of the platform. */
export function rescueCard({ rescue, profile }, deps) {
  const { booth, onRefuel, api } = deps;
  if (!rescue || !onRefuel) return null;
  const { coal, price } = rescue;
  const card = h('div', { class: 'rescue' }, lumps(coal), h('p', {}, price ? `Con ${coal} de carbón más todavía llegas.` : 'Quien las acierta todas no se queda a pie: toma más carbón.'));
  const way = (by, ...words) => h('button', { class: 'btn soft', onclick: once(card, () => onRefuel(by), () => rescueCard({ rescue, profile: api.profile() }, deps)) }, words);
  const how = price ? booth?.pays(profile) : null;
  const ways = [
    price ? null : way('gift', 'Seguir el viaje'),
    price && profile.coins >= price ? way('coins', 'Seguir', h('i', {}, coinArt(), number(price))) : null,
    how ? way('help', how === 'ticket' ? 'Seguir con tu boleto' : [clipArt(), 'Seguir con un video']) : null,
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
    if (given) card.replaceChildren(h('p', { class: 'record' }, `¡${number(given.coins)} más! Ya tienes ${number(given.profile.coins)}.`));
    return Boolean(given);
  }, () => doubleUp({ coins, profile: api.profile() }, deps)) }, how === 'ticket' ? `Otras ${number(coins)} con tu boleto` : [clipArt(), `Otras ${number(coins)} con un video`]));
  return card;
}
