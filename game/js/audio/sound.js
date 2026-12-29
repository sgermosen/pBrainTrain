// All the sound of the game is synthesised: no audio files to load, and the music can react to the player.
// The chuff of the train is a güira pattern. Every answer in a row adds an instrument, until a streak
// of five turns the ride into a full merengue. A mistake takes the band back to the bare train.

const NOTE = { C: 261.63, D: 293.66, E: 329.63, F: 349.23, G: 392, A: 440, B: 493.88 };
const LADDER = [NOTE.C, NOTE.D, NOTE.E, NOTE.G, NOTE.A, NOTE.C * 2, NOTE.D * 2, NOTE.E * 2, NOTE.G * 2, NOTE.A * 2].map((f) => f * 2);
const STEPS = 16;

// One bar of sixteenth notes per line; numbers are loudness.
const GUIRA = [1, 0, 0.45, 0.6, 0.9, 0, 0.45, 0.6, 1, 0, 0.45, 0.6, 0.9, 0, 0.55, 0.7];
const DRUM_LOW = [[0.9, 0, 0, 0, 0, 0, 0, 0, 0.8, 0, 0, 0, 0, 0, 0, 0], [0.9, 0, 0, 0, 0, 0, 0, 0, 0.8, 0, 0, 0, 0.7, 0.55, 0.75, 0.65]];
const DRUM_HIGH = [0, 0, 0, 0, 0.8, 0, 0.35, 0, 0, 0, 0, 0, 0.8, 0, 0.4, 0];
const BASS = [[0, 'C'], [8, 'G'], [0, 'G'], [8, 'D']];
const MONTUNO = [
  [0, NOTE.E], [2, NOTE.G], [3, NOTE.C * 2], [6, NOTE.G], [8, NOTE.E], [10, NOTE.G], [11, NOTE.C * 2], [14, NOTE.G],
  [16, NOTE.D], [18, NOTE.G], [19, NOTE.B], [22, NOTE.G], [24, NOTE.D], [26, NOTE.G], [27, NOTE.B], [30, NOTE.G]];

/** A few notes for each rival: [when, frequency, length, wave]. */
const RIFFS = {
  laguna: [[0, 104, 0.16, 'square'], [0.2, 92, 0.24, 'square']],
  prisa: [[0, 1568, 0.05, 'triangle'], [0.05, 1760, 0.05, 'triangle'], [0.1, 1976, 0.05, 'triangle'], [0.15, 2349, 0.16, 'triangle']],
  despiste: [[0, 392, 0.13, 'triangle'], [0.16, 370, 0.13, 'triangle'], [0.32, 349, 0.13, 'triangle'], [0.48, 277, 0.34, 'triangle']],
  embuste: [[0, 440, 0.1, 'triangle'], [0.12, 466, 0.1, 'triangle'], [0.24, 440, 0.1, 'triangle'], [0.38, 587, 0.32, 'triangle']],
  olvido: [[0, 659, 0.4, 'sine'], [0.2, 587, 0.4, 'sine'], [0.4, 494, 0.4, 'sine'], [0.6, 440, 0.7, 'sine']],
};

export class Sound {
  constructor(settings = {}) {
    this.music = settings.music ?? true;
    this.effects = settings.effects ?? true;
    this.drive = 0;
    this.playing = false;
  }

  /** Browsers only allow audio after a gesture: call it from the first tap. */
  unlock() {
    if (!this.ctx) {
      const Context = window.AudioContext || window.webkitAudioContext;
      if (!Context) return;
      this.wire(new Context({ latencyHint: 'interactive' }));
    }
    if (this.ctx.state === 'suspended') this.ctx.resume().catch(() => {});
  }

  wire(ctx) {
    this.ctx = ctx;
    // As loud as other games on the speaker of a phone, and never over the top when a golden wagon meets the full band.
    const limiter = ctx.createDynamicsCompressor();
    Object.entries({ threshold: -9, knee: 6, ratio: 14, attack: 0.002, release: 0.12 }).forEach(([name, value]) => { limiter[name].value = value; });
    limiter.connect(ctx.destination);
    this.fxBus = this.bus(limiter, 1.15);
    this.bandBus = this.bus(limiter, 0.62);
    const length = ctx.sampleRate;
    this.noiseBuffer = ctx.createBuffer(1, length, length);
    const data = this.noiseBuffer.getChannelData(0);
    for (let i = 0; i < length; i++) data[i] = Math.random() * 2 - 1;
  }

