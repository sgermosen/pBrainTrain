// The map: stations along a railway, with the train parked at the next one to play.
import { HEIGHT, mapArt, STOPS, track, WIDTH } from '../art/map-costa.js';
import { RIVAL_BOX, rival } from '../art/rivals.js';
import { at, chispaHead, coin, loco, star, svg } from '../art/sprites.js';
import { dayText, ring } from './day.js';
import { h, nextFrame, number, pulse, reducedMotion, wait } from './dom.js';

const TOKEN = { w: 122, h: 88, scale: 0.6 };
const drawn = (d) => `<path d="${d}" fill="none" stroke="currentColor" stroke-width="2.8" stroke-linecap="round" stroke-linejoin="round"/>`;
const TYPE_ICON = {
  pairs: `<circle cx="12" cy="13" r="7.5" fill="none" stroke="currentColor" stroke-width="2.8"/>${drawn('M12,9 V13 L15,15 M9.5,2.5 H14.5')}`,
  rocks: drawn('M4,20 L13,11 M8,5 C13,4 18,7 20,13'),
  till: drawn('M5,11 H19 V20 H5 Z M8,11 V5 H16 V11 M9,15.5 H15'),
  boss: drawn('M4,17 H20 M7,17 V5 H17 V17'),
};

const TODAY = `<rect x="-15" y="-13" width="30" height="29" rx="7" fill="#fff"/><path d="M-15,-3 V-7 Q-15,-14 -8,-14 H8 Q15,-14 15,-7 V-3 Z" fill="#FF5C7F"/><path d="M-7,-17 V-11 M7,-17 V-11" stroke="#2B1650" stroke-width="3.4" stroke-linecap="round"/>${at(0, 6.5, star(), 0.52)}`;

export class MapScreen {
  /** @param deps { sound, haptics, onPick, onDaily, onRematch, onTrain, onWeek } */
  constructor(journey, deps) {
    this.journey = journey;
    this.deps = deps;
    this.element = this.build();
  }

  build() {
    const { journey } = this;
    this.nodes = journey.levels.map((level, i) => this.node(level, STOPS[i]));
    this.token = h('div', { class: 'token', 'aria-hidden': true });
    this.world = h('div', { class: 'world' }, h('div', { class: 'ground', svg: svg(mapArt(), { w: WIDTH, h: HEIGHT }) }),
      h('div', { class: 'gate' }, h('small', {}, 'Próxima parada'), h('b', {}, journey.world.next), h('span', {}, 'Caña, caramelo y acertijos')), this.nodes, this.token);
    this.scroller = h('div', { class: 'scroller', tabindex: '0', 'aria-label': `Mapa de ${journey.world.name}` }, h('div', { class: 'sizer' }, this.world));
    this.bar = h('header', { class: 'bar' });
    this.side = h('nav', { class: 'side', 'aria-label': 'Más viajes' });
    this.play = h('button', { class: 'btn sun big', onclick: () => { if (this.journey.suggest === 'rematch') this.deps.onRematch(); else this.deps.onPick(this.journey.levels[this.journey.current - 1]); } });
    const screen = h('section', { class: 'screen map' }, this.scroller, this.bar, this.side, h('footer', { class: 'dock' }, this.play));
    this.refresh(journey);
    return screen;
  }

  node(level, [x, y]) {
    return h('button', { class: 'node', style: { left: `${x}px`, top: `${y}px` }, onclick: () => this.pick(level.number) });
  }

  pick(numberOfLevel) {
    const level = this.journey.levels[numberOfLevel - 1];
    if (numberOfLevel > this.journey.current) { pulse(this.nodes[numberOfLevel - 1], 'nope'); this.deps.haptics.light(); this.deps.sound.tick(); return; }
    this.deps.onPick(level);
  }

