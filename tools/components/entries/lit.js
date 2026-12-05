// Sample components written against Lit's public API: shadow roots with adopted style sheets, slots,
// ::slotted, :host selectors, parts, delegatesFocus and ElementInternals.
import { LitElement, html, css } from 'lit';
import { repeat } from 'lit/directives/repeat.js';
import { classMap } from 'lit/directives/class-map.js';

class XCounter extends LitElement {
  static properties = { count: { type: Number } };
  static styles = css`
    :host { display: inline-block; font: 14px/1.4 sans-serif; --accent: rebeccapurple; }
    :host([disabled]) { opacity: 0.5; }
    button { padding: 4px 12px; border: 2px solid var(--accent); border-radius: 6px; background: white; color: var(--accent); cursor: pointer; }
    button:hover { background: #eee; }
    button:focus-visible { outline: 3px solid orange; }
    .count { font-weight: bold; margin-inline-start: 8px; }
  `;
  constructor() { super(); this.count = 3; }
  render() { return html`<button part="button" @click=${() => this.count++}>Count<span class="count">${this.count}</span></button>`; }
}
customElements.define('x-counter', XCounter);

class XCard extends LitElement {
  static styles = css`
    :host { display: block; border: 1px solid #ccc; border-radius: 8px; padding: 12px; margin: 8px 0; background: #fafafa; }
    :host([elevated]) { box-shadow: 0 2px 8px rgba(0, 0, 0, 0.3); }
    ::slotted(h2) { margin: 0 0 8px; font-size: 18px; color: darkslateblue; }
    ::slotted(.note) { font-style: italic; }
    footer { border-top: 1px solid #ddd; margin-top: 8px; padding-top: 4px; font-size: 12px; }
    :host-context(.dark) { background: #222; }
  `;
  render() { return html`<header><slot name="title"></slot></header><div class="body"><slot>No content</slot></div><footer><slot name="footer">Default footer</slot></footer>`; }
}
customElements.define('x-card', XCard);

class XBadge extends LitElement {
  static properties = { tone: { reflect: true } };
  static styles = css`
    :host { display: inline-block; }
    span { padding: 0 8px; border-radius: 10px; background: var(--badge-bg, #def); color: #036; font-size: 12px; }
    :host([tone=warn]) span { background: #fe9; color: #630; }
  `;
  render() { return html`<span part="label"><slot></slot></span>`; }
}
customElements.define('x-badge', XBadge);

class XList extends LitElement {
  static properties = { items: { type: Array } };
  static styles = css`
    ul { list-style: none; margin: 0; padding: 0; }
    li { padding: 4px 0; display: flex; gap: 8px; align-items: center; }
    li.done span { text-decoration: line-through; color: gray; }
    x-badge::part(label) { text-transform: uppercase; letter-spacing: 1px; }
  `;
  constructor() { super(); this.items = [{ id: 1, text: 'Write', done: true }, { id: 2, text: 'Review', done: false }, { id: 3, text: 'Ship', done: false }]; }
  render() {
    return html`<ul role="list" aria-label="Tasks">${repeat(this.items, (i) => i.id, (i) => html`<li class=${classMap({ done: i.done })}><span>${i.text}</span><x-badge tone=${i.done ? 'ok' : 'warn'}>${i.done ? 'done' : 'todo'}</x-badge></li>`)}</ul>`;
  }
}
customElements.define('x-list', XList);

class XField extends LitElement {
  static shadowRootOptions = { ...LitElement.shadowRootOptions, delegatesFocus: true };
  static properties = { label: {}, hint: {}, value: {} };
  static styles = css`
    :host { display: block; margin: 8px 0; font-family: Georgia, serif; }
    label { display: block; font-weight: 600; }
    input { width: 220px; padding: 4px; border: 1px solid #888; }
    input:focus { border-color: blue; }
    .hint { color: #555; font-size: 12px; }
    :host(:focus-within) label { color: blue; }
  `;
  render() {
    return html`<label for="i">${this.label}</label><input id="i" .value=${this.value ?? ''} aria-describedby="h"><div class="hint" id="h">${this.hint}</div>`;
  }
}
customElements.define('x-field', XField);

class XToggle extends LitElement {
  static properties = { on: { type: Boolean, reflect: true } };
  static styles = css`
    :host { display: inline-flex; align-items: center; gap: 6px; cursor: pointer; }
    .track { width: 36px; height: 18px; border-radius: 9px; background: #bbb; position: relative; }
    :host([on]) .track { background: seagreen; }
    .thumb { position: absolute; top: 2px; left: 2px; width: 14px; height: 14px; border-radius: 50%; background: white; }
    :host([on]) .thumb { left: 20px; }
  `;
  constructor() { super(); this._internals = this.attachInternals(); this._internals.role = 'switch'; this.tabIndex = 0; }
  updated() { this._internals.ariaChecked = this.on ? 'true' : 'false'; }
  render() { return html`<div class="track"><div class="thumb"></div></div><slot></slot>`; }
}
customElements.define('x-toggle', XToggle);

class XTabs extends LitElement {
  static styles = css`
    .bar { display: flex; border-bottom: 2px solid #ddd; }
    ::slotted([slot=tab]) { padding: 6px 14px; cursor: pointer; }
    ::slotted([slot=tab][aria-selected=true]) { border-bottom: 2px solid blue; margin-bottom: -2px; font-weight: bold; }
    .panel { padding: 8px; }
  `;
  render() { return html`<div class="bar" role="tablist"><slot name="tab"></slot></div><div class="panel" role="tabpanel"><slot></slot></div>`; }
}
customElements.define('x-tabs', XTabs);
