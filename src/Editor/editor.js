'use strict';
// ForkCode Editor: textarea (girdi, seçim, undo, IME) + üstünde sanal render katmanı (renk, satır no, rehberler, caret).

const host = window.chrome && window.chrome.webview;
const post = m => { if (host) host.postMessage(m); };

const opts = {
  font: 'Cascadia Mono', size: 13.5, lineHeight: 1.55, tabSize: 4, insertSpaces: true,
  lineNumbers: true, currentLine: true, guides: true, brackets: true, autoClose: true,
  smooth: true, caretBlink: true, animations: true,
};

let LH = 21, CHW = 8;
const PADTOP = 8, PADL = 18;
const docs = new Map();
let active = null;
const root = document.getElementById('root');
const ctx = document.createElement('canvas').getContext('2d');
const PAIRS = { '(': ')', '[': ']', '{': '}', '"': '"', "'": "'", '`': '`' };
const esc = s => s.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');
const fontStack = () => `"${opts.font}", "Cascadia Mono", Consolas, "Courier New", monospace`;
const unit = () => opts.insertSpaces ? ' '.repeat(opts.tabSize) : '\t';

function mk(tag, cls, parent) {
  const el = document.createElement(tag);
  if (cls) el.className = cls;
  if (parent) parent.appendChild(el);
  return el;
}

function applyOptions() {
  LH = Math.max(12, Math.round(opts.size * opts.lineHeight));
  const s = document.documentElement.style;
  s.setProperty('--font', fontStack());
  s.setProperty('--size', opts.size + 'px');
  s.setProperty('--lh', LH + 'px');
  s.setProperty('--tab', opts.tabSize);
  s.setProperty('--pad', PADL + 'px');
  s.setProperty('--padTop', PADTOP + 'px');
  ctx.font = `${opts.size}px ${fontStack()}`;
  CHW = ctx.measureText('0'.repeat(40)).width / 40;
  document.body.classList.toggle('noblink', !opts.caretBlink);
  document.body.classList.toggle('smoothcaret', !!opts.animations);
  document.body.classList.toggle('noanim', !opts.animations);
  for (const d of docs.values()) { d.valid = Math.min(d.valid, d.valid); d.layout(); }
}

// Harf/rakam: fiziksel tuş (Türkçe Q'da ı/İ sorunu olmasın). Noktalama: gerçek karakter (klavye düzenine göre).
function keyName(e) {
  const c = e.code || '';
  if (c.startsWith('Key')) return c.slice(3);
  if (c.startsWith('Digit')) return c.slice(5);
  if (/^Numpad\d$/.test(c)) return c.slice(6);
  if (c === 'Space') return 'Space';
  if (c === 'NumpadAdd') return '+';
  if (c === 'NumpadSubtract') return '-';
  if (c === 'NumpadDivide') return '/';
  if (c === 'Backquote') return '`';
  if (e.key && e.key.length === 1) return e.key;
  return e.key;
}

function mods(e) {
  const ag = e.getModifierState && e.getModifierState('AltGraph');
  return { ctrl: e.ctrlKey && !ag, alt: e.altKey && !ag, shift: e.shiftKey };
}

function gesture(e) {
  const m = mods(e);
  return (m.ctrl ? 'Ctrl+' : '') + (m.shift ? 'Shift+' : '') + (m.alt ? 'Alt+' : '') + keyName(e);
}

/** Satır HTML'i: token rengi + dekorasyon (bul, parantez) aralıkları karakter bazında birleştirilir. */
function renderLine(text, spans, decos) {
  const n = text.length;
  if (!n) return '';
  if (n > 20000) return esc(text);
  const tok = new Array(n);
  if (spans) for (const [s, l, c] of spans) { const e = Math.min(n, s + l); for (let i = s; i < e; i++) tok[i] = c; }
  let dec = null;
  if (decos) {
    dec = new Array(n);
    for (const [s, e, c] of decos) for (let i = Math.max(0, s); i < Math.min(e, n); i++) dec[i] = dec[i] ? dec[i] + ' ' + c : c;
  }
  let out = '', i = 0;
  while (i < n) {
    const tc = tok[i], dc = dec ? dec[i] : undefined;
    let j = i + 1;
    while (j < n && tok[j] === tc && (!dec || dec[j] === dc)) j++;
    const cls = (tc ? 't' + tc : '') + (dc ? (tc ? ' ' : '') + dc : '');
    const s = esc(text.slice(i, j));
    out += cls ? `<span class="${cls}">${s}</span>` : s;
    i = j;
  }
  return out;
}

