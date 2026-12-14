'use strict';
/**
 * 139 云盘「创建外链」—— 2026-11-11 实测后，以老 XML getOutLinkV3 为准。
 *
 * 实测结论（PC 包 1.26.7024.0 那次上线）：
 *   - md 的 POST /richlifeApp/devapp/IOutLink/getOutLink + getOutLinkReq 结构，
 *     在这个账号上无论走 139pan.mjs 的 AES 通道还是「明文 JSON + mcloud-sign」
 *     通道，都返回 resultCode=9530「功能参数值非法」—— 不是通道问题，是请求体
 *     不被服务端接受。share() 检出 9530 会短路跳过 md 两级，直接回退老 XML。
 *   - 老 XML 跑通要三个条件：客户端设备头（APP_AUTH / CP_VERSION / x-yun-*，
 *     不是 md 的 Web 头）、userDomainId（KV 授权串 pc:账号:token 里没有，从本地
 *     mCloud 日志只读补）、200000401 隔 15s 重试最多 4 次（token 刚换发时
 *     个人云已认、分享服务还没认）。
 *
 * 分工：md 定义接口字段与备用通道；139pan.mjs 的 sharePost() 仍作第一级尝试；
 * 本文件负责组 body、解析响应、三级回退，以及老接口的设备头 / 凭据 / 重试。
 *
 * 为什么单独一层：mcpc（mc/mc-putone.mjs）和 mcbe（mc/mc.mjs 的 cloudShare）都要
 * 建分享，以前各写一份老 XML，还都得从本地 mCloud 客户端的 main.log / leveldb
 * 里抠 token。现在上传用 139pan.mjs / KV 授权，分享用同一份 pc:账号:token
 * （只额外只读补一个 userDomainId 常量），不必开客户端、不必走手机 UI。
 *
 * 文档要点（见 139盘分享接口.md）：
 *  - 创建外链 POST https://share-kd-njs.yun.139.com/yun-share
 *                  /richlifeApp/devapp/IOutLink/getOutLink
 *    body = { getOutLinkReq: { coIDLst:{item:[contentID]}, caIDLst, extInfo,
 *                             commonAccountInfo, ... } }
 *    响应 data.getOutLinkResSet[0] = { linkID, linkUrl, objID, passwd, autoFillPasswdLink }
 *  - mcloud-sign = `{ts},{rand16},{sign}`
 *      ts 本地时间 "YYYY-MM-DD HH:mm:ss"（不是 UTC、不是毫秒）
 *      sign = UPPER(md5( md5(base64(sortedChars)) + md5(ts + ":" + rand) ))
 *      sortedChars = encodeURIComponent(紧凑 JSON).split("").sort().join("")
 *    —— 字符级排序在 encode 之后、base64 之前；不是 JSON key 排序。
 *  - 整套 mcloud-* / x-yun-* 头 + Authorization: Basic base64("pc:账号:token")
 *  - getOutLinkList 走 yun.139.com/orchestration（同源），不在 share-kd-njs 上
 *
 * 注意：新接口已在真实账号上回归过，结论是 9530 不可用；legacyCreateOutLink
 * 才是当前实际生效的通道，别删。MC_SHARE_LEGACY=1 可跳过前两级直接走它。
 */

const fs = require('fs');
const path = require('path');
const crypto = require('crypto');
// mc-autosync：DATA_DIR 由环境变量提供，去掉对 paths.cjs 的相对依赖（bundle 自包含）
const DATA_DIR = process.env.MC_AUTOSYNC_STATE
  ? require('path').join(process.env.MC_AUTOSYNC_STATE, 'data')
  : require('path').join(process.cwd(), 'state', 'data');

const SHARE_BASE = 'https://share-kd-njs.yun.139.com/yun-share';
const ORCHESTRATION_BASE = 'https://yun.139.com/orchestration/personalCloud-rebuild/outlink/v1.0';
const MCLOUD_VERSION = '7.18.1';
const SHARE_PAGE_URL = 'https://yun.139.com/shareweb/#/w/i/';

