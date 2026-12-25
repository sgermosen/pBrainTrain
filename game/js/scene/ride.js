// The living part of a level: a train crossing a world on a canvas. Right answers couple wagons and raise the
// speed, wrong ones leave them to a rival, and a tunnel hides the moment between choosing and knowing.
import { RIVAL_BOX, rival } from '../art/rivals.js';
import { LOCO, locoBody, WAGON, wagonBody, wheel } from '../art/sprites.js';
import { PUFFS, SIGHTS, SPRINKLES } from '../art/worlds.js';
import { goldBody, steelBody } from '../art/yard.js';

const BIG = 0.84;
const SMALL = 0.6;
const GAP = 4;
const LOOSE = 16;
/** Pixels between the bar and the rails under which a balloon has no sky of its own. */
const LOW_SKY = 110;
const RIVALS = ['laguna', 'prisa', 'despiste', 'embuste', 'olvido'];

const keyOf = ({ topic, gold }) => (gold ? `gold:${topic}` : topic);
/** Whether this phone needs fewer pixels: one ride finds out and the next ones already know. */
let slow = false;

/** Draws an SVG fragment once into a bitmap. */
export async function raster(inner, x, y, w, h, scale) {
  const svg = `<svg xmlns="http://www.w3.org/2000/svg" width="${Math.ceil(w * scale)}" height="${Math.ceil(h * scale)}" viewBox="${x} ${y} ${w} ${h}">${inner}</svg>`;
  const img = new Image();
  img.src = `data:image/svg+xml;charset=utf-8,${encodeURIComponent(svg)}`;
  await img.decode();
  const canvas = document.createElement('canvas');
  canvas.width = Math.ceil(w * scale);
  canvas.height = Math.ceil(h * scale);
  canvas.getContext('2d').drawImage(img, 0, 0);
  return { canvas, x, y, w, h };
}

const lerp = (a, b, t) => a + (b - a) * t;
const ease = (current, target, rate, dt) => lerp(current, target, 1 - Math.exp(-rate * dt));

export class RideScene {
  constructor(canvas, world, { reducedMotion = false, paint = 'uva' } = {}) {
    this.paint = paint;
    this.canvas = canvas;
    this.ctx = canvas.getContext('2d');
    this.world = world;
    this.calm = reducedMotion;
    this.distance = 0;
    this.speed = 0;
    this.targetSpeed = 0;
    this.combo = 0;
    this.wagons = [];
    this.loose = [];
    this.lost = [];
    this.flying = [];
    this.size = BIG;
    this.dark = 0;
    this.night = 0;
    this.puffs = [];
    this.bits = [];
    this.sights = [];
    this.tunnel = null;
    this.flash = 0;
    this.shake = 0;
    this.nextPuff = 0;
    this.lead = 0;
    this.sprites = { wagons: new Map(), sights: new Map(), riders: new Map() };
    this.running = false;
    this.frames = [];
    this.onCouple = () => {};
  }

  async load(topics = []) {
    this.resize();
    const s = this.pixel;
    const strips = Object.entries(this.world.strips);
    const [layers, body, joy, wheelBig, wheelSmall, wheelWagon, puffA, puffB] = await Promise.all([
      Promise.all(strips.map(async ([key, d]) => [key, { ...d, bitmap: await raster(d.draw(), 0, 0, d.w, d.h, s) }])),
      raster(locoBody('happy', this.paint), -2, -82, 120, 84, s), raster(locoBody('joy', this.paint), -2, -82, 120, 84, s),
      raster(wheel(12), -13, -13, 26, 26, s), raster(wheel(8.5), -10, -10, 20, 20, s), raster(wheel(6.5), -8, -8, 16, 16, s),
      raster(PUFFS[0], -24, -22, 48, 36, s), raster(PUFFS[1], -24, -22, 48, 36, s)]);
    this.layers = Object.fromEntries(layers);
    Object.assign(this.sprites, { body, joy, wheels: [wheelBig, wheelBig, wheelSmall], wheelWagon, puffs: [puffA, puffB] });
    await Promise.all(topics.map((topic) => this.loadWagon(topic)));
  }

