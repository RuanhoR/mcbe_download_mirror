import type { MessageKey } from "./zh";

/** 日文文案（部分取自旧站 bundle）。缺 key 会 typecheck 失败。 */
export const ja: Record<MessageKey, string> = {
  "nav.home": "ホーム",
  "nav.mcbe": "MCBE",
  "nav.mcpc": "Windows版",
  "nav.bds": "BDS",
  "nav.fcl": "FCL",
  "nav.netease": "中国版",
  "nav.rank": "ダウンロード順位",
  "nav.hmcl": "HMCL",
  "nav.pcl": "PCL",
  "nav.axolotl": "Axolotl",
  "nav.launcher": "ランチャー",
  "nav.client": "クライアント",
  "nav.menu": "メニュー",
  "nav.lang": "言語",

  "footer.disclaimer":
    "非公式サイト。コミュニティ収集ソフトウェアのみ。Minecraft は Mojang の商標であり、Mojang / Microsoft とは無関係です。",
  "footer.sources": "データソース",
  "footer.sourceYidong": "モバイルクラウドチャネル（まとめリンク）",

  // 顶部一次性提示
  "tip.banner":
    "モバイルクラウドの mcbe/mcpc は本サイトから転載したものです。直リンク解決は本サイトのサブサービスです。悪用しないでください（学習目的のみ）。",
  "tip.dismiss": "通知を閉じる",

  // クライアント
  "client.title": "MCDownload クライアント",
  "client.beta": "Beta: Client",
  "client.subtitle": "Bedrock のダウンロード、BDS サーバー、Java 版とローダー。PC にもスマホにも対応。",
  "client.platform.win": "Windows 10 / 11（x64）",
  "client.platform.android": "Android 8.0 以降（arm64-v8a / armeabi-v7a）",
  "client.size.win": "約 0.9 MB・単体 exe",
  "client.size.android": "約 22 MB・署名済み APK",
  "client.version.win": "バージョン 0.1 beta",
  "client.version.android": "バージョン 1.0",
  "client.download.win": "exe をダウンロード",
  "client.download.android": "APK をダウンロード",
  "client.feature1.win": "Appx / GDK を自動判別して Bedrock をインストール",
  "client.feature2.win": "BDS インスタンスをワンクリック作成（ポート・フォルダ自動）",
  "client.feature3.win": "Java 版：Vanilla / Fabric / Forge / NeoForge / OptiFine",
  "client.feature1.android": "PMNX のコミュニティアドオンを一覧・導入、自作パッケージも公開可能",
  "client.feature2.android": "バージョングループとアーキテクチャ別に出典を一覧、移動雲盤の直リンクで直接取得",
  "client.feature3.android": "進捗付きのダウンロード管理と保存先指定、4 テーマ・2 言語対応",
  "client.note.win": "ベータ版のため機能は順次追加中。Windows のみ対応。不具合報告は歓迎です。",
  "client.note.android":
    "ベータ版のため機能は順次追加中。ログインすると移動雲盤の解析上限が 1 日 4 回から 20 回に増えます。",
  "client.tab.win": "Windows デスクトップ版",
  "client.tab.android": "Android 版",
  "client.versionValue": "バージョン {v}",
  "client.hash.title": "ハッシュ",
  "client.hash.sha256": "SHA-256",
  "client.hash.md5": "MD5",
  "client.copy": "コピー",
  "client.copied": "コピー済み",
  "client.info.error": "バージョン情報を読み込めませんでした。組み込み情報を表示しています。",
  "seo.client.title": "MCDownload クライアント（Beta: Client）",
  "seo.client.desc":
    "MCDownload の Windows / Android クライアント。Bedrock の導入、BDS サーバー、Java 版とローダーを一括管理。",

  // 杂项文件下载
  "misc.title": "その他のダウンロード",
  "misc.subtitle":
    "通常の一覧にないインストーラー。直リンクは本サイトで解決します。",
  "misc.fromMcappx": "mcappx.com より",
  "misc.yidongLink": "モバイルクラウドのリンク",
  "misc.sourceSite": "MCAppx ソース",
  "misc.minecraftFramework": "Minecraft フレームワーク",
  "misc.mcdp": "MCDP（Minecraft 補助インストーラー）",
  "misc.xboxGamingServices": "Xbox Gaming Services",
  "misc.microsoftStore": "Microsoft Store",
  "misc.xboxIdentityProvider": "Xbox Identity Provider",
  "misc.gdkPatch": "GDK パッチアプリ",
  "misc.appInstaller": "アプリインストーラー",
  "misc.arm": "Arm",
  "misc.x86": "x86",
  "misc.x64": "x64",
  "misc.x86x64": "x86/x64",
  "misc.winPhoneArm": "Windows Phone Mobile arm",
  "misc.winPhoneArm64": "Windows Phone Mobile arm64",

  "home.title": "Minecraft Bedrock Edition とランチャーのダウンロード",
  "home.subtitle":
    "全バージョンを閲覧して、直リンクを取得します（APK / Windows / ランチャー）。",
  "home.disclaimer": "非公式サイト。コミュニティ収集ソフトウェアのみ。",
  "home.browseVersions": "バージョンを見る",
  "home.browseWindows": "Windows版を見る",
  "home.viewDownloads": "ダウンロードを見る",
  "home.cardMcbe":
    "Minecraft Bedrock のモバイル版。メジャーバージョン単位で閲覧できます（1.x ~ 26.x）。",
  "home.cardWin":
    "Minecraft Bedrock の Windows 版（Appx / exe）、x64 / x86 / arm 対応。",
  "home.cardBds":
    "Minecraft Bedrock 専用サーバー（BDS）の Windows / Linux 公式パッケージを本サイトでミラー。",
  "home.cardFcl": "Fold Craft Launcher — Android 向け Minecraft ランチャー。",
  "home.cardLauncher": "サードパーティ製 Minecraft ランチャーのリンク集。",
  "home.cardNetease":
    "網易（NetEase）版 Minecraft 中国版。ダウンロードとアカウント管理は公式サイトで行ってください。",
  "home.cardRank": "モバイルクラウドの全外鏈シェア累計ダウンロード順位。毎日更新。",
  "home.cardMisc":
    "通常の一覧にないインストーラー：Minecraft フレームワーク、MCDP、Xbox コンポーネント、Microsoft Store など。",
  "home.visitWebsite": "公式サイトへ",
  "home.viewRank": "順位を見る",
  "home.learnMore": "詳しく見る",
  "home.cardLaunchers":
    "FCL / Axolotl / HMCL / PCL — 本站ミラーの GitHub Release またはソースサイト入口を一括掲載。",
  "home.browseLaunchers": "ランチャーを見る",

  // コミュニティランチャー目録ページ（/launcher）
  "launcher.title": "コミュニティランチャー",
  "launcher.subtitle":
    "コミュニティの Minecraft ランチャー：FCL / Axolotl は GitHub Release をすべてミラー（モバイルクラウド + GitHub）、HMCL / PCL はソースサイトへ。",
  "launcher.cardFcl":
    "Android 向け Minecraft ランチャー。GitHub Release をすべてミラー、アーキテクチャを選んで APK をダウンロード。",
  "launcher.cardAxolotl":
    "クロスプラットフォームの Minecraft ランチャー（Windows / macOS / Linux）。GitHub Release の全インストーラーをミラー。",
  "launcher.cardHmcl":
    "マルチバージョン・ミラー対応のオープンソース Minecraft ランチャー。ソースサイトへ。",
  "launcher.cardPcl":
    "Windows 向けサードパーティ製 Minecraft ランチャー。公式サイトと代替ダウンロードへ。",
  "launcher.viewList": "バージョンを見る",
  "launcher.visitSite": "ソースサイトへ",

  "common.count": "全 {n} バージョン",
  "common.arch": "アーキテクチャ",
  "common.search": "バージョンを検索...",
  "common.sortNewest": "最新順",
  "common.sortBeta": "ベータ版優先",
  "common.sortStable": "安定版優先",
  "common.loadingList": "バージョン一覧を読み込み中...",
  "common.loadFailed": "読み込みに失敗しました",
  "common.noResults": "結果が見つかりません",
  "common.noDownloads": "ダウンロードはありません",
  "common.beta": "ベータ版",
  "common.stable": "安定版",
  "common.changelog": "更新履歴",
  "common.versionIndex": "バージョン履歴",
  "common.updatedAt": "更新日時",
  "common.fileSize": "ファイルサイズ",
  "common.download": "ダウンロード",
  "notification.title": "お知らせ",
  "notification.label": `<div style='font-size:20px'>当サイトのデータソース：</div>
  1. MCBE APK: zhao_il <a href="bbk.endyun.ltd">BBK.endyun.ltd</a>（\`移動クラウドディスク経由を除き、その他はすべて上流由来）

  2. MCBE Windows: MCAPPX <a href="mcappx.com">MCAPPX.com</a>（\`移動クラウドディスク経由を除き、その他はすべて上流由来）

  3. FCL、Axolotl: Github Release リポジトリソース <a href="https://github.com/FCL-Team/FoldCraftLauncher/">FCL</a> / <a href="https://github.com/Axolotl-Launcher/Axolotl">Axolotl</a>（当サイトは gh-proxy.com を一层挟みモバイルクラウドへ搬送、すべて上流由来）

  4. PCL、HMCL、NetEase: いずれも直接ソースサイトへ誘導

  5. その他ファイル：現在はすべて<a href="mcappx.com/download">MCAPPX.com/download/</a> 由来`,
  "mcbe.title": "Minecraft Bedrock Edition (MCBE)",

  "mcpc.title": "Minecraft Bedrock Edition for Windows",
  "bds.title": "Minecraft Bedrock Dedicated Server (BDS)",

  "dialog.close": "閉じる",
  "dialog.fetching": "ダウンロードリンクを取得中...",
  "dialog.ready": "ダウンロードの準備ができました",
  "dialog.failed": "リンクの取得に失敗しました",
  "dialog.noOption": "この項目のダウンロードリンクはありません",
  "dialog.noArch": "このバージョンにこのアーキテクチャのリンクはありません",
  "dialog.copy": "コピー",
  "dialog.copied": "コピーしました",
  "dialog.open": "開く",

  "fcl.title": "Fold Craft Launcher (FCL)",
  "fcl.subtitle":
    "Android 向け Minecraft ランチャー。公式 GitHub Release の直リンクです。",
  "fcl.loading": "リリースを読み込み中...",
  "fcl.supportAuthor": "作者を支援 (GitHub)",
  "fcl.universal": "汎用版",
  "fcl.downloadAsset": "ダウンロード · {name}（{size}）",

  // Axolotl ページ
  "axolotl.title": "Axolotl Launcher",
  "axolotl.loading": "リリースを読み込み中...",

  "netease.title": "中国版（NetEase）",
  "netease.desc":
    "網易（NetEase）代理の Minecraft 中国版です。ダウンロードとアカウント管理は公式サイトで行ってください。当サイトはインストーラーを提供していません。",
  "netease.action": "mc.163.com へ",
  "hmcl.title": "HMCL",
  "hmcl.desc":
    "Hello Minecraft! Launcher — マルチバージョン・ミラー対応のオープンソース Minecraft ランチャー。",
  "hmcl.action": "hmcl.huangyuhui.net へ",
  "pcl.title": "PCL",
  "pcl.desc":
    "Plain Craft Launcher — Windows 向けサードパーティ製 Minecraft ランチャー。",
  "pcl.action": "https://meloong.com/pcl リポジトリへ",
  // PCL 专属告示
  "pcl.notice1020": "10/20 のSAVE",
  "pcl.notice1020Desc":
    "現在ここで使っている 2.13 をダウンロードできます。信用できない場合は、先に仮想マシン（例：VMware）で実行してください。",
  "pcl.noticeDisclaimer":
    "学習参考専用です。公式配布ではありません。商用利用や再配布はしないでください。",
  "pcl.linkYidong": "モバイルクラウドのリンク",
  "pcl.linkLocal": "本サイトで解決",
  "pcl.linkVm": "VMware",
  "pcl.noticeUpdate": "2.99 に更新したくない場合は、自動更新を無効にできます",
  "pcl.noticeUpdateDesc":
    "<PCL.exe のあるフォルダ>/PCL/Setup.ini の末尾に次の行を追加してください。すでに SystemSystemUpdate: で始まる項目がある場合は、コロン後の値を 3 に変更します。",

  "notfound.title": "ページが見つかりません",
  "notfound.desc": "お探しのページは存在しません。",
  "notfound.back": "ホームへ戻る",

  // 下载来源（后端 Download.type 返回英文代号，这里按 src.<代号> 映射）
  "src.mcappx-page": "MCAPPX ページ",
  "src.xbox": "Xbox Live リンク",
  "src.mcappx-jp": "日本ノード",
  "src.mcappx-us": "米国ノード",
  "src.pan123": "123Pan",
  "src.pan123-appx": "123Pan Appx",
  "src.pan123-exe": "123Pan Exe",
  "src.pan123-od365": "123Pan（旧OneDrive_365）",
  "src.onedrive": "OneDrive",
  "src.quark": "Quark ドライブ",
  "src.quark-od365": "Quark ドライブ（旧OneDrive_365）",
  "src.uc": "UC ドライブ",
  "src.mobile-cloud": "モバイルクラウド",
  "src.mobile-cloud-share": "モバイルクラウド-共有",
  "src.mobile-cloud-direct": "モバイルクラウド-直リンク",
  "src.no-oreui": "OreUI なし版",
  "src.github": "GitHub",
  "src.official": "Minecraft 公式ソース",

  // モバイルクラウド同期状況
  "sync.title": "モバイルクラウド同期状況",
  "sync.subtitle": "モバイルクラウドチャネルのバージョン同期カバー率。同期パイプラインが自動管理しています。",
  "sync.mcbe": "モバイル（MCBE）",
  "sync.win": "Windows 版",
  "sync.synced": "{n} / {total} バージョン同期済み",
  "sync.unsynced": "残り {n} 件（バージョン × アーキ）",
  "sync.allDone": "すべて同期済み",
  "sync.latest": "上游の最新",
  "sync.syncedLatest": "同期済みの最新",
  "sync.noSource": "上游にパッケージがない {n} バージョンは集計外",
  "sync.updatedAt": "ミラー更新日時",

  // ダウンロードランキング（/rank、GET /yidong/rank のデータ）
  "rank.title": "モバイルクラウド ダウンロードランキング",
  "rank.subtitle": "外鏈シェアの累計ダウンロード数で順位付け。毎日更新。",
  "rank.stats": "シェア {total} 件 · 累計 {dl} ダウンロード",
  "rank.traffic": "アウトバウンド流量 {bytes}",
  "rank.search": "ファイル名で検索...",
  "rank.colRank": "順位",
  "rank.colName": "ファイル",
  "rank.colDl": "DL数",
  "rank.colBrw": "閲覧数",
  "rank.colCreated": "作成日",
  "rank.empty": "ランキングはまだ生成されていません。しばらくしてから再度ご確認ください",
  "rank.loadMore": "もっと見る（{shown}/{total}）",
  "rank.allShown": "全 {total} 件を表示",

  // SEO（ルートごとの <title> / meta description、src/seo.ts 参照）
  "seo.home.title": "Minecraft Bedrock Edition とランチャーのダウンロード - MCDownload",
  "seo.home.desc":
    "MCDownload は Minecraft Bedrock（MCBE）APK、Windows 版、BDS サーバー、FCL / PCL / HMCL ランチャーのバージョン一覧と直リンクを提供します。",
  "seo.mcbe.title": "Minecraft Bedrock Edition (MCBE) APK ダウンロード - MCDownload",
  "seo.mcbe.desc":
    "Minecraft Bedrock モバイルの全バージョン（0.x～26.x）を一覧表示し、APK 直リンクと更新履歴を提供します。",
  "seo.mcpc.title": "Minecraft Bedrock Edition Windows 版ダウンロード - MCDownload",
  "seo.mcpc.desc":
    "Minecraft Bedrock Windows ビルド（Appx / exe）を x64 / x86 / arm の直リンクでダウンロード。",
  "seo.bds.title": "Minecraft BDS サーバーダウンロード - MCDownload",
  "seo.bds.desc":
    "Bedrock Dedicated Server の公式ビルドを Windows / Linux 向けにミラー配布しています。",
  "seo.fcl.title": "Fold Craft Launcher (FCL) ダウンロード - MCDownload",
  "seo.fcl.desc":
    "Fold Craft Launcher（FCL）の GitHub Release 全バージョンを直リンクで配布。汎用版と各アーキ対応。",
  "seo.axolotl.title": "Axolotl Launcher ダウンロード - MCDownload",
  "seo.axolotl.desc":
    "Axolotl Launcher の GitHub Release 全バージョンを直リンクで配布。Windows / macOS / Linux 全プラットフォーム（モバイルクラウド + GitHub）。",
  "seo.launcher.title": "コミュニティ Minecraft ランチャー - MCDownload",
  "seo.launcher.desc":
    "コミュニティの Minecraft ランチャー：FCL と Axolotl の GitHub Release 全バージョン直リンク（モバイルクラウド + GitHub）、HMCL / PCL ソースサイト入口。",
  "seo.netease.title": "網易版 Minecraft 中国版 - MCDownload",
  "seo.netease.desc":
    "網易（NetEase）運営の Minecraft 中国版の紹介と公式サイトへの入口。インストーラは本サイトでは提供していません。",
  "seo.hmcl.title": "HMCL ランチャー - MCDownload",
  "seo.hmcl.desc":
    "Hello Minecraft! Launcher — マルチバージョンとミラー対応のオープンソース Minecraft ランチャー。公式サイト入口。",
  "seo.pcl.title": "PCL ランチャーダウンロードと紹介 - MCDownload",
  "seo.pcl.desc":
    "Plain Craft Launcher（PCL）— Windows 向けサードパーティ Minecraft ランチャー。紹介・公式サイト・代替バージョン。",
  "seo.misc.title": "Minecraft その他ファイルのダウンロード - MCDownload",
  "seo.misc.desc":
    "Minecraft フレームワーク、MCDP、Xbox Gaming Services、Microsoft Store などのインストーラを直リンクで提供。",
  "seo.rank.title": "モバイルクラウド ダウンロードランキング - MCDownload",
  "seo.rank.desc":
    "モバイルクラウド通道の外鏈シェア累計ダウンロード Top 500。毎日更新。",
  "seo.notfound.title": "ページが見つかりません - MCDownload",
  "seo.notfound.desc": "お探しのページは存在しません。トップページに戻ってください。",

  // OreUI 無効化ダイアログ
  "drop.button": "OreUI なし版を作成",
  "drop.title": "OreUI なし版を作成",
  "drop.hint": "ブラウザーでライブラリを注入して再署名し、APK をダウンロードします",
  "drop.keyHint": "既定ではサイト共通の自己署名鍵を使う（上書きインストール可）。PEM も指定できます",
  "drop.keyPrivate": "秘密鍵 PEM（任意）",
  "drop.keyCert": "証明書 PEM（任意）",
  "drop.cancel": "キャンセル",
  "drop.close": "閉じる",
  "drop.logHint": "処理ログがここに表示されます",
  "drop.result": "作成した APK をダウンロード",
  "common.hash": "チェックサム",
  "common.hashAlgo": "SHA-256",
  "common.hashCopy": "コピー",
  "common.hashCopied": "コピーしました",
  "common.hashHint": "ダウンロード後にファイル全体のハッシュを照合し、一致すれば完全で改変されていないことを確認できます",
  "common.hashGuideTitle": "確認方法",
  "common.hashGuideWin": "Windows（PowerShell）: Get-FileHash .\\ファイル名 -Algorithm SHA256",
  "common.hashGuideUnix": "macOS / Linux: sha256sum ファイル名",
  "common.quickParse": "解析サイトでダウンロード",
  "common.quickParseHint": "lz.qaiu.top で直リンクに解析。複数ファイルの共有はページ内で選択できます",
  "common.parseBy": "解析提供: lz.qaiu.top",
  "common.tabDownload": "ダウンロード",
  "common.tabChecksum": "チェックサム",
  "common.tabParse": "解析サイト",
  "common.tabHash": "オリジナルハッシュ",
  "common.tabUpstream": "上流チャンネル",
  "common.tabSite": "サイトチャンネル",
  "common.siteBadge": "おすすめ・高速・ログイン不要",
  "common.hashEmpty": "ハッシュ情報がありません",
};
