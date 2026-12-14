#include <sys/stat.h>
#include <sys/mman.h> 
#include <atomic>
#include <filesystem>
#include <fstream>
#include <functional>
#include <nlohmann/json.hpp>
#include <optional>
#include <string>
#include <string_view>
#include <vector>
#include <unordered_map>
#include <set>
#include <algorithm>
#include <cctype>
#include <cstdio>
#include <cstdint>
#include <unistd.h>
#include <dirent.h>
#include <cstdarg>
#include <android/log.h>
#include <errno.h>
#include <dobby.h>
#include <signal.h>
#include <sys/wait.h>
#include <fcntl.h>
#include <sys/system_properties.h>
#include <ctime>
#include <csetjmp>
#include <cstring>
#include <dlfcn.h>
#include "mc_version.h"

namespace fs = std::filesystem;
using Json = nlohmann::ordered_json;

static std::string packageName;
static std::string getPackageName();
static std::string getConfigDir();
static std::string g_logFilePath;

// ★ 游戏版本 + 变体标识，崩溃处理里也要用（必须是稳定的 char[]，
//   信号处理器不能碰 std::string）
static char g_mcVersion[64] = {0};
static const char* kModVariant = "standalone (dobby, no preloader)";

// ------------------------------------------------------------
// 双通道日志（文件 + Logcat）
// ------------------------------------------------------------
static void WriteLog(const char* level, const char* format, ...) {
    va_list args;
    va_start(args, format);
    char buf[4096];
    vsnprintf(buf, sizeof(buf), format, args);
    va_end(args);
    
    // 1. 总是输出到 logcat
    int prio = (level[0] == 'E') ? ANDROID_LOG_ERROR : ANDROID_LOG_INFO;
    __android_log_print(prio, "ForceCloseOreUI", "[%s] %s", level, buf);
    
    // 2. 只有路径已确定时才写文件
    if (!g_logFilePath.empty()) {
        try {
            FILE* file = fopen(g_logFilePath.c_str(), "a");
            if (file) {
                fprintf(file, "[%s] %s\n", level, buf);
                fclose(file);
            }
        } catch (...) {}
    }
}

#define LOGI(...) WriteLog("INFO", __VA_ARGS__)
#define LOGE(...) WriteLog("ERROR", __VA_ARGS__)

// ------------------------------------------------------------
// 每次启动在 debug.log 顶部写入设备环境信息
// ------------------------------------------------------------
static void writeLogHeader() {
    if (g_logFilePath.empty()) return;

    char manufacturer[PROP_VALUE_MAX] = {};
    char model[PROP_VALUE_MAX]        = {};
    char android_ver[PROP_VALUE_MAX]  = {};
    char sdk_int[PROP_VALUE_MAX]      = {};
    char cpu_abi[PROP_VALUE_MAX]      = {};
    char build_fp[PROP_VALUE_MAX]     = {};
    char device_code[PROP_VALUE_MAX]  = {};

    __system_property_get("ro.product.manufacturer",  manufacturer);
    __system_property_get("ro.product.model",         model);
    __system_property_get("ro.build.version.release", android_ver);
    __system_property_get("ro.build.version.sdk",     sdk_int);
    __system_property_get("ro.product.cpu.abi",       cpu_abi);
    __system_property_get("ro.build.fingerprint",     build_fp);
    __system_property_get("ro.product.device",        device_code);

    // 内核版本
    char kernel_ver[256] = {};
    {
        FILE* kfp = fopen("/proc/version", "r");
        if (kfp) {
            if (fgets(kernel_ver, sizeof(kernel_ver), kfp)) {
                size_t len = strlen(kernel_ver);
                while (len > 0 && (kernel_ver[len-1] == '\n' || kernel_ver[len-1] == '\r'))
                    kernel_ver[--len] = '\0';
            }
            fclose(kfp);
        }
    }

    // 启动时间戳
    char timebuf[32] = {};
    {
        time_t now = time(nullptr);
        struct tm* tm_info = localtime(&now);
        if (tm_info) strftime(timebuf, sizeof(timebuf), "%Y-%m-%d %H:%M:%S", tm_info);
    }

    long page_size = sysconf(_SC_PAGESIZE);

    FILE* file = fopen(g_logFilePath.c_str(), "a");
    if (!file) return;
    fprintf(file,
        "\n======================================================\n"
        "[INFO] === SESSION START: %s ===\n"
        "[INFO] Variant      : %s\n"
        "[INFO] MC version   : %s\n"
        "[INFO] Manufacturer : %s\n"
        "[INFO] Model        : %s  (device: %s)\n"
        "[INFO] Android      : %s  (SDK %s)\n"
        "[INFO] CPU ABI      : %s  (page size: %ld bytes)\n"
        "[INFO] Fingerprint  : %s\n"
        "[INFO] Kernel       : %s\n"
        "[INFO] PID          : %d\n"
        "======================================================\n",
        timebuf[0]      ? timebuf      : "unknown",
        kModVariant,
        g_mcVersion[0]  ? g_mcVersion  : "unknown",
        manufacturer[0] ? manufacturer : "unknown",
        model[0]        ? model        : "unknown",
        device_code[0]  ? device_code  : "?",
        android_ver[0]  ? android_ver  : "unknown",
        sdk_int[0]      ? sdk_int      : "?",
        cpu_abi[0]      ? cpu_abi      : "unknown",
        page_size,
        build_fp[0]     ? build_fp     : "unknown",
        kernel_ver[0]   ? kernel_ver   : "unknown",
        getpid()
    );
    fclose(file);
}

// ------------------------------------------------------------
// Game classes
// ------------------------------------------------------------
class OreUIConfig {
public:
    void *mUnknown1;
    void *mUnknown2;
    std::function<bool()> mUnknown3;
    std::function<bool()> mUnknown4;
};

class OreUi {
public:
    std::unordered_map<std::string, OreUIConfig> mConfigs;
};

// ------------------------------------------------------------
// Signatures — 保持原始版本不变
// V1: 旧版本，多参数，OreUi 在第 1 个
// V10: 新版本，11 参数，OreUi 在第 10 个
// ------------------------------------------------------------

// ============================================================================
// 特征码表 —— 每条都经真实 libminecraftpe.so 实测，未命中的一律不保留。
// 实测样本: 1.20.10.01 / 1.21.0.03 / 1.21.90.3 / 1.21.132.1 / 1.26.0.2 / 1.26.62.1
// 实测方式: 纯字节扫描(scan.py)，命中后回溯函数头确认是否落在函数入口。
//
// ---- 已丢弃（附理由）----------------------------------------------------
// H3 "? ? ? D1 ? ? ? 91 ... E8 03 03 AA"
//   6 个样本全部零命中。注释标 1.21.120，但该版本实际由 H2 覆盖，
//   H3 找不到任何可用区间，属历史冗余。
// H5 "? ? ? D1 ? ? ? A9 ... FB 03 00 AA ? ? ? F9 F5 03 07 AA"
//   注释标 1.26.0~1.26.10，但 1.26.0.2 上未命中，反而在 1.21.132.1
//   命中 0x8C496D8 —— 标注与实测矛盾，区间不可信。
// H7 "? ? ? A9 ... FD 03 00 91 ? ? ? D1 ? ? ? D5 FB 03 00 AA F5 03 07 AA"
//   1.26.0.2 上与 H4 命中同一地址 0x8F7452C，与 H4 完全等价，保留只是重复。
//
// ---- 重要: 命中点是否在函数入口 -----------------------------------------
//   是: 1.20.10.01 / 1.21.0.03 / 1.21.90.3 / 1.26.62.1
//   否(前一条为 bl): 1.21.132.1 / 1.26.0.2
// 在函数中间下钩子会覆盖被调用指令或破坏栈帧，行为不可预期。
// 这两个版本上现有特征码的钩子很可能本身就有问题，不只是效果不好。
//
// ---- 1.20.10.01 的特殊情况 ----------------------------------------------
// H2 在该版本命中 0x56DBB0C 且是函数入口，但该函数引用的是 HBUI 运行时核心
// (/hbui/gameplay.html, core:routing:not-found, core:gui:resize-hack,
//  core:telemetry:firstContentfulPaint, JsException, ScreenLoadFailed)，
// 而不是 1.26 那种具体界面路由(/oreui-marketplace/search, /send-invites)。
// 即 1.20 已有 OreUI 运行时、界面仍是 JSON-UI，钩子目标与 1.26 不同，
// 不能简单复用。
//
// ★ 每条特征码的引入提交、是否实测、命中地址见 tools/SIGNATURE_PROVENANCE.md
// ============================================================================

static const std::vector<const char*> SIG_FALLBACK = {
    // 1.26.70 —— derive_sig 实测唯一命中 0x9360C78（函数入口，-O3 序言 11 条）
    //   tail "F4 03 02 AA F3 03 01 AA" = mov x20,x2 / mov x19,x1
    "FF 03 07 D1 ? 7B 16 A9 ? 6F 17 A9 ? 67 18 A9 ? 5F 19 A9 ? 57 1A A9 ? 4F 1B A9 FD 83 05 91 59 D0 3B D5 F4 03 02 AA F3 03 01 AA",
    // 1.26.62.1 / 1.26.60 —— 实测唯一命中，命中处为函数入口
    "? ? ? D1 ? ? ? A9 ? ? ? A9 ? ? ? A9 ? ? ? A9 ? ? ? A9 ? ? ? A9 ? ? ? 91 ? ? ? B9 ? ? ? D5 F9 03 03 2A",
    // H8 - 1.26.20 —— 兜底: 实测命中处不在函数入口，仅作最后尝试
    "? ? ? D1 ? ? ? A9 ? ? ? A9 ? ? ? A9 ? ? ? A9 ? ? ? A9 ? ? ? A9 ? ? ? 91 ? ? ? D5 FB 03 03 2A F8 03 02 2A",
    // H4 - 1.21.130 ~ 1.26.0 —— 1.26.0.2 实测命中 0x8F7452C，但不在函数入口
    "? ? ? A9 ? ? ? A9 ? ? ? A9 ? ? ? A9 ? ? ? A9 ? ? ? A9 FD 03 00 91 ? ? ? D1 ? ? ? D5 FB 03 00 AA F5 03 07 AA",
    // H2 - 1.21.90 ~ 1.21.120 —— 实测 1.20.10.01/1.21.0.03/1.21.90.3 命中且都在函数入口
    "? ? ? D1 ? ? ? A9 ? ? ? 91 ? ? ? A9 ? ? ? A9 ? ? ? A9 ? ? ? A9 ? ? ? A9 E8 03 03 AA",
    // 1.21.0.03 —— OreUI 首个出现版本，由 derive_sig.py 从路由串引用反推得出
    "? ? ? D1 ? ? ? A9 ? ? ? 91 ? ? ? A9 ? ? ? A9 ? ? ? A9 ? ? ? A9 ? ? ? A9 ? ? ? AA ? ? ? D5 ? ? ? F9 F4 03 04 AA E4 03 03 AA E3 03 02 AA E2 03 01 AA E1 03 00 AA",
};

// ============================================================================
// ★ 编译期烘焙特征码（推荐路径）
//   构建脚本 mcbeapk-update.mjs 在打包前用 drop-oreui-derive.mjs 对当前版本的
//   libminecraftpe.so 做离线推导，把唯一特征码 + detour 类型以 -D 宏注入。
//   运行时零扫描开销：命中即钩，不再有"进游戏等几十秒"的问题。
//
//   OREUI_ALLOW_RUNTIME_DERIVE 默认 0：运行时自动推导要遍历整个 .text/.rodata
//   （700MB 级 so → 几十秒到几分钟），只在没有烘焙签名、且明确想自愈时才开。
// ============================================================================
#ifndef OREUI_BAKED_SIGS
#define OREUI_BAKED_SIGS ""
#endif
#ifndef OREUI_BAKED_DETOUR
#define OREUI_BAKED_DETOUR ""
#endif
// ★ 编译期烘焙的**函数文件偏移**（相对 libminecraftpe.so 装载基址）。
//   比特征码扫描可靠：16 字节序言在同一 so 里通常不唯一（26.70 就有多个
//   "FD 7B BA A9 FC 6F 01 A9" 开头的函数），扫到错的那个会把 detour 挂到
//   无关函数上 —— 它照样会被调用，然后按 OreUi 布局去写内存 → 堆被踩坏，
//   表现就是进游戏各种奇怪错误（资源包加载失败之类）。
//   偏移由构建期离线推导得出，运行时只做一次 base+offset。
#ifndef OREUI_BAKED_OFFSET
#define OREUI_BAKED_OFFSET 0
#endif
#ifndef OREUI_ALLOW_RUNTIME_DERIVE
#define OREUI_ALLOW_RUNTIME_DERIVE 0
#endif
// ★ 诊断开关：跳过内置兜底签名表，强制走运行时推导。
//   内置签名只匹配"序言指令类别"，同一 so 里常有多个函数符合，
//   先命中的往往是错的那个（26.70 上就是），会挡住正确的推导路径。
#ifndef OREUI_NO_FALLBACK
#define OREUI_NO_FALLBACK 0
#endif
#ifndef OREUI_DUMP
#define OREUI_DUMP 0
#endif

static std::string g_loadedDetourType = "";
static std::vector<std::string> g_loadedSignatures;
// ★ 编译期烘焙的特征码条数。前 N 条是"已知正确"，直接挂钩，不做探针。
static size_t g_bakedSigCount = 0;
// ★ 新增：运行时获取真实页面大小（天玑9400+ = 16384）
static long g_pageSz = 0;
// ★ 新增：crash 日志路径缓存（必须是 char[]，不能是 std::string）
static char g_crashLogPath[512] = {0};

static std::vector<std::string>& loadSignatures() {
    // ★ 缓存一份就够：这个函数只在每次扫描前调用，
    //   读盘开销已经由 g_loadedSignatures 否空来避免。
    if (!g_loadedSignatures.empty()) return g_loadedSignatures;

    std::string sigPath = getConfigDir() + "signatures.json";

    try {
        if (access(sigPath.c_str(), F_OK) == 0) {
            std::ifstream input(sigPath);
            Json json = Json::parse(input, nullptr, false, true);
            if (!json.is_discarded() && json.contains("signatures") && json["signatures"].is_array()) {
                for (auto& s : json["signatures"]) {
                    if (s.is_string()) g_loadedSignatures.push_back(s.get<std::string>());
                }
                // 读取 detour 类型
                if (json.contains("detour") && json["detour"].is_string()) {
                    g_loadedDetourType = json["detour"].get<std::string>();
                }
                if (!g_loadedSignatures.empty()) {
                    LOGI("Loaded %zu signatures from %s (detour=%s)", 
                         g_loadedSignatures.size(), sigPath.c_str(), g_loadedDetourType.c_str());
                    return g_loadedSignatures;
                }
            }
        }
    } catch (...) {}

    // ★ 烘焙签名排在最前：一次全量扫描即可命中，走 trusted 路径。
    //   多条用 '|' 分隔（beta 上两个候选同分时，靠运行时 VANY 探针裁决）。
    if (OREUI_BAKED_SIGS[0] != '\0') {
        std::string all(OREUI_BAKED_SIGS);
        size_t pos = 0;
        while (pos <= all.size()) {
            const size_t bar = all.find('|', pos);
            std::string one = all.substr(pos, bar == std::string::npos ? std::string::npos : bar - pos);
            const size_t b = one.find_first_not_of(' ');
            const size_t e = one.find_last_not_of(' ');
            if (b != std::string::npos) {
                one = one.substr(b, e - b + 1);
                if (!one.empty()) g_loadedSignatures.push_back(one);
            }
            if (bar == std::string::npos) break;
            pos = bar + 1;
        }
        // ★ 默认必须是 V1：1.26.66+ 的 OreUi 配置函数把 OreUi& 放在 x0，
        //   而这条函数**每次启动只被调用一次**（路由表初始化时）。
        //   先用 VANY 探针会白白吃掉这一次调用，之后 V1 永远等不到 →
        //   界面保持 OreUI。烘焙的特征码本身就来自离线定位，直接认定 V1。
        g_loadedDetourType = OREUI_BAKED_DETOUR[0] != '\0' ? OREUI_BAKED_DETOUR : "V1";
        g_bakedSigCount = g_loadedSignatures.size();
        LOGI("Baked signatures (compile-time) = %zu, detour = %s",
             g_bakedSigCount, g_loadedDetourType.c_str());
    }
#if !OREUI_NO_FALLBACK
    LOGI("Using built-in fallback signatures.");
    for (auto s : SIG_FALLBACK) g_loadedSignatures.push_back(s);
#else
    LOGI("Built-in fallback signatures disabled (OREUI_NO_FALLBACK).");
#endif
    return g_loadedSignatures;
}





// ------------------------------------------------------------
// 自验证标志（Hook 回调写入，tryInstallHook 读取）
// ------------------------------------------------------------
// ★ 用"代号 + 结论"打包成单个原子量，代替原来的 volatile bool。
//   旧实现：applyConfig 成功过一次就置 true，而 tryInstallHook 下次尝试前
//   才清 false；只要某次 detour 在清除之后跑完，这个 true 就会被下一次尝试
//   当作"验证通过"，连后面的 V10 尝试也会立刻误判。
//   现在每次尝试换一代，detour 只认自己那一代，跨代写入一律丢弃。
enum class HookVerdict {
    Pending = 0, // 还没被调用过，真假未知
    Valid   = 1, // 被调用且 mConfigs 合理 —— 钩子确定对了
    Empty   = 2, // 被调用但 mConfigs 还空 —— 钩子位置对了，等下次调用
    Invalid = 3, // mConfigs 畸形（>2000）—— 钩错了，必须拆
    Held    = 4, // 没等到调用，但命中处是函数入口 —— 保留，不拆
};

// 暂停用于"本次尝试总预算"：特征码扫描每条都要等 10 秒验证，
// 不加预算的话全量扫描会超出外层的整体限时。
static int64_t monotonicMs() {
    struct timespec ts{};
    clock_gettime(CLOCK_MONOTONIC, &ts);
    return (int64_t)ts.tv_sec * 1000 + ts.tv_nsec / 1000000;
}

static int64_t g_scanDeadline = 0;

static inline bool scanOutOfTime() {
    return g_scanDeadline != 0 && monotonicMs() >= g_scanDeadline;
}

// 低 3 位是结论，高位是代号（结论有 5 个取值，2 位放不下）
static std::atomic<unsigned> g_hookState{0};

static inline unsigned hookStatePack(unsigned gen, HookVerdict v) {
    return (gen << 3) | static_cast<unsigned>(v);
}

// 开一次新尝试，返回这一代的编号
static inline unsigned beginHookAttempt() {
    const unsigned gen = (g_hookState.load(std::memory_order_acquire) >> 3) + 1;
    g_hookState.store(hookStatePack(gen, HookVerdict::Pending),
                      std::memory_order_release);
    return gen;
}

static inline unsigned currentHookGen() {
    return g_hookState.load(std::memory_order_acquire) >> 3;
}

// 结论的"严格程度"：一旦 Valid 就不再被降级。
// 这是为了让"orig 前 map 还空 → orig 后 map 已填充"这个序列能从
// Empty 升级为 Valid，同时避免后续调用把已确认的结果覆盖掉。
static inline int hookVerdictRank(HookVerdict v) {
    switch (v) {
        case HookVerdict::Valid:   return 4;
        case HookVerdict::Empty:   return 3;
        case HookVerdict::Invalid: return 2;
        // ★ Held 排在 Invalid 之下：先按"函数入口"保留，但如果真的被调用后
        //   mConfigs 畸形，仍要允许升级成 Invalid 把它拆掉。
        case HookVerdict::Held:    return 1;
        default:                   return 0;
    }
}

// 只有代号匹配且结论不降级时才写入，避免上一代迟到的 detour 污染本次结论
static inline void markHookVerdict(unsigned gen, HookVerdict v) {
    unsigned cur = g_hookState.load(std::memory_order_acquire);
    for (;;) {
        if ((cur >> 3) != gen) return;
        const HookVerdict after = static_cast<HookVerdict>(cur & 7u);
        if (hookVerdictRank(v) <= hookVerdictRank(after)) return;
        if (g_hookState.compare_exchange_weak(cur, hookStatePack(gen, v),
                                              std::memory_order_acq_rel,
                                              std::memory_order_acquire)) {
            return;
        }
    }
}

static inline HookVerdict hookAttemptVerdict() {
    return static_cast<HookVerdict>(g_hookState.load(std::memory_order_acquire) & 7u);
}


// ------------------------------------------------------------
// 智能模块定位
// ------------------------------------------------------------
struct ModuleInfo {
    uintptr_t base = 0;
    size_t size = 0;
    // ★ 每个独立的 r-x 段范围，避免段间 gap（guard page / rw- 等）被错误扫描
    std::vector<std::pair<uintptr_t, size_t>> segments;
};

static bool findMinecraftSegment(ModuleInfo& out) {
    // ★ 允许被反复调用（重试时会重新扫），每次从干净状态开始
    out.base = 0;
    out.size = 0;
    out.segments.clear();

    FILE* fp = fopen("/proc/self/maps", "r");
    if (!fp) return false;

    char line[1024];
    uintptr_t min_base = UINTPTR_MAX;
    uintptr_t max_end = 0;
    bool found_so = false;

    while (fgets(line, sizeof(line), fp)) {
        if (!strstr(line, "r-x")) continue;
        if (strstr(line, "libminecraftpe.so")) {
            uintptr_t start, end;
            if (sscanf(line, "%lx-%lx", &start, &end) == 2) {
                out.segments.push_back({start, end - start}); // ★ 记录每段独立范围
                if (start < min_base) min_base = start;
                if (end > max_end)   max_end  = end;
                found_so = true;
            }
        }
    }

    if (found_so) {
        out.base = min_base;
        out.size = max_end - min_base;
        LOGI("Engine segments found: %zu r-x range(s), total span %zu bytes",
             out.segments.size(), out.size);
        for (auto& [s, sz] : out.segments) {
            LOGI("  r-x: 0x%lx - 0x%lx (%zu bytes)", s, s + sz, sz);
        }
        fclose(fp);
        return true;
    }

    // 兜底：extractNativeLibs="false" 时 SO 映射为 base.apk
    rewind(fp);
    while (fgets(line, sizeof(line), fp)) {
        if (!strstr(line, "r-x")) continue;
        uintptr_t start, end;
        if (sscanf(line, "%lx-%lx", &start, &end) != 2) continue;
        if ((end - start) > 30 * 1024 * 1024) {
            out.base = start;
            out.size = end - start;
            out.segments.push_back({start, end - start}); // ★
            LOGI("Engine fallback: single r-x segment 0x%lx (%zu bytes)", start, end - start);
            fclose(fp);
            return true;
        }
    }

    fclose(fp);
    return false;
}

// ------------------------------------------------------------
// Memory scanning
// ------------------------------------------------------------
// ★ 逐段扫描：只扫 r-x 段本身，跳过段间 gap（guard page、rw- 等）
//   之前用 mod.base + [0, mod.size) 的单一大范围，会踩到 gap 里的无权限页
//   在 OPPO Android 13 等对 W^X 管控更严的设备上会触发 SIGSEGV SEGV_ACCERR
static uintptr_t ResolveSignature(const ModuleInfo& mod, const char* sig) {
    std::vector<int> pattern;
    const char* p = sig;
    while (*p) {
        if (*p == ' ') { p++; continue; }
        if (*p == '?') { pattern.push_back(-1); p++; if (*p == '?') p++; continue; }
        pattern.push_back(strtol(p, nullptr, 16));
        p += 2;
    }

    if (pattern.empty()) return 0;

    for (auto& [segBase, segSize] : mod.segments) {
        if (segSize < pattern.size()) continue;
        uint8_t* base = (uint8_t*)segBase;
        for (size_t i = 0; i <= segSize - pattern.size(); i += 4) {
            bool found = true;
            for (size_t j = 0; j < pattern.size(); j++) {
                if (pattern[j] != -1 && base[i + j] != (uint8_t)pattern[j]) {
                    found = false;
                    break;
                }
            }
            if (found) return (uintptr_t)(base + i);
        }
    }
    return 0;
}

