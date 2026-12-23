'use strict';
// ForkCode syntax tokenizer. Satır bazlı; çok satırlı yapılar için durum döner.
// Token sınıfları: k=keyword c=control t=type f=function s=string n=number m=comment p=preproc u=punct g=tag a=attr v=variable

const ST = { N: 0, BC: 1, TD: 2, TS: 3, BT: 4, VB: 5, XC: 6, XT: 7, MF: 8 };

function W(s, ci) {
  const set = new Set();
  for (const w of s.split(/\s+/)) if (w) set.add(ci ? w.toLowerCase() : w);
  return set;
}

const CCTRL = 'if else switch case default for foreach while do break continue return throw try catch finally goto yield await';

const LANGS = {
  plain: { name: 'Düz metin', kind: 'plain' },
  csharp: {
    name: 'C#', kind: 'code', lc: '//', bs: '/*', be: '*/', hash: true, upperType: true, verbatim: true,
    kw: W('abstract as base bool byte char checked class const decimal delegate double enum event explicit extern fixed float implicit in int interface internal is lock long namespace new object operator out override params private protected public readonly ref sbyte sealed short sizeof stackalloc static string struct this typeof uint ulong unchecked unsafe ushort using virtual void volatile var async record init get set value partial where nameof dynamic global with required file scoped not and or let nint nuint'),
    ctl: W(CCTRL + ' when'), lit: W('true false null'),
  },
  cpp: {
    name: 'C/C++', kind: 'code', lc: '//', bs: '/*', be: '*/', hash: true, upperType: true,
    kw: W('auto bool char class const constexpr consteval constinit decltype delete double enum explicit export extern float friend inline int long mutable namespace new noexcept operator override final private protected public register short signed sizeof static static_assert static_cast dynamic_cast reinterpret_cast const_cast struct template this thread_local typedef typeid typename union unsigned using virtual void volatile wchar_t char8_t char16_t char32_t size_t int8_t int16_t int32_t int64_t uint8_t uint16_t uint32_t uint64_t uintptr_t intptr_t std concept requires alignas alignof'),
    ctl: W(CCTRL + ' co_await co_return co_yield'), lit: W('true false nullptr NULL'),
  },
  js: {
    name: 'JavaScript / TypeScript', kind: 'code', lc: '//', bs: '/*', be: '*/', upperType: true, backtick: true, deco: true,
    kw: W('class const debugger delete export extends function import in instanceof let new super this typeof var void with async static get set of interface type enum implements private public protected readonly as from declare namespace abstract keyof any number string boolean never unknown symbol bigint object satisfies infer is'),
    ctl: W(CCTRL), lit: W('true false null undefined NaN Infinity'),
  },
  java: {
    name: 'Java / Kotlin', kind: 'code', lc: '//', bs: '/*', be: '*/', upperType: true, deco: true,
    kw: W('abstract assert boolean byte char class const double enum extends final float implements import instanceof int interface long native new package private protected public short static strictfp super synchronized this throws transient void volatile var val fun object data sealed open override internal companion lateinit by in is out suspend inline'),
    ctl: W(CCTRL + ' when'), lit: W('true false null'),
  },
  go: {
    name: 'Go', kind: 'code', lc: '//', bs: '/*', be: '*/', backtick: true,
    kw: W('chan const defer func go import interface map package range select struct type var string int int8 int16 int32 int64 uint uint8 uint16 uint32 uint64 float32 float64 bool byte rune error any complex64 complex128 uintptr'),
    ctl: W('if else switch case default for break continue return goto fallthrough select'), lit: W('true false nil iota'),
  },
  rust: {
    name: 'Rust', kind: 'code', lc: '//', bs: '/*', be: '*/', upperType: true,
    kw: W('as async const crate dyn enum extern fn impl in let mod move mut pub ref self Self static struct super trait type unsafe use where i8 i16 i32 i64 i128 isize u8 u16 u32 u64 u128 usize f32 f64 bool char str'),
    ctl: W('if else match for while loop break continue return await'), lit: W('true false None Some Ok Err'),
  },
  php: {
    name: 'PHP', kind: 'code', lc: '//', bs: '/*', be: '*/', dollar: true, upperType: true,
    kw: W('abstract and array as class clone const declare echo enum extends final fn function global implements include include_once instanceof insteadof interface namespace new or print private protected public readonly require require_once static trait use var xor'),
    ctl: W(CCTRL + ' elseif endif endforeach endwhile match'), lit: W('true false null TRUE FALSE NULL'),
  },
  python: {
    name: 'Python', kind: 'python', lc: '#', upperType: true, deco: true,
    kw: W('and as async class def del from global import in is lambda nonlocal not or pass self cls print'),
    ctl: W('if elif else for while break continue return try except finally raise with yield await match case assert'),
    lit: W('True False None'),
  },
  config: { name: 'Yapılandırma', kind: 'python', lc: '#', kw: W(''), ctl: W(''), lit: W('true false null yes no on off') },
  shell: {
    name: 'PowerShell / Shell', kind: 'shell', lc: '#', bs: '<#', be: '#>', dollar: true, ci: true,
    kw: W('function param begin process end filter class enum using import export local echo set unset', true),
    ctl: W('if elseif else switch foreach for while do until break continue return throw try catch finally trap exit then fi esac done', true),
    lit: W('$true $false $null true false', true),
  },
  markup: { name: 'XML / HTML', kind: 'markup', block: ['<!--', '-->'] },
  css: { name: 'CSS', kind: 'css', bs: '/*', be: '*/', block: ['/*', '*/'] },
  json: { name: 'JSON', kind: 'json', lc: '//', lit: W('true false null') },
  md: { name: 'Markdown', kind: 'md', block: ['<!--', '-->'] },
};