class Doc {
  constructor(id, path, text) {
    this.id = id;
    this.el = mk('div', 'ed');
    this.gutter = mk('div', 'gutter', this.el);
    this.gin = mk('div', 'gin', this.gutter);
    this.main = mk('div', 'main', this.el);
    this.bgl = mk('div', 'bg', this.main);
    this.curl = mk('div', 'curline', this.bgl);
    this.layer = mk('div', 'layer', this.main);
    this.linesEl = mk('div', '', this.layer);
    this.caret = mk('div', 'caret', this.layer);
    const ta = this.ta = mk('textarea', 'in', this.main);
    ta.spellcheck = false;
    ta.setAttribute('wrap', 'off');
    ta.setAttribute('autocomplete', 'off');
    ta.setAttribute('autocorrect', 'off');
    ta.setAttribute('autocapitalize', 'off');

    this.states = [0]; this.toks = []; this.valid = 0;
    this.k = ''; this.lastCursor = ''; this.typingTimer = 0;
    this.setPath(path);
    this.load(text);

    ta.addEventListener('input', () => this.onInput());
    ta.addEventListener('keydown', e => this.onKey(e));
    ta.addEventListener('focus', () => { post({ type: 'focus', id: this.id }); this.tick(true); });
    ta.addEventListener('blur', () => this.tick(true));
    ta.addEventListener('scroll', () => this.tick(false));
    ta.addEventListener('wheel', e => this.onWheel(e, false), { passive: false });
    this.gutter.addEventListener('wheel', e => this.onWheel(e, true), { passive: false });
    this.gutter.addEventListener('mousedown', e => this.onGutter(e));
    root.appendChild(this.el);
  }

  setPath(path) { this.path = path; this.lang = langFromPath(path); this.valid = 0; this.states = [0]; }

  load(text) {
    this.eol = text.indexOf('\r\n') >= 0 ? '\r\n' : '\n';
    text = text.replace(/\r\n?/g, '\n');
    this.ta.value = text;
    this.saved = text;
    this.dirty = false;
    this.setModel(text, 0);
  }

  setModel(v, from) {
    this.last = v;
    this.lines = v.split('\n');
    const st = this.starts = new Int32Array(this.lines.length);
    let o = 0;
    for (let i = 0; i < this.lines.length; i++) { st[i] = o; o += this.lines[i].length + 1; }
    this.valid = Math.min(this.valid, from);
  }

  posOf(off) {
    const st = this.starts;
    let lo = 0, hi = st.length - 1;
    while (lo < hi) { const mid = (lo + hi + 1) >> 1; if (st[mid] <= off) lo = mid; else hi = mid - 1; }
    return { line: lo, col: off - st[lo] };
  }

  text() { const v = this.ta.value; return this.eol === '\r\n' ? v.replace(/\n/g, '\r\n') : v; }

  ensure(upTo) {
    if (this.lang.kind === 'plain') return;
    for (let i = this.valid; i <= upTo; i++) {
      const line = this.lines[i];
      const r = tokenize(line.length > 5000 ? line.slice(0, 5000) : line, this.states[i] || 0, this.lang);
      this.toks[i] = r.spans;
      this.states[i + 1] = r.state;
    }
    if (upTo + 1 > this.valid) this.valid = upTo + 1;
  }

  // ---------------------------------------------------------------- olaylar
  onInput() {
    const v = this.ta.value;
    if (v === this.last) return;
    const a = this.last;
    const n = Math.min(a.length, v.length);
    let i = 0;
    while (i < n && a.charCodeAt(i) === v.charCodeAt(i)) i++;
    const line = this.posOf(i).line;
    const digits = String(this.lines.length).length;
    this.setModel(v, line);
    const d = v !== this.saved;
    if (d !== this.dirty) { this.dirty = d; post({ type: 'dirty', id: this.id, dirty: d }); }
    if (String(this.lines.length).length !== digits) this.layout();
    this.typing();
    if (F.open && F.doc === this) scheduleFind();
    this.tick(true);
  }

  typing() {
    this.caret.classList.add('typing');
    clearTimeout(this.typingTimer);
    this.typingTimer = setTimeout(() => this.caret.classList.remove('typing'), 520);
  }

  onWheel(e, gutter) {
    const ta = this.ta;
    if (e.ctrlKey) { e.preventDefault(); post({ type: 'zoom', delta: e.deltaY < 0 ? 1 : -1 }); return; }
    if (!opts.smooth || gutter) {
      e.preventDefault();
      const f = e.deltaMode === 1 ? LH : e.deltaMode === 2 ? ta.clientHeight : 1;
      if (e.shiftKey) ta.scrollLeft += e.deltaY * f;
      else if (gutter && opts.smooth) ta.scrollBy({ top: e.deltaY * f, behavior: 'smooth' });
      else { ta.scrollTop += e.deltaY * f; ta.scrollLeft += e.deltaX * f; }
    }
  }

  onGutter(e) {
    e.preventDefault();
    const r = this.gutter.getBoundingClientRect();
    const line = Math.max(0, Math.min(this.lines.length - 1, Math.floor((e.clientY - r.top + this.ta.scrollTop - PADTOP) / LH)));
    const a = this.starts[line];
    const b = line + 1 < this.lines.length ? this.starts[line + 1] : this.last.length;
    this.ta.focus({ preventScroll: true });
    this.ta.setSelectionRange(a, b);
    this.tick(true);
  }

  layout() {
    const digits = Math.max(2, String(this.lines.length).length);
    const gw = opts.lineNumbers ? Math.ceil(digits * CHW + 34) : 12;
    this.gutter.style.width = gw + 'px';
    this.main.style.left = gw + 'px';
    this.gutter.style.display = opts.lineNumbers ? '' : 'none';
    if (!opts.lineNumbers) this.main.style.left = '0px';
    this.ta.style.paddingBottom = Math.max(0, this.ta.clientHeight - LH * 3) + 'px';
    this.tick(true);
  }