// ------------------------------------------------------------
// 函数入口判定
// ------------------------------------------------------------
// ★ 为什么需要它：特征码命中不等于命中了函数入口。H4/H5/H7/H8 在
//   1.21.132.1 / 1.26.0.2 上实测就落在函数中间（前一条是 bl）。
//   在函数中间装钩子，detour 返回后会从半截继续执行，栈/寄存器状态
//   都是错的 —— 这是崩溃的一个来源，绝不能"为了等函数调用"而保留。
//
//   规则与 tools/derive_sig.py 的 is_terminator() 保持一致：
//   前一条指令是 ret / br / b，或命中处就在段首，才算函数入口。
static inline bool isArm64Terminator(uint32_t w) {
    if (w == 0xD65F03C0u) return true;              // ret
    if ((w & 0xFFFFFC1Fu) == 0xD65F0000u) return true; // ret xN / br xN / blr xN
    if ((w & 0xFC000000u) == 0x14000000u) return true; // b .+imm
    return false;
}

static bool isFunctionEntry(const ModuleInfo& mod, uintptr_t addr) {
    for (auto& [segBase, segSize] : mod.segments) {
        if (addr < segBase || addr >= segBase + segSize) continue;
        if ((addr - segBase) % 4 != 0) return false;

        // ★ 标准序言也算入口：stp x29,x30,[sp,#-imm]!
        //   1.26.70 的目标函数 0x8E18CC0 就是这种序言，它前一条是上一个
        //   函数结尾的 bl（不是 ret/br），只靠 terminator 规则会误判成"函数中间"。
        {
            uint32_t head = 0;
            memcpy(&head, (const void*)addr, sizeof(head));
            if ((head & 0xFFC07FFFu) == 0xA9807BFDu) return true;   // stp x29,x30,[sp,#-imm]!
            if ((head & 0xFF8003FFu) == 0xD10003FFu) {               // sub sp,sp,#imm
                uint32_t nxt = 0;
                memcpy(&nxt, (const void*)(addr + 4), sizeof(nxt));
                if ((nxt & 0xFFC07FFFu) == 0xA9807BFDu) return true; // sub sp + stp x29,x30
            }
        }

        // 段首：没有前一条指令可比，按入口处理
        if (addr == segBase) return true;
        uint32_t prev = 0;
        memcpy(&prev, (const void*)(addr - 4), sizeof(prev));
        return isArm64Terminator(prev);
    }
    return false; // 不在任何 r-x 段内，无法判断
}

// ------------------------------------------------------------
// 地址可读性探测
// ------------------------------------------------------------
// ★ 用途：Held 保留钩子后，函数可能在很久之后才被调用。若 detour 的
//   calling convention 猜错了（V1 在 x0 / V10 在 x9），那颗指针就是野指针，
//   直接读 mConfigs 会 SIGSEGV。这里在真正解引用之前先查 /proc/self/maps。
//   读不出 maps 时返回 true —— 宁可照旧执行，也不要无端拒绝正常路径。
static bool isAddrReadable(const void* p) {
    const uintptr_t a = reinterpret_cast<uintptr_t>(p);
    if (a < 4096) return false;

    FILE* fp = fopen("/proc/self/maps", "r");
    if (!fp) return true; // 无法判断，放行

    char line[1024];
    bool ok = false;
    while (fgets(line, sizeof(line), fp)) {
        uintptr_t start = 0, end = 0;
        if (sscanf(line, "%lx-%lx", &start, &end) != 2) continue;
        if (a >= start && a < end) {
            // 权限字段形如 "rw-p"：第 1 个字符必须是 r
            const char* sp = strchr(line, ' ');
            ok = (sp != nullptr && sp[1] == 'r');
            break;
        }
    }
    fclose(fp);
    return ok;
}

// ------------------------------------------------------------
// Hook function pointers
// ------------------------------------------------------------
typedef void (*OreUiInitFuncV1)(OreUi&, void*, void*, void*, void*, void*);
static OreUiInitFuncV1 orig_v1 = nullptr;

typedef void (*OreUiInitFuncV10)(void*, void*, void*, void*, void*, void*, void*, void*, void*, OreUi&, void*);
static OreUiInitFuncV10 orig_v10 = nullptr;

// ------------------------------------------------------------
// Configuration
// ------------------------------------------------------------
static std::string getPackageName() {
    std::ifstream cmdline("/proc/self/cmdline");
    std::string pkg;
    std::getline(cmdline, pkg, '\0');
    return pkg.empty() ? "com.mojang.minecraftpe" : pkg;
}

static std::string getConfigDir() {
    static std::string cached;  // 静态变量，只初始化一次
    if (!cached.empty()) return cached;  // 如果已经缓存了，直接返回
    
    // 下面才是第一次调用时执行的逻辑
    const std::string& pkg = packageName.empty() ? getPackageName() : packageName;
    
    // 候选路径（按优先级）
    std::vector<std::string> candidates = {
        "/storage/emulated/0/games/com.mojang/ForceCloseOreUI/",           // Android 10-
        "/storage/emulated/0/Android/data/" + pkg + "/mods/ForceCloseOreUI/", // Android 11+
    };
    
    for (const auto& base : candidates) {
        // 提取父目录路径
        size_t lastSlash = base.find_last_of('/', base.size() - 2);
        std::string parent1 = base.substr(0, lastSlash);
        lastSlash = parent1.find_last_of('/');
        std::string parent2 = parent1.substr(0, lastSlash);
        
        // 逐级创建
        mkdir(parent2.c_str(), 0755);
        mkdir(parent1.c_str(), 0755);
        mkdir(base.c_str(), 0755);
        
        // 验证是否可写（尝试创建测试文件）
        std::string testFile = base + ".test";
        FILE* fp = fopen(testFile.c_str(), "wb");
        if (fp) {
            fclose(fp);
            unlink(testFile.c_str());
            cached = base;
            g_logFilePath = base + "debug.log";  // ★ 设置日志路径
            writeLogHeader();                      // ★ 立刻写入设备信息头（排在所有日志之前）
            LOGI("Using config dir: %s", base.c_str());
            return cached;
        }
        
        LOGI("Path not writable: %s (errno=%d: %s)", base.c_str(), errno, strerror(errno));
    }
    
    // 所有外部路径都失败，用内部存储兜底
    std::string fallback = "/data/data/" + pkg + "/files/ForceCloseOreUI/";
    mkdir(("/data/data/" + pkg + "/files").c_str(), 0755);
    mkdir(fallback.c_str(), 0755);
    cached = fallback;
    g_logFilePath = fallback + "debug.log";  // ★ 设置日志路径
    writeLogHeader();                          // ★ 立刻写入设备信息头
    LOGE("All external paths failed! Using internal: %s", fallback.c_str());
    return cached;
}

// ★ MC 版本指纹（用 APK 安装路径里的 hash 段，每次更新安装都会变）
// ★ 用运行时的真实包名匹配，不要硬编码 com.mojang.minecraftpe-：
//   改过包名的启动器（LeviLauncher 派生版等）会匹配不到 → 返回空串 →
//   mc_id 判据静默失效，trusted 缓存永远不会被作废。
//   查不到包名段时退回用 base.apk / libminecraftpe.so 的整行路径，
//   至少让"路径变了"这件事能被检测到。
static std::string getMcVersionStr() {
    FILE* fp = fopen("/proc/self/maps", "r");
    if (!fp) return "";

    const std::string& pkg = packageName.empty() ? getPackageName() : packageName;
    const std::string needle = pkg + "-";

    char line[1024];
    std::string ver;
    std::string fallback;
    while (fgets(line, sizeof(line), fp)) {
        if (!strstr(line, "libminecraftpe.so") && !strstr(line, "base.apk")) continue;

        if (fallback.empty()) {
            // 记录第一个命中行的路径部分，作为兜底指纹
            char* slash = strchr(line, '/');
            if (slash) {
                char* nl = strchr(slash, '\n');
                if (nl) *nl = '\0';
                fallback = std::string(slash);
            }
        }

        if (!pkg.empty()) {
            char* start = strstr(line, needle.c_str());
            if (start) {
                // 从包名起点回退到路径分隔符，取 "包名-hash" 整段
                while (start > line && start[-1] != ' ' && start[-1] != '\t') --start;
                char* end = strchr(start, '/');
                if (end) { ver = std::string(start, end); break; }
            }
        }
    }
    fclose(fp);

    if (!ver.empty()) return ver;
    return fallback;
}

static std::string normPath(const fs::path& p) { return p.lexically_normal().generic_string(); }

static std::string trimAscii(std::string value) {
    auto is_space = [](unsigned char c) { return std::isspace(c) != 0; };
    value.erase(value.begin(), std::find_if_not(value.begin(), value.end(), is_space));
    value.erase(std::find_if_not(value.rbegin(), value.rend(), is_space).base(), value.end());
    return value;
}

static std::optional<bool> parseBoolString(std::string value) {
    value = trimAscii(std::move(value));
    std::transform(value.begin(), value.end(), value.begin(),
                   [](unsigned char c) { return static_cast<char>(std::tolower(c)); });
    if (value == "true" || value == "1" || value == "yes" || value == "on" || value == "enabled") return true;
    if (value == "false" || value == "0" || value == "no" || value == "off" || value == "disabled") return false;
    return std::nullopt;
}

static std::optional<bool> readBoolLike(const Json& value) {
    try {
        if (value.is_boolean())         return value.get<bool>();
        if (value.is_number_integer())  return value.get<long long>() != 0;
        if (value.is_number_unsigned()) return value.get<unsigned long long>() != 0;
        if (value.is_number_float())    return value.get<double>() != 0.0;
        if (value.is_string())          return parseBoolString(value.get<std::string>());
        if (value.is_object()) {
            for (std::string_view key : {"value", "enabled", "enable", "state", "default"}) {
                auto it = value.find(std::string(key));
                if (it != value.end()) { if (auto parsed = readBoolLike(*it)) return parsed; }
            }
            auto disabled = value.find("disabled");
            if (disabled != value.end()) { if (auto parsed = readBoolLike(*disabled)) return !*parsed; }
        }
    } catch (...) {}
    return std::nullopt;
}

static std::optional<bool> readNamedConfigValue(const Json& root, const std::string& name) {
    if (root.is_object()) {
        auto direct = root.find(name);
        if (direct != root.end()) { if (auto parsed = readBoolLike(*direct)) return parsed; }
        for (std::string_view key : {"configs", "settings", "toggles", "values", "oreui", "OreUI"}) {
            auto section = root.find(std::string(key));
            if (section != root.end() && section->is_object()) {
                auto nested = section->find(name);
                if (nested != section->end()) { if (auto parsed = readBoolLike(*nested)) return parsed; }
            }
        }
    }
    if (root.is_array()) {
        for (const Json& item : root) {
            if (!item.is_object()) continue;
            bool name_matched = false;
            for (std::string_view key : {"name", "key", "id"}) {
                auto name_node = item.find(std::string(key));
                if (name_node != item.end() && name_node->is_string() &&
                    name_node->get<std::string>() == name) { name_matched = true; break; }
            }
            if (name_matched) { if (auto parsed = readBoolLike(item)) return parsed; }
        }
    }
    return std::nullopt;
}

struct ConfigFiles { fs::path source; fs::path target; };

static ConfigFiles resolveConfigFiles() {
    std::string targetStr = getConfigDir() + "config.json";
    // 用 access() 代替 fs::exists()
    if (access(targetStr.c_str(), F_OK) == 0) {
        fs::path target(targetStr);
        return {target, target};
    }
    return {{}, fs::path(targetStr)};
}

struct ConfigDocument {
    Json raw = Json::object(); Json canonical = Json::object();
    fs::path source; fs::path target; bool dirty = false;
};

// ★ 配置文档缓存：detour 现在会对同一次调用跑两遍（orig 前 / orig 后），
//   缓存按 (路径, mtime, size) 判定有效，避免第二次重复读盘。
//   玩家改了 config.json 之后 mtime/size 会变，缓存自动失效。
struct ConfigCache {
    bool valid = false;
    std::string path;
    long long mtimeSec = 0;
    long long size = 0;
    Json raw = Json::object();
    Json canonical = Json::object();
};

static ConfigCache g_cfgCache;

static bool statStamp(const std::string& p, long long& sec, long long& sz) {
    struct stat st;
    if (stat(p.c_str(), &st) != 0) return false;
    // Android 的 struct stat 没有 st_mtim，秒级 mtime + 文件大小足以判断变化
    sec = (long long)st.st_mtime;
    sz  = (long long)st.st_size;
    return true;
}

// 读盘结果写进 cache；返回是否真的读了盘
static bool loadConfigIntoCache(const std::string& path, bool& parsedOk) {
    parsedOk = false;
    std::ifstream input(path, std::ios::binary);
    if (!input.is_open()) return false;

    Json parsed = Json::parse(input, nullptr, false, true);
    if (parsed.is_discarded()) return true;

    g_cfgCache.raw = parsed.is_object() ? parsed : Json::object();
    g_cfgCache.canonical = parsed.is_object() ? std::move(parsed) : Json::object();
    parsedOk = true;
    return true;
}

static ConfigDocument loadConfigDocument() {
    ConfigFiles files = resolveConfigFiles();
    ConfigDocument doc;
    doc.source = files.source;
    doc.target = files.target;
    doc.dirty = doc.source.empty() || (normPath(doc.source) != normPath(doc.target));
    
    if (doc.source.empty()) return doc;
    
    // 用 access() 检查
    if (access(doc.source.string().c_str(), F_OK) != 0) {
        doc.dirty = true;
        return doc;
    }

    const std::string srcPath = doc.source.string();
    long long sec = 0, sz = 0;
    const bool haveStamp = statStamp(srcPath, sec, sz);

    // ★ 缓存命中：路径、mtime、size 全一致就不重读
    if (haveStamp && g_cfgCache.valid && g_cfgCache.path == srcPath &&
        g_cfgCache.mtimeSec == sec && g_cfgCache.size == sz) {
        doc.raw = g_cfgCache.raw;
        doc.canonical = g_cfgCache.canonical;
        return doc;
    }

    try {
        bool parsedOk = false;
        const bool opened = loadConfigIntoCache(srcPath, parsedOk);
        if (!opened) {
            doc.dirty = true;
        } else if (!parsedOk) {
            doc.dirty = true;
        } else {
            doc.raw = g_cfgCache.raw;
            doc.canonical = g_cfgCache.canonical;
            if (haveStamp) {
                g_cfgCache.valid = true;
                g_cfgCache.path = srcPath;
                g_cfgCache.mtimeSec = sec;
                g_cfgCache.size = sz;
            }
        }
    } catch (...) { doc.dirty = true; }
    return doc;
}

static bool saveConfigDocument(const fs::path& path, const Json& config) {
    if (path.empty()) return false;
    
    std::string pathStr = path.string();
    std::string tmpStr = pathStr + ".tmp";
    
    // 用纯 C 的 fopen/fwrite（兼容所有 Android 版本）
    FILE* fp = fopen(tmpStr.c_str(), "wb");
    if (!fp) {
        LOGE("Failed to open tmp file: %s (errno=%d: %s)", 
             tmpStr.c_str(), errno, strerror(errno));
        return false;
    }
    
    std::string payload = config.dump(4);
    size_t written = fwrite(payload.data(), 1, payload.size(), fp);
    fputc('\n', fp);
    fclose(fp);
    
    if (written != payload.size()) {
        LOGE("Incomplete write: %zu/%zu bytes", written, payload.size());
        unlink(tmpStr.c_str());
        return false;
    }
    
    // ★ 新增：验证临时文件存在
struct stat st;
if (stat(tmpStr.c_str(), &st) != 0) {
    LOGE("Temp file doesn't exist after write: %s", tmpStr.c_str());
    return false;
}
    
    // rename 是原子操作，在所有 Android 版本上都可靠
    if (rename(tmpStr.c_str(), pathStr.c_str()) != 0) {
        LOGE("rename failed: %s -> %s (errno=%d: %s)",
             tmpStr.c_str(), pathStr.c_str(), errno, strerror(errno));
        unlink(tmpStr.c_str());
        return false;
    }
    
    // ★ 新增：验证最终文件存在且可读
    if (stat(pathStr.c_str(), &st) != 0) {
        LOGE("CRITICAL: File doesn't exist after rename: %s", pathStr.c_str());
        return false;
    }
    
    LOGI("Config saved successfully: %s (%ld bytes)", pathStr.c_str(), (long)st.st_size);
    // ★ 写盘后让配置缓存失效，否则同一帧内第二次 applyConfig 会用到旧内容
    g_cfgCache.valid = false;
    return true;
}

static void writeMatchedSignature(const std::string& sig, const std::string& detourType,
                                   bool forceOverwrite = false) {
    std::string sigPath = getConfigDir() + "signatures.json";
    struct stat st;
    // ★ forceOverwrite=true 时跳过"已存在"检查，用于 trusted sig 失效后的自动替换
    if (!forceOverwrite && stat(sigPath.c_str(), &st) == 0 && st.st_size > 0) return;

    Json sigJson;
    sigJson["signatures"] = Json::array();
    sigJson["signatures"].push_back(sig);
    sigJson["detour"] = detourType; // 存入 detour 类型
    sigJson["mc_id"]  = getMcVersionStr();
    saveConfigDocument(fs::path(sigPath), sigJson);
    LOGI("Matched signature saved to signatures.json with detour %s.", detourType.c_str());
}