  /** What may be needed later, one by one, so the first frame does not wait for it. */
  async warm(topics) {
    for (const key of RIVALS) await this.loadRider(key);
    for (const topic of topics) await this.loadWagon(`gold:${topic}`);
  }

  /** @param key a topic, alone or after `gold:` or `steel:` */
  async loadWagon(key) {
    const { wagons } = this.sprites;
    if (wagons.has(key)) return;
    const [metal, topic] = key.split(':');
    if (topic) { const full = await raster({ gold: goldBody, steel: steelBody }[metal](topic), -2, -66, 62, 66, this.pixel); wagons.set(key, { full, unknown: full }); return; }
    const [full, unknown] = await Promise.all([
      raster(wagonBody(key), -2, -56, 62, 56, this.pixel), raster(wagonBody(key, { unknown: true }), -2, -56, 62, 56, this.pixel)]);
    wagons.set(key, { full, unknown });
  }

  async loadRider(key) {
    const { riders } = this.sprites;
    if (riders.has(key)) return;
    const { x, y, w, h } = RIVAL_BOX;
    const [smug, beaten] = await Promise.all(['smug', 'beaten'].map((mood) => raster(rival(key, mood), x, y, w, h, this.pixel)));
    riders.set(key, { smug, beaten });
  }

  async loadSight(key) {
    const s = SIGHTS[key];
    if (s && !this.sprites.sights.has(key)) this.sprites.sights.set(key, await raster(s.draw(), ...s.box, this.pixel));
  }

  resize() {
    const box = this.canvas.getBoundingClientRect();
    this.w = Math.max(280, box.width || 390);
    this.h = Math.max(150, box.height || 250);
    this.pixel = Math.min(slow ? 1.25 : 2, window.devicePixelRatio || 1);
    this.canvas.width = Math.round(this.w * this.pixel);
    this.canvas.height = Math.round(this.h * this.pixel);
    this.rail = this.h - 46;
    // What crosses the window flies under whatever covers the top of it.
    const cover = this.canvas.parentElement?.querySelector('.hud')?.getBoundingClientRect();
    this.ceiling = cover ? cover.bottom - box.top : 0;
  }

  start() {
    if (this.running) return;
    this.running = true;
    let last = null;
    const loop = (now) => {
      if (!this.running) return;
      // A busy phone runs the first frame late, and its time is from before this start: the ride begins with it.
      last ??= now;
      const dt = Math.min(0.05, (now - last) / 1000);
      this.measure(now - last);
      last = now;
      this.update(dt);
      this.draw();
      this.frame = requestAnimationFrame(loop);
    };
    this.frame = requestAnimationFrame(loop);
  }

  /** Cheap phones get fewer pixels as soon as half of the frames take longer than 22 ms. */
  measure(ms) {
    if (slow || ms > 400) return;
    this.frames.push(ms);
    if (this.frames.length < 90) return;
    const median = this.frames.sort((a, b) => a - b)[45];
    this.frames = [];
    if (median > 22) { slow = true; this.resize(); }
  }

  stop() {
    this.running = false;
    cancelAnimationFrame(this.frame);
  }

  /* ---------- Orders from the game ---------- */

  /** Cruise speed follows the combo. */
  setCombo(combo) {
    this.combo = combo;
    this.targetSpeed = (this.calm ? 60 : 118) + Math.min(combo, 6) * (this.calm ? 6 : 34);
  }

  /** Puts the train exactly as the rules say it is. */
  hitch(train) {
    this.wagons = train.map((w) => ({ key: keyOf(w), gap: 0, target: 0, pop: 0 }));
  }

  /** The wagon at stake runs loose behind the train until the question is answered. A double one is two. */
  bring({ topic, double = false, rival: rider = null }) {
    this.loose = Array.from({ length: double ? 2 : 1 }, (_, i) => ({ key: topic, unknown: true, gap: i ? 0 : 180, target: i ? 0 : LOOSE, pop: 0, rider: i ? null : rider, mood: 'smug' }));
  }