/** 从 `pc:<账号>:<token>`（或其 Base64）里解析出凭据；也接受现成的 {account, authToken}。 */
function normalizeCred(input) {
	if (typeof input === 'string') input = { authorization: input };
	const cred = { ...(input || {}) };
	if ((!cred.account || !cred.authToken) && cred.authorization) {
		let raw = String(cred.authorization).trim();
		if (!raw.startsWith('pc:') && /^[A-Za-z0-9+/=]+$/.test(raw)) {
			try {
				raw = Buffer.from(raw, 'base64').toString('utf8');
			} catch {
				/* 不是 base64，当裸串处理 */
			}
		}
		const m = /^pc:([^:]+):(.+)$/.exec(raw);
		if (m) {
			cred.account = m[1];
			cred.authToken = m[2];
		}
	}
	if (!cred.account || !cred.authToken) {
		throw new Error('139 凭据缺 account/authToken（给 {account, authToken} 或 pc:账号:token）');
	}
	return { account: cred.account, authToken: cred.authToken, userDomainId: cred.userDomainId || '' };
}

/**
 * 不依赖本地客户端的凭据来源：环境变量 → 139pan 同步脚本写下的授权缓存。
 * 这些缓存由 sync/mc-*-sync.mjs 的 loadAuth() 从 KV yidong:share-read:auth 落盘。
 * 没有就返回 null，调用方自行回退到 mCloud 客户端日志。
 */
function loadCredFromKvCache() {
	const candidates = [process.env.YIDONG_AUTH];
	for (const name of ['pan-auth.txt', 'fcl-auth.txt', 'bds-auth.txt']) {
		try {
			candidates.push(fs.readFileSync(path.join(DATA_DIR, name), 'utf8').trim());
		} catch {
			/* 该缓存不存在 */
		}
	}
	for (const raw of candidates) {
		if (!raw) continue;
		try {
			return normalizeCred(raw);
		} catch {
			/* 格式不对，试下一个 */
		}
	}
	return null;
}

function basicAuth(cred) {
	return 'Basic ' + Buffer.from(`pc:${cred.account}:${cred.authToken}`, 'utf8').toString('base64');
}

function random16() {
	const chars = 'ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789';
	const bytes = crypto.randomBytes(16);
	let out = '';
	for (let i = 0; i < 16; i++) out += chars[bytes[i] % chars.length];
	return out;
}

/** 复刻 md 第 3 节的 mcloud-sign。body 必须是最终发出去的那个对象。 */
function mcloudSign(body) {
	const ts = new Date().toLocaleString('sv-SE');
	const rand = random16();
	const json = JSON.stringify(body);
	const sorted = encodeURIComponent(json).split('').sort().join('');
	const b64 = Buffer.from(sorted, 'utf8').toString('base64');
	const r = crypto.createHash('md5').update(b64).digest('hex');
	const l = crypto.createHash('md5').update(`${ts}:${rand}`).digest('hex');
	const sign = crypto.createHash('md5').update(r + l).digest('hex').toUpperCase();
	return `${ts},${rand},${sign}`;
}

function buildHeaders(cred, extra = {}) {
	const c = normalizeCred(cred);
	const auth = basicAuth(c);
	return {
		'Content-Type': 'application/json;charset=UTF-8',
		Authorization: auth,
		APP_AUTH: auth,
		APP_CP: 'pc',
		'mcloud-route': '001',
		'mcloud-channel': '1000101',
		'mcloud-client': '10701',
		'mcloud-version': MCLOUD_VERSION,
		'x-m4c-caller': 'PC',
		'x-m4c-src': '10002',
		'x-inner-ntwk': '2',
		'x-yun-api-version': 'v1',
		'x-yun-app-channel': '10000034',
		'x-yun-module-type': '100',
		'x-yun-svc-type': '1',
		'x-yun-channel-source': '10000034',
		'x-huawei-channelSrc': '10000034',
		'CMS-DEVICE': 'default',
		'INNER-HCY-ROUTER-HTTPS': '1',
		Origin: 'https://yun.139.com',
		Referer: 'https://yun.139.com/',
		...(c.userDomainId ? { 'x-yun-uni': c.userDomainId } : {}),
		...extra,
	};
}

