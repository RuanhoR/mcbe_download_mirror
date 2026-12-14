import { CHUNK_SIZE, createSpillBuffer, type SpillBuffer } from './blob-store';

export interface FetchProgress {
	loaded: number;
	total: number;
}

/** 大 APK 下载：按 4MB 写 IndexedDB，不把整包留在内存。 */
export async function fetchBlobToSpill(
	url: string,
	options: { signal?: AbortSignal; onProgress?: (progress: FetchProgress) => void } = {},
): Promise<{ blob: Blob; buffer: SpillBuffer }> {
	const response = await fetch(url, { signal: options.signal, headers: { Accept: '*/*' } });
	if (!response.ok) throw new Error(`下载失败：HTTP ${response.status} ${response.statusText}`);
	if (response.type === 'opaqueredirect') {
		throw new Error('下载被重定向到跨域页面，浏览器拿不到文件');
	}
	const spill = await createSpillBuffer();
	const total = Number(response.headers.get('content-length') ?? 0);
	let loaded = 0;
	try {
		if (!response.body) {
			const bytes = new Uint8Array(await response.arrayBuffer());
			await spill.append(bytes);
			loaded = bytes.byteLength;
		} else {
			const reader = response.body.getReader();
			const pending = new Uint8Array(CHUNK_SIZE);
			let filled = 0;
			for (;;) {
				const { done, value } = await reader.read();
				if (done) break;
				let offset = 0;
				while (offset < value.byteLength) {
					const take = Math.min(CHUNK_SIZE - filled, value.byteLength - offset);
					pending.set(value.subarray(offset, offset + take), filled);
					filled += take;
					offset += take;
					if (filled === CHUNK_SIZE) {
						await spill.append(pending);
						filled = 0;
					}
				}
				loaded += value.byteLength;
				options.onProgress?.({ loaded, total });
			}
			if (filled > 0) await spill.append(pending.subarray(0, filled));
		}
		options.onProgress?.({ loaded, total: total || loaded });
		return { blob: await spill.toBlob(), buffer: spill };
	} catch (error) {
		await spill.discard().catch(() => undefined);
		throw error;
	}
}

/** 注入用的小文件直接内存读取 */
export async function fetchBlob(
	url: string,
	options: { signal?: AbortSignal; onProgress?: (progress: FetchProgress) => void } = {},
): Promise<Blob> {
	const response = await fetch(url, { signal: options.signal, headers: { Accept: '*/*' } });
	if (!response.ok) throw new Error(`下载失败：HTTP ${response.status}`);
	if (!response.body) return response.blob();
	const reader = response.body.getReader();
	const chunks: BlobPart[] = [];
	let loaded = 0;
	for (;;) {
		const { done, value } = await reader.read();
		if (done) break;
		chunks.push(value as BlobPart);
		loaded += value.byteLength;
		options.onProgress?.({ loaded, total: Number(response.headers.get('content-length') ?? 0) });
	}
	return new Blob(chunks, { type: 'application/octet-stream' });
}

export async function sha256Hex(data: ArrayBuffer | Uint8Array): Promise<string> {
	const bytes = data instanceof Uint8Array ? data : new Uint8Array(data);
	const digest = await crypto.subtle.digest('SHA-256', bytes as BufferSource);
	return Array.from(new Uint8Array(digest), (byte) => byte.toString(16).padStart(2, '0')).join('');
}

export function formatBytes(bytes: number): string {
	if (!Number.isFinite(bytes) || bytes <= 0) return '0 B';
	const units = ['B', 'KB', 'MB', 'GB'];
	const i = Math.min(Math.floor(Math.log(bytes) / Math.log(1024)), units.length - 1);
	return `${(bytes / 1024 ** i).toFixed(i === 0 ? 0 : 2)} ${units[i]}`;
}