  enterTunnel() {
    if (this.calm) { this.tunnel = { fade: 0, leaving: false }; return; }
    this.tunnel = { from: this.w + 60, to: null, speed: this.w * 5.4 };
  }

  leaveTunnel(right) {
    const t = this.tunnel;
    if (!t) return;
    t.right = right;
    // Slow frames can leave the entrance on screen: the exit always comes after it.
    if (this.calm) t.leaving = true; else t.to = Math.max(this.w + 60, t.from + 300);
    if (right) this.flash = 1;
  }

  /** Right answer: the loose wagon hits the coupler, and whoever was riding it goes flying. One that is theirs for good joins as steel. */
  couple({ steel = false } = {}) {
    if (!this.loose.length) return;
    if (steel) for (const w of this.loose) { const key = `steel:${w.key}`; this.loadWagon(key).then(() => { w.key = key; w.pop = 1.7; }); }
    this.loose.forEach((w, i) => {
      if (w.rider) this.flying.push({ rider: w.rider, x: this.looseX() + 24 * this.size, y: this.rail - 40 * this.size, vx: -70, vy: -330, turn: 0, life: 1.6 });
      Object.assign(w, { unknown: false, rider: null, target: 0, gap: w.gap + i * 34, pop: 1, snap: true });
    });
    this.wagons.push(...this.loose);
    this.loose = [];
    this.speed += 90;
    this.burst(14);
  }

  /** Three equal wagons have become a golden one. The ones in front of it stay as they are. */
  async melt(train) {
    await Promise.all(train.map((w) => this.loadWagon(keyOf(w))));
    const ahead = this.wagons.slice(0, train.findLastIndex((w) => w.gold));
    this.hitch(train);
    this.wagons.splice(0, ahead.length, ...ahead);
    const gold = this.wagons.findLast((w) => w.key.startsWith('gold:'));
    if (gold) Object.assign(gold, { pop: 1.7, jolt: 1 });
    this.flash = 1;
    for (let i = 0; i < 4; i++) this.burst(12);
  }

  /** Wrong answer: brakes, sparks, and a rival drops on the wagon and rides away with it. */
  lose(rider = null) {
    this.speed *= 0.25;
    this.shake = 1;
    const x = this.looseX();
    this.lost.push(...this.loose.map((w, i) => ({ ...w, x: x - i * (WAGON.width + GAP) * this.size, v: -20, unknown: true, rider: i ? null : rider ?? w.rider, mood: 'smug', drop: i || w.rider ? 0 : 1 })));
    this.loose = [];
    for (let i = 0; i < 16; i++) this.bits.push({ x: this.front() - 30 - Math.random() * 60, y: this.rail - 2, vx: -120 - Math.random() * 160, vy: -30 - Math.random() * 90, life: 0.5, max: 0.5, color: i % 2 ? '#FFC531' : '#FF7A2F', size: 2.2, spark: true });
  }

  /** The last chance is played at dusk, almost without steam. */
  dusk(on) {
    this.night = on ? 1 : 0;
    if (on) this.targetSpeed = 26;
  }

  /** Something worth noticing drifts across the window. */
  async pass(key, seconds = 7) {
    await this.loadSight(key);
    this.sights.push({ key, t: 0, seconds });
  }

  /** Whatever was passing leaves now: a question about it must not be answered by looking. */
  clearSights() {
    for (const s of this.sights) s.leaving ??= 0.3;
  }

  /** Slow down and stop with the platform in view. */
  arrive() {
    this.targetSpeed = 0;
    this.arriving = true;
  }

  burst(n) {
    if (this.calm) return;
    const [x, y] = this.stack();
    for (let i = 0; i < n; i++) {
      this.bits.push({ x, y, vx: -40 + Math.random() * 130, vy: -150 - Math.random() * 130, life: 1.1, max: 1.1, color: SPRINKLES[i % SPRINKLES.length], size: 5, spin: Math.random() * 6 });
    }
  }

  /* ---------- Geometry ---------- */

