import assert from 'node:assert/strict';
import { test } from 'node:test';
import { ApprovedOrders } from '../../src/BrainTrain.Api/wwwroot/portal/order.js';

/** Like the storage of the browser: the entries are its own keys. */
const newStorage = () => Object.create({
  setItem(key, value) { this[key] = String(value); },
  removeItem(key) { delete this[key]; }
});

const answer = (status, code) => Object.assign(new Error(code), { status, code });
const bought = { coinsGranted: 300 };

/** A server that gives each answer once, and the page of a player with an order approved. */
function approved(...answers) {
  const [storage, sent, waited] = [newStorage(), [], []];
  const orders = new ApprovedOrders(storage, 7, async seconds => { waited.push(seconds); });
  orders.keep('ORDER-1');
  const capture = async orderId => {
    sent.push(orderId);
    const next = answers.shift();
    if (next instanceof Error) throw next;
    return next;
  };
  return { storage, orders, capture, sent, waited };
}

test('an order that is credited is forgotten', async () => {
  const { storage, orders, capture, sent } = approved(bought);
  assert.equal(orders.next(), 'ORDER-1');
  assert.equal(await orders.settle(capture), bought);
  assert.deepEqual(sent, ['ORDER-1']);
  assert.equal(orders.next(), undefined);
  assert.equal(ApprovedOrders.any(storage), false);
});

test('whatever fails on the way, the same order is sent again', async () => {
  const { orders, capture, sent, waited } = approved(new TypeError('Failed to fetch'),
    answer(502, 'paypal_unavailable'), answer(409, 'try_again'), answer(429), bought);
  assert.equal(await orders.settle(capture), bought);
  assert.deepEqual(sent, Array(5).fill('ORDER-1'));
  assert.deepEqual(waited, [2, 4, 8, 15]);
  assert.equal(orders.next(), undefined);
});

test('an order that cannot be settled now is still there for later', async () => {
  const { orders, capture, sent } = approved(...Array(6).fill(answer(502, 'paypal_unavailable')), bought);
  await assert.rejects(orders.settle(capture), { code: 'paypal_unavailable' });
  assert.equal(sent.length, 6);
  assert.equal(orders.next(), 'ORDER-1');

  assert.equal(await orders.settle(capture), bought);
  assert.equal(orders.next(), undefined);
});

for (const code of ['bad_order', 'unknown_product', 'wrong_user', 'user_not_found', 'amount_mismatch', 'paypal_not_completed',
  'duplicate_receipt', 'test_purchase'])
  test(`${code} ends the order`, async () => {
    const { orders, capture, sent } = approved(answer(402, code));
    await assert.rejects(orders.settle(capture), { code });
    assert.equal(sent.length, 1);
    assert.equal(orders.next(), undefined);
  });

test('a session that ended does not end the order', async () => {
  const { orders, capture, sent } = approved(answer(401));
  await assert.rejects(orders.settle(capture), { status: 401 });
  assert.equal(sent.length, 1);
  assert.equal(orders.next(), 'ORDER-1');
});

test('a payment that PayPal still holds waits for another day', async () => {
  const { orders, capture, sent } = approved(answer(409, 'paypal_pending'), bought);
  await assert.rejects(orders.settle(capture), { code: 'paypal_pending' });
  assert.equal(sent.length, 1);
  assert.equal(orders.next(), 'ORDER-1');

  assert.equal(await orders.settle(capture), bought);
  assert.equal(orders.next(), undefined);
});

test('each player only sees their own orders', () => {
  const { storage, orders } = approved();
  const other = new ApprovedOrders(storage, 70);
  assert.equal(other.next(), undefined);
  other.keep('ORDER-2');
  assert.equal(orders.next(), 'ORDER-1');
  assert.equal(other.next(), 'ORDER-2');
  assert.equal(ApprovedOrders.any(storage), true);
});
