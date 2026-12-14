import type { MessageKey } from "./zh";

/** 英文文案（部分取自旧站 bundle）。缺 key 会 typecheck 失败。 */
export const en: Record<MessageKey, string> = {
  "nav.home": "Home",
  "nav.mcbe": "MCBE",
  "nav.mcpc": "Windows",
  "nav.bds": "BDS",
  "nav.fcl": "FCL",
  "nav.netease": "NetEase",
  "nav.rank": "Ranking",
  "nav.hmcl": "HMCL",
  "nav.pcl": "PCL",
  "nav.axolotl": "Axolotl",
  "nav.launcher": "Launchers",
  "nav.client": "Client",
  "nav.menu": "Menu",
  "nav.lang": "Language",

  "footer.disclaimer":
    "Unofficial site collecting community software only. Minecraft is a trademark of Mojang, not affiliated with Mojang / Microsoft.",
  "footer.sources": "Sources",
  "footer.sourceYidong": "Mobile Cloud channel (master link)",

  // 顶部一次性提示
  "tip.banner":
    "Mobile Cloud mcbe/mcpc entries are mirrored by this site; direct-link resolution is a subservice of this site. Do not abuse — for learning only.",
  "tip.dismiss": "Dismiss notice",

  // Clients
  "client.title": "MCDownload Client",
  "client.beta": "Beta: Client",
  "client.subtitle":
    "Bedrock downloads, BDS servers, Java editions and loaders — on desktop and on your phone.",
  "client.platform.win": "Windows 10 / 11 (x64)",
  "client.platform.android": "Android 8.0+ (arm64-v8a / armeabi-v7a)",
  "client.size.win": "about 0.9 MB, single portable exe",
  "client.size.android": "about 22 MB, signed APK",
  "client.version.win": "version 0.1 beta",
  "client.version.android": "version 1.0",
  "client.download.win": "Download exe",
  "client.download.android": "Download APK",
  "client.feature1.win": "Detects Appx / GDK packages and installs Bedrock automatically",
  "client.feature2.win": "One-click BDS instances with automatic ports and folders",
  "client.feature3.win": "Java edition: vanilla / Fabric / Forge / NeoForge / OptiFine",
  "client.feature1.android": "Browse community addons from PMNX — and publish your own .mcaddon / .mcpack / .mcworld",
  "client.feature2.android": "Lists game builds by version group and architecture, straight from mobile-cloud links",
  "client.feature3.android": "Download manager with progress bars and a custom folder; four themes, two languages",
  "client.note.win":
    "Beta software, features are still being filled in. Windows only; feedback is welcome.",
  "client.note.android":
    "Beta software, features are still being filled in. Sign in to raise the mobile-cloud parse quota from 4 to 20 per day.",
  "client.tab.win": "Windows desktop",
  "client.tab.android": "Android",
  "client.versionValue": "Version {v}",
  "client.hash.title": "Checksums",
  "client.hash.sha256": "SHA-256",
  "client.hash.md5": "MD5",
  "client.copy": "Copy",
  "client.copied": "Copied",
  "client.info.error": "Could not load version info; showing built-in details.",
  "seo.client.title": "MCDownload Client (Beta: Client)",
  "seo.client.desc":
    "The MCDownload client for Windows and Android: Bedrock installs, BDS servers, Java editions and loaders in one place.",

  // 杂项文件下载
  "misc.title": "Miscellaneous Downloads",
  "misc.subtitle":
    "Installers that are not in the regular download list, resolved by this site.",
  "misc.fromMcappx": "From mcappx.com",
  "misc.yidongLink": "Mobile Cloud link",
  "misc.sourceSite": "MCAppx source",
  "misc.minecraftFramework": "Minecraft Framework",
  "misc.mcdp": "MCDP (Minecraft helper installer)",
  "misc.xboxGamingServices": "Xbox Gaming Services",
  "misc.microsoftStore": "Microsoft Store",
  "misc.xboxIdentityProvider": "Xbox Identity Provider",
  "misc.gdkPatch": "GDK patch app",
  "misc.appInstaller": "App Installer",
  "misc.arm": "Arm",
  "misc.x86": "x86",
  "misc.x64": "x64",
  "misc.x86x64": "x86/x64",
  "misc.winPhoneArm": "Windows Phone Mobile arm",
  "misc.winPhoneArm64": "Windows Phone Mobile arm64",

  "home.title": "Download Minecraft Bedrock Edition & Launchers",
  "home.subtitle":
    "Browse all versions and get direct download links (APK / Windows / Launcher).",
  "home.disclaimer": "Unofficial site, community-collected software only.",
  "home.browseVersions": "Browse Versions",
  "home.browseWindows": "Browse Windows Versions",
  "home.viewDownloads": "View Downloads",
  "home.cardMcbe":
    "Minecraft Bedrock mobile builds, browsable by major version group (1.x ~ 26.x history).",
  "home.cardWin":
    "Minecraft Bedrock for Windows (Appx / exe), x64 / x86 / arm.",
  "home.cardBds":
    "Minecraft Bedrock Dedicated Server builds (Windows / Linux), mirrored by this site.",
  "home.cardFcl": "Fold Craft Launcher — a Minecraft launcher for Android.",
  "home.cardLauncher": "Third-party Minecraft launchers and official links.",
  "home.cardNetease":
    "Minecraft China Edition by NetEase; downloads and accounts live on their official site.",
  "home.cardRank": "Cumulative download ranking of all mobile-cloud outlink shares, updated daily.",
  "home.cardMisc":
    "Loose installers not in the regular list: Minecraft framework, MCDP, Xbox components, Microsoft Store, etc.",
  "home.visitWebsite": "Visit Website",
  "home.viewRank": "View Ranking",
  "home.learnMore": "Learn More",
  "home.cardLaunchers":
    "FCL / Axolotl / HMCL / PCL — GitHub Release mirrors on this site or source-site links, all in one place.",
  "home.browseLaunchers": "Browse Launchers",

  // Launchers directory page (/launcher)
  "launcher.title": "Community Launchers",
  "launcher.subtitle":
    "Community Minecraft launchers: FCL / Axolotl fully mirrored from GitHub Releases (Mobile Cloud + GitHub), HMCL / PCL link out to source sites.",
  "launcher.cardFcl":
    "Minecraft launcher for Android. All GitHub Releases mirrored here — download the APK for your architecture.",
  "launcher.cardAxolotl":
    "Cross-platform Minecraft launcher (Windows / macOS / Linux). All GitHub Release installers mirrored here.",
  "launcher.cardHmcl":
    "Open-source Minecraft launcher with multi-version and mirror support. Links to the source site.",
  "launcher.cardPcl":
    "Third-party Minecraft launcher for Windows. Links to the official site and fallback builds.",
  "launcher.viewList": "Browse Versions",
  "launcher.visitSite": "Visit Source Site",

  "common.count": "{n} versions",
  "common.arch": "Architecture",
  "common.search": "Search versions...",
  "common.sortNewest": "Newest First",
  "common.sortBeta": "Beta First",
  "common.sortStable": "Stable First",
  "common.loadingList": "Loading versions...",
  "common.loadFailed": "Failed to load",
  "common.noResults": "No results found",
  "common.noDownloads": "No downloads available",
  "common.beta": "Beta",
  "common.stable": "Stable",
  "common.changelog": "Changelog",
  "common.versionIndex": "Version history",
  "common.updatedAt": "Updated at",
  "common.fileSize": "File size",
  "common.download": "Download",

  "mcbe.title": "Minecraft Bedrock Edition (MCBE)",
  "notification.title": "Notice",
  "notification.label": `<div style='font-size:20px'>Data sources of this site:</div>
  1. MCBE APK: zhao_il <a href="bbk.endyun.ltd">BBK.endyun.ltd</a> (except for the \`Mobile Cloud Drive channel\`, all others come from upstream)

  2. MCBE Windows: MCAPPX <a href="mcappx.com">MCAPPX.com</a> (except for the \`Mobile Cloud Drive channel\`, all others come from upstream)

  3. FCL, Axolotl: Github Release repos <a href="https://github.com/FCL-Team/FoldCraftLauncher/">FCL</a> / <a href="https://github.com/Axolotl-Launcher/Axolotl">Axolotl</a> (this site adds a gh-proxy.com layer and mirrors them to Mobile Cloud; all from upstream)

  4. PCL, HMCL, NetEase: all directly redirect to the source sites

  5. Miscellaneous files: currently all from <a href="mcappx.com/download">MCAPPX.com/download/</a>`,
  "mcpc.title": "Minecraft Bedrock Edition for Windows",
  "bds.title": "Minecraft Bedrock Dedicated Server (BDS)",

  "dialog.close": "Close",
  "dialog.fetching": "Fetching download links...",
  "dialog.ready": "Download ready",
  "dialog.failed": "Failed to get link",
  "dialog.noOption": "No download links for this option",
  "dialog.noArch": "No links for this architecture on this version",
  "dialog.copy": "Copy",
  "dialog.copied": "Copied",
  "dialog.open": "Open",

  "fcl.title": "Fold Craft Launcher (FCL)",
  "fcl.subtitle":
    "A Minecraft launcher for Android — direct links from official GitHub Releases.",
  "fcl.loading": "Loading releases...",
  "fcl.supportAuthor": "Support Author (GitHub)",
  "fcl.universal": "Universal",
  "fcl.downloadAsset": "Download · {name} ({size})",

  // Axolotl page
  "axolotl.title": "Axolotl Launcher",
  "axolotl.loading": "Loading releases...",

  "netease.title": "NetEase Edition",
  "netease.desc":
    "Minecraft China Edition published by NetEase; downloads and account management live on their official site. This site hosts no installers — please download from the official website.",
  "netease.action": "Visit mc.163.com",
  "hmcl.title": "HMCL",
  "hmcl.desc":
    "Hello Minecraft! Launcher — an open-source Minecraft launcher with multi-version and mirror support.",
  "hmcl.action": "Visit hmcl.huangyuhui.net",
  "pcl.title": "PCL",
  "pcl.desc":
    "Plain Craft Launcher — a third-party Minecraft launcher for Windows.",
  "pcl.action": "Visit Offical WebSite",
  // PCL 专属告示
  "pcl.notice1020": "Because of the 10/20 incident",
  "pcl.notice1020Desc":
    "You can download version 2.13, the one in use here. If you do not trust it, run it in a virtual machine first (e.g. VMware).",
  "pcl.noticeDisclaimer":
    "For learning reference only. Not an official distribution — do not use it commercially or redistribute it.",
  "pcl.linkYidong": "Mobile Cloud link",
  "pcl.linkLocal": "Resolved by this site",
  "pcl.linkVm": "VMware",
  "pcl.noticeUpdate":
    "To stay on 2.99 instead of updating, disable auto-update",
  "pcl.noticeUpdateDesc":
    "Append the line below to <PCL.exe folder>/PCL/Setup.ini. If an entry starting with SystemSystemUpdate: already exists, change the value after the colon to 3.",

  "notfound.title": "Page Not Found",
  "notfound.desc": "The page you requested does not exist.",
  "notfound.back": "Back to Home",

  // 下载来源（后端 Download.type 返回英文代号，这里按 src.<代号> 映射）
  "src.mcappx-page": "MCAPPX Page",
  "src.xbox": "Xbox Live Link",
  "src.mcappx-jp": "Japan Node",
  "src.mcappx-us": "US Node",
  "src.pan123": "123Pan",
  "src.pan123-appx": "123Pan Appx",
  "src.pan123-exe": "123Pan Exe",
  "src.pan123-od365": "123Pan (ex-OneDrive_365)",
  "src.onedrive": "OneDrive",
  "src.quark": "Quark Drive",
  "src.quark-od365": "Quark Drive (ex-OneDrive_365)",
  "src.uc": "UC Drive",
  "src.mobile-cloud": "Mobile Cloud",
  "src.mobile-cloud-share": "Mobile Cloud - Share",
  "src.mobile-cloud-direct": "Mobile Cloud - Direct",
  "src.no-oreui": "No-OreUI build",
  "src.github": "GitHub",
  "src.official": "Minecraft official",

  // Mobile Cloud sync progress
  "sync.title": "Mobile Cloud sync progress",
  "sync.subtitle": "Version mirror coverage of the Mobile Cloud channel, maintained by the sync pipeline.",
  "sync.mcbe": "Mobile (MCBE)",
  "sync.win": "Windows",
  "sync.synced": "{n} / {total} versions synced",
  "sync.unsynced": "{n} entries missing (version × arch)",
  "sync.allDone": "Fully synced",
  "sync.latest": "Latest upstream",
  "sync.syncedLatest": "Synced up to",
  "sync.noSource": "{n} versions have no upstream package and are not counted",
  "sync.updatedAt": "Mirror data updated",

  // Download ranking (/rank, data from GET /yidong/rank)
  "rank.title": "Mobile Cloud Download Ranking",
  "rank.subtitle": "Sorted by cumulative downloads of outlink shares, updated daily.",
  "rank.stats": "{total} shares · {dl} downloads in total",
  "rank.traffic": "Outbound traffic {bytes}",
  "rank.search": "Search file name...",
  "rank.colRank": "Rank",
  "rank.colName": "File",
  "rank.colDl": "Downloads",
  "rank.colBrw": "Views",
  "rank.colCreated": "Created",
  "rank.empty": "The ranking hasn't been generated yet, check back later",
  "rank.loadMore": "Load more ({shown}/{total})",
  "rank.allShown": "All {total} entries shown",

  // SEO (per-route <title> / meta description, see src/seo.ts)
  "seo.home.title": "Download Minecraft Bedrock Edition & Launchers - MCDownload",
  "seo.home.desc":
    "MCDownload lists Minecraft Bedrock (MCBE) APK, Windows builds, BDS server and FCL / PCL / HMCL launcher versions with direct download links.",
  "seo.mcbe.title": "Minecraft Bedrock Edition (MCBE) APK Download - MCDownload",
  "seo.mcbe.desc":
    "Browse every Minecraft Bedrock mobile version (0.x – 26.x) with APK direct download links and changelogs.",
  "seo.mcpc.title": "Minecraft Bedrock Edition for Windows Download - MCDownload",
  "seo.mcpc.desc":
    "Browse Minecraft Bedrock Windows builds (Appx / exe) with x64 / x86 / arm direct download links.",
  "seo.bds.title": "Minecraft BDS Server Download - MCDownload",
  "seo.bds.desc":
    "Download Bedrock Dedicated Server official builds for Windows / Linux, mirrored by this site.",
  "seo.fcl.title": "Fold Craft Launcher (FCL) Download - MCDownload",
  "seo.fcl.desc":
    "All Fold Craft Launcher (FCL) GitHub Release builds with direct links — universal and per-architecture packages.",
  "seo.axolotl.title": "Axolotl Launcher Download - MCDownload",
  "seo.axolotl.desc":
    "All Axolotl Launcher GitHub Release builds with direct links — Windows / macOS / Linux installers (Mobile Cloud + GitHub).",
  "seo.launcher.title": "Community Minecraft Launchers - MCDownload",
  "seo.launcher.desc":
    "Community Minecraft launchers: all FCL and Axolotl GitHub Release builds with direct links (Mobile Cloud + GitHub), plus HMCL / PCL source-site links.",
  "seo.netease.title": "Minecraft NetEase China Edition - MCDownload",
  "seo.netease.desc":
    "Introduction and official website for the NetEase-operated Minecraft China Edition. No installers are hosted here.",
  "seo.hmcl.title": "HMCL Launcher - MCDownload",
  "seo.hmcl.desc":
    "Hello Minecraft! Launcher — open-source Minecraft launcher with multi-version and mirror support. Official site entry.",
  "seo.pcl.title": "PCL Launcher Download & Guide - MCDownload",
  "seo.pcl.desc":
    "Plain Craft Launcher (PCL) — third-party Minecraft launcher for Windows. Intro, official site and fallback builds.",
  "seo.misc.title": "Minecraft Miscellaneous Downloads - MCDownload",
  "seo.misc.desc":
    "Direct downloads for Minecraft Framework, MCDP, Xbox Gaming Services, Microsoft Store and other misc installers.",
  "seo.rank.title": "Mobile Cloud Download Ranking - MCDownload",
  "seo.rank.desc":
    "Top 500 outlink shares on the mobile cloud channel by cumulative downloads, updated daily.",
  "seo.notfound.title": "Page Not Found - MCDownload",
  "seo.notfound.desc": "The page you requested does not exist. Go back to the homepage.",

  // Drop OreUI dialog
  "drop.button": "Build no-OreUI APK",
  "drop.title": "Build no-OreUI APK",
  "drop.hint": "Inject the library and re-sign in your browser, then download the APK",
  "drop.keyHint": "Uses the site-wide self-signed key by default (updatable install); you can supply your PEM",
  "drop.keyPrivate": "Custom private key PEM",
  "drop.keyCert": "Custom certificate PEM",
  "drop.cancel": "Cancel",
  "drop.close": "Close",
  "drop.logHint": "Progress logs appear here",
  "drop.result": "Download patched APK",
  "common.hash": "Checksum",
  "common.hashAlgo": "SHA-256",
  "common.hashCopy": "Copy",
  "common.hashCopied": "Copied",
  "common.hashHint": "After downloading, compare the whole-file hash; a match means the file is intact and untampered",
  "common.hashGuideTitle": "How to verify",
  "common.hashGuideWin": "Windows (PowerShell): Get-FileHash .\\file -Algorithm SHA256",
  "common.hashGuideUnix": "macOS / Linux: sha256sum file",
  "common.quickParse": "Download via parser",
  "common.quickParseHint": "Parsed into a direct link by lz.qaiu.top; multi-file shares let you pick inside",
  "common.parseBy": "Parsed by lz.qaiu.top",
  "common.tabDownload": "Download",
  "common.tabChecksum": "Checksum",
  "common.tabParse": "Parse-site",
  "common.tabHash": "Original hash",
  "common.tabUpstream": "Upstream channels",
  "common.tabSite": "Site channel",
  "common.siteBadge": "Recommended · Fast · No login",
  "common.hashEmpty": "No checksum available",
};