  refresh(journey) {
    this.journey = journey;
    const { profile } = journey;
    this.bar.replaceChildren(
      h('button', { class: 'me', 'aria-label': 'Mi tren', onclick: () => this.deps.onTrain() }, h('span', { svg: svg(chispaHead('happy'), { x: -34, y: -42, w: 68, h: 66 }) })),
      h('div', { class: 'purse', role: 'group', 'aria-label': `${profile.coins} monedas` }, h('span', { svg: svg(coin(), { x: -13, y: -13, w: 26, h: 26 }) }), h('b', {}, number(profile.coins))),
      h('button', { class: 'today', 'aria-label': `${dayText(profile.today)}. Ver mi semana`, onclick: () => this.deps.onWeek() }, ring(profile.today), h('b', {}, dayText(profile.today))));
    this.token.innerHTML = svg(loco('happy', profile.paint), { x: -4, y: -84, w: TOKEN.w, h: TOKEN.h });
    const extra = (cls, name, label, art, box, badge, onclick) => h('button', { class: `extra ${cls}`, 'aria-label': label, onclick }, h('span', { svg: svg(art, box) }), h('b', {}, name), badge ? h('i', {}, badge) : null);
    const played = Boolean(journey.daily.result);
    const [boldest] = Object.entries(profile.rivals).sort(([, a], [, b]) => b - a)[0];
    this.side.replaceChildren(
      journey.current > 1 ? extra('daily', 'Del día', `Expreso del día: ${played ? 'ya lo hiciste' : 'te espera'}`, TODAY, { x: -20, y: -20, w: 40, h: 40 }, played ? null : '1', () => this.deps.onDaily()) : '',
      profile.due && journey.suggest !== 'rematch' ? extra('rematch', 'Revancha', `La revancha: ${profile.due} vagones por recuperar`, rival(boldest), RIVAL_BOX, String(profile.due), () => this.deps.onRematch()) : '');
    journey.levels.forEach((level, i) => this.paint(this.nodes[i], level));
    const now = journey.levels[journey.current - 1];
    const rematch = journey.suggest === 'rematch';
    this.play.replaceChildren(...(rematch ? [h('span', {}, `${profile.due} vagones te esperan`), h('b', {}, 'La revancha')] : [h('span', {}, `Estación ${now.number}`), h('b', {}, journey.active?.level === now.number ? 'Seguir' : '¡Súbete!')]));
  }

  paint(el, level) {
    const { current } = this.journey;
    const state = level.stars ? 'done' : level.number === current ? 'now' : level.number < current ? 'done' : 'locked';
    el.className = `node ${state} at-${level.type}${level.brave ? ' brave' : ''}`;
    const art = TYPE_ICON[level.type];
    el.replaceChildren(h('span', { class: 'disc' }, art && state === 'locked' ? h('i', { svg: `<svg viewBox="0 0 24 24">${art}</svg>` }) : String(level.number)),
      level.stars ? h('span', { class: 'stars', svg: [0, 1, 2].map((s) => svg(s < level.stars ? star() : star('#DCCBB2', '#B79C78'), { x: -16, y: -16, w: 32, h: 32 })).join('') }) : '',
      h('span', { class: 'sign' }, level.title));
    el.setAttribute('aria-label', `Estación ${level.number}, ${level.title}. ${state === 'locked' ? 'Cerrada' : level.stars ? `${level.stars} estrellas` : 'Lista para jugar'}`);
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

  unmount() { window.removeEventListener('resize', this.fit); }

  lookAt(level, behavior = reducedMotion() ? 'instant' : 'smooth') {
    const y = STOPS[level - 1][1] * this.k - this.scroller.clientHeight * 0.56;
    this.scroller.scrollTo({ top: y, behavior });
  }

  park(level) { this.put(track.stops[level - 1]); }

  put(index) {
    const p = track.samples[Math.max(0, Math.min(track.samples.length - 1, Math.round(index)))];
    if (Math.abs(p.dx) > 0.2) this.flip = p.dx < 0;
    const half = ((this.flip ? -1 : 1) * TOKEN.w * TOKEN.scale) / 2;
    this.token.style.transform = `translate(${p.x - half}px, ${p.y - TOKEN.h * TOKEN.scale - 26}px) scale(${this.flip ? -TOKEN.scale : TOKEN.scale}, ${TOKEN.scale})`;
  }

  /** The reward of a won ride: the train runs to the station that has just opened. */
  async travel(from, to, journey) {
    const el = this.nodes[from - 1];
    this.journey = { ...journey };
    this.paint(el, journey.levels[from - 1]);
    pulse(el, 'land');
    await wait(reducedMotion() ? 50 : 700);
    this.lookAt(to);
    this.deps.sound.whistle(false);
    const [a, b] = [track.stops[from - 1], track.stops[to - 1]];
    if (reducedMotion()) this.put(b); else {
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
    this.refresh(journey);
    pulse(this.nodes[to - 1], 'open');
    this.deps.sound.star(1);
    this.deps.haptics.success();
  }
}
