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

struct MapRange {
    uintptr_t start = 0;
    size_t size = 0;
    bool exec = false;
};

static std::vector<MapRange> mapModuleRanges() {
    std::vector<MapRange> out;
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

static inline bool readInsnAt(const std::vector<MapRange>& ranges, uintptr_t va, uint32_t& out) {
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
static std::vector<uintptr_t> findAnchorAddrs(const std::vector<MapRange>& ranges) {
    std::vector<uintptr_t> out;
    for (const auto& a : kOreUiAnchors) {
        const size_t alen = strlen(a);
        for (const auto& r : ranges) {
            if (r.exec || r.size < alen) continue;
            const char* base = (const char*)r.start;
            const char* p = base;
            const char* const end = base + r.size;
            while (p && p + alen <= end) {
                const char* hit = (const char*)memmem(p, (size_t)(end - p), a, alen);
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
static std::vector<uintptr_t> findCodeRefs(const std::vector<MapRange>& ranges,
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

static bool looksLikeFuncStart(const std::vector<MapRange>& ranges, uintptr_t va) {
    uint32_t w = 0;
    if (!readInsnAt(ranges, va, w)) return false;
    if ((w & 0x9F000000u) == 0x90000000u) return false;   // 首条不可能是 adrp
    uint32_t prev = 0;
    if (!readInsnAt(ranges, va - 4, prev)) return true;   // 段首
    return isArm64Terminator(prev);
}

static uintptr_t findFuncStart(const std::vector<MapRange>& ranges, uintptr_t refVa,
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
static int scorePrologue(const std::vector<MapRange>& ranges, uintptr_t start,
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
static size_t countPatternHits(const std::vector<MapRange>& ranges, const std::string& sig) {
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
            const uint8_t* h = (const uint8_t*)memmem(scan, (size_t)(end - scan),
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
    const std::vector<MapRange> ranges = mapModuleRanges();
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