  length() { return (LOCO.width + this.wagons.length * (WAGON.width + GAP)) * this.size; }

  /** Right edge of the locomotive: the train moves forward on screen as it grows, so all of it stays visible. */
  front() { return this.lead; }

  tailX() { return this.front() - this.length(); }

  /** Left edge of the first loose wagon. */
  looseX() { return this.tailX() - (this.loose[0]?.gap ?? 0) - (WAGON.width + GAP) * this.size; }

  stack() {
    const x = this.front() - (LOCO.width - LOCO.stack[0]) * this.size;
    return [x, this.rail + LOCO.stack[1] * this.size];
  }

  /* ---------- Simulation ---------- */

  update(dt) {
    this.speed = ease(this.speed, this.targetSpeed, this.arriving ? 1.5 : 2.2, dt);
    if (this.arriving && this.speed < 2) this.speed = 0;
    this.distance += this.speed * dt;
    // A long train is seen from farther away: there is always room for the wagon at stake.
    const room = (this.w - 40) / (LOCO.width + (this.wagons.length + 1) * (WAGON.width + GAP));
    this.size = ease(this.size, Math.max(SMALL, Math.min(BIG, room)), 2.6, dt);
    const wanted = Math.min(this.w - 12, Math.max(this.w * 0.66, this.length() + 74 * this.size + LOOSE));
    this.lead = this.lead ? ease(this.lead, wanted, 2.6, dt) : wanted;
    this.dark = ease(this.dark, this.night, 2.4, dt);

    this.loose.forEach((w, i) => { w.gap = ease(w.gap, w.target + (i ? 0 : Math.sin(this.distance / 26) * 3), 3.4, dt); });
    for (const w of this.wagons) {
      if (w.snap) {
        w.gap -= 260 * dt;
        if (w.gap <= 0) { w.gap = 0; w.snap = false; w.jolt = 1; this.shake = 0.35; this.onCouple(); }
      }
      if (w.jolt > 0) w.jolt = Math.max(0, w.jolt - dt * 3.2);
      w.pop = Math.max(0, w.pop - dt * 2.4);
    }
    for (const l of this.lost) { l.drop = Math.max(0, (l.drop ?? 0) - dt * 3.4); l.v = ease(l.v, l.drop ? -20 : -this.speed - 60, 1.4, dt); l.x += l.v * dt; }
    this.lost = this.lost.filter((l) => l.x > -110);
    for (const f of this.flying) { f.life -= dt; f.vy += 720 * dt; f.x += f.vx * dt; f.y += f.vy * dt; f.turn -= 7 * dt; }
    this.flying = this.flying.filter((f) => f.life > 0 && f.y < this.h + 60);

    const t = this.tunnel;
    if (t) {
      if (this.calm) {
        t.fade = Math.max(0, Math.min(1, t.fade + (t.leaving ? -5 : 5) * dt));
        if (t.leaving && t.fade === 0) this.tunnel = null;
      } else {
        t.from -= t.speed * dt;
        if (t.to !== null) t.to -= t.speed * (t.right ? 1 : 0.55) * dt;
        if (t.to !== null && t.to < -60) this.tunnel = null;
      }
    }
    this.flash = Math.max(0, this.flash - dt * 2.6);
    this.shake = Math.max(0, this.shake - dt * 2.8);

    this.nextPuff -= dt * (0.35 + this.speed / 150);
    if (this.nextPuff <= 0 && this.speed > 6) {
      this.nextPuff = 0.34;
      const [x, y] = this.stack();
      this.puffs.push({ x, y: y - 4, age: 0, life: 1.7, kind: this.puffs.length % 2, size: 0.42 + Math.min(this.combo, 5) * 0.05, turn: Math.random() * 0.8 - 0.4 });
      if (this.combo >= 3 && !this.calm) this.burst(2);
    }
    for (const p of this.puffs) { p.age += dt; p.x -= (this.speed * 0.42 + 10) * dt; p.y -= 24 * dt; }
    this.puffs = this.puffs.filter((p) => p.age < p.life);
    for (const b of this.bits) { b.life -= dt; b.vy += (b.spark ? 420 : 330) * dt; b.x += (b.vx - this.speed * 0.3) * dt; b.y += b.vy * dt; }
    this.bits = this.bits.filter((b) => b.life > 0 && b.y < this.h + 10);
    for (const s of this.sights) { s.t += dt; if (s.leaving) s.leaving -= dt; }
    this.sights = this.sights.filter((s) => s.t < s.seconds && !(s.leaving <= 0));
  }