function langFromPath(path) {
  const m = /\.[^.\\/]+$/.exec(path || '');
  const ext = m ? m[0].toLowerCase() : '';
  const name = (path || '').split(/[\\/]/).pop().toLowerCase();
  if (name === 'dockerfile' || name === 'makefile') return LANGS.config;
  switch (ext) {
    case '.cs': case '.csx': return LANGS.csharp;
    case '.c': case '.h': case '.cpp': case '.cc': case '.cxx': case '.hpp': case '.hh': case '.hxx': case '.ino': case '.m': case '.mm': case '.hlsl': case '.glsl': return LANGS.cpp;
    case '.js': case '.mjs': case '.cjs': case '.jsx': case '.ts': case '.tsx': case '.vue': case '.svelte': return LANGS.js;
    case '.java': case '.kt': case '.kts': case '.scala': case '.groovy': case '.gradle': case '.dart': case '.swift': return LANGS.java;
    case '.go': return LANGS.go;
    case '.rs': return LANGS.rust;
    case '.php': return LANGS.php;
    case '.py': case '.pyw': case '.pyi': case '.rb': return LANGS.python;
    case '.toml': case '.ini': case '.cfg': case '.yaml': case '.yml': case '.conf': case '.env': case '.gitignore': case '.editorconfig': case '.properties': return LANGS.config;
    case '.ps1': case '.psm1': case '.psd1': case '.sh': case '.bash': case '.zsh': case '.bat': case '.cmd': return LANGS.shell;
    case '.xml': case '.xaml': case '.axaml': case '.html': case '.htm': case '.svg': case '.csproj': case '.vbproj': case '.fsproj': case '.props': case '.targets': case '.config': case '.resx': case '.manifest': case '.plist': return LANGS.markup;
    case '.css': case '.scss': case '.sass': case '.less': return LANGS.css;
    case '.json': case '.jsonc': case '.json5': case '.lock': return LANGS.json;
    case '.md': case '.markdown': case '.mdx': return LANGS.md;
    default: return LANGS.plain;
  }
}

