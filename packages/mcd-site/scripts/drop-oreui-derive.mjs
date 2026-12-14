#!/usr/bin/env node
/**
 * 构建期 OreUI 特征码推导（离线、跨平台、零设备依赖）
 *
 * 与 so 里的 AutoDerive 用同一套算法，但作用对象是 APK 里的 libminecraftpe.so 文件，
 * 而不是设备内存：锚点字符串 → ADRP+ADD 引用 → 回溯函数入口 → 序言打分 → 生成特征码。
 * 唯一命中时输出特征码，由构建脚本以 -DOREUI_BAKED_SIG 编译进 so，
 * 运行时只需一次全量扫描即可命中，不再有几十秒的推导等待。
 *
 * 用法：
 *   node drop-oreui-derive.mjs <libminecraftpe.so> [--json out.json] [--cpp] [--quiet]
 *
 * 输出（stdout / JSON）：
 *   { funcVa, score, hits, words, signature, detour, candidates }
 */
import fs from 'node:fs';

// ★ 完整的 OreUI 路由名集合（1.26.66+ 的目标函数会引用其中绝大多数）。
//   判据从"序言打分"改成"这个函数引用了多少条路由名"——实测 26.70/27.0.22
//   的目标函数都引用了全部 14 条，是极强的指纹。
const ANCHORS = [
  '/play',
  '/main-menu',
  '/pre-start',
  '/create-new-world',
  '/start-from-template',
  '/edit-world',
  '/gameplay/death',
  '/gameplay/bedtime',
  '/player-permissions',
  '/send-invites',
  '/settings',
  '/safezone',
  '/oreui-marketplace/wishlist',
  '/oreui-marketplace/search',
];

// 判定"命中目标函数"所需的最小覆盖条数
const MIN_ANCHOR_COVER = 12;

const PT_LOAD = 1;
const PF_X = 1;

const IC = {
  NONE: 0, SUB_SP: 1, ADD_IMM: 2, STP: 3, STR: 4, MRS: 5, MOV: 6, MISC: 7,
};

function classify(w) {
  if ((w & 0xfc000000) >>> 0 === 0x14000000) return IC.NONE;
  if ((w & 0x7fe0ffe0) >>> 0 === 0x2a0003e0) return IC.MOV;
  if ((w & 0xff8003ff) >>> 0 === 0x910003ff) return IC.SUB_SP;
  if ((w & 0xff8003ff) >>> 0 === 0xd10003ff) return IC.SUB_SP;
  if ((w & 0xff800000) >>> 0 === 0x91000000) return IC.ADD_IMM;
  if ((w & 0xff800000) >>> 0 === 0xd1000000) return IC.ADD_IMM;
  if ((w & 0x3b000000) >>> 0 === 0x29000000) return IC.STP;
  if ((w & 0xffc00000) >>> 0 === 0xf9000000) return IC.STR;
  if ((w & 0xffc00000) >>> 0 === 0xb9000000) return IC.STR;
  if ((w & 0xffc00000) >>> 0 === 0xf8000000) return IC.STR;
  if ((w & 0xffc00000) >>> 0 === 0xb8000000) return IC.STR;
  if ((w & 0xfff00000) >>> 0 === 0xd5300000) return IC.MRS;
  if ((w & 0x9f000000) >>> 0 === 0x90000000) return IC.MISC;
  return IC.NONE;
}

function movFromArgReg(w) {
  const m = (w & 0xffe0ffe0) >>> 0;
  if (m !== 0xaa0003e0 && m !== 0x2a0003e0) return false;
  return ((w >>> 16) & 0x1f) <= 7;
}

function classMask(cls) {
  switch (cls) {
    case IC.SUB_SP:
    case IC.ADD_IMM:
    case IC.STP:
    case IC.STR:
      return 0x003fffe0 >>> 0;
    default:
      return 0x00ffffff >>> 0;
  }
}

