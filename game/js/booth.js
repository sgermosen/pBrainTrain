// Everything about money, as the page sees it: what this app can sell and show, to whom, and what is given for it.
// Where nothing is sold (a browser, or an app built without it) it stays empty, and the game says nothing of it.
import { GameError } from './engine/game.js';
import { PRODUCTS } from './engine/world.js';

const kinds = Object.entries(PRODUCTS);
/** Bought one time and owned for good, or used up and bought again. */
const STOCK = { once: kinds.filter(([, what]) => what.ticket).map(([id]) => id), many: kinds.filter(([, what]) => what.coins).map(([id]) => id) };

export class Booth {
  /**
   * @param shell { send(type, rest), flush(), onMoney } the app, or what pretends to be one (js/pretend.js)
   * @param deps { askAge() asks the player and gives their profile, or null, onChange() there is something else to sell,
   *   onGrant({ product, news, profile }), onLate(given) what a video of a page that is gone had promised }
   */
  constructor(shell, api, deps) {
    Object.assign(this, { shell, api, ...deps });
    this.videos = false;
    this.products = [];
    this.waiting = {};
    shell.onMoney = (message) => this.hear(message);
  }

  /** Asks the app what it has. For a child it does not even ask: nothing about them reaches a store or an ads network. */
  open() {
    const { age } = this.api.profile();
    if (age === 'child') return;
    this.shell.send('stock', STOCK);
    this.tell(age);
  }

  tell(age) { if (age === 'teen' || age === 'adult') this.shell.send('age', { band: age }); }

  /** Whether there is anything to offer to this player. */
  sells({ age }) { return age !== 'child' && (this.videos || this.products.length > 0); }

  /** How one of the helps of the day would be paid: with the golden ticket, with a video or in no way. */
  pays({ helps, ticket, age }) {
    if (helps < 1) return null;
    if (ticket) return 'ticket';
    return this.videos && age !== 'child' ? 'video' : null;
  }

  /** The first time that it matters, and never again, the player says when they were born. */
  async grown() {
    let { age } = this.api.profile();
    if (age === 'unknown') {
      age = (await this.askAge())?.age ?? 'unknown';
      this.tell(age);
      this.onChange();
    }
    return age === 'teen' || age === 'adult';
  }

  /** Sends a request and waits for its answer. One of each kind at a time. */
  ask(type, answer, rest) {
    if (this.waiting[answer]) return Promise.resolve({ why: 'busy' });
    return new Promise((done) => {
      this.waiting[answer] = done;
      this.shell.send(type, rest);
    });
  }

  /** One of the helps of the day. @param wanted see `want()` in js/engine/game.js @returns what was given, or null */
  async help(wanted) {
    const { ticket } = this.api.profile();
    if (!ticket && !await this.grown()) return null;
    await this.api.want(wanted);
    if (!ticket) {
      const { seen, why } = await this.ask('video', 'video');
      if (why === 'none') throw new GameError('no_video', 'Ahora mismo no hay ningún video. Inténtalo más tarde.');
      if (!seen) return null;
    }
    return this.api.claim();
  }

  /** @returns how it ended: 'done', 'pending', 'cancelled', 'failed'… What was bought comes apart, in `onGrant` */
  async buy(product) { return await this.grown() ? (await this.ask('buy', 'sold', { product })).why : 'cancelled'; }

  /** @returns how many purchases the store found, null if it did not answer */
  async restore() { return await this.grown() ? (await this.ask('restore', 'restored')).found ?? null : 0; }

  hear(message) {
    const { t, ...rest } = message;
    if (t === 'booth') {
      Object.assign(this, { videos: Boolean(rest.videos), products: (rest.products ?? []).filter(({ id, price }) => Object.hasOwn(PRODUCTS, id) && price) });
      this.onChange();
    } else if (t === 'bought') this.keep(rest);
    else if (this.waiting[t]) {
      const done = this.waiting[t];
      delete this.waiting[t];
      done(rest);
    } else if (t === 'video' && rest.seen) this.late();
  }

  /** The store hears that it can close a purchase only when the progress already has it. */
  async keep({ product, receipt }) {
    let given;
    try { given = await this.api.grant({ product, receipt }); } catch { return; /* of another version: it stays open for the one that knows it */ }
    this.shell.flush();
    this.shell.send('granted', { receipt });
    this.onGrant({ product, ...given });
  }

  /** The page that asked for the video is gone, and what it had promised is written in the progress. */
  async late() {
    const given = await this.api.claim();
    if (given.what) this.onLate(given);
  }
}
