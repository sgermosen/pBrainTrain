// The map: stations along a railway, with the train parked at the next one to play.
import { PAIR } from '../art/cards.js';
import { figure, nameOf } from '../art/cast.js';
import { HEIGHT, mapArt, STOPS, track, WIDTH } from '../art/map-costa.js';
import { RIVAL_BOX, rival } from '../art/rivals.js';
import { at, chispaHead, coin, loco, star, svg, ticket } from '../art/sprites.js';
import { dayText, ring, teaserCard } from './day.js';
import { announce, h, hop, nextFrame, number, plural, pulse, redraw, reducedMotion, wait } from './dom.js';
import { kindOf } from './sheets.js';

const TOKEN = { w: 122, h: 88, scale: 0.6 };
const drawn = (d) => `<path d="${d}" fill="none" stroke="currentColor" stroke-width="2.8" stroke-linecap="round" stroke-linejoin="round"/>`;
const TYPE_ICON = {
  pairs: `<circle cx="12" cy="13" r="7.5" fill="none" stroke="currentColor" stroke-width="2.8"/>${drawn('M12,9 V13 L15,15 M9.5,2.5 H14.5')}`,
  rocks: drawn('M4,20 L13,11 M8,5 C13,4 18,7 20,13'),
  till: drawn('M5,11 H19 V20 H5 Z M8,11 V5 H16 V11 M9,15.5 H15'),
  boss: drawn('M4,17 H20 M7,17 V5 H17 V17'),
  open: drawn('M8,3 L5,21 M16,3 L19,21 M7.4,7 H16.6 M6.6,12.5 H17.4 M5.6,18 H18.4'),
};
/** Every stretch of the open line is played from the same stop, the last one of the map. */
const stopOf = (number) => Math.min(number, STOPS.length) - 1;

const COG = `<g fill="#35197A">${[0, 45, 90, 135].map((turn) => `<rect x="-3.2" y="-12.6" width="6.4" height="25.2" rx="2.2" transform="rotate(${turn})"/>`).join('')}<circle r="9"/></g><circle r="3.9" fill="#fff"/>`;

/** The sign of a closed station stays this long, and leaves with a map that moves this much. */
const POST_MS = 7000;
const POST_PX = 8;
/** Before this nobody has read it: another tap is a finger that hurries, not somebody who insists. */
const READ_MS = 600;

const TODAY = `<rect x="-15" y="-13" width="30" height="29" rx="7" fill="#fff"/><path d="M-15,-3 V-7 Q-15,-14 -8,-14 H8 Q15,-14 15,-7 V-3 Z" fill="#FF5C7F"/><path d="M-7,-17 V-11 M7,-17 V-11" stroke="#2B1650" stroke-width="3.4" stroke-linecap="round"/>${at(0, 6.5, star(), 0.52)}`;

export class MapScreen {
  /** @param deps { sound, haptics, booth, onPick, onPromise, onDaily, onSent, onRematch, onGames, onTrain, onBooth, onWeek, onSettings } */
  constructor(journey, deps) {
    this.journey = journey;
    this.deps = deps;
    this.build();
  }

  build() {
    const { journey } = this;
    this.nodes = STOPS.map((stop, i) => this.node(i + 1, stop));
    // Whoever touches the train wants to get on. For keys and screen readers its station says the same.
    this.token = h('button', { class: 'token', tabindex: '-1', 'aria-hidden': true, onclick: () => this.pick(this.at) });
    this.world = h('div', { class: 'world' }, h('div', { class: 'ground', svg: svg(mapArt(), { w: WIDTH, h: HEIGHT }) }),
      h('div', { class: 'gate' }, h('b', {}, journey.world.next), h('small', {}, 'La vía está en obras. Mientras tanto, vía libre.')), this.nodes, this.token);
    this.scroller = h('div', { class: 'scroller', tabindex: '0', 'aria-label': `Mapa de ${journey.world.name}` }, h('div', { class: 'sizer' }, this.world));
    this.bar = h('header', { class: 'bar' });
    this.side = h('nav', { class: 'side', 'aria-label': 'Más viajes' });
    this.cog = h('button', { class: 'extra cog', onclick: () => this.deps.onSettings() }, h('span', { svg: svg(COG, { x: -14, y: -14, w: 28, h: 28 }) }), h('b', {}, 'Ajustes'));
    this.play = h('button', { class: 'btn sun big', onclick: () => ({ promise: () => this.deps.onPromise(), rematch: () => this.deps.onRematch(), level: () => this.deps.onPick(this.next) })[this.journey.suggest]() });
    // The door of the games is always beside the way on: whoever has seen only questions finds out that there is more.
    this.games = h('button', { class: 'extra games', onclick: () => this.deps.onGames() }, h('span', { svg: PAIR }), h('b', {}, 'Juegos'));
    this.way = h('div', { class: 'way' }, this.games, this.play);
    this.dock = h('footer', { class: 'dock' });
    this.element = h('section', { class: 'screen map' }, this.scroller, h('div', { class: 'dark', 'aria-hidden': true }), this.bar, this.cog, this.side, this.dock);
    this.element.addEventListener('click', ({ target }) => { if (!target.closest('button, .post')) hop([this.token, this.play]); });
    this.scroller.addEventListener('scroll', () => { if (this.post && Math.abs(this.scroller.scrollTop - this.post.from) > POST_PX) this.unpost(); });
    this.element.addEventListener('pointerdown', ({ target }) => { if (this.post && !this.post.el.contains(target) && !this.nodes[this.post.stop - 1].contains(target)) this.unpost(); });
    this.refresh(journey);
  }

