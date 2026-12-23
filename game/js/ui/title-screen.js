// The first thing a new player sees: the train already moving and a single button.
import { logo, LOGO_BOX } from '../art/logo.js';
import { svg } from '../art/sprites.js';
import { COSTA } from '../art/worlds.js';
import { RideScene } from '../scene/ride.js';
import { h, reducedMotion } from './dom.js';

export class TitleScreen {
  constructor({ lead = '¡Súbete, que el tren se va!', play = 'Jugar', onPlay }) {
    this.canvas = h('canvas', { 'aria-hidden': true });
    this.element = h('section', { class: 'screen title' },
      h('div', { class: 'scene tall' }, this.canvas, h('h1', { class: 'logo', 'aria-label': 'BrainTrain', svg: svg(logo(), LOGO_BOX) })),
      h('div', { class: 'desk' }, h('p', { class: 'lead' }, lead), h('button', { class: 'btn sun big', onclick: onPlay }, play)));
  }

  async mount() {
    this.scene = new RideScene(this.canvas, COSTA, { reducedMotion: reducedMotion() });
    const topics = ['musica', 'mundo', 'sabor'];
    await this.scene.load(topics);
    this.onResize = () => this.scene.resize();
    window.addEventListener('resize', this.onResize);
    this.onHide = () => { if (document.hidden) this.scene.stop(); else this.scene.start(); };
    document.addEventListener('visibilitychange', this.onHide);
    this.scene.hitch(topics.map((topic) => ({ topic })));
    this.scene.setCombo(1);
    this.scene.start();
  }

  unmount() {
    window.removeEventListener('resize', this.onResize);
    document.removeEventListener('visibilitychange', this.onHide);
    this.scene?.stop();
  }
}