  // Her karede (veya değişiklikte) sadece bir şey değiştiyse yeniden çiz.
  tick(force) {
    const t = this.ta;
    const k = t.scrollTop + '|' + t.scrollLeft + '|' + t.clientHeight + '|' + t.clientWidth + '|' + t.selectionStart + '|' + t.selectionEnd + '|' + (document.activeElement === t);
    if (!force && k === this.k) return;
    this.k = k;
    this.render();
    this.reportCursor(false);
  }

  reportCursor(forced) {
    const t = this.ta;
    const s = t.selectionStart, e = t.selectionEnd;
    const off = t.selectionDirection === 'backward' ? s : e;
    const p = this.posOf(off);
    const col = this.visCol(p.line, p.col) + 1;
    const key = p.line + ':' + col + ':' + (e - s) + ':' + this.lines.length;
    if (!forced && key === this.lastCursor) return;
    this.lastCursor = key;
    post({ type: 'cursor', id: this.id, line: p.line + 1, col, sel: e - s, lines: this.lines.length, lang: this.lang.name, eol: this.eol === '\r\n' ? 'CRLF' : 'LF' });
  }

  visCol(line, col) {
    const s = this.lines[line];
    let c = 0;
    for (let i = 0; i < col && i < s.length; i++) c += s[i] === '\t' ? opts.tabSize - c % opts.tabSize : 1;
    return c;
  }

  xOf(line, col) {
    const pre = this.lines[line].slice(0, col);
    let vis = '', c = 0;
    for (const ch of pre) {
      if (ch === '\t') { const n = opts.tabSize - c % opts.tabSize; vis += ' '.repeat(n); c += n; }
      else { vis += ch; c++; }
    }
    return /^[\x20-\x7e]*$/.test(vis) ? vis.length * CHW : ctx.measureText(vis).width;
  }

  indentOf(i) {
    const s = this.lines[i];
    let c = 0;
    for (let j = 0; j < s.length; j++) {
      const ch = s[j];
      if (ch === ' ') c++;
      else if (ch === '\t') c += opts.tabSize - c % opts.tabSize;
      else return c;
    }
    return -1;
  }

  level(i) {
    let c = this.indentOf(i);
    if (c < 0) {
      let up = 0, dn = 0;
      for (let j = i - 1; j >= 0 && j > i - 300; j--) { const x = this.indentOf(j); if (x >= 0) { up = x; break; } }
      for (let j = i + 1; j < this.lines.length && j < i + 300; j++) { const x = this.indentOf(j); if (x >= 0) { dn = x; break; } }
      c = Math.max(up, dn);
    }
    return Math.floor(c / opts.tabSize);
  }

  activeGuide(cl) {
    const N = this.lines.length, T = opts.tabSize;
    const lc = this.level(cl);
    let k = lc - 1, start = cl;
    let nx = cl + 1;
    while (nx < N && nx < cl + 300 && this.indentOf(nx) < 0) nx++;
    if (nx < N && this.indentOf(cl) >= 0 && this.indentOf(nx) >= 0 && Math.floor(this.indentOf(nx) / T) > lc) { k = lc; start = nx; }
    if (k < 0) return null;
    const thr = (k + 1) * T;
    const inBlock = j => { const x = this.indentOf(j); return x < 0 || x >= thr; };
    let from = start, to = start;
    while (from - 1 >= 0 && start - from < 3000 && inBlock(from - 1)) from--;
    while (to + 1 < N && to - start < 3000 && inBlock(to + 1)) to++;
    while (from < to && this.indentOf(from) < 0) from++;
    while (to > from && this.indentOf(to) < 0) to--;
    return { k, from, to };
  }

  matchBracket(off) {
    const v = this.last, O = '([{', C = ')]}';
    let p = -1;
    if (off > 0 && (O + C).includes(v[off - 1])) p = off - 1;
    else if (off < v.length && (O + C).includes(v[off])) p = off;
    if (p < 0) return null;
    const ch = v[p];
    const oi = O.indexOf(ch);
    let d = 0;
    if (oi >= 0) {
      const cl = C[oi];
      for (let i = p; i < v.length && i < p + 200000; i++) {
        const x = v[i];
        if (x === ch) d++; else if (x === cl && --d === 0) return [p, i];
      }
    } else {
      const op = O[C.indexOf(ch)];
      for (let i = p; i >= 0 && i > p - 200000; i--) {
        const x = v[i];
        if (x === ch) d++; else if (x === op && --d === 0) return [i, p];
      }
    }
    return null;
  }

