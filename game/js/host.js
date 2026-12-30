// What surrounds the page: a browser, or the app that carries it in a web view. The game works in both. Inside the
// app the shell keeps the progress, vibrates, shares and sends the back button.
//
// Messages are JSON in both directions.
//   page to shell: hello, drawn, save { data }, haptic { kind }, share { text }, open { what: 'privacy', 'contribute'
//                  or 'source' }, exit, keep { data } (a copy of the progress in a file, wherever the player says),
//                  pick (the text of one)
//   shell to page: host { save, top, bottom, platform, version, ads, shop, policy, contribute, source }, back,
//                  sleep { on }, link { hash }, kept { why: 'done', 'cancelled' or 'failed' }, picked { text: null if
//                  they choose none }
//                  ads, shop: what this app lives on, have it something to show now or not; policy, contribute, source:
//                  it can open its privacy policy, the page that says how to help the game and the one of its code
// About money (js/booth.js), and only in a build that has it switched on:
//   page to shell: stock { once, many }, age { band }, video, drop (nobody waits for that video any more: it must not
//                  open), buy { product }, restore, granted { receipt }
//   shell to page: booth { videos, products: [{ id, price }] }, video { seen, why }, bought { product, receipt },
//                  sold { product, why }, restored { found }
const KEY = 'braintrain.save';
const ASIDE = `${KEY}.broken`;
const ANSWER_MS = 2500;
const SAVE_MS = 400;
const LINK_MS = 120;
const COPY_MS = 60_000;
const MONEY = ['booth', 'video', 'bought', 'sold', 'restored'];
const BUZZ = { light: 10, success: [14, 40, 22], error: [34, 50, 34] };

const inside = location.hostname === '0.0.0.1';

function bridge() {
  return new Promise((done, fail) => {
    const script = document.createElement('script');
    script.src = '/_framework/hybridwebview.js';
    script.onload = done;
    script.onerror = fail;
    document.head.append(script);
  });
}

const local = {
  get(key = KEY) { try { return localStorage.getItem(key); } catch { return null; } },
  set(text, key = KEY) { try { localStorage.setItem(key, text); } catch { /* private mode: play without saving */ } },
};

/** Of two copies of the progress, the one that has been written more times. */
function newest(a, b) {
  const age = (text) => { try { return JSON.parse(text)?.saves ?? -1; } catch { return -1; } };
  return age(a) >= age(b) ? a : b;
}

export class Host {
  constructor() {
    this.inside = inside;
    this.onBack = () => {};
    this.onSleep = () => {};
    this.onLink = () => {};
    this.onElsewhere = () => {};
    this.onMoney = () => {};
    /** The app has answered and this page runs on the good copy of the progress. In a browser that never happens. */
    this.settled = new Promise((done) => { this.settle = done; });
    /** What this app lives on. */
    this.funding = { ads: false, shop: false };
    this.policy = false;
    this.contribute = false;
    this.source = false;
    this.saved = null;
    /** One of the app's own pages covers the game, or the app is not in front. The page of a web view is not hidden then. */
    this.asleep = false;
  }

  /** Waits for the shell to say hello. If it never does, the page plays with its own copy of the progress. */
  async connect() {
    this.saved = this.written = local.get();
    if (!inside) {
      window.addEventListener('storage', () => this.stillHere());
      return this;
    }
    const answer = new Promise((done) => {
      window.addEventListener('HybridWebViewMessageReceived', (event) => {
        let message;
        try { message = JSON.parse(event.detail.message); } catch { return; }
        this.hear(message);
        if (message.t === 'host') done();
      });
      setTimeout(() => { this.late = !this.platform; done(); }, ANSWER_MS);
    });
    try { await bridge(); this.ready = true; this.send('hello'); await answer; } catch { this.ready = false; }
    return this;
  }

  hear(message) {
    // What comes now is for the page that is about to be loaded, which will ask again. Only a link is not told twice: it
    // goes in the address, without this page noticing.
    if (this.leaving) {
      if (message.t === 'link') history.replaceState(null, '', `#${message.hash.replace(/^#/, '')}`);
      return;
    }
    if (message.t === 'host') this.greet(message);
    if (message.t === 'back') this.onBack();
    if (message.t === 'sleep') { this.asleep = message.on; if (message.on) this.flush(); this.onSleep(message.on); }
    if (message.t === 'link') this.onLink(message.hash);
    if (message.t === 'kept') this.answer?.(message.why);
    if (message.t === 'picked') this.answer?.(message.text);
    if (MONEY.includes(message.t)) this.onMoney(message);
  }