  /** The station that comes next, or the next stretch of the open line. */
  get next() { return this.journey.free ?? this.journey.levels[this.journey.current - 1]; }

  node(stop, [x, y]) {
    return h('button', { class: 'node', style: { left: `${x}px`, top: `${y}px` }, onclick: (e) => this.pick(stop, e) });
  }

  pick(stop, { detail } = {}) {
    if (stop <= this.journey.current) { this.deps.onPick(this.journey.levels[stop - 1] ?? this.journey.free); return; }
    if (this.post?.stop === stop) { this.insist(); return; }
    this.refuse(stop);
    this.tell(stop, !detail);
  }

  refuse(stop) {
    this.deps.haptics.light();
    this.deps.sound.tick();
    pulse(this.nodes[stop - 1], 'nope');
  }

  /** Whoever insists wants to go somewhere: to the one that is open. */
  insist() { if (performance.now() - this.post.since < READ_MS) this.refuse(this.post.stop); else this.comeBack(); }

  /** A sign grows from a closed station: who waits there, how far it is and the way to the open one. @param keys whether a key or a screen reader asked */
  tell(stop, keys) {
    this.unpost();
    const { levels, current } = this.journey;
    const level = levels[stop - 1] ?? { title: 'Vía libre' };
    const [kind, guest] = level.type ? [kindOf(level), `Te espera ${nameOf(level.says[0]).replace(/^Capitán/, 'el Capitán')}`] : ['Después de la última estación', 'Aquí la vía sigue y sigue'];
    const far = stop - current > 1 ? `Se abre ${stop - current} estaciones más adelante` : 'Es la próxima parada';
    const way = h('button', { class: 'btn soft', onclick: (event) => { event.stopPropagation(); this.comeBack(); } }, `Ir a ${levels[current - 1].title}`);
    // All of it is the way: on a small screen with large letters it covers its own station, and whoever insists touches it.
    const el = h('aside', { class: 'post', onclick: () => { if (this.post?.el === el) this.insist(); } }, h('span', { class: 'post-who', svg: figure(level.says?.[0] ?? 'chispa') }), h('p', {}, h('small', {}, kind), h('b', {}, level.title), guest), h('p', { class: 'post-far' }, far), way);
    el.addEventListener('keydown', ({ key }) => { if (key === 'Escape') this.unpost(); });
    this.element.append(el);
    this.post = { el, stop, since: performance.now(), from: this.scroller.scrollTop, timer: setTimeout(() => this.fade(), POST_MS) };
    this.place(el, this.nodes[stop - 1].querySelector('.disc'));
    announce(`${level.title}. ${kind}. ${guest}. ${far}.`);
    if (keys) way.focus({ preventScroll: true });
  }

  /** Over its station or, without room, under it: always between the bar and the main button, and inside the screen. */
  place(el, disc) {
    const [box, spot, bar, dock] = [this.element, disc, this.bar, this.play].map((it) => it.getBoundingClientRect());
    const { offsetWidth: w, offsetHeight: tall } = el;
    const fit = (value, low, high) => Math.max(low, Math.min(high, value));
    const x = spot.left + spot.width / 2 - box.left;
    const left = fit(x - w / 2, 12, box.width - 12 - w);
    const [top, bottom] = [bar.bottom - box.top + 10, dock.top - box.top - 12];
    const over = spot.top - box.top - tall - 14;
    const y = over >= top ? over : fit(spot.bottom - box.top + 22, top, bottom - tall);
    el.classList.toggle('under', over < top);
    for (const [name, value] of Object.entries({ left, top: y, '--x': fit(x - left, 24, w - 24) })) el.style.setProperty(name, `${value}px`);
  }