function isTerminator(w) {
  if ((w >>> 0) === 0xd65f03c0) return true;           // ret
  if (((w & 0xfffffc1f) >>> 0) === 0xd65f0000) return true; // ret xN
  if ((w & 0xfc000000) >>> 0 === 0x14000000) return true;   // b
  return false;
}

function decodeAdrp(w) {
  if ((w & 0x9f000000) >>> 0 !== 0x90000000) return null;
  const immlo = (w >>> 29) & 3;
  const immhi = (w >>> 5) & 0x7ffff;
  let v = (immhi << 2) | immlo;
  if (v & (1 << 20)) v -= 1 << 21;
  return { rd: w & 0x1f, imm: BigInt(v) * 0x1000n };
}

function decodeAddImm(w) {
  if (((w >>> 23) & 0x1ff) !== 0x122) return null;
  const sh = (w >>> 22) & 1;
  const imm12 = (w >>> 10) & 0xfff;
  return { rn: (w >>> 5) & 0x1f, rd: w & 0x1f, imm: sh ? imm12 << 12 : imm12 };
}

function parseElf(buf) {
  if (buf.readUInt32BE(0) !== 0x7f454c46 || buf[4] !== 2) {
    throw new Error('不是 ELF64 文件');
  }
  const phoff = Number(buf.readBigUInt64LE(0x20));
  const phentsize = buf.readUInt16LE(0x36);
  const phnum = buf.readUInt16LE(0x38);

  const ranges = [];
  for (let i = 0; i < phnum; i += 1) {
    const p = phoff + i * phentsize;
    if (buf.readUInt32LE(p) !== PT_LOAD) continue;
    const flags = buf.readUInt32LE(p + 4);
    const off = Number(buf.readBigUInt64LE(p + 8));
    const va = Number(buf.readBigUInt64LE(p + 16));
    const filesz = Number(buf.readBigUInt64LE(p + 32));
    if (!filesz) continue;
    ranges.push({ va, off, size: filesz, exec: (flags & PF_X) !== 0 });
  }
  if (!ranges.length) throw new Error('没有 PT_LOAD 段');
  return ranges;
}

class SoFile {
  constructor(path) {
    this.buf = fs.readFileSync(path);
    this.path = path;
    this.ranges = parseElf(this.buf);
    this.exec = this.ranges.filter((r) => r.exec);
    this.data = this.ranges.filter((r) => !r.exec);
  }

  execRangeOf(va) {
    for (const r of this.exec) {
      if (va >= r.va && va + 4 <= r.va + r.size) return r;
    }
    return null;
  }

  wordAt(va) {
    const r = this.execRangeOf(va);
    if (!r) return null;
    return this.buf.readUInt32LE(r.off + (va - r.va));
  }

  bytesOf(r) {
    return this.buf.subarray(r.off, r.off + r.size);
  }
}

function findAnchors(so) {
  // 注意：Android 的 libminecraftpe.so 把 .text/.rodata 合进同一个 R+X PT_LOAD，
  // 所以锚点字符串必须扫全部可读段，不能只扫"非执行段"。
  const out = [];
  for (const r of so.ranges) {
    const blob = so.bytesOf(r);
    for (const a of ANCHORS) {
      const needle = Buffer.from(a, 'latin1');
      let i = blob.indexOf(needle);
      while (i >= 0) {
        const next = i + needle.length < blob.length ? blob[i + needle.length] : 0;
        const alnum = (next >= 0x30 && next <= 0x39) || (next >= 0x41 && next <= 0x5a) ||
                      (next >= 0x61 && next <= 0x7a);
        if (!next || !alnum) out.push({ va: r.va + i, str: a });
        i = blob.indexOf(needle, i + 1);
      }
    }
  }
  return out;
}