  /* ---------- Drawing ---------- */

  draw() {
    const { ctx, w, h } = this;
    const k = this.pixel;
    ctx.setTransform(k, 0, 0, k, 0, 0);
    this.drawSky();
    const joltX = this.shake > 0 ? Math.sin(this.shake * 40) * this.shake * 3 : 0;
    ctx.setTransform(k, 0, 0, k, joltX * k, 0);
    this.drawStrip('clouds', performance.now() / 260);
    this.drawStrip('far');
    ctx.fillStyle = this.seaPaint;
    ctx.fillRect(-4, this.rail - 90, w + 8, 100);
    this.drawStrip('waves', performance.now() / 90);
    this.drawStrip('boats', performance.now() / 160);
    // On a low screen there is no sky left under the bar: what flies comes closer, in front of the hills.
    const low = this.rail - this.ceiling < LOW_SKY;
    if (!low) this.drawSights();
    this.drawStrip('coast');
    this.drawStrip('dunes');
    if (low) this.drawSights(0.62);
    this.drawStrip('track');
    if (this.dark > 0.02) this.drawDusk();
    if (this.tunnel) this.drawTunnel();
    this.drawTrain();
    if (!this.tunnel) this.drawStrip('front');
    this.drawBits();
    if (this.flash > 0) {
      ctx.fillStyle = `rgba(255,252,232,${(this.flash * 0.7).toFixed(3)})`;
      ctx.fillRect(-4, 0, w + 8, h);
    }
  }

  drawSky() {
    const { ctx, w, h } = this;
    if (this.paintFor !== h) {
      const sky = ctx.createLinearGradient(0, 0, 0, this.rail - 60);
      this.world.sky.forEach((c, i, a) => sky.addColorStop(i / (a.length - 1), c));
      const sea = ctx.createLinearGradient(0, this.rail - 90, 0, this.rail);
      this.world.sea.forEach((c, i) => sea.addColorStop(i, c));
      this.skyPaint = sky;
      this.seaPaint = sea;
      this.paintFor = h;
    }
    ctx.fillStyle = this.skyPaint;
    ctx.fillRect(0, 0, w, h);
    const x = w * 0.8;
    const y = this.rail - 124;
    [[62, 0.16], [44, 0.24], [30, 1]].forEach(([r, a], i) => {
      ctx.globalAlpha = a;
      ctx.fillStyle = this.world.sun[i === 2 ? 0 : 1];
      ctx.beginPath();
      ctx.arc(x, y, r, 0, Math.PI * 2);
      ctx.fill();
    });
    ctx.globalAlpha = 1;
  }

  drawStrip(key, drift = 0) {
    const layer = this.layers[key];
    if (!layer) return;
    const { bitmap, w, h, bottom, speed } = layer;
    const y = this.rail - bottom - h;
    // Whole pixels, or a thin line shows where one tile ends and the next begins.
    let x = -Math.round(((this.distance * speed + drift) % w) * this.pixel) / this.pixel;
    while (x < this.w + 4) {
      if (x + w > -4) this.ctx.drawImage(bitmap.canvas, x, y, w, h);
      x += w;
    }
  }

  sprite(s, x, y, scale = 1) {
    this.ctx.drawImage(s.canvas, x + s.x * scale, y + s.y * scale, s.w * scale, s.h * scale);
  }

  drawWheel(s, x, y, r, scale) {
    const { ctx } = this;
    ctx.save();
    ctx.translate(x, y);
    ctx.rotate((this.distance / (r * scale)) % (Math.PI * 2));
    ctx.drawImage(s.canvas, s.x * scale, s.y * scale, s.w * scale, s.h * scale);
    ctx.restore();
  }

