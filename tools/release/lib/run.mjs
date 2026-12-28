// Runs programs without a shell.
import { spawn } from 'node:child_process';
import { appendFileSync } from 'node:fs';
import { Refusal } from './cli.mjs';

/**
 * @param secret names and values that the program finds in its environment. No command line holds them, and what the
 *   program says comes back without them: pepk, for one, prints its arguments when it does not like one.
 * @param log file that gets every line as it comes
 * @param echo sees every line as it comes
 */
export function run(command, args, { cwd, env, secret = {}, log, echo, timeout } = {}) {
  const hidden = Object.values(secret);
  const clean = (text) => hidden.reduce((all, value) => all.replaceAll(value, '********'), text);
  return new Promise((done, fail) => {
    const child = spawn(command, args, { cwd, env: { ...process.env, ...env, ...secret }, stdio: ['ignore', 'pipe', 'pipe'], windowsHide: true, timeout });
    const said = { out: '', err: '' };
    for (const [name, stream] of [['out', child.stdout], ['err', child.stderr]]) {
      let rest = '';
      const tell = (line) => {
        const text = clean(line);
        said[name] += `${text}\n`;
        if (log) appendFileSync(log, `${text}\n`);
        echo?.(text);
      };
      stream.setEncoding('utf8').on('data', (piece) => {
        const lines = (rest + piece).split(/\r?\n/);
        rest = lines.pop();
        lines.forEach(tell);
      }).on('end', () => { if (rest) tell(rest); });
    }
    child.on('error', (error) => fail(error.code === 'ENOENT' ? new Refusal(`${command} is not installed, or it is not in PATH.`) : error));
    child.on('close', (code, signal) => done({ code: signal ? `stopped by ${signal}` : code, ...said }));
  });
}

/** The same for what has to end well: anything else is an error that shows how it ended. */
export async function must(command, args, options) {
  const result = await run(command, args, options);
  if (result.code !== 0) throw new Error(`${command} ${args.join(' ')}\nended with ${result.code}:\n${`${result.out}${result.err}`.trim().split('\n').slice(-25).join('\n')}`);
  return result;
}