  /** It goes away by itself, but not from under the keys of whoever is on it. */
  fade() {
    if (!this.post?.el.contains(document.activeElement)) { this.unpost(); return; }
    this.post.timer = setTimeout(() => this.fade(), POST_MS);
  }

  unpost() {
    if (!this.post) return;
    const { el, stop, timer } = this.post;
    this.post = null;
    clearTimeout(timer);
    if (el.contains(document.activeElement)) this.nodes[stop - 1].focus({ preventScroll: true });
    el.classList.add('closing');
    setTimeout(() => el.remove(), reducedMotion() ? 0 : 160);
  }

  /** To the station that is open, where the train jumps for whoever gets there. */
  comeBack() {
    this.unpost();
    const { current } = this.journey;
    this.deps.sound.whistle(false);
    this.deps.haptics.light();
    // After an old station the train is still there.
    this.park(current);
    this.lookAt(current);
    hop([this.token], { delay: 300, iterations: 3 });
    this.nodes[stopOf(current)].focus({ preventScroll: true });
  }

  refresh(journey) {
    this.unpost();
    this.journey = journey;
    const { profile, shop } = journey;
    const affordable = shop.paints.some(({ key, price }) => !profile.paints.includes(key) && price <= profile.coins);
    // Where there is a shop the purse opens it, and the news about paint are at the door of the train.
    const sells = Boolean(this.deps.booth?.sells(profile));
    const paint = affordable ? 'Te alcanza para pintar el tren' : 'Pintar el tren';
    redraw(this.bar, [
      h('button', { class: `me${sells && affordable ? ' news' : ''}`, 'aria-label': `Mi tren${sells && affordable ? `. ${paint}` : ''}`, onclick: () => this.deps.onTrain() }, h('span', { svg: svg(chispaHead('happy'), { x: -34, y: -42, w: 68, h: 66 }) })),
      h('button', { class: `purse${affordable && !sells ? ' news' : ''}${sells ? ' shop' : ''}`, 'aria-label': `${profile.coins} monedas. ${sells ? 'Taquilla' : paint}`, onclick: () => (sells ? this.deps.onBooth() : this.deps.onTrain()) }, h('span', { svg: svg(coin(), { x: -13, y: -13, w: 26, h: 26 }) }), h('b', {}, number(profile.coins))),
      h('button', { class: 'today', 'aria-label': `${dayText(profile.today)}. Ver mi semana`, onclick: () => this.deps.onWeek() }, ring(profile.today), h('b', {}, dayText(profile.today)))]);
    this.token.innerHTML = svg(loco('happy', profile.paint), { x: -4, y: -84, w: TOKEN.w, h: TOKEN.h });
    const extra = (cls, name, label, art, box, badge, onclick) => h('button', { class: `extra ${cls}`, 'aria-label': label, onclick }, h('span', { svg: svg(art, box) }), h('b', {}, name), badge ? h('i', {}, badge) : null);
    const played = Boolean(journey.daily.result);
    const [boldest] = Object.entries(profile.rivals).sort(([, a], [, b]) => b - a)[0];
    redraw(this.side, [
      journey.current > 1 ? extra('daily', 'Del día', `Expreso del día: ${played ? 'ya lo hiciste' : 'te espera'}`, TODAY, { x: -20, y: -20, w: 40, h: 40 }, played ? null : '1', () => this.deps.onDaily()) : '',
      journey.sent ? extra('sent', 'Te retaron', `Te retaron: ${journey.sent.title} te espera`, ticket(), { x: -17, y: -17, w: 34, h: 34 }, '!', () => this.deps.onSent(journey.sent.kind)) : '',
      // Two doors at most: on a small phone a third one covers stations. What a friend sent is only for today.
      profile.due && !journey.sent && journey.suggest !== 'rematch' ? extra('rematch', 'Revancha', `La revancha: ${plural(profile.due, 'vagón', 'vagones')} por recuperar`, rival(boldest), RIVAL_BOX, String(profile.due), () => this.deps.onRematch()) : '']);
    [...journey.levels, { ...journey.free, number: STOPS.length, title: 'Vía libre', type: 'open' }].forEach((level, i) => this.paint(this.nodes[i], level));
    const { resting } = profile.today;
    this.element.classList.toggle('night', resting);
    this.play.classList.toggle('big', !resting);
    redraw(this.dock, [resting ? teaserCard(journey.teaser) ?? '' : '', this.way]);
    this.games.classList.toggle('news', !profile.toured);
    this.games.setAttribute('aria-label', `Vagón de juegos${profile.toured ? '' : ': sin estrenar'}`);
    const now = this.next;
    const place = now.free ? `Vía libre, tramo ${now.free}` : `Estación ${now.number}`;
    this.play.replaceChildren(...{
      promise: [h('span', {}, 'La que te prometí'), h('b', {}, 'Ver la pregunta')], rematch: [h('span', {}, `${profile.due} vagones te esperan`), h('b', {}, 'La revancha')],
      level: [h('span', {}, place), h('b', {}, resting ? 'Seguir jugando' : journey.active?.level === now.number ? 'Seguir' : '¡Súbete!')],
    }[journey.suggest]);
  }

