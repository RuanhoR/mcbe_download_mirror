// src/139pan/types.ts
var META_PERSONAL = "personal";
var META_FAMILY = "family";
var META_GROUP = "group";
var META_PERSONAL_NEW = "personal_new";
var META_SHARE = "share";
var YUN139_TYPES = [META_PERSONAL_NEW, META_FAMILY, META_GROUP, META_PERSONAL, META_SHARE];
var KEY_HEX_1 = "73634235495062495331515373756c734e7253306c673d3d";
var KEY_HEX_2 = "7150714477323633586746674c337538";
var MAIL_PUBLIC_KEY = "MIIBIjANBgkqhkiG9w0BAQEFAAOCAQ8AMIIBCgKCAQEAnsOHTFtwW5rq/8gGhPlM5Z3RPdeN/d+FYIHb5JmcfBOCozXuT8c+0anvxtkjzghixwNlnmBuhN8OYfS789YuH/qReQbHC7OdlisLildNWPHRNUYcPa0W3lXSG3+81CXK7FDXPvXo5ubw2GqVbIsccMarI1dyfXdi4ITiCXvmM9wYBdUs9yXtoorhlpyYUI2GV8HNsQjWK9P5QZHT3ox5Qy+mjRmvv6RUFJLPOMkOS/pGZ0DwC1ypFZBxstW0/ftVupdOmGWvW7J2/e3dq3A/UvIkC4YUY/diL1wighJx1G9MiRROISjNMvNyUDSTqPJy516+l3sgHEbc067QIJx2NQIDAQAB";
var SHARE_AES_KEY_TEXT = "PVGDwmcvfs1uV3d1";
var YUN139_BASE = "https://yun.139.com";
var YUN139_USER_BASE = "https://user-njs.yun.139.com";
var YUN139_SHARE_BASE = "https://share-kd-njs.yun.139.com/yun-share";
var YUN139_REFRESH_TOKEN_URL = "https://aas.caiyun.feixin.10086.cn:443/tellin/authTokenRefresh.do";
var YUN139_MAIL_PASSWORD_URL = "https://mail.10086.cn/Login/Login.ashx";
var YUN139_MAIL_SMS_URL = "https://mail.10086.cn/s";
var YUN139_MAIL_ARTIFACT_URL = "https://smsrebuild1.mail.10086.cn/setting/s";
var YUN139_GROUP_ADAPTER_URL = "https://group.yun.139.com/hcy/mutual/adapter";
var YUN139_THIRD_LOGIN_URL = "https://user-njs.yun.139.com/user/thirdlogin";
var YUN139_ROUTE_POLICY_URL = "https://user-njs.yun.139.com/user/route/qryRoutePolicy";
var YUN139_QUOTA_URL = "https://user-njs.yun.139.com/user/disk/quota/detail";

// src/139pan/crypto.ts
var MD5_K = new Uint32Array([
  3614090360,
  3905402710,
  606105819,
  3250441966,
  4118548399,
  1200080426,
  2821735955,
  4249261313,
  1770035416,
  2336552879,
  4294925233,
  2304563134,
  1804603682,
  4254626195,
  2792965006,
  1236535329,
  4129170786,
  3225465664,
  643717713,
  3921069994,
  3593408605,
  38016083,
  3634488961,
  3889429448,
  568446438,
  3275163606,
  4107603335,
  1163531501,
  2850285829,
  4243563512,
  1735328473,
  2368359562,
  4294588738,
  2272392833,
  1839030562,
  4259657740,
  2763975236,
  1272893353,
  4139469664,
  3200236656,
  681279174,
  3936430074,
  3572445317,
  76029189,
  3654602809,
  3873151461,
  530742520,
  3299628645,
  4096336452,
  1126891415,
  2878612391,
  4237533241,
  1700485571,
  2399980690,
  4293915773,
  2240044497,
  1873313359,
  4264355552,
  2734768916,
  1309151649,
  4149444226,
  3174756917,
  718787259,
  3951481745
]);
var MD5_S = new Uint32Array([
  7,
  12,
  17,
  22,
  7,
  12,
  17,
  22,
  7,
  12,
  17,
  22,
  7,
  12,
  17,
  22,
  5,
  9,
  14,
  20,
  5,
  9,
  14,
  20,
  5,
  9,
  14,
  20,
  5,
  9,
  14,
  20,
  4,
  11,
  16,
  23,
  4,
  11,
  16,
  23,
  4,
  11,
  16,
  23,
  4,
  11,
  16,
  23,
  6,
  10,
  15,
  21,
  6,
  10,
  15,
  21,
  6,
  10,
  15,
  21,
  6,
  10,
  15,
  21
]);
var HEX = "0123456789abcdef";
function toBytes(data) {
  return typeof data === "string" ? new TextEncoder().encode(data) : data;
}
function bytesToHex(bytes) {
  let out = "";
  for (const b of bytes) out += HEX[b >>> 4] + HEX[b & 15];
  return out;
}
function hexToBytes(hex) {
  if (hex.length % 2 !== 0) throw new Error("hexToBytes: odd length hex string");
  const out = new Uint8Array(hex.length / 2);
  for (let i = 0; i < out.length; i++) {
    const byte = Number.parseInt(hex.substr(i * 2, 2), 16);
    if (Number.isNaN(byte)) throw new Error(`hexToBytes: invalid hex at ${i * 2}`);
    out[i] = byte;
  }
  return out;
}
function bytesToBase64(bytes) {
  let binary = "";
  for (const b of bytes) binary += String.fromCharCode(b);
  return btoa(binary);
}
function base64ToBytes(b64) {
  const binary = atob(b64);
  const out = new Uint8Array(binary.length);
  for (let i = 0; i < binary.length; i++) out[i] = binary.charCodeAt(i);
  return out;
}
function base64EncodeUtf8(text) {
  return bytesToBase64(new TextEncoder().encode(text));
}
function base64DecodeUtf8(b64) {
  return new TextDecoder().decode(base64ToBytes(b64));
}
function randomBytes(length) {
  const out = new Uint8Array(length);
  crypto.getRandomValues(out);
  return out;
}
var RANDOM_ALPHABET = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
function randomString(length) {
  const bytes = randomBytes(length);
  let out = "";
  for (const b of bytes) out += RANDOM_ALPHABET[b % RANDOM_ALPHABET.length];
  return out;
}
function md5hex(data) {
  const buf = toBytes(data);
  const origLen = buf.length * 8;
  const paddedLen = (buf.length + 8 >>> 6) + 1 << 6;
  const padded = new Uint8Array(paddedLen);
  padded.set(buf);
  padded[buf.length] = 128;
  const view = new DataView(padded.buffer);
  view.setUint32(paddedLen - 8, origLen >>> 0, true);
  view.setUint32(paddedLen - 4, Math.floor(origLen / 4294967296), true);
  let a = 1732584193;
  let b = 4023233417;
  let c = 2562383102;
  let d = 271733878;
  const x = new Uint32Array(16);
  for (let offset = 0; offset < paddedLen; offset += 64) {
    for (let i = 0; i < 16; i++) x[i] = view.getUint32(offset + i * 4, true);
    let aa = a;
    let bb = b;
    let cc = c;
    let dd = d;
    for (let i = 0; i < 64; i++) {
      let f;
      let g;
      if (i < 16) {
        f = bb & cc | ~bb & dd;
        g = i;
      } else if (i < 32) {
        f = dd & bb | ~dd & cc;
        g = (5 * i + 1) % 16;
      } else if (i < 48) {
        f = bb ^ cc ^ dd;
        g = (3 * i + 5) % 16;
      } else {
        f = cc ^ (bb | ~dd);
        g = 7 * i % 16;
      }
      f = f + aa + MD5_K[i] + x[g] >>> 0;
      aa = dd;
      dd = cc;
      cc = bb;
      bb = bb + (f << MD5_S[i] | f >>> 32 - MD5_S[i]) >>> 0;
    }
    a = a + aa >>> 0;
    b = b + bb >>> 0;
    c = c + cc >>> 0;
    d = d + dd >>> 0;
  }
  const out = new Uint8Array(16);
  const outView = new DataView(out.buffer);
  outView.setUint32(0, a, true);
  outView.setUint32(4, b, true);
  outView.setUint32(8, c, true);
  outView.setUint32(12, d, true);
  return bytesToHex(out);
}
async function sha1hex(data) {
  const digest = await crypto.subtle.digest("SHA-1", toBytes(data));
  return bytesToHex(new Uint8Array(digest));
}
async function sha256hex(data) {
  const digest = await crypto.subtle.digest("SHA-256", toBytes(data));
  return bytesToHex(new Uint8Array(digest));
}
function pkcs7Unpad(data) {
  const length = data.length;
  if (length === 0) throw new Error("pkcs7: data is empty");
  const unpadding = data[length - 1];
  if (unpadding > length || unpadding === 0) throw new Error("pkcs7: invalid padding");
  return data.slice(0, length - unpadding);
}
async function importAesKey(key, usage) {
  return crypto.subtle.importKey("raw", key, { name: "AES-CBC" }, false, [usage]);
}
async function aesCbcEncrypt(plaintext, key, iv) {
  if (iv.length !== 16) throw new Error(`aesCbcEncrypt: iv length ${iv.length} does not match block size 16`);
  const cryptoKey = await importAesKey(key, "encrypt");
  const out = await crypto.subtle.encrypt({ name: "AES-CBC", iv }, cryptoKey, plaintext);
  return new Uint8Array(out);
}
async function aesCbcDecrypt(ciphertext, key, iv) {
  if (iv.length !== 16) throw new Error(`aesCbcDecrypt: iv length ${iv.length} does not match block size 16`);
  if (ciphertext.length % 16 !== 0) throw new Error("aesCbcDecrypt: ciphertext is not a multiple of the block size");
  const cryptoKey = await importAesKey(key, "decrypt");
  const out = await crypto.subtle.decrypt({ name: "AES-CBC", iv }, cryptoKey, ciphertext);
  return new Uint8Array(out);
}
async function aesEcbDecrypt(ciphertext, key) {
  if (key.length !== 16 && key.length !== 24 && key.length !== 32) {
    throw new Error(`AES ECB decrypt: invalid key size ${key.length}`);
  }
  if (ciphertext.length === 0 || ciphertext.length % 16 !== 0) {
    throw new Error("AES ECB decrypt: ciphertext is not a multiple of the block size");
  }
  const roundKeys = expandKey(key);
  const out = new Uint8Array(ciphertext.length);
  for (let offset = 0; offset < ciphertext.length; offset += 16) {
    out.set(invCipher(ciphertext.slice(offset, offset + 16), roundKeys), offset);
  }
  return pkcs7Unpad(out);
}
function gfMul(a, b) {
  let result = 0;
  let x = a;
  let y = b;
  while (y) {
    if (y & 1) result ^= x;
    x = x << 1 ^ (x & 128 ? 283 : 0);
    y >>= 1;
  }
  return result & 255;
}
var { SBOX, INV_SBOX } = (() => {
  const exp = new Uint8Array(512);
  const log = new Uint8Array(256);
  let x = 1;
  for (let i = 0; i < 255; i++) {
    exp[i] = x;
    log[x] = i;
    x = gfMul(x, 3);
  }
  for (let i = 255; i < 512; i++) exp[i] = exp[i - 255];
  const sbox = new Uint8Array(256);
  const invSbox = new Uint8Array(256);
  for (let i = 0; i < 256; i++) {
    const inv = i === 0 ? 0 : exp[255 - log[i]];
    let s = inv;
    let b = inv;
    for (let k = 0; k < 4; k++) {
      b = (b << 1 | b >> 7) & 255;
      s ^= b;
    }
    sbox[i] = (s ^ 99) & 255;
    invSbox[sbox[i]] = i;
  }
  return { SBOX: sbox, INV_SBOX: invSbox };
})();
var RCON = [1, 2, 4, 8, 16, 32, 64, 128, 27, 54, 108, 216, 171, 77];
function expandKey(key) {
  const nk = key.length / 4;
  const nr = nk + 6;
  const words = [];
  for (let i = 0; i < nk; i++) words.push(key.slice(i * 4, i * 4 + 4));
  for (let i = nk; i < 4 * (nr + 1); i++) {
    let temp = words[i - 1].slice();
    if (i % nk === 0) {
      temp = new Uint8Array([
        SBOX[temp[1]] ^ RCON[i / nk - 1],
        SBOX[temp[2]],
        SBOX[temp[3]],
        SBOX[temp[0]]
      ]);
    } else if (nk > 6 && i % nk === 4) {
      temp = new Uint8Array([SBOX[temp[0]], SBOX[temp[1]], SBOX[temp[2]], SBOX[temp[3]]]);
    }
    const prev = words[i - nk];
    words.push(new Uint8Array([prev[0] ^ temp[0], prev[1] ^ temp[1], prev[2] ^ temp[2], prev[3] ^ temp[3]]));
  }
  return words;
}
function invCipher(block, words) {
  const nr = words.length / 4 - 1;
  const state = new Uint8Array(16);
  const addRoundKey = (round) => {
    for (let c = 0; c < 4; c++) {
      const w = words[round * 4 + c];
      for (let r = 0; r < 4; r++) state[r + 4 * c] ^= w[r];
    }
  };
  const invShiftRows = () => {
    const copy = state.slice();
    for (let r = 1; r < 4; r++) {
      for (let c = 0; c < 4; c++) state[r + 4 * c] = copy[r + 4 * ((c + 4 - r) % 4)];
    }
  };
  const invSubBytes = () => {
    for (let i = 0; i < 16; i++) state[i] = INV_SBOX[state[i]];
  };
  const invMixColumns = () => {
    for (let c = 0; c < 4; c++) {
      const a0 = state[0 + 4 * c];
      const a1 = state[1 + 4 * c];
      const a2 = state[2 + 4 * c];
      const a3 = state[3 + 4 * c];
      state[0 + 4 * c] = gfMul(a0, 14) ^ gfMul(a1, 11) ^ gfMul(a2, 13) ^ gfMul(a3, 9);
      state[1 + 4 * c] = gfMul(a0, 9) ^ gfMul(a1, 14) ^ gfMul(a2, 11) ^ gfMul(a3, 13);
      state[2 + 4 * c] = gfMul(a0, 13) ^ gfMul(a1, 9) ^ gfMul(a2, 14) ^ gfMul(a3, 11);
      state[3 + 4 * c] = gfMul(a0, 11) ^ gfMul(a1, 13) ^ gfMul(a2, 9) ^ gfMul(a3, 14);
    }
  };
  state.set(block);
  addRoundKey(nr);
  for (let round = nr - 1; round >= 1; round--) {
    invShiftRows();
    invSubBytes();
    addRoundKey(round);
    invMixColumns();
  }
  invShiftRows();
  invSubBytes();
  addRoundKey(0);
  return state;
}
function escapeXml(value) {
  let out = "";
  for (const ch of value) {
    switch (ch) {
      case '"':
        out += "&#34;";
        break;
      case "'":
        out += "&#39;";
        break;
      case "&":
        out += "&amp;";
        break;
      case "<":
        out += "&lt;";
        break;
      case ">":
        out += "&gt;";
        break;
      case "	":
        out += "&#x9;";
        break;
      case "\n":
        out += "&#xA;";
        break;
      case "\r":
        out += "&#xD;";
        break;
      default:
        out += ch;
    }
  }
  return out;
}
function xmlField(name, value) {
  return `<string name="${escapeXml(name)}">${escapeXml(value)}</string>`;
}
function quoteToASCII(value) {
  let out = "";
  for (const ch of value) {
    const code = ch.codePointAt(0) ?? 0;
    if (ch === '"') out += '\\"';
    else if (ch === "\\") out += "\\\\";
    else if (ch === "\n") out += "\\n";
    else if (ch === "\r") out += "\\r";
    else if (ch === "	") out += "\\t";
    else if (code < 32 || code === 127) out += "\\x" + code.toString(16).padStart(2, "0");
    else if (code < 128) out += ch;
    else if (code > 65535) out += "\\U" + code.toString(16).padStart(8, "0");
    else out += "\\u" + code.toString(16).padStart(4, "0");
  }
  return out;
}
function sortedJsonStringify(value) {
  if (value === null || value === void 0) return "null";
  if (typeof value === "string") {
    try {
      return sortedJsonStringify(JSON.parse(value));
    } catch {
      return JSON.stringify(value);
    }
  }
  if (typeof value === "number" || typeof value === "boolean") return String(value);
  if (Array.isArray(value)) return `[${value.map((item) => sortedJsonStringify(item)).join(",")}]`;
  if (typeof value === "object") {
    const record = value;
    const keys = Object.keys(record).sort();
    const pairs = keys.map((key) => `${JSON.stringify(key)}:${sortedJsonStringify(record[key])}`);
    return `{${pairs.join(",")}}`;
  }
  return JSON.stringify(value) ?? "null";
}