// ------------------------------------------------------------
// ★ 严格的 OreUi 对象校验
//   旧判定只看 size ∈ (0, 2000]，1.26.70 上栈里的垃圾指针也能"通过"，
//   于是 V1/V10 用错参数位置却报 Empty，真正的 x1 从来没被试到。
//   这里改成：size 合理 + first_node 对齐可读 + 链长 == size + key 基本是 '/xxx' 路由。
//   自己的 maps 缓存，不依赖 OREUI_DUMP 的探针代码。
// ------------------------------------------------------------
namespace oreprobe {
struct Range { uintptr_t s, e; bool r; };
static std::vector<Range> g_ranges;
static bool g_init = false;

static void refresh() {
    g_ranges.clear();
    FILE* fp = fopen("/proc/self/maps", "r");
    if (!fp) return;
    char line[512];
    while (fgets(line, sizeof(line), fp)) {
        uintptr_t s = 0, e = 0;
        char perm[8] = {0};
        if (sscanf(line, "%lx-%lx %7s", &s, &e, perm) != 3) continue;
        g_ranges.push_back({s, e, perm[0] == 'r'});
    }
    fclose(fp);
    g_init = true;
}

static bool readable(uintptr_t a, size_t n = 1) {
    if (a < 4096) return false;
    if (!g_init) refresh();
    for (const auto& r : g_ranges)
        if (a >= r.s && a < r.e) return r.r && (a + n <= r.e);
    return false;
}

// ★ 引擎用 libc++，std::string 是 {cap|long_flag, size, data_ptr}（flag 在最低位）。
//   之前按 libstdc++ 的 {ptr,size,cap} 顺序读，long 串一律被当成 short，
//   于是 mConfigs 里 31 条路由名全部解析失败 —— 这才是"重启后又变 OreUI"的真因。
//   实机节点实测：+0x10=0x21(long) +0x18=25 +0x20→"/oreui-marketplace/search"。
static bool readStr(uintptr_t str, std::string& out) {
    out.clear();
    if (!readable(str, 24)) return false;
    const uint64_t w0 = *reinterpret_cast<const uint64_t*>(str);
    const uint64_t w1 = *reinterpret_cast<const uint64_t*>(str + 8);
    const uint64_t w2 = *reinterpret_cast<const uint64_t*>(str + 16);

    // libc++ long：cap 的最低位为 1，size 在 +0x08，数据指针在 +0x10
    if ((w0 & 1) && w1 >= 1 && w1 <= 256 && w2 > 0x1000 && (w2 & 1) == 0 && readable(w2, w1)) {
        const char* p = reinterpret_cast<const char*>(w2);
        const unsigned char c0 = static_cast<unsigned char>(p[0]);
        if (c0 >= 0x20 && c0 <= 0x7e) { out.assign(p, w1); return true; }
    }
    // libc++ short：最低位为 0，长度 = (首字节>>1)，数据内联在 +0x01
    //   ★ 必须先取低字节再右移，否则第 2 个字节的最低位会串进来
    if ((w0 & 1) == 0) {
        const size_t len = static_cast<size_t>((w0 & 0xff) >> 1);
        if (len >= 1 && len <= 22) {
            out.assign(reinterpret_cast<const char*>(str) + 1, len);
            return true;
        }
    }
    // libstdc++ 兜底：{ptr, size, cap}
    const uint64_t cap = w2;
    if (cap >> 63) {
        const uintptr_t d = static_cast<uintptr_t>(w0);
        const size_t len = static_cast<size_t>(w1);
        if (d && len >= 1 && len <= 256 && readable(d, len)) {
            out.assign(reinterpret_cast<const char*>(d), len);
            return true;
        }
    }
    return !out.empty();
}

// libc++ unordered_map<std::string, T> 布局：
//   +0x00 bucket_list / +0x08 size / +0x10 __first_node
// 节点：+0x00 next / +0x10 key(std::string)
static void hexDump(const char* tag, size_t off, const uint8_t* b, size_t len);  // fwd
static bool looksLikeMap(const void* base, size_t* outSize = nullptr, int* outWalked = nullptr) {
    const uintptr_t b = reinterpret_cast<uintptr_t>(base);
    if (!readable(b, 0x30)) return false;
    const size_t n = *reinterpret_cast<const size_t*>(b + 8);
    if (n == 0) { if (outSize) *outSize = 0; return false; }
    if (n > 2000) return false;

    uintptr_t node = *reinterpret_cast<const uintptr_t*>(b + 0x10);
    if (!node || (node & 7) || !readable(node, 0x18)) return false;

    int walked = 0, route = 0;
    std::string k1, k2, k3;
    while (node && walked <= (int)n) {
        if ((node & 7) || !readable(node, 0x18)) break;
        const uintptr_t next = *reinterpret_cast<const uintptr_t*>(node);
        std::string k;
        if (!readStr(node + 16, k)) break;
        if (!k.empty() && k[0] == '/') route += 1;
        if (walked == 0) k1 = k;
        else if (walked == 1) k2 = k;
        else if (walked == 2) k3 = k;
        walked += 1;
        node = next;
    }
    if (walked < 4 || route * 10 < walked * 9) {
        static int dbg = 30;
        if (dbg > 0) {
            dbg--;
            LOGI("[MAP] n=%zu walked=%d route=%d keys='%s' '%s' '%s'",
                 n, walked, route, k1.c_str(), k2.c_str(), k3.c_str());
            // 从各个偏移都试着当成 first_node 走一遍，看哪条链能走通
            static const size_t kOffs[] = {0x10, 0x18, 0x20, 0x08, 0x00, 0x28};
            for (size_t oi = 0; oi < sizeof(kOffs) / sizeof(kOffs[0]); oi++) {
                const uintptr_t fo = kOffs[oi];
                if (!readable(b + fo, 8)) continue;
                uintptr_t cur = *reinterpret_cast<const uintptr_t*>(b + fo);
                char line[400];
                int ln = snprintf(line, sizeof(line), "[TRY] +0x%02zX node=0x%lx:", fo, (unsigned long)cur);
                for (int step = 0; step < 5 && cur && ln > 0 && ln < (int)sizeof(line) - 48; step++) {
                    if ((cur & 7) || !readable(cur, 0x30)) { ln += snprintf(line + ln, sizeof(line) - ln, " <unreadable>"); break; }
                    std::string kk;
                    const bool okk = readStr(cur + 0x10, kk);
                    ln += snprintf(line + ln, sizeof(line) - ln, " %s", okk && !kk.empty() ? kk.c_str() : "<nokey>");
                    if ((!okk || kk.empty()) && step < 3) {
                        char tg[24];
                        snprintf(tg, sizeof(tg), "KEYB%02zX[%d]", fo, step);
                        hexDump(tg, 0, reinterpret_cast<const uint8_t*>(cur + 0x10), 0x18);
                    }
                    cur = *reinterpret_cast<const uintptr_t*>(cur);
                }
                LOGI("%s", line);
            }
        }
        return false;
    }

    if (outSize) *outSize = static_cast<size_t>(walked);
    if (outWalked) *outWalked = walked;
    return true;
}

// ---- 1.26.66+/1.26.70+ 的新布局：map 的 value 第一个字节是 bool（是否启用 OreUI）----
// 节点：+0x00 next / +0x08 hash / +0x10 key(std::string,24B) / +0x28 value
struct RouteVal {
    std::string key;
    uintptr_t    valAddr;   // value 首字节地址
    unsigned char cur;       // 当前 bool 值
};

// ---- 1.26.66+/1.26.70+：真正的配置表是一个 0x28 步长的 vector ----
//   OreUi+0x10 -> 指向 {begin,end}；每个元素 0x28 字节：
//     +0x00 std::string name（SSO）
//     +0x18 bool enabled（1=保留 OreUI，0=禁用）
//   OreUi+0x18 -> 条目数
struct VecRoute {
    std::string  key;
    uintptr_t    boolAddr;
    unsigned char cur;
};

static bool collectVectorRoutes(const void* oreUi, std::vector<VecRoute>& out) {
    out.clear();
    const uintptr_t b = reinterpret_cast<uintptr_t>(oreUi);
    if (!readable(b, 0x40)) return false;

    for (size_t off = 0; off <= 0x30; off += 8) {
        if (!readable(b + off, 8)) break;
        const uintptr_t vp = *reinterpret_cast<const uintptr_t*>(b + off);
        if (!vp || (vp & 7) || !readable(vp, 16)) continue;
        const uintptr_t beg = *reinterpret_cast<const uintptr_t*>(vp);
        const uintptr_t end = *reinterpret_cast<const uintptr_t*>(vp + 8);
        if (!beg || end <= beg || (end - beg) % 0x28) continue;
        const size_t cnt = (end - beg) / 0x28;
        if (cnt < 4 || cnt > 512) continue;

        std::string first;
        if (!readStr(beg, first)) continue;
        if (first.empty() || first[0] != '/') continue;

        for (size_t i = 0; i < cnt; i++) {
            const uintptr_t ent = beg + i * 0x28;
            if (!readable(ent, 0x20)) break;
            std::string k;
            if (!readStr(ent, k)) break;
            VecRoute vr;
            vr.key = k;
            vr.boolAddr = ent + 0x18;
            vr.cur = *reinterpret_cast<const unsigned char*>(ent + 0x18);
            out.push_back(vr);
        }
        if (out.size() < 4) { out.clear(); continue; }
        return true;
    }
    return false;
}

static void hexDump(const char* tag, size_t off, const uint8_t* b, size_t len);  // fwd

// ★ 26.70.3 实机布局（dump 实测）：配置表是内联在对象里的 {T* data; size_t count;}，
//   元素 0x28 步长。
// 实测 26.70.3 的条目 +0x00 不是 libc++ std::string（首字节 0xa0 是长串指针），
// 所以 readStr 一律失败。这里不猜结构，直接用"指针指向 '/xxx'"这个事实来认名字。
static bool readNameLoose(uintptr_t ent, std::string& out) {
    out.clear();
    if (!readable(ent, 0x28)) return false;
    const uintptr_t p0 = *reinterpret_cast<const uintptr_t*>(ent);
    const uintptr_t p8 = *reinterpret_cast<const uintptr_t*>(ent + 8);

    // 变体 A：{char* ptr; size_t len}  →  p0 是指针，p8 是长度
    if (p0 > 0x10000 && (p0 & 7) == 0 && p8 >= 2 && p8 <= 96 && readable(p0, p8)) {
        const char* s = reinterpret_cast<const char*>(p0);
        if (s[0] == '/' && memchr(s, 0, p8) == nullptr) { out.assign(s, p8); return true; }
    }
    // 变体 B：{size_t len; char* ptr}  →  p0 是长度，p8 是指针
    if (p0 >= 2 && p0 <= 96 && p8 > 0x10000 && (p8 & 7) == 0 && readable(p8, p0)) {
        const char* s = reinterpret_cast<const char*>(p8);
        if (s[0] == '/' && memchr(s, 0, p0) == nullptr) { out.assign(s, p0); return true; }
    }
    // 变体 C：内联 SSO，首字节就是 '/'
    const char* c = reinterpret_cast<const char*>(ent);
    if (c[0] == '/') {
        const void* z = memchr(c, 0, 0x18);
        if (z) {
            const size_t n = static_cast<const char*>(z) - c;
            if (n >= 2) { out.assign(c, n); return true; }
        }
    }
    return false;
}

// ------------------------------------------------------------
// 26.70.3 配置表实测结论
// ------------------------------------------------------------
// 表在 OreUi 对象里成对出现：{data, count}，count 在 data 前面或后面各见过一次。
// 条目步长实测不是 0x28（0x28 只是偶然命中一个名字），要按列扫。
// 条目里名字是指向 "/xxx" 的 char*，开关是一个取值只可能是 0/1 的字节。
// 所以不猜结构：逐字节找"整列都是 0/1"的那一列当开关位。
static bool readNamePtr(uintptr_t addr, std::string& out) {
    out.clear();
    if (!readable(addr, 8)) return false;
    const uintptr_t p = *reinterpret_cast<const uintptr_t*>(addr);
    if (p < 0x10000 || (p & 1)) return false;
    char buf[80];
    for (size_t i = 0; i < sizeof(buf); i++) {
        if (!readable(p + i, 1)) return false;
        const char c = reinterpret_cast<const char*>(p)[i];
        if (c == 0) {
            if (i < 2) return false;
            buf[i] = 0;
            if (buf[0] != '/') return false;
            out.assign(buf, i);
            return true;
        }
        if (c < 0x20 || c > 0x7e) return false;
        buf[i] = c;
    }
    return false;   // 80 字符以上不是路由名
}

static bool g_tableDumped = false;

static void dumpTableOnce(const char* tag, uintptr_t data, size_t cnt) {
    if (g_tableDumped) return;
    g_tableDumped = true;
    char t[48];
    for (size_t i = 0; i < 3 && i < cnt; i++) {
        snprintf(t, sizeof(t), "%s_E28[%zu]", tag, i);
        hexDump(t, 0, reinterpret_cast<const uint8_t*>(data + i * 0x28), 0x28);
        snprintf(t, sizeof(t), "%s_E18[%zu]", tag, i);
        hexDump(t, 0, reinterpret_cast<const uint8_t*>(data + i * 0x18), 0x18);
    }
    for (size_t i = 0; i < 2 && i < cnt; i++) {
        for (int k = 0; k < 5; k++) {
            std::string nm;
            if (readNamePtr(data + i * 0x28 + k * 8, nm))
                LOGI("[QN] e%zu q%d = '%s'", i, k, nm.c_str());
        }
    }
}

static bool collectSpanRoutes(const void* oreUi, std::vector<VecRoute>& out) {
    out.clear();
    const uintptr_t b = reinterpret_cast<uintptr_t>(oreUi);
    if (!readable(b, 0x40)) return false;
    static const size_t kStrides[] = {0x18, 0x28, 0x20, 0x30, 0x38, 0x10};
    static const size_t kNameOffs[] = {0, 8, 0x10};

    static int dbgLeft = 0;

    for (size_t off = 0; off < 0x300; off += 8) {
        if (!readable(b + off + 0x10, 8)) break;
        for (int order = 0; order < 2; order++) {
            const uintptr_t w0 = *reinterpret_cast<const uintptr_t*>(b + off);
            const uintptr_t w1 = *reinterpret_cast<const uintptr_t*>(b + off + 8);
            const uintptr_t data = order ? w1 : w0;
            const uintptr_t cnt  = order ? w0 : w1;
            if (!data || data < 0x1000 || (data & 3)) continue;
            if (cnt < 4 || cnt > 400) continue;

            for (size_t si = 0; si < sizeof(kStrides) / sizeof(kStrides[0]); si++) {
                const size_t stride = kStrides[si];
                if (!readable(data, cnt * stride)) continue;

                for (size_t no = 0; no < sizeof(kNameOffs) / sizeof(kNameOffs[0]); no++) {
                    const size_t nameOff = kNameOffs[no];
                    if (nameOff + 8 > stride) continue;
                    if (no == 0 && stride == 0x28 && off <= 0x10) {
                        // 一次性把表头和前 64 个字打出来，用来确认条目真实结构
                        static int rawLeft = 1;
                        if (rawLeft > 0) {
                            rawLeft--;
                            char t[40];
                            for (size_t k = 0; k < 8; k++) {
                                snprintf(t, sizeof(t), "RAWB%02zX[%zu]", off, k);
                                hexDump(t, k * 0x40, reinterpret_cast<const uint8_t*>(data + k * 0x40), 0x40);
                            }
                            for (size_t k = 0; k < 56; k++) {
                                const uintptr_t q = *reinterpret_cast<const uintptr_t*>(data + k * 8);
                                std::string nm;
                                const bool okq = readNamePtr(data + k * 8, nm);
                                char sl[96] = {0};
                                if (!nm.empty()) snprintf(sl, sizeof(sl), " strlen=%zu %s", nm.size(), nm.c_str());
                                LOGI("[QW] %02zu = 0x%lx%s", k, (unsigned long)q, sl);
                            }
                            LOGI("[OBJQ] obj=0x%lx", (unsigned long)b);
                            for (size_t k = 0; k < 0x20; k++) {
                                const uintptr_t q = *reinterpret_cast<const uintptr_t*>(b + k * 8);
                                LOGI("[OBJQ] +%02zx = 0x%lx", k * 8, (unsigned long)q);
                            }
                        }
                    }

                    std::vector<std::string> names(cnt);
                    std::vector<uintptr_t> ents(cnt);
                    size_t good = 0;
                    for (size_t i = 0; i < cnt; i++) {
                        const uintptr_t ent = data + i * stride;
                        ents[i] = ent;
                        if (readNamePtr(ent + nameOff, names[i]) && names[i].size() <= 64) good++;
                        else names[i].clear();
                    }

                    if (dbgLeft > 0 && off <= 0x20) {
                        dbgLeft--;
                        char buf[256];
                        int n = snprintf(buf, sizeof(buf), "[CAND] +0x%02zX o=%d stride=0x%zX no=0x%zX cnt=%zu good=%zu:",
                                         off, order, stride, nameOff, static_cast<size_t>(cnt), good);
                        for (size_t i = 0; i < cnt && i < 4 && n > 0 && n < (int)sizeof(buf) - 40; i++)
                            n += snprintf(buf + n, sizeof(buf) - n, " %s", names[i].empty() ? "?" : names[i].c_str());
                        LOGI("%s", buf);
                    }

                    if (good < 4 || good * 2 < cnt) continue;

                    // 找开关列：整列取值都 <=1，且真的有若干个 1
                    size_t bo = SIZE_MAX;
                    int bestOnes = 0;
                    for (size_t c = 0; c < stride; c++) {
                        if (c >= nameOff && c < nameOff + 8) continue;   // 名字指针的字节不算
                        bool allLe1 = true;
                        int ones = 0;
                        for (size_t i = 0; i < cnt && allLe1; i++) {
                            const unsigned char v = *reinterpret_cast<const unsigned char*>(ents[i] + c);
                            if (v > 1) allLe1 = false;
                            else if (v == 1) ones++;
                        }
                        if (allLe1 && ones > bestOnes) { bestOnes = ones; bo = c; }
                    }
                    if (bo == SIZE_MAX || bestOnes < 4) continue;

                    if (cnt >= 20 && off <= 0x30) dumpTableOnce("TBL", data, cnt);

                    std::vector<VecRoute> tmp;
                    for (size_t i = 0; i < cnt; i++) {
                        VecRoute vr;
                        vr.key = names[i];
                        vr.boolAddr = ents[i] + bo;
                        vr.cur = *reinterpret_cast<const unsigned char*>(ents[i] + bo);
                        tmp.push_back(vr);
                    }
                    LOGI("[loose] table obj+0x%zX o=%d data=0x%lx stride=0x%zX cnt=%zu good=%zu nameOff=0x%zX boolOff=0x%zX ones=%d first='%s'",
                         off, order, (unsigned long)data, stride, static_cast<size_t>(cnt),
                         good, nameOff, bo, bestOnes, names.empty() || names[0].empty() ? "?" : names[0].c_str());
                    out.swap(tmp);
                    return true;
                }
            }
        }
    }
    return false;
}

// 诊断：把候选偏移上的 size / first_node / 前几个 key 打出来
static void debugMapCandidates(const void* oreUi, const char* tag) {
    const uintptr_t b = reinterpret_cast<uintptr_t>(oreUi);
    for (size_t off = 0; off < 0x60; off += 8) {
        if (!readable(b + off, 0x20)) break;
        const size_t n = *reinterpret_cast<const size_t*>(b + off + 8);
        const uintptr_t node = *reinterpret_cast<const uintptr_t*>(b + off + 0x10);
        char buf[512];
        int nlen = snprintf(buf, sizeof(buf), "[MAPDBG] %s off=0x%02zx size=%zu first=0x%lx keys:",
                            tag, off, n, (unsigned long)node);
        uintptr_t cur = node;
        int walked = 0;
        while (cur && walked < 6 && nlen > 0 && nlen < (int)sizeof(buf) - 40) {
            if ((cur & 7) || !readable(cur, 0x30)) { nlen += snprintf(buf + nlen, sizeof(buf) - nlen, "<bad>"); break; }
            std::string k;
            if (!readStr(cur + 0x10, k)) { nlen += snprintf(buf + nlen, sizeof(buf) - nlen, "<nokey>"); break; }
            const unsigned char v = *reinterpret_cast<const unsigned char*>(cur + 0x28);
            nlen += snprintf(buf + nlen, sizeof(buf) - nlen, "%s=%u|", k.c_str(), v);
            cur = *reinterpret_cast<const uintptr_t*>(cur);
            walked++;
        }
        LOGI("%s", buf);
    }
}

// 在 OreUi 对象里找出 mConfigs 的实际偏移（不同版本位置不同）。
// 1.26.70 实测：mConfigs 既不在偏移 0，也不是简单的几个固定偏移，
// 所以改成"整段扫 + 一层指针跟随"。
static bool findRouteMapAt(uintptr_t base, uintptr_t* outMap, size_t* outSize, int* outWalked) {
    size_t n = 0; int walked = 0;
    if (!looksLikeMap(reinterpret_cast<const void*>(base), &n, &walked)) return false;
    if (n == 0) return false;
    if (outMap) *outMap = base;
    if (outSize) *outSize = n;
    if (outWalked) *outWalked = walked;
    return true;
}

static bool findRouteMap(const void* oreUi, uintptr_t* outMap, size_t* outSize, int* outWalked) {
    const uintptr_t b = reinterpret_cast<uintptr_t>(oreUi);
    if (!readable(b, 0x40)) return false;

    // 1) 直接在对象里逐偏移找
    for (size_t off = 0; off < 0x400; off += 8) {
        if (!readable(b + off, 0x20)) break;
        if (findRouteMapAt(b + off, outMap, outSize, outWalked)) return true;
    }

    // 2) 对象里的一层指针（服务管理器之类）里再找
    for (size_t off = 0; off < 0x200; off += 8) {
        if (!readable(b + off, 8)) break;
        const uintptr_t p = *reinterpret_cast<const uintptr_t*>(b + off);
        if (!p || (p & 7) || !readable(p, 0x40)) continue;
        if (findRouteMapAt(p, outMap, outSize, outWalked)) return true;
        for (size_t sub = 0; sub < 0x200; sub += 8) {
            if (!readable(p + sub, 0x20)) break;
            if (findRouteMapAt(p + sub, outMap, outSize, outWalked)) return true;
        }
    }
    return false;
}

// 遍历 map，收集每个路由的 value 地址 + 当前 bool
static bool collectRouteValues(uintptr_t mapAddr, std::vector<RouteVal>& out) {
    out.clear();
    if (!readable(mapAddr, 0x20)) return false;
    uintptr_t node = *reinterpret_cast<const uintptr_t*>(mapAddr + 0x10);
    int walked = 0;
    while (node && walked < 400) {
        if ((node & 7) || !readable(node, 0x30)) break;
        const uintptr_t next = *reinterpret_cast<const uintptr_t*>(node);
        std::string k;
        if (!readStr(node + 0x10, k)) break;
        RouteVal rv;
        rv.key = k;
        rv.valAddr = node + 0x28;
        rv.cur = *reinterpret_cast<const unsigned char*>(node + 0x28);
        out.push_back(rv);
        walked++;
        node = next;
    }
    return walked > 0;
}

// 所有 value 首字节都是 0/1 → 新布局（bool 开关）；否则是老布局（函数指针）
static bool isBoolLayout(const std::vector<RouteVal>& vals) {
    if (vals.empty()) return false;
    for (const auto& v : vals)
        if (v.cur > 1) return false;
    return true;
}

// ------------------------------------------------------------
// ★★ 真正的机制（上游 ForceCloseOreUI 逆向 + CloseOreUI 独立实现一致）
//   OreUIConfig = { void*, void*, std::function<bool()>, std::function<bool()> }
//   那两个判定器就是该界面的开关：
//        true  → 这个界面走 OreUI
//        false → 回退经典 JSON-UI
//   游戏对每个判定器只求值一次并把结果缓存，所以必须在
//   "注册函数返回之后" 立刻改写（写 bool 完全无效，已验证 3 次）。
//   NDK libc++ 下 sizeof(std::function<bool()>) = 0x30（实测）。
// ------------------------------------------------------------
#if !defined(OREUI_PRED_SIZE)
#define OREUI_PRED_SIZE 0x30
#endif
#if !defined(OREUI_LEGACY_BOOL_WRITE)
#define OREUI_LEGACY_BOOL_WRITE 0     // 写 bool 已验证 3 次无效，默认关闭
#endif

static std::function<bool()> g_falsePred = []() { return false; };
static std::function<bool()> g_truePred = []() { return true; };   // 保留 OreUI（仅在需要还原时使用）

// 地址是否落在游戏本体（libminecraftpe.so）里
static bool isGamePtr(uintptr_t a) {
    if (a < 0x1000) return false;
    Dl_info info;
    if (dladdr(reinterpret_cast<void*>(a), &info) == 0) return false;
    if (!info.dli_fname) return false;
    return strstr(info.dli_fname, "libminecraftpe") != nullptr;
}

// 这个地址上是不是一个 std::function<bool()> 对象
static bool looksLikeStdfn(uintptr_t p) {
    if (!readable(p, OREUI_PRED_SIZE)) return false;
    const uintptr_t q0 = *reinterpret_cast<const uintptr_t*>(p);
    if (q0 == 0) return false;                       // 空对象不是我们要找的
    if (q0 == p + 8) {                               // SSO：函子内联在 +0x08
        const uintptr_t vt = *reinterpret_cast<const uintptr_t*>(p + 8);
        return isGamePtr(vt);
    }
    if ((q0 & 7) == 0 && readable(q0, 8)) {          // 堆函子：+0 是 vptr
        const uintptr_t vt = *reinterpret_cast<const uintptr_t*>(q0);
        return isGamePtr(vt);
    }
    return false;
}

// 把条目里的两个判定器整体替换成固定返回 false 的函数对象。
// ★ 实测（1.26.70.3）：node 里 key 在 +0x10，value 在 +0x28，
//   于是两个 std::function 分别在 +0x38 / +0x68。
//   从 0x28 起扫会把 value 的第一个指针误判成 function（上一版就是这样
//   把判定器写坏成 bad_function_call 的），所以按优先级从 0x38 开始。
static const size_t kPredCand[] = {0x38, 0x40, 0x30, 0x48, 0x50, 0x58};

static int patchPredicatesAt(uintptr_t base, size_t from, size_t to, bool disable) {
    (void)from; (void)to;
    auto& target = disable ? g_falsePred : g_truePred;
    const uintptr_t ourFn = *reinterpret_cast<const uintptr_t*>(&target);
    for (size_t i = 0; i < sizeof(kPredCand) / sizeof(kPredCand[0]); i++) {
        const size_t cand = kPredCand[i];
        const uintptr_t p1 = base + cand;
        const uintptr_t p2 = p1 + OREUI_PRED_SIZE;
        if (!readable(p1, OREUI_PRED_SIZE)) continue;
        if (!readable(p2, OREUI_PRED_SIZE)) continue;
        // 已经是我们的固定判定器 → 视为成功（重复调用不再写）
        if (*reinterpret_cast<const uintptr_t*>(p1) == ourFn &&
            *reinterpret_cast<const uintptr_t*>(p2) == ourFn) {
            return static_cast<int>(cand);
        }
        if (!looksLikeStdfn(p1) || !looksLikeStdfn(p2)) continue;
        // 保留 OreUI：不碰原判定器，只确认位置
        if (!disable) return static_cast<int>(cand);

        unsigned char bak1[OREUI_PRED_SIZE], bak2[OREUI_PRED_SIZE];
        memcpy(bak1, reinterpret_cast<const void*>(p1), OREUI_PRED_SIZE);
        memcpy(bak2, reinterpret_cast<const void*>(p2), OREUI_PRED_SIZE);
        memcpy(reinterpret_cast<void*>(p1), &target, OREUI_PRED_SIZE);
        memcpy(reinterpret_cast<void*>(p2), &target, OREUI_PRED_SIZE);
        // 回读校验：两份都必须指向我们的静态函子对象
        if (*reinterpret_cast<const uintptr_t*>(p1) != ourFn ||
            *reinterpret_cast<const uintptr_t*>(p2) != ourFn) {
            memcpy(reinterpret_cast<void*>(p1), bak1, OREUI_PRED_SIZE);
            memcpy(reinterpret_cast<void*>(p2), bak2, OREUI_PRED_SIZE);
            return -1;
        }
        return static_cast<int>(cand);
    }
    return -1;
}

static int patchEntryPredicates(uintptr_t node, bool disable) {
    const int r = patchPredicatesAt(node, 0x38, 0x58, disable);
    if (r < 0) {
        static int dbg = 3;                 // 只在前 3 条失败时 dump，避免刷屏
        if (dbg > 0) {
            dbg--;
            char mask[64];
            int n = 0;
            for (size_t i = 0; i < sizeof(kPredCand) / sizeof(kPredCand[0]) && n < 56; i++)
                n += snprintf(mask + n, sizeof(mask) - n, "%zx:%d%d ",
                              kPredCand[i],
                              looksLikeStdfn(node + kPredCand[i]) ? 1 : 0,
                              looksLikeStdfn(node + kPredCand[i] + OREUI_PRED_SIZE) ? 1 : 0);
            LOGI("[PRED] node=0x%lx %s", (unsigned long)node, mask);
            hexDump("NODE", 0, reinterpret_cast<const uint8_t*>(node), 0x50);
            if (dbg == 2) {                 // 只在第一条上做扩展诊断
                hexDump("NODE2", 0x50, reinterpret_cast<const uint8_t*>(node + 0x50), 0x50);
                for (size_t q = 0x28; q < 0x80; q += 8) {
                    const uintptr_t p = *reinterpret_cast<const uintptr_t*>(node + q);
                    if (p < 0x1000 || (p & 7) || !readable(p, 0x20)) continue;
                    char tag[24];
                    snprintf(tag, sizeof(tag), "PTR%02zx", q);
                    hexDump(tag, 0, reinterpret_cast<const uint8_t*>(p), 0x20);
                }
            }
        }
    }
    return r;
}

// 仅判断"这个地址能不能读"，不读 size（未构造/半构造对象用）
static bool objectReadable(const void* base) {
    return readable(reinterpret_cast<uintptr_t>(base), 0x30);
}
static size_t sizeHint(const void* base) {
    const uintptr_t b = reinterpret_cast<uintptr_t>(base);
    if (!readable(b, 0x18)) return 0;
    return *reinterpret_cast<const size_t*>(b + 8);
}

static void hexDump(const char* tag, size_t off, const uint8_t* b, size_t len) {
    char line[256];
    int n = snprintf(line, sizeof(line), "%s +%03zx:", tag, off);
    for (size_t k = 0; k < len && n > 0 && n < (int)sizeof(line) - 4; k++)
        n += snprintf(line + n, sizeof(line) - n, " %02x", b[k]);
    LOGI("%s", line);
}

// ★ 一次性把 OreUi 对象本体 + 前 0x200 内每个可读指针的目标各 0x40 字节 dump 出来。
//   目的：离线推导 mConfigs 的真实偏移/步长，不再靠猜。
static void dumpObjectDeep(const void* p, const char* label) {
    static bool done = false;
    if (done) return;
    done = true;
    const uintptr_t b = reinterpret_cast<uintptr_t>(p);
    if (!readable(b, 0x20)) { LOGE("[DUMP] unreadable oreui %p", (void*)p); return; }
    LOGI("[DUMP] %s obj=0x%lx", label, (unsigned long)b);
    for (size_t off = 0; off < 0x200; off += 32) {
        if (!readable(b + off, 32)) break;
        hexDump("OBJ", off, reinterpret_cast<const uint8_t*>(b + off), 32);
    }
    int dumped = 0;
    for (size_t off = 0; off < 0x200 && dumped < 24; off += 8) {
        if (!readable(b + off, 8)) break;
        const uintptr_t q = *reinterpret_cast<const uintptr_t*>(b + off);
        if (!q || (q & 7) || q < 0x1000 || !readable(q, 0x20)) continue;
        char tag[32];
        snprintf(tag, sizeof(tag), "P@%03zx", off);
        hexDump(tag, 0, reinterpret_cast<const uint8_t*>(q), 0x40);
        dumped++;
    }
    LOGI("[DUMP] pointers dumped = %d", dumped);
}
} // namespace oreprobe

