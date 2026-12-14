#!/usr/bin/env node
/**
 * 构建 Android 客户端（MCBE TOOL）并把产物放到本目录的 bin/ 下。
 *
 * 安卓端源码不在本仓库里（Kotlin + Compose 工程体量大，和站点一起管不合适），
 * 所以这里只做「编排」：
 *   1. 在 Android 工程里跑 gradle assembleRelease
 *   2. 把签名好的 APK 复制成 client/android/bin/MCBE TOOL.apk
 *
 * Android 工程位置用环境变量 MCBE_ANDROID_DIR 指定，默认指向同机的常规路径。
 *
 *   node scripts/build.mjs
 *   MCBE_ANDROID_DIR=D:/CodeUse/Android/mcbeTool node scripts/build.mjs
 */
'use strict';

import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { spawnSync } from 'node:child_process';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const ANDROID_DIR = path.join(__dirname, '..');
const BIN = path.join(ANDROID_DIR, 'bin');
const OUT_APK = path.join(BIN, 'MCBE TOOL.apk');

/** Android 工程的候选位置：环境变量优先，然后是几个常见路径。 */
function resolveProjectDir() {
	const candidates = [
		process.env.MCBE_ANDROID_DIR,
		'D:/CodeUse/Android/mcbeTool',
		'../../../../Android/mcbeTool',
	].filter(Boolean);

	for (const dir of candidates) {
		const resolved = path.resolve(dir);
		if (fs.existsSync(path.join(resolved, 'app', 'build.gradle.kts'))) {
			return resolved;
		}
	}
	throw new Error(
		`找不到 Android 工程。请设置 MCBE_ANDROID_DIR 指向 mcbeTool 目录（含 app/build.gradle.kts）。\n试过：\n  ${candidates.join('\n  ')}`,
	);
}

function run(label, command, args, cwd) {
	// shell:false 是必须的：路径里有空格（"MCBE TOOL.apk"、Gradle 的目录名），
	// 走 shell 会被拆成多个参数。Windows 上 .bat 仍需要 cmd.exe 来执行，
	// 所以对 .bat/.cmd 单独开 shell，其余保持 false。
	const needsShell = process.platform === 'win32' && /\.(bat|cmd)$/i.test(command);
	const r = spawnSync(command, args, {
		encoding: 'utf8',
		windowsHide: true,
		cwd,
		shell: needsShell,
	});
	if (r.error) throw new Error(`${label} 无法启动：${r.error.message}`);
	if (r.status !== 0) {
		console.error((r.stdout || '') + (r.stderr || ''));
		throw new Error(`${label} 失败（exit ${r.status}）`);
	}
	return (r.stdout || '').trim();
}

function main() {
	const projectDir = resolveProjectDir();
	console.log(`Android 工程：${projectDir}`);

	// Windows 下要用 gradlew.bat；unix 用 ./gradlew
	const isWin = process.platform === 'win32';
	const gradlew = path.join(projectDir, isWin ? 'gradlew.bat' : 'gradlew');
	if (!fs.existsSync(gradlew)) {
		throw new Error(`找不到 ${gradlew}`);
	}

	console.log('正在构建 release APK…');
	run('gradle', gradlew, [':app:assembleRelease', '--offline'], projectDir);

	const candidates = [
		path.join(projectDir, 'app', 'build', 'outputs', 'apk', 'release', 'app-release.apk'),
		path.join(projectDir, 'app', 'build', 'outputs', 'apk', 'release', 'app-release-unsigned.apk'),
	];
	const built = candidates.find((f) => fs.existsSync(f));
	if (!built) {
		throw new Error(`构建成功但找不到 APK，试过：\n  ${candidates.join('\n  ')}`);
	}

	fs.mkdirSync(BIN, { recursive: true });
	fs.copyFileSync(built, OUT_APK);

	const size = fs.statSync(OUT_APK).size;
	console.log(`已输出：${OUT_APK}`);
	console.log(`大小：${(size / 1024 / 1024).toFixed(1)} MB`);
	console.log('下一步：pnpm client:android:publish');
}

main();