// src/139pan/share-link.ts
var ROUTE_REGEX = /\/(?:w|g)\/i\/([A-Za-z0-9_-]+)/i;
var LEGACY_ROUTE_REGEX = /\/share\/([A-Za-z0-9_-]+)/i;
var CODE_REGEX = /(?:提取码|密码|访问码|code|pwd|passwd)\s*[:：=]?\s*([A-Za-z0-9]{4})(?![A-Za-z0-9])/i;
var URL_REGEX = /https?:\/\/[^\s，,；;、"'<>）)】\]]+/i;
var ENTRY_SEPARATOR = /[\n\r,;，；]+/;
function parseOne(chunk, idPattern) {
  const raw = chunk.trim();
  if (raw === "") return void 0;
  const urlMatch = raw.match(URL_REGEX);
  let linkID = "";
  let password = "";
  if (urlMatch) {
    const source = urlMatch[0];
    const routeMatch = source.match(ROUTE_REGEX) ?? source.match(LEGACY_ROUTE_REGEX);
    if (!routeMatch) return void 0;
    const afterId = source.slice(routeMatch.index + routeMatch[0].length);
    const tail = afterId.match(/^([^?#\s]*)/)?.[1] ?? "";
    const codeSegment = tail.includes("&") ? tail.slice(tail.indexOf("&") + 1) : "";
    linkID = routeMatch[1];
    if (codeSegment !== "") {
      password = codeSegment.replace(/^[^=]*=/, "").trim().slice(-4);
    } else {
      try {
        password = (new URL(source.split("#")[0]).searchParams.get("code") ?? "").slice(-4);
      } catch {
      }
    }
  } else {
    if (!/^[A-Za-z0-9_&#=.-]+$/.test(raw)) return void 0;
    const [idPart, ...codeParts] = raw.split("&");
    const [bareId, hashCode = ""] = idPart.split("#");
    linkID = bareId;
    const codeSegment = codeParts.join("&") || hashCode;
    if (codeSegment !== "") password = codeSegment.replace(/^[^=]*=/, "").trim().slice(-4);
  }
  if (linkID === "" || !idPattern.test(linkID)) return void 0;
  if (password === "" && CODE_REGEX.test(raw)) {
    password = raw.match(CODE_REGEX)[1];
  }
  return { linkID, password, raw };
}
function parseShareLink(input, options = {}) {
  const idPattern = options.idPattern ?? /^[A-Za-z0-9_-]+$/;
  const seen = /* @__PURE__ */ new Set();
  const entries = [];
  for (const chunk of (input ?? "").split(ENTRY_SEPARATOR)) {
    const entry = parseOne(chunk, idPattern);
    if (!entry) continue;
    const key = `${entry.linkID}&${entry.password}`;
    if (seen.has(key)) continue;
    seen.add(key);
    entries.push(entry);
  }
  if (entries.length === 1 && !entries[0].password) {
    const hint = (input ?? "").match(CODE_REGEX)?.[1];
    if (hint) entries[0].password = hint;
  }
  return entries;
}
function parseShareUrl(input, options = {}) {
  return parseShareLink(input, options)[0];
}
function isShareLink(input) {
  const url = (input ?? "").match(URL_REGEX)?.[0];
  if (!url) return false;
  try {
    const host = new URL(url).host;
    return /(^|\.)139\.com$/.test(host) || /(^|\.)139\.cn$/.test(host);
  } catch {
    return false;
  }
}
function buildShareUrl(linkID, password = "") {
  const base = `https://yun.139.com/shareweb/#/w/i/${linkID}`;
  return password ? `${base}&${password}` : base;
}

// src/139pan/utils.ts
var MB = 1024 * 1024;
var GB = 1024 * MB;
var CN_OFFSET_MINUTES = 480;
function encodeURIComponent139(str) {
  return encodeURIComponent(str).replace(/\+/g, "%20").replace(/%21/g, "!").replace(/%27/g, "'").replace(/%28/g, "(").replace(/%29/g, ")").replace(/%2A/g, "*");
}
function calSign(body, ts, randStr) {
  const encoded = encodeURIComponent139(body);
  const sorted = encoded.split("").sort().join("");
  const bodyBase64 = base64EncodeUtf8(sorted);
  const res = md5hex(bodyBase64) + md5hex(`${ts}:${randStr}`);
  return md5hex(res).toUpperCase();
}
function formatDateTime(date, offsetMinutes) {
  const shifted = new Date(date.getTime() + offsetMinutes * 6e4);
  const p = (n, len = 2) => String(n).padStart(len, "0");
  return `${shifted.getUTCFullYear()}-${p(shifted.getUTCMonth() + 1)}-${p(shifted.getUTCDate())} ${p(shifted.getUTCHours())}:${p(shifted.getUTCMinutes())}:${p(shifted.getUTCSeconds())}`;
}
function getTime(value) {
  if (!/^\d{14}$/.test(value)) return 0;
  const year = Number(value.slice(0, 4));
  const month = Number(value.slice(4, 6));
  const day = Number(value.slice(6, 8));
  const hour = Number(value.slice(8, 10));
  const minute = Number(value.slice(10, 12));
  const second = Number(value.slice(12, 14));
  return Date.UTC(year, month - 1, day, hour, minute, second) - CN_OFFSET_MINUTES * 6e4;
}
function getPersonalTime(value) {
  if (!value) return 0;
  const parsed = Date.parse(value);
  if (!Number.isNaN(parsed)) return parsed;
  return getTime(value);
}
function posixClean(target) {
  if (target === "") return ".";
  const rooted = target.startsWith("/");
  let out = "";
  for (const segment of target.split("/")) {
    if (segment === "" || segment === ".") continue;
    if (segment === "..") {
      if (out === "") {
        if (!rooted) out = "..";
      } else {
        const idx = out.lastIndexOf("/");
        out = idx < 0 ? "" : out.slice(0, idx);
      }
      continue;
    }
    out = out === "" ? segment : `${out}/${segment}`;
  }
  if (rooted) return `/${out}`;
  return out === "" ? "." : out;
}
function posixJoin(...parts) {
  let buf = "";
  for (const part of parts) {
    if (buf !== "") buf += "/";
    buf += part;
  }
  if (buf === "") return "";
  return posixClean(buf);
}
function posixBase(target) {
  if (target === "") return ".";
  let trimmed = target;
  while (trimmed.length > 0 && trimmed.endsWith("/")) trimmed = trimmed.slice(0, -1);
  const idx = trimmed.lastIndexOf("/");
  if (idx >= 0) trimmed = trimmed.slice(idx + 1);
  if (trimmed === "") return "/";
  return trimmed;
}
function jsonGet(source, ...keys) {
  let current = source;
  for (const key of keys) {
    if (current === null || current === void 0 || typeof current !== "object") return void 0;
    current = current[key];
  }
  return current;
}
function safeJsonParse(text) {
  try {
    return JSON.parse(text);
  } catch {
    return void 0;
  }
}
async function retry(fn, options = {}) {
  const attempts = options.attempts ?? 3;
  const delayMs = options.delayMs ?? 1e3;
  let lastError;
  for (let attempt = 1; attempt <= attempts; attempt++) {
    if (options.signal?.aborted) throw new Error("139: operation aborted");
    try {
      return await fn(attempt);
    } catch (err) {
      lastError = err;
      if (attempt === attempts) break;
      const wait = Math.min(delayMs * 2 ** (attempt - 1), 5e3);
      await sleep(wait, options.signal);
    }
  }
  throw lastError;
}
function sleep(ms, signal) {
  if (ms <= 0) return Promise.resolve();
  return new Promise((resolve, reject) => {
    const timer = setTimeout(() => {
      signal?.removeEventListener("abort", onAbort);
      resolve();
    }, ms);
    const onAbort = () => {
      clearTimeout(timer);
      reject(new Error("139: operation aborted"));
    };
    signal?.addEventListener("abort", onAbort, { once: true });
  });
}
function parseCookieHeader(header) {
  return header.split(";").map((part) => part.trim()).filter((part) => part !== "").map((part) => {
    const idx = part.indexOf("=");
    if (idx < 0) return { name: part, value: "" };
    return { name: part.slice(0, idx).trim(), value: part.slice(idx + 1).trim() };
  });
}
function mergeMailCookieHeader(existing, responseCookies) {
  const cookies = parseCookieHeader(existing);
  for (const cookie of responseCookies) {
    if (!cookie.name) continue;
    const found = cookies.find((c) => c.name === cookie.name);
    if (found) found.value = cookie.value;
    else cookies.push({ name: cookie.name, value: cookie.value });
  }
  return cookies.map((c) => `${c.name}=${c.value}`).join(";");
}
function readSetCookies(response) {
  const raw = typeof response.headers.getSetCookie === "function" ? response.headers.getSetCookie() : splitSetCookieFallback(response.headers.get("set-cookie"));
  return raw.map((entry) => {
    const [pair] = entry.split(";");
    const idx = pair.indexOf("=");
    if (idx < 0) return { name: pair.trim(), value: "" };
    return { name: pair.slice(0, idx).trim(), value: pair.slice(idx + 1).trim() };
  });
}
function splitSetCookieFallback(header) {
  if (!header) return [];
  return header.split(/,(?=\s*[^;,\s]+=[^;,]*)/);
}
function hasCookiePair(raw) {
  for (const part of raw.split(";")) {
    const idx = part.indexOf("=");
    if (idx < 0) continue;
    const name = part.slice(0, idx).trim();
    const value = part.slice(idx + 1);
    if (name !== "" && value !== "") return true;
  }
  return false;
}
function findCookieValue(mailCookies, names) {
  for (const cookie of parseCookieHeader(mailCookies)) {
    if (names.includes(cookie.name) && cookie.value !== "") return cookie.value;
  }
  return "";
}
function extractFastLoginCookies(mailCookies) {
  let sid = "";
  let rmkey = "";
  for (const cookie of parseCookieHeader(mailCookies)) {
    if (cookie.name === "Os_SSo_Sid") sid = cookie.value;
    if (cookie.name === "RMKEY") rmkey = cookie.value;
    if (sid !== "" && rmkey !== "") break;
  }
  return { sid, rmkey };
}
var MULTI_SHARE_REF_PREFIX = "shares:";
function encodeShareRef(linkID, password, nodeID) {
  return `${encodeURIComponent(linkID)}|${encodeURIComponent(password)}|${encodeURIComponent(nodeID)}`;
}
function decodeShareRef(id) {
  const parts = id.split("|");
  if (parts.length !== 3) return void 0;
  try {
    const [linkID, password, nodeID] = parts.map((part) => decodeURIComponent(part));
    if (!linkID) return void 0;
    return { linkID, password, nodeID };
  } catch {
    return void 0;
  }
}
function encodeShareRefs(refs) {
  if (refs.length === 0) return "";
  if (refs.length === 1) return encodeShareRef(refs[0].linkID, refs[0].password, refs[0].nodeID);
  return MULTI_SHARE_REF_PREFIX + base64UrlEncode(JSON.stringify(refs));
}
function decodeShareRefs(id) {
  if (!id.startsWith(MULTI_SHARE_REF_PREFIX)) {
    const ref = decodeShareRef(id);
    return ref ? [ref] : void 0;
  }
  try {
    const data = base64UrlDecode(id.slice(MULTI_SHARE_REF_PREFIX.length));
    const refs = JSON.parse(data);
    if (!Array.isArray(refs) || refs.length === 0) return void 0;
    return refs;
  } catch {
    return void 0;
  }
}
function base64UrlEncode(text) {
  return base64EncodeUtf8(text).replace(/\+/g, "-").replace(/\//g, "_").replace(/=+$/, "");
}
function base64UrlDecode(text) {
  const padded = text.replace(/-/g, "+").replace(/_/g, "/");
  return base64DecodeUtf8(padded.padEnd(Math.ceil(padded.length / 4) * 4, "="));
}
function fixAndCleanPath(path) {
  const cleaned = posixClean("/" + (path ?? ""));
  return cleaned === "/" ? "/" : cleaned.replace(/\/+$/, "");
}

// src/139pan/client.ts
var Yun139AuthError = class extends Error {
  code;
  constructor(code, message) {
    super(message);
    this.name = "Yun139AuthError";
    this.code = code;
  }
};
var AUTH_ERROR_CODES = /* @__PURE__ */ new Set(["05050006", "05050001", "01000001"]);
function authFailureMessage(code, detail) {
  return `139 \u6388\u6743\u65E0\u6548\uFF08${code}\uFF1A${detail}\uFF09\u3002token \u5185\u5D4C\u7684\u8FC7\u671F\u65F6\u95F4\u4E0D\u53EF\u4FE1\uFF0C\u53EF\u80FD\u662F\u4F1A\u8BDD\u5DF2\u88AB\u540A\u9500\uFF0C\u53EF\u5C1D\u8BD5 refreshToken(true) \u5F3A\u5236\u6362\u53D1\uFF0C\u6216\u91CD\u65B0\u767B\u5F55`;
}
function isBatchOprSuccess(parsed) {
  const result = jsonGet(parsed, "result");
  if (!result || typeof result !== "object") return false;
  return result.resultCode === "0";
}
function parseMailLoginResponse(body) {
  const empty = { code: "", summary: "", loginSuccessUrl: "" };
  const json = safeJsonParse(body);
  if (json && typeof json === "object") {
    const code = typeof json.code === "string" ? json.code : "";
    const summary = typeof json.summary === "string" ? json.summary : "";
    const loginSuccessUrl = String(jsonGet(json, "var", "loginSuccessUrl") ?? "");
    if (code || summary || loginSuccessUrl) return { code, summary, loginSuccessUrl };
  }
  return {
    code: body.match(/['"]?code['"]?\s*:\s*['"]([^'"]+)/)?.[1] ?? "",
    summary: body.match(/['"]?summary['"]?\s*:\s*['"]([^'"]+)/)?.[1] ?? "",
    loginSuccessUrl: body.match(/['"]?loginSuccessUrl['"]?\s*:\s*['"]([^'"]+)/)?.[1] ?? ""
  };
}
function mailRiskCode(location) {
  try {
    return new URL(location, "https://mail.10086.cn").searchParams.get("ec") ?? "";
  } catch {
    return "";
  }
}
function smsSceneForRisk(riskCode) {
  switch (riskCode) {
    case "PML401010062":
      return 2;
    case "MW0016":
      return 4;
    case "S025":
    case "S035":
      return 1;
    default:
      return void 0;
  }
}
async function encryptMailLoginName(account) {
  const key = await crypto.subtle.importKey("spki", base64ToBytes(MAIL_PUBLIC_KEY), { name: "RSAES-PKCS1-v1_5" }, false, ["encrypt"]);
  const encrypted = await crypto.subtle.encrypt({ name: "RSAES-PKCS1-v1_5" }, key, new TextEncoder().encode(account));
  return bytesToBase64(new Uint8Array(encrypted));
}
function mailXmlHeaders(cookie) {
  return {
    Cookie: cookie,
    "Content-Type": "application/xml; charset=utf-8",
    "Accept-Encoding": "gzip",
    "User-Agent": "okhttp/4.12.0"
  };
}
var Yun139Client = class {
  type;
  rootFolderId;
  linkId;
  cloudId;
  account = "";
  userDomainId = "";
  personalCloudHost = "";
  familyCloudHost = "";
  groupCloudHost = "";
  /** family 云根目录的 path，来自 data.path */
  providerRoot = "";
  customUploadPartSize;
  reportRealSize;
  useLargeThumbnail;
  useOldStreamUpload;
  /** 初始化时额外列一次根目录，提前暴露权限问题 */
  verifyOnInit;
  authorization;
  username;
  password;
  smsCode;
  mailCookies;
  ref;
  onPersist;
  onSmsRequired;
  timeZoneOffsetMinutes;
  fetchImpl;
  mailPasswordUrl;
  mailSmsUrl;
  constructor(config = {}) {
    this.authorization = (config.authorization ?? "").trim();
    this.username = (config.username ?? "").trim();
    this.password = config.password ?? "";
    this.smsCode = config.smsCode ?? "";
    this.mailCookies = (config.mailCookies ?? "").trim();
    this.type = config.type ?? META_PERSONAL_NEW;
    this.rootFolderId = config.rootFolderId ?? "";
    this.linkId = config.linkId ?? "";
    this.cloudId = config.cloudId ?? "";
    this.userDomainId = config.userDomainId ?? "";
    this.customUploadPartSize = config.customUploadPartSize ?? 0;
    this.reportRealSize = config.reportRealSize ?? true;
    this.useLargeThumbnail = config.useLargeThumbnail ?? false;
    this.useOldStreamUpload = config.useOldStreamUpload ?? false;
    this.verifyOnInit = config.verifyOnInit ?? true;
    this.onPersist = config.onPersist;
    this.onSmsRequired = config.onSmsRequired;
    this.timeZoneOffsetMinutes = config.timeZoneOffsetMinutes ?? CN_OFFSET_MINUTES;
    this.fetchImpl = config.fetchImpl ?? ((input, init) => fetch(input, init));
    this.mailPasswordUrl = config.mailPasswordUrl ?? "https://mail.10086.cn/Login/Login.ashx";
    this.mailSmsUrl = config.mailSmsUrl ?? "https://mail.10086.cn/s";
  }
  /** 复用另一份实例的凭据与路由（对应 Go 的 InitReference） */
  setReference(ref) {
    this.ref = ref;
  }
  isPersonalNew() {
    return this.type === META_PERSONAL_NEW;
  }
  isPersonal() {
    return this.type === META_PERSONAL;
  }
  isFamily() {
    return this.type === META_FAMILY;
  }
  isGroup() {
    return this.type === META_GROUP;
  }
  isShare() {
    return this.type === META_SHARE;
  }
  getAuthorization() {
    return this.ref?.authorization ?? this.authorization;
  }
  getAccount() {
    return this.ref?.account ?? this.account;
  }
  getUserDomainId() {
    return this.ref?.userDomainId ?? this.userDomainId;
  }
  getPersonalCloudHost() {
    return this.ref?.personalCloudHost ?? this.personalCloudHost;
  }
  getFamilyCloudHost() {
    return this.ref?.familyCloudHost ?? this.familyCloudHost;
  }
  getGroupCloudHost() {
    return this.ref?.groupCloudHost ?? this.groupCloudHost;
  }
  /** 凭据快照，调用方可用它覆盖自己的存储 */
  credentialSnapshot() {
    return {
      authorization: this.authorization,
      account: this.account,
      userDomainId: this.userDomainId,
      mailCookies: this.mailCookies,
      smsCode: this.smsCode
    };
  }
  /**
   * 写入新的 authorization 并顺手同步 account。
   *
   * authorization 是 `base64(pc:<account>:<token>)`，account 藏在中间，
   * 每次刷新 token 或登录成功后都要重新取出来，否则 commonAccountInfo 会带空账号。
   */
  /**
   * 换一份 authorization 进来。
   *
   * 给「别的请求已经换发过、自己蹭一下」的场景用：调用方从自己的存储里读到
   * 最新的 authorization，用这个换掉手里那份，省得再打一次换发接口。
   */
  useAuthorization(authorization) {
    this.applyAuthorization(authorization);
  }
  applyAuthorization(authorization) {
    this.authorization = authorization;
    try {
      const splits = base64DecodeUtf8(authorization).split(":");
      if (splits.length >= 3 && splits[1]) this.account = splits[1];
    } catch {
    }
  }
  async persist() {
    await this.onPersist?.(this.credentialSnapshot());
  }
  svcType() {
    return this.isFamily() ? "2" : "1";
  }
  /* ---------------- 初始化 ---------------- */
  async init() {
    if (!this.ref) {
      if (!this.isShare()) {
        await this.validateAndInitCredentials();
      }
      if (this.getAuthorization() !== "") {
        await this.refreshToken();
        if (!this.isShare()) {
          await this.queryRoutePolicy();
        }
      }
    }
    switch (this.type) {
      case META_PERSONAL_NEW:
        if (!this.rootFolderId) this.rootFolderId = "/";
        break;
      case META_PERSONAL:
        if (!this.rootFolderId) this.rootFolderId = "root";
        break;
      case META_GROUP:
        if (!this.rootFolderId) this.rootFolderId = this.cloudId;
        if (this.verifyOnInit) await this.verifyRootListable();
        break;
      case META_SHARE:
        if (!this.rootFolderId) this.rootFolderId = "root";
        if (this.rootFolderId === "root" && parseShareLink(this.linkId).length === 0) {
          throw new Error("link_id is empty");
        }
        break;
      case META_FAMILY: {
        const root = await this.getFamilyRootPath(this.cloudId);
        if (!root) throw new Error("failed to get family root path");
        this.providerRoot = root;
        if (!this.rootFolderId) this.rootFolderId = root;
        if (this.verifyOnInit) await this.verifyRootListable();
        break;
      }
      default:
        throw new Error(`139: unsupported type ${this.type}`);
    }
  }
  /** group / family 初始化时列一次根目录，提前暴露权限或 cloudID 问题 */
  async verifyRootListable() {
    const resp = await this.post(
      this.isGroup() ? "/orchestration/group-rebuild/content/v1.0/queryGroupContentList" : "/orchestration/familyCloud-rebuild/content/v1.2/queryContentList",
      this.newJson({
        ...this.isGroup() ? { groupID: this.cloudId, catalogID: posixBase(this.rootFolderId), startNumber: 1, endNumber: 1, path: this.rootFolderId } : { catalogID: this.rootFolderId === this.providerRoot ? "" : this.rootFolderId, pageInfo: { pageNum: 1, pageSize: 1 } },
        contentSortType: 0,
        sortDirection: 1
      })
    );
    if (!resp) throw new Error("139: root directory is not listable");
  }
  /* ---------------- 凭据 ---------------- */
  credentialState() {
    this.authorization = this.authorization.trim();
    this.username = this.username.trim();
    this.mailCookies = this.mailCookies.trim();
    if (this.authorization !== "") {
      if (this.authorization.toLowerCase().startsWith("basic ")) {
        throw new Error("authorization should not include Basic prefix");
      }
      return "authorization";
    }
    if (this.mailCookies !== "" && !hasCookiePair(this.mailCookies)) {
      throw new Error("MailCookies format is invalid, please check your configuration");
    }
    const hasUsername = this.username !== "";
    const hasPassword = this.password.trim() !== "";
    if (hasUsername !== hasPassword) {
      throw new Error("username and password must be provided together");
    }
    if (hasUsername) return "full_login";
    if (this.mailCookies !== "") return "cookies_only";
    throw new Error("authorization is empty and credentials are not provided");
  }
  async validateAndInitCredentials() {
    const state = this.credentialState();
    if (state === "authorization") {
      return;
    }
    if (this.mailCookies !== "" && await this.tryFastLoginWithCookies()) return;
    if (state === "cookies_only") {
      throw new Error("fast login with cookies failed, and cannot fallback to password login (missing username/password)");
    }
    try {
      await this.loginWithPassword();
    } catch (err) {
      throw new Error(`login with password failed: ${err instanceof Error ? err.message : String(err)}`);
    }
  }
  /** 现有 cookie 能否直接换 token */
  async tryFastLoginWithCookies() {
    const { sid, rmkey } = extractFastLoginCookies(this.mailCookies);
    if (sid === "" || rmkey === "") return false;
    let token;
    try {
      token = await this.step2GetSingleToken(sid);
    } catch {
      return false;
    }
    if (!token) return false;
    let authorization;
    try {
      authorization = await this.step3ThirdPartyLogin(token);
    } catch {
      return false;
    }
    this.applyAuthorization(authorization);
    await this.persist();
    return true;
  }
  async loginWithPassword() {
    if (this.username === "" || this.password === "") {
      throw new Error("username or password is empty");
    }
    const sid = await this.step1PasswordLogin();
    const token = await this.step2GetSingleToken(sid);
    const authorization = await this.step3ThirdPartyLogin(token);
    this.applyAuthorization(authorization);
    await this.persist();
    return authorization;
  }
  /**
   * authorization 剩余有效期大于 15 天时直接返回，
   * 过期或格式不对时回落到密码登录。
   */
  /**
   * 刷新 authorization。
   *
   * **token 里内嵌的过期时间不可信**：它只是签发时写进去的一个时间戳，
   * 服务端吊销会话（改密码 / 重新登录 / 清 cookie）后不会回头改它。
   * 实测遇到过内嵌还剩 25 天、刷新接口却回 `4006 token does not exist or has expired` 的情况，
   * 所以正常路径仍按内嵌时间跳过刷新（省一次请求），但鉴权失败时要能强制刷新。
   *
   * @param force 忽略内嵌过期时间，强制走一次刷新接口。
   *              刷新能换到就自愈，返回 4006 说明会话真的没了，会回落到密码登录。
   */
  async refreshToken(force = false) {
    if (this.ref) {
      await this.ref.refreshToken(force);
      return;
    }
    try {
      const decoded = base64ToBytes(this.authorization);
      const splits = new TextDecoder().decode(decoded).split(":");
      if (splits.length < 3) throw new Error("authorization is invalid, splits < 3");
      this.account = splits[1];
      const strs = splits[2].split("|");
      if (strs.length < 4) throw new Error("authorization is invalid, strs < 4");
      const expiration = Number.parseInt(strs[3], 10);
      if (Number.isNaN(expiration)) throw new Error("authorization expiration is invalid");
      const remaining = expiration - Date.now();
      if (!force) {
        if (remaining > 1e3 * 60 * 60 * 24 * 15) return;
        if (remaining < 0) throw new Error("authorization has expired");
      }
      const token = await this.doRefreshToken(splits[1], splits[2]);
      this.applyAuthorization(base64EncodeUtf8(`${splits[0]}:${splits[1]}:${token}`));
      await this.persist();
    } catch (err) {
      const cause = err instanceof Error ? err.message : String(err);
      try {
        await this.loginWithPassword();
      } catch (loginErr) {
        const detail = loginErr instanceof Error ? loginErr.message : String(loginErr);
        throw new Error(`${cause}; password login failed: ${detail}`);
      }
    }
  }
  async doRefreshToken(account, token) {
    const reqBody = `<root><token>${token}</token><account>${account}</account><clienttype>656</clienttype></root>`;
    const res = await this.fetchImpl(YUN139_REFRESH_TOKEN_URL, {
      method: "POST",
      headers: { "Content-Type": "application/xml" },
      body: reqBody
    });
    const text = await res.text();
    const parsed = safeJsonParse(text);
    const xmlReturn = text.match(/<return>([^<]*)<\/return>/)?.[1];
    const newToken = text.match(/<token>([^<]*)<\/token>/)?.[1] ?? "";
    const desc = text.match(/<desc>([^<]*)<\/desc>/)?.[1] ?? "";
    const result = xmlReturn ?? parsed?.return ?? "";
    if (result !== "0" || !newToken) {
      throw new Error(`token refresh failed: result=${result}, desc=${desc}`);
    }
    return newToken;
  }
  /* ---------------- 邮箱登录三步 ---------------- */
  async step1PasswordLogin() {
    const hashedPassword = await sha1hex(`fetion.com.cn:${this.password}`);
    const cguid = String(Date.now());
    const form = new URLSearchParams();
    form.set("UserName", this.username);
    form.set("passOld", "");
    form.set("auto", "on");
    form.set("Password", hashedPassword);
    form.set("webIndexPagePwdLogin", "1");
    form.set("pwdType", "1");
    form.set("clientId", "1003");
    form.set("authType", "2");
    const res = await this.fetchImpl(this.mailPasswordUrl, {
      method: "POST",
      redirect: "manual",
      headers: {
        accept: "text/html,application/xhtml+xml,application/xml;q=0.9,image/avif,image/webp,image/apng,*/*;q=0.8",
        "accept-language": "zh-CN,zh;q=0.9,zh-TW;q=0.8,en-US;q=0.7,en;q=0.6",
        "cache-control": "max-age=0",
        "content-type": "application/x-www-form-urlencoded",
        origin: "https://mail.10086.cn",
        referer: `https://mail.10086.cn/default.html?&s=1&v=0&u=${encodeURIComponent(base64EncodeUtf8(this.username))}&m=1&ec=S001&resource=indexLogin&clientid=1003&auto=on&cguid=${cguid}&mtime=45`,
        "user-agent": "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/141.0.0.0 Safari/537.36 Edg/141.0.0.0",
        Cookie: this.mailCookies
      },
      body: form.toString()
    });
    const responseCookies = readSetCookies(res);
    this.mailCookies = mergeMailCookieHeader(this.mailCookies, responseCookies);
    const location = res.headers.get("location") ?? "";
    if (location !== "") {
      const riskCode = mailRiskCode(location);
      if (riskCode !== "") {
        if (smsSceneForRisk(riskCode) === void 0) {
          throw new Error(`139 Mail risk control triggered: ${riskCode}`);
        }
        if (this.smsCode.trim() === "") {
          await this.sendSMSVerificationCode(riskCode);
          await this.persist();
          const reason = "139 Mail SMS verification code sent; fill sms_code and save the storage again";
          await this.onSmsRequired?.({ reason });
          throw new Error(reason);
        }
        return this.verifySMSCode(riskCode);
      }
      const sid2 = new URL(location, "https://mail.10086.cn").searchParams.get("sid") ?? "";
      if (sid2 !== "") return sid2;
    }
    const sid = responseCookies.find((cookie) => (cookie.name === "Os_SSo_Sid" || cookie.name === "sid") && cookie.value !== "")?.value ?? "";
    if (sid !== "") return sid;
    throw new Error("failed to extract sid from login response");
  }
  async step2GetSingleToken(sid) {
    const rmkey = this.mailCookies.split(";").map((part) => part.trim()).find((part) => part.startsWith("RMKEY="));
    if (!rmkey) throw new Error("RMKEY not found in MailCookies");
    const url = `${YUN139_MAIL_ARTIFACT_URL}?func=${encodeURIComponent("umc:getArtifact")}&sid=${encodeURIComponent(sid)}&cguid=${Date.now()}`;
    const res = await this.fetchImpl(url, {
      method: "POST",
      headers: {
        Cookie: rmkey,
        "Content-Type": "text/xml; charset=utf-8",
        "Accept-Encoding": "gzip",
        "User-Agent": "okhttp/4.12.0"
      }
    });
    const text = await res.text();
    const artifact = String(jsonGet(safeJsonParse(text), "var", "artifact") ?? "");
    if (!artifact) throw new Error("failed to extract dycpwd from artifact exchange response");
    return artifact;
  }
  async step3ThirdPartyLogin(dycpwd) {
    const body = {
      clientkey_decrypt: "l3TryM&Q+X7@dzwk)qP",
      clienttype: "886",
      cpid: "507",
      dycpwd,
      extInfo: { ifOpenAccount: "0" },
      loginMode: "0",
      msisdn: this.username,
      pintype: "13",
      secinfo: (await sha1hex(`fetion.com.cn:${dycpwd}`)).toUpperCase(),
      version: "20250901"
    };
    const headers = {
      "hcy-cool-flag": "1",
      "x-huawei-channelSrc": "10246600",
      "x-sdk-channelSrc": "",
      "x-MM-Source": "0",
      "x-UserAgent": "android|23116PN5BC|android15|1.2.6|||1440x3200|10246600",
      "x-DeviceInfo": "4|127.0.0.1|5|1.2.6|Xiaomi|23116PN5BC||02-00-00-00-00-00|android 15|1440x3200|android|||",
      "Content-Type": "text/plain;charset=UTF-8",
      "Accept-Encoding": "gzip",
      "User-Agent": "okhttp/3.12.2"
    };
    const decryptedLayer1 = await this.encryptedRequest(YUN139_THIRD_LOGIN_URL, body, headers, hexToBytes(KEY_HEX_1));
    const hexInner = String(jsonGet(decryptedLayer1, "data") ?? "");
    if (!hexInner) throw new Error("missing data field in first layer decryption result");
    const finalJson = new TextDecoder().decode(await aesEcbDecrypt(hexToBytes(hexInner), hexToBytes(KEY_HEX_2)));
    const parsed = safeJsonParse(finalJson) ?? {};
    const authToken = parsed.authToken ?? "";
    if (!authToken) throw new Error("failed to extract authToken from final decryption result");
    const account = parsed.account ?? "";
    const userDomainId = parsed.userDomainId ?? "";
    if (!account || !userDomainId) throw new Error("failed to extract account or userDomainId from final decryption result");
    this.userDomainId = userDomainId;
    return base64EncodeUtf8(`pc:${account}:${authToken}`);
  }
  async sendSMSVerificationCode(riskCode) {
    const scene = smsSceneForRisk(riskCode);
    if (scene === void 0) {
      throw new Error(`139 Mail risk control does not support SMS verification: ${riskCode}`);
    }
    const loginName = await encryptMailLoginName(this.username);
    const body = "<object>" + xmlField("loginName", loginName) + xmlField("fv", "4") + xmlField("clientId", "1003") + xmlField("eMode", "1") + xmlField("loginFailureUrl", "") + xmlField("loginSuccessUrl", "") + xmlField("verifyCode", "") + xmlField("version", "1.0") + xmlField("scene", String(scene)) + "</object>";
    const res = await this.fetchImpl(
      `${this.mailSmsUrl}?func=${encodeURIComponent("login:sendSmsCodeByScene")}&cguid=${Date.now()}`,
      { method: "POST", headers: mailXmlHeaders(this.mailCookies), body }
    );
    const text = await res.text();
    this.mailCookies = mergeMailCookieHeader(this.mailCookies, readSetCookies(res));
    const response = parseMailLoginResponse(text);
    if (response.code === "S_OK") return;
    switch (response.code) {
      case "PML401010021":
      case "PML401010022":
        throw new Error(`139 Mail requires picture verification before SMS can be sent: ${response.code}`);
      case "PML404010001":
        throw new Error("139 Mail SMS verification code was requested too frequently");
      case "PML401010002":
        throw new Error("139 Mail rejected the SMS verification parameters");
      default:
        throw new Error(`send 139 Mail SMS verification code failed: code=${response.code} summary=${response.summary}`);
    }
  }
  async verifySMSCode(riskCode) {
    if (smsSceneForRisk(riskCode) === void 0) {
      throw new Error(`139 Mail risk control does not support SMS verification: ${riskCode}`);
    }
    const loginName = await encryptMailLoginName(this.username);
    const pwdType = riskCode === "MW0016" ? xmlField("pwdType", "1") : "";
    const body = "<object>" + xmlField("clientId", "1003") + xmlField("version", "4") + xmlField("loginType", "0") + xmlField("authType", "2") + xmlField("loginName", loginName) + xmlField("eMode", "1") + xmlField("loginPassword", await sha1hex(`fetion.com.cn:${this.smsCode}`)) + xmlField("createAutoLoginSecretKey", "1") + xmlField("verifyCode", "") + xmlField("verifyAgentId", "") + xmlField("reqFrom", "3") + xmlField("needWCookie", "1") + pwdType + "</object>";
    const res = await this.fetchImpl(
      `${this.mailSmsUrl}?func=${encodeURIComponent("/login/inlogin.action")}&cguid=${Date.now()}`,
      { method: "POST", headers: mailXmlHeaders(this.mailCookies), body }
    );
    const text = await res.text();
    this.mailCookies = mergeMailCookieHeader(this.mailCookies, readSetCookies(res));
    const response = parseMailLoginResponse(text);
    if (response.code !== "S_OK") {
      throw new Error(`verify 139 Mail SMS code failed: code=${response.code} summary=${response.summary}`);
    }
    let sid = "";
    if (response.loginSuccessUrl) {
      sid = new URL(response.loginSuccessUrl, "https://mail.10086.cn").searchParams.get("sid") ?? "";
    }
    if (sid === "") sid = findCookieValue(this.mailCookies, ["Os_SSo_Sid", "sid"]);
    if (sid === "") throw new Error("139 Mail SMS verification succeeded but did not return sid");
    this.smsCode = "";
    return sid;
  }
  /* ---------------- 请求 ---------------- */
  /** 老接口：yun.139.com + mcloud-sign */
  async post(pathname, body) {
    return this.signedRequest(YUN139_BASE + pathname, "POST", body);
  }
  /** 家庭云/共享群的 isbo 适配层，同样带 mcloud-sign */
  async isboPost(pathname, body) {
    return this.signedRequest(YUN139_GROUP_ADAPTER_URL + pathname, "POST", body, { tolerateResultCode: true });
  }
  async signedRequest(url, method, body, options = {}) {
    const payload = body === void 0 ? void 0 : JSON.stringify(body);
    const randStr = randomString(16);
    const ts = formatDateTime(/* @__PURE__ */ new Date(), this.timeZoneOffsetMinutes);
    const sign = calSign(payload ?? "", ts, randStr);
    const res = await this.fetchImpl(url, {
      method,
      headers: {
        Accept: "application/json, text/plain, */*",
        // fetch 对字符串 body 默认发 text/plain，不显式声明会被接口以 415 拒掉
        "Content-Type": "application/json",
        "CMS-DEVICE": "default",
        Authorization: `Basic ${this.getAuthorization()}`,
        "mcloud-channel": "1000101",
        "mcloud-client": "10701",
        "mcloud-sign": `${ts},${randStr},${sign}`,
        "mcloud-version": "7.14.0",
        Origin: "https://yun.139.com",
        Referer: "https://yun.139.com/w/",
        "x-DeviceInfo": "||9|7.14.0|chrome|120.0.0.0|||windows 10||zh-CN|||",
        "x-huawei-channelSrc": "10000034",
        "x-inner-ntwk": "2",
        "x-m4c-caller": "PC",
        "x-m4c-src": "10002",
        "x-SvcType": this.svcType(),
        "Inner-Hcy-Router-Https": "1"
      },
      body: payload
    });
    const text = await res.text();
    const parsed = safeJsonParse(text);
    if (!parsed) throw new Error(`139: invalid response (status ${res.status}): ${text.slice(0, 200)}`);
    if (!parsed.success) {
      if (options.tolerateResultCode && isBatchOprSuccess(parsed)) return parsed;
      const code = String(parsed.code ?? "");
      const detail = String(parsed.message ?? "");
      if (AUTH_ERROR_CODES.has(code)) throw new Yun139AuthError(code, authFailureMessage(code, detail));
      throw new Error(detail || `139 request failed: code ${code}`);
    }
    return parsed;
  }
  /** 新接口：走路由策略拿到的域名 + 新的一套请求头 */
  async newPost(pathname, body) {
    const host = this.isFamily() || this.isGroup() ? this.getGroupCloudHost() : this.getPersonalCloudHost();
    return this.newRequest(host + pathname, body);
  }
  /** 个人云新版接口 */
  async personalPost(pathname, body) {
    return this.newRequest(this.getPersonalCloudHost() + pathname, body);
  }
  async newRequest(url, body) {
    const payload = body === void 0 ? void 0 : JSON.stringify(body);
    const randStr = randomString(16);
    const ts = formatDateTime(/* @__PURE__ */ new Date(), this.timeZoneOffsetMinutes);
    const sign = calSign(payload ?? "", ts, randStr);
    const res = await this.fetchImpl(url, {
      method: "POST",
      headers: {
        Accept: "application/json, text/plain, */*",
        "Content-Type": "application/json",
        Authorization: `Basic ${this.getAuthorization()}`,
        Caller: "web",
        "Cms-Device": "default",
        "Mcloud-Channel": "1000101",
        "Mcloud-Client": "10701",
        "Mcloud-Route": "001",
        "Mcloud-Sign": `${ts},${randStr},${sign}`,
        "Mcloud-Version": "7.14.0",
        "x-DeviceInfo": "||9|7.14.0|chrome|120.0.0.0|||windows 10||zh-CN|||",
        "x-huawei-channelSrc": "10000034",
        "x-inner-ntwk": "2",
        "x-m4c-caller": "PC",
        "x-m4c-src": "10002",
        "x-SvcType": this.svcType(),
        "X-Yun-Api-Version": "v1",
        "X-Yun-App-Channel": "10000034",
        "X-Yun-Channel-Source": "10000034",
        "X-Yun-Client-Info": "||13|7.14.0|chrome|120.0.0.0|||windows 10||zh-CN|||dW5kZWZpbmVk||",
        "X-Yun-Module-Type": "100",
        "X-Yun-Svc-Type": "1"
      },
      body: payload
    });
    const text = await res.text();
    const parsed = safeJsonParse(text);
    if (!parsed) throw new Error(`139: invalid response (status ${res.status}): ${text.slice(0, 200)}`);
    if (!parsed.success) {
      const code = String(parsed.code ?? "");
      const detail = String(parsed.message ?? "");
      if (AUTH_ERROR_CODES.has(code)) throw new Yun139AuthError(code, authFailureMessage(code, detail));
      throw new Error(detail || `139 request failed: code ${code}`);
    }
    return parsed;
  }
  /** 拉取路由策略，解析出个人云/家庭云/共享群的网关域名 */
  async queryRoutePolicy() {
    const resp = await this.requestRoutePolicy({
      userInfo: { userType: 1, accountType: 1, accountName: this.getAccount() },
      modAddrType: 1
    });
    for (const policy of resp.data?.routePolicyList ?? []) {
      switch (policy.modName) {
        case "personal":
          this.personalCloudHost = policy.httpsUrl;
          break;
        case "group":
          this.groupCloudHost = policy.httpsUrl;
          break;
        case "family":
          this.familyCloudHost = policy.httpsUrl;
          break;
      }
    }
    if (!this.personalCloudHost) throw new Error("PersonalCloudHost is empty");
    if (this.isGroup() || this.isFamily()) {
      if (!this.groupCloudHost) throw new Error("GroupCloudHost is empty");
      if (!this.familyCloudHost) throw new Error("FamilyCloudHost is empty");
    }
  }
  async requestRoutePolicy(body) {
    const payload = JSON.stringify(body);
    const randStr = randomString(16);
    const ts = formatDateTime(/* @__PURE__ */ new Date(), this.timeZoneOffsetMinutes);
    const sign = calSign(payload, ts, randStr);
    const res = await this.fetchImpl(YUN139_ROUTE_POLICY_URL, {
      method: "POST",
      headers: {
        Accept: "application/json, text/plain, */*",
        // fetch 对字符串 body 默认发 text/plain，不显式声明会被接口以 415 拒掉
        "Content-Type": "application/json",
        "CMS-DEVICE": "default",
        Authorization: `Basic ${this.getAuthorization()}`,
        "mcloud-channel": "1000101",
        "mcloud-client": "10701",
        "mcloud-sign": `${ts},${randStr},${sign}`,
        "mcloud-version": "7.14.0",
        Origin: "https://yun.139.com",
        Referer: "https://yun.139.com/w/",
        "x-DeviceInfo": "||9|7.14.0|chrome|120.0.0.0|||windows 10||zh-CN|||",
        "x-huawei-channelSrc": "10000034",
        "x-inner-ntwk": "2",
        "x-m4c-caller": "PC",
        "x-m4c-src": "10002",
        "x-SvcType": this.svcType(),
        "Inner-Hcy-Router-Https": "1"
      },
      body: payload
    });
    const text = await res.text();
    const parsed = safeJsonParse(text);
    if (!parsed) throw new Error(`139: invalid route policy response: ${text.slice(0, 200)}`);
    if (!parsed.success) {
      const code = String(parsed.code ?? "");
      const detail = String(parsed.message ?? "");
      if (AUTH_ERROR_CODES.has(code)) throw new Yun139AuthError(code, authFailureMessage(code, detail));
      throw new Error(detail || "139 route policy failed");
    }
    return parsed;
  }
  /** 家庭云 / 相册接口的 AES 加密请求 */
  async andAlbumRequest(pathname, body) {
    const url = `${this.getFamilyCloudHost()}/andAlbum/openApi${pathname}`;
    return this.encryptedRequest(url, body, {
      authorization: `Basic ${this.getAuthorization()}`,
      "x-svctype": "2",
      "hcy-cool-flag": "1",
      "api-version": "v2",
      "x-huawei-channelsrc": "10246600",
      "x-sdk-channelsrc": "",
      "x-mm-source": "0",
      // 重要参数，不能改
      "x-deviceinfo": "1|127.0.0.1|1|12.3.2|Xiaomi|23116PN5BC||02-00-00-00-00-00|android 15|1440x3200|android|zh||||032|0|",
      "content-type": "application/json; charset=utf-8",
      "user-agent": "okhttp/4.11.0",
      "accept-encoding": "gzip"
    }, hexToBytes(KEY_HEX_1));
  }
  /** 分享接口的 AES 加密请求 */
  async sharePost(pathname, body) {
    return this.encryptedRequest(YUN139_SHARE_BASE + pathname, body, this.shareHeaders(), new TextEncoder().encode(SHARE_AES_KEY_TEXT));
  }
  shareHeaders() {
    let authorization = this.getAuthorization();
    if (authorization !== "" && !authorization.toLowerCase().startsWith("basic ")) authorization = `Basic ${authorization}`;
    const headers = {
      "User-Agent": "Mozilla/5.0 (X11; Linux x86_64; rv:140.0) Gecko/20100101 Firefox/140.0",
      Accept: "application/json, text/plain, */*",
      "Content-Type": "application/json;charset=UTF-8",
      "X-Deviceinfo": "||9|12.27.0|firefox|140.0|||linux unknown|1920X526|zh-CN|||",
      "hcy-cool-flag": "1",
      "CMS-DEVICE": "default",
      "x-m4c-caller": "PC",
      "X-Yun-Api-Version": "v1",
      Origin: "https://yun.139.com",
      Referer: "https://yun.139.com/"
    };
    if (authorization !== "") headers.Authorization = authorization;
    return headers;
  }
  /**
   * 通用 AES/CBC 加解密请求体流程。
   *
   * 请求体按键名排序 → 随机 IV → AES-CBC → base64(iv + ciphertext)；
   * 响应先 base64 解码，前 16 字节是 IV。
   */
  async encryptedRequest(url, body, headers, aesKey) {
    const sortedJson = sortedJsonStringify(body);
    const iv = randomBytes(16);
    const encrypted = await aesCbcEncrypt(new TextEncoder().encode(sortedJson), aesKey, iv);
    const payload = bytesToBase64(concatBytes(iv, encrypted));
    const res = await this.fetchImpl(url, {
      method: "POST",
      headers: { ...headers, "Content-Type": headers["Content-Type"] ?? headers["content-type"] ?? "text/plain;charset=UTF-8" },
      body: payload
    });
    const text = await res.text();
    if (res.status !== 200) {
      throw new Error(`139 encrypted request: unexpected status ${res.status}: ${text.slice(0, 200)}`);
    }
    let decrypted;
    if (text.startsWith("{")) {
      decrypted = text;
    } else {
      const decoded = base64ToBytes(text.trim());
      if (decoded.length < 16) {
        throw new Error(`139 encrypted request: decoded response too short (${decoded.length})`);
      }
      const respIv = decoded.slice(0, 16);
      decrypted = new TextDecoder().decode(await aesCbcDecrypt(decoded.slice(16), aesKey, respIv));
    }
    return safeJsonParse(decrypted) ?? decrypted;
  }
  /* ---------------- 杂项 ---------------- */
  /** family / group 请求的公共字段，公共字段覆盖同名入参 */
  newJson(data) {
    return {
      ...data,
      catalogType: 3,
      cloudID: this.cloudId,
      cloudType: 1,
      commonAccountInfo: {
        account: this.getAccount(),
        accountType: 1
      }
    };
  }
  /** 目录对象的完整 path，根目录需要补 root:/ 前缀 */
  dirPath(dir) {
    const currentPath = dir.path ?? "";
    if (currentPath === "") {
      return this.isFamily() ? `root:/${dir.id}` : dir.id;
    }
    return posixJoin(currentPath, dir.id);
  }
  /** 分片大小，超过 30GB 时用 512MB，否则 100MB */
  getPartSize(size) {
    if (this.customUploadPartSize !== 0) return this.customUploadPartSize;
    if (size / GB > 30) return 512 * MB;
    return 100 * MB;
  }
  /** 查询家庭云根目录 path（已去掉 root:/ 前缀） */
  async getFamilyRootPath(cloudID) {
    const body = {
      catalogID: "",
      catalogType: 3,
      cloudID,
      cloudType: 1,
      commonAccountInfo: { account: this.getAccount(), accountType: 1 },
      contentSortType: 0,
      pageInfo: { pageNum: 1, pageSize: 1 },
      sortDirection: 1
    };
    const parsed = await this.post("/orchestration/familyCloud-rebuild/content/v1.2/queryContentList", body);
    const data = parsed.data ?? {};
    const stripRoot = (value) => value.trim().replace(/^root:\//, "").replace(/^root:/, "");
    const path = typeof data.path === "string" ? data.path : "";
    if (path !== "") return stripRoot(path);
    const catalogs = Array.isArray(data.cloudCatalogList) ? data.cloudCatalogList : [];
    const firstPath = typeof catalogs[0]?.path === "string" ? catalogs[0].path : "";
    if (firstPath !== "") return stripRoot(firstPath);
    throw new Error("no path found in family response");
  }
  /** 查询共享群上层信息，优先 parentCatalogID，回退 catalogList[0].path */
  async getGroupRootByCloudID(cloudID) {
    const body = {
      groupID: cloudID,
      commonAccountInfo: { account: this.getAccount(), accountType: 1 },
      pageInfo: { pageNum: 1, pageSize: 1 }
    };
    const parsed = await this.post("/orchestration/group-rebuild/catalog/v1.0/queryGroupContentList", body);
    const data = parsed.data ?? {};
    const result = data.getGroupContentResult;
    if (!result) throw new Error("invalid group response data");
    const parentCatalogID = typeof result.parentCatalogID === "string" ? result.parentCatalogID : "";
    if (parentCatalogID !== "") return parentCatalogID;
    const catalogs = Array.isArray(result.catalogList) ? result.catalogList : [];
    const firstPath = typeof catalogs[0]?.path === "string" ? catalogs[0].path : "";
    if (firstPath !== "") return firstPath;
    throw new Error("no root found in group response");
  }
  /** 容量详情，需要 userDomainId */
  async getDiskQuotaDetail() {
    return this.signedRequest(YUN139_QUOTA_URL, "POST", { userDomainId: this.getUserDomainId() });
  }
};
function concatBytes(a, b) {
  const out = new Uint8Array(a.length + b.length);
  out.set(a, 0);
  out.set(b, a.length);
  return out;
}

// src/139pan/file.ts
function isTruthy(value) {
  if (typeof value === "boolean") return value;
  if (typeof value === "number") return value !== 0;
  if (typeof value === "string") return value === "true" || value === "1";
  return false;
}
var Yun139File = class {
  constructor(client) {
    this.client = client;
  }
  /** 各类型的根目录对象，用于配合 list() */
  rootObject() {
    return {
      id: this.client.rootFolderId,
      name: "root",
      isFolder: true,
      size: 0,
      path: this.client.isFamily() ? this.client.providerRoot : ""
    };
  }
  async list(dir) {
    switch (this.client.type) {
      case META_PERSONAL_NEW:
        return this.personalGetFiles(dir.id);
      case META_PERSONAL:
        return this.getFiles(dir.id);
      case META_FAMILY:
        return this.familyGetFiles(dir.id);
      case META_GROUP:
        return this.groupGetFiles(dir.id);
      case META_SHARE:
        throw new Error("139: use Yun139Share for share type listing");
      default:
        throw new Error(`139: unsupported type ${this.client.type}`);
    }
  }
  /* ---------------- 列表 ---------------- */
  /** 个人云旧版目录列表 */
  async getFiles(catalogID) {
    const files = [];
    let start = 0;
    const limit = 100;
    for (; ; ) {
      const resp = await this.client.post("/orchestration/personalCloud/catalog/v1.0/getDisk", {
        catalogID,
        sortDirection: 1,
        startNumber: start + 1,
        endNumber: start + limit,
        filterType: 0,
        catalogSortType: 0,
        contentSortType: 0,
        commonAccountInfo: { account: this.client.getAccount(), accountType: 1 }
      });
      const result = resp.data.getDiskResult;
      for (const catalog of result.catalogList ?? []) {
        files.push({
          id: catalog.catalogID,
          name: catalog.catalogName,
          size: 0,
          isFolder: true,
          modified: getTime(catalog.updateTime),
          ctime: getTime(catalog.createTime)
        });
      }
      for (const content of result.contentList ?? []) {
        files.push({
          id: content.contentID,
          name: content.contentName,
          size: content.contentSize,
          isFolder: false,
          modified: getTime(content.updateTime),
          ctime: getTime(content.createTime),
          thumbnail: content.thumbnailURL,
          digest: content.digest
        });
      }
      if (start + limit >= result.nodeCount) break;
      start += limit;
    }
    return files;
  }
  /** 家庭云目录列表 */
  async familyGetFiles(catalogID) {
    const files = [];
    let pageNum = 1;
    for (; ; ) {
      const data = this.client.newJson({
        catalogID,
        contentSortType: 0,
        pageInfo: { pageNum, pageSize: 100 },
        sortDirection: 1
      });
      if (catalogID === this.client.providerRoot) data.catalogID = "";
      const resp = await this.client.post("/orchestration/familyCloud-rebuild/content/v1.2/queryContentList", data);
      const result = resp.data ?? {};
      const currentPath = result.path ?? "";
      for (const catalog of result.cloudCatalogList ?? []) {
        files.push({
          id: catalog.catalogID,
          name: catalog.catalogName,
          size: 0,
          isFolder: true,
          modified: getTime(catalog.lastUpdateTime),
          ctime: getTime(catalog.createTime),
          // 文件夹上一级的 path
          path: currentPath
        });
      }
      for (const content of result.cloudContentList ?? []) {
        files.push({
          id: content.contentID,
          name: content.contentName,
          size: content.contentSize,
          isFolder: false,
          modified: getTime(content.lastUpdateTime),
          ctime: getTime(content.createTime),
          path: currentPath,
          thumbnail: content.thumbnailURL
        });
      }
      if (!result.totalCount) break;
      pageNum++;
    }
    return files;
  }
  /** 共享群目录列表 */
  async groupGetFiles(catalogID) {
    const files = [];
    let pageNum = 1;
    for (; ; ) {
      const data = this.client.newJson({
        groupID: this.client.cloudId,
        catalogID: posixBase(catalogID),
        contentSortType: 0,
        sortDirection: 1,
        startNumber: pageNum,
        endNumber: pageNum + 99,
        path: posixJoin(this.client.rootFolderId, catalogID)
      });
      const resp = await this.client.post("/orchestration/group-rebuild/content/v1.0/queryGroupContentList", data);
      const result = resp.data.getGroupContentResult;
      const parentPath = result.parentCatalogID;
      for (const catalog of result.catalogList ?? []) {
        files.push({
          id: catalog.catalogID,
          name: catalog.catalogName,
          size: 0,
          isFolder: true,
          modified: getTime(catalog.updateTime),
          ctime: getTime(catalog.createTime),
          // 文件夹的真实 path，root:/ 开头
          path: catalog.path
        });
      }
      for (const content of result.contentList ?? []) {
        files.push({
          id: content.contentID,
          name: content.contentName,
          size: content.contentSize,
          isFolder: false,
          modified: getTime(content.updateTime),
          ctime: getTime(content.createTime),
          path: parentPath,
          thumbnail: content.thumbnailURL
        });
      }
      if (pageNum + 99 > result.nodeCount) break;
      pageNum += 100;
    }
    return files;
  }
  /** 个人云新版目录列表，游标分页 */
  async personalGetFiles(fileId) {
    const files = [];
    let nextPageCursor = "";
    for (; ; ) {
      const resp = await this.client.personalPost("/file/list", {
        imageThumbnailStyleList: ["Small", "Large"],
        orderBy: "updated_at",
        orderDirection: "DESC",
        pageInfo: { pageCursor: nextPageCursor, pageSize: 100 },
        parentFileId: fileId
      });
      nextPageCursor = resp.data.nextPageCursor ?? "";
      for (const item of resp.data.items ?? []) {
        const isFolder = item.type === "folder";
        const common = {
          id: item.fileId,
          name: item.name,
          size: item.size,
          isFolder,
          modified: getPersonalTime(item.updatedAt),
          ctime: getPersonalTime(item.createdAt)
        };
        if (isFolder) {
          files.push({ ...common, size: 0 });
          continue;
        }
        const thumbnails = item.thumbnailUrls ?? [];
        let thumbnail = "";
        if (this.client.useLargeThumbnail) {
          thumbnail = thumbnails.find((t) => t.style.includes("Large"))?.url ?? "";
        }
        if (!thumbnail && thumbnails.length > 0) {
          thumbnail = thumbnails[thumbnails.length - 1].url;
        }
        files.push({ ...common, thumbnail });
      }
      if (nextPageCursor === "") break;
    }
    return files;
  }
  /* ---------------- 直链 ---------------- */
  async link(file) {
    if (file.isFolder) throw new Error("139: link requested for a folder");
    const currentPath = file.path ?? "";
    switch (this.client.type) {
      case META_PERSONAL_NEW:
        return { url: await this.personalGetLink(file.id) };
      case META_PERSONAL:
        return { url: await this.getLink(file.id) };
      case META_FAMILY:
        return { url: await this.familyGetLink(file.id, currentPath) };
      case META_GROUP:
        return { url: await this.groupGetLink(file.id, currentPath) };
      case META_SHARE:
        throw new Error("139: use Yun139Share for share type links");
      default:
        throw new Error(`139: unsupported type ${this.client.type}`);
    }
  }
  async getLink(contentId) {
    const resp = await this.client.post("/orchestration/personalCloud/uploadAndDownload/v1.0/downloadRequest", {
      appName: "",
      contentID: contentId,
      commonAccountInfo: { account: this.client.getAccount(), accountType: 1 }
    });
    return String(jsonGet(resp, "data", "downloadURL") ?? "");
  }
  async familyGetLink(contentId, path) {
    const resp = await this.client.post("/orchestration/familyCloud-rebuild/content/v1.0/getFileDownLoadURL", this.client.newJson({ contentID: contentId, path }));
    return String(jsonGet(resp, "data", "downloadURL") ?? "");
  }
  async groupGetLink(contentId, path) {
    const resp = await this.client.post(
      "/orchestration/group-rebuild/groupManage/v1.0/getGroupFileDownLoadURL",
      this.client.newJson({ contentID: contentId, groupID: this.client.cloudId, path })
    );
    return String(jsonGet(resp, "data", "downloadURL") ?? "");
  }
  async personalGetLink(fileId) {
    const resp = await this.client.personalPost("/file/getDownloadUrl", { fileId });
    const cdnUrl = String(jsonGet(resp, "data", "cdnUrl") ?? "");
    if (cdnUrl !== "" && isTruthy(jsonGet(resp, "data", "cdnSwitch"))) return cdnUrl;
    return String(jsonGet(resp, "data", "url") ?? "");
  }
  /* ---------------- 目录与文件变更 ---------------- */
  async mkdir(parentDir, dirName) {
    if (this.client.isShare()) throw new Error("139: mkdir is not supported for share type");
    const commonAccountInfo = { account: this.client.getAccount(), accountType: 1 };
    switch (this.client.type) {
      case META_PERSONAL_NEW:
        await this.client.personalPost("/file/create", {
          parentFileId: parentDir.id,
          name: dirName,
          description: "",
          type: "folder",
          fileRenameMode: "force_rename"
        });
        return;
      case META_PERSONAL:
        await this.client.post("/orchestration/personalCloud/catalog/v1.0/createCatalogExt", {
          createCatalogExtReq: {
            parentCatalogID: parentDir.id,
            newCatalogName: dirName,
            commonAccountInfo
          }
        });
        return;
      case META_FAMILY:
        await this.client.post("/orchestration/familyCloud-rebuild/cloudCatalog/v1.0/createCloudDoc", {
          cloudID: this.client.cloudId,
          commonAccountInfo,
          docLibName: dirName,
          path: this.client.dirPath(parentDir)
        });
        return;
      case META_GROUP:
        await this.client.post("/orchestration/group-rebuild/catalog/v1.0/createGroupCatalog", {
          catalogName: dirName,
          commonAccountInfo,
          groupID: this.client.cloudId,
          parentFileId: parentDir.id,
          path: this.client.dirPath(parentDir)
        });
        return;
      default:
        throw new Error(`139: unsupported type ${this.client.type}`);
    }
  }
  async move(src, dstDir) {
    if (this.client.isShare()) throw new Error("139: move is not supported for share type");
    const commonAccountInfo = { account: this.client.getAccount(), accountType: 1 };
    const contentList = src.isFolder ? [] : [src.id];
    const catalogList = src.isFolder ? [src.id] : [];
    switch (this.client.type) {
      case META_PERSONAL_NEW:
        await this.client.personalPost("/file/batchMove", { fileIds: [src.id], toParentFileId: dstDir.id });
        return src;
      case META_GROUP:
        await this.client.post("/orchestration/group-rebuild/task/v1.0/createBatchOprTask", {
          taskType: 3,
          srcType: 2,
          srcGroupID: this.client.cloudId,
          destType: 2,
          destGroupID: this.client.cloudId,
          destPath: dstDir.path ?? "",
          contentList,
          catalogList,
          commonAccountInfo
        });
        return src;
      case META_PERSONAL:
        await this.client.post("/orchestration/personalCloud/batchOprTask/v1.0/createBatchOprTask", {
          createBatchOprTaskReq: {
            taskType: 3,
            actionType: "304",
            taskInfo: {
              contentInfoList: contentList,
              catalogInfoList: catalogList,
              newCatalogID: dstDir.id
            },
            commonAccountInfo
          }
        });
        return src;
      case META_FAMILY: {
        const resp = await this.client.isboPost("/isbo/openApi/createBatchOprTask", {
          catalogList: src.isFolder ? [this.client.dirPath(src)] : [],
          accountInfo: { accountName: this.client.getAccount(), accountType: "1" },
          contentList: src.isFolder ? [] : [this.client.dirPath(src)],
          destCatalogID: dstDir.id,
          destGroupID: this.client.cloudId,
          destPath: this.client.dirPath(dstDir),
          destType: 0,
          srcGroupID: this.client.cloudId,
          srcType: 0,
          taskType: 3
        });
        if (resp.result?.resultCode !== "0") {
          throw new Error(`failed to move in family cloud: ${resp.result?.resultDesc ?? ""}`);
        }
        return src;
      }
      default:
        throw new Error(`139: unsupported type ${this.client.type}`);
    }
  }
  async rename(obj, newName) {
    if (this.client.isShare()) throw new Error("139: rename is not supported for share type");
    const commonAccountInfo = { account: this.client.getAccount(), accountType: 1 };
    const path = obj.path ?? "";
    switch (this.client.type) {
      case META_PERSONAL_NEW:
        await this.client.personalPost("/file/update", { fileId: obj.id, name: newName, description: "" });
        return;
      case META_PERSONAL:
        await this.client.post(
          obj.isFolder ? "/orchestration/personalCloud/catalog/v1.0/updateCatalogInfo" : "/orchestration/personalCloud/content/v1.0/updateContentInfo",
          obj.isFolder ? { catalogID: obj.id, catalogName: newName, commonAccountInfo } : { contentID: obj.id, contentName: newName, commonAccountInfo }
        );
        return;
      case META_GROUP:
        await this.client.post(
          obj.isFolder ? "/orchestration/group-rebuild/catalog/v1.0/modifyGroupCatalog" : "/orchestration/group-rebuild/content/v1.0/modifyGroupContent",
          obj.isFolder ? { groupID: this.client.cloudId, modifyCatalogID: obj.id, modifyCatalogName: newName, path, commonAccountInfo } : { groupID: this.client.cloudId, contentID: obj.id, contentName: newName, path, commonAccountInfo }
        );
        return;
      case META_FAMILY: {
        if (!obj.isFolder) {
          await this.client.post("/orchestration/familyCloud-rebuild/photoContent/v1.0/modifyContentInfo", {
            contentID: obj.id,
            contentName: newName,
            commonAccountInfo,
            path
          });
          return;
        }
        const resp = await this.client.andAlbumRequest("/modifyCloudDocV2", {
          catalogType: 3,
          cloudID: this.client.cloudId,
          commonAccountInfo: { account: this.client.getAccount(), accountType: "1" },
          docLibName: newName,
          docLibraryID: obj.id,
          path: this.client.dirPath(obj)
        });
        if (resp.result?.resultCode !== "0") {
          throw new Error(`failed to rename family folder: ${resp.result?.resultDesc ?? ""}`);
        }
        return;
      }
      default:
        throw new Error(`139: unsupported type ${this.client.type}`);
    }
  }
  async copy(src, dstDir) {
    if (this.client.isShare()) throw new Error("139: copy is not supported for share type");
    const commonAccountInfo = { account: this.client.getAccount(), accountType: 1 };
    switch (this.client.type) {
      case META_PERSONAL_NEW:
        await this.client.personalPost("/file/batchCopy", { fileIds: [src.id], toParentFileId: dstDir.id });
        return;
      case META_PERSONAL:
        await this.client.post("/orchestration/personalCloud/batchOprTask/v1.0/createBatchOprTask", {
          createBatchOprTaskReq: {
            taskType: 3,
            actionType: 309,
            taskInfo: {
              contentInfoList: src.isFolder ? [] : [src.id],
              catalogInfoList: src.isFolder ? [src.id] : [],
              newCatalogID: dstDir.id
            },
            commonAccountInfo
          }
        });
        return;
      case META_GROUP: {
        const sourcePath = posixJoin("root:/", src.path ?? "", src.id);
        await this.client.andAlbumRequest("/copyContentCatalog", {
          commonAccountInfo: { accountType: "1", accountUserId: this.client.getUserDomainId() },
          destCatalogID: posixJoin("root:/", dstDir.path ?? "", dstDir.id),
          destCloudID: this.client.cloudId,
          sourceCatalogIDs: src.isFolder ? [sourcePath] : [],
          sourceCloudID: this.client.cloudId,
          sourceContentIDs: src.isFolder ? [] : [sourcePath]
        });
        return;
      }
      case META_FAMILY:
        await this.client.andAlbumRequest("/copyContentCatalog", {
          commonAccountInfo: { accountType: "1", accountUserId: this.client.getUserDomainId() },
          destCatalogID: dstDir.id,
          destCloudID: this.client.cloudId,
          sourceCatalogIDs: src.isFolder ? [src.id] : [],
          sourceCloudID: this.client.cloudId,
          sourceContentIDs: src.isFolder ? [] : [src.id]
        });
        return;
      default:
        throw new Error(`139: unsupported type ${this.client.type}`);
    }
  }
  async remove(obj) {
    if (this.client.isShare()) throw new Error("139: remove is not supported for share type");
    const commonAccountInfo = { account: this.client.getAccount(), accountType: 1 };
    const contentInfoList = obj.isFolder ? [] : [obj.id];
    const catalogInfoList = obj.isFolder ? [obj.id] : [];
    switch (this.client.type) {
      case META_PERSONAL_NEW:
        await this.client.personalPost("/recyclebin/batchTrash", { fileIds: [obj.id] });
        return;
      case META_GROUP:
        await this.client.post("/orchestration/group-rebuild/task/v1.0/createBatchOprTask", {
          taskType: 2,
          srcGroupID: this.client.cloudId,
          contentList: obj.isFolder ? [] : [posixJoin(obj.path ?? "", obj.id)],
          catalogList: obj.isFolder ? [obj.path ?? ""] : [],
          commonAccountInfo
        });
        return;
      case META_PERSONAL:
        await this.client.post("/orchestration/personalCloud/batchOprTask/v1.0/createBatchOprTask", {
          createBatchOprTaskReq: {
            taskType: 2,
            actionType: 201,
            taskInfo: {
              newCatalogID: "",
              contentInfoList,
              catalogInfoList
            },
            commonAccountInfo
          }
        });
        return;
      case META_FAMILY:
        await this.client.post("/orchestration/familyCloud-rebuild/batchOprTask/v1.0/createBatchOprTask", {
          catalogList: catalogInfoList,
          contentList: contentInfoList,
          commonAccountInfo,
          sourceCloudID: this.client.cloudId,
          sourceCatalogType: 1002,
          taskType: 2,
          path: obj.path ?? ""
        });
        return;
      default:
        throw new Error(`139: unsupported type ${this.client.type}`);
    }
  }
  /* ---------------- 其它 ---------------- */
  /** 视频预览地址（仅 personal_new） */
  async videoPreview(fileId) {
    if (!this.client.isPersonalNew()) throw new Error(`139: video preview is not supported for type ${this.client.type}`);
    const resp = await this.client.personalPost("/videoPreview/getPreviewInfo", {
      category: "video",
      fileId
    });
    return resp.data;
  }
  /** 容量信息，需要配置 userDomainId */
  async getDetails() {
    const detail = await this.client.getDiskQuotaDetail();
    const diskSize = detail.data.diskSize;
    return {
      totalSpace: diskSize * MB,
      usedSpace: (diskSize - detail.data.freeDiskSize) * MB
    };
  }
};

// src/139pan/share.ts
var YUN139_SHARE_PAGE_SIZE = 200;
var Yun139Share = class {
  constructor(client) {
    this.client = client;
  }
  /**
   * 解析 `link_id` 配置里的全部分享。
   *
   * 支持裸 ID、`ID#提取码`、`ID&提取码`，以及直接粘整条分享链接或分享文案。
   */
  entries() {
    return parseShareLink(this.client.linkId);
  }
  rootRefs() {
    return this.entries().map((entry) => ({ ...entry, nodeID: "root" }));
  }
  async list(dir) {
    if (dir.id === "root") return this.mergedList(this.rootRefs());
    const refs = decodeShareRefs(dir.id);
    if (refs && refs.length > 0) return this.mergedList(refs);
    return this.listWithRef({ linkID: this.client.linkId, password: "", nodeID: dir.id }, dir.id);
  }
  /** 拉取分享的元信息（标题、文件数、有效期、是否需要提取码等） */
  async general(linkID) {
    const resp = await this.client.sharePost("/richlifeApp/devapp/IOutLink/getOutLinkGeneral", {
      getOutLinkGeneralReq: { linkID, isPasswd: 1 }
    });
    this.checkResult(resp, "getOutLinkGeneral");
    return resp.data ?? {};
  }
  /**
   * 分享接口的结果码判断。
   *
   * 注意 `success` 字段在提取码错误时也是 true，只能看 `resultCode`。
   * 9188 = 提取码非法/缺失，值得单独提示。
   */
  checkResult(resp, api) {
    if (!resp || typeof resp !== "object") return;
    const { resultCode, desc } = resp;
    if (resultCode === void 0 || resultCode === "0") return;
    const reason = desc ? `\uFF1A${desc}` : "";
    if (resultCode === "9188") {
      throw new Error(`139 \u5206\u4EAB\u63D0\u53D6\u7801\u9519\u8BEF\u6216\u7F3A\u5931${reason}`);
    }
    if (resultCode === "05050006") {
      throw new Error(`139 \u5206\u4EAB\u63A5\u53E3 ${api} \u6388\u6743\u65E0\u6548\uFF08${resultCode}${reason}\uFF09\u3002token \u5185\u5D4C\u8FC7\u671F\u65F6\u95F4\u4E0D\u53EF\u4FE1\uFF0C\u53EF\u80FD\u662F\u4F1A\u8BDD\u5DF2\u88AB\u540A\u9500`);
    }
    if (resultCode === "200000401") {
      throw new Error(`139 \u5206\u4EAB\u4E0B\u8F7D\u9700\u8981\u8D26\u53F7\u9274\u6743${reason}\uFF08\u6D4F\u89C8\u76EE\u5F55\u4E0D\u9700\u8981\u8D26\u53F7\uFF09`);
    }
    throw new Error(`139 \u5206\u4EAB\u63A5\u53E3 ${api} \u5931\u8D25\uFF08resultCode=${resultCode}\uFF09${reason}`);
  }
  /** 单个分享下的目录列表，按 bNum/eNum 翻页直到取完 nodNum */
  /**
   * 只取一页，**只发一次子请求**。
   *
   * Worker 单次调用的子请求有上限（免费套餐 50），大分享必须靠调用方翻页，
   * 不能在一次调用里把整个分享拉完。
   *
   * @param offset 偏移量，从 0 开始（对应接口的 bNum = offset + 1）
   */
  async listPageWithRef(ref, pCaID, offset = 0, limit = YUN139_SHARE_PAGE_SIZE) {
    const nodeID = ref.nodeID === "" ? "root" : ref.nodeID;
    const parentID = pCaID === "" ? nodeID : pCaID;
    const bNum = Math.max(0, offset) + 1;
    const resp = await this.client.sharePost("/richlifeApp/devapp/IOutLink/getOutLinkInfoV6", {
      getOutLinkInfoReq: {
        account: this.client.getAccount(),
        linkID: ref.linkID,
        passwd: ref.password,
        caSrt: 0,
        coSrt: 0,
        srtDr: 1,
        bNum,
        pCaID: parentID,
        eNum: bNum + Math.max(1, limit) - 1
      }
    });
    this.checkResult(resp, "getOutLinkInfoV6");
    const data = resp.data;
    if (!data) return { files: [], total: 0, totalNodes: 0 };
    const files = [];
    for (const catalog of data.caLst ?? []) {
      files.push({
        id: encodeShareRef(ref.linkID, ref.password, catalog.caID),
        name: catalog.caName,
        size: 0,
        isFolder: true,
        modified: getTime(catalog.udTime)
      });
    }
    for (const content of data.coLst ?? []) {
      files.push({
        id: encodeShareRef(ref.linkID, ref.password, content.coID),
        name: content.coName,
        size: content.coSize,
        isFolder: false,
        modified: getTime(content.udTime)
      });
    }
    const immediate = (Number(data.caLength ?? 0) || 0) + (Number(data.coLength ?? 0) || 0);
    return { files, total: immediate || files.length, totalNodes: data.nodNum ?? 0 };
  }
  /**
   * 翻完所有页。
   *
   * 注意这个方法会按页数线性增加子请求，只适合小目录；
   * 接口层请改用 `listPageWithRef` 自己控制翻页。
   */
  async listWithRef(ref, pCaID, options = {}) {
    const pageSize = options.pageSize ?? YUN139_SHARE_PAGE_SIZE;
    const maxPages = options.maxPages ?? 50;
    const files = [];
    let total = Number.POSITIVE_INFINITY;
    for (let page = 0; page < maxPages && files.length < total; page++) {
      const result = await this.listPageWithRef(ref, pCaID, page * pageSize, pageSize);
      total = result.total;
      files.push(...result.files);
      if (result.files.length === 0) break;
    }
    return files;
  }
  /** 合并多个分享的同名目录，合并后的 ID 里带上全部引用 */
  async mergedList(refs, options = {}) {
    const files = [];
    const indices = /* @__PURE__ */ new Map();
    let firstError;
    for (const ref of refs) {
      let items;
      try {
        items = await this.listWithRef(ref, ref.nodeID, options);
      } catch (err) {
        if (firstError === void 0) firstError = err;
        continue;
      }
      for (const item of items) {
        const idx = indices.get(item.name);
        if (idx === void 0) {
          indices.set(item.name, files.length);
          files.push(item);
          continue;
        }
        if (!files[idx].isFolder || !item.isFolder) continue;
        const existingRefs = decodeShareRefs(files[idx].id);
        const itemRefs = decodeShareRefs(item.id);
        if (!existingRefs || !itemRefs) continue;
        files[idx] = {
          id: encodeShareRefs([...existingRefs, ...itemRefs]),
          name: item.name,
          size: 0,
          isFolder: true,
          modified: item.modified
        };
      }
    }
    if (files.length === 0 && firstError !== void 0) throw firstError;
    return files;
  }
  /** 按 `/a/b/c` 逐级下钻定位对象 */
  async getObjByPath(path) {
    const reqPath = fixAndCleanPath(path);
    if (reqPath === "/") return { id: "root", name: "root", isFolder: true, size: 0, path: "/" };
    const parts = reqPath.replace(/^\/+|\/+$/g, "").split("/");
    let currentRefs = this.rootRefs();
    let currentPath = "";
    let current;
    for (let idx = 0; idx < parts.length; idx++) {
      const items = await this.mergedList(currentRefs);
      let matched = false;
      for (const item of items) {
        if (item.name !== parts[idx]) continue;
        matched = true;
        current = item;
        currentPath = posixJoin(currentPath, item.name);
        if (item.isFolder) {
          const itemRefs = decodeShareRefs(item.id);
          if (!itemRefs) throw new Error("139: share object not found");
          currentRefs = itemRefs;
          break;
        }
        if (idx !== parts.length - 1) throw new Error("139: share object not found");
      }
      if (!matched) throw new Error("139: share object not found");
    }
    if (!current) throw new Error("139: share object not found");
    current.path = currentPath;
    return current;
  }
  async link(file, linkType = "") {
    const refs = decodeShareRefs(file.id);
    if (refs && refs.length > 0) {
      return this.linkWithRef(refs[0], refs[0].nodeID, linkType);
    }
    const fallbackRef = { linkID: this.client.linkId, password: "", nodeID: "root" };
    const entries = this.entries();
    if (entries.length > 0) {
      fallbackRef.linkID = entries[0].linkID;
      fallbackRef.password = entries[0].password;
    }
    return this.linkWithRef(fallbackRef, file.id, linkType);
  }
  async linkWithRef(ref, coID, linkType = "") {
    const resp = await this.client.sharePost("/richlifeApp/devapp/IOutLink/getContentInfoFromOutLink", {
      getContentInfoFromOutLinkReq: {
        contentId: coID,
        linkID: ref.linkID,
        passwd: ref.password,
        account: this.client.getAccount()
      }
    });
    this.checkResult(resp, "getContentInfoFromOutLink");
    const contentInfo = resp.data?.contentInfo ?? { presentURL: "", cdnDownLoadUrl: "" };
    if (linkType === "video_preview" || linkType === "preview" || linkType === "thumb") {
      if (!contentInfo.presentURL) throw new Error("failed to get preview link");
      return { url: contentInfo.presentURL };
    }
    const account = this.client.getAccount();
    if (account === "") {
      if (contentInfo.presentURL) return { url: contentInfo.presentURL };
      throw new Error("139 \u5206\u4EAB\u4E0B\u8F7D\u9700\u8981\u8D26\u53F7\u9274\u6743\uFF08\u6D4F\u89C8\u76EE\u5F55\u4E0D\u9700\u8981\u8D26\u53F7\uFF09");
    }
    return retry(async () => {
      const downloadResp = await this.client.sharePost("/richlifeApp/devapp/IOutLink/dlFromOutLinkV3", {
        dlFromOutLinkReqV3: {
          account,
          linkID: ref.linkID,
          passwd: ref.password,
          coIDLst: { item: [coID] }
        }
      });
      this.checkResult(downloadResp, "dlFromOutLinkV3");
      const data = downloadResp.data ?? {};
      const cdnUrl = String(jsonGet(data, "extInfo", "cdnDownloadUrl") ?? "");
      if (cdnUrl) return { url: cdnUrl };
      if (data.redrUrl) return { url: data.redrUrl };
      if (data.downloadURL) return { url: data.downloadURL };
      throw new Error("failed to get link");
    });
  }
};

// src/139pan/upload.ts
var Yun139Upload = class {
  constructor(client, file) {
    this.client = client;
    this.file = file;
  }
  async put(dstDir, stream, options = {}) {
    if (this.client.isShare()) throw new Error("139: upload is not supported for share type");
    const useNewChannel = this.client.isPersonalNew() || (this.client.isGroup() || this.client.isFamily()) && !this.client.useOldStreamUpload;
    if (useNewChannel) {
      await this.putByNewChannel(dstDir, stream, options);
      return;
    }
    await this.putByOldChannel(dstDir, stream, options);
  }
  /** 计算整个文件的 sha256 */
  async fullHash(stream) {
    if (stream.hashSha256) return stream.hashSha256();
    const data = new Uint8Array(stream.size);
    const chunkSize = 8 * 1024 * 1024;
    let offset = 0;
    while (offset < stream.size) {
      const length = Math.min(chunkSize, stream.size - offset);
      const chunk = await stream.read(offset, length);
      data.set(chunk, offset);
      offset += chunk.length;
      if (chunk.length === 0) break;
    }
    return sha256hex(data);
  }
  buildPartInfos(size, partSize) {
    const part = size > partSize ? Math.ceil(size / partSize) : 1;
    const partInfos = [];
    for (let i = 0; i < part; i++) {
      const start = i * partSize;
      partInfos.push({
        partNumber: i + 1,
        partSize: Math.min(size - start, partSize),
        parallelHashCtx: { partOffset: start }
      });
    }
    return partInfos;
  }
  /* ---------------- 新版分片通道 ---------------- */
  async putByNewChannel(dstDir, stream, options) {
    const isCloud = this.client.isGroup() || this.client.isFamily();
    const createPath = isCloud ? "/dynamic/file/create" : "/file/create";
    const getUploadUrlPath = isCloud ? "/dynamic/file/getUploadUrl" : "/file/getUploadUrl";
    const completePath = isCloud ? "/dynamic/file/complete" : "/file/complete";
    const fullHash = await this.fullHash(stream);
    const size = stream.size;
    const partSize = this.client.getPartSize(size);
    const partInfos = this.buildPartInfos(size, partSize);
    const data = {
      contentHash: fullHash,
      contentHashAlgorithm: "SHA256",
      contentType: "application/octet-stream",
      parallelUpload: false,
      // 创建任务时最多只给 100 个分片的信息
      partInfos: partInfos.slice(0, 100),
      size,
      parentFileId: dstDir.id,
      name: stream.name,
      type: "file",
      fileRenameMode: "auto_rename"
    };
    if (isCloud) {
      if (this.client.cloudId === "") throw new Error("cloud_id is required for group/family upload");
      data.groupId = this.client.cloudId;
      if (this.client.isGroup()) data.groupType = 2;
      else if (this.client.isFamily()) data.groupType = 1;
      data.catalogType = 3;
      data.seqNo = randomString(32);
    }
    const resp = await this.client.newPost(createPath, data);
    if (resp.data?.exist) return;
    if (resp.data?.partInfos) {
      const state = { done: 0 };
      await this.uploadParts(stream, partInfos, resp.data.partInfos, state, options);
      for (let i = 100; i < partInfos.length; i += 100) {
        this.assertNotAborted(options.signal);
        const more = await this.client.newPost(getUploadUrlPath, {
          fileId: resp.data.fileId,
          uploadId: resp.data.uploadId,
          partInfos: partInfos.slice(i, i + 100),
          commonAccountInfo: { account: this.client.getAccount(), accountType: 1 }
        });
        await this.uploadParts(stream, partInfos, more.data?.partInfos ?? [], state, options);
      }
      const completeData = {
        contentHash: fullHash,
        contentHashAlgorithm: "SHA256",
        fileId: resp.data.fileId,
        uploadId: resp.data.uploadId
      };
      if (isCloud) completeData.groupId = this.client.cloudId;
      await this.client.newPost(completePath, completeData);
    }
    await this.resolveConflict(dstDir, stream.name, resp.data?.fileName ?? "", options);
  }
  assertNotAborted(signal) {
    if (signal?.aborted) throw new Error("139: upload aborted");
  }
  async uploadParts(stream, partInfos, uploadPartInfos, state, options) {
    const sorted = [...uploadPartInfos].sort((a, b) => a.partNumber - b.partNumber);
    for (const uploadPart of sorted) {
      this.assertNotAborted(options.signal);
      const index = uploadPart.partNumber - 1;
      if (index < 0 || index >= partInfos.length) {
        throw new Error(`invalid PartNumber ${uploadPart.partNumber}: index out of bounds (partInfos length: ${partInfos.length})`);
      }
      const { partSize, parallelHashCtx } = partInfos[index];
      const offset = parallelHashCtx.partOffset;
      const chunk = await stream.read(offset, partSize);
      const partStartDone = state.done;
      await retry(
        async () => {
          state.done = partStartDone;
          const res = await this.fetchImpl(uploadPart.uploadUrl, {
            method: "PUT",
            headers: {
              "Content-Type": "application/octet-stream",
              Origin: "https://yun.139.com",
              Referer: "https://yun.139.com/"
            },
            body: chunk
          });
          if (res.status !== 200) {
            throw new Error(`unexpected status code: ${res.status}, body: ${(await res.text()).slice(0, 200)}`);
          }
          state.done = partStartDone + chunk.length;
          options.onProgress?.(state.done, stream.size);
        },
        { attempts: 3, signal: options.signal }
      );
    }
  }
  /** 同名冲突：删掉旧文件，再把新文件改成目标名字 */
  async resolveConflict(dstDir, expectedName, actualName, options) {
    if (actualName === "" || actualName === expectedName) return;
    await sleep(500, options.signal);
    const files = await this.file.list(dstDir);
    for (const file of files) {
      if (file.name !== expectedName) continue;
      await this.file.rename(file, expectedName + randomString(4));
      await this.file.remove(file);
      break;
    }
    for (const file of files) {
      if (file.name !== actualName) continue;
      await this.file.rename(file, expectedName);
      break;
    }
  }
  /* ---------------- 旧版流式通道 ---------------- */
  async putByOldChannel(dstDir, stream, options) {
    const existing = await this.file.list(dstDir);
    for (const file of existing) {
      if (file.name !== stream.name) continue;
      await this.file.rename(file, stream.name + randomString(4));
      await this.file.remove(file);
      break;
    }
    const reportSize = this.client.reportRealSize ? stream.size : 0;
    let pathname = "/orchestration/personalCloud/uploadAndDownload/v1.0/pcUploadFileRequest";
    let data = {
      manualRename: 2,
      operation: 0,
      fileCount: 1,
      totalSize: reportSize,
      uploadContentList: [{ contentName: stream.name, contentSize: reportSize }],
      parentCatalogID: dstDir.id,
      newCatalogName: "",
      commonAccountInfo: { account: this.client.getAccount(), accountType: 1 }
    };
    if (this.client.isFamily() || this.client.isGroup()) {
      let uploadPath = this.client.dirPath(dstDir);
      if (this.client.isGroup() && dstDir.id === this.client.rootFolderId) uploadPath = "0";
      data = this.client.newJson({
        fileCount: 1,
        manualRename: 2,
        operation: 0,
        path: uploadPath,
        // 序列号不能为空
        seqNo: randomString(32),
        totalSize: reportSize,
        uploadContentList: [{ contentName: stream.name, contentSize: reportSize }]
      });
      pathname = "/orchestration/familyCloud-rebuild/content/v1.0/getFileUploadURL";
    }
    const resp = await this.client.post(pathname, data);
    const result = resp.data?.result;
    if (result?.resultCode !== "0") {
      throw new Error(`get file upload url failed with result code: ${result?.resultCode}, message: ${result?.resultDesc ?? ""}`);
    }
    const { redirectionUrl, uploadTaskID } = resp.data.uploadResult;
    const size = stream.size;
    const partSize = this.client.getPartSize(size);
    const part = size > partSize ? Math.ceil(size / partSize) : 1;
    const state = { done: 0 };
    for (let i = 0; i < part; i++) {
      this.assertNotAborted(options.signal);
      const start = i * partSize;
      const byteSize = Math.min(size - start, partSize);
      const chunk = await stream.read(start, byteSize);
      const partStartDone = state.done;
      await retry(
        async () => {
          state.done = partStartDone;
          const res = await this.fetchImpl(redirectionUrl, {
            method: "POST",
            headers: {
              "Content-Type": `text/plain;name=${quoteToASCII(stream.name)}`,
              contentSize: String(size),
              range: `bytes=${start}-${start + byteSize - 1}`,
              uploadtaskID: uploadTaskID,
              rangeType: "0"
            },
            body: chunk
          });
          const body = await res.text();
          if (res.status !== 200) {
            throw new Error(`unexpected status code: ${res.status}, body: ${body.slice(0, 200)}`);
          }
          const uploadResult = parseInterLayerUploadResult(body);
          if (uploadResult.resultCode !== 0) {
            throw new Error(`upload failed with result code: ${uploadResult.resultCode}, message: ${uploadResult.msg}`);
          }
          state.done = partStartDone + chunk.length;
          options.onProgress?.(state.done, size);
        },
        { attempts: 3, signal: options.signal }
      );
    }
  }
  get fetchImpl() {
    return (input, init) => fetch(input, init);
  }
};
function parseInterLayerUploadResult(body) {
  const root = body.match(/<([A-Za-z_][\w.-]*)/)?.[1];
  if (root !== "result") {
    throw new Error(`error parsing XML: expected element type <result> but have <${root ?? ""}>`);
  }
  const rawCode = body.match(/<resultCode>([^<]*)<\/resultCode>/)?.[1] ?? "";
  const msg = body.match(/<msg>([^<]*)<\/msg>/)?.[1] ?? "";
  return { resultCode: Number.parseInt(rawCode, 10), msg };
}
export {
  KEY_HEX_1,
  KEY_HEX_2,
  MAIL_PUBLIC_KEY,
  META_FAMILY,
  META_GROUP,
  META_PERSONAL,
  META_PERSONAL_NEW,
  META_SHARE,
  SHARE_AES_KEY_TEXT,
  YUN139_BASE,
  YUN139_GROUP_ADAPTER_URL,
  YUN139_MAIL_ARTIFACT_URL,
  YUN139_MAIL_PASSWORD_URL,
  YUN139_MAIL_SMS_URL,
  YUN139_QUOTA_URL,
  YUN139_REFRESH_TOKEN_URL,
  YUN139_ROUTE_POLICY_URL,
  YUN139_SHARE_BASE,
  YUN139_SHARE_PAGE_SIZE,
  YUN139_THIRD_LOGIN_URL,
  YUN139_TYPES,
  YUN139_USER_BASE,
  Yun139AuthError,
  Yun139Client,
  Yun139File,
  Yun139Share,
  Yun139Upload,
  buildShareUrl,
  isShareLink,
  parseShareLink,
  parseShareUrl,
  smsSceneForRisk
};