function findCodeRefs(so, anchors) {
  const pageOwner = new Map();
  for (const t of anchors) pageOwner.set(t.va & ~0xfff, t);

  // ★ 每条锚点最多收 64 个引用点：不能设全局上限，否则低地址的引用会把
  //   高地址处（正是目标函数所在）的引用挤掉（26.70 目标函数在 0x8E18xxx）。
  const perStr = new Map();
  const refs = [];
  for (const r of so.exec) {
    const blob = so.bytesOf(r);
    const n = Math.floor(blob.length / 4);
    const pending = new Int32Array(32).fill(-1);
    for (let i = 0; i < n; i += 1) {
      const w = blob.readUInt32LE(i * 4);
      const va = r.va + i * 4;
      const adrp = decodeAdrp(w);
      if (adrp) {
        const page = BigInt(va & ~0xfff) + adrp.imm;
        const key = Number(page);
        pending[adrp.rd & 31] = pageOwner.has(key) ? key : -1;
        continue;
      }
      const add = decodeAddImm(w);
      if (add && add.rn === add.rd && pending[add.rn & 31] >= 0) {
        const target = pending[add.rn & 31] + add.imm;
        const owner = pageOwner.get(target & ~0xfff);
        if (owner?.va === target) {
          const cnt = perStr.get(owner.str) || 0;
          if (cnt < 64) {
            perStr.set(owner.str, cnt + 1);
            refs.push({ va, str: owner.str });
          }
        }
      }
    }
  }
  return refs;
}

function looksLikeFuncStart(so, va) {
  const w = so.wordAt(va);
  if (w === null) return false;
  if ((w & 0x9f000000) >>> 0 === 0x90000000) return false;
  const prev = so.wordAt(va - 4);
  if (prev === null) return true;
  return isTerminator(prev);
}

function isStpX29X30(w) {
  // stp x29, x30, [sp, #-imm]!
  return ((w & 0xffc07fff) >>> 0) === 0xa9807bfd;
}

function findFuncStart(so, refVa, lookback = 0x8000) {
  const lo = refVa > lookback ? refVa - lookback : 0;
  // 第一轮：严格——前一条是 terminator
  for (let a = refVa - 4; a >= lo && a >= 4; a -= 4) {
    const w = so.wordAt(a);
    if (w === null) break;
    const cls = classify(w);
    if (cls !== IC.SUB_SP && cls !== IC.STP) continue;
    if (looksLikeFuncStart(so, a)) return a;
  }
  // 第二轮：宽松——最近的 stp x29,x30 序言
  // （26.70 的目标函数 0x8E18CC0 前一条是上一个函数结尾的 bl，不是 terminator）
  for (let a = refVa - 4; a >= lo && a >= 4; a -= 4) {
    const w = so.wordAt(a);
    if (w === null) break;
    if (isStpX29X30(w)) return a;
  }
  return 0;
}

function readPrologue(so, start) {
  const words = [];
  const classes = [];
  for (let k = 0; k < 16; k += 1) {
    const w = so.wordAt(start + k * 4);
    if (w === null) break;
    const cls = classify(w);
    if (cls === IC.NONE) break;
    words.push(w);
    classes.push(cls);
  }
  return { words, classes };
}

function scoreOf(words, classes) {
  let score = 0;
  let hasAdd = false;
  let hasMrs = false;
  let hasMov = false;
  classes.forEach((cls, k) => {
    if (k === 0 && cls === IC.SUB_SP) score += 10;
    if (cls === IC.STP) score += 4;
    if (cls === IC.ADD_IMM) hasAdd = true;
    if (cls === IC.MRS) hasMrs = true;
    if (cls === IC.MOV) hasMov = true;
  });
  if (hasAdd) score += 3;
  if (hasMrs) score += 3;
  if (hasMov) score += 6;
  return score;
}

/**
 * opcode-only 特征码：每个 4 字节指令只固定"最高字节"（即该指令的 opcode 字节），
 * 其余 3 字节通配。匹配时命中起点就是指令起点。
 */
function buildOpcodePattern(words) {
  const parts = [];
  for (const word of words) {
    parts.push('?', '?', '?', ((word >>> 24) & 0xff).toString(16).toUpperCase().padStart(2, '0'));
  }
  return parts.join(' ');
}

