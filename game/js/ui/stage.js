// What every way of playing shares: the train on top, room to shout, the pause button and the platform.
import { COSTA } from '../art/worlds.js';
import { RideScene } from '../scene/ride.js';
import { h, hop, pulse, reducedMotion, refuse, rimmed, wait } from './dom.js';

const PAUSE = '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M8.5,6 V18 M15.5,6 V18" stroke="currentColor" stroke-width="4" stroke-linecap="round"/></svg>';

const TRIES = 5;

export class Stage {
  /** @param deps { api, sound, haptics, pause, onArrive, onExit, onRestart, onBroken } */
  constructor(run, deps) {
    this.run = run;
    this.deps = deps;
    this.canvas = h('canvas', { 'aria-hidden': true });
    this.cheer = h('div', { class: 'cheer', 'aria-hidden': true });
    this.signal = h('p', { class: 'signal', role: 'status', hidden: true }, 'Sin señal en el túnel. Buscando…');
    this.hud = h('header', { class: 'hud' }, h('button', { class: 'round', 'aria-label': 'Pausa', svg: PAUSE, onclick: () => this.pause() }));
    this.board = h('main', { class: 'board' });
    this.element = h('section', { class: `screen play is-${run.type}`, onclick: ({ target }) => { if (!target.closest('button, a')) this.nudge(target); } }, h('div', { class: 'scene' }, this.canvas, this.cheer, this.signal, this.hud), this.board);
  }

  async mount({ topics = [], train = [] } = {}) {
    const { sound, haptics } = this.deps;
    this.scene = new RideScene(this.canvas, COSTA, { reducedMotion: reducedMotion(), paint: this.run.profile.paint });
    this.scene.onCouple = () => { sound.couple(); haptics.light(); };
    await this.scene.load(topics);
    await Promise.all(train.filter((w) => w.gold).map((w) => this.scene.loadWagon(`gold:${w.topic}`)));
    this.scene.hitch(train);
    // Whoever left while it was loading must not hear it from the map.
    if (this.gone) return;
    this.onResize = () => { this.scene.resize(); this.resized?.(); };
    this.onHide = () => { if (document.hidden) this.scene.stop(); else if (!this.gone) this.scene.start(); };
    window.addEventListener('resize', this.onResize);
    document.addEventListener('visibilitychange', this.onHide);
    this.scene.start();
    this.scene.warm(topics);
    sound.whistle();
    sound.startRide();
  }

  unmount() {
    this.gone = true;
    window.removeEventListener('resize', this.onResize);
    document.removeEventListener('visibilitychange', this.onHide);
    this.scene?.stop();
  }

  pause() {
    if (this.finished || this.paused) return;
    this.paused = true;
    this.deps.pause({ stage: this, onClose: () => { this.paused = false; } });
  }

  /** What can be touched now. */
  ready() { return []; }

  /** A tap on what does nothing shows what does something, and the train whistles. */
  nudge(target) {
    if (target === this.canvas) this.deps.sound.whistle(false);
    if (!this.paused) hop(this.finished ? this.element.querySelectorAll('.cta .btn.sun') : this.ready());
  }

  /** What cannot do what is asked of it says why: see `refuse` in dom.js. */
  refuse(...what) {
    this.deps.sound.tick();
    this.deps.haptics.light();
    refuse(...what);
  }

  /** The speed of the train and the band follow the answers in a row. */
  setCombo(combo) {
    this.scene.setCombo(combo);
    this.deps.sound.setCombo(combo);
  }

  /** A word in the sky. */
  shout(text, extra = '', heat = 0, ms = 1250) {
    this.cheer.replaceChildren(rimmed('b', text), extra ? rimmed('span', extra) : '');
    this.cheer.dataset.heat = heat;
    this.cheer.style.setProperty('--ms', `${ms}ms`);
    pulse(this.cheer, 'pop');
  }

  /** A word across the whole screen, for the few moments that deserve it. */
  async word(text, small = '', ms = 1400) {
    const el = h('div', { class: 'big-word', 'aria-hidden': true, style: { '--ms': `${ms}ms` } }, rimmed('b', text), small ? rimmed('small', small) : null);
    this.element.append(el);
    await wait(ms);
    el.remove();
  }

  /** The tunnel lasts a few tries: whatever is still wrong after them is not the network. The same body is sent again, so a repeat never counts twice. */
  async send(call) {
    const nudge = setTimeout(() => { this.signal.hidden = false; }, 1600);
    try {
      for (let attempt = 1; !this.gone; attempt++) {
        try { return await call(); } catch (error) {
          if (error.code) { this.deps.onBroken(error); return null; }
          if (attempt === TRIES) throw error;
          await wait(Math.min(4000, 600 * attempt));
        }
      }
      return null;
    } finally {
      clearTimeout(nudge);
      this.signal.hidden = true;
    }
  }

  async finish(result) {
    if (this.finished) return;
    this.finished = true;
    this.result = result;
    const { sound } = this.deps;
    this.scene.dusk(false);
    this.scene.arrive();
    sound.stopRide();
    if (result.won) sound.whistle(); else sound.lose();
    this.board.classList.add('leave');
    await wait(reducedMotion() ? 100 : 620);
    if (this.gone) return;
    this.desk = h('main', { class: 'desk' });
    this.board.replaceWith(this.desk);
    this.deps.onArrive(result, this);
  }
}