/* ------------------------------------------------------------------ *
 * 老 XML getOutLinkV3 用的「客户端设备头」——原 mc-putone.mjs / mc.mjs 实测可用。
 * 它和上面的 md Web 头是两套（APP_AUTH / CP_VERSION / x-yun-* 设备信息），
 * 别混用：老接口配 Web 头会直接 resultCode 9530「功能参数值非法」。
 * ------------------------------------------------------------------ */
const CLIENT_LOG = 'D:/移动云盘/mCloud/log/main.log';
const APP_VERSION = '8.9.1.20260929';
const WINDOW_MACHINE = '<your device id>';
const DEVICE_INFO = `||11|${APP_VERSION}|PC|QkYtMjAyMDAzMTAxNjQ3|${WINDOW_MACHINE}|| Windows 10 (10.0)|1920X1040|Q2hpbmVzZSAoU2ltcGxpZmllZCk=|||`;

/**
 * 只读本地 mCloud 日志补 userDomainId。KV 授权串里只有 pc:账号:token，
 * 没有 userDomainId，而老 XML 分享接口的 x-yun-uni / <userDomainId> 缺了会 200000401。
 * 只读文件、不重启客户端：日志里的账号信息是持久的，token 轮转冲掉也不影响。
 */
function loadLocalUserDomainId() {
	try {
		const text = fs.readFileSync(CLIENT_LOG, 'latin1');
		const re = /"userDomainId":"([^"]+)"/g;
		let m;
		let last = '';
		while ((m = re.exec(text))) last = m[1];
		return last;
	} catch {
		return '';
	}
}

function buildDeviceHeaders(cred, extra = {}) {
	const c = normalizeCred(cred);
	const auth = basicAuth(c);
	return {
		'Content-Type': 'application/json;charset=UTF-8',
		Authorization: auth,
		APP_AUTH: auth,
		APP_CP: 'pc',
		CP_VERSION: APP_VERSION,
		'x-yun-app-channel': '10200153',
		'x-yun-client-info': DEVICE_INFO,
		'x-DeviceInfo': DEVICE_INFO,
		'x-yun-device-id': WINDOW_MACHINE,
		'x-yun-uni': c.userDomainId,
		'x-yun-market-source': '000',
		'x-yun-module-type': '100',
		'x-yun-op-type': '1',
		'x-yun-svc-type': '1',
		'x-ExpRoute-Code': `routeCode=${c.account},type=2`,
		'x-yun-api-version': 'v1',
		...extra,
	};
}

function buildShareUrl(linkID) {
	return SHARE_PAGE_URL + linkID;
}

/** POST 一个带 mcloud-sign 的 JSON 接口，统一解析响应。 */
async function postJson(url, body, cred, extraHeaders, timeout) {
	const headers = { ...buildHeaders(cred, extraHeaders), 'mcloud-sign': mcloudSign(body) };
	const r = await fetch(url, {
		method: 'POST',
		headers,
		body: JSON.stringify(body),
		signal: AbortSignal.timeout(timeout),
	});
	const text = await r.text();
	let data;
	try {
		data = JSON.parse(text);
	} catch {
		throw new Error(`139 响应非 JSON (${r.status}): ${text.slice(0, 180)}`);
	}
	return { status: r.status, text, data };
}

