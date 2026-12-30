// Only for trying the game out: a shell that sells nothing and shows no advertisement of anybody, but talks as the app
// will (the contract is in js/host.js). It is how the shop can be seen before there is a store.
import { h, openSheet, wait } from './ui/dom.js';

const PRICES = { coins_300: 'US$0.99', coins_1000: 'US$2.99', golden_ticket: 'US$2.99' };
const NAMES = { coins_300: '300 monedas', coins_1000: '1,000 monedas', golden_ticket: 'Boleto dorado' };
const OWNED = 'braintrain.pretend.owned';
const MARK = 'prueba-';
const SECONDS = 5;
/** What a video or a store takes to come. */
const COMING_MS = 900;

const owned = {
  get list() { try { return JSON.parse(localStorage.getItem(OWNED)) ?? []; } catch { return []; } },
  set list(all) { try { localStorage.setItem(OWNED, JSON.stringify(all)); } catch { /* private mode */ } },
};

/** Whoever stops pretending gives back what nobody paid for, and can say another age the next time. The coins stay: they may be spent. */
export function giveBack(api) {
  owned.list = [];
  const { player } = api;
  const mine = player.receipts.filter((receipt) => receipt.startsWith(MARK));
  Object.assign(player, { born: null, ageAsked: false, unsaid: [] });
  if (mine.length) {
    player.receipts = player.receipts.filter((receipt) => !mine.includes(receipt));
    Object.assign(player, { ticket: false, paints: player.paints.filter((key) => key !== 'dorada'), paint: player.paint === 'dorada' ? 'uva' : player.paint });
  }
  api.save();
}

export class PretendShell {
  /** @param ads false: an app that only sells */
  constructor(root, { ads = true } = {}) {
    this.root = root;
    this.onMoney = () => {};
    this.funding = { ads, shop: true };
    this.once = [];
  }

  flush() {}

  say(message) { setTimeout(() => this.onMoney(message), 60); }

  send(type, rest) { this[type]?.(rest ?? {}); }

  stock({ once, many }) {
    this.once = once;
    this.say({ t: 'booth', videos: this.funding.ads, products: [...many, ...once].map((id) => ({ id, price: PRICES[id] })) });
    owned.list.forEach((purchase) => this.say({ t: 'bought', ...purchase }));
  }

  /** A dialog that stands for what the phone would put over the game. @returns whether it reached its end */
  over(title, build) {
    return new Promise((done) => {
      let good = false;
      let close = () => {};
      const finish = (ok) => { good = ok; close(); };
      const sheet = h('div', { class: 'sheet pretend', role: 'dialog', 'aria-modal': 'true', 'aria-label': title }, build(finish));
      close = openSheet(this.root, sheet, { onClose: () => done(good) });
    });
  }

  drop() { this.dropped = true; }

  async video() {
    this.dropped = false;
    await wait(COMING_MS);
    if (this.dropped) return;
    let left = SECONDS;
    let timer;
    const seen = await this.over('Un anuncio de prueba', (end) => {
      const count = h('b', {}, String(left));
      const out = h('button', { class: 'btn quiet', 'data-focus': true, onclick: () => end(left < 1) }, 'Cerrar sin premio');
      timer = setInterval(() => {
        left -= 1;
        count.textContent = String(left);
        if (left > 0) return;
        clearInterval(timer);
        out.textContent = 'Cerrar';
      }, 1000);
      return [h('p', { class: 'pretend-ad' }, h('small', {}, 'Anuncio de prueba'), 'Aquí iría el video de una empresa', count), out];
    }) || left < 1;
    clearInterval(timer);
    this.say({ t: 'video', seen, why: seen ? 'seen' : 'closed' });
  }

  async buy({ product }) {
    await wait(COMING_MS);
    const ok = await this.over('Una compra de prueba', (end) => [h('h2', {}, NAMES[product]), h('p', {}, `${PRICES[product]}. Es una prueba: no se cobra nada.`),
      h('button', { class: 'btn sun big', 'data-focus': true, onclick: () => end(true) }, 'Comprar'), h('button', { class: 'btn quiet', onclick: () => end(false) }, 'Ahora no')]);
    if (ok) {
      const purchase = { product, receipt: `${MARK}${Date.now().toString(36)}` };
      owned.list = [...owned.list, purchase];
      this.say({ t: 'bought', ...purchase });
    }
    this.say({ t: 'sold', product, why: ok ? 'done' : 'cancelled' });
  }

  restore() {
    const mine = owned.list.filter(({ product }) => this.once.includes(product));
    mine.forEach((purchase) => this.say({ t: 'bought', ...purchase }));
    this.say({ t: 'restored', found: mine.length });
  }

  /** What is used up is closed; what is for good stays, as in a real store. */
  granted({ receipt }) { owned.list = owned.list.filter((one) => one.receipt !== receipt || this.once.includes(one.product)); }
}