  /** It comes again when the edges of the screen change, and then it may leave out what has not. */
  greet({ save, top = 0, bottom = 0, platform, version, ads = this.funding.ads, shop = this.funding.shop, policy = this.policy, contribute = this.contribute, source = this.source }) {
    const own = local.get();
    this.saved = newest(own, save ?? null);
    Object.assign(this, { platform, version, policy, contribute, source, funding: { ads, shop } });
    // The answer came late and the game already runs on an older copy: start again, from the good one. The link that
    // opened the app comes right behind.
    if (this.late && this.saved !== own) { this.leaving = true; local.set(this.saved); setTimeout(() => location.reload(), LINK_MS); return; }
    this.settle();
    document.documentElement.style.setProperty('--host-top', `${top}px`);
    document.documentElement.style.setProperty('--host-bottom', `${bottom}px`);
  }

  send(t, rest = {}) {
    if (this.ready) window.HybridWebView.SendRawMessage(JSON.stringify({ t, ...rest }));
  }

  /** Two tabs on the same progress would erase what the player does in each other. The one that finds a newer copy gives way. */
  stillHere() {
    const copy = local.get();
    if (!inside && !this.away && copy !== null && copy !== this.written) { this.away = true; this.onElsewhere(); }
    return !this.away;
  }

  /** Where the game keeps its progress. The page always has a copy, so nothing is lost if the shell is slow. */
  get store() {
    return {
      load: () => this.saved,
      save: (text) => {
        if (this.leaving || !this.stillHere()) return;
        local.set(text);
        this.written = local.get();
        this.waiting = text;
        this.timer ??= setTimeout(() => this.flush(), SAVE_MS);
      },
      // Whoever starts again may meet the same mistake with little in hand: the copy worth keeping is the long one.
      aside: (text) => { if (text.length > (local.get(ASIDE)?.length ?? 0)) local.set(text, ASIDE); },
    };
  }

  flush() {
    clearTimeout(this.timer);
    this.timer = null;
    if (this.waiting) this.send('save', { data: this.waiting });
    this.waiting = null;
  }

  /** A screen of the phone covers the game until it answers. Whoever asks again does not wait for the first one. */
  ask(t, rest) {
    this.answer?.(null);
    return new Promise((done) => { this.answer = done; this.send(t, rest); });
  }

  /** A copy of the progress in a file, wherever the player says. @returns 'done', 'failed' or, if they think better of it, something else */
  async keepCopy(text, name) {
    if (this.ready) return this.ask('keep', { data: text });
    const href = URL.createObjectURL(new Blob([text], { type: 'application/json' }));
    Object.assign(document.createElement('a'), { href, download: name }).click();
    setTimeout(() => URL.revokeObjectURL(href), COPY_MS);
    return 'done';
  }

  /** @returns the text of the file that the player chooses, or null if they choose none */
  async pickCopy() {
    if (this.ready) return this.ask('pick');
    const input = Object.assign(document.createElement('input'), { type: 'file', accept: '.json,application/json' });
    const [file] = await new Promise((done) => {
      input.addEventListener('cancel', () => done([]));
      input.addEventListener('change', () => done(input.files));
      input.click();
    });
    return file ? file.text() : null;
  }

  buzz(kind) {
    if (this.ready) { this.send('haptic', { kind }); return; }
    try { navigator.vibrate?.(BUZZ[kind]); } catch { /* not allowed before the first gesture */ }
  }

  get haptics() { return { light: () => this.buzz('light'), success: () => this.buzz('success'), error: () => this.buzz('error') }; }

  /** The share sheet of the phone, then the clipboard. Tells which one worked. */
  async share(text) {
    if (this.ready) { this.send('share', { text }); return 'shared'; }
    if (navigator.share) {
      try { await navigator.share({ text }); return 'shared'; } catch (error) { if (error.name === 'AbortError') return 'cancelled'; }
    }
    try { await navigator.clipboard.writeText(text); return 'copied'; } catch { /* some embedded pages forbid it */ }
    const box = document.createElement('textarea');
    Object.assign(box.style, { position: 'fixed', opacity: '0' });
    box.value = text;
    document.body.append(box);
    box.select();
    const ok = document.execCommand('copy');
    box.remove();
    return ok ? 'copied' : 'failed';
  }
}