  render() {
    const t = this.ta;
    const st = t.scrollTop, sl = t.scrollLeft, h = t.clientHeight;
    const N = this.lines.length;
    const first = Math.max(0, Math.floor((st - PADTOP) / LH) - 1);
    const last = Math.min(N - 1, Math.ceil((st + h - PADTOP) / LH) + 1);
    this.ensure(last);

    const s = t.selectionStart, e = t.selectionEnd;
    const caretOff = t.selectionDirection === 'backward' ? s : e;
    const cp = this.posOf(caretOff);
    const focused = document.activeElement === t;

    const decos = new Map();
    const addD = (line, a, b, c) => { let l = decos.get(line); if (!l) decos.set(line, l = []); l.push([a, b, c]); };

    if (F.open && F.doc === this && F.matches.length) {
      const lo = this.starts[first], hi = last + 1 < N ? this.starts[last + 1] : this.last.length + 1;
      let a = 0, b = F.matches.length;
      while (a < b) { const m = (a + b) >> 1; if (F.matches[m][1] < lo) a = m + 1; else b = m; }
      for (let i = a; i < F.matches.length && F.matches[i][0] < hi; i++) {
        const [ms, me] = F.matches[i];
        const cls = i === F.cur ? 'fc' : 'fm';
        const p0 = this.posOf(ms), p1 = this.posOf(me);
        for (let L = p0.line; L <= p1.line; L++) {
          const ls = this.starts[L];
          addD(L, Math.max(ms, ls) - ls, Math.min(me, ls + this.lines[L].length) - ls, cls);
        }
      }
    }
    if (opts.brackets && s === e && focused) {
      const m = this.matchBracket(caretOff);
      if (m) for (const p of m) { const q = this.posOf(p); addD(q.line, q.col, q.col + 1, 'bm'); }
    }

    const act = opts.guides ? this.activeGuide(cp.line) : null;
    const gw = opts.tabSize * CHW;
    let html = '';
    for (let i = first; i <= last; i++) {
      let g = '';
      if (opts.guides) {
        const lv = this.level(i);
        for (let k = 0; k < lv; k++) {
          const a = act && act.k === k && i >= act.from && i <= act.to;
          g += `<i class="g${a ? ' a' : ''}" style="left:${(PADL + k * gw).toFixed(1)}px"></i>`;
        }
      }
      html += `<div class="line" style="top:${PADTOP + i * LH}px">${g}${renderLine(this.lines[i], this.toks[i], decos.get(i))}</div>`;
    }
    this.linesEl.innerHTML = html;

    if (opts.lineNumbers) {
      let gh = '';
      for (let i = first; i <= last; i++) gh += `<div class="ln${i === cp.line ? ' a' : ''}" style="top:${PADTOP + i * LH}px">${i + 1}</div>`;
      this.gin.innerHTML = gh;
      this.gin.style.transform = `translateY(${-st}px)`;
    }
    this.layer.style.transform = `translate(${-sl}px,${-st}px)`;
    this.bgl.style.transform = `translateY(${-st}px)`;
    this.curl.style.top = (PADTOP + cp.line * LH) + 'px';
    this.curl.classList.toggle('on', opts.currentLine && s === e);

    const x = PADL + this.xOf(cp.line, cp.col) - 1;
    const y = PADTOP + cp.line * LH;
    this.caret.style.transform = `translate(${x.toFixed(1)}px,${y}px)`;
    this.caret.classList.toggle('on', focused);
  }

  reveal(off, center) {
    const t = this.ta;
    const p = this.posOf(off);
    const y = PADTOP + p.line * LH;
    const behavior = opts.smooth && opts.animations ? 'smooth' : 'auto';
    if (center || y < t.scrollTop || y + LH > t.scrollTop + t.clientHeight) {
      const top = center ? y - t.clientHeight / 2 + LH / 2 : (y < t.scrollTop ? y - LH * 2 : y + LH * 3 - t.clientHeight);
      t.scrollTo({ top: Math.max(0, top), behavior });
    }
    const x = this.xOf(p.line, p.col);
    if (x < t.scrollLeft || x > t.scrollLeft + t.clientWidth - PADL - 60) t.scrollLeft = Math.max(0, x - t.clientWidth / 2);
  }

  // ---------------------------------------------------------------- düzenleme
  /** execCommand ile değiştir: native undo yığını korunur. */
  replace(s, e, text, a, b) {
    const t = this.ta;
    if (document.activeElement !== t) t.focus({ preventScroll: true });
    t.setSelectionRange(s, e);
    if (text === '') { if (s !== e) document.execCommand('delete'); }
    else document.execCommand('insertText', false, text);
    if (a !== undefined) t.setSelectionRange(a, b === undefined ? a : b);
    this.onInput();
    this.tick(true);
  }

  /** Tüm metni yenisiyle değiştir; sadece farklı orta kısmı yazar (undo + caret korunur). */
  applyText(nt) {
    const t = this.ta, v = t.value;
    if (nt === v) return;
    const m = Math.min(v.length, nt.length);
    let p = 0;
    while (p < m && v.charCodeAt(p) === nt.charCodeAt(p)) p++;
    let q = 0;
    while (q < m - p && v.charCodeAt(v.length - 1 - q) === nt.charCodeAt(nt.length - 1 - q)) q++;
    const s0 = t.selectionStart, s1 = t.selectionEnd, st = t.scrollTop, sl = t.scrollLeft;
    const delta = nt.length - v.length;
    const map = o => o <= p ? o : (o >= v.length - q ? o + delta : Math.min(o, nt.length - q));
    if (this === active) this.replace(p, v.length - q, nt.slice(p, nt.length - q));
    else t.value = nt;
    t.setSelectionRange(map(s0), map(s1));
    t.scrollTop = st; t.scrollLeft = sl;
    this.onInput();
  }

  block() {
    const t = this.ta, v = t.value;
    const s = t.selectionStart;
    let e = t.selectionEnd;
    const ls = v.lastIndexOf('\n', s - 1) + 1;
    if (e > s && v[e - 1] === '\n') e--;
    let le = v.indexOf('\n', e);
    if (le < 0) le = v.length;
    return { ls, le, text: v.slice(ls, le), s, e: t.selectionEnd };
  }