/** 生成特征码：mask 位为 1 的字节输出 '?'。 */
function buildPattern(entries) {
  const parts = [];
  for (const { word, mask } of entries) {
    for (let b = 0; b < 4; b += 1) {
      const raw = (word >>> (b * 8)) & 0xff;
      if ((mask >>> (b * 8)) & 0xff) parts.push('?');
      else parts.push(raw.toString(16).toUpperCase().padStart(2, '0'));
    }
  }
  return parts.join(' ');
}

function patternToBytes(sig) {
  const toks = sig.trim().split(/\s+/);
  const bytes = [];
  const masks = [];
  for (const t of toks) {
    if (t === '?') {
      bytes.push(0);
      masks.push(0);
    } else {
      bytes.push(parseInt(t, 16));
      masks.push(0xff);
    }
  }
  return { bytes: Buffer.from(bytes), masks: Buffer.from(masks) };
}

/** 在全部可执行段里重新数命中次数。 */
function countHits(so, sig) {
  const { bytes, masks } = patternToBytes(sig);
  if (bytes.length < 8) return 0;

  let bestOff = 0;
  let bestLen = 0;
  for (let i = 0; i < masks.length;) {
    if (!masks[i]) { i += 1; continue; }
    let j = i;
    while (j < masks.length && masks[j]) j += 1;
    if (j - i > bestLen) { bestOff = i; bestLen = j - i; }
    i = j;
  }
  if (bestLen < 4) return 0;

  const anchor = Buffer.from(bytes.subarray(bestOff, bestOff + bestLen));
  let hits = 0;
  for (const r of so.exec) {
    const blob = so.bytesOf(r);
    if (blob.length < bytes.length) continue;
    let from = 0;
    for (;;) {
      const at = blob.indexOf(anchor, from);
      if (at < 0) break;
      const pos = at - bestOff;
      from = at + 1;
      if (pos < 0 || pos + bytes.length > blob.length) continue;
      let ok = true;
      for (let k = 0; k < bytes.length; k += 1) {
        if (masks[k] && blob[pos + k] !== bytes[k]) { ok = false; break; }
      }
      if (ok) {
        hits += 1;
        if (hits > 8) return hits;
      }
    }
  }
  return hits;
}

