/** ForceCloseOreUI 网页版：上游资产、gh-proxy、版本门槛。 */
const SOURCE_REPO = 'https://github.com/yinghuajimew/yinghuaji-ForceCloseOreUI';
const HELPER_REPO = 'https://github.com/yinghuajimew/yhjmew.no.ore.ui';

const helperAsset = (name: string) => `${HELPER_REPO}/raw/main/app/src/main/assets/${name}`;

export const GH_PROXY = 'https://gh-proxy.com/';

export type AssetKey =
	| 'libForceCloseOreUI.so'
	| 'libForceCloseOreUI_standalone.so'
	| 'libpreloader.so'
	| 'inject_classes.dex'
	| 'yinghuaji';

export const ASSET_URLS: Record<AssetKey, string> = {
	'libForceCloseOreUI.so': `${SOURCE_REPO}/releases/download/latest/libForceCloseOreUI.so`,
	'libForceCloseOreUI_standalone.so': helperAsset('libForceCloseOreUI_standalone.so'),
	'libpreloader.so': helperAsset('libpreloader.so'),
	'inject_classes.dex': helperAsset('inject_classes.dex'),
	'yinghuaji': helperAsset('yinghuaji'),
};

export const ASSET_SIZES: Record<AssetKey, number> = {
	'libForceCloseOreUI.so': 529096,
	'libForceCloseOreUI_standalone.so': 1156352,
	'libpreloader.so': 3913856,
	'inject_classes.dex': 110248,
	'yinghuaji': 70,
};

export const proxyUrl = (githubUrl: string) => `${GH_PROXY}/${githubUrl.replace(/^https?:\/\//, '')}`;

export const injectedMarker = 'dev/yejdhi/loader/OreUIConfig';

/** >= 1.21.20，26.x 这种新年号也算（等价于 1.26） */
export function canDropOreUi(version: string): boolean {
	const parts = version.split('.').map((part) => Number.parseInt(part, 10));
	if (parts.some((part) => !Number.isFinite(part))) return false;
	const [major, minor, patch] = parts;
	if (major === 1) {
		if (minor === undefined) return false;
		return minor > 21 || (minor === 21 && (patch ?? 0) >= 20);
	}
	return major >= 20 && minor !== undefined;
}

export const SIG_COVERAGE = ['1.26.62.1', '1.26.60', '1.26.20', '1.21.130', '1.21.90', '1.21.0'];
