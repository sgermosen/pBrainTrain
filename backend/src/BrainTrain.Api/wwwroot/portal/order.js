/** After these answers there is nothing to credit. After any other, the order may have been charged. */
const FINAL = ['bad_order', 'unknown_product', 'wrong_user', 'user_not_found', 'amount_mismatch', 'paypal_not_completed',
  'duplicate_receipt', 'test_purchase'];

/** The order is still alive after these, but another try in a few seconds gets the same answer. */
const isForLater = e => e.status === 401 || e.code === 'paypal_pending';

/** Seconds before each new try. */
const WAITS = [2, 4, 8, 15, 30];

const PREFIX = 'bt.order.';

/**
 * The orders that a player approved at PayPal and the server has not settled yet. They outlive the page, so that the
 * way out of a failure is to send the same order again and never to pay for another. One entry each: two tabs cannot
 * lose each other's.
 */
export class ApprovedOrders {
  constructor(storage, userId, sleep = seconds => new Promise(done => setTimeout(done, seconds * 1000))) {
    Object.assign(this, { storage, prefix: `${PREFIX}${userId}.`, sleep });
  }

  /** Whether any player left one in this browser. */
  static any(storage) {
    return Object.keys(storage).some(key => key.startsWith(PREFIX));
  }

  keep(orderId) {
    this.storage.setItem(this.prefix + orderId, '');
  }

  next() {
    return Object.keys(this.storage).find(key => key.startsWith(this.prefix))?.slice(this.prefix.length);
  }

  /**
   * Sends the next order, several times if need be, and answers what was bought. If it throws and the order is still
   * the next one, the payment is not lost: it has to be sent again later.
   */
  async settle(capture) {
    const orderId = this.next();
    const forget = () => this.storage.removeItem(this.prefix + orderId);
    for (let attempt = 0; ; attempt++) {
      try {
        const bought = await capture(orderId);
        forget();
        return bought;
      } catch (e) {
        if (FINAL.includes(e.code)) forget();
        if (FINAL.includes(e.code) || isForLater(e) || attempt === WAITS.length) throw e;
      }
      await this.sleep(WAITS[attempt]);
    }
  }
}