/** 按 md 2.2 构造 getOutLinkReq 请求体。下面两条发送通道共用这一份字段定义。 */
function buildOutLinkBody(identity, opts = {}) {
	const {
		contentIds = [],
		catalogIds = [],
		name = '',
		encrypt = 1,
		pubType = 1,
		period = 0,
		shareChannel = '3001',
		passwdAutoFill = true,
	} = opts;
	if (!contentIds.length && !catalogIds.length) {
		throw new Error('创建分享需要 contentIds 或 catalogIds');
	}
	const req = {
		linkType: 0,
		subLinkType: 0,
		encrypt,
		pubType,
		periodUnit: 1,
		coIDLst: { item: contentIds },
		caIDLst: { item: catalogIds },
		dedicatedName: name,
		extInfo: { isWatermark: 0, shareChannel },
		passwdAutoFill,
		commonAccountInfo: { account: identity.account || '', accountType: 1 },
	};
	if (period) req.period = period;
	if (identity.userDomainId) req.userDomainId = identity.userDomainId;
	return { getOutLinkReq: req };
}

/**
 * 创建外链（md 2.2 的 getOutLink）—— 明文 JSON + mcloud-sign，备用通道。
 * 首选是下面的 createOutLinkWithClient（走 139pan.mjs）。
 * @returns {Promise<{url:string, linkID:string, passwd:string, raw:object}>}
 */
async function createOutLink(cred, opts = {}) {
	const c = normalizeCred(cred);
	const { timeout = 30000, host = SHARE_BASE } = opts;
	const body = buildOutLinkBody(c, opts);
	const { data, text } = await postJson(
		`${host}/richlifeApp/devapp/IOutLink/getOutLink`,
		body,
		c,
		{},
		timeout,
	);
	const first =
		data?.data?.getOutLinkResSet?.[0] ??
		data?.getOutLinkResSet?.[0] ??
		data?.data?.getOutLinkRes?.getOutLinkResSet?.[0];
	if (!first) {
		const code = data?.code ?? data?.mcsCode ?? data?.data?.code ?? '';
		throw new Error(`创建分享无结果 (code=${code}): ${text.slice(0, 200)}`);
	}
	const linkID = first.linkID || first.linkId || '';
	const url = first.linkUrl || first.autoFillPasswdLink || (/<linkUrl>([^<]*)<\/linkUrl>/.exec(text) || [])[1] || (linkID ? buildShareUrl(linkID) : '');
	if (!url) throw new Error(`创建分享响应里没有 linkUrl/linkID: ${text.slice(0, 200)}`);
	return { url, linkID, passwd: first.passwd || '', raw: first };
}

/**
 * 老 XML getOutLinkV3 接口（原 mc-putone / mc.mjs 里的实现）。
 * 只在 MC_SHARE_LEGACY=1 或新接口失败时兜底，别删 —— 新接口还没在真实账号上回归完。
 */