// ------------------------------------------------------------
// applyConfig（带 Sanity Check）
// ------------------------------------------------------------
// ★ 返回 false 表示"没有可用的配置表"（mConfigs 为空），调用方据此重试。
//   注意：mConfigs 为空**不能**算钩错了函数——真正的 OreUi 函数被调用时
//   map 有可能还没填充。原来的实现直接 return 不置 g_hookValid，导致正确
//   的钩子被 DobbyDestroy 拆掉，然后 50 轮全白跑。
static void kickApplyWorker(OreUi& ore_ui);   // fwd: 后台补应用线程

static bool applyConfig(OreUi& ore_ui, const char* label, unsigned gen, bool probe = false) {
    // ★ 只在"还没被确认命中"时才做指针可读性检查。
    //   正常情况下 detour 的 calling convention 由特征码实测确定，不会走错；
    //   但 Held 会保留一条"尚未被调用过"的钩子，如果真实函数用的是另一种
    //   约定（V1 在 x0 / V10 在 x9），晚调用时这里就是个野指针。
    //   直接解引用会是 SIGSEGV，所以先探一下再读 mConfigs。
    //   一旦结论升到 Valid 就说明这个指针本来就能读，无需再查（也避免每次
    //   调用都去开一遍 /proc/self/maps）。
    // probe=true：只判断"这个指针像不像 OreUi"，不改配置、不改判定。
    // 供 VANY 变体逐个试参数位置使用（试错不能留下 Invalid 污染判定）。
    // probe=true：只判断"这个指针是不是真的 OreUi"，不改配置、不改判定。
    if (probe) {
        return oreprobe::looksLikeMap(&ore_ui);
    }

    // ★ 只要 detour 被真调用一次，就把对象指针交给后台线程持续补应用：
    //   首次调用时 mConfigs 常常还是空的（引擎稍后才填），靠这一次调用
    //   会永久错过窗口期——尤其重启后 UI 立刻渲染成 OreUI。
    kickApplyWorker(ore_ui);

    if (!oreprobe::objectReadable(&ore_ui)) {
        LOGE("[%s] unreadable OreUi ref (%p); wrong detour convention?",
             label, (void*)&ore_ui);
        markHookVerdict(gen, HookVerdict::Invalid);
        return false;
    }

    // ★ 参考包实测：mConfigs 就是 libc++ unordered_map<string,bool>，
    //   first_node 在 +0x10，节点 +0x00 next / +0x10 key / +0x28 bool。
    //   readStr 修正成 libc++ 布局后这条路才是主路径；span 扫描只作兜底。
    std::vector<oreprobe::VecRoute> vecRoutes;
    size_t map_size = 0;
    int walked = 0;
    uintptr_t map_addr = 0;
    bool vecLayout = false;

    if (!oreprobe::findRouteMap(&ore_ui, &map_addr, &map_size, &walked)) {
        vecLayout = oreprobe::collectSpanRoutes(&ore_ui, vecRoutes);
        if (!vecLayout) {
            const size_t hint = oreprobe::sizeHint(&ore_ui);
            if (hint == 0) {
                LOGI("[%s] mConfigs empty (size 0) - not filled yet.", label);
                markHookVerdict(gen, HookVerdict::Empty);
            } else {
                LOGE("[%s] not an OreUi hash map (size lookalike = %zu) - wrong arg.", label, hint);
                markHookVerdict(gen, HookVerdict::Invalid);
            }
            return false;
        }
        map_size = vecRoutes.size();
        walked = static_cast<int>(vecRoutes.size());
    }

    // ★ 1.26.66+/1.26.70+：配置是 0x28 步长的表（名字 + bool 开关）。
    //   老版本：unordered_map<string, OreUIConfig>，禁用要改函数指针。

    std::vector<oreprobe::RouteVal> routeVals;
    if (!vecLayout) oreprobe::collectRouteValues(map_addr, routeVals);
    const bool boolLayout = vecLayout || oreprobe::isBoolLayout(routeVals);

    markHookVerdict(gen, HookVerdict::Valid);
    LOGI("[%s] Config applied. mConfigs size = %zu (walked %d) map=0x%lx layout=%s",
         label, map_size, walked, (unsigned long)map_addr,
         vecLayout ? "vector" : (boolLayout ? "bool" : "func"));

#if OREUI_DUMP
    {
        static bool objDumped = false;
        if (!objDumped) {
            objDumped = true;
            oreprobe::hexDump("OREOBJ", 0x00, reinterpret_cast<const uint8_t*>(&ore_ui), 0x50);
            oreprobe::hexDump("OREOBJ", 0x50, reinterpret_cast<const uint8_t*>(&ore_ui) + 0x50, 0x50);
            if (map_addr)
                oreprobe::hexDump("MAPHDR", 0x00, reinterpret_cast<const uint8_t*>(map_addr), 0x40);
            // 我们自己的 std::function 布局（用于和游戏的对比）
            oreprobe::hexDump("OURFN", 0x00,
                              reinterpret_cast<const uint8_t*>(&oreprobe::g_falsePred), 0x30);
            // 第一条目的判定器函子 vtable 槽（相对模块基址）
            if (!vecRoutes.empty() || !routeVals.empty()) {
                const uintptr_t node = vecLayout
                    ? (vecRoutes[0].boolAddr >= 0x18 ? vecRoutes[0].boolAddr - 0x18 : vecRoutes[0].boolAddr)
                    : (routeVals[0].valAddr >= 0x28 ? routeVals[0].valAddr - 0x28 : routeVals[0].valAddr);
                const uintptr_t A = *reinterpret_cast<const uintptr_t*>(node + 0x40);
                Dl_info di;
                const int ok = dladdr(reinterpret_cast<void*>(A), &di);
                const uintptr_t base = ok ? reinterpret_cast<uintptr_t>(di.dli_fbase) : 0;
                LOGI("[DIAG] dladdr=%d fname=%s base=0x%lx A=0x%lx A-base=0x%lx",
                     ok, ok && di.dli_fname ? di.dli_fname : "?", (unsigned long)base,
                     (unsigned long)A, (unsigned long)(A - base));
                if (base && A > base && A - base < 0x20000000) {
                    for (int i = 0; i < 8; i++) {
                        const uintptr_t s = *reinterpret_cast<const uintptr_t*>(A + i * 8);
                        LOGI("[DIAG] vt[%d] = 0x%lx (off 0x%lx)", i, (unsigned long)s,
                             (unsigned long)(s > base ? s - base : 0));
                    }
                }
            }
        }
    }
#endif

#if OREUI_DUMP
    // 打印前 3 条缓存项的原始字节，用来核对 OreUIConfig 的真实布局
    // （是否为 {ptr, ptr, function, function} 共 0x30 字节）。
    {
        int dbg = 0;
        for (auto& kv : ore_ui.mConfigs) {
            if (dbg >= 3) break;
            char tag[96];
            snprintf(tag, sizeof(tag), "ent[%s]", kv.first.c_str());
            const uint8_t* p = reinterpret_cast<const uint8_t*>(&kv.second);
            for (size_t i = 0; i < 0x30; i += 16) oreprobe::hexDump(tag, i, p + i, 16);
            dbg += 1;
        }
    }
#endif

    ConfigDocument doc = loadConfigDocument();
    if (!doc.canonical.is_object()) { doc.canonical = Json::object(); }

    // ★ 扁平分段解析
    enum Section { NONE, MODE, SAFE };
    Section current = NONE;
    bool mode_enabled = false;
    std::unordered_map<std::string, bool> mode_entries;
    std::unordered_map<std::string, bool> safe_entries;

    for (auto& [key, value] : doc.canonical.items()) {
        if (key == "mode") {
            if (auto parsed = readBoolLike(value)) mode_enabled = *parsed;
            current = MODE;
            continue;
        }
        if (key == "safe_mode") {
            current = SAFE;
            continue;
        }
        // 普通条目，归当前区域
        if (auto parsed = readBoolLike(value)) {
            if (current == MODE)       mode_entries[key] = *parsed;
            else if (current == SAFE)  safe_entries[key] = *parsed;
        }
    }

    // ★ safe_mode 条目永远生效，不需要全局开关
    LOGI("[%s] mode=%s", label, mode_enabled ? "ON" : "OFF");

    bool dirty = false;

    // 迭代来源：新布局用我们自己遍历出来的表，老布局用 C++ 容器
    std::vector<std::string> names;
    if (vecLayout) {
        for (const auto& rv : vecRoutes) names.push_back(rv.key);
    } else if (boolLayout) {
        for (const auto& rv : routeVals) names.push_back(rv.key);
    } else {
        for (const auto& kv : ore_ui.mConfigs) names.push_back(kv.first);
    }

    for (const std::string& name : names) {
        LOGI("[%s] -> %s", label, name.c_str());

        bool value = false;

        // 优先级：mode 条目（且 mode=true） > safe_mode 条目（永远生效）
        if (mode_enabled && mode_entries.count(name)) {
            value = mode_entries[name];
        } else if (safe_entries.count(name)) {
            value = safe_entries[name];  // ★ safe_mode 条目不受全局开关影响
        }

        // ★ 回写：确保 config.json 里每个 OreUI 条目都存在
        if (!doc.canonical.contains(name)) {
            // 新条目，根据所在区域决定写到哪里
            doc.canonical[name] = value;
            dirty = true;
        }

        // ★ 主路径：改写该条目的两个 std::function<bool()> 判定器
        int predOff = -1;
        if (vecLayout) {
            for (const auto& rv : vecRoutes) {
                if (rv.key != name) continue;
                const uintptr_t ent = rv.boolAddr >= 0x18 ? rv.boolAddr - 0x18 : rv.boolAddr;
                predOff = oreprobe::patchPredicatesAt(ent, 0x18, 0x58, !value);
                break;
            }
        } else if (boolLayout) {
            for (const auto& rv : routeVals) {
                if (rv.key != name) continue;
                predOff = oreprobe::patchEntryPredicates(rv.valAddr >= 0x28 ? rv.valAddr - 0x28 : rv.valAddr, !value);
                break;
            }
        } else {
            auto it = ore_ui.mConfigs.find(name);
            if (it != ore_ui.mConfigs.end() && !value) {
                it->second.mUnknown3 = []() { return false; };
                it->second.mUnknown4 = []() { return false; };
                predOff = 0;
            }
        }

        if (predOff >= 0) {
            LOGI("[%s]   -> %s (pred+0x%x): %s", label,
                 value ? "Kept OreUI" : "Disabled", predOff, name.c_str());
        } else {
            LOGI("[%s]   -> PRED NOT FOUND: %s", label, name.c_str());
        }

#if OREUI_LEGACY_BOOL_WRITE
        if (vecLayout) {
            const unsigned char target = value ? 1 : 0;
            for (const auto& rv : vecRoutes) {
                if (rv.key != name) continue;
                unsigned char* pv = reinterpret_cast<unsigned char*>(rv.boolAddr);
                if (*pv != target) *pv = target;
                break;
            }
        } else if (boolLayout) {
            const unsigned char target = value ? 1 : 0;
            for (const auto& rv : routeVals) {
                if (rv.key != name) continue;
                unsigned char* pv = reinterpret_cast<unsigned char*>(rv.valAddr);
                if (*pv != target) *pv = target;
                break;
            }
        }
#endif
    }

// 确保 mode 和 safe_mode 标记存在
if (!doc.canonical.contains("mode")) { doc.canonical["mode"] = true; dirty = true; }
if (!doc.canonical.contains("safe_mode")) { doc.canonical["safe_mode"] = false; dirty = true; }

if (dirty) {
    // 手动拼 flat-sectioned JSON，完美还原主人的格式
    std::string out = "{\n";

    // ── mode 行 ──────────────────────────────────
    out += "  \"mode\": ";
    out += mode_enabled ? "true" : "false";

    // mode 区段条目（不是纯 safe 条目的都写在这里）
    for (const std::string& name : names) {
        bool inSafeOnly = safe_entries.count(name) && !mode_entries.count(name);
        if (inSafeOnly) continue;
        bool val = mode_entries.count(name) ? mode_entries.at(name) : false;
        out += ",\n    \"" + name + "\": ";
        out += val ? "true" : "false";
    }

    // ── safe_mode 行 ─────────────────────────────
    out += ",\n  \"safe_mode\": false";

    // safe 区段条目（允许和 mode 区重复，如 /play）
    for (const std::string& name : names) {
        if (!safe_entries.count(name)) continue;
        bool val = safe_entries.at(name);
        out += ",\n    \"" + name + "\": ";
        out += val ? "true" : "false";
    }

    out += "\n}\n";

    // 复用现有 atomic write 逻辑
    std::string pathStr = doc.target.string();
    std::string tmpStr  = pathStr + ".tmp";
    FILE* fp = fopen(tmpStr.c_str(), "wb");
    if (fp) {
        fwrite(out.data(), 1, out.size(), fp);
        fclose(fp);
        if (rename(tmpStr.c_str(), pathStr.c_str()) == 0) {
            LOGI("[%s] Config saved (sectioned format, %zu bytes).", label, out.size());
            // 这里不走 saveConfigDocument，所以需要自己失效缓存
            g_cfgCache.valid = false;
        } else {
            LOGE("[%s] rename failed: %s", label, strerror(errno));
        }
    } else {
        LOGE("[%s] fopen tmp failed: %s", label, strerror(errno));
    }
}

    return true;
}


static void ensureConfigExists() {
    std::string configPath  = getConfigDir() + "config.json";
    std::string sigPath     = getConfigDir() + "signatures.json";
    std::string readmePath  = getConfigDir() + "readme.txt";
    struct stat st;

    // --- config.json（最小结构，条目录由 applyConfig 补全） ---
    if (stat(configPath.c_str(), &st) != 0 || st.st_size == 0) {
        Json defaults = Json::object();
        defaults["mode"] = true;
        defaults["safe_mode"] = false;  // ★ 只是一个分段标记，不是全局开关
        saveConfigDocument(fs::path(configPath), defaults);
        LOGI("config.json created (entries will be filled on first hook).");
    }

    // --- readme.txt ---
    if (stat(readmePath.c_str(), &st) != 0) {
        FILE* fp = fopen(readmePath.c_str(), "w");
        if (fp) {
            fprintf(fp,
                "=== ForceCloseOreUI 配置文件说明 ===\n\n"
                "【 config.json 】\n"
                "  分段式结构，按\"区域标记行\"分割：\n\n"
                "  \"mode\": true          ← 正常模式区域开关\n"
                "    /play: true          ← 游戏界面：保留 OreUI\n"
                "    /settings: false     ← 设置界面：关闭 OreUI（用旧版UI）\n\n"
                "  \"safe_mode\": false    ← 强制模式区域标记（不是全局开关！）\n"
                "    /achievement: false  ← 成就界面：强制关闭 OreUI\n\n"
                "  ★ mode 和 safe_mode 都只是分段标记，不控制其他条目\n"
                "  ★ safe_mode 下的条目一定会生效（强制模式）\n"
                "  ★ mode 下的条目：mode 为 true 时生效\n"
                "  ★ 两个区域都没有的条目：默认关闭 OreUI\n"
                "  ★ 同一个条目同时出现在两个区域：mode 优先\n\n"
                "【 signatures.json 】\n"
                "  ARM64 内存特征码，新版 Minecraft 需要加新特征码时在这里添加\n"
                "  SO 内置了兜底签名，删掉此文件会自动重新生成\n"
            );
            fclose(fp);
        }
        LOGI("readme.txt created.");
    }
}

// ------------------------------------------------------------
// 后台补应用线程
// ------------------------------------------------------------
// 首次 detour 调用时 mConfigs 往往还是空的；配置在 orig 之后才填。
// 一旦错过，本次启动就会一直渲染 OreUI（重启后尤其明显）。
// 做法：记住 OreUi 对象指针，后台每 50ms 试一次，成功即退出。
// 实测：同一个函数会用不同的 x0 被调用（有时是真 OreUi，有时是别的对象），
// 所以不能只记一个指针，要记一批候选，由后台线程逐个试。
static OreUi* g_hints[8] = {nullptr, nullptr, nullptr, nullptr, nullptr, nullptr, nullptr, nullptr};
static pthread_mutex_t g_applyWkMu = PTHREAD_MUTEX_INITIALIZER;
static bool g_applyWkStarted = false;
static volatile int g_applyWkDone = 0;
static volatile int g_hintDropped = 0;

static void addHint(void* p) {
    if (!p) return;
    pthread_mutex_lock(&g_applyWkMu);
    for (int i = 0; i < 8; i++) {
        if (g_hints[i] == reinterpret_cast<OreUi*>(p)) { pthread_mutex_unlock(&g_applyWkMu); return; }
    }
    for (int i = 0; i < 8; i++) {
        if (!g_hints[i]) { g_hints[i] = reinterpret_cast<OreUi*>(p); pthread_mutex_unlock(&g_applyWkMu); return; }
    }
    g_hints[g_hintDropped] = reinterpret_cast<OreUi*>(p);   // 满了就轮换
    g_hintDropped = (g_hintDropped + 1) & 7;
    pthread_mutex_unlock(&g_applyWkMu);
}

// 只写 bool、不碰判定/不写盘/不打逐条日志的轻量版本
// 参考包实测：它并不是改 bool，而是把路由从表里摘掉（erase）。
// 这里用等效但更安全的做法：把 SSO（层内短串）的首字符改掉，
// 算出来的 hash 就对不上，查表查不到该路由 → 引擎回退经典 UI。
// 只动层内短串，不碰可能在 rodata 里的长串。
[[maybe_unused]] static bool hideRouteKey(uintptr_t valAddr) {
    const uintptr_t node = valAddr - 0x28;
    const uintptr_t key = node + 0x10;
    const uint64_t cap = *reinterpret_cast<const uint64_t*>(key);
    if (cap & 1) return false;
    unsigned char* p = reinterpret_cast<unsigned char*>(key) + 1;
    if (*p != '/') return false;
    *p = '#';
    return true;
}

static bool applyQuiet(OreUi& ore_ui) {
    if (!oreprobe::objectReadable(&ore_ui)) return false;
    std::vector<oreprobe::VecRoute> vecRoutes;
    std::vector<oreprobe::RouteVal> routeVals;
    bool vecLayout = false;
    size_t map_size = 0;
    {
        size_t map_size2 = 0;
        int walked = 0;
        uintptr_t map_addr = 0;
        if (oreprobe::findRouteMap(&ore_ui, &map_addr, &map_size2, &walked) && map_size2 > 0) {
            map_size = map_size2;
            vecLayout = oreprobe::collectVectorRoutes(&ore_ui, vecRoutes);
            if (!vecLayout) {
                oreprobe::collectRouteValues(map_addr, routeVals);
                if (routeVals.empty()) return false;
            }
        } else {
            vecLayout = oreprobe::collectSpanRoutes(&ore_ui, vecRoutes);
            if (!vecLayout || vecRoutes.empty()) return false;
            map_size = vecRoutes.size();
        }
    }

    ConfigDocument doc = loadConfigDocument();
    bool mode_enabled = false;
    std::unordered_map<std::string, bool> mode_entries, safe_entries;
    enum Section { NONE, MODE, SAFE };
    Section current = NONE;
    for (auto& [key, value] : doc.canonical.items()) {
        if (key == "mode") { if (auto p = readBoolLike(value)) mode_enabled = *p; current = MODE; continue; }
        if (key == "safe_mode") { current = SAFE; continue; }
        if (auto p = readBoolLike(value)) {
            if (current == MODE) mode_entries[key] = *p;
            else if (current == SAFE) safe_entries[key] = *p;
        }
    }

    // 与 config.json 语义一致：mode 条目（mode=true 时生效）> safe_mode 条目（永远生效）> 默认关闭
    auto wantValue = [&](const std::string& n) {
        bool v = false;
        if (safe_entries.count(n)) v = safe_entries[n];
        if (mode_enabled && mode_entries.count(n)) v = mode_entries[n];
        return v;
    };

    int changed = 0;
    int kept = 0;
    int notFound = 0;
    std::string missNames;
    if (vecLayout) {
        for (const auto& rv : vecRoutes) {
            const uintptr_t ent = rv.boolAddr >= 0x18 ? rv.boolAddr - 0x18 : rv.boolAddr;
            const bool disable = !wantValue(rv.key);
            const int off = oreprobe::patchPredicatesAt(ent, 0x18, 0x58, disable);
            if (off < 0) { notFound++; if (missNames.size() < 200 && missNames.find(rv.key) == std::string::npos) missNames += rv.key + " "; }
            else if (disable) changed++;
            else kept++;
        }
    } else {
        for (const auto& rv : routeVals) {
            const uintptr_t node = rv.valAddr >= 0x28 ? rv.valAddr - 0x28 : rv.valAddr;
            const bool disable = !wantValue(rv.key);
            const int off = oreprobe::patchEntryPredicates(node, disable);
            if (off < 0) { notFound++; if (missNames.size() < 200 && missNames.find(rv.key) == std::string::npos) missNames += rv.key + " "; }
            else if (disable) changed++;
            else kept++;
        }
    }
    static int lastChanged = -1, lastMiss = -1;
    if (changed != lastChanged || notFound != lastMiss) {
        lastChanged = changed; lastMiss = notFound;
        LOGI("[worker] re-applied (size=%zu, disabled=%d, kept=%d, miss=%d, layout=%s)",
             map_size, changed, kept, notFound, vecLayout ? "vector" : "bool");
        if (notFound) LOGI("[worker] miss: %s", missNames.c_str());
    }
    return true;
}

static void* OreUiApplyWorker(void*) {
    int appliedAt = -1;
    for (int i = 0; i < 2400; ++i) {          // 2400 * 50ms = 120s
        bool anyOk = false;
        for (int h = 0; h < 8; h++) {
            OreUi* p = g_hints[h];
            if (!p) continue;
            bool ok = false;
            try { ok = applyQuiet(*p); } catch (...) { ok = false; }
            if (ok) {
                anyOk = true;
                if (appliedAt < 0) {
                    appliedAt = i;
                    LOGI("[worker] config applied at try %d (hint #%d)", i, h);
                }
            }
        }
        if (anyOk && appliedAt >= 0) g_applyWkDone = 1;
        usleep(anyOk ? 300000 : 50000);       // 成功后就低频维持，避免被引擎重写回去
    }
    if (appliedAt < 0) LOGE("[worker] gave up after 120s");
    return nullptr;
}

static void kickApplyWorker(OreUi& ore_ui) {
    if (!oreprobe::objectReadable(&ore_ui)) return;
    addHint(&ore_ui);
    pthread_mutex_lock(&g_applyWkMu);
    const bool start = !g_applyWkStarted;
    if (start) g_applyWkStarted = true;
    pthread_mutex_unlock(&g_applyWkMu);
    if (!start) return;
    pthread_t t;
    if (pthread_create(&t, nullptr, OreUiApplyWorker, nullptr) == 0) {
        pthread_detach(t);
        LOGI("[worker] started");
    }
}

// ------------------------------------------------------------
// Hook callbacks
// ------------------------------------------------------------
// ★ 顺序很关键：先 applyConfig（把回调设成 false），再调 orig
//   让原函数以"OreUI 禁用"状态运行，避免 orig 内部走到创建
//   BootstrapConfig 线程的分支（否则在 trusted 模式下会在 ~173s 崩溃）
// ★ 但 orig 也可能重建/重填 mConfigs，把刚写进去的回调覆盖掉，
//   所以 orig 之后再补一次（配置文档按 mtime/size 缓存，第二次不重复读盘）。
static void detour_v1(OreUi& a1, void* a2, void* a3, void* a4, void* a5, void* a6) {
    const unsigned gen = currentHookGen();
    try { applyConfig(a1, "V1", gen); } catch (...) { LOGE("[V1] exception in applyConfig"); }
    orig_v1(a1, a2, a3, a4, a5, a6);
    try { applyConfig(a1, "V1/reapply", gen); } catch (...) { LOGE("[V1] exception in reapply"); }
}

