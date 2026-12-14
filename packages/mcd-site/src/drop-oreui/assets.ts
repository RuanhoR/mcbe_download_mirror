import { ASSET_SIZES, ASSET_URLS, proxyUrl, type AssetKey } from './config';
import { fetchBlob, formatBytes, sha256Hex } from './download';

export interface AssetFetchReport {
	name: AssetKey;
	size: number;
	source: 'local' | 'gh-proxy';
	sha256: string;
	sizeWarning: boolean;
}

/** 注入资产：本地 vendor 优先，否则经 gh-proxy（GitHub 直连太慢）。 */
export async function fetchAsset(
	name: AssetKey,
	options: {
		signal?: AbortSignal;
		useLocalVendor?: boolean;
		onProgress?: (loaded: number, total: number) => void;
		onMessage?: (message: string) => void;
	} = {},
): Promise<{ bytes: Uint8Array; report: AssetFetchReport }> {
	const expected = ASSET_SIZES[name];
	let blob: Blob | undefined;
	let source: AssetFetchReport['source'] = 'local';

	if (options.useLocalVendor !== false) {
		try {
			const local = await fetchBlob(`/vendor/${name}`, {
				signal: options.signal,
				onProgress: ({ loaded, total }) => options.onProgress?.(loaded, total),
			});
			if (Math.abs(local.size - expected) / expected < 0.05) {
				blob = local;
			} else {
				options.onMessage?.(`本地 ${name} 大小异常（${formatBytes(local.size)}），改用 gh-proxy`);
			}
		} catch {
			// 没放本地 vendor 是正常的，静默回退
		}
	}

	if (!blob) {
		source = 'gh-proxy';
		options.onMessage?.(`通过 gh-proxy 获取 ${name}`);
		blob = await fetchAssetViaProxy(name, options);
	}

	const buffer = await blob.arrayBuffer();
	return {
		bytes: new Uint8Array(buffer),
		report: {
			name,
			size: blob.size,
			source,
			sha256: await sha256Hex(buffer),
			sizeWarning: Math.abs(blob.size - expected) / expected >= 0.05,
		},
	};
}

async function fetchAssetViaProxy(
	name: AssetKey,
	options: { signal?: AbortSignal; onProgress?: (loaded: number, total: number) => void },
): Promise<Blob> {
	return fetchBlob(proxyUrl(ASSET_URLS[name]), {
		signal: options.signal,
		onProgress: ({ loaded, total }) => options.onProgress?.(loaded, total),
	});
}
