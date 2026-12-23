// Renders the band and the effects to a WAV file, faster than real time: node game/dev/listen.mjs <out.wav>
import { writeFile } from 'node:fs/promises';
import { openBrowser } from '../test/browser.mjs';

const [out] = process.argv.slice(2);
const browser = await openBrowser();
const page = await browser.page({ scale: 1 });
await page.goto('http://localhost:5180/dev/sheet.html');
const { wav, marks } = await page.evaluate(`(async () => {
  const { Sound } = await import('/js/audio/sound.js');
  const rate = 32000;
  const ctx = new OfflineAudioContext(1, rate * 44, rate);
  const s = new Sound();
  s.wire(ctx);
  let t = 0.1;
  const marks = [];
  for (const drive of [0, 2, 3, 5]) {
    s.setCombo(drive);
    marks.push(['band, streak of ' + drive, t]);
    for (let step = 0; step < 48; step++) { s.band(step, t); t += s.stepLength(); }
    t += 0.35;
  }
  s.play = (effect) => effect(t);
  const effects = { tap: () => s.tap(), tick: () => s.tick(), lock: () => s.lock(), 'right 1': () => s.right(1), 'right 2': () => s.right(2), 'right 3': () => s.right(3), 'right 5': () => s.right(5), couple: () => s.couple(), wrong: () => s.wrong(), whistle: () => s.whistle(), star: () => s.star(2), coin: () => s.coin(), win: () => s.win(), lose: () => s.lose() };
  for (const [name, run] of Object.entries(effects)) { marks.push([name, t]); run(); t += name === 'win' || name === 'lose' || name === 'whistle' ? 1.7 : 0.9; }
  const data = (await ctx.startRendering()).getChannelData(0).subarray(0, Math.ceil(t * rate));
  const bytes = new DataView(new ArrayBuffer(44 + data.length * 2));
  const text = (at, v) => [...v].forEach((c, i) => bytes.setUint8(at + i, c.charCodeAt(0)));
  text(0, 'RIFF'); bytes.setUint32(4, 36 + data.length * 2, true); text(8, 'WAVEfmt '); bytes.setUint32(16, 16, true); bytes.setUint16(20, 1, true); bytes.setUint16(22, 1, true);
  bytes.setUint32(24, rate, true); bytes.setUint32(28, rate * 2, true); bytes.setUint16(32, 2, true); bytes.setUint16(34, 16, true); text(36, 'data'); bytes.setUint32(40, data.length * 2, true);
  data.forEach((v, i) => bytes.setInt16(44 + i * 2, Math.max(-1, Math.min(1, v)) * 32767, true));
  let raw = ''; const all = new Uint8Array(bytes.buffer);
  for (let i = 0; i < all.length; i += 8192) raw += String.fromCharCode(...all.subarray(i, i + 8192));
  const level = marks.map(([name, from], i) => { const part = data.subarray(from * rate, (marks[i + 1]?.[1] ?? t) * rate); let peak = 0, sum = 0; for (const v of part) { peak = Math.max(peak, Math.abs(v)); sum += v * v; } return [name, from.toFixed(2), peak.toFixed(2), (20 * Math.log10(Math.sqrt(sum / part.length))).toFixed(1)]; });
  return { wav: btoa(raw), marks: level };
})()`);
await writeFile(out, Buffer.from(wav, 'base64'));
console.log('part                  from   peak  RMS dB');
for (const [name, from, peak, rms] of marks) console.log(name.padEnd(20), from.padStart(6), peak.padStart(6), rms.padStart(7));
console.log('errors:', page.errors.length ? page.errors : 'none');
await browser.close();