  insertTab() {
    const t = this.ta, s = t.selectionStart;
    const p = this.posOf(s);
    if (opts.insertSpaces) {
      const col = this.visCol(p.line, p.col);
      const n = opts.tabSize - col % opts.tabSize;
      this.replace(s, t.selectionEnd, ' '.repeat(n), s + n);
    } else this.replace(s, t.selectionEnd, '\t', s + 1);
  }

  indent() {
    const b = this.block(), U = unit();
    const lines = b.text.split('\n');
    let first = lines[0].trim() ? U.length : 0, total = 0;
    const out = lines.map(l => { if (!l.trim()) return l; total += U.length; return U + l; });
    this.replace(b.ls, b.le, out.join('\n'), b.s + first, b.e + total);
  }

  outdent() {
    const b = this.block(), T = opts.tabSize;
    const lines = b.text.split('\n');
    const removed = [];
    const out = lines.map(l => {
      let r = 0;
      if (l[0] === '\t') r = 1;
      else while (r < T && l[r] === ' ') r++;
      removed.push(r);
      return l.slice(r);
    });
    const total = removed.reduce((a, c) => a + c, 0);
    if (!total) return;
    const a = Math.max(b.ls, b.s - removed[0]);
    this.replace(b.ls, b.le, out.join('\n'), a, Math.max(a, b.e - total));
  }

  newline() {
    const t = this.ta, v = t.value, s = t.selectionStart, e = t.selectionEnd;
    const ls = v.lastIndexOf('\n', s - 1) + 1;
    const before = v.slice(ls, s);
    const indent = /^[ \t]*/.exec(before)[0];
    const prev = before.trimEnd().slice(-1);
    const next = v[e] || '';
    const kind = this.lang.kind, U = unit();
    let extra = '';
    if (prev && '{[('.includes(prev)) extra = U;
    else if (kind === 'python' && prev === ':') extra = U;
    else if (kind === 'markup') {
      const lt = before.lastIndexOf('<');
      const tag = lt >= 0 ? before.slice(lt) : '';
      if (/^<[A-Za-z][\w:.-]*(\s[^<>]*)?>\s*$/.test(tag) && !/\/>\s*$/.test(tag)) extra = U;
    }
    const between = extra && ((PAIRS[prev] && PAIRS[prev] === next) || (kind === 'markup' && v.startsWith('</', e)));
    if (between) this.replace(s, e, '\n' + indent + extra + '\n' + indent, s + 1 + indent.length + extra.length);
    else this.replace(s, e, '\n' + indent + extra, s + 1 + indent.length + extra.length);
    this.reveal(this.ta.selectionStart, false);
  }

  toggleComment() {
    const L = this.lang, b = this.block();
    const lines = b.text.split('\n');
    let nt;
    if (L.lc) {
      const tok = L.lc;
      const nonEmpty = lines.filter(l => l.trim());
      if (!nonEmpty.length) return;
      const all = nonEmpty.every(l => l.trimStart().startsWith(tok));
      if (all) {
        nt = lines.map(l => {
          const i = l.indexOf(tok);
          if (i < 0) return l;
          let r = l.slice(0, i) + l.slice(i + tok.length);
          if (r[i] === ' ') r = r.slice(0, i) + r.slice(i + 1);
          return r;
        }).join('\n');
      } else {
        const minInd = Math.min(...nonEmpty.map(l => /^[ \t]*/.exec(l)[0].length));
        nt = lines.map(l => l.trim() ? l.slice(0, minInd) + tok + ' ' + l.slice(minInd) : l).join('\n');
      }
    } else if (L.block) {
      const [o, c] = L.block;
      const inner = b.text, tr = inner.trim();
      if (tr.startsWith(o) && tr.endsWith(c)) {
        const i = inner.indexOf(o);
        let r = inner.slice(0, i) + inner.slice(i + o.length).replace(/^ /, '');
        const j = r.lastIndexOf(c);
        r = r.slice(0, j).replace(/ $/, '') + r.slice(j + c.length);
        nt = r;
      } else {
        const ind = /^[ \t]*/.exec(inner)[0];
        nt = ind + o + ' ' + inner.slice(ind.length) + ' ' + c;
      }
    } else return;
    if (b.s === b.e) {
      const firstOld = lines[0].length, firstNew = nt.split('\n')[0].length;
      const c = Math.max(b.ls, Math.min(b.ls + firstNew, b.s + firstNew - firstOld));
      this.replace(b.ls, b.le, nt, c);
    } else this.replace(b.ls, b.le, nt, b.ls, b.ls + nt.length);
  }

  moveLines(dir) {
    const v = this.ta.value, b = this.block();
    if (dir < 0) {
      if (b.ls === 0) return;
      const pls = v.lastIndexOf('\n', b.ls - 2) + 1;
      const prev = v.slice(pls, b.ls - 1);
      this.replace(pls, b.le, b.text + '\n' + prev, b.s - prev.length - 1, b.e - prev.length - 1);
    } else {
      if (b.le >= v.length) return;
      let nle = v.indexOf('\n', b.le + 1);
      if (nle < 0) nle = v.length;
      const next = v.slice(b.le + 1, nle);
      this.replace(b.ls, nle, next + '\n' + b.text, b.s + next.length + 1, b.e + next.length + 1);
    }
    this.reveal(this.ta.selectionStart, false);
  }

  copyLines(dir) {
    const b = this.block();
    if (dir > 0) this.replace(b.le, b.le, '\n' + b.text, b.s + b.text.length + 1, b.e + b.text.length + 1);
    else this.replace(b.ls, b.ls, b.text + '\n', b.s, b.e);
    this.reveal(this.ta.selectionStart, false);
  }

