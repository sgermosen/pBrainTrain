// A page small enough to open the sheets of the game without a browser: their words can be read and their buttons pressed.
const TOKEN = /:not\(([^)]+)\)|\[([\w-]+)\]|\.([\w-]+)|([a-z]+\d?)/g;
const fits = (el, selector) => selector.split(',').some((one) => [...one.trim().matchAll(TOKEN)].every(([, not, attribute, name, tag]) =>
  (not ? !fits(el, not) : attribute ? attribute in el.attributes : name ? el.classList.contains(name) : el.tag === tag)));

class El {
  constructor(tag) { Object.assign(this, { tag, attributes: {}, children: [], parentNode: null, heard: {}, style: { setProperty() {} }, scrollHeight: 0, clientHeight: 0, scrollTop: 0 }); }

  get className() { return this.attributes.class ?? ''; }

  set className(names) { this.attributes.class = names; }

  get classList() {
    const names = () => new Set(this.className.split(' ').filter(Boolean));
    const change = (name, on) => { const all = names(); if (on) all.add(name); else all.delete(name); this.className = [...all].join(' '); };
    return { contains: (name) => names().has(name), add: (name) => change(name, true), remove: (name) => change(name, false), toggle: (name, on = !names().has(name)) => change(name, on) };
  }

  get isConnected() { return this === document.body || Boolean(this.parentNode?.isConnected); }

  get disabled() { return 'disabled' in this.attributes; }

  get textContent() { return this.children.map((child) => child.textContent ?? child).join(''); }

  set textContent(text) { this.replaceChildren(text); }

  set innerHTML(art) { this.art = art; }

  setAttribute(name, value) { this.attributes[name] = String(value); }

  scrollIntoView() {}

  append(...items) {
    for (const item of items) {
      item.remove?.();
      if (item instanceof El) item.parentNode = this;
      this.children.push(item instanceof El ? item : String(item));
    }
  }

  replaceChildren(...items) { [...this.children].forEach((child) => child.remove?.()); this.children = []; this.append(...items); }

  remove() {
    if (this.parentNode) this.parentNode.children = this.parentNode.children.filter((child) => child !== this);
    this.parentNode = null;
  }

  replaceWith(other) {
    if (!this.parentNode) return;
    const { children } = this.parentNode;
    if (other instanceof El) other.parentNode = this.parentNode;
    children.splice(children.indexOf(this), 1, other);
    this.parentNode = null;
  }

  addEventListener(type, listener) { (this.heard[type] ??= []).push(listener); }

  querySelectorAll(selector) { return this.children.filter((child) => child instanceof El).flatMap((child) => [...(fits(child, selector) ? [child] : []), ...child.querySelectorAll(selector)]); }

  querySelector(selector) { return this.querySelectorAll(selector)[0] ?? null; }

  contains(el) { return el === this || Boolean(el?.parentNode && this.contains(el.parentNode)); }

  focus() { document.activeElement = this; }

  scrollIntoView() {}

  click() { return this.disabled ? null : Promise.all((this.heard.click ?? []).map((listener) => listener({ target: this, currentTarget: this }))); }
}

globalThis.window = { matchMedia: () => ({ matches: true }) };
globalThis.document = { body: new El('body'), activeElement: null, createElement: (tag) => new El(tag), getElementById: () => null, addEventListener() {}, removeEventListener() {}, contains: (el) => el.isConnected };

/** A place of the page where nothing has been opened yet. */
export function emptyRoot() {
  const root = new El('div');
  document.body.replaceChildren(root);
  return root;
}

/** What can be read in an element, block by block, and what is told to screen readers. */
export const wordsOf = (el) => [el.attributes['aria-label'], ...(el.children.some((child) => typeof child === 'string') ? [el.textContent] : el.children.flatMap(wordsOf))].filter(Boolean);