  /** The game goes quiet as soon as it leaves the screen. */
  sleep(hidden) {
    if (!this.ctx) return;
    (hidden ? this.ctx.suspend() : this.ctx.resume()).catch(() => {});
  }

  bus(target, level) {
    const gain = this.ctx.createGain();
    gain.gain.value = level;
    gain.connect(target);
    return gain;
  }

  get now() { return this.ctx.currentTime; }
  get ready() { return this.ctx && this.ctx.state === 'running'; }

  /* ---------- Voices ---------- */

  voice(freq, t, { gain = 0.2, decay = 0.4, type = 'sine', to = null, attack = 0.003, out = this.fxBus } = {}) {
    const osc = this.ctx.createOscillator();
    const env = this.ctx.createGain();
    osc.type = type;
    osc.frequency.setValueAtTime(freq, t);
    if (to) osc.frequency.exponentialRampToValueAtTime(to, t + decay);
    env.gain.setValueAtTime(0.0001, t);
    env.gain.exponentialRampToValueAtTime(gain, t + attack);
    env.gain.exponentialRampToValueAtTime(0.0001, t + attack + decay);
    osc.connect(env).connect(out);
    osc.start(t);
    osc.stop(t + attack + decay + 0.05);
  }

  /** Steel drum: a bright bell-like note. */
  steel(freq, t, { gain = 0.24, decay = 0.7, out = this.fxBus } = {}) {
    this.voice(freq, t, { gain, decay, out });
    this.voice(freq * 2, t, { gain: gain * 0.5, decay: decay * 0.6, out });
    this.voice(freq * 3.01, t, { gain: gain * 0.2, decay: decay * 0.35, out });
    this.voice(freq * 4.2, t, { gain: gain * 0.1, decay: 0.06, out });
  }

  wood(freq, t, gain = 0.2, out = this.fxBus) {
    this.voice(freq, t, { gain, decay: 0.09, out });
    this.voice(freq * 3.9, t, { gain: gain * 0.35, decay: 0.03, out });
  }

  hiss(t, { gain = 0.2, decay = 0.08, freq = 5000, to = null, q = 0.8, kind = 'bandpass', attack = 0.002, out = this.fxBus } = {}) {
    const src = this.ctx.createBufferSource();
    const filter = this.ctx.createBiquadFilter();
    const env = this.ctx.createGain();
    src.buffer = this.noiseBuffer;
    filter.type = kind;
    filter.frequency.setValueAtTime(freq, t);
    if (to) filter.frequency.exponentialRampToValueAtTime(to, t + attack + decay);
    filter.Q.value = q;
    env.gain.setValueAtTime(0.0001, t);
    env.gain.exponentialRampToValueAtTime(gain, t + attack);
    env.gain.exponentialRampToValueAtTime(0.0001, t + attack + decay);
    src.connect(filter).connect(env).connect(out);
    src.start(t, Math.random() * 0.5, attack + decay + 0.05);
  }

  /* ---------- Effects ---------- */

  play(effect) {
    if (this.effects && this.ready) effect(this.now + 0.002);
  }

  tap() { this.play((t) => this.wood(620, t, 0.26)); }
  tick() { this.play((t) => this.wood(1150, t, 0.2)); }

  /** The answer is locked: a click and the air of the tunnel. */
  lock() {
    this.play((t) => {
      this.wood(420, t, 0.24);
      this.hiss(t, { freq: 300, to: 1500, gain: 0.16, decay: 0.42, attack: 0.12, q: 0.5 });
    });
  }

  /** Each answer in a row climbs one note, so a perfect ride plays a melody. */
  right(combo) {
    this.play((t) => {
      const i = Math.min(combo - 1, LADDER.length - 2);
      this.steel(LADDER[i], t);
      this.steel(LADDER[Math.min(i + 2, LADDER.length - 1)], t + 0.09, { gain: 0.2 });
      if (combo >= 3) this.steel(LADDER[Math.min(i + 3, LADDER.length - 1)], t + 0.18, { gain: 0.18 });
      this.hiss(t, { freq: 7000, gain: 0.05, decay: 0.25 });
    });
  }