  drawWagon(w, x) {
    const s = this.size;
    const pack = this.sprites.wagons.get(w.key);
    if (!pack) return;
    const lift = (w.jolt ? Math.sin(w.jolt * Math.PI) * -7 : 0) + Math.sin(this.distance / 9 + x) * 0.5;
    const size = s * (1 + (w.pop || 0) * 0.16);
    this.sprite(w.unknown ? pack.unknown : pack.full, x - (size - s) * WAGON.width * 0.5, this.rail + lift, size);
    for (const [wx, wy, r] of WAGON.wheels) this.drawWheel(this.sprites.wheelWagon, x + wx * s, this.rail + wy * s, r, s);
    const rider = w.rider && this.sprites.riders.get(w.rider);
    if (rider) this.sprite(rider[w.mood], x + 24 * s, this.rail + lift - 36 * s - (w.drop ?? 0) ** 2 * 120, s * 1.05);
  }

  drawDusk() {
    const { ctx, w, h } = this;
    ctx.fillStyle = `rgba(30,12,78,${(this.dark * 0.62).toFixed(3)})`;
    ctx.fillRect(-4, 0, w + 8, h);
    ctx.globalAlpha = this.dark;
    this.drawLamp();
    ctx.globalAlpha = 1;
  }

  /** The headlight, for tunnels and dusk. */
  drawLamp() {
    const { ctx, w } = this;
    const x = this.front() - 14 * this.size;
    const y = this.rail - 37 * this.size;
    const glow = ctx.createRadialGradient(x, y, 4, x + 60, y, 170);
    glow.addColorStop(0, 'rgba(255,236,150,.85)');
    glow.addColorStop(1, 'rgba(255,236,150,0)');
    ctx.fillStyle = glow;
    ctx.beginPath();
    ctx.moveTo(x, y - 5);
    ctx.lineTo(w + 40, y - 70);
    ctx.lineTo(w + 40, y + 60);
    ctx.lineTo(x, y + 5);
    ctx.fill();
  }

  drawTrain() {
    const { ctx } = this;
    const s = this.size;
    for (const p of this.puffs) {
      const t = p.age / p.life;
      const size = p.size * (0.7 + t * 1.5);
      ctx.save();
      ctx.globalAlpha = t < 0.6 ? 0.96 : 0.96 * (1 - (t - 0.6) / 0.4);
      ctx.translate(p.x, p.y);
      ctx.rotate(p.turn * t);
      const b = this.sprites.puffs[p.kind];
      ctx.drawImage(b.canvas, b.x * size, b.y * size, b.w * size, b.h * size);
      ctx.restore();
    }
    for (const l of this.lost) this.drawWagon(l, l.x);

    let x = this.front() - LOCO.width * s;
    this.wagons.forEach((w) => {
      x -= (WAGON.width + GAP) * s + w.gap;
      this.drawWagon(w, x);
    });
    for (const w of this.loose) {
      x -= (WAGON.width + GAP) * s + w.gap;
      this.drawWagon(w, x);
    }
    for (const f of this.flying) {
      const pack = this.sprites.riders.get(f.rider);
      if (!pack) continue;
      ctx.save();
      ctx.translate(f.x, f.y);
      ctx.rotate(f.turn);
      ctx.drawImage(pack.beaten.canvas, pack.beaten.x * s, (pack.beaten.y + 24) * s, pack.beaten.w * s, pack.beaten.h * s);
      ctx.restore();
    }

    const left = this.front() - LOCO.width * s;
    const bounce = this.speed > 4 ? -Math.abs(Math.sin(this.distance / 20)) * 1.6 : 0;
    this.sprite(this.combo >= 3 ? this.sprites.joy : this.sprites.body, left, this.rail + bounce, s);
    LOCO.wheels.forEach(([wx, wy, r], i) => this.drawWheel(this.sprites.wheels[i], left + wx * s, this.rail + wy * s, r, s));
    const turn = this.distance / (12 * s);
    ctx.fillStyle = '#FFE795';
    ctx.strokeStyle = '#2B1650';
    ctx.lineWidth = 1.2;
    ctx.beginPath();
    ctx.rect(left + (22 + Math.cos(turn) * 5) * s, this.rail + (-14 + Math.sin(turn) * 5) * s, 34 * s, 4 * s);
    ctx.fill();
    ctx.stroke();
  }