static void detour_v10(void* a1, void* a2, void* a3, void* a4, void* a5,
                       void* a6, void* a7, void* a8, void* a9, OreUi& a10, void* a11) {
    const unsigned gen = currentHookGen();
    try { applyConfig(a10, "V10", gen); } catch (...) { LOGE("[V10] exception in applyConfig"); }
    orig_v10(a1, a2, a3, a4, a5, a6, a7, a8, a9, a10, a11);
    try { applyConfig(a10, "V10/reapply", gen); } catch (...) { LOGE("[V10] exception in reapply"); }
}

// ★ VANY：不知道 OreUi& 在第几个参数时用。1.26.70 起序言出现
//   "mov x20,x2 / mov x19,x1"，旧 V1(x0)/V10(x9) 两套约定都不成立。
//   这里把 x0..x9 全扫一遍，用 probe 挑出第一个"像 OreUi"的指针再正式应用。
typedef void (*OreUiInitFuncVANY)(void*, void*, void*, void*, void*, void*,
                                  void*, void*, void*, void*, void*);
static OreUiInitFuncVANY orig_vany = nullptr;

static int pickOreUiArg(void** args, int n) {
    for (int i = 0; i < n; i++) {
        void* p = args[i];
        if (!p) continue;
        try {
            // ★ mConfigs 在 OreUi 里的偏移随版本变化，这里多偏移探测
            uintptr_t mapAddr = 0; size_t sz = 0; int walked = 0;
            if (oreprobe::findRouteMap(p, &mapAddr, &sz, &walked)) return i;
        } catch (...) {}
    }
    return -1;
}

#if OREUI_DUMP
// ------------------------------------------------------------
// 诊断转储：新版本里 OreUi 对象的布局可能变了，读 mConfigs.size() 会拿到
// 一个"看起来合理"的假值（1.27.0.22 是 56），但遍历一条都取不到。
// 这里把对象前 0x200 字节全打出来，再把它引用的每个堆块打一行，
// 用来确定 mConfigs 的真实偏移。
// ------------------------------------------------------------
static void hexDumpLine(const char* tag, size_t off, const uint8_t* b, size_t len) {
    char line[256];
    int n = snprintf(line, sizeof(line), "%s +%03zx:", tag, off);
    for (size_t k = 0; k < len && n > 0 && n < (int)sizeof(line) - 4; k++)
        n += snprintf(line + n, sizeof(line) - n, " %02x", b[k]);
    LOGI("%s", line);
}

// ---- maps 缓存：逐个 isAddrReadable 会反复开 /proc/self/maps，扫描扛不住 ----
struct MemRange { uintptr_t s, e; bool r, w; char name[48]; };
static std::vector<MemRange> g_probeMaps;

static void refreshProbeMaps() {
    g_probeMaps.clear();
    FILE* fp = fopen("/proc/self/maps", "r");
    if (!fp) return;
    char line[512];
    while (fgets(line, sizeof(line), fp)) {
        uintptr_t s = 0, e = 0;
        char perm[8] = {0};
        if (sscanf(line, "%lx-%lx %7s", &s, &e, perm) != 3) continue;
        MemRange r{};
        r.s = s; r.e = e;
        r.r = perm[0] == 'r';
        r.w = perm[1] == 'w';
        // 路径名（第 6 列起）
        if (const char* p = strchr(line, '/')) {
            size_t n = strcspn(p, "\n");
            if (n >= sizeof(r.name)) n = sizeof(r.name) - 1;
            memcpy(r.name, p, n);
        }
        g_probeMaps.push_back(r);
    }
    fclose(fp);
}

static bool fastReadable(uintptr_t a, size_t n = 1) {
    if (a < 4096) return false;
    for (const auto& r : g_probeMaps)
        if (a >= r.s && a < r.e) return r.r && (a + n <= r.e);
    return false;
}

// libc++ std::string: 第 3 个字最高位 = long/short 标志
static bool readLibcxxString(uintptr_t str, std::string& out) {
    if (!fastReadable(str, 24)) return false;
    const uint64_t cap = *reinterpret_cast<const uint64_t*>(str + 16);
    if (cap >> 63) {
        const uintptr_t d = *reinterpret_cast<const uintptr_t*>(str);
        const size_t len = *reinterpret_cast<const size_t*>(str + 8);
        if (!len || len > 256 || !fastReadable(d, len)) return false;
        out.assign(reinterpret_cast<const char*>(d), len);
    } else {
        const size_t len = *reinterpret_cast<const uint8_t*>(str);
        if (len > 22) return false;
        out.assign(reinterpret_cast<const char*>(str) + 1, len);
    }
    return !out.empty();
}

// 在 [base, base+span) 里按 8 字节步长找 unordered_map 布局：
//   +0x00 bucket_list  +0x08 size  +0x10 __first_node  +0x20 bucket_count
// 判定标准：size 合理、节点链可走、且链表里的 key 以 '/' 开头（OreUI 路由名）。
static void probeHashMaps(const char* tag, void* base, size_t span) {
    const uintptr_t b = reinterpret_cast<uintptr_t>(base);
    for (size_t off = 0; off + 0x28 <= span; off += 8) {
        const uintptr_t p = b + off;
        if (!fastReadable(p, 0x28)) break;
        const size_t n = *reinterpret_cast<const size_t*>(p + 8);
        if (n < 2 || n > 2000) continue;
        uintptr_t node = *reinterpret_cast<const uintptr_t*>(p + 0x10);
        if (!node || (node & 7) || !fastReadable(node, 24)) continue;

        int walked = 0, route = 0;
        std::string sample;
        while (node && walked < 300) {
            if ((node & 7) || !fastReadable(node, 24)) break;
            const uintptr_t next = *reinterpret_cast<const uintptr_t*>(node);
            std::string k;
            if (!readLibcxxString(node + 16, k)) break;
            walked += 1;
            if (k[0] == '/') {
                route += 1;
                if (sample.size() < 96) { sample += k; sample += '|'; }
            }
            node = next;
        }
        if (walked >= 3 && route >= 2) {
            LOGI("[MAP] %s +0x%03zx size=%zu walked=%d route=%d first=%s",
                 tag, off, n, walked, route, sample.c_str());
        }
    }
}


// 在对象里找 vector<Config>：0x28 步长，元素 +0 是 std::string，+0x18 起可能有 bool。
static void probeConfigVectors(const char* tag, void* base, size_t span) {
    if (!base) return;
    const uintptr_t b = reinterpret_cast<uintptr_t>(base);
    for (size_t off = 0; off + 16 <= span; off += 8) {
        const uintptr_t p = b + off;
        if (!fastReadable(p, 16)) break;
        const uintptr_t beg = *reinterpret_cast<const uint64_t*>(p);
        const uintptr_t end = *reinterpret_cast<const uint64_t*>(p + 8);
        if (!beg || !end || end <= beg || (beg & 7)) continue;
        const uintptr_t diff = end - beg;
        if (diff % 0x28) continue;
        const size_t cnt = diff / 0x28;
        if (cnt == 0 || cnt > 512) continue;
        if (!fastReadable(beg, 0x28)) continue;

        std::string s0;
        if (!readLibcxxString(beg, s0) || s0.size() < 3 || s0.size() > 64) continue;
        bool printable = true;
        for (char c : s0)
            if ((unsigned char)c < 0x20 || (unsigned char)c > 0x7e) printable = false;
        if (!printable) continue;

        std::string more;
        for (size_t k = 1; k < cnt && k < 4; k++) {
            std::string t;
            if (readLibcxxString(beg + k * 0x28, t)) { more += t; more += '|'; }
        }
        const unsigned char* e0 = reinterpret_cast<const unsigned char*>(beg);
        LOGI("[VEC] %s +0x%03zx count=%zu e0=%02x %02x %02x %02x tail18=%02x tail20=%02x "
             "first=%s more=%s",
             tag, off, cnt, e0[0x18], e0[0x19], e0[0x1a], e0[0x1b], e0[0x20], e0[0x21],
             s0.c_str(), more.c_str());
    }
}

static void dumpOreUiObject(void* p, void** args) {
    LOGI("=== PROBE @ %p ===", p);
    refreshProbeMaps();
    LOGI("[MAP] maps=%zu", g_probeMaps.size());

    const uintptr_t b = reinterpret_cast<uintptr_t>(p);
    if (fastReadable(b, 0x180)) {
        for (size_t i = 0; i < 0x180; i += 16) hexDumpLine("x0", i, (const uint8_t*)b + i, 16);
    }
    for (int i = 0; i < 6; i += 1) {
        char tag[16];
        snprintf(tag, sizeof(tag), "a%d", i);
        probeHashMaps(tag, args[i], 0x1000);
        probeConfigVectors(tag, args[i], 0x1000);
    }

    // 模块可写段里直接找 OreUI 的配置表（key 全是以 '/' 开头的界面路由）。
    // 不依赖任何类布局假设：只看 unordered_map 的 bucket/size/first_node 三件套。
    int found = 0;
    for (const auto& r : g_probeMaps) {
        if (!r.r || !r.w) continue;
        if (!strstr(r.name, "libminecraftpe")) continue;
        LOGI("[MAP] rw %s 0x%lx+0x%lx", r.name, (unsigned long)r.s, (unsigned long)(r.e - r.s));
        if ((r.e - r.s) > (64u << 20)) { LOGI("[MAP]   skip: too big"); continue; }
        for (uintptr_t a = (r.s + 7) & ~(uintptr_t)7; a + 0x28 < r.e; a += 8) {
            const size_t n = *reinterpret_cast<const size_t*>(a + 8);
            if (n < 2 || n > 2000) continue;
            const uintptr_t node = *reinterpret_cast<const uintptr_t*>(a + 0x10);
            if (!node || (node & 7) || !fastReadable(node, 24)) continue;
            int walked = 0, route = 0;
            std::string sample;
            uintptr_t cur = node;
            while (cur && walked < 300) {
                if ((cur & 7) || !fastReadable(cur, 24)) break;
                const uintptr_t next = *reinterpret_cast<const uintptr_t*>(cur);
                std::string k;
                if (!readLibcxxString(cur + 16, k)) break;
                walked += 1;
                if (k[0] == '/') { route += 1; if (sample.size() < 80) { sample += k; sample += '|'; } }
                cur = next;
            }
            if (walked >= 3 && route >= 2) {
                LOGI("[GMAP] 0x%lx size=%zu walked=%d route=%d %s",
                     (unsigned long)a, n, walked, route, sample.c_str());
                if (++found >= 8) return;
            }
        }
    }
    LOGI("[GMAP] done, found=%d", found);
}
#endif

static void detour_vany(void* a1, void* a2, void* a3, void* a4, void* a5, void* a6,
                        void* a7, void* a8, void* a9, void* a10, void* a11) {
    const unsigned gen = currentHookGen();
    void* args[10] = {a1, a2, a3, a4, a5, a6, a7, a8, a9, a10};

    // ★ 诊断用：detour 是"进不来 / 进来但原函数崩 / 返回后崩"三种完全不同的故障，
    //   不打这些点就只能看到 Breakpad 的 dump。
    static int hits = 0;
    hits += 1;
    const bool trace = hits <= 40;

    int idx = pickOreUiArg(args, 10);
    if (trace) {
        LOGI("[VANY] #%d ENTER x0=%p x1=%p x2=%p x3=%p x4=%p x5=%p x6=%p x7=%p x8=%p x9=%p x10=%p pick=%d",
             hits, a1, a2, a3, a4, a5, a6, a7, a8, a9, a10, a11, idx);
    }
#if OREUI_DUMP
    if (hits == 1) dumpOreUiObject(idx >= 0 ? args[idx] : a1, args);
#endif
    if (idx >= 0) {
        char label[32];
        snprintf(label, sizeof(label), "VANY/x%d", idx);
        try { applyConfig(*reinterpret_cast<OreUi*>(args[idx]), label, gen); }
        catch (...) { LOGE("[%s] exception in applyConfig", label); }
    }

    // ★ skip_orig：文件存在就绕过原函数。用来判定崩溃到底在 trampoline 里
    //   还是在我们自己的代码里，不需要重编就能切。
    struct stat skipSt;
    const bool skipOrig = stat((getConfigDir() + "skip_orig").c_str(), &skipSt) == 0;
    if (skipOrig) {
        if (trace) LOGI("[VANY] #%d skip orig (skip_orig present), returning", hits);
        return;
    }

    if (trace) LOGI("[VANY] #%d calling orig=%p", hits, (void*)orig_vany);
    orig_vany(a1, a2, a3, a4, a5, a6, a7, a8, a9, a10, a11);
    if (trace) LOGI("[VANY] #%d orig returned", hits);

    if (idx >= 0) {
        char label[32];
        snprintf(label, sizeof(label), "VANY/x%d/reapply", idx);
        try { applyConfig(*reinterpret_cast<OreUi*>(args[idx]), label, gen); }
        catch (...) { LOGE("[%s] exception in reapply", label); }
    }
}

// ------------------------------------------------------------
// 自验证 Hook 安装
// ------------------------------------------------------------
// ★ 安装一条钩子并等待游戏自己调用它，用 detour 内的 Sanity Check 判定对错。
//     Valid   —— 函数被调用且 mConfigs 大小合理，句柄保留
//     Empty   —— 函数被调用但 mConfigs 为空（还没填充）。没有东西可改，
//                但销毁钩子会漏掉真正的目标函数，所以保留并告警
//     Held    —— 没等到调用，但命中处确实是函数入口 → 保留，等它自然发生
//     Invalid —— size 明显畸形（>2000），或没等到调用且命中处不是函数入口
//                （在函数中间挂钩，detour 返回后状态是错的，必须拆）
static HookVerdict tryHookOnce(const ModuleInfo& mod, uintptr_t addr, const std::string& kind,
                               bool keepOnHold = true) {
    const unsigned gen = beginHookAttempt();

    void* detour = kind == "V1" ? (void*)detour_v1
                 : kind == "V10" ? (void*)detour_v10
                 : (void*)detour_vany;
    void** origSlot = kind == "V1" ? (void**)&orig_v1
                   : kind == "V10" ? (void**)&orig_v10
                   : (void**)&orig_vany;

    if (DobbyHook((void*)addr, detour, origSlot) != 0) {
        LOGE("  DobbyHook failed at 0x%lx", addr);
        markHookVerdict(gen, HookVerdict::Invalid);
        return HookVerdict::Invalid;
    }

    // ★ 等到 Valid 或超时。不能一见 Empty 就还回去：
    //   detour 内部是"先 applyConfig → orig → 再 applyConfig"，
    //   orig 才是填 mConfigs 的那一步，所以第一次调用前半段必然是空的。
    //   等下去，后半段会把结论升级成 Valid。
    for (int w = 0; w < 100; w++) {
        if (hookAttemptVerdict() == HookVerdict::Valid) break;
        usleep(100 * 1000);
    }

    const HookVerdict verdict = hookAttemptVerdict();
    if (verdict == HookVerdict::Valid) return HookVerdict::Valid;

    if (verdict == HookVerdict::Empty) {
        // 函数确实被调用了，只是这一次没填进去东西。
        // 非 Invalid 非 Valid：保留句柄，等下一次调用。
        return HookVerdict::Empty;
    }

    if (verdict == HookVerdict::Invalid) {
        // 被调用过，但 mConfigs 畸形 —— 钩错了函数
        DobbyDestroy((void*)addr);
        *origSlot = nullptr;
        return HookVerdict::Invalid;
    }

    // ★ 走到这里说明：装上了钩子，但等待窗口内游戏没调用它。
    //
    //   老实现一律拆掉、判定 INVALID，这对"启动后期才调用"的函数是致命的：
    //   特征码本身命中在函数入口，钩子完全正确，只是这次启动没有走到那条
    //   路径（比如要等玩家打开某个界面）。拆掉之后就再也没机会生效了。
    //
    //   但如果命中处不是函数入口（H4/H5/H7/H8 有这种情形），保留钩子会让
    //   detour 从函数中间返回、寄存器状态不对 —— 那是崩溃来源，必须拆。
    //
    //   所以这里按"是否为函数入口"分流：入口则保留等待，非入口才拆。
    if (isFunctionEntry(mod, addr) && keepOnHold) {
        markHookVerdict(gen, HookVerdict::Held);
        LOGE("  → %s hook installed at a function entry but never called yet;"
             " keeping it and waiting.", kind.c_str());
        return HookVerdict::Held;
    }

    LOGE("  → %s hook never called and hit is NOT a function entry;"
         " removing to avoid mid-function execution.", kind.c_str());
    DobbyDestroy((void*)addr);
    *origSlot = nullptr;
    return HookVerdict::Invalid;
}

// ★ 新增：hook 前预解锁内存页（兼容 16KB 页面设备）
static void prepareHookAddr(uintptr_t addr) {
    if (g_pageSz == 0) g_pageSz = sysconf(_SC_PAGESIZE);
    uintptr_t page_start = addr & ~((uintptr_t)g_pageSz - 1);
    int ret = mprotect((void*)page_start, g_pageSz * 2,
                       PROT_READ | PROT_WRITE | PROT_EXEC);
    if (ret != 0) {
        LOGE("mprotect failed at 0x%lx (page=0x%lx, size=%ld): errno=%d %s",
             addr, page_start, g_pageSz, errno, strerror(errno));
    } else {
        LOGI("mprotect OK at 0x%lx (page_sz=%ld)", addr, g_pageSz);
    }
}

// 读取 signatures.json（detour 类型 + mc_id），用于 trusted 快速路径判断
struct SigCache {
    bool hasSig = false;
    std::string firstSig;
    std::string detour;
    std::string mcId;
};

static SigCache readSigCache() {
    SigCache cache;
    std::string sigPath = getConfigDir() + "signatures.json";
    struct stat st;
    if (stat(sigPath.c_str(), &st) != 0 || st.st_size <= 0) return cache;

    try {
        std::ifstream f(sigPath);
        Json j = Json::parse(f, nullptr, false, true);
        if (j.is_discarded()) return cache;

        if (j.contains("signatures") && j["signatures"].is_array() &&
            !j["signatures"].empty() && j["signatures"][0].is_string()) {
            cache.firstSig = j["signatures"][0].get<std::string>();
            cache.hasSig = !cache.firstSig.empty();
        }
        if (j.contains("detour") && j["detour"].is_string())
            cache.detour = j["detour"].get<std::string>();
        if (j.contains("mc_id") && j["mc_id"].is_string())
            cache.mcId = j["mc_id"].get<std::string>();
    } catch (...) {}
    return cache;
}

// 在 addr 处装钩子并验证。preferredDetour 非空时先试它，再补另一代。
// 返回 true 表示钩子已在位（Valid 或 Empty 都算在位）。
// ------------------------------------------------------------
// 运行时特征码自动推导（覆盖任意版本，含测试版）
// ------------------------------------------------------------
// 上游 tools/derive_sig.py 是离线版，思路搬到这里：
//   1. 在 libminecraftpe.so 的可读段里找 OreUI 路由串（跨版本稳定）；
//   2. 在 r-x 段里找「算出该字符串地址」的 ADRP+ADD 指令对；
//   3. 从引用点往前回溯，找最近的、前一条是 ret/br/b 的序言起点；
//   4. 给序言打分（sub sp,sp 开头、stp 数量、尾部把参数搬进 callee-saved），
//      取分最高者。
// 这样新正式版 / 测试版即使一条内置特征码都没命中，也能自己找到入口。

static const char* kOreUiAnchors[] = {
    "/oreui-marketplace/search",
    "/oreui-marketplace/wishlist",
    "/start-from-template",
    "/create-new-world",
    "/player-permissions",
    "/send-invites",
    "/gameplay/bedtime",
    "/pre-start",
};
static const size_t kOreUiAnchorCount = sizeof(kOreUiAnchors) / sizeof(kOreUiAnchors[0]);

// bionic 的 memmem 需要 _GNU_SOURCE，这里自带一份，省得改编译宏
static const void* memFind(const void* hay, size_t hayLen, const void* needle, size_t needleLen) {
    if (!needleLen || needleLen > hayLen) return nullptr;
    const uint8_t* h = (const uint8_t*)hay;
    const uint8_t* n = (const uint8_t*)needle;
    const uint8_t* end = h + (hayLen - needleLen) + 1;
    for (const uint8_t* p = h; p < end; p++) {
        if (*p == *n && memcmp(p, n, needleLen) == 0) return p;
    }
    return nullptr;
}

struct AutoRange {
    uintptr_t start = 0;
    size_t size = 0;
    bool exec = false;
};

static std::vector<AutoRange> mapModuleRanges() {
    std::vector<AutoRange> out;
    FILE* fp = fopen("/proc/self/maps", "r");
    if (!fp) return out;
    char line[1024];
    while (fgets(line, sizeof(line), fp)) {
        if (!strstr(line, "libminecraftpe.so")) continue;
        unsigned long long s = 0, e = 0;
        char perms[8] = {0};
        if (sscanf(line, "%llx-%llx %7s", &s, &e, perms) != 3) continue;
        if (perms[0] != 'r' || e <= s) continue;
        out.push_back({(uintptr_t)s, (size_t)(e - s), perms[2] == 'x'});
    }
    fclose(fp);
    return out;
}

static inline bool readInsnAt(const std::vector<AutoRange>& ranges, uintptr_t va, uint32_t& out) {
    for (const auto& r : ranges) {
        if (va >= r.start && va + 4 <= r.start + r.size) {
            memcpy(&out, (const void*)va, sizeof(out));
            return true;
        }
    }
    return false;
}

// 与 derive_sig.py 的 insn_class() 一一对应
enum InsnClass : uint8_t {
    IC_NONE = 0, IC_SUB_SP, IC_ADD_IMM, IC_STP, IC_STR, IC_MRS, IC_MOV, IC_MISC,
};

static inline uint8_t classifyInsn(uint32_t w) {
    if ((w & 0xFC000000u) == 0x14000000u) return IC_NONE;       // b —— 序言不可能从这里开始
    if ((w & 0x7FE0FFE0u) == 0x2A0003E0u) return IC_MOV;        // mov xN,xM（orr）
    if ((w & 0xFF8003FFu) == 0x910003FFu) return IC_SUB_SP;     // add sp,sp,#imm
    if ((w & 0xFF8003FFu) == 0xD10003FFu) return IC_SUB_SP;     // sub sp,sp,#imm
    if ((w & 0xFF800000u) == 0x91000000u) return IC_ADD_IMM;
    if ((w & 0xFF800000u) == 0xD1000000u) return IC_ADD_IMM;
    if ((w & 0x3B000000u) == 0x29000000u) return IC_STP;        // stp/ldp
    if ((w & 0xFFC00000u) == 0xF9000000u) return IC_STR;
    if ((w & 0xFFC00000u) == 0xB9000000u) return IC_STR;
    if ((w & 0xFFC00000u) == 0xF8000000u) return IC_STR;
    if ((w & 0xFFC00000u) == 0xB8000000u) return IC_STR;
    if ((w & 0xFFF00000u) == 0xD5300000u) return IC_MRS;
    if ((w & 0x9F000000u) == 0x90000000u) return IC_MISC;       // adrp
    return IC_NONE;
}

static inline bool movFromArgReg(uint32_t w) {
    if ((w & 0xFFE0FFE0u) != 0xAA0003E0u && (w & 0xFFE0FFE0u) != 0x2A0003E0u) return false;
    return ((w >> 16) & 0x1Fu) <= 7u;
}

static inline uint32_t classMask(uint8_t cls) {
    switch (cls) {
        case IC_SUB_SP:
        case IC_ADD_IMM:
        case IC_STP:
        case IC_STR:
            return 0x003FFFE0u;   // 保留最高字节（opcode）
        default:
            return 0x00FFFFFFu;
    }
}

static inline bool decAdrp(uint32_t w, int& rd, int64_t& imm) {
    if ((w & 0x9F000000u) != 0x90000000u) return false;
    const int immlo = (int)((w >> 29) & 3u);
    const int64_t immhi = (int64_t)((w >> 5) & 0x7FFFFu);
    int64_t v = (immhi << 2) | immlo;
    if (v & (1LL << 20)) v -= (1LL << 21);   // 符号扩展 21 位
    rd = (int)(w & 0x1Fu);
    imm = v << 12;
    return true;
}