  couple() {
    this.play((t) => {
      this.voice(260, t, { type: 'triangle', gain: 0.4, decay: 0.14, to: 130 });
      this.voice(1480, t, { gain: 0.16, decay: 0.2 });
      this.voice(2210, t, { gain: 0.1, decay: 0.16 });
      this.hiss(t, { freq: 2600, gain: 0.34, decay: 0.06 });
    });
  }

  /** Soft, never humiliating: brakes and two falling notes. */
  wrong() {
    this.play((t) => {
      this.hiss(t, { freq: 3400, to: 1700, q: 9, gain: 0.3, decay: 0.42, attack: 0.03 });
      this.voice(311, t + 0.05, { type: 'triangle', gain: 0.26, decay: 0.24 });
      this.voice(233, t + 0.24, { type: 'triangle', gain: 0.26, decay: 0.42 });
    });
  }

  whistle(long = true) {
    this.play((t) => {
      const blow = (at, length) => {
        for (const [f, g] of [[622, 0.1], [740, 0.09], [932, 0.075]]) {
          const osc = this.ctx.createOscillator();
          const env = this.ctx.createGain();
          osc.type = 'triangle';
          osc.frequency.setValueAtTime(f * 0.96, at);
          osc.frequency.linearRampToValueAtTime(f, at + 0.07);
          osc.frequency.setValueAtTime(f, at + length - 0.08);
          osc.frequency.linearRampToValueAtTime(f * 0.95, at + length);
          env.gain.setValueAtTime(0.0001, at);
          env.gain.exponentialRampToValueAtTime(g, at + 0.04);
          env.gain.setValueAtTime(g, at + length - 0.07);
          env.gain.exponentialRampToValueAtTime(0.0001, at + length);
          osc.connect(env).connect(this.fxBus);
          osc.start(at);
          osc.stop(at + length + 0.05);
        }
        this.hiss(at, { freq: 2400, q: 0.6, gain: 0.05, decay: length, attack: 0.05 });
      };
      blow(t, 0.16);
      if (long) blow(t + 0.24, 0.62);
    });
  }

  /** A wagon rolls from its siding to the main track. */
  roll() {
    this.play((t) => {
      this.hiss(t, { freq: 260, to: 760, gain: 0.24, decay: 0.32, attack: 0.05, q: 0.7 });
      [0, 0.08, 0.16].forEach((d, i) => this.wood(300 + i * 70, t + d, 0.17));
    });
  }

  /** One lump goes into the fire. */
  coal() { this.play((t) => { this.voice(190, t, { gain: 0.22, decay: 0.12, to: 90 }); this.hiss(t + 0.02, { freq: 1100, to: 3200, gain: 0.12, decay: 0.24, q: 0.6 }); }); }

  gold() {
    this.play((t) => {
      [4, 5, 7, 9].forEach((n, i) => this.steel(LADDER[n], t + i * 0.07, { gain: 0.24, decay: 0.9 }));
      this.hiss(t + 0.1, { freq: 6000, to: 11000, gain: 0.1, decay: 0.7, attack: 0.2 });
    });
  }

  drumroll() {
    this.play((t) => {
      for (let i = 0; i < 15; i++) { this.voice(180, t + i * 0.07, { gain: 0.08 + i * 0.014, decay: 0.08, to: 110 }); this.hiss(t + i * 0.07, { freq: 700, gain: 0.03 + i * 0.006, decay: 0.04 }); }
      this.voice(150, t + 1.12, { gain: 0.5, decay: 0.5, to: 60 });
    });
  }

  rival(key) { this.play((t) => RIFFS[key].forEach(([at, freq, decay, type]) => this.voice(freq, t + at, { type, decay, gain: type === 'square' ? 0.13 : 0.2 }))); }

  /** Somebody falls off a wagon. */
  tumble() { this.play((t) => { this.voice(980, t, { gain: 0.15, decay: 0.42, to: 170, type: 'triangle' }); this.voice(120, t + 0.44, { gain: 0.3, decay: 0.16, to: 250 }); }); }

  /** A card turns over. */
  flip() { this.play((t) => { this.hiss(t, { freq: 2600, to: 5200, gain: 0.13, decay: 0.07, q: 0.7 }); this.wood(720, t + 0.05, 0.14); }); }

  /** Something drifts across the sky. */
  balloon() { this.play((t) => { this.voice(440, t, { gain: 0.16, decay: 0.55, to: 880 }); this.steel(LADDER[6], t + 0.34, { gain: 0.16, decay: 0.7 }); this.steel(LADDER[8], t + 0.5, { gain: 0.14, decay: 0.9 }); }); }