  drawTunnel() {
    const { ctx, w, h } = this;
    const t = this.tunnel;
    const c = this.world.tunnel;
    if (this.calm) {
      ctx.globalAlpha = t.fade * 0.8;
      ctx.fillStyle = c.dark;
      ctx.fillRect(-4, 0, w + 8, h);
      ctx.globalAlpha = 1;
      return;
    }
    const a = Math.max(-80, t.from);
    const b = t.to === null ? w + 80 : t.to;
    if (a > w + 60) return;
    const curve = 46;
    ctx.save();
    ctx.beginPath();
    ctx.moveTo(a + curve, 0);
    ctx.quadraticCurveTo(a - 6, h * 0.25, a, h);
    ctx.lineTo(b, h);
    ctx.quadraticCurveTo(b + 6, h * 0.25, b - curve, 0);
    ctx.closePath();
    ctx.fillStyle = c.dark;
    ctx.fill();
    ctx.clip();
    ctx.strokeStyle = c.brick;
    ctx.lineWidth = 3;
    const shift = (this.distance * 2.4) % 64;
    for (let row = 0; row * 26 < h; row++) {
      ctx.beginPath();
      ctx.moveTo(-4, row * 26);
      ctx.lineTo(w + 4, row * 26);
      for (let x = -shift + (row % 2) * 32; x < w + 64; x += 64) { ctx.moveTo(x, row * 26); ctx.lineTo(x, row * 26 + 26); }
      ctx.stroke();
    }
    this.drawLamp();
    ctx.restore();
    ctx.lineWidth = 16;
    for (const [x, dir] of [[a, 1], [t.to, -1]]) {
      if (x === null || x < -40 || x > w + 50) continue;
      ctx.strokeStyle = c.rim;
      ctx.beginPath();
      ctx.moveTo(x + curve * dir, -8);
      ctx.quadraticCurveTo(x - 6 * dir, h * 0.25, x, h);
      ctx.stroke();
      ctx.strokeStyle = c.rimLight;
      ctx.setLineDash([16, 6]);
      ctx.lineWidth = 8;
      ctx.stroke();
      ctx.setLineDash([]);
      ctx.lineWidth = 16;
    }
  }

  drawSights(size = 1) {
    for (const s of this.sights) {
      const def = SIGHTS[s.key];
      const scale = def.scale * size;
      const t = s.t / s.seconds;
      const x = lerp(this.w + 50, -60, t);
      const y = Math.max(this.ceiling + 6 - def.box[1] * scale, this.rail - def.y + 58);
      this.ctx.globalAlpha = s.leaving ? s.leaving / 0.3 : 1;
      this.sprite(this.sprites.sights.get(s.key), x, y + Math.sin(s.t * 1.6) * 5 * size, scale);
    }
    this.ctx.globalAlpha = 1;
  }

  drawBits() {
    const { ctx } = this;
    for (const b of this.bits) {
      ctx.globalAlpha = Math.min(1, (b.life / b.max) * 2);
      ctx.fillStyle = b.color;
      if (b.spark) { ctx.fillRect(b.x, b.y, b.size * 2.6, b.size); continue; }
      ctx.save();
      ctx.translate(b.x, b.y);
      ctx.rotate(b.spin + b.life * 9);
      Object.assign(ctx, { strokeStyle: b.color, lineWidth: 3.2, lineCap: 'round' });
      ctx.beginPath();
      ctx.moveTo(1.6 - b.size, 0);
      ctx.lineTo(b.size - 1.6, 0);
      ctx.stroke();
      ctx.restore();
    }
    ctx.globalAlpha = 1;
  }
}
