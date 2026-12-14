#!/usr/bin/env node
/**
 * 生成 resources/attachments.json —— 客户端「修复建议」里那些依赖附件的下载地址。
 *
 * 帮助中心（mcappx.com/help/）反复让用户去下载「Minecraft 框架 / MCDP /
 * 应用安装程序 / Microsoft Store / Xbox Gaming Services / Xbox Identity
 * Provider / GDK 功能修补应用」，这些包本站 mcd-site 的 /misc 页也全都有，
 * 而且已经映射成移动云盘镜像的下标（dindex）。所以这里直接读站点源码当
 * 唯一事实源，不另抄一份链接：
 *
 *   ../../src/views/Misc.vue    → 分组 / 架构 / dindex 映射
 *   ../../src/config.ts         → miscShare / parseSite / parsePath / miscSource
 *   ../../src/i18n/zh.ts        → 中文显示名
 *
 * 用法：node scripts/sync-attachments.mjs [--dry-run]
 */
'use strict';

import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const WIN_DIR = path.join(__dirname, '..');
const SITE_DIR = path.join(WIN_DIR, '..', '..');
const OUT = path.join(WIN_DIR, 'resources', 'attachments.json');
const DRY_RUN = process.argv.includes('--dry-run');

const miscVue = fs.readFileSync(path.join(SITE_DIR, 'src', 'views', 'Misc.vue'), 'utf8');
const configTs = fs.readFileSync(path.join(SITE_DIR, 'src', 'config.ts'), 'utf8');
const zhTs = fs.readFileSync(path.join(SITE_DIR, 'src', 'i18n', 'zh.ts'), 'utf8');

function pick(text, key) {
	const m = new RegExp(`${key}:\\s*'([^']+)'`).exec(text);
	if (!m) throw new Error(`config.ts 里找不到 ${key}`);
	return m[1];
}

const share = pick(configTs, 'miscShare');
const parseSite = pick(configTs, 'parseSite');
const parsePath = pick(configTs, 'parsePath');
const miscSource = pick(configTs, 'miscSource');

const i18n = new Map();
for (const m of zhTs.matchAll(/"misc\.([^"]+)":\s*"([^"]*)"/g)) i18n.set(m[1], m[2]);

/** 站点 i18n key → 客户端解决方案里用的稳定 key */
const KEY_MAP = {
	minecraftFramework: 'framework',
	mcdp: 'mcdp',
	xboxGamingServices: 'xboxGamingServices',
	microsoftStore: 'microsoftStore',
	xboxIdentityProvider: 'xboxIdentityProvider',
	gdkPatch: 'gdkPatch',
	appInstaller: 'appInstaller',
};

/** 从 Misc.vue 的 GROUPS 常量里读，避免这里再抄一遍 dindex */
const groupBlock = /const GROUPS: MiscGroup\[\] = \[([\s\S]*?)\n\];/.exec(miscVue);
if (!groupBlock) throw new Error('Misc.vue 里找不到 GROUPS 常量');
const groups = [];
for (const gm of groupBlock[1].matchAll(/title:\s*'misc\.([^']+)',\s*items:\s*\[([\s\S]*?)\]/g)) {
	const rawKey = gm[1];
	const key = KEY_MAP[rawKey];
	if (!key) continue;
	const items = [];
	for (const im of gm[2].matchAll(/label:\s*'misc\.([^']+)',\s*dindex:\s*(\d+)/g)) {
		const arch = im[1];
		const dindex = Number(im[2]);
		items.push({
			key: `${key}.${arch}`,
			group: key,
			arch,
			label: i18n.get(arch) || arch,
			dindex,
			url: `${parseSite}${parsePath}/${share}/${dindex}`,
		});
	}
	groups.push({ key, title: i18n.get(rawKey) || rawKey, i18nKey: rawKey, items });
}

if (!groups.length) throw new Error('没有解析到任何附件分组，检查 Misc.vue 结构是否改过');

/** 按 key 汇总，客户端按架构优先级挑一个（x86x64 → x64 → x86 → arm） */
const byKey = {};
for (const g of groups) byKey[g.key] = g.items;

const payload = {
	generatedAt: new Date().toISOString(),
	sources: ['src/views/Misc.vue', 'src/config.ts', 'src/i18n/zh.ts'].map((p) => `../../${p}`),
	mirror: 'mobile-cloud',
	share,
	shareUrl: `https://yun.139.com/shareweb/#/w/i/${share}`,
	parseSite,
	parsePath,
	miscSource,
	sourceSite: `${miscSource}`,
	groups,
	byKey,
	archPriority: ['x86x64', 'x64', 'x86', 'arm', 'winPhoneArm64', 'winPhoneArm'],
};

if (DRY_RUN) {
	console.log(JSON.stringify(groups.map((g) => `${g.title}: ${g.items.map((i) => `${i.arch}=${i.dindex}`).join(', ')}`), null, 2));
} else {
	fs.mkdirSync(path.dirname(OUT), { recursive: true });
	fs.writeFileSync(OUT, JSON.stringify(payload, null, 2), 'utf8');
	console.log(`已写入 resources/attachments.json：${groups.length} 组 / ${groups.reduce((n, g) => n + g.items.length, 0)} 个附件（移动云盘镜像 ${share}）`);
}