  deleteLines() {
    const v = this.ta.value, b = this.block();
    if (b.le < v.length) this.replace(b.ls, b.le + 1, '', b.ls);
    else { const a = Math.max(0, b.ls - 1); this.replace(a, b.le, '', a === 0 ? 0 : v.lastIndexOf('\n', a - 1) + 1); }
  }

  insertLine(dir) {
    const b = this.block();
    const indent = /^[ \t]*/.exec(b.text)[0];
    if (dir > 0) this.replace(b.le, b.le, '\n' + indent, b.le + 1 + indent.length);
    else this.replace(b.ls, b.ls, indent + '\n', b.ls + indent.length);
  }

  onKey(e) {
    const { ctrl, alt, shift } = mods(e);
    const k = keyName(e);
    const t = this.ta, v = t.value, s = t.selectionStart, en = t.selectionEnd;
    const stop = () => e.preventDefault();

    if (ctrl && !alt && !shift && k === 'F') { stop(); openFind(false); return; }
    if (ctrl && !alt && !shift && k === 'H') { stop(); openFind(true); return; }
    if (k === 'F3') { stop(); if (!F.q) openFind(false); else findStep(shift ? -1 : 1, true); return; }
    if (k === 'Escape' && F.open) { stop(); closeFind(); return; }
    // Ctrl+/ (Türkçe Q'da / = Shift+7, o yüzden Shift'e bakmıyoruz) ya da fiziksel US / tuşu
    if (ctrl && !alt && (k === '/' || e.code === 'Slash' || e.code === 'NumpadDivide')) { stop(); this.toggleComment(); return; }
    if (k === 'Tab' && !ctrl && !alt) {
      stop();
      if (shift) this.outdent();
      else if (v.slice(s, en).includes('\n')) this.indent();
      else this.insertTab();
      return;
    }
    if ((k === 'Enter' || k === 'NumpadEnter') && !ctrl && !alt) { stop(); this.newline(); return; }
    if ((k === 'Enter' || k === 'NumpadEnter') && ctrl && !alt) { stop(); this.insertLine(shift ? -1 : 1); return; }
    if (alt && !ctrl && (k === 'ArrowUp' || k === 'ArrowDown')) {
      stop();
      if (shift) this.copyLines(k === 'ArrowDown' ? 1 : -1); else this.moveLines(k === 'ArrowDown' ? 1 : -1);
      return;
    }
    if (ctrl && shift && !alt && k === 'K') { stop(); this.deleteLines(); return; }
    if (ctrl && !alt && (k === '=' || k === '+' || e.key === '+')) { stop(); post({ type: 'zoom', delta: 1 }); return; }
    if (ctrl && !alt && k === '-') { stop(); post({ type: 'zoom', delta: -1 }); return; }
    if (ctrl && !alt && !shift && k === '0' && e.code !== 'Numpad0') { stop(); post({ type: 'zoom', delta: 0 }); return; }

    if (k === 'Backspace' && !ctrl && !alt && s === en && s > 0) {
      const a = v[s - 1], b = v[s];
      if (opts.autoClose && PAIRS[a] && PAIRS[a] === b) { stop(); this.replace(s - 1, s + 1, '', s - 1); return; }
      if (opts.insertSpaces && a === ' ') {
        const ls = v.lastIndexOf('\n', s - 1) + 1;
        const before = v.slice(ls, s);
        if (/^ +$/.test(before)) {
          const n = ((before.length - 1) % opts.tabSize) + 1;
          stop(); this.replace(s - n, s, '', s - n); return;
        }
      }
    }

    if (!ctrl && !alt && e.key.length === 1) {
      const ch = e.key;
      const prose = this.lang.kind === 'plain' || this.lang.kind === 'md';
      // satır başında kapanış parantezi: bir seviye geri al
      if ('}])'.includes(ch) && s === en && v[s] !== ch) {
        const ls = v.lastIndexOf('\n', s - 1) + 1;
        const before = v.slice(ls, s);
        if (before.length && /^[ \t]+$/.test(before)) {
          let r = before;
          if (r.endsWith('\t')) r = r.slice(0, -1);
          else r = r.slice(0, Math.max(0, r.length - (((r.length - 1) % opts.tabSize) + 1)));
          stop(); this.replace(ls, s, r + ch, ls + r.length + 1); return;
        }
      }
      if (opts.autoClose) {
        const quote = ch === '"' || ch === "'" || ch === '`';
        if (s !== en && PAIRS[ch] && !(quote && prose)) {
          stop();
          this.replace(s, en, ch + v.slice(s, en) + PAIRS[ch], s + 1, en + 1);
          return;
        }
        if (s === en) {
          const next = v[s] || '', prev = v[s - 1] || '';
          if (')]}"\'`'.includes(ch) && next === ch) { stop(); t.setSelectionRange(s + 1, s + 1); this.typing(); this.tick(true); return; }
          if (PAIRS[ch] && !(quote && (prose || /[\p{L}\p{N}_]/u.test(prev) || prev === ch))) {
            if (!next || /[\s)\]};,:>]/.test(next)) { stop(); this.replace(s, s, ch + PAIRS[ch], s + 1); return; }
          }
        }
      }
    }
  }
}