const isIdStart = c => /[\p{L}_]/u.test(c);
const isId = c => /[\p{L}\p{N}_]/u.test(c);
const isDigit = c => c >= '0' && c <= '9';
const isWs = c => c === ' ' || c === '\t';
const at = (s, i, t) => !!t && s.startsWith(t, i);
const OPS = '+-*/%=<>!&|^~?:';

function readUntil(line, i, end) {
  const idx = line.indexOf(end, i);
  return idx >= 0 ? [idx + end.length, true] : [line.length, false];
}

function isAllCaps(w) {
  let letter = false;
  for (const ch of w) {
    if (ch !== ch.toUpperCase()) return false;
    if (ch.toLowerCase() !== ch) letter = true;
  }
  return letter;
}

function scanVerbatim(line, i) {
  while (i < line.length) {
    if (line[i] === '"') {
      if (line[i + 1] === '"') { i += 2; continue; }
      return [i + 1, true];
    }
    i++;
  }
  return [line.length, false];
}

function looksGenericCall(line, lt) {
  let depth = 0;
  for (let k = lt; k < line.length && k < lt + 80; k++) {
    const c = line[k];
    if (c === '<') depth++;
    else if (c === '>') { depth--; if (depth === 0) return line[k + 1] === '('; }
    else if (!(isId(c) || ' ,.?[]'.includes(c))) return false;
  }
  return false;
}

/** @returns {{spans:Array<[number,number,string]>, state:number}} */
function tokenize(line, state, lang) {
  const o = [];
  let st = state;
  switch (lang.kind) {
    case 'plain': break;
    case 'markup': st = tokMarkup(line, state, o); break;
    case 'json': st = tokJson(line, o, lang); break;
    case 'md': st = tokMd(line, state, o); break;
    case 'css': st = tokCss(line, state, o); break;
    default: st = tokCode(line, state, lang, o); break;
  }
  return { spans: o, state: st };
}

