/**
 * 中文是 key 的唯一真源：`MessageKey` 从这里推导，
 * en / ja 必须补齐每一个 key（类型是 Record<MessageKey, string>），
 * 少翻一个都会在 typecheck 挂掉 —— 别再出现「加了 key 忘了翻」。
 */
export const zh = {
  // 导航
  "nav.home": "首页",
  "nav.mcbe": "MCBE",
  "nav.mcpc": "Windows 版",
  "nav.bds": "BDS 服务端",
  "nav.fcl": "FCL",
  "nav.netease": "网易版",
  "nav.rank": "下载排行",
  "nav.hmcl": "HMCL",
  "nav.pcl": "PCL",
  "nav.axolotl": "Axolotl",
  "nav.launcher": "启动器",
  "nav.client": "客户端",
  "nav.menu": "菜单",
  "nav.lang": "语言",

  // 页脚
  "footer.disclaimer":
    "非官方站点，仅收集社区软件。Minecraft 是 Mojang 的商标，与 Mojang / Microsoft 无关。",
  "footer.sources": "数据源",
  "footer.sourceYidong": "移动云盘通道总链接",

  // 顶部一次性提示
  "tip.banner":
    "移动云盘 mcbe/mcpc 为本站搬运，直链解析为本站子服务，请勿滥用，仅供学习。",
  "tip.dismiss": "关闭提示",

  // 客户端
  "client.title": "MCDownload 客户端",
  "client.beta": "Beta: Client",
  "client.subtitle": "基岩版下载、BDS 服务器、Java 版与加载器，桌面与手机都有。",
  "client.platform.win": "Windows 10 / 11（x64）",
  "client.platform.android": "Android 8.0+（arm64-v8a / armeabi-v7a）",
  "client.size.win": "约 0.9 MB，单文件免安装",
  "client.size.android": "约 22 MB，签名 APK",
  "client.version.win": "版本 0.1 beta",
  "client.version.android": "版本 1.0",
  "client.download.win": "下载 exe",
  "client.download.android": "下载 APK",
  "client.feature1.win": "基岩版安装包自动识别 Appx / GDK 并安装",
  "client.feature2.win": "BDS 服务端一键建实例，端口与目录自动分配",
  "client.feature3.win": "Java 版：原版 / Fabric / Forge / NeoForge / OptiFine",
  "client.feature1.android": "浏览 PMNX 社区模组，也能直接发布自己的 .mcaddon / .mcpack / .mcworld",
  "client.feature2.android": "游戏本体按版本组与架构列出，移动云盘直链直接下载",
  "client.feature3.android": "下载管理带进度条、可自定义下载目录；四套主题、中英双语",
  "client.note.win": "Beta 阶段，功能还在补齐；仅支持 Windows，遇到问题欢迎反馈。",
  "client.note.android":
    "Beta 阶段，功能还在补齐；登录本站账号后移动云盘解析额度由 4 次/天提升到 20 次/天。",
  "client.tab.win": "Windows 桌面版",
  "client.tab.android": "Android 版",
  "client.versionValue": "版本 {v}",
  "client.hash.title": "哈希校验",
  "client.hash.sha256": "SHA-256",
  "client.hash.md5": "MD5",
  "client.copy": "复制",
  "client.copied": "已复制",
  "client.info.error": "版本信息加载失败，当前显示的是内置信息。",
  "seo.client.title": "MCDownload 客户端（Beta: Client）",
  "seo.client.desc":
    "MCDownload 客户端：Windows 桌面端与 Android 端，覆盖基岩版下载安装、BDS 服务器、Java 版与加载器。",

  // 杂项文件下载
  "misc.title": "杂项文件下载",
  "misc.subtitle": "不在常规下载列表里的安装包，统一由本站解析直链。",
  "misc.fromMcappx": "来自 mcappx.com",
  "misc.yidongLink": "移动云盘链接",
  "misc.sourceSite": "MCAppx 源站",
  "misc.minecraftFramework": "Minecraft 框架",
  "misc.mcdp": "MCDP（Minecraft 辅助安装程序）",
  "misc.xboxGamingServices": "Xbox Gaming Services",
  "misc.microsoftStore": "Microsoft Store",
  "misc.xboxIdentityProvider": "Xbox Identity Provider",
  "misc.gdkPatch": "GDK 功能修补应用",
  "misc.appInstaller": "应用安装程序",
  "misc.arm": "Arm",
  "misc.x86": "x86",
  "misc.x64": "x64",
  "misc.x86x64": "x86/x64",
  "misc.winPhoneArm": "Windows Phone Mobile arm",
  "misc.winPhoneArm64": "Windows Phone Mobile arm64",

  // 首页
  "home.title": "下载 Minecraft 基岩版与启动器",
  "home.subtitle": "浏览全部版本，获取直链下载（APK / Windows / 启动器）。",
  "home.disclaimer": "非官方站点，仅收集社区软件。",
  "home.browseVersions": "浏览版本",
  "home.browseWindows": "浏览 Windows 版本",
  "home.viewDownloads": "查看下载",
  "home.cardMcbe":
    "Minecraft 基岩版手机端，按大版本组浏览（含 1.x ~ 26.x 全部历史版本）。",
  "home.cardWin":
    "Minecraft 基岩版 Windows 版本（Appx / exe），支持 x64 / x86 / arm。",
  "home.cardBds":
    "Minecraft 基岩版 BDS 服务端官方包（Windows / Linux），本站镜像直下。",
  "home.cardFcl": "Fold Craft Launcher，Android 上的 Minecraft 启动器。",
  "home.cardLauncher": "第三方 Minecraft 启动器推荐与官网入口。",
  "home.cardNetease": "网易代理的 Minecraft 中国版，官方网站含下载与账号管理。",
  "home.cardRank": "移动云盘全部外链分享的累计下载次数排行，每日自动更新。",
  "home.cardMisc":
    "Minecraft 框架、MCDP、Xbox 组件、Microsoft Store 等杂项安装包。",
  "home.visitWebsite": "访问官网",
  "home.viewRank": "查看排行",
  "home.learnMore": "了解更多",
  "home.cardLaunchers":
    "FCL / Axolotl / HMCL / PCL —— 本站镜像 GitHub Release 或源站入口，一个入口全收。",
  "home.browseLaunchers": "浏览启动器",

  // 社区启动器目录页（/launcher）
  "launcher.title": "社区启动器",
  "launcher.subtitle":
    "社区 Minecraft 启动器：FCL / Axolotl 由本站镜像全部 GitHub Release（移动云盘 + GitHub），HMCL / PCL 跳转源站。",
  "launcher.cardFcl":
    "Android 上的 Minecraft 启动器，本站镜像全部 GitHub Release，按架构下载 APK。",
  "launcher.cardAxolotl":
    "跨平台 Minecraft 启动器（Windows / macOS / Linux），本站镜像全部 GitHub Release 安装包。",
  "launcher.cardHmcl": "开源的 Minecraft 启动器，支持多版本与镜像源，跳转源站下载。",
  "launcher.cardPcl": "Windows 上的第三方 Minecraft 启动器，跳转官网与备用下载。",
  "launcher.viewList": "查看版本",
  "launcher.visitSite": "访问源站",

  // 版本列表（mcbe / mcpc 共用）
  "common.count": "共 {n} 个版本",
  "common.arch": "架构",
  "common.search": "搜索版本...",
  "common.sortNewest": "最新优先",
  "common.sortBeta": "测试版优先",
  "common.sortStable": "正式版优先",
  "common.loadingList": "加载版本列表中...",
  "common.loadFailed": "加载失败",
  "common.noResults": "未找到结果",
  "common.noDownloads": "暂无可用下载",
  "common.beta": "测试版",
  "common.stable": "正式版",
  "common.changelog": "更新日志",
  "common.versionIndex": "版本记录",
  "common.updatedAt": "更新时间",
  "common.fileSize": "文件大小",
  "common.download": "下载",
  // 首页通知版
  "notification.title": "提示",
  "notification.label": `<div style='font-size:20px'>本站数据来源：</div>
  1. MCBE APK: zhao_il <a href="bbk.endyun.ltd">BBK.endyun.ltd</a>(除\`移动云盘通道外，其他均来自上游\`)

  2. MCBE Windows: MCAPPX <a href="mcappx.com">MCAPPX.com</a>(除\`移动云盘通道外，其他均来自上游\`)

  3. FCL、Axolotl: Github Release 仓库源 <a href="https://github.com/FCL-Team/FoldCraftLauncher/">FCL</a> / <a href="https://github.com/Axolotl-Launcher/Axolotl">Axolotl</a>(本站加一层 gh-proxy.com 并搬运到移动云盘，全部来自上游)

  4. PCL、HMCL、网易: 均直接导向源站

  5. 杂项文件：目前都来自<a href="mcappx.com/download">MCAPPX.com/download/</a>`,
  // mcbe 页
  "mcbe.title": "Minecraft 基岩版 (MCBE)",

  // mcpc 页
  "mcpc.title": "Minecraft 基岩版 Windows 版",

  // bds 页
  "bds.title": "Minecraft 基岩版 BDS 服务端",

  // 下载弹窗
  "dialog.close": "关闭",
  "dialog.fetching": "获取下载链接中...",
  "dialog.ready": "下载已就绪",
  "dialog.failed": "获取链接失败",
  "dialog.noOption": "暂无该选项的下载链接",
  "dialog.noArch": "该版本暂无此架构的链接",
  "dialog.copy": "复制",
  "dialog.copied": "已复制",
  "dialog.open": "打开",

  // FCL 页
  "fcl.title": "Fold Craft Launcher (FCL)",
  "fcl.subtitle":
    "Android 上的 Minecraft 启动器，以下为官方 GitHub Release 直链。",
  "fcl.loading": "加载发布版本中...",
  "fcl.supportAuthor": "支持作者（GitHub）",
  "fcl.universal": "通用版",
  "fcl.downloadAsset": "下载 · {name}（{size}）",

  // Axolotl 页
  "axolotl.title": "Axolotl Launcher",
  "axolotl.loading": "加载发布版本中...",

  // 静态介绍页
  "netease.title": "网易版",
  "netease.desc":
    "网易代理的 Minecraft 中国版，官方网站含下载与账号管理。本站不提供任何安装包，请前往官方网站下载。",
  "netease.action": "访问 mc.163.com",
  "hmcl.title": "HMCL",
  "hmcl.desc":
    "Hello Minecraft! Launcher —— 开源的 Minecraft 启动器，支持多版本与镜像源。",
  "hmcl.action": "访问 hmcl.huangyuhui.net",
  "pcl.title": "PCL",
  "pcl.desc": "Plain Craft Launcher —— Windows 上的第三方 Minecraft 启动器。",
  "pcl.action": "访问官网",
  // PCL 专属告示
  "pcl.notice1020": "由于 10/20 神秘事件",
  "pcl.notice1020Desc":
    "可下载本人在用的 2.13 版本。如不信任，可先在虚拟机里运行（如 VMware）。",
  "pcl.noticeDisclaimer":
    "仅供学习参考，非官方分发，请勿用于商业用途或二次分发。",
  "pcl.linkYidong": "移动云盘链接",
  "pcl.linkLocal": "本站解析",
  "pcl.linkVm": "VMware",
  "pcl.noticeUpdate": "如不想更新到 2.99，可禁用自动更新",
  "pcl.noticeUpdateDesc":
    "在 <PCL.exe 所在目录>/PCL/Setup.ini 末尾加上下面这行；如已有以 SystemSystemUpdate: 开头的项，把冒号后的值改成 3。",

  // 404
  "notfound.title": "页面未找到",
  "notfound.desc": "你访问的地址不存在。",
  "notfound.back": "返回首页",

  // 下载来源（后端 Download.type 返回英文代号，这里按 src.<代号> 映射）
  "src.mcappx-page": "MCAPPX 下载页",
  "src.xbox": "Xbox Live 直链",
  "src.mcappx-jp": "日本节点",
  "src.mcappx-us": "美国节点",
  "src.pan123": "123云盘",
  "src.pan123-appx": "123盘 Appx",
  "src.pan123-exe": "123盘 Exe",
  "src.pan123-od365": "123云盘(原OneDrive_365)",
  "src.onedrive": "OneDrive",
  "src.quark": "夸克网盘",
  "src.quark-od365": "夸克网盘(原OneDrive_365)",
  "src.uc": "UC网盘",
  "src.mobile-cloud": "移动云盘",
  "src.mobile-cloud-share": "移动云盘-分享",
  "src.mobile-cloud-direct": "移动云盘-直链",
  "src.no-oreui": "去 OreUI 版",
  "src.github": "GitHub",
  "src.official": "Minecraft 官方源",

  // 移动云盘同步进度
  "sync.title": "移动云盘同步进度",
  "sync.subtitle": "移动云盘通道的版本镜像覆盖情况，由同步流水线自动维护。",
  "sync.mcbe": "手机端 MCBE",
  "sync.win": "Windows 端",
  "sync.synced": "已同步 {n} / {total} 个版本",
  "sync.unsynced": "还差 {n} 项（版本 × 架构）",
  "sync.allDone": "全部同步",
  "sync.latest": "上游最新",
  "sync.syncedLatest": "已同步到",
  "sync.noSource": "另有 {n} 个版本上游无包，未计入",
  "sync.updatedAt": "镜像数据更新于",

  // 下载排行榜（/rank，数据来自 GET /yidong/rank）
  "rank.title": "移动云盘下载排行榜",
  "rank.subtitle": "按外链分享的累计下载次数排序，每日自动更新。",
  "rank.stats": "共 {total} 个分享 · 累计 {dl} 次下载",
  "rank.traffic": "出站流量 {bytes}",
  "rank.search": "搜索文件名...",
  "rank.colRank": "排名",
  "rank.colName": "文件",
  "rank.colDl": "下载次数",
  "rank.colBrw": "浏览次数",
  "rank.colCreated": "创建时间",
  "rank.empty": "榜单尚未生成，请稍后再来",
  "rank.loadMore": "加载更多（已显示 {shown}/{total}）",
  "rank.allShown": "已显示全部 {total} 条",

  // SEO（路由级 <title> / meta description，见 src/seo.ts）
  "seo.home.title": "下载 Minecraft 基岩版与启动器 - MCDownload",
  "seo.home.desc":
    "MCDownload 提供 Minecraft 基岩版 (MCBE) APK、Windows 版、BDS 服务端与 FCL / PCL / HMCL 启动器的版本列表和直链下载。",
  "seo.mcbe.title": "Minecraft 基岩版 (MCBE) APK 下载 - MCDownload",
  "seo.mcbe.desc":
    "浏览 Minecraft 基岩版手机端全部历史版本（0.x ~ 26.x），提供 APK 直链下载与更新日志。",
  "seo.mcpc.title": "Minecraft 基岩版 Windows 版下载 - MCDownload",
  "seo.mcpc.desc":
    "浏览 Minecraft 基岩版 Windows 版本（Appx / exe），支持 x64 / x86 / arm 架构直链下载。",
  "seo.bds.title": "Minecraft BDS 服务端下载 - MCDownload",
  "seo.bds.desc":
    "下载 Minecraft 基岩版专用服务器 (Bedrock Dedicated Server) 官方包，Windows / Linux 平台镜像直下。",
  "seo.fcl.title": "Fold Craft Launcher (FCL) 下载 - MCDownload",
  "seo.fcl.desc":
    "Fold Craft Launcher（FCL）Android 启动器全部 GitHub Release 版本直链下载，含通用版与各架构包。",
  "seo.axolotl.title": "Axolotl Launcher 下载 - MCDownload",
  "seo.axolotl.desc":
    "Axolotl Launcher 全部 GitHub Release 版本直链下载，Windows / macOS / Linux 全平台安装包（移动云盘 + GitHub）。",
  "seo.launcher.title": "社区 Minecraft 启动器下载 - MCDownload",
  "seo.launcher.desc":
    "社区 Minecraft 启动器合集：FCL、Axolotl 全部 GitHub Release 版本直链下载（移动云盘 + GitHub），HMCL / PCL 源站入口。",
  "seo.netease.title": "网易版 Minecraft 中国版官网入口 - MCDownload",
  "seo.netease.desc":
    "网易代理的 Minecraft 中国版介绍与官方网站入口，本站不提供任何安装包，请前往官网下载。",
  "seo.hmcl.title": "HMCL 启动器官网入口 - MCDownload",
  "seo.hmcl.desc":
    "Hello Minecraft! Launcher (HMCL) 开源启动器介绍与官网入口，支持多版本与镜像源。",
  "seo.pcl.title": "PCL 启动器下载与介绍 - MCDownload",
  "seo.pcl.desc":
    "Plain Craft Launcher (PCL) Windows 第三方 Minecraft 启动器，提供介绍、官网入口与备用版本下载。",
  "seo.misc.title": "Minecraft 杂项文件下载 - MCDownload",
  "seo.misc.desc":
    "Minecraft 框架、MCDP、Xbox Gaming Services、Microsoft Store 等杂项安装包直链下载。",
  "seo.rank.title": "移动云盘下载排行榜 - MCDownload",
  "seo.rank.desc": "移动云盘通道全部外链分享的累计下载次数排行 Top500，每日自动更新。",
  "seo.notfound.title": "页面未找到 - MCDownload",
  "seo.notfound.desc": "你访问的地址不存在，请返回首页继续浏览。",

  // 去 OreUI 弹窗
  "drop.button": "生成去 OreUI 版本",
  "drop.title": "生成去 OreUI 版本",
  "drop.hint": "在浏览器里注入库并重新签名，完成后直接下载 APK",
  "drop.keyHint": "默认使用全站统一自签名密钥，可覆盖安装；也可换成自己的 PEM",
  "drop.keyPrivate": "自定义私钥 PEM",
  "drop.keyCert": "自定义证书 PEM",
  "drop.cancel": "取消",
  "drop.close": "关闭",
  "drop.logHint": "处理日志会显示在这里",
  "drop.result": "下载处理好的 APK",
  "common.hash": "校验值",
  "common.hashAlgo": "SHA-256",
  "common.hashCopy": "复制",
  "common.hashCopied": "已复制",
  "common.hashHint": "下载后核对整文件哈希，与上方一致即为完整未篡改",
  "common.hashGuideTitle": "如何校验",
  "common.hashGuideWin": "Windows（PowerShell）：Get-FileHash .\\文件名 -Algorithm SHA256",
  "common.hashGuideUnix": "macOS / Linux：sha256sum 文件名",
  "common.quickParse": "到解析站下载",
  "common.quickParseHint": "经 lz.qaiu.top 解析为直链，多文件分享可在页内选择",
  "common.parseBy": "由 lz.qaiu.top 提供解析",
  "common.tabDownload": "下载",
  "common.tabChecksum": "校验",
  "common.tabParse": "解析站下载",
  "common.tabHash": "原版哈希",
  "common.tabUpstream": "上游下载通道",
  "common.tabSite": "本站下载通道",
  "common.siteBadge": "推荐·快速·免登录",
  "common.hashEmpty": "暂无哈希信息",
};

export type MessageKey = keyof typeof zh;