static inline bool decAddImm(uint32_t w, int& rn, int& rd, uint64_t& imm) {
    if (((w >> 23) & 0x1FFu) != 0x122u) return false;
    const int sh = (int)((w >> 22) & 1u);
    uint64_t imm12 = (w >> 10) & 0xFFFu;
    rn = (int)((w >> 5) & 0x1Fu);
    rd = (int)(w & 0x1Fu);
    imm = sh ? (imm12 << 12) : imm12;
    return true;
}

struct DeriveCandidate {
    uintptr_t addr = 0;
    int score = -1;
};

// 收集锚点字符串的运行时地址
static std::vector<uintptr_t> findAnchorAddrs(const std::vector<AutoRange>& ranges) {
    std::vector<uintptr_t> out;
    for (const auto& a : kOreUiAnchors) {
        const size_t alen = strlen(a);
        for (const auto& r : ranges) {
            // Android 会把 .text/.rodata 合进同一个 R+X PT_LOAD，
            // 只搜「非执行段」会得到 0 个锚点（实测 1.27.0.22 就是这样）。
            if (r.size < alen) continue;
            const char* base = (const char*)r.start;
            const char* p = base;
            const char* const end = base + r.size;
            while (p && p + alen <= end) {
                const char* hit = (const char*)memFind(p, (size_t)(end - p), a, alen);
                if (!hit) break;
                // 只要「完整字符串」而不是前缀命中（后一字节应为 0，或至少不是字母数字）
                const char next = (hit + alen < end) ? hit[alen] : '\0';
                if (!((next >= 'a' && next <= 'z') || (next >= 'A' && next <= 'Z') ||
                      (next >= '0' && next <= '9'))) {
                    out.push_back((uintptr_t)hit);
                    if (out.size() >= 64) return out;
                }
                p = hit + 1;
            }
        }
    }
    return out;
}

// 找 ADRP+ADD，算出落在 targets 里的地址
static std::vector<uintptr_t> findCodeRefs(const std::vector<AutoRange>& ranges,
                                           const std::vector<uintptr_t>& targets) {
    std::vector<uintptr_t> refs;
    if (targets.empty()) return refs;

    std::unordered_map<uintptr_t, uintptr_t> pageOwner;   // 页基址 -> 某个目标 VA
    for (uintptr_t t : targets) pageOwner[t & ~(uintptr_t)0xFFF] = t;

    int64_t pendingPage[32];
    for (int i = 0; i < 32; i++) pendingPage[i] = -1;

    for (const auto& r : ranges) {
        if (!r.exec) continue;
        const uint8_t* base = (const uint8_t*)r.start;
        const size_t n = r.size / 4;
        for (size_t i = 0; i < n; i++) {
            uint32_t w = 0;
            memcpy(&w, base + i * 4, sizeof(w));
            int rd = 0;
            int64_t imm = 0;
            if (decAdrp(w, rd, imm)) {
                const uintptr_t page = (uintptr_t)(((r.start + i * 4) & ~(uintptr_t)0xFFF) + imm);
                pendingPage[rd & 31] = pageOwner.count(page) ? (int64_t)page : -1;
                continue;
            }
            int rn = 0, addRd = 0;
            uint64_t addImm = 0;
            if (decAddImm(w, rn, addRd, addImm)) {
                if (rn == addRd && pendingPage[rn & 31] >= 0) {
                    const uintptr_t va = (uintptr_t)pendingPage[rn & 31] + (uintptr_t)addImm;
                    if (pageOwner.count(va & ~(uintptr_t)0xFFF) && pageOwner[va & ~(uintptr_t)0xFFF] == va) {
                        refs.push_back(r.start + i * 4);
                        if (refs.size() >= 256) return refs;
                    }
                }
            }
        }
    }
    return refs;
}

static bool looksLikeFuncStart(const std::vector<AutoRange>& ranges, uintptr_t va) {
    uint32_t w = 0;
    if (!readInsnAt(ranges, va, w)) return false;
    if ((w & 0x9F000000u) == 0x90000000u) return false;   // 首条不可能是 adrp
    uint32_t prev = 0;
    if (!readInsnAt(ranges, va - 4, prev)) return true;   // 段首
    return isArm64Terminator(prev);
}

static uintptr_t findFuncStart(const std::vector<AutoRange>& ranges, uintptr_t refVa,
                               size_t lookback = 0x8000) {
    const uintptr_t lo = refVa > lookback ? refVa - lookback : 0;
    for (uintptr_t a = refVa - 4; a + 4 > lo && a >= 4; a -= 4) {
        uint32_t w = 0;
        if (!readInsnAt(ranges, a, w)) break;
        const uint8_t cls = classifyInsn(w);
        if (cls != IC_SUB_SP && cls != IC_STP) continue;
        if (looksLikeFuncStart(ranges, a)) return a;
    }
    return 0;
}

// 收集序言并打分
static int scorePrologue(const std::vector<AutoRange>& ranges, uintptr_t start,
                         std::vector<uint32_t>* words = nullptr,
                         std::vector<uint8_t>* classes = nullptr) {
    int score = 0;
    int stp = 0;
    bool first = true;
    bool hasAdd = false, hasMrs = false, hasMov = false;
    for (int k = 0; k < 16; k++) {
        uint32_t w = 0;
        if (!readInsnAt(ranges, start + (uintptr_t)k * 4, w)) break;
        const uint8_t cls = classifyInsn(w);
        if (cls == IC_NONE) break;
        if (first && cls == IC_SUB_SP) score += 10;
        if (cls == IC_STP) { stp++; score += 4; }
        if (cls == IC_ADD_IMM) { hasAdd = true; }
        if (cls == IC_MRS) { hasMrs = true; }
        if (cls == IC_MOV) { hasMov = true; }
        if (words) words->push_back(w);
        if (classes) classes->push_back(cls);
        first = false;
    }
    if (hasAdd) score += 3;
    if (hasMrs) score += 3;
    if (hasMov) score += 6;
    (void)stp;
    return score;
}

// 把序言转成 '? ? ? D1 ...' 形式（mov 来自参数寄存器时整条保留 = 版本落款）
static std::string buildPatternText(const std::vector<uint32_t>& words,
                                    const std::vector<uint8_t>& classes) {
    static const char* kHex = "0123456789ABCDEF";
    std::string out;
    char buf[4];
    for (size_t i = 0; i < words.size() && i < classes.size(); i++) {
        const uint32_t w = words[i];
        const bool keepAll = (classes[i] == IC_MOV && movFromArgReg(w));
        const uint32_t mask = keepAll ? 0u : classMask(classes[i]);
        for (int b = 0; b < 4; b++) {
            const uint8_t raw = (uint8_t)((w >> (b * 8)) & 0xFFu);
            if (!out.empty()) out += ' ';
            if ((mask >> (b * 8)) & 0xFFu) {
                out += '?';
            } else {
                buf[0] = kHex[raw >> 4];
                buf[1] = kHex[raw & 0xF];
                buf[2] = 0;
                out += buf;
            }
        }
    }
    return out;
}

// 用生成的特征码在 r-x 段上重新扫一遍，确认唯一
static size_t countPatternHits(const std::vector<AutoRange>& ranges, const std::string& sig) {
    std::vector<int> pat;
    const char* p = sig.c_str();
    while (*p) {
        if (*p == ' ') { p++; continue; }
        if (*p == '?') { pat.push_back(-1); p++; if (*p == '?') p++; continue; }
        pat.push_back((int)strtol(p, nullptr, 16));
        p += 2;
    }
    if (pat.size() < 4) return 0;

    // 最长固定字节段当 anchor，减少逐字节比对
    size_t bestOff = 0, bestLen = 0, i = 0;
    while (i < pat.size()) {
        if (pat[i] < 0) { i++; continue; }
        size_t j = i;
        while (j < pat.size() && pat[j] >= 0) j++;
        if (j - i > bestLen) { bestOff = i; bestLen = j - i; }
        i = j;
    }
    if (bestLen < 4) return 0;

    std::string anchor;
    for (size_t k = 0; k < bestLen; k++) anchor += (char)(uint8_t)pat[bestOff + k];

    size_t hits = 0;
    for (const auto& r : ranges) {
        if (!r.exec || r.size < pat.size()) continue;
        const uint8_t* base = (const uint8_t*)r.start;
        const uint8_t* const end = base + r.size;
        const uint8_t* scan = base;
        while (scan + pat.size() <= end) {
            const uint8_t* h = (const uint8_t*)memFind(scan, (size_t)(end - scan),
                                                      anchor.data(), anchor.size());
            if (!h) break;
            const long pos = (long)(h - base) - (long)bestOff;
            scan = h + 1;
            if (pos < 0 || (size_t)pos + pat.size() > r.size) continue;
            bool ok = true;
            for (size_t k = 0; k < pat.size(); k++) {
                if (pat[k] >= 0 && base[pos + k] != (uint8_t)pat[k]) { ok = false; break; }
            }
            if (ok && ++hits > 4) return hits;
        }
    }
    return hits;
}

static std::vector<DeriveCandidate> deriveOreUiCandidates(const ModuleInfo& mod) {
    std::vector<DeriveCandidate> out;
    const std::vector<AutoRange> ranges = mapModuleRanges();
    if (ranges.empty()) {
        LOGE("[AutoDerive] 拿不到 libminecraftpe.so 的可读映射，跳过");
        return out;
    }
    size_t execCount = 0;
    for (const auto& r : ranges) if (r.exec) execCount++;
    LOGI("[AutoDerive] 可读映射 %zu 段（其中 r-x %zu 段）", ranges.size(), execCount);

    const auto anchors = findAnchorAddrs(ranges);
    LOGI("[AutoDerive] 锚点字符串命中 %zu 处", anchors.size());
    if (anchors.empty()) return out;

    const auto refs = findCodeRefs(ranges, anchors);
    LOGI("[AutoDerive] 引用锚点的 ADRP+ADD %zu 处", refs.size());
    if (refs.empty()) return out;

    for (uintptr_t ref : refs) {
        const uintptr_t fn = findFuncStart(ranges, ref);
        if (!fn) continue;
        bool dup = false;
        for (const auto& c : out) if (c.addr == fn) { dup = true; break; }
        if (dup) continue;
        out.push_back({fn, scorePrologue(ranges, fn)});
    }
    std::sort(out.begin(), out.end(),
              [](const DeriveCandidate& a, const DeriveCandidate& b) { return a.score > b.score; });
    if (out.size() > 4) out.resize(4);
    for (const auto& c : out) LOGI("[AutoDerive] 候选 0x%lx score=%d", c.addr, c.score);
    (void)mod;
    return out;
}

static bool installAt(const ModuleInfo& mod, uintptr_t addr, const std::string& sigText,
                      const std::string& preferredDetour, bool writeCache,
                      bool keepOnHold = true) {
    prepareHookAddr(addr);

    // ★ 关键诊断：把命中处的真实指令打出来。命中点在 rodata / 函数中间时，
    //   detour 返回后状态是错的，必须靠这段日志第一时间看出来。
    {
        const uint32_t* w = reinterpret_cast<const uint32_t*>(addr);
        const uint32_t prev = *(reinterpret_cast<const uint32_t*>(addr) - 1);
        const bool prevIsTerm = prev == 0xd65f03c0 || (prev & 0xfffffc1f) == 0xd65f0000 ||
                                (prev & 0xfc000000) == 0x14000000;
        LOGI("[Hook] target 0x%lx words: %08x %08x %08x %08x | %08x %08x %08x %08x",
             (unsigned long)addr, w[0], w[1], w[2], w[3], w[4], w[5], w[6], w[7]);
        LOGI("[Hook] prev=0x%08x (%s entry)",
             prev, prevIsTerm ? "looks like function" : "NOT a function");
    }

    // ★ 顺序：不知道约定时 VANY 先试。
    //   1.26.70 / 1.27.0.22 的序言是 "mov x19,x1 / mov x20,x2"（OreUi& 在 x1），
    //   旧 V1(x0)/V10(x9) 都会踩到栈垃圾：V1 报 Invalid 还能继续，
    //   V10 读到 size 0 报 Empty 却被当成"位置对了，等下次"保留下来，
    //   于是 VANY 永远轮不到 → OreUI 从头到尾没被禁掉。
    std::vector<std::string> order;
    if (preferredDetour.empty()) {
        order.push_back("VANY");
        order.push_back("V1");
        order.push_back("V10");
    } else {
        order.push_back(preferredDetour);
        if (preferredDetour != "VANY") order.push_back("VANY");
        if (preferredDetour != "V1")   order.push_back("V1");
        if (preferredDetour != "V10")  order.push_back("V10");
    }

    for (const auto& name : order) {
        const HookVerdict verdict = tryHookOnce(mod, addr, name, keepOnHold);

        if (verdict == HookVerdict::Valid) {
            if (writeCache) {
                // ★ 一律 force 覆盖：旧代码在 fallback 路径上不带 force，
                //   导致已存在的过期 signatures.json 永远改不掉，下次仍走错路。
                writeMatchedSignature(sigText, name, /*forceOverwrite=*/true);
            }
            LOGI("  → %s hook VALID (%s)", name.c_str(),
                 writeCache ? "signatures.json updated" : "trusted, cache kept");
            return true;
        }

        if (verdict == HookVerdict::Empty) {
            // 函数确实被调用了，只是 map 还没填充。目标大概率就是它，
            // 拆掉钩子会直接错过真正需要的时机，所以保留并告警。
            // ★ 一样写进缓存：钩子位置已经确定是对的，下次启动没必要再白扫一遍。
            if (writeCache) {
                writeMatchedSignature(sigText, name, /*forceOverwrite=*/true);
            }
            LOGE("  → %s hook fired but mConfigs is empty. Keeping hook (config will "
                 "apply on a later call); this build may need a new signature.",
                 name.c_str());
            return true;
        }

        if (verdict == HookVerdict::Held) {
            // ★ 命中处是函数入口，只是这次启动还没调用到它。
            //   保留钩子等它自然发生 —— 拆掉就等于这局彻底失效。
            //   同时写入缓存：位置已经确定，下次启动直接走 trusted 少扫一遍。
            if (writeCache) {
                writeMatchedSignature(sigText, name, /*forceOverwrite=*/true);
            }
            LOGI("  → %s hook HELD at function entry; will apply when the game"
                 " calls it (%s).", name.c_str(),
                 writeCache ? "signatures.json updated" : "trusted, cache kept");
            return true;
        }

        LOGE("  → %s hook INVALID (mid-function hit or bad sanity). Trying next.",
             name.c_str());
    }
    return false;
}

// ★ 烘焙特征码专用：直接挂钩，不跑 10 秒探针。
//   理由：目标函数每次启动只被调用一次，探针（VANY 等）会把这一次吃掉，
//   之后真正正确的 V1 就再也等不到调用，界面保持 OreUI —— 这正是
//   "装完没效果"的根因。离线推导已经把函数地址和调用约定都确定了，
//   这里只需要把钩子放上去，等游戏自己调。
static bool installTrusted(const ModuleInfo& mod, uintptr_t addr, const std::string& sigText,
                           const std::string& detour) {
    prepareHookAddr(addr);
    {
        const uint32_t* w = reinterpret_cast<const uint32_t*>(addr);
        LOGI("[Baked] target 0x%lx words: %08x %08x %08x %08x",
             (unsigned long)addr, w[0], w[1], w[2], w[3]);
    }
    void* fn = detour == "V1" ? (void*)detour_v1
             : detour == "V10" ? (void*)detour_v10
             : (void*)detour_vany;
    void** slot = detour == "V1" ? (void**)&orig_v1
                : detour == "V10" ? (void**)&orig_v10
                : (void**)&orig_vany;
    if (DobbyHook((void*)addr, fn, slot) != 0) {
        LOGE("[Baked] DobbyHook failed at 0x%lx", addr);
        return false;
    }
    markHookVerdict(beginHookAttempt(), HookVerdict::Held);
    LOGI("[Baked] %s hook placed at 0x%lx (trusted, no probe). sig=%s",
         detour.c_str(), addr, sigText.substr(0, 32).c_str());
    return true;
}

static bool tryInstallHook(const ModuleInfo& mod) {
#if OREUI_BAKED_OFFSET != 0
    // ---- 编译期烘焙的绝对偏移优先：base + offset，一次命中，零扫描 ----
    {
        auto ranges = mapModuleRanges();
        uintptr_t base = 0;
        for (const auto& r : ranges) {
            if (!r.exec) continue;   // 第一个可执行段 = ELF 装载基址
            base = r.start;
            break;
        }
        if (base) {
            uintptr_t addr = base + (uintptr_t)(OREUI_BAKED_OFFSET);
            LOGI("[Baked] base=0x%lx + offset 0x%lx = 0x%lx",
                 (unsigned long)base, (unsigned long)(OREUI_BAKED_OFFSET), (unsigned long)addr);
            const uint32_t w0 = *reinterpret_cast<const uint32_t*>(addr);
            const bool prologue = (w0 & 0x3B000000u) == 0x29000000u ||   // stp
                                  (w0 & 0xFF8003FFu) == 0xD10003FFu ||   // sub sp
                                  (w0 & 0xFF8003FFu) == 0x910003FFu;     // add sp
            if (prologue) {
                const std::string detour =
                    g_loadedDetourType.empty() ? std::string("V1") : g_loadedDetourType;
                if (installTrusted(mod, addr, "baked-offset", detour)) {
                    LOGI("[Baked] hooked by offset; skipping signature scan.");
                    return true;
                }
            } else {
                LOGE("[Baked] offset 0x%lx w0=0x%08x is not a prologue; fallback to scan.",
                     (unsigned long)(OREUI_BAKED_OFFSET), w0);
            }
        } else {
            LOGE("[Baked] cannot locate libminecraftpe base; fallback to scan.");
        }
    }
#endif

    // 用户可能往 signatures.json 里加了自己的特征码，所以全量列表要合并内置的
    std::vector<std::string> all = loadSignatures();
#if !OREUI_NO_FALLBACK
    for (auto s : SIG_FALLBACK) {
        const std::string sig(s);
        if (std::find(all.begin(), all.end(), sig) == all.end()) all.push_back(sig);
    }
#endif
    if (all.empty() && !OREUI_ALLOW_RUNTIME_DERIVE) return false;

    // --------------------------------------------------------
    // 1) trusted 快速路径：直接按记录下来的 detour 挂钩，跳过 10s 验证
    // --------------------------------------------------------
    SigCache cache = readSigCache();
    if (g_bakedSigCount > 0) {
        // ★ 编译期已经给出确定的特征码+调用约定时，忽略旧缓存：
        //   缓存里可能存着上一次探针试错留下的 VANY，那是错的。
        LOGI("[Trusted] baked signature present; ignoring signatures.json cache.");
        cache.hasSig = false;
    }
    if (cache.hasSig && !cache.detour.empty()) {
        const std::string currentId = getMcVersionStr();
        const bool stale = !cache.mcId.empty() && !currentId.empty() &&
                           cache.mcId != currentId;

        if (stale) {
            LOGI("[Trusted] MC id changed (%s → %s). Discarding cached sig.",
                 cache.mcId.c_str(), currentId.c_str());
            g_loadedDetourType.clear();
        } else if (cache.detour != "V1" && cache.detour != "V10" &&
                   cache.detour != "VANY") {
            LOGE("[Trusted] Unknown detour '%s' in signatures.json. Rebuilding.",
                 cache.detour.c_str());
            g_loadedDetourType.clear();
        } else {
            uintptr_t addr = scanOutOfTime() ? 0 : ResolveSignature(mod, cache.firstSig.c_str());
            if (addr != 0) {
                LOGI("[Trusted] Cached sig matched at 0x%lx (detour=%s).",
                     addr, cache.detour.c_str());
                g_loadedDetourType = cache.detour;
                if (installAt(mod, addr, cache.firstSig, cache.detour, /*writeCache=*/false)) {
                    return true;
                }
                LOGI("[Trusted] Cached sig did not hook cleanly; falling back to full scan.");
            } else {
                LOGI("[Trusted] Cached sig no longer matches this build; full scan.");
            }
        }
    }

    // --------------------------------------------------------
    // 2) 全量扫描：缓存里的 sig（含用户自加的）+ 内置兜底
    //    ★ 无论 trusted 与否都走这里。旧实现把这一段包在 if (isTrusted) 里，
    //      而 mc_id 变化恰好会先把它置 false —— 于是在最需要它的场景
    //      （MC 升级后）整段被跳过，mod 直接失效且无法自愈。
    // --------------------------------------------------------
    LOGI("Full signature scan over %zu sigs...", all.size());

    for (size_t i = 0; i < all.size(); i++) {
        if (scanOutOfTime()) {
            LOGE("Scan time budget exhausted at sig[%zu/%zu].", i, all.size());
            return false;
        }
        uintptr_t addr = ResolveSignature(mod, all[i].c_str());
        if (addr == 0) continue;

        uint8_t* raw = (uint8_t*)addr;
        LOGI("Sig[%zu] matched at 0x%lx", i, addr);
        LOGI("  Bytes: %02X %02X %02X %02X %02X %02X %02X %02X"
             " %02X %02X %02X %02X %02X %02X %02X %02X",
             raw[0],  raw[1],  raw[2],  raw[3],
             raw[4],  raw[5],  raw[6],  raw[7],
             raw[8],  raw[9],  raw[10], raw[11],
             raw[12], raw[13], raw[14], raw[15]);

        const std::string prefer = g_loadedDetourType.empty() ? std::string("VANY")
                                                                : g_loadedDetourType;
        LOGI("Preferred detour for this build: %s", prefer.c_str());

        // ★ 烘焙特征码：地址和调用约定都已离线确定，直接挂钩（不探针）。
        if (i < g_bakedSigCount) {
            if (installTrusted(mod, addr, all[i], prefer)) {
                LOGI("Sig[%zu] (baked) installed; waiting for engine to call it.", i);
                return true;
            }
            LOGE("Sig[%zu] (baked) hook failed; falling back to probe path.", i);
        }

        if (installAt(mod, addr, all[i], prefer, /*writeCache=*/true)) {
            LOGI("Sig[%zu] installed and verified; signatures.json updated.", i);
            return true;
        }
    }

    LOGI("All signatures exhausted with both detours.");

    // --------------------------------------------------------
    // 3) 运行时自动推导（默认关闭）
    //    在设备内存里扫 .rodata/.text 找锚点引用，700MB 级 so 上要几十秒到
    //    几分钟才出结果 —— 用户体感就是"卡在启动界面"。
    //    正确做法是构建期推导：mcbeapk-update.mjs 打包前跑 drop-oreui-derive.mjs，
    //    把唯一特征码编译进 OREUI_BAKED_SIG。这里只在显式开启时兜底。
    // --------------------------------------------------------
    if (!OREUI_ALLOW_RUNTIME_DERIVE) {
        LOGE("[AutoDerive] disabled at compile time (no baked sig matched).");
        return false;
    }
    if (scanOutOfTime()) {
        LOGI("[AutoDerive] scan budget exhausted; extending for derivation.");
        g_scanDeadline = monotonicMs() + 25000;
    }
    const auto cands = deriveOreUiCandidates(mod);
    if (cands.empty()) {
        LOGI("[AutoDerive] no candidate derived.");
        return false;
    }

    const std::vector<AutoRange> ranges = mapModuleRanges();
    for (size_t i = 0; i < cands.size(); i++) {
        std::vector<uint32_t> words;
        std::vector<uint8_t> classes;
        scorePrologue(ranges, cands[i].addr, &words, &classes);
        std::string sig = buildPatternText(words, classes);
        const size_t hits = sig.empty() ? 0 : countPatternHits(ranges, sig);
        const bool cacheable = (hits == 1);
        LOGI("[AutoDerive] try #%zu 0x%lx score=%d hits=%zu cacheable=%d",
             i, cands[i].addr, cands[i].score, hits, (int)cacheable);
        LOGI("[AutoDerive] sig: %s", sig.c_str());
        if (sig.empty()) sig = "auto-derived";
        if (installAt(mod, cands[i].addr, sig, /*preferredDetour=*/"VANY", cacheable,
                      /*keepOnHold=*/i == 0)) {
            LOGI("[AutoDerive] hook installed via runtime derivation (#%zu).", i);
            return true;
        }
    }
    LOGI("[AutoDerive] all derived candidates failed.");
    return false;
}