function derive(soPath, { quiet = false } = {}) {
  const so = new SoFile(soPath);
  const log = (...a) => { if (!quiet) console.log(...a); };

  const anchors = findAnchors(so);
  log(`[derive] 锚点字符串命中 ${anchors.length} 处`);
  if (!anchors.length) throw new Error('锚点字符串一个都没命中：这不是带 OreUI 的 libminecraftpe.so');

  const refs = findCodeRefs(so, anchors);
  log(`[derive] 引用锚点的 ADRP+ADD ${refs.length} 处`);
  if (!refs.length) throw new Error('没有代码引用锚点字符串');

  const cands = [];
  const byFn = new Map();
  for (const ref of refs) {
    const fn = findFuncStart(so, ref.va);
    if (!fn) continue;
    let hit = byFn.get(fn);
    if (!hit) {
      hit = { va: fn, refs: [], strs: new Set(), firstRef: ref.va };
      byFn.set(fn, hit);
    }
    hit.refs.push(ref.va);
    hit.strs.add(ref.str);
  }
  for (const hit of byFn.values()) {
    const { words, classes } = readPrologue(so, hit.va);
    cands.push({
      va: hit.va,
      ref: hit.firstRef,
      refCount: hit.refs.length,
      distinctAnchors: hit.strs.size,
      words,
      classes,
      score: hit.strs.size * 10 + hit.refs.length,
    });
  }
  // ★ 排序：先看"引用了多少条不同的路由名"，再看引用总次数。
  //   26.70 的目标函数引用全部 14 条；27.0.22 的目标函数同样引用 14 条。
  cands.sort((a, b) => (b.distinctAnchors - a.distinctAnchors) || (b.refCount - a.refCount));
  log(`[derive] 候选函数 ${cands.length} 个`);
  cands.slice(0, 6).forEach((c) => log(
    `  0x${c.va.toString(16)} anchors=${c.distinctAnchors}/${ANCHORS.length} refs=${c.refCount}`));

  // 收集前几个"唯一命中"的候选：正式版通常第一名就中，beta 版两个高分候选常常同分，
  // 运行时按顺序验证，第一个真正能钩上 OreUi 的就是答案。
  const found = [];
  for (const c of cands) {
    if (found.length >= 3) break;
    // 只认"覆盖了绝大多数路由名"的函数
    if (c.distinctAnchors < MIN_ANCHOR_COVER) continue;

    // opcode-only 特征码：逐条指令加长直到唯一
    const entries = [];
    let words = 0;
    let sig = '';
    let hits = 0;
    const maxWords = 32;
    for (; words < maxWords; words += 1) {
      const w = so.wordAt(c.va + words * 4);
      if (w === null) break;
      entries.push(w);
      sig = buildOpcodePattern(entries);
      hits = countHits(so, sig);
      if (!quiet) log(`[derive] 0x${c.va.toString(16)} words=${entries.length} hits=${hits}`);
      if (hits === 1) break;
      if (isTerminator(w)) break;
    }

    if (hits === 1) {
      found.push({ va: c.va, score: c.score, words: entries.length, signature: sig,
        anchors: c.distinctAnchors });
      if (!quiet) log(`[derive] 采用候选 0x${c.va.toString(16)} (anchors=${c.distinctAnchors})`);
      continue;
    }
    if (!quiet) log(`[derive] 0x${c.va.toString(16)} 放弃：凑不出唯一特征码 (hits=${hits})`);
  }
  if (!found.length) throw new Error('所有候选都凑不出唯一特征码');

  const best = found[0];
  return {
    funcVa: best.va,
    score: best.score,
    hits: 1,
    words: best.words,
    anchors: best.anchors,
    signature: best.signature,
    // ★ 1.26.66+/1.26.70+/27.x 实测：OreUi& 在第 1 个参数（x0）→ V1
    detour: 'V1',
    // 备份候选：烘焙进 so 时按顺序试
    signatures: found.map((f) => f.signature),
    candidates: cands.slice(0, 6).map((x) => ({ va: x.va, anchors: x.distinctAnchors })),
  };
}

/* ---------------- CLI ---------------- */
if (import.meta.url === `file://${process.argv[1].replace(/\\/g, '/')}` ||
    process.argv[1]?.endsWith('drop-oreui-derive.mjs')) {
  const argv = process.argv.slice(2);
  const soPath = argv.find((a) => !a.startsWith('--'));
  if (!soPath) {
    console.error('用法: node drop-oreui-derive.mjs <libminecraftpe.so> [--json out.json] [--cpp] [--quiet]');
    process.exit(2);
  }
  const jsonAt = argv.includes('--json') ? argv[argv.indexOf('--json') + 1] : '';
  const quiet = argv.includes('--quiet');
  const t0 = Date.now();
  const result = derive(soPath, { quiet });
  result.elapsedMs = Date.now() - t0;
  if (jsonAt) fs.writeFileSync(jsonAt, `${JSON.stringify(result, null, 2)}\n`);
  if (argv.includes('--cpp')) {
    console.log(`    // ${result.words} words, hits=${result.hits}, va=0x${result.funcVa.toString(16)}`);
    for (const s of result.signatures) console.log(`    "${s}",`);
  } else {
    console.log(`\n[derive] OK  0x${result.funcVa.toString(16)} score=${result.score} ` +
      `words=${result.words} hits=${result.hits} ${result.elapsedMs}ms`);
    result.signatures.forEach((s, i) => console.log(`[derive] sig[${i}] = ${s}`));
  }
}

export { derive };