function tokCode(line, state, lang, o) {
  let i = 0;
  const n = line.length;

  if (state !== ST.N) {
    let r;
    switch (state) {
      case ST.BC: r = readUntil(line, 0, lang.be || '*/'); break;
      case ST.TD: r = readUntil(line, 0, '"""'); break;
      case ST.TS: r = readUntil(line, 0, "'''"); break;
      case ST.BT: r = readUntil(line, 0, '`'); break;
      case ST.VB: r = scanVerbatim(line, 0); break;
      default: r = [0, true];
    }
    o.push([0, r[0], state === ST.BC ? 'm' : 's']);
    if (!r[1]) return state;
    i = r[0];
  }

  // Önişlemci satırı
  if (lang.hash) {
    let k = i;
    while (k < n && isWs(line[k])) k++;
    if (line[k] === '#') {
      let e = k + 1;
      while (e < n && /[A-Za-z]/.test(line[e])) e++;
      o.push([k, e - k, 'p']);
      i = e;
      const lt = line.indexOf('<', i);
      const gt = lt >= 0 ? line.indexOf('>', lt) : -1;
      if (lt >= 0 && gt > 0 && line.slice(i, lt).trim() === '') { o.push([lt, gt - lt + 1, 's']); i = gt + 1; }
    }
  }

  while (i < n) {
    const c = line[i];
    if (isWs(c)) { i++; continue; }

    if (lang.lc && at(line, i, lang.lc)) { o.push([i, n - i, 'm']); return ST.N; }
    if (lang.bs && at(line, i, lang.bs)) {
      const [e, f] = readUntil(line, i + lang.bs.length, lang.be);
      o.push([i, e - i, 'm']);
      if (!f) return ST.BC;
      i = e; continue;
    }

    if (lang.kind === 'python' && (at(line, i, '"""') || at(line, i, "'''"))) {
      const q = line.substr(i, 3);
      const [e, f] = readUntil(line, i + 3, q);
      o.push([i, e - i, 's']);
      if (!f) return q === '"""' ? ST.TD : ST.TS;
      i = e; continue;
    }
    if (lang.verbatim && (at(line, i, '@"') || at(line, i, '$@"') || at(line, i, '@$"'))) {
      const start = i;
      i += line[i] === '@' && line[i + 1] === '"' ? 2 : 3;
      const [e, f] = scanVerbatim(line, i);
      o.push([start, e - start, 's']);
      if (!f) return ST.VB;
      i = e; continue;
    }
    if (lang.backtick && c === '`') {
      const [e, f] = readUntil(line, i + 1, '`');
      o.push([i, e - i, 's']);
      if (!f) return ST.BT;
      i = e; continue;
    }
    if (c === '"' || c === "'" || (c === '$' && line[i + 1] === '"' && lang === LANGS.csharp)) {
      const start = i;
      if (c === '$') i++;
      const q = line[i];
      // Rust lifetime 'a / generic: tek harf + kapanmayan tırnak → string sayma
      if (q === "'" && lang === LANGS.rust && /^'[A-Za-z_]\w*(?!')/.test(line.slice(i)) && line[i + 2] !== "'") {
        let j = i + 1; while (j < n && isId(line[j])) j++;
        o.push([i, j - i, 't']); i = j; continue;
      }
      let j = i + 1;
      while (j < n && line[j] !== q) { if (line[j] === '\\' && lang.kind !== 'shell') j++; j++; }
      j = Math.min(n, j + 1);
      o.push([start, j - start, 's']);
      i = j; continue;
    }

    if (isDigit(c) || (c === '.' && isDigit(line[i + 1] || ''))) {
      let j = i + 1;
      while (j < n && /[\w.']/.test(line[j])) j++;
      o.push([i, j - i, 'n']);
      i = j; continue;
    }

    if (lang.dollar && c === '$' && i + 1 < n && (isIdStart(line[i + 1]) || line[i + 1] === '{')) {
      let j = i + 1;
      if (line[j] === '{') { j = line.indexOf('}', j); j = j < 0 ? n : j + 1; }
      else while (j < n && (isId(line[j]) || line[j] === ':')) j++;
      const word = line.slice(i, j);
      const lit = lang.lit.has(lang.ci ? word.toLowerCase() : word);
      o.push([i, j - i, lit ? 'n' : 'v']);
      i = j; continue;
    }

    if (lang.deco && c === '@' && i + 1 < n && isIdStart(line[i + 1])) {
      let j = i + 1;
      while (j < n && (isId(line[j]) || line[j] === '.')) j++;
      o.push([i, j - i, 'p']);
      i = j; continue;
    }

    if (lang.kind === 'shell' && c === '-' && /[A-Za-z]/.test(line[i + 1] || '') && (i === 0 || isWs(line[i - 1]))) {
      let j = i + 1;
      while (j < n && (isId(line[j]) || line[j] === '-')) j++;
      o.push([i, j - i, 'k']);
      i = j; continue;
    }

    if (isIdStart(c) || (c === '@' && lang.verbatim && isIdStart(line[i + 1] || ''))) {
      let j = i + 1;
      while (j < n && (isId(line[j]) || (lang.kind === 'shell' && line[j] === '-' && /[A-Za-z]/.test(line[j + 1] || '')))) j++;
      const word = line.slice(i, j);
      const key = lang.ci ? word.toLowerCase() : word;
      let t = '';
      if (lang.ctl.has(key)) t = 'c';
      else if (lang.kw.has(key)) t = 'k';
      else if (lang.lit.has(key)) t = 'n';
      else {
        let k = j;
        while (k < n && line[k] === ' ') k++;
        const call = line[k] === '(' || (line[k] === '<' && lang.upperType && looksGenericCall(line, k));
        if (lang.kind === 'shell' && word.includes('-')) t = 'f';
        else if (call) t = 'f';
        else if (line[i - 1] === '.') t = '';
        else if (lang.upperType && word.length > 1 && /\p{Lu}/u.test(word[0]) && !isAllCaps(word)) t = 't';
        else if (word.length > 1 && isAllCaps(word)) t = 'n';
        else {
          // tanım sonrası isim: class Foo, def bar, fn baz
          const prev = line.slice(0, i).trimEnd();
          if (/\b(class|struct|interface|enum|record|trait|type|impl)$/.test(prev)) t = 't';
          else if (/\b(def|fn|func|function)$/.test(prev)) t = 'f';
        }
      }
      if (t) o.push([i, j - i, t]);
      i = j; continue;
    }

    if (OPS.includes(c)) {
      let j = i + 1;
      while (j < n && OPS.includes(line[j]) && !(lang.lc && at(line, j, lang.lc))) j++;
      o.push([i, j - i, 'u']);
      i = j; continue;
    }
    i++;
  }
  return ST.N;
}

function tokMarkup(line, state, o) {
  let i = 0;
  const n = line.length;
  while (i < n) {
    if (state === ST.XC) {
      const [e, f] = readUntil(line, i, '-->');
      o.push([i, e - i, 'm']);
      if (!f) return ST.XC;
      i = e; state = ST.N; continue;
    }
    if (state === ST.XT) {
      const c = line[i];
      if (isWs(c)) { i++; continue; }
      if (c === '>' || at(line, i, '/>') || at(line, i, '?>')) {
        const len = c === '>' ? 1 : 2;
        o.push([i, len, 'u']); i += len; state = ST.N; continue;
      }
      if (c === '"' || c === "'") {
        let e = line.indexOf(c, i + 1); e = e < 0 ? n : e + 1;
        o.push([i, e - i, 's']); i = e; continue;
      }
      if (c === '=') { o.push([i, 1, 'u']); i++; continue; }
      let j = i;
      while (j < n && !isWs(line[j]) && !'=>/'.includes(line[j])) j++;
      if (j === i) j++;
      o.push([i, j - i, 'a']); i = j; continue;
    }
    if (at(line, i, '<!--')) {
      const [e, f] = readUntil(line, i + 4, '-->');
      o.push([i, e - i, 'm']);
      if (!f) return ST.XC;
      i = e; continue;
    }
    if (line[i] === '<' && i + 1 < n && (/[A-Za-z]/.test(line[i + 1]) || '/?!'.includes(line[i + 1]))) {
      let j = i + 1;
      if ('/?!'.includes(line[j])) j++;
      o.push([i, j - i, 'u']);
      let k = j;
      while (k < n && (isId(line[k]) || ':.-'.includes(line[k]))) k++;
      o.push([j, k - j, 'g']);
      i = k; state = ST.XT; continue;
    }
    if (line[i] === '&') {
      const e = line.indexOf(';', i);
      if (e > i && e - i < 10) { o.push([i, e - i + 1, 'n']); i = e + 1; continue; }
    }
    if (line[i] === '{' && line.indexOf('}', i) > i) {
      // XAML markup extension: {Binding ...}
      const e = line.indexOf('}', i) + 1;
      o.push([i, e - i, 'f']); i = e; continue;
    }
    i++;
  }
  return state;
}

function tokJson(line, o, lang) {
  let i = 0;
  const n = line.length;
  while (i < n) {
    const c = line[i];
    if (c === '/' && line[i + 1] === '/') { o.push([i, n - i, 'm']); break; }
    if (c === '"') {
      let j = i + 1;
      while (j < n && line[j] !== '"') { if (line[j] === '\\') j++; j++; }
      j = Math.min(n, j + 1);
      let k = j;
      while (k < n && line[k] === ' ') k++;
      o.push([i, j - i, line[k] === ':' ? 'a' : 's']);
      i = j; continue;
    }
    if (isDigit(c) || c === '-') {
      let j = i + 1;
      while (j < n && /[\d.eE+-]/.test(line[j])) j++;
      o.push([i, j - i, 'n']); i = j; continue;
    }
    if (/[A-Za-z]/.test(c)) {
      let j = i;
      while (j < n && /[A-Za-z]/.test(line[j])) j++;
      if (lang.lit.has(line.slice(i, j))) o.push([i, j - i, 'k']);
      i = j; continue;
    }
    if ('{}[]:,'.includes(c)) o.push([i, 1, 'u']);
    i++;
  }
  return ST.N;
}

function tokCss(line, state, o) {
  let i = 0;
  const n = line.length;
  if (state === ST.BC) {
    const [e, f] = readUntil(line, 0, '*/');
    o.push([0, e, 'm']);
    if (!f) return ST.BC;
    i = e;
  }
  const tail = line.trimEnd();
  const selectorLine = tail.endsWith('{') || tail.endsWith(',');
  while (i < n) {
    const c = line[i];
    if (at(line, i, '/*')) {
      const [e, f] = readUntil(line, i + 2, '*/');
      o.push([i, e - i, 'm']);
      if (!f) return ST.BC;
      i = e; continue;
    }
    if (c === '"' || c === "'") {
      let e = line.indexOf(c, i + 1); e = e < 0 ? n : e + 1;
      o.push([i, e - i, 's']); i = e; continue;
    }
    if (c === '@') {
      let j = i + 1;
      while (j < n && (isId(line[j]) || line[j] === '-')) j++;
      o.push([i, j - i, 'c']); i = j; continue;
    }
    if (c === '#' && /[0-9a-fA-F]/.test(line[i + 1] || '') && !selectorLine) {
      let j = i + 1;
      while (j < n && isId(line[j])) j++;
      o.push([i, j - i, 'n']); i = j; continue;
    }
    if (isDigit(c) || (c === '.' && isDigit(line[i + 1] || ''))) {
      let j = i + 1;
      while (j < n && /[\w.%]/.test(line[j])) j++;
      o.push([i, j - i, 'n']); i = j; continue;
    }
    if (isIdStart(c) || '-.#:'.includes(c)) {
      let j = i + 1;
      while (j < n && (isId(line[j]) || line[j] === '-')) j++;
      let k = j;
      while (k < n && line[k] === ' ') k++;
      let t = '';
      if (!selectorLine && line[k] === ':' && c !== ':') t = 'a';
      else if (c === '.' || c === '#') t = 't';
      else if (c === ':') t = 'c';
      else if (line[k] === '(') t = 'f';
      else if (selectorLine) t = 'g';
      if (t) o.push([i, j - i, t]);
      i = j; continue;
    }
    if ('{};,>+~'.includes(c)) o.push([i, 1, 'u']);
    i++;
  }
  return ST.N;
}

function tokMd(line, state, o) {
  const t = line.trimStart();
  if (t.startsWith('```') || t.startsWith('~~~')) {
    o.push([0, line.length, 'p']);
    return state === ST.MF ? ST.N : ST.MF;
  }
  if (state === ST.MF) { o.push([0, line.length, 's']); return ST.MF; }
  if (t.startsWith('#')) { o.push([0, line.length, 'k']); return ST.N; }
  if (t.startsWith('>')) { o.push([0, line.length, 'm']); return ST.N; }
  const lead = line.length - t.length;
  if (t.length > 1 && '-*+'.includes(t[0]) && t[1] === ' ') o.push([lead, 1, 'c']);
  else { const m = /^\d+[.)] /.exec(t); if (m) o.push([lead, m[0].length - 1, 'c']); }
  let i = 0;
  while (i < line.length) {
    if (line[i] === '`') {
      let e = line.indexOf('`', i + 1); e = e < 0 ? line.length : e + 1;
      o.push([i, e - i, 's']); i = e; continue;
    }
    if (at(line, i, '**') || at(line, i, '__')) {
      const mark = line.substr(i, 2);
      let e = line.indexOf(mark, i + 2); e = e < 0 ? line.length : e + 2;
      o.push([i, e - i, 'f']); i = e; continue;
    }
    if (line[i] === '[') {
      const close = line.indexOf('](', i);
      if (close > 0) {
        let e = line.indexOf(')', close); e = e < 0 ? line.length : e + 1;
        o.push([i, e - i, 't']); i = e; continue;
      }
    }
    i++;
  }
  o.sort((a, b) => a[0] - b[0]);
  return ST.N;
}