// ------------------------------------------------------------
// Background thread
// ------------------------------------------------------------
static void* InjectionThread(void*) {
    LOGI("=== Background thread STARTED (tid=%d) ===", gettid());

    // ★ 即使引擎已在内存中，也要尽早装钩子：OreUi 的配置函数在启动早期
    //   就会被调用一次，晚装（旧实现等 500ms）就会整场错过 → 重启后 UI 仍
    //   是 OreUI。现在只等 20ms，钩子本身有 builtin 偏移 + 序言校验，无风险。
    LOGI("Waiting 20ms for MC self-initialization...");
    usleep(20 * 1000);

    const int MAX_WAIT = 30000, POLL = 100;
    int waited = 0;

    while (waited < MAX_WAIT) {
        ModuleInfo probe;
        if (findMinecraftSegment(probe)) {
            LOGI("Engine found at 0x%lx (%zu bytes) after %d ms",
                 probe.base, probe.size, waited);
            break;
        }
        if (waited % 1000 == 0) LOGI("Waiting... (%d ms)", waited);
        usleep(POLL * 1000);
        waited += POLL;
    }

    // ★ 钩子只有在游戏真正调用目标函数后才能验证，所以要给它时间。
    // 旧实现是固定 50 轮、每轮把全部特征码 x 两种 detour 各等 10 秒，
    // 最坏要跑两个多小时才打印失败。现在改成：扫一遍，失败后只有在
    // "引擎 r-x 段布局变了"（MC 懒加载了新段）时才重扫，并且全程有截止时间。
    const int64_t deadline = monotonicMs() + 180 * 1000; // 总共最多 3 分钟
    g_scanDeadline = deadline;

    std::vector<std::pair<uintptr_t, size_t>> lastLayout;
    int attempt = 0;

    while (monotonicMs() < deadline) {
        ModuleInfo fresh;
        if (!findMinecraftSegment(fresh)) {
            LOGE("Engine mapping disappeared, retrying.");
            usleep(500 * 1000);
            continue;
        }

        // 布局没变就不重扫（特征码不会自己变，重扫只是白等）
        if (!lastLayout.empty() && lastLayout == fresh.segments) {
            usleep(1000 * 1000);
            continue;
        }
        lastLayout = fresh.segments;

        attempt++;
        LOGI("=== Scan attempt %d over %zu r-x segment(s) ===",
             attempt, fresh.segments.size());

        if (tryInstallHook(fresh)) {
            LOGI("=== Hook installed on scan attempt %d ===", attempt);
            return nullptr;
        }
        usleep(500 * 1000);
    }

    LOGE("Gave up after %d scan attempt(s). No signature matched this MC build; "
         "a new signature is needed (edit signatures.json or update SIG_FALLBACK).",
         attempt);
    return nullptr;
}

// ------------------------------------------------------------
// Minecraft 运行日志抓取（logcat）
// ------------------------------------------------------------
static void* LogcatCaptureThread(void*) {
    LOGI("Logcat snapshot thread started.");

    std::string logPath = getConfigDir() + "minecraft_runtime.log";
    FILE* clear = fopen(logPath.c_str(), "w");
    if (clear) fclose(clear);

    pid_t pid = getpid();
    char pidStr[32];
    snprintf(pidStr, sizeof(pidStr), "%d", pid);

    std::string lastTimestamp; // 记录上次读到的最后一条时间戳

    for (int i = 0; i < 1500; i++) { // 最多 50 分钟
        int pipefd[2];
        if (pipe(pipefd) != 0) break;

        pid_t child = fork();
        if (child == 0) {
            close(pipefd[0]);
            dup2(pipefd[1], STDOUT_FILENO);
            dup2(pipefd[1], STDERR_FILENO);
            close(pipefd[1]);

            if (lastTimestamp.empty()) {
                // 第一次：取最近 200 条
                execl("/system/bin/logcat", "logcat",
                      "-d", "-v", "threadtime",
                      "-t", "200",
                      "--pid", pidStr,
                      "*:V", (char*)nullptr);
            } else {
                // 后续：只取比上次时间戳更新的条目
                // -T <timestamp> 表示从该时间戳开始输出
                execl("/system/bin/logcat", "logcat",
                      "-d", "-v", "threadtime",
                      "-T", lastTimestamp.c_str(),
                      "--pid", pidStr,
                      "*:V", (char*)nullptr);
            }
            _exit(127);
        }

        close(pipefd[1]);

        FILE* logFile = fopen(logPath.c_str(), "a");
        if (!logFile) {
            close(pipefd[0]);
            kill(child, SIGTERM);
            break;
        }

        // 先读到内存，同时提取最后一条的时间戳
        std::string lastLine;
        char buf[8192];
        ssize_t n;
        while ((n = read(pipefd[0], buf, sizeof(buf) - 1)) > 0) {
            buf[n] = '\0';

            // 追加写入文件
            fputs(buf, logFile);
            fflush(logFile);

            // 提取最后一行用于下次时间戳
            char* line = buf;
            while (char* nl = strchr(line, '\n')) {
                *nl = '\0';
                lastLine = line;
                line = nl + 1;
            }
            // 剩余没换行的部分也记下来
            if (*line != '\0') lastLine = line;
        }

        fclose(logFile);
        close(pipefd[0]);

        int status;
        waitpid(child, &status, 0);

        // 从最后一行提取时间戳
        // logcat threadtime 格式: "05-16 20:44:58.408 13644 13737 E TAG : msg"
        // 时间戳就是 "05-16 20:44:58.408"
        if (!lastLine.empty() && lastLine.size() > 18) {
            // 格式: "MM-DD HH:MM:SS.mmm"
            std::string candidate = lastLine.substr(0, 18);
            if (candidate[2] == '-' && candidate[5] == ' ' && candidate[8] == ':') {
                lastTimestamp = candidate;
            }
        }

        usleep(2000 * 1000); // 每 2 秒一次
    }

    LOGI("Logcat snapshot thread stopped.");
    return nullptr;
}

// ------------------------------------------------------------
// Native Crash 信号捕获
// ------------------------------------------------------------
static struct sigaction g_oldSigSegv;
static struct sigaction g_oldSigAbrt;
static struct sigaction g_oldSigBus;

// ★ 崩溃日志里必须能看出是哪个变体、哪个游戏版本。
//   两个 so 的日志混在一起时，靠 Type 行区分，不然会把依赖版的
//   preloader 崩溃误当成独立版的 hook 问题。
//   （kModVariant 在文件顶部定义）

static const char* sigToStr(int sig) {
    switch (sig) {
        case SIGSEGV: return "SIGSEGV (Segmentation Fault)";
        case SIGABRT: return "SIGABRT (Abort)";
        case SIGBUS:  return "SIGBUS (Bus Error)";
        default:      return "Unknown Signal";
    }
}

// ------------------------------------------------------------
// 崩溃现场回溯
// ------------------------------------------------------------
// 为什么不用 _Unwind_Backtrace：
//   它从**信号处理器自己的栈帧**开始往上走，拿到的全是 handler 和
//   信号 trampoline，真正的崩溃调用链在它下方，看不到。而且 libunwind
//   内部会加锁，崩在加载器里时容易死锁。
//
// 这里改用 AArch64 帧指针链：x29 指向 [prev_fp, lr] 两字，顺着走就能
// 还原调用链。关键是不能盲读 —— 帧指针可能是坏的，直接解引用会二次
// 崩溃。所以先把 /proc/self/maps 读进静态缓冲区，每次读内存前确认
// 目标地址确实落在一个可读映射里。
static char g_mapsBuf[96 * 1024];

struct MapRange { uintptr_t start, end; };
static MapRange g_ranges[2048];
static int g_rangeCount = 0;

static void captureMaps() {
    g_mapsBuf[0] = '\0';
    g_rangeCount = 0;

    int fd = open("/proc/self/maps", O_RDONLY);
    if (fd < 0) return;

    size_t used = 0;
    while (used < sizeof(g_mapsBuf) - 1) {
        const ssize_t n = read(fd, g_mapsBuf + used, sizeof(g_mapsBuf) - 1 - used);
        if (n <= 0) break;
        used += (size_t)n;
    }
    g_mapsBuf[used] = '\0';
    close(fd);
}

static uintptr_t hexToU64(const char*& p) {
    uintptr_t v = 0;
    while (true) {
        const char c = *p;
        int d;
        if (c >= '0' && c <= '9')      d = c - '0';
        else if (c >= 'a' && c <= 'f') d = c - 'a' + 10;
        else if (c >= 'A' && c <= 'F') d = c - 'A' + 10;
        else break;
        v = (v << 4) | (uintptr_t)d;
        ++p;
    }
    return v;
}

// 收集所有可读段（第 2 列含 'r'）以及每个模块的最低基址
static void buildRanges() {
    g_rangeCount = 0;
    const char* p = g_mapsBuf;

    while (*p && g_rangeCount < (int)(sizeof(g_ranges) / sizeof(g_ranges[0]))) {
        const char* lineEnd = p;
        while (*lineEnd && *lineEnd != '\n') ++lineEnd;

        const char* q = p;
        const uintptr_t start = hexToU64(q);
        if (*q == '-') {
            ++q;
            const uintptr_t end = hexToU64(q);
            if (q + 1 < lineEnd && q[0] == ' ' && q[1] == 'r' && end > start) {
                g_ranges[g_rangeCount].start = start;
                g_ranges[g_rangeCount].end = end;
                ++g_rangeCount;
            }
        }
        p = (*lineEnd == '\n') ? lineEnd + 1 : lineEnd;
    }
}

static bool isReadable(uintptr_t addr, size_t len) {
    for (int i = 0; i < g_rangeCount; ++i) {
        if (addr >= g_ranges[i].start && addr + len <= g_ranges[i].end)
            return true;
    }
    return false;
}

// 把地址翻成 "模块名+偏移"。偏移相对模块加载基址（该模块所有映射里
// 最低的 start），这样换一次启动、ASLR 变了也能直接比对。
static bool resolveAddr(uintptr_t addr, char* out, size_t outSz) {
    if (g_mapsBuf[0] == '\0') return false;

    const char* p = g_mapsBuf;
    while (*p) {
        const char* lineEnd = p;
        while (*lineEnd && *lineEnd != '\n') ++lineEnd;

        const char* q = p;
        const uintptr_t start = hexToU64(q);
        if (*q == '-') {
            ++q;
            const uintptr_t end = hexToU64(q);

            if (addr >= start && addr < end) {
                // 跳过 perms / offset / dev / inode，找以 '/' 开头的路径
                const char* r = q;
                int fields = 0;
                while (r < lineEnd && fields < 4) {
                    while (r < lineEnd && *r == ' ') ++r;
                    while (r < lineEnd && *r != ' ' && *r != '\n') ++r;
                    ++fields;
                }
                while (r < lineEnd && *r == ' ') ++r;

                if (r >= lineEnd || *r != '/') {
                    snprintf(out, outSz, "[anon 0x%lX]",
                             (unsigned long)(addr - start));
                    return true;
                }

                const char* base = r;
                for (const char* s = r; s < lineEnd; ++s)
                    if (*s == '/') base = s + 1;
                const size_t nameLen = (size_t)(lineEnd - base);

                char want[56];
                const size_t copyLen = nameLen > 48 ? 48 : nameLen;
                memcpy(want, base, copyLen);
                want[copyLen] = '\0';

                // 找同名模块的最低 start 作为加载基址
                uintptr_t moduleBase = start;
                for (const char* s = g_mapsBuf; *s; ) {
                    const char* le = s;
                    while (*le && *le != '\n') ++le;

                    const char* t = s;
                    const uintptr_t st = hexToU64(t);
                    if (*t == '-') {
                        ++t;
                        (void)hexToU64(t);
                        const char* rr = t;
                        int f2 = 0;
                        while (rr < le && f2 < 4) {
                            while (rr < le && *rr == ' ') ++rr;
                            while (rr < le && *rr != ' ' && *rr != '\n') ++rr;
                            ++f2;
                        }
                        while (rr < le && *rr == ' ') ++rr;
                        if (rr < le && *rr == '/') {
                            const char* b2 = rr;
                            for (const char* x = rr; x < le; ++x)
                                if (*x == '/') b2 = x + 1;
                            if ((size_t)(le - b2) == copyLen &&
                                memcmp(b2, want, copyLen) == 0 && st < moduleBase)
                                moduleBase = st;
                        }
                    }
                    s = (*le == '\n') ? le + 1 : le;
                }

                snprintf(out, outSz, "%s+0x%lX", want,
                         (unsigned long)(addr - moduleBase));
                return true;
            }
        }
        p = (*lineEnd == '\n') ? lineEnd + 1 : lineEnd;
    }
    return false;
}

// AArch64 帧指针链：x29 -> [prev_fp, lr]
static int captureFrames(uintptr_t fp, uintptr_t lr, uintptr_t* pcs, int maxPcs) {
    int n = 0;
    if (lr) pcs[n++] = lr;

    int guard = 0;
    while (fp && n < maxPcs && guard++ < 256) {
        if (!isReadable(fp, 16)) break;

        const uintptr_t prev = *(const uintptr_t*)fp;
        const uintptr_t ret  = *(const uintptr_t*)(fp + 8);

        if (ret) {
            if (n == 0 || pcs[n - 1] != ret) pcs[n++] = ret;
        }
        if (prev <= fp) break;    // 链断了或者成环
        fp = prev;
    }
    return n;
}

// ★ 栈扫描兜底。
//   帧指针链只在"目标代码保留了 x29"时才完整。游戏本体和
//   libpreloader.so 都是第三方编译的，很可能省掉了帧指针 —— 那样上面
//   那条链只能拿到一两帧就断，恰好是我们最需要调用链的场合。
//   这里再扫一遍栈：凡是落在某个可执行映射里的、且按 4 字节对齐的值，
//   都有可能是返回地址。会有误报，所以放在帧链结果之后单独标注，
//   并且只保留帧链没覆盖到的。
struct ExecRange { uintptr_t start, end; };

static int collectExecRanges(ExecRange* out, int maxOut) {
    int n = 0;
    const char* p = g_mapsBuf;
    while (*p && n < maxOut) {
        const char* lineEnd = p;
        while (*lineEnd && *lineEnd != '\n') ++lineEnd;

        const char* q = p;
        const uintptr_t start = hexToU64(q);
        if (*q == '-') {
            ++q;
            const uintptr_t end = hexToU64(q);
            // perms 形如 "r-xp"：第二位可读、第三位可执行
            if (q + 3 < lineEnd && q[1] == 'r' && q[2] == '-' && q[3] == 'x') {
                out[n].start = start;
                out[n].end = end;
                ++n;
            }
        }
        p = (*lineEnd == '\n') ? lineEnd + 1 : lineEnd;
    }
    return n;
}

static int scanStack(uintptr_t sp, uintptr_t* pcs, int maxPcs,
                     const uintptr_t* known, int knownCount) {
    if (!sp) return 0;

    // ★ 用 static：这里跑在信号处理器里，栈空间可能已经被崩溃现场占满，
    //   再往栈上放 8KB 数组有溢出风险。
    static ExecRange execs[512];
    const int nExec = collectExecRanges(execs, 512);
    if (nExec == 0) return 0;

    // 从栈顶往上扫一段。64KB 足够覆盖常规调用深度，再多只是拖慢崩溃
    // 处理、增加误报。
    const size_t words = 8192;
    int n = 0;

    for (size_t i = 0; i < words && n < maxPcs; ++i) {
        const uintptr_t slot = sp + i * 8;
        if (!isReadable(slot, 8)) break;

        const uintptr_t v = *(const uintptr_t*)slot;
        if (v < 0x1000) continue;

        bool exec = false;
        for (int k = 0; k < nExec; ++k) {
            if (v >= execs[k].start && v < execs[k].end) { exec = true; break; }
        }
        if (!exec) continue;

        bool dup = false;
        for (int k = 0; k < knownCount; ++k)
            if (known[k] == v) { dup = true; break; }
        for (int k = 0; k < n; ++k)
            if (pcs[k] == v) { dup = true; break; }
        if (dup) continue;

        pcs[n++] = v;
    }
    return n;
}



static void crashSignalHandler(int sig, siginfo_t* info, void* ucontext) {
    // ★ 全程只用 async-signal-safe 函数：open / write / snprintf / close
    if (g_crashLogPath[0] == '\0') goto reraise;

    {
        int fd = open(g_crashLogPath, O_WRONLY | O_CREAT | O_APPEND, 0644);
        if (fd >= 0) {
            char buf[2048];
            int len;

            ucontext_t* uc = (ucontext_t*)ucontext;
            uintptr_t pc  = (uintptr_t)uc->uc_mcontext.pc;

            len = snprintf(buf, sizeof(buf),
                "\n========================================\n"
                "[NATIVE CRASH] %s\n"
                "Type          : %s\n"
                "MC version    : %s\n"
                "Fault address : %p\n"
                "Signal code   : %d\n"
                "PID           : %d\n"
                "PC            : 0x%lx\n"
                "========================================\n",
                sigToStr(sig),
                kModVariant,
                g_mcVersion[0] ? g_mcVersion : "unknown",
                info->si_addr,
                info->si_code,
                getpid(),
                (unsigned long)pc
            );
            write(fd, buf, len);

            // ARM64 通用寄存器 X0-X30
            for (int i = 0; i < 31; i++) {
                len = snprintf(buf, sizeof(buf), "X%-2d: 0x%016lx\n",
                               i, (unsigned long)uc->uc_mcontext.regs[i]);
                write(fd, buf, len);
            }
            // SP / LR
            len = snprintf(buf, sizeof(buf),
                           "SP : 0x%016lx\nLR : 0x%016lx\n",
                           (unsigned long)uc->uc_mcontext.sp,
                           (unsigned long)uc->uc_mcontext.regs[30]);
            write(fd, buf, len);

            // ★ 回溯栈。寄存器只能告诉我们"崩在哪条指令"，
            //   看不出"是谁调过来的" —— 定位依赖版 preloader 崩溃时
            //   最缺的就是这条调用链。
            captureMaps();
            buildRanges();

            uintptr_t pcs[48];
            const int nFrames = captureFrames((uintptr_t)uc->uc_mcontext.regs[29],
                                              (uintptr_t)uc->uc_mcontext.regs[30],
                                              pcs, 40);

            static const char kBtHead[] = "\n--- backtrace (module+offset) ---\n";
            write(fd, kBtHead, sizeof(kBtHead) - 1);

            for (int i = 0; i < nFrames; ++i) {
                char where[128];
                if (!resolveAddr(pcs[i], where, sizeof(where)))
                    snprintf(where, sizeof(where), "0x%lX", (unsigned long)pcs[i]);

                len = snprintf(buf, sizeof(buf), "#%-2d %s\n", i, where);
                write(fd, buf, len);
            }

            // 帧链断了（第三方 so 没保留 x29）时用栈扫描补一段。
            // 这部分是"可能"的返回地址，会有误报，所以单独标明。
            if (nFrames < 6) {
                uintptr_t extra[16];
                const int nExtra = scanStack((uintptr_t)uc->uc_mcontext.sp,
                                             extra, 16, pcs, nFrames);
                if (nExtra > 0) {
                    static const char kScanHead[] =
                        "--- stack scan (heuristic, frame pointer chain broke early) ---\n";
                    write(fd, kScanHead, sizeof(kScanHead) - 1);

                    for (int i = 0; i < nExtra; ++i) {
                        char where[128];
                        if (!resolveAddr(extra[i], where, sizeof(where)))
                            snprintf(where, sizeof(where), "0x%lX",
                                     (unsigned long)extra[i]);

                        len = snprintf(buf, sizeof(buf), " ?%-2d %s\n", i, where);
                        write(fd, buf, len);
                    }
                }
            }

            static const char kBtTail[] = "--- end backtrace ---\n";
            write(fd, kBtTail, sizeof(kBtTail) - 1);

            close(fd);
        }
    }

reraise:
    switch (sig) {
        case SIGSEGV: sigaction(SIGSEGV, &g_oldSigSegv, nullptr); break;
        case SIGABRT: sigaction(SIGABRT, &g_oldSigAbrt, nullptr); break;
        case SIGBUS:  sigaction(SIGBUS,  &g_oldSigBus,  nullptr); break;
    }
    raise(sig);
}

static void installCrashHandlers() {
    // ★ 在安装前把路径存进 char[]，信号处理器里不能用 std::string
    std::string path = getConfigDir() + "crash_native.log";
    snprintf(g_crashLogPath, sizeof(g_crashLogPath), "%s", path.c_str());

    struct sigaction sa;
    memset(&sa, 0, sizeof(sa));
    sa.sa_sigaction = crashSignalHandler;
    sa.sa_flags     = SA_SIGINFO | SA_RESETHAND; // ★ 崩一次就自动恢复默认，让系统生成 tombstone
    sigemptyset(&sa.sa_mask);

    sigaction(SIGSEGV, &sa, &g_oldSigSegv);
    sigaction(SIGABRT, &sa, &g_oldSigAbrt);
    sigaction(SIGBUS,  &sa, &g_oldSigBus);

    LOGI("Crash handler installed. Log: %s", g_crashLogPath);
}

// ------------------------------------------------------------
// Constructor
#ifndef OREUI_OPT_PROBE
#define OREUI_OPT_PROBE 0
#endif

#if OREUI_OPT_PROBE
// ------------------------------------------------------------
// Option 探针（诊断）：直接读 option registry 的值单元
// 1.26.70 布局（文件偏移 == VA，第一个 PT_LOAD vaddr=0）：
//   ORE_UI_ENTRY_FLOW                    值 @ 0x13a54620
//   ORE_UI_ENTRY_FLOW_LAST_KNOWN_STATE   值 @ 0x13a54630
//   PLAY_SCREEN_WORLD_LAYOUT_MODE        值 @ 0x13a547b0
// ------------------------------------------------------------
static void dumpOptCell(const char* tag, uintptr_t base, uintptr_t va) {
    const uintptr_t addr = base + va;
    unsigned char buf[24];
    if (!isAddrReadable((const void*)addr)) {
        LOGI("[OPT] %s va=0x%lx unreadable", tag, (unsigned long)va);
        return;
    }
    memcpy(buf, (const void*)addr, sizeof(buf));

    uint64_t p = 0, sz = 0, cap = 0;
    memcpy(&p, buf, 8);
    memcpy(&sz, buf + 8, 8);
    memcpy(&cap, buf + 16, 8);

    char plain[80];
    memset(plain, 0, sizeof(plain));
    if (p > 0x10000 && sz > 0 && sz < 72 && isAddrReadable((const void*)p)) {
        memcpy(plain, (const void*)p, (size_t)sz);
        for (size_t i = 0; i < sz && i < sizeof(plain) - 1; i++) {
            unsigned char c = (unsigned char)plain[i];
            if (c < 0x20 || c > 0x7e) plain[i] = '.';
        }
    }
    LOGI("[OPT] %s va=0x%lx ptr=0x%llx size=%llu cap=0x%llx text=%s",
         tag, (unsigned long)va, (unsigned long long)p, (unsigned long long)sz,
         (unsigned long long)cap, plain);
}

static void dumpOpenFiles() {
    DIR* d = opendir("/proc/self/fd");
    if (!d) { LOGI("[FD] opendir failed"); return; }
    struct dirent* e;
    char path[512], tgt[512];
    while ((e = readdir(d)) != nullptr) {
        if (e->d_name[0] == '.') continue;
        snprintf(path, sizeof(path), "/proc/self/fd/%s", e->d_name);
        ssize_t n = readlink(path, tgt, sizeof(tgt) - 1);
        if (n <= 0) continue;
        tgt[n] = 0;
        if (strstr(tgt, "socket") || strstr(tgt, "pipe") || strstr(tgt, "anon_inode")) continue;
        LOGI("[FD] %s -> %s", e->d_name, tgt);
    }
    closedir(d);
}

static void dumpTree(const char* root, int depth) {
    if (depth <= 0) return;
    DIR* d = opendir(root);
    if (!d) { LOGI("[TREE] cannot open %s", root); return; }
    struct dirent* e;
    while ((e = readdir(d)) != nullptr) {
        if (e->d_name[0] == '.') continue;
        char child[512];
        snprintf(child, sizeof(child), "%s/%s", root, e->d_name);
        if (e->d_type == DT_DIR) {
            LOGI("[TREE] DIR  %s", child);
            dumpTree(child, depth - 1);
        } else if (e->d_type == DT_REG) {
            LOGI("[TREE] FILE %s", child);
        }
    }
    closedir(d);
}