  paint(el, level) {
    const current = stopOf(this.journey.current) + 1;
    const state = level.stars ? 'done' : level.number === current ? 'now' : level.number < current ? 'done' : 'locked';
    el.className = `node ${state} at-${level.type}${level.brave ? ' brave' : ''}`;
    const art = TYPE_ICON[level.type];
    el.replaceChildren(h('span', { class: 'disc' }, art && state === 'locked' ? h('i', { svg: `<svg viewBox="0 0 24 24">${art}</svg>` }) : String(level.free || level.number)),
      level.stars ? h('span', { class: 'stars', svg: [0, 1, 2].map((s) => svg(s < level.stars ? star() : star('#DCCBB2', '#B79C78'), { x: -16, y: -16, w: 32, h: 32 })).join('') }) : '',
      h('span', { class: 'sign' }, level.title));
    el.setAttribute('aria-label', `${level.type === 'open' ? `Vía libre${level.free ? `, tramo ${level.free}` : ''}` : `Estación ${level.number}, ${level.title}`}. ${state === 'locked' ? 'Cerrada' : level.stars ? plural(level.stars, 'estrella', 'estrellas') : 'Lista para jugar'}`);
    if (state === 'locked') el.setAttribute('aria-disabled', 'true'); else el.removeAttribute('aria-disabled');
  }

  async mount(focus = this.journey.current) {
    this.fit = () => {
      this.k = this.scroller.clientWidth / WIDTH;
      this.world.style.transform = `scale(${this.k})`;
      this.world.parentElement.style.height = `${HEIGHT * this.k}px`;
    };
    this.fit();
    window.addEventListener('resize', this.fit);
    this.park(focus);
    this.lookAt(focus, 'instant');
    await nextFrame();
  }

  unmount() { this.unpost(); window.removeEventListener('resize', this.fit); }

  lookAt(level, behavior = reducedMotion() ? 'instant' : 'smooth') {
    // From the last stop one can read where the line will go.
    const y = level < STOPS.length ? STOPS[level - 1][1] * this.k - this.scroller.clientHeight * 0.56 : 0;
    this.scroller.scrollTo({ top: y, behavior });
  }

  /** The train waits at a station, and whoever touches it gets on there. */
  park(level) {
    this.at = stopOf(level) + 1;
    this.put(track.stops[this.at - 1]);
  }

  put(index) {
    const p = track.samples[Math.max(0, Math.min(track.samples.length - 1, Math.round(index)))];
    if (Math.abs(p.dx) > 0.2) this.flip = p.dx < 0;
    const half = ((this.flip ? -1 : 1) * TOKEN.w * TOKEN.scale) / 2;
    this.token.style.transform = `translate(${p.x - half}px, ${p.y - TOKEN.h * TOKEN.scale - 26}px) scale(${this.flip ? -TOKEN.scale : TOKEN.scale}, ${TOKEN.scale})`;
  }

  /** The reward of a won ride: the train runs to the station that has just opened. */
  async travel(from, to, journey) {
    const el = this.nodes[stopOf(from)];
    const leaving = { ...journey };
    this.journey = leaving;
    if (journey.levels[from - 1]) this.paint(el, journey.levels[from - 1]);
    pulse(el, 'land');
    await wait(reducedMotion() ? 50 : 700);
    if (!this.element.isConnected) return;
    this.at = stopOf(to) + 1;
    this.lookAt(to);
    this.deps.sound.whistle(false);
    const [a, b] = [from, to].map((number) => track.stops[stopOf(number)]);
    if (reducedMotion() || a === b) this.put(b); else {
      const length = 1500;
      const start = performance.now();
      this.token.classList.add('running');
      await new Promise((done) => {
        const step = (now) => {
          const t = Math.min(1, (now - start) / length);
          this.put(a + (b - a) * (t < 0.5 ? 2 * t * t : 1 - (-2 * t + 2) ** 2 / 2));
          if (t < 1) requestAnimationFrame(step); else done();
        };
        requestAnimationFrame(step);
      });
      this.token.classList.remove('running');
    }
    if (!this.element.isConnected) return;
    // Something may have been bought on the way.
    this.refresh(this.journey === leaving ? journey : this.journey);
    pulse(this.nodes[stopOf(to)], 'open');
    this.deps.sound.star(1);
    this.deps.haptics.success();
  }
}