// ------------------------------------------------------------------ bul / değiştir
const $ = id => document.getElementById(id);
const F = { open: false, q: '', cs: false, word: false, re: false, matches: [], cur: -1, doc: null, timer: 0 };
const findEl = $('find'), fq = $('fq'), fr = $('fr'), fCount = $('fCount');

function buildRe(global) {
  if (!F.q) return null;
  let src = F.re ? F.q : F.q.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
  if (F.word) src = '\\b(?:' + src + ')\\b';
  try { return new RegExp(src, (global ? 'g' : '') + (F.cs ? '' : 'i') + 'm'); } catch { return undefined; }
}

function setCount() {
  fCount.classList.remove('none');
  if (!F.q) fCount.textContent = '';
  else if (F.bad) { fCount.textContent = T('Geçersiz regex'); fCount.classList.add('none'); }
  else if (!F.matches.length) { fCount.textContent = T('Sonuç yok'); fCount.classList.add('none'); }
  else fCount.textContent = `${F.cur + 1} / ${F.matches.length}${F.matches.length >= 20000 ? '+' : ''}`;
}

function computeFind(select) {
  const d = active;
  F.doc = d; F.matches = []; F.cur = -1; F.bad = false;
  if (!d) return;
  const re = buildRe(true);
  if (re === undefined) F.bad = true;
  else if (re) {
    const v = d.last;
    let m;
    while ((m = re.exec(v)) && F.matches.length < 20000) {
      if (m[0].length === 0) { re.lastIndex++; continue; }
      F.matches.push([m.index, m.index + m[0].length]);
    }
    if (F.matches.length) {
      const caret = d.ta.selectionStart;
      F.cur = F.matches.findIndex(x => x[0] >= caret);
      if (F.cur < 0) F.cur = 0;
      if (select) selectMatch(false);
    }
  }
  setCount();
  d.tick(true);
}

function scheduleFind() { clearTimeout(F.timer); F.timer = setTimeout(() => computeFind(false), 120); }

function selectMatch(center) {
  const d = F.doc;
  if (!d || F.cur < 0) return;
  const [a, b] = F.matches[F.cur];
  d.ta.setSelectionRange(a, b);
  d.reveal(a, center);
  setCount();
  d.tick(true);
}

function findStep(dir, focusEditor) {
  if (!F.matches.length) { computeFind(false); if (!F.matches.length) return; }
  F.cur = (F.cur + dir + F.matches.length) % F.matches.length;
  selectMatch(true);
  if (focusEditor && !F.open) F.doc.ta.focus();
}

function openFind(replace) {
  const d = active;
  if (!d) return;
  const sel = d.ta.value.slice(d.ta.selectionStart, d.ta.selectionEnd);
  if (sel && !sel.includes('\n') && sel.length < 200) { fq.value = sel; F.q = sel; }
  F.open = true;
  findEl.classList.add('open');
  findEl.classList.toggle('replace', !!replace);
  (replace && F.q ? fr : fq).focus();
  fq.select();
  computeFind(false);
}

function closeFind() {
  F.open = false;
  findEl.classList.remove('open');
  F.matches = [];
  if (active) { active.ta.focus(); active.tick(true); }
}

function replaceOne() {
  const d = F.doc;
  if (!d || F.cur < 0) return;
  const [a, b] = F.matches[F.cur];
  const found = d.ta.value.slice(a, b);
  const rep = F.re ? found.replace(buildRe(false), fr.value) : fr.value;
  d.replace(a, b, rep, a + rep.length);
  computeFind(false);
  if (F.matches.length) { F.cur = Math.max(0, F.matches.findIndex(x => x[0] >= a + rep.length)); selectMatch(true); }
  fr.focus();
}

function replaceAll() {
  const d = F.doc;
  const re = buildRe(true);
  if (!d || !re) return;
  const rep = fr.value;
  const nt = d.ta.value.replace(re, F.re ? rep : () => rep);
  d.applyText(nt);
  computeFind(false);
  fr.focus();
}

fq.addEventListener('input', () => { F.q = fq.value; computeFind(true); });
fq.addEventListener('keydown', e => {
  const { ctrl, alt, shift } = mods(e);
  const k = keyName(e);
  if (k === 'Enter') { e.preventDefault(); findStep(shift ? -1 : 1); }
  else if (k === 'Escape') { e.preventDefault(); closeFind(); }
  else if (ctrl && k === 'H') { e.preventDefault(); findEl.classList.toggle('replace'); }
  else if (ctrl && k === 'F') { e.preventDefault(); fq.select(); }
  else if (alt && k === 'C') { e.preventDefault(); toggleOpt('cs', 'fCase'); }
  else if (alt && k === 'W') { e.preventDefault(); toggleOpt('word', 'fWord'); }
  else if (alt && k === 'R') { e.preventDefault(); toggleOpt('re', 'fRe'); }
});
fr.addEventListener('keydown', e => {
  const { ctrl, alt } = mods(e);
  const k = keyName(e);
  if (k === 'Enter' && ctrl && alt) { e.preventDefault(); replaceAll(); }
  else if (k === 'Enter') { e.preventDefault(); replaceOne(); }
  else if (k === 'Escape') { e.preventDefault(); closeFind(); }
});