static void dumpDataHints() {
    const char* paths[] = {
        "/storage/emulated/0/Android/data/com.mojang.minecraftpey/files/games/com.mojang/minecraftpe/options.txt",
        "/storage/emulated/0/games/com.mojang/minecraftpe/options.txt",
        "/data/data/com.mojang.minecraftpey/files/games/com.mojang/minecraftpe/options.txt",
        "/data/user/0/com.mojang.minecraftpey/files/games/com.mojang/minecraftpe/options.txt",
    };
    for (const char* p : paths) {
        FILE* f = fopen(p, "r");
        if (f) { LOGI("[PATH] EXISTS %s", p); fclose(f); }
        else   { LOGI("[PATH] missing %s", p); }
    }
}

static void* OptionProbeThread(void*) {
    ModuleInfo mod;
    for (int i = 0; i < 300; i++) {
        if (findMinecraftSegment(mod) && mod.base) break;
        usleep(200 * 1000);
    }
    if (!mod.base) { LOGI("[OPT] engine base not found"); return nullptr; }
    LOGI("[OPT] engine base = 0x%lx", (unsigned long)mod.base);

    static const int kWait[] = {2, 8, 15, 25, 40, 60, 90, 120};
    int prev = 0;
    for (int w : kWait) {
        usleep((useconds_t)(w - prev) * 1000 * 1000);
        prev = w;
        LOGI("[OPT] ===== t=%ds =====", w);
        if (w == 8) {
            dumpOpenFiles();
            dumpDataHints();
            char root[256];
            {
                char cwd[512];
                ssize_t n = readlink("/proc/self/cwd", cwd, sizeof(cwd) - 1);
                if (n > 0) { cwd[n] = 0; LOGI("[CWD] %s", cwd); }
            }
            snprintf(root, sizeof(root), "/data/data/%s", packageName.c_str());
            dumpTree(root, 5);
            snprintf(root, sizeof(root),
                     "/storage/emulated/0/Android/data/%s/files/games/com.mojang",
                     packageName.c_str());
            dumpTree(root, 3);
        }
        dumpOptCell("ORE_UI_ENTRY_FLOW", mod.base, 0x13a54620);
        dumpOptCell("ORE_UI_ENTRY_FLOW_LAST_KNOWN_STATE", mod.base, 0x13a54630);
        dumpOptCell("PLAY_SCREEN_WORLD_LAYOUT_MODE", mod.base, 0x13a547b0);
        dumpOptCell("DO_NOT_SHOW_STORAGE_LOW_WARNING", mod.base, 0x13a54610);
        dumpOptCell("EMOTE_CHAT_ENABLED", mod.base, 0x13a54650);
    }
    return nullptr;
}

#endif // OREUI_OPT_PROBE

// ------------------------------------------------------------

// ------------------------------------------------------------
// EntryFlow hook (26.70+): main-menu OreUI master switch
//   EntryFlow::evaluateOreUIEntryFlow(out, services, flight, options, str)
//   out+0x08 = result enum: 0 = no OreUI, 2 = forced path
//   force value read from entryflow.txt (-1 = log only)
// ------------------------------------------------------------
#ifndef OREUI_ENTRYFLOW_OFFSET
#define OREUI_ENTRYFLOW_OFFSET 0
#endif

static void* (*g_efOrig)(void*, void*, void*, void*, void*) = nullptr;
static std::atomic<int> g_efCalls{0};

static int g_efForceVec[4] = {-2, -2, -2, -2};   // -2 = 不改

static void efReadForce() {
    std::string path = getConfigDir() + "entryflow.txt";
    FILE* fp = fopen(path.c_str(), "r");
    if (!fp) {
        LOGI("[EF] no entryflow.txt -> log only");
        return;
    }
    int a = -2, b = -2, c = -2, d = -2;
    const int n = fscanf(fp, "%d,%d,%d,%d", &a, &b, &c, &d);
    fclose(fp);
    if (n >= 1) g_efForceVec[0] = a;
    if (n >= 2) g_efForceVec[1] = b;
    if (n >= 3) g_efForceVec[2] = c;
    if (n >= 4) g_efForceVec[3] = d;
    LOGI("[EF] force vec = %d,%d,%d,%d", g_efForceVec[0], g_efForceVec[1],
         g_efForceVec[2], g_efForceVec[3]);
}

static void efDetour(void* out, void* a1, void* a2, void* a3, void* a4) {
    if (g_efOrig) g_efOrig(out, a1, a2, a3, a4);

    const int n = g_efCalls.fetch_add(1);
    char* p = reinterpret_cast<char*>(out);
    if (p) {
        int r8  = *reinterpret_cast<volatile int*>(p + 0x8);
        int r12 = *reinterpret_cast<volatile int*>(p + 0xc);
        unsigned char b16 = *reinterpret_cast<volatile unsigned char*>(p + 0x10);
        unsigned char b14 = *reinterpret_cast<volatile unsigned char*>(p + 0x14);
        if (n < 16)
            LOGI("[EF] #%d res=%d(+8) f12=%d(+12) b16=%u b14=%u", n, r8, r12, b16, b14);
        if (g_efForceVec[0] > -2) *reinterpret_cast<volatile int*>(p + 0x8) = g_efForceVec[0];
        if (g_efForceVec[1] > -2) *reinterpret_cast<volatile int*>(p + 0xc) = g_efForceVec[1];
        if (g_efForceVec[2] > -2) *reinterpret_cast<volatile unsigned char*>(p + 0x10) = (unsigned char)g_efForceVec[2];
        if (g_efForceVec[3] > -2) *reinterpret_cast<volatile unsigned char*>(p + 0x14) = (unsigned char)g_efForceVec[3];
        if (n < 16) LOGI("[EF] applied force vec");
    }
}

static void* efThread(void*) {
    ModuleInfo mod;
    for (int i = 0; i < 160; i++) {
        if (findMinecraftSegment(mod) && mod.base) break;
        usleep(250 * 1000);
    }
    if (!mod.base) { LOGE("[EF] engine module not found, skip"); return nullptr; }

    const uintptr_t addr = mod.base + static_cast<uintptr_t>(OREUI_ENTRYFLOW_OFFSET);
    efReadForce();

    const uint32_t* w = reinterpret_cast<const uint32_t*>(addr);
    LOGI("[EF] base=0x%lx target=0x%lx words: %08x %08x %08x %08x",
         (unsigned long)mod.base, (unsigned long)addr, w[0], w[1], w[2], w[3]);

    const int rc = DobbyHook(reinterpret_cast<void*>(addr),
                             reinterpret_cast<void*>(efDetour),
                             reinterpret_cast<void**>(&g_efOrig));
    LOGI("[EF] DobbyHook rc=%d orig=%p", rc, (void*)g_efOrig);
    return nullptr;
}


// ------------------------------------------------------------
// 一次性探针：找 oreui_entry_flow 持久化状态存在哪个文件
// ------------------------------------------------------------
static void efScanFile(const char* path) {
    struct stat st{};
    if (stat(path, &st) != 0) return;
    if (!S_ISREG(st.st_mode)) return;
    LOGI("[EFS] file %s size=%lld", path, (long long)st.st_size);
    if (st.st_size <= 0 || st.st_size > (2 << 20)) return;

    FILE* fp = fopen(path, "rb");
    if (!fp) return;
    char* buf = (char*)malloc((size_t)st.st_size + 1);
    if (!buf) { fclose(fp); return; }
    const size_t got = fread(buf, 1, (size_t)st.st_size, fp);
    fclose(fp);
    buf[got] = '\0';

    for (const char* needle : {"oreui_entry_flow", "ORE_UI_ENTRY_FLOW"}) {
        for (size_t i = 0; i + 8 < got; i++) {
            if (buf[i] != needle[0]) continue;
            if (memcmp(buf + i, needle, strlen(needle)) != 0) continue;
            char ctx[120];
            size_t start = i > 40 ? i - 40 : 0;
            size_t len = 0;
            while (len < sizeof(ctx) - 1 && start + len < got && len < 100) {
                char c = buf[start + len];
                ctx[len] = (c == '\n' || c == '\r') ? ' ' : (c >= 0x20 && c < 0x7f ? c : '.');
                len++;
            }
            ctx[len] = '\0';
            LOGI("[EFS] HIT %s @%zu: %s", path, i, ctx);
            break;
        }
    }
    free(buf);
}

static void efScanDir(const char* dir, int depth) {
    DIR* d = opendir(dir);
    if (!d) return;
    struct dirent* e;
    while ((e = readdir(d)) != nullptr) {
        if (e->d_name[0] == '.') continue;
        char path[512];
        snprintf(path, sizeof(path), "%s/%s", dir, e->d_name);
        struct stat st{};
        if (stat(path, &st) != 0) continue;
        if (S_ISDIR(st.st_mode)) {
            if (depth > 0) efScanDir(path, depth - 1);
        } else {
            efScanFile(path);
        }
    }
    closedir(d);
}

static void* efStateThread(void*) {
    usleep(3 * 1000 * 1000);
    const std::string pkg = packageName.empty() ? getPackageName() : packageName;
    static const char* roots[] = {"files", "shared_prefs", "databases", "no_backup"};
    for (const char* r : roots) {
        char path[256];
        snprintf(path, sizeof(path), "/data/data/%s/%s", pkg.c_str(), r);
        LOGI("[EFS] scan %s", path);
        efScanDir(path, 5);
    }
    LOGI("[EFS] done");
    return nullptr;
}


// ============================================================
// OreUI 路由配置表：运行时扫描（OREUI_MAP_SCAN）
//   26.70 实测：配置表是 0x28 步长的连续数组，每个元素：
//     +0x00 std::string name（SSO）
//     +0x18 bool enabled（1=保留 OreUI，0=禁用）
//   不依赖任何函数地址：直接在堆里找"连续的 0x28 数组"，
//   找到后把开关写成 0（禁用）→ 引擎回退到旧版界面。
// ============================================================
#ifndef OREUI_MAP_SCAN
#define OREUI_MAP_SCAN 0
#endif

#if OREUI_MAP_SCAN

static std::atomic<int> g_mapMode{2};      // 2 = 只记录不改
static std::string      g_mapOnly;
static std::string      g_mapSkip;

// ---- 自带一套 maps 读取（不依赖诊断开关）----
struct MsRange { uintptr_t s, e; bool r, w; char name[48]; };
static std::vector<MsRange> g_msMaps;

static void msRefreshMaps() {
    g_msMaps.clear();
    FILE* fp = fopen("/proc/self/maps", "r");
    if (!fp) return;
    char line[512];
    while (fgets(line, sizeof(line), fp)) {
        uintptr_t s = 0, e = 0;
        char perm[8] = {0};
        if (sscanf(line, "%lx-%lx %7s", &s, &e, perm) != 3) continue;
        MsRange r{};
        r.s = s; r.e = e;
        r.r = perm[0] == 'r';
        r.w = perm[1] == 'w';
        if (const char* p = strchr(line, '/')) {
            size_t n = strcspn(p, "\n");
            if (n >= sizeof(r.name)) n = sizeof(r.name) - 1;
            memcpy(r.name, p, n);
        }
        g_msMaps.push_back(r);
    }
    fclose(fp);
}

static bool msReadable(uintptr_t a, size_t n = 1) {
    if (a < 4096) return false;
    for (const auto& r : g_msMaps)
        if (a >= r.s && a < r.e) return r.r && (a + n <= r.e);
    return false;
}

// ---- 本线程的段错误保护（扫描他人堆区可能撞上刚 munmap 的页）----
static thread_local sigjmp_buf t_scanJmp;
static thread_local volatile bool t_inScan = false;
static struct sigaction g_oldSegv;
static struct sigaction g_oldBus;

static void scanSegvHandler(int sig, siginfo_t* si, void* uc) {
    if (t_inScan) {
        t_inScan = false;
        siglongjmp(t_scanJmp, 1);
    }
    struct sigaction* old = (sig == SIGBUS) ? &g_oldBus : &g_oldSegv;
    if (old->sa_flags & SA_SIGINFO) {
        if (old->sa_sigaction) old->sa_sigaction(sig, si, uc);
    } else if (old->sa_handler && old->sa_handler != SIG_DFL && old->sa_handler != SIG_IGN) {
        old->sa_handler(sig);
    }
    signal(sig, SIG_DFL);
    raise(sig);
}

static void mapReadMode() {
    const std::string path = getConfigDir() + "mapmode.txt";
    FILE* fp = fopen(path.c_str(), "r");
    g_mapOnly.clear();
    g_mapSkip.clear();
    if (!fp) { g_mapMode.store(2); LOGI("[MS] no mapmode.txt -> log only"); return; }
    char buf[512];
    if (!fgets(buf, sizeof(buf), fp)) buf[0] = 0;
    fclose(fp);
    std::string t(buf);
    while (!t.empty() && (t.back() == '\n' || t.back() == '\r' || t.back() == ' ')) t.pop_back();
    if (t.rfind("only:", 0) == 0) { g_mapMode.store(3); g_mapOnly = t.substr(5); }
    else if (t.rfind("skip:", 0) == 0) { g_mapMode.store(4); g_mapSkip = t.substr(5); }
    else if (!t.empty() && (t[0] == '0' || t[0] == '1')) g_mapMode.store(t[0] - '0');
    else g_mapMode.store(2);
    LOGI("[MS] mode=%d only=%s skip=%s", g_mapMode.load(), g_mapOnly.c_str(), g_mapSkip.c_str());
}

static bool listHas(const std::string& list, const std::string& key) {
    if (list.empty()) return false;
    size_t p = 0;
    while (p <= list.size()) {
        size_t q = list.find(',', p);
        if (q == std::string::npos) q = list.size();
        if (q > p && list.compare(p, q - p, key) == 0) return true;
        p = q + 1;
    }
    return false;
}

// 严格的路由名形态：/a-z0-9/-/:?  至少 4 字符
static bool looksLikeRoute(const std::string& k) {
    if (k.size() < 4 || k[0] != '/') return false;
    for (char c : k) {
        if (c == '/' || c == '-' || c == ':' || c == '?' || c == '_' || c == '.' ||
            (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9')) continue;
        return false;
    }
    return true;
}

// 扫描一个内存区间，找出所有"短字符串以 '/' 开头、且 +0x18 处是 bool"的条目
static void scanSsoRange(uintptr_t s, uintptr_t e, std::map<uintptr_t, std::string>& out) {
    uintptr_t a = s;
    while (a + 2 < e) {
        const void* hit = memchr((const void*)a, '/', (size_t)(e - a - 1));
        if (!hit) return;
        const uintptr_t hp = (uintptr_t)hit;
        a = hp + 1;

        if (hp < 0x20 || hp + 24 > e) continue;
        const unsigned char lb = *reinterpret_cast<const unsigned char*>(hp - 1);
        if (lb & 1) continue;                       // long-string 标志，跳过
        const size_t len = lb >> 1;
        if (len < 4 || len > 22) continue;
        if (hp + len > e) continue;

        const char* c = reinterpret_cast<const char*>(hp);
        bool ok = true;
        for (size_t i = 0; i < len; i++) {
            unsigned char ch = (unsigned char)c[i];
            if (ch < 0x21 || ch > 0x7e || ch == '\\') { ok = false; break; }
        }
        if (!ok) continue;

        const uintptr_t entry = hp - 1;             // 长度字节所在位置 = 元素起点
        if (!msReadable(entry, 0x20)) continue;
        const unsigned char val = *reinterpret_cast<const unsigned char*>(entry + 0x18);
        if (val > 1) continue;

        std::string key(c, len);
        if (!looksLikeRoute(key)) continue;
        out[entry] = key;
    }
}

// 在候选集合里找最长的 0x28 连续链
static bool findVectorChain(const std::map<uintptr_t, std::string>& cands,
                            std::vector<uintptr_t>& chain) {
    chain.clear();
    uintptr_t bestStart = 0;
    size_t bestLen = 0;
    for (const auto& kv : cands) {
        size_t len = 0;
        uintptr_t cur = kv.first;
        while (cands.count(cur)) { len++; cur += 0x28; }
        if (len > bestLen) { bestLen = len; bestStart = kv.first; }
    }
    if (bestLen < 8) return false;
    uintptr_t cur = bestStart;
    while (chain.size() < bestLen) { chain.push_back(cur); cur += 0x28; }
    return true;
}

static int applyChain(const std::map<uintptr_t, std::string>& cands,
                      const std::vector<uintptr_t>& chain,
                      const std::vector<std::string>& names) {
    const int mode = g_mapMode.load();
    if (mode == 2) return 0;
    int changed = 0;
    for (size_t k = 0; k < chain.size(); k++) {
        const uintptr_t entry = chain[k];
        bool want = true;
        unsigned char target = (mode == 0) ? 0 : 1;
        if (mode == 3) want = listHas(g_mapOnly, names[k]);
        else if (mode == 4) want = !listHas(g_mapSkip, names[k]);
        if (!want) continue;
        if (!msReadable(entry + 0x18, 1)) continue;
        unsigned char* pv = reinterpret_cast<unsigned char*>(entry + 0x18);
        if (*pv != target) { *pv = target; changed++; }
    }
    (void)cands;
    return changed;
}

static void* MapScanThread(void*) {
    usleep(5 * 1000 * 1000);
    mapReadMode();

    struct sigaction sa;
    memset(&sa, 0, sizeof(sa));
    sa.sa_sigaction = scanSegvHandler;
    sa.sa_flags = SA_SIGINFO | SA_NODEFER;
    sigaction(SIGSEGV, &sa, &g_oldSegv);
    sigaction(SIGBUS, &sa, &g_oldBus);

    std::vector<uintptr_t> chain;
    std::vector<std::string> names;

    for (int pass = 0; pass < 40; pass++) {
        msRefreshMaps();
        std::map<uintptr_t, std::string> cands;
        for (const auto& r : g_msMaps) {
            if (!r.r || !r.w) continue;
            if (r.e - r.s < 0x10000 || r.e - r.s > 512ull * 1024 * 1024) continue;
            if (r.name[0] == '/') continue;
            if (sigsetjmp(t_scanJmp, 1) == 0) {
                t_inScan = true;
                scanSsoRange(r.s, r.e, cands);
                t_inScan = false;
            } else {
                t_inScan = false;
            }
        }
        LOGI("[MS] pass%d candidates=%zu", pass, cands.size());

        if (findVectorChain(cands, chain)) {
            names.clear();
            for (uintptr_t e : chain) names.push_back(cands[e]);
            const int changed = applyChain(cands, chain, names);
            LOGI("[MS] chain at 0x%lx len=%zu changed=%d", (unsigned long)chain.front(),
                 chain.size(), changed);

            const std::string fp2 = getConfigDir() + "routes.txt";
            FILE* f2 = fopen(fp2.c_str(), "w");
            if (f2) {
                for (size_t k = 0; k < chain.size(); k++) {
                    const unsigned char v = *reinterpret_cast<const unsigned char*>(chain[k] + 0x18);
                    fprintf(f2, "%s=%u@%lx\n", names[k].c_str(), v, (unsigned long)chain[k]);
                }
                fclose(f2);
            }
            break;
        }
        usleep(1200 * 1000);
    }

    if (chain.empty()) { LOGI("[MS] no route vector found"); return nullptr; }

    // 持续盯着：引擎可能把开关复位；地址不变就直接重写，失效才重新全量扫
    for (int i = 0; i < 2400; i++) {
        usleep(500 * 1000);
        if (g_mapMode.load() == 2) continue;

        bool alive = true;
        int changed = 0;
        const int mode = g_mapMode.load();
        for (size_t k = 0; k < chain.size(); k++) {
            const uintptr_t entry = chain[k];
            if (!msReadable(entry + 0x18, 1)) { alive = false; break; }
            bool want = true;
            unsigned char target = (mode == 0) ? 0 : 1;
            if (mode == 3) want = listHas(g_mapOnly, names[k]);
            else if (mode == 4) want = !listHas(g_mapSkip, names[k]);
            if (!want) continue;
            unsigned char* pv = reinterpret_cast<unsigned char*>(entry + 0x18);
            if (*pv != target) { *pv = target; changed++; }
        }
        if (changed) LOGI("[MS] re-patched %d entries", changed);

        if (!alive) {
            LOGI("[MS] chain stale, rescanning");
            msRefreshMaps();
            std::map<uintptr_t, std::string> c2;
            for (const auto& r : g_msMaps) {
                if (!r.r || !r.w) continue;
                if (r.e - r.s < 0x10000 || r.e - r.s > 512ull * 1024 * 1024) continue;
                if (r.name[0] == '/') continue;
                if (sigsetjmp(t_scanJmp, 1) == 0) {
                    t_inScan = true;
                    scanSsoRange(r.s, r.e, c2);
                    t_inScan = false;
                } else {
                    t_inScan = false;
                }
            }
            std::vector<uintptr_t> nc;
            if (!findVectorChain(c2, nc)) break;
            chain = nc;
            names.clear();
            for (uintptr_t e : chain) names.push_back(c2[e]);
            LOGI("[MS] new chain at 0x%lx len=%zu", (unsigned long)chain.front(), chain.size());
        }
    }
    LOGI("[MS] done");
    return nullptr;
}

#endif // OREUI_MAP_SCAN

__attribute__((constructor))
static void ForceCloseOreUI_Init() {
    packageName = getPackageName();

    // ★ 版本号必须在任何日志/崩溃处理之前取到：
    //   崩溃处理器里要写它，writeLogHeader 也要写它。
    //   解一次 APK 只读 ~70KB，几十毫秒，放这里是安全的。
    {
        const std::string v = mcver::getVersionName();
        if (!v.empty())
            snprintf(g_mcVersion, sizeof(g_mcVersion), "%s", v.c_str());
    }

    LOGI("=== ForceCloseOreUI Mod Started ===");
    LOGI("Variant: %s", kModVariant);
    LOGI("MC version: %s", g_mcVersion[0] ? g_mcVersion : "unknown");
    LOGI("Package: %s", packageName.c_str());
    
    ensureConfigExists();

    // ★ 不再做同步 hook，统一走后台线程路径
    // trusted 模式下 sync hook 装载过早，会与 MC 自身初始化（BootstrapConfig::initialize）
    // 产生竞态，导致第偶数次启动 SIGABRT。线程路径有内置等待，规避该问题。
    LOGI("Starting injection thread...");
    {
        pthread_t thread;
        int ret = pthread_create(&thread, nullptr, InjectionThread, nullptr);
        if (ret != 0) LOGE("pthread_create failed: %d", ret);
        else pthread_detach(thread);
    }

#if OREUI_MAP_SCAN
    {
        pthread_t ms_thread;
        int ret2 = pthread_create(&ms_thread, nullptr, MapScanThread, nullptr);
        if (ret2 != 0) LOGE("map scan thread create failed: %d", ret2);
        else pthread_detach(ms_thread);
    }
#endif

#if OREUI_ENTRYFLOW_OFFSET
    {
        pthread_t ef_thread;
        int ret = pthread_create(&ef_thread, nullptr, efThread, nullptr);
        if (ret != 0) LOGE("entryflow thread create failed: %d", ret);
        else pthread_detach(ef_thread);
    }
#endif

    {
        pthread_t t;
        if (pthread_create(&t, nullptr, efStateThread, nullptr) == 0) pthread_detach(t);
    }

    installCrashHandlers();

    // ★ 启动 logcat 抓取线程（持续运行直到游戏退出）
    {
        pthread_t logcat_thread;
        int ret = pthread_create(&logcat_thread, nullptr, LogcatCaptureThread, nullptr);
        if (ret != 0) LOGE("Logcat thread create failed: %d", ret);
        else pthread_detach(logcat_thread);
    }

#if OREUI_OPT_PROBE
    // ★ Option 探针线程（诊断用，dump ORE_UI_ENTRY_FLOW 等值单元）
    {
        pthread_t opt_thread;
        int ret = pthread_create(&opt_thread, nullptr, OptionProbeThread, nullptr);
        if (ret != 0) LOGE("Option probe thread create failed: %d", ret);
        else pthread_detach(opt_thread);
    }
#endif
}