  /** A sweet rock breaks. */
  crack() { this.play((t) => { this.hiss(t, { freq: 3200, to: 900, gain: 0.34, decay: 0.12, q: 0.5 }); this.wood(260, t, 0.3); this.steel(LADDER[5], t + 0.05, { gain: 0.14, decay: 0.35 }); }); }

  star(index) { this.play((t) => { this.steel(LADDER[2 + index * 2], t, { gain: 0.28, decay: 0.9 }); this.hiss(t, { freq: 9000, gain: 0.07, decay: 0.3 }); }); }
  coin() { this.play((t) => { this.voice(1318, t, { gain: 0.14, decay: 0.09, type: 'square' }); this.voice(1760, t + 0.07, { gain: 0.14, decay: 0.28, type: 'square' }); }); }

  win() {
    this.play((t) => {
      [0, 2, 3, 5, 7].forEach((n, i) => this.steel(LADDER[n], t + i * 0.09, { gain: 0.22, decay: 0.8 }));
      [NOTE.C, NOTE.E, NOTE.G].forEach((f) => this.steel(f * 2, t + 0.55, { gain: 0.16, decay: 1.4 }));
    });
  }

  lose() {
    this.play((t) => {
      [[392, 0], [349, 0.18], [311, 0.36], [262, 0.54]].forEach(([f, d]) => this.voice(f, t + d, { type: 'triangle', gain: 0.24, decay: 0.36 }));
      this.hiss(t + 0.7, { freq: 900, gain: 0.22, decay: 0.7, attack: 0.05 });
    });
  }

  /* ---------- The band ---------- */

  startRide() {
    if (!this.ctx || this.playing) return;
    this.playing = true;
    this.step = 0;
    this.nextStep = this.now + 0.08;
    this.timer = setInterval(() => this.schedule(), 40);
  }

  stopRide() {
    this.playing = false;
    clearInterval(this.timer);
  }

  /** Nothing in a row = only the train; 1 = tambora; 2 = bass; 3 or more = the whole band. */
  setCombo(combo) { this.drive = combo; }

  schedule() {
    if (!this.playing || !this.ready) return;
    if (this.nextStep < this.now) this.nextStep = this.now + 0.05;
    while (this.nextStep < this.now + 0.16) {
      if (this.music) this.band(this.step, this.nextStep);
      this.nextStep += this.stepLength();
      this.step = (this.step + 1) % (STEPS * 4);
    }
  }

  /** The band speeds up with the train, from an easy walk to a dancing merengue. */
  stepLength() { return 60 / (112 + Math.min(this.drive, 6) * 6) / 4; }

  band(step, t) {
    const out = this.bandBus;
    const s = step % STEPS;
    const bar = Math.floor(step / STEPS);
    if (GUIRA[s]) {
      const open = s % 4 === 0;
      this.hiss(t, { freq: open ? 3400 : 5600, q: 0.6, gain: GUIRA[s] * (this.drive ? 0.55 : 0.8), decay: open ? 0.13 : 0.06, out });
    }
    if (this.drive >= 1) {
      const low = DRUM_LOW[bar % 2][s];
      if (low) { this.voice(210, t, { gain: low * 0.6, decay: 0.2, to: 96, out }); this.hiss(t, { freq: 420, q: 1.2, gain: low * 0.3, decay: 0.05, out }); }
      if (DRUM_HIGH[s]) { this.voice(330, t, { gain: DRUM_HIGH[s] * 0.26, decay: 0.07, to: 230, out }); this.hiss(t, { freq: 1900, gain: DRUM_HIGH[s] * 0.12, decay: 0.03, out }); }
    }
    if (this.drive >= 2) {
      for (const [at, note] of BASS.slice((bar % 2) * 2, (bar % 2) * 2 + 2)) {
        // One octave above a real bass: phone speakers are silent under 120 Hz.
        if (at === s) this.voice(NOTE[note] / 2, t, { type: 'triangle', gain: 0.55, decay: 0.32, out });
      }
    }
    if (this.drive >= 3) {
      const place = (bar % 2) * STEPS + s;
      for (const [at, f] of MONTUNO) if (at === place) this.steel(f * 2, t, { gain: 0.24, decay: 0.2, out });
    }
  }
}