async function legacyCreateOutLink(cred, opts = {}) {
	const c = normalizeCred(cred);
	// KV 授权串只有 pc:账号:token，缺 userDomainId；老接口的 x-yun-uni 空了会 200000401。
	// 只从本地 mCloud 日志读这一项，不重启客户端（token 轮转冲掉也不影响账号信息）。
	if (!c.userDomainId) c.userDomainId = loadLocalUserDomainId();
	const {
		contentIds = [], timeout = 30000, host = SHARE_BASE,
		retries = 4, retryDelayMs = 15000,
	} = opts;
	const xml = `<?xml version='1.0' encoding='utf-8'?>
<getOutLinkV3><getOutLinkReq>
<userDomainId>${c.userDomainId}</userDomainId>
<linkType>0</linkType><pubType>1</pubType><encrypt>1</encrypt>
<period>0</period><isReturnLinkCode>1</isReturnLinkCode>
<passwdAutoFill>1</passwdAutoFill><isUnlimitedTimes>1</isUnlimitedTimes>
<coIDLst length='${contentIds.length}'>${contentIds.map((id) => `<item>${id}</item>`).join('')}</coIDLst>
<caIDLst length='0'></caIDLst>
<extInfo size='1'><item><key>shareChannel</key><value>3003</value></item></extInfo>
</getOutLinkReq></getOutLinkV3>`;
	let last = '';
	for (let i = 1; i <= retries; i++) {
		const r = await fetch(`${host}/richlifeApp/devapp/IOutLink`, {
			method: 'POST',
			headers: buildDeviceHeaders(c, {
				'Content-Type': 'text/xml;charset=UTF-8',
				'x-yun-userDomainId': 'enabled',
			}),
			body: xml,
			signal: AbortSignal.timeout(timeout),
		});
		const t = await r.text();
		const code = (/resultCode="([^"]*)"/.exec(t) || [])[1];
		if (code === '0') {
			const url = (/<linkUrl>([^<]*)<\/linkUrl>/.exec(t) || [])[1];
			if (!url) throw new Error('老接口响应里没有 linkUrl');
			return { url, linkID: '', passwd: '', raw: { xml: t.slice(0, 500) } };
		}
		last = `${code} ${(/desc="([^"]*)"/.exec(t) || [])[1] || t.slice(0, 120)}`;
		// 原 mc-putone 踩过的坑：token 刚换发时个人云已认、分享服务还没认，
		// 200000401 不是凭据错，隔 15s 重试即可。
		if (/200000401/.test(code) && i < retries) {
			console.warn(`老接口第 ${i} 次分享失败（${last}），${retryDelayMs / 1000}s 后重试`);
			await new Promise((resolve) => setTimeout(resolve, retryDelayMs));
			continue;
		}
		break;
	}
	throw new Error(`老接口分享失败 ${last}`);
}

/**
 * 首选通道：直接复用 139pan.mjs 的 Yun139Client.sharePost()。
 * 鉴权头、AES 加解密、refreshToken、路由策略全由客户端负责；这里只按 md
 * 填 getOutLinkReq 字段，再解析 linkUrl。别在本文件里再手写一遍 HTTP 层。
 */
async function createOutLinkWithClient(client, opts = {}) {
	const body = buildOutLinkBody(
		{ account: client.getAccount?.() || '', userDomainId: client.getUserDomainId?.() || '' },
		opts,
	);
	const resp = await client.sharePost('/richlifeApp/devapp/IOutLink/getOutLink', body);
	const d = resp?.data ?? resp ?? {};
	// 分享域的 success 字段在出错时仍是 true，只能看 resultCode（见 src/139pan/share.ts 的 checkResult）。
	// 9530「功能参数值非法」= 这条 AES 加密通道不接受 md 的 getOutLinkReq 结构，直接交给上层回退。
	const rc = resp?.resultCode ?? resp?.code ?? d?.resultCode ?? d?.code;
	if (rc !== undefined && String(rc) !== '0') {
		throw new Error(`139pan 创建分享 resultCode=${rc}${resp?.desc ? ` ${resp.desc}` : ''}`);
	}
	const first =
		d?.getOutLinkResSet?.[0] ??
		resp?.getOutLinkResSet?.[0] ??
		d?.getOutLinkRes?.getOutLinkResSet?.[0];
	if (!first) {
		const code = resp?.code ?? resp?.mcsCode ?? d?.code ?? '';
		throw new Error(`139pan 创建分享无结果 (code=${code}): ${JSON.stringify(resp).slice(0, 200)}`);
	}
	const linkID = first.linkID || first.linkId || '';
	const url = first.linkUrl || first.autoFillPasswdLink || (linkID ? buildShareUrl(linkID) : '');
	if (!url) throw new Error(`139pan 创建分享响应里没有 linkUrl/linkID: ${JSON.stringify(first).slice(0, 200)}`);
	return { url, linkID, passwd: first.passwd || '', raw: first };
}

