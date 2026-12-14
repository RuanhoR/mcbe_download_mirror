import type { Download } from '../types';
import { apiRequest } from './oauth';

export type LinkKind = 'landing' | 'share' | 'direct' | 'other';

interface ResolvedShare {
  url: string;
  name: string;
  size: number;
  quota?: { used: number; limit: number; resetAt: number };
}

/** 本站生成的落地页链接一律忽略——前端不经过它，自己调 a.p.z 换直链。 */
export function linkKind(link: Download): LinkKind {
  const url = link.url;
  if (/\/a\/g\/download-netdist-files\//.test(url)) return 'landing';
  if (/yun\.139\.com\/shareweb\/#\/w\/i\//.test(url)) return 'share';
  if (isDirectLink(url)) return 'direct';
  return 'other';
}

/** BDS 这类接口后端直接给 139 预签名 URL，没有 share 可解析。 */
export function isDirectLink(url: string): boolean {
  if (!/^https?:\/\//.test(url)) return false;
  if (/yun\.139\.com|pan\.quark\.cn|drive\.uc\.cn|123pan\.cn|github\.com/.test(url)) return false;
  return (
    /[?&]X-Amz-Signature=/.test(url) ||
    /\.(apk|zip|tar\.gz|tgz|exe|Appx|msixbundle)(?:[?#]|$)/i.test(url) ||
    /response-content-disposition/i.test(url) ||
    /eos-.*\.cmecloud\.cn|d\.pcs\./.test(url)
  );
}

/** 从 yun.139.com 分享页取 share code（不从落地页取） */
export function shareCodeFromLink(link: Download): string | undefined {
  if (linkKind(link) !== 'share') return undefined;
  return shareCodeFromUrl(link.url);
}

/** 落地页也带同一个 share code；本站自己拿它请求 a.p.z，不打开落地页。 */
export function shareCodeFromUrl(url: string): string | undefined {
  const yun = /yun\.139\.com\/shareweb\/#\/w\/i\/([A-Za-z0-9]+)/.exec(url);
  if (yun) return yun[1];
  const landing = /\/a\/g\/download-netdist-files\/([A-Za-z0-9]+)/.exec(url);
  return landing?.[1];
}

export function shareCodeFromLinks(links: Download[]): string | undefined {
  for (const link of links) {
    const code = shareCodeFromLink(link);
    if (code) return code;
  }
  return undefined;
}

/** 「Have Yidong Download」= 列表里有 139 分享条目（落地页不算） */
export function hasYidongDownload(links: Download[]): boolean {
  return links.some((link) => linkKind(link) === 'share');
}

/**
 * 去 OreUI 用：优先取后端换发的「移动云盘直链」，否则取任意 CDN 预签名直链。
 * 有了它就不必再拿分享码调 a.p.z，也不需要登录。
 */
export function pickDirectApkUrl(links: Download[]): string | undefined {
  const named = links.find((link) => link.name.includes('直链') && linkKind(link) === 'direct');
  if (named) return named.url;
  const cdn = links.find((link) => linkKind(link) === 'direct' && /[?&]X-Amz-Signature=|\.apk(?:[?#]|$)/i.test(link.url));
  return cdn?.url;
}

/** 把一条下载项换成浏览器能直接下载的 URL；share 走本站解析 API + token。 */
export async function resolveLinkToDirectUrl(link: Download, token: string): Promise<string> {
  const kind = linkKind(link);
  if (kind === 'direct') return link.url;
  const code = shareCodeFromUrl(link.url);
  if (!code) return link.url;
  const resolved = await apiRequest<ResolvedShare>(
    `/yidong/oneselfuse/share-read/${encodeURIComponent(code)}?type=download&dindex=0`,
    token,
  );
  if (!resolved.url) throw new Error('解析接口没有返回直链');
  return resolved.url;
}

/** 解析完直接发起下载，不打开落地页。 */
export function openDirectDownload(url: string): void {
  const anchor = document.createElement('a');
  anchor.href = url;
  anchor.rel = 'noopener noreferrer';
  anchor.target = '_blank';
  document.body.appendChild(anchor);
  anchor.click();
  anchor.remove();
}
