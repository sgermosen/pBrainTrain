// Everything about money, as the page sees it: what this app can sell and show, to whom, and what is given for it.
// Where nothing is sold (a browser, or an app built without it) it stays empty, and the game says nothing of it.
import { GameError } from './engine/game.js';
import { PRODUCTS } from './engine/world.js';

/** Who may be offered something: whoever has said that they are not a child. */
const GROWN = ['teen', 'adult'];
const kinds = Object.entries(PRODUCTS);
/** Bought one time and owned for good, or used up and bought again. */
const STOCK = { once: kinds.filter(([, what]) => what.ticket).map(([id]) => id), many: kinds.filter(([, what]) => what.coins).map(([id]) => id) };

export class Booth {
  /**
   * @param shell { send(type, rest), flush(), onMoney, settled, funding } the app, or what pretends to be one (js/pretend.js)
   * @param deps { askAge() asks the player and gives their profile, or null, onChange() there is something else to sell,
   *   onWait(type, giveUp) covers the page until what it gives back is called, onGrant({ product, news, asked, profile })
   *   where `asked` is false for a purchase that comes by itself, onLate(given) what a video had promised when nobody
   *   waits for it any more }
   */
  constructor(shell, api, deps) {
    Object.assign(this, { shell, api, ...deps });
    this.videos = false;
    this.products = [];
    this.waiting = null;
    shell.onMoney = (message) => this.hear(message);
  }

  /**
   * Asks the app what it has, once this page is sure to run on the good copy of the progress: a purchase that was given
   * on an old one would be lost. For a child it does not even ask: nothing about them reaches a store or an ads network.
   */
  async open() {
    await this.shell.settled;
    const { age } = this.api.profile();
    if (age === 'child') return;
    this.shell.send('stock', STOCK);
    this.tell(age);
  }

  tell(age) { if (GROWN.includes(age)) this.shell.send('age', { band: age }); }

  /** What this app lives on, have it something to show now or not. It is the same for everybody. */
  get funding() { return this.shell.funding; }

  /** Whether there is anything to offer to this player. The golden ticket needs neither signal nor store. */
  sells({ age, ticket }) { return age !== 'child' && (this.videos || this.products.length > 0 || ticket); }

  /** How one of the helps of the day would be paid: with the golden ticket, with a video or in no way. Whoever has not said their age is offered nothing. */
  pays({ helps, ticket, age }) {
    if (helps < 1) return null;
    if (ticket) return 'ticket';
    return this.videos && GROWN.includes(age) ? 'video' : null;
  }

  /** The first time that it matters, and never again, the player says when they were born. */
  async grown() {
    let { age } = this.api.profile();
    if (age === 'unknown') {
      age = (await this.askAge())?.age ?? 'unknown';
      this.tell(age);
      this.onChange();
    }
    return GROWN.includes(age);
  }

  /** The question comes by itself only once, at a quiet moment and before anything has been offered: nobody can tell what the answer changes. */
  async meet() {
    const profile = this.api.profile();
    if (profile.age !== 'unknown' || profile.ageAsked || !this.sells(profile)) return;
    await this.api.askedAge();
    await this.grown();
  }

  /** Sends a request and waits for its answer, one at a time and with the page covered. An app that does not answer leaves nobody waiting: the player can give up. */
  async ask(type, answer, rest = {}) {
    if (this.waiting) return { why: 'busy' };
    const reply = new Promise((done) => { this.waiting = { answer, product: rest.product, done }; });
    const uncover = this.onWait(type, () => {
      if (!this.waiting) return;
      // A video that comes now would open over whatever the player is doing.
      if (type === 'video') this.shell.send('drop');
      this.waiting.done({ why: 'left' });
    });
    this.shell.send(type, rest);
    try { return await reply; } finally { this.waiting = null; uncover(); }
  }

  /** One of the helps of the day. @param wanted see `want()` in js/engine/game.js @returns what was given, or null */
  async help(wanted) {
    const { ticket } = this.api.profile();
    if (this.waiting || (!ticket && !await this.grown())) return null;
    await this.api.want(wanted);
    if (!ticket) {
      const { seen, why } = await this.ask('video', 'video');
      if (why === 'none') throw new GameError('no_video', 'Inténtalo dentro de un rato.');
      if (!seen) return null;
    }
    return this.api.claim();
  }

  /** @returns how it ended: 'done', 'pending', 'cancelled', 'failed', 'left'… What was bought comes apart, in `onGrant` */
  async buy(product) { return await this.grown() ? (await this.ask('buy', 'sold', { product })).why : 'cancelled'; }

  /** @returns how many purchases the store found, null if it did not answer */
  async restore() { return await this.grown() ? (await this.ask('restore', 'restored')).found ?? null : 0; }

  hear(message) {
    const { t, ...rest } = message;
    if (t === 'booth') {
      Object.assign(this, { videos: Boolean(rest.videos), products: (rest.products ?? []).filter(({ id, price }) => Object.hasOwn(PRODUCTS, id) && price) });
      this.onChange();
    } else if (t === 'bought') this.keep(rest);
    else if (this.waiting?.answer === t && this.waiting.product === rest.product) this.waiting.done(rest);
    else if (t === 'video' && rest.seen) this.late();
  }

  /** The store hears that it can close a purchase only when the progress already has it. */
  async keep({ product, receipt }) {
    const asked = this.waiting?.answer === 'restored' || this.waiting?.product === product;
    let given;
    try { given = await this.api.grant({ product, receipt }); } catch { return; /* of another version: it stays open for the one that knows it */ }
    this.shell.flush();
    this.shell.send('granted', { receipt });
    this.onGrant({ product, asked, ...given });
  }

  /** Whoever asked for the video is gone or gave up, and what it had promised is written in the progress. */
  async late() {
    const given = await this.api.claim();
    if (given.what) this.onLate(given);
  }
}