/** 懒加载 139pan.mjs 客户端并缓存；失败清缓存，下次可重试。 */
let _clientPromise = null;
let _clientDisabledUntil = 0;
async function openClient() {
	// mc.mjs 的流水线会为每个 job 调一次 share()，客户端起不来时不能每轮都重试
	// 一次网络 init —— 失败后冷却 5 分钟，期间直接走备用通道。
	if (Date.now() < _clientDisabledUntil) throw new Error('139pan 客户端暂不可用（冷却中）');
	if (!_clientPromise) {
		// mc-autosync：由上层注入 client factory（bundle 内无法动态 import 相对路径）
		const factory = globalThis.__MC139_CLIENT_FACTORY__;
		if (!factory) throw new Error('未注入 139 client factory');
		_clientPromise = Promise.resolve().then(() => factory());
	}
	try {
		const api = await _clientPromise;
		_clientDisabledUntil = 0;
		return api;
	} catch (e) {
		_clientPromise = null;
		_clientDisabledUntil = Date.now() + 5 * 60 * 1000;
		throw e;
	}
}

/**
 * 统一入口，按可靠性排序：
 *   1) 139pan.mjs 现成客户端（HTTP / 鉴权 / 加密全复用，首选）
 *   2) md 的明文 JSON + mcloud-sign（客户端拿不到授权时备用）
 *   3) 老 XML getOutLinkV3（最后兜底）
 * 传 opts.client 可跳过内部懒加载；MC_SHARE_LEGACY=1 直接走老接口排障。
 */
async function share(cred, opts = {}) {
	if (process.env.MC_SHARE_LEGACY === '1') {
		return legacyCreateOutLink(cred, opts);
	}
	// 三级通道逐级回退，任何一级都不能把异常直接抛给调用方 —— 上一版
	// pan-http.shareFile 直连第一级，9530 时整条流水线就断了（上传已完成却没建分享）。
	let client = opts.client;
	if (!client) {
		try {
			client = (await openClient()).client;
		} catch (err) {
			console.warn(`139pan 客户端不可用（${err.message}），跳过该通道`);
		}
	}
	if (client) {
		try {
			return await createOutLinkWithClient(client, opts);
		} catch (err) {
			console.warn(`139pan 客户端创建分享失败（${err.message}）`);
			// 9530 = 服务端不接受 md 的 getOutLinkReq 结构；明文通道发同样的 body 也是 9530，
			// 别再浪费一次请求，直接回退实测可用的老 XML。
			if (/9530/.test(err.message)) {
				console.warn('resultCode 9530：跳过 md 明文通道，直接回退老 XML 接口');
				return legacyCreateOutLink(cred, opts);
			}
			console.warn('按 md 明文接口重试');
		}
	}
	try {
		return await createOutLink(cred, opts);
	} catch (err) {
		console.warn(`md 明文接口失败（${err.message}），回退老 XML 接口`);
	}
	return legacyCreateOutLink(cred, opts);
}

/** 「我的分享」列表（md 2.1）。分页 100 条，用于按名字去重，按需调用。 */
async function listOutLinks(cred, { maxPages = 30, timeout = 30000 } = {}) {
	const c = normalizeCred(cred);
	const out = [];
	for (let page = 0; page < maxPages; page++) {
		const bNum = page * 100 + 1;
		const body = {
			getOutLinkLstReq: {
				needSetAccount: true,
				srt: 1,
				srtDr: 0,
				bNum,
				eNum: bNum + 99,
				qryType: 1,
				commonAccountInfo: { account: c.account, accountType: 1 },
			},
		};
		const { data } = await postJson(`${ORCHESTRATION_BASE}/getOutLinkList`, body, c, {}, timeout);
		const res = data?.data?.getOutLinkLstRes ?? data?.getOutLinkLstRes ?? {};
		const items = res.outLinks ?? [];
		out.push(...items);
		if (items.length < 100 || (res.count && out.length >= Number(res.count))) break;
	}
	return out;
}

module.exports = {
	SHARE_BASE,
	MCLOUD_VERSION,
	buildShareUrl,
	normalizeCred,
	loadCredFromKvCache,
	mcloudSign,
	buildHeaders,
	buildOutLinkBody,
	createOutLink,
	createOutLinkWithClient,
	openClient,
	legacyCreateOutLink,
	listOutLinks,
	share,
};