function toggleOpt(key, btn) { F[key] = !F[key]; $(btn).classList.toggle('on', F[key]); computeFind(true); fq.focus(); }
$('fCase').onclick = () => toggleOpt('cs', 'fCase');
$('fWord').onclick = () => toggleOpt('word', 'fWord');
$('fRe').onclick = () => toggleOpt('re', 'fRe');
$('fNext').onclick = () => findStep(1);
$('fPrev').onclick = () => findStep(-1);
$('fClose').onclick = () => closeFind();
$('fToggle').onclick = () => { findEl.classList.toggle('replace'); };
$('fRep').onclick = () => replaceOne();
$('fRepAll').onclick = () => replaceAll();

// ------------------------------------------------------------------ global kısayollar → uygulamaya ilet
const NATIVE = new Set(['Ctrl+Z', 'Ctrl+Y', 'Ctrl+Shift+Z', 'Ctrl+X', 'Ctrl+C', 'Ctrl+V', 'Ctrl+A', 'Ctrl+Insert', 'Shift+Insert', 'Shift+Delete']);
document.addEventListener('keydown', e => {
  if (e.defaultPrevented) return;
  const { ctrl, alt } = mods(e);
  const k = keyName(e);
  const fkey = /^F\d{1,2}$/.test(k);
  if (!ctrl && !alt && !fkey) return;
  if (['Control', 'Shift', 'Alt', 'Meta', 'AltGraph'].includes(e.key)) return;
  const g = gesture(e);
  if (NATIVE.has(g)) return;
  if (ctrl && /^(Arrow|Home|End|Backspace|Delete)/.test(k)) return;
  if (!ctrl && alt && /^Arrow/.test(k)) return;
  e.preventDefault();
  post({ type: 'key', gesture: g });
}, false);

// Tarayıcı varsayılanlarını kapat
document.addEventListener('contextmenu', e => { if (e.target.tagName !== 'TEXTAREA' && e.target.tagName !== 'INPUT') e.preventDefault(); });
document.addEventListener('dragover', e => e.preventDefault());
document.addEventListener('drop', e => e.preventDefault());

window.addEventListener('resize', () => { if (active) active.layout(); });

function loop() {
  if (active) active.tick(false);
  requestAnimationFrame(loop);
}

// ------------------------------------------------------------------ C# köprüsü
window.fc = {
  open(id, path, text) {
    if (docs.has(id)) return;
    docs.set(id, new Doc(id, path, text));
  },
  show(id) {
    const d = docs.get(id);
    if (!d) return;
    if (active && active !== d) active.el.classList.remove('on');
    active = d;
    d.el.classList.add('on');
    d.layout();
    if (F.open) computeFind(false);
    d.reportCursor(true);
  },
  hideAll() { if (active) active.el.classList.remove('on'); active = null; },
  close(id) {
    const d = docs.get(id);
    if (!d) return;
    d.el.remove();
    docs.delete(id);
    if (active === d) active = null;
    if (F.doc === d) { F.doc = null; F.matches = []; }
  },
  rename(id, path) { const d = docs.get(id); if (d) { d.setPath(path); d.tick(true); d.reportCursor(true); } },
  /** Diskten gelen yeni içerik (agent düzenlemesi vb.). Undo ile geri alınabilir. */
  setText(id, text, markSaved) {
    const d = docs.get(id);
    if (!d) return;
    if (text.indexOf('\r\n') >= 0) d.eol = '\r\n';
    d.applyText(text.replace(/\r\n?/g, '\n'));
    if (markSaved) fc.markSaved(id);
  },
  getText(id) { const d = docs.get(id); return d ? d.text() : null; },
  isDirty(id) { const d = docs.get(id); return !!(d && d.dirty); },
  prepareSave(id, trim, finalNewline) {
    const d = docs.get(id);
    if (!d) return null;
    let t = d.ta.value;
    if (trim) t = t.replace(/[ \t]+$/gm, '');
    if (finalNewline && t.length && !t.endsWith('\n')) t += '\n';
    d.applyText(t);
    return d.text();
  },
  markSaved(id) {
    const d = docs.get(id);
    if (!d) return;
    d.saved = d.ta.value;
    if (d.dirty) { d.dirty = false; post({ type: 'dirty', id, dirty: false }); }
  },
  reveal(id, line, col, len) {
    const d = docs.get(id);
    if (!d) return;
    const L = Math.max(0, Math.min(d.lines.length - 1, line - 1));
    const off = Math.min(d.starts[L] + Math.max(0, col - 1), d.starts[L] + d.lines[L].length);
    d.ta.focus({ preventScroll: true });
    d.ta.setSelectionRange(off, Math.min(off + (len || 0), d.last.length));
    d.reveal(off, true);
    d.tick(true);
  },
  focus() { if (active) active.ta.focus({ preventScroll: true }); },
  find(replace) { openFind(!!replace); },
  context(id) {
    const d = docs.get(id);
    if (!d) return null;
    const t = d.ta;
    const p = d.posOf(t.selectionStart);
    return { line: p.line + 1, col: p.col + 1, selection: t.value.slice(t.selectionStart, t.selectionEnd).slice(0, 20000) };
  },
  setTheme(vars) {
    const s = document.documentElement.style;
    for (const k in vars) s.setProperty(k, vars[k]);
    document.documentElement.style.colorScheme = vars['--scheme'] || 'dark';
  },
  setOptions(o) { Object.assign(opts, o); applyOptions(); },
};

applyOptions();
requestAnimationFrame(loop);
post({ type: 'ready' });
