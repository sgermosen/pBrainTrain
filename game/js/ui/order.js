// What the order of a station still asks for.
import { FLAVORS } from '../art/sprites.js';

export const asks = (order, kind) => order.some((slot) => slot.kind === kind && !slot.full);

/** «2 de Música y 1 más», and whether it is a single thing. */
export function lack(order) {
  const open = {};
  for (const { kind, full } of order) if (!full) open[kind] = (open[kind] ?? 0) + 1;
  const { any = 0, gold = 0, chest = 0, ...topics } = open;
  const parts = Object.entries(topics).map(([topic, n]) => `${n} de ${FLAVORS[topic].name}`);
  if (chest) parts.push(`${chest} ${chest === 1 ? 'cofre' : 'cofres'}`);
  if (any) parts.push(parts.length ? `${any} más` : `${any} ${any === 1 ? 'vagón' : 'vagones'}`);
  if (gold) parts.push(gold > 1 ? `${gold} ${parts.length ? '' : 'vagones '}de oro` : parts.length ? 'uno de oro' : 'el vagón de oro');
  const last = parts.pop();
  return { text: parts.length ? `${parts.join(', ')} y ${last}` : last ?? '', one: any + gold + chest + Object.values(topics).reduce((a, b) => a + b, 0) === 1 };
}
