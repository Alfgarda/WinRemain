#include "app.h"
#include <shobjidl.h>
#include <objbase.h>
#include <cwctype>
#include <cstdlib>
#include <vector>
#include <set>
#include <algorithm>
#include <cstring>
enum {
    IDC_TREE = 2000,
    IDC_BROWSE,
    IDC_START,
    IDC_CANCEL,
    IDC_OPEN,
    IDC_BACKUPCHK,
    IDC_RETRY
};
struct NodeData {
    std::wstring label;
    std::wstring path;
    std::wstring rel;
    int rootIndex;
    bool loaded;
    HTREEITEM item;
    NodeData() : rootIndex(-1), loaded(false), item(NULL) {}
};
static HWND g_rangeLabel = NULL;
static HWND g_destLabel = NULL;
static HWND g_retryLabel = NULL;
static HWND g_optionsLabel = NULL;
static HWND g_logLabel = NULL;
static std::vector<NodeData*> g_nodes;
static bool g_treeUpdate = false;
static int S(int v) {
    return MulDiv(v, g_app.dpi, 96);
}
static HFONT MakeFont(int pt, bool mono) {
    LOGFONTW lf = {};
    lf.lfHeight = -MulDiv(pt, g_app.dpi, 72);
    lf.lfWeight = FW_NORMAL;
    lf.lfCharSet = DEFAULT_CHARSET;
    wcscpy(lf.lfFaceName, mono ? L"Consolas" : L"Segoe UI");
    return CreateFontIndirectW(&lf);
}
static void CreateFonts() {
    g_app.uiFont = MakeFont(9, false);
    g_app.monoFont = MakeFont(9, true);
}
static void ApplyAllFonts() {
    ApplyFont(g_app.tree, g_app.uiFont);
    ApplyFont(g_app.destEdit, g_app.uiFont);
    ApplyFont(g_app.browseBtn, g_app.uiFont);
    ApplyFont(g_app.freeLabel, g_app.uiFont);
    ApplyFont(g_app.retryEdit, g_app.uiFont);
    ApplyFont(g_app.backupChk, g_app.uiFont);
    ApplyFont(g_app.startBtn, g_app.uiFont);
    ApplyFont(g_app.cancelBtn, g_app.uiFont);
    ApplyFont(g_app.openBtn, g_app.uiFont);
    ApplyFont(g_app.status, g_app.uiFont);
    ApplyFont(g_app.logEdit, g_app.monoFont);
    ApplyFont(g_rangeLabel, g_app.uiFont);
    ApplyFont(g_destLabel, g_app.uiFont);
    ApplyFont(g_retryLabel, g_app.uiFont);
    ApplyFont(g_optionsLabel, g_app.uiFont);
    ApplyFont(g_logLabel, g_app.uiFont);
}
static HWND MakeLabel(const wchar_t* text) {
    return CreateWindowExW(0, L"STATIC", text, WS_CHILD | WS_VISIBLE | SS_LEFT, 0, 0, 10, 10, g_app.hwnd, NULL, GetModuleHandleW(NULL), NULL);
}
static NodeData* GetNode(HTREEITEM item) {
    if (!item) return NULL;
    TVITEMW tvi = {};
    tvi.mask = TVIF_PARAM;
    tvi.hItem = item;
    if (!SendMessageW(g_app.tree, TVM_GETITEMW, 0, (LPARAM)&tvi)) return NULL;
    return (NodeData*)tvi.lParam;
}
static void SetHasChildren(HTREEITEM item, bool has) {
    TVITEMW tvi = {};
    tvi.mask = TVIF_CHILDREN;
    tvi.hItem = item;
    tvi.cChildren = has ? 1 : 0;
    SendMessageW(g_app.tree, TVM_SETITEMW, 0, (LPARAM)&tvi);
}
static HTREEITEM InsertNode(HTREEITEM parent, NodeData* nd, bool checked) {
    TVINSERTSTRUCTW tv = {};
    tv.hParent = parent ? parent : TVI_ROOT;
    tv.hInsertAfter = TVI_LAST;
    tv.item.mask = TVIF_TEXT | TVIF_PARAM | TVIF_CHILDREN | TVIF_STATE;
    tv.item.pszText = (LPWSTR)nd->label.c_str();
    tv.item.lParam = (LPARAM)nd;
    tv.item.cChildren = 1;
    tv.item.stateMask = TVIS_STATEIMAGEMASK;
    tv.item.state = INDEXTOSTATEIMAGEMASK(checked ? 2 : 1);
    HTREEITEM h = TreeView_InsertItem(g_app.tree, &tv);
    nd->item = h;
    TreeView_SetCheckState(g_app.tree, h, checked ? TRUE : FALSE);
    return h;
}
static void UpdateRootText(int index) {
    if (index < 0 || index >= 5 || !g_app.rootNodes[index]) return;
    RootItem& r = g_app.roots[index];
    std::wstring text;
    if (r.id == L"Applications") text = L"应用列表";
    else {
        text = r.name;
        if (!r.exists) text += L"  [不存在]";
        else {
            text += L"  " + r.path;
            text += r.scanned ? (L"  [" + FormatBytes(r.bytes) + L"]") : L"  [计算中]";
        }
    }
    TVITEMW tvi = {};
    tvi.mask = TVIF_TEXT;
    tvi.hItem = g_app.rootNodes[index];
    tvi.pszText = (LPWSTR)text.c_str();
    SendMessageW(g_app.tree, TVM_SETITEMW, 0, (LPARAM)&tvi);
}
static std::wstring TrimText(const std::wstring& s) {
    size_t a = 0;
    size_t b = s.size();
    while (a < b && (s[a] == L' ' || s[a] == L'\t' || s[a] == L'\r' || s[a] == L'\n' || s[a] == L'"')) a++;
    while (b > a && (s[b - 1] == L' ' || s[b - 1] == L'\t' || s[b - 1] == L'\r' || s[b - 1] == L'\n' || s[b - 1] == L'"')) b--;
    return s.substr(a, b - a);
}
static std::wstring ReadRegStr(HKEY h, const wchar_t* name) {
    wchar_t buf[2048];
    DWORD size = sizeof(buf) - sizeof(wchar_t);
    DWORD type = 0;
    if (RegQueryValueExW(h, name, NULL, &type, (LPBYTE)buf, &size) != ERROR_SUCCESS) return L"";
    if (type != REG_SZ && type != REG_EXPAND_SZ) return L"";
    buf[size / sizeof(wchar_t)] = 0;
    return buf;
}
static DWORD ReadRegDword(HKEY h, const wchar_t* name) {
    DWORD value = 0;
    DWORD size = sizeof(value);
    DWORD type = 0;
    if (RegQueryValueExW(h, name, NULL, &type, (LPBYTE)&value, &size) != ERROR_SUCCESS) return 0;
    if (type != REG_DWORD) return 0;
    return value;
}
static bool DirExists(const std::wstring& p) {
    if (p.empty()) return false;
    DWORD a = GetFileAttributesW(p.c_str());
    return a != INVALID_FILE_ATTRIBUTES && (a & FILE_ATTRIBUTE_DIRECTORY);
}
static std::wstring DirFromIcon(const std::wstring& raw) {
    std::wstring v = TrimText(raw);
    size_t comma = v.find_last_of(L',');
    if (comma != std::wstring::npos) v = TrimText(v.substr(0, comma));
    if (v.empty()) return L"";
    DWORD a = GetFileAttributesW(v.c_str());
    if (a == INVALID_FILE_ATTRIBUTES) return L"";
    if (a & FILE_ATTRIBUTE_DIRECTORY) return NormalizePath(v);
    size_t s = v.find_last_of(L"\\/");
    if (s == std::wstring::npos) return L"";
    return NormalizePath(v.substr(0, s));
}
static std::wstring LowerText(const std::wstring& s) {
    std::wstring r = s;
    for (size_t i = 0; i < r.size(); i++) r[i] = (wchar_t)towlower(r[i]);
    return r;
}
static std::wstring SanitizeFolder(const std::wstring& s) {
    std::wstring out;
    for (size_t i = 0; i < s.size(); i++) {
        wchar_t c = s[i];
        if (c < 32 || c == L'<' || c == L'>' || c == L':' || c == L'"' || c == L'/' || c == L'\\' || c == L'|' || c == L'?' || c == L'*') out += L'_';
        else out += c;
    }
    while (!out.empty() && (out.back() == L' ' || out.back() == L'.')) out.pop_back();
    if (out.empty()) out = L"App";
    if (out.size() > 80) out.resize(80);
    return out;
}
struct AppEntry {
    std::wstring name;
    std::wstring dir;
    std::wstring folder;
};
static void CollectApps(HKEY root, const wchar_t* sub, REGSAM extra, std::vector<AppEntry>& apps, std::set<std::wstring>& seen, std::set<std::wstring>& used) {
    HKEY h = NULL;
    if (RegOpenKeyExW(root, sub, 0, KEY_READ | extra, &h) != ERROR_SUCCESS) return;
    for (DWORD idx = 0;; idx++) {
        wchar_t name[512];
        DWORD len = 512;
        LONG r = RegEnumKeyExW(h, idx, name, &len, NULL, NULL, NULL, NULL);
        if (r != ERROR_SUCCESS) break;
        HKEY k = NULL;
        if (RegOpenKeyExW(h, name, 0, KEY_READ | extra, &k) != ERROR_SUCCESS) continue;
        std::wstring disp = TrimText(ReadRegStr(k, L"DisplayName"));
        DWORD sys = ReadRegDword(k, L"SystemComponent");
        std::wstring parent = ReadRegStr(k, L"ParentKeyName");
        std::wstring loc = ReadRegStr(k, L"InstallLocation");
        std::wstring icon = ReadRegStr(k, L"DisplayIcon");
        RegCloseKey(k);
        if (disp.empty() || sys == 1 || !parent.empty()) continue;
        std::wstring dir = NormalizePath(TrimText(loc));
        if (!DirExists(dir)) dir = DirFromIcon(icon);
        if (!DirExists(dir)) continue;
        std::wstring key = LowerText(disp) + L"|" + LowerText(dir);
        if (!seen.insert(key).second) continue;
        AppEntry e;
        e.name = disp;
        e.dir = dir;
        e.folder = SanitizeFolder(disp);
        std::wstring base = e.folder;
        int n = 2;
        while (!used.insert(LowerText(base)).second) {
            base = e.folder + L" (" + std::to_wstring(n) + L")";
            n++;
        }
        e.folder = base;
        apps.push_back(e);
    }
    RegCloseKey(h);
}
static void LoadApplications(HTREEITEM item, bool parentChecked) {
    std::vector<AppEntry> apps;
    std::set<std::wstring> seen;
    std::set<std::wstring> used;
    const wchar_t* sub = L"Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall";
    CollectApps(HKEY_LOCAL_MACHINE, sub, KEY_WOW64_64KEY, apps, seen, used);
    CollectApps(HKEY_LOCAL_MACHINE, sub, KEY_WOW64_32KEY, apps, seen, used);
    CollectApps(HKEY_LOCAL_MACHINE, L"Software\\WOW6432Node\\Microsoft\\Windows\\CurrentVersion\\Uninstall", 0, apps, seen, used);
    CollectApps(HKEY_CURRENT_USER, sub, 0, apps, seen, used);
    std::sort(apps.begin(), apps.end(), [](const AppEntry& a, const AppEntry& b) {
        return _wcsicmp(a.name.c_str(), b.name.c_str()) < 0;
    });
    for (size_t i = 0; i < apps.size(); i++) {
        NodeData* cnd = new NodeData();
        cnd->label = apps[i].name;
        cnd->path = apps[i].dir;
        cnd->rel = apps[i].folder;
        cnd->rootIndex = 0;
        g_nodes.push_back(cnd);
        HTREEITEM h = InsertNode(item, cnd, parentChecked);
        SetHasChildren(h, false);
    }
    SetHasChildren(item, !apps.empty());
}
static void LoadChildren(HTREEITEM item) {
    NodeData* nd = GetNode(item);
    if (!nd || nd->loaded) return;
    nd->loaded = true;
    if (nd->rootIndex == 0 && nd->rel.empty()) {
        LoadApplications(item, TreeView_GetCheckState(g_app.tree, item) != 0);
        return;
    }
    if (nd->path.empty()) {
        SetHasChildren(item, false);
        return;
    }
    bool parentChecked = TreeView_GetCheckState(g_app.tree, item) != 0;
    std::wstring pattern = JoinPath(LongPath(nd->path), L"*");
    WIN32_FIND_DATAW fd;
    HANDLE h = FindFirstFileExW(pattern.c_str(), FindExInfoBasic, &fd, FindExSearchNameMatch, NULL, FIND_FIRST_EX_LARGE_FETCH);
    int count = 0;
    if (h != INVALID_HANDLE_VALUE) {
        do {
            if (wcscmp(fd.cFileName, L".") == 0 || wcscmp(fd.cFileName, L"..") == 0) continue;
            if (!(fd.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY)) continue;
            if (fd.dwFileAttributes & FILE_ATTRIBUTE_REPARSE_POINT) continue;
            NodeData* cnd = new NodeData();
            cnd->label = fd.cFileName;
            cnd->path = JoinPath(nd->path, fd.cFileName);
            cnd->rel = nd->rel.empty() ? fd.cFileName : (nd->rel + L"\\" + fd.cFileName);
            cnd->rootIndex = nd->rootIndex;
            g_nodes.push_back(cnd);
            InsertNode(item, cnd, parentChecked);
            count++;
        } while (FindNextFileW(h, &fd));
        FindClose(h);
    }
    SetHasChildren(item, count > 0);
}
static void CascadeCheck(HTREEITEM item, bool check) {
    TreeView_SetCheckState(g_app.tree, item, check ? TRUE : FALSE);
    for (HTREEITEM c = TreeView_GetChild(g_app.tree, item); c; c = TreeView_GetNextSibling(g_app.tree, c)) {
        CascadeCheck(c, check);
    }
}
static void AddExclusions(HTREEITEM item, std::vector<std::wstring>& out) {
    for (HTREEITEM c = TreeView_GetChild(g_app.tree, item); c; c = TreeView_GetNextSibling(g_app.tree, c)) {
        if (TreeView_GetCheckState(g_app.tree, c) != 0) {
            AddExclusions(c, out);
        } else {
            NodeData* cnd = GetNode(c);
            if (cnd) out.push_back(cnd->path);
        }
    }
}
struct ItemInfo {
    HTREEITEM item;
    NodeData* nd;
    int parent;
    bool checked;
};
static void WalkTree(HTREEITEM item, int parent, std::vector<ItemInfo>& out) {
    while (item) {
        ItemInfo info;
        info.item = item;
        info.nd = GetNode(item);
        info.parent = parent;
        info.checked = TreeView_GetCheckState(g_app.tree, item) != 0;
        int idx = (int)out.size();
        out.push_back(info);
        HTREEITEM c = TreeView_GetChild(g_app.tree, item);
        if (c) WalkTree(c, idx, out);
        item = TreeView_GetNextSibling(g_app.tree, item);
    }
}
void AppendLog(const std::wstring& text) {
    int len = GetWindowTextLengthW(g_app.logEdit);
    SendMessageW(g_app.logEdit, EM_SETSEL, len, len);
    std::wstring s = text + L"\r\n";
    SendMessageW(g_app.logEdit, EM_REPLACESEL, FALSE, (LPARAM)s.c_str());
}
void UpdateFreeSpaceLabel() {
    std::wstring text;
    if (g_app.destination.empty()) text = L"目标盘剩余空间：未知";
    else {
        unsigned long long freeB = GetDiskFree(g_app.destination);
        text = freeB > 0 ? (L"目标盘剩余空间：" + FormatBytes(freeB)) : L"目标盘剩余空间：未知";
    }
    SetWindowTextW(g_app.freeLabel, text.c_str());
}
void RefreshRootRow(int index) {
    UpdateRootText(index);
}
void SetBusy(bool busy) {
    EnableWindow(g_app.tree, !busy);
    EnableWindow(g_app.destEdit, !busy);
    EnableWindow(g_app.browseBtn, !busy);
    EnableWindow(g_app.retryEdit, !busy);
    EnableWindow(g_app.backupChk, !busy);
    EnableWindow(g_app.startBtn, !busy);
    EnableWindow(g_app.cancelBtn, busy);
}
void CreateUi(HWND hwnd) {
    g_app.hwnd = hwnd;
    g_app.dpi = GetWindowDpi(hwnd);
    CreateFonts();
    g_rangeLabel = MakeLabel(L"备份范围（点击文件夹展开子目录，勾选需要备份的内容）");
    g_destLabel = MakeLabel(L"备份目标");
    g_optionsLabel = MakeLabel(L"选项");
    g_retryLabel = MakeLabel(L"失败重试次数");
    g_logLabel = MakeLabel(L"日志");
    g_app.tree = CreateWindowExW(WS_EX_CLIENTEDGE, WC_TREEVIEWW, L"", WS_CHILD | WS_VISIBLE | TVS_HASBUTTONS | TVS_HASLINES | TVS_LINESATROOT | TVS_SHOWSELALWAYS | TVS_CHECKBOXES, 0, 0, 10, 10, hwnd, (HMENU)(INT_PTR)IDC_TREE, GetModuleHandleW(NULL), NULL);
    for (size_t i = 0; i < g_app.roots.size(); i++) {
        NodeData* nd = new NodeData();
        nd->label = g_app.roots[i].name;
        nd->path = g_app.roots[i].path;
        nd->rootIndex = (int)i;
        g_nodes.push_back(nd);
        g_app.rootNodes[i] = InsertNode(NULL, nd, g_app.roots[i].checked);
        UpdateRootText((int)i);
    }
    g_app.destEdit = CreateWindowExW(0, L"EDIT", g_app.destination.c_str(), WS_CHILD | WS_VISIBLE | WS_BORDER | ES_READONLY | ES_AUTOHSCROLL, 0, 0, 10, 10, hwnd, NULL, GetModuleHandleW(NULL), NULL);
    g_app.browseBtn = CreateWindowExW(0, L"BUTTON", L"浏览...", WS_CHILD | WS_VISIBLE | BS_PUSHBUTTON, 0, 0, 10, 10, hwnd, (HMENU)(INT_PTR)IDC_BROWSE, GetModuleHandleW(NULL), NULL);
    g_app.freeLabel = MakeLabel(L"目标盘剩余空间：未知");
    g_app.retryEdit = CreateWindowExW(WS_EX_CLIENTEDGE, L"EDIT", std::to_wstring(g_app.retry).c_str(), WS_CHILD | WS_VISIBLE | ES_NUMBER | ES_CENTER, 0, 0, 10, 10, hwnd, (HMENU)(INT_PTR)IDC_RETRY, GetModuleHandleW(NULL), NULL);
    SendMessageW(g_app.retryEdit, EM_SETLIMITTEXT, 2, 0);
    g_app.backupChk = CreateWindowExW(0, L"BUTTON", L"以备份权限复制受限文件（推荐）", WS_CHILD | WS_VISIBLE | BS_AUTOCHECKBOX, 0, 0, 10, 10, hwnd, (HMENU)(INT_PTR)IDC_BACKUPCHK, GetModuleHandleW(NULL), NULL);
    SendMessageW(g_app.backupChk, BM_SETCHECK, g_app.useBackupMode ? BST_CHECKED : BST_UNCHECKED, 0);
    g_app.startBtn = CreateWindowExW(0, L"BUTTON", L"开始备份", WS_CHILD | WS_VISIBLE | BS_PUSHBUTTON, 0, 0, 10, 10, hwnd, (HMENU)(INT_PTR)IDC_START, GetModuleHandleW(NULL), NULL);
    g_app.cancelBtn = CreateWindowExW(0, L"BUTTON", L"取消", WS_CHILD | WS_VISIBLE | BS_PUSHBUTTON, 0, 0, 10, 10, hwnd, (HMENU)(INT_PTR)IDC_CANCEL, GetModuleHandleW(NULL), NULL);
    g_app.openBtn = CreateWindowExW(0, L"BUTTON", L"打开目标目录", WS_CHILD | WS_VISIBLE | BS_PUSHBUTTON, 0, 0, 10, 10, hwnd, (HMENU)(INT_PTR)IDC_OPEN, GetModuleHandleW(NULL), NULL);
    g_app.progress = CreateWindowExW(0, PROGRESS_CLASSW, L"", WS_CHILD | WS_VISIBLE | PBS_SMOOTH, 0, 0, 10, 10, hwnd, NULL, GetModuleHandleW(NULL), NULL);
    SendMessageW(g_app.progress, PBM_SETRANGE32, 0, 100);
    g_app.status = CreateWindowExW(0, L"STATIC", L"就绪", WS_CHILD | WS_VISIBLE | SS_LEFTNOWORDWRAP, 0, 0, 10, 10, hwnd, NULL, GetModuleHandleW(NULL), NULL);
    g_app.logEdit = CreateWindowExW(WS_EX_CLIENTEDGE, L"EDIT", L"", WS_CHILD | WS_VISIBLE | WS_VSCROLL | ES_MULTILINE | ES_READONLY | ES_AUTOVSCROLL, 0, 0, 10, 10, hwnd, NULL, GetModuleHandleW(NULL), NULL);
    ApplyAllFonts();
    SetBusy(false);
    LayoutUi();
}
void LayoutUi() {
    RECT rc;
    GetClientRect(g_app.hwnd, &rc);
    int W = rc.right;
    int H = rc.bottom;
    int m = S(12);
    int y = S(10);
    MoveWindow(g_rangeLabel, m, y, W - 2 * m, S(18), TRUE);
    y += S(22);
    int treeH = H - S(400);
    if (treeH < S(150)) treeH = S(150);
    MoveWindow(g_app.tree, m, y, W - 2 * m, treeH, TRUE);
    y += treeH + S(12);
    MoveWindow(g_destLabel, m, y, S(200), S(18), TRUE);
    y += S(22);
    int bw = S(96);
    int editW = W - 2 * m - bw - S(8);
    if (editW < S(120)) editW = S(120);
    MoveWindow(g_app.destEdit, m, y, editW, S(26), TRUE);
    MoveWindow(g_app.browseBtn, m + editW + S(8), y, bw, S(26), TRUE);
    y += S(30);
    MoveWindow(g_app.freeLabel, m, y, S(360), S(18), TRUE);
    y += S(26);
    MoveWindow(g_optionsLabel, m, y, S(200), S(18), TRUE);
    y += S(22);
    MoveWindow(g_retryLabel, m, y + S(4), S(96), S(18), TRUE);
    MoveWindow(g_app.retryEdit, m + S(100), y, S(56), S(24), TRUE);
    MoveWindow(g_app.backupChk, m + S(170), y, S(340), S(24), TRUE);
    y += S(34);
    MoveWindow(g_app.startBtn, m, y, S(110), S(32), TRUE);
    MoveWindow(g_app.cancelBtn, m + S(120), y, S(96), S(32), TRUE);
    MoveWindow(g_app.openBtn, m + S(226), y, S(140), S(32), TRUE);
    y += S(42);
    MoveWindow(g_app.progress, m, y, W - 2 * m, S(16), TRUE);
    y += S(22);
    MoveWindow(g_app.status, m, y, W - 2 * m, S(20), TRUE);
    y += S(24);
    MoveWindow(g_logLabel, m, y, S(200), S(18), TRUE);
    y += S(20);
    int logH = H - y - m;
    if (logH < S(60)) logH = S(60);
    MoveWindow(g_app.logEdit, m, y, W - 2 * m, logH, TRUE);
}
void UpdateDpi(HWND hwnd) {
    HFONT oldUi = g_app.uiFont;
    HFONT oldMono = g_app.monoFont;
    g_app.dpi = GetWindowDpi(hwnd);
    CreateFonts();
    ApplyAllFonts();
    if (oldUi) DeleteObject(oldUi);
    if (oldMono) DeleteObject(oldMono);
    LayoutUi();
}
void HandleTreeNotify(LPNMHDR hdr) {
    if (!hdr) return;
    if (hdr->idFrom != IDC_TREE) return;
    if (hdr->code == TVN_ITEMEXPANDINGW || hdr->code == TVN_ITEMEXPANDINGA) {
        NMTREEVIEWW* p = (NMTREEVIEWW*)hdr;
        if (p->action & TVE_EXPAND) LoadChildren(p->itemNew.hItem);
        return;
    }
    if (hdr->code == TVN_ITEMCHANGEDW || hdr->code == TVN_ITEMCHANGEDA) {
        if (g_treeUpdate) return;
        NMTREEVIEWW* p = (NMTREEVIEWW*)hdr;
        UINT oldState = p->itemOld.state & TVIS_STATEIMAGEMASK;
        UINT newState = p->itemNew.state & TVIS_STATEIMAGEMASK;
        if (oldState == newState) return;
        g_treeUpdate = true;
        CascadeCheck(p->itemNew.hItem, TreeView_GetCheckState(g_app.tree, p->itemNew.hItem) != 0);
        g_treeUpdate = false;
    }
}
void ApplyRootChecks() {
    for (int i = 0; i < 4; i++) {
        if (!g_app.rootNodes[i]) continue;
        TVITEMW tvi = {};
        tvi.mask = TVIF_STATE;
        tvi.hItem = g_app.rootNodes[i];
        tvi.stateMask = TVIS_STATEIMAGEMASK;
        tvi.state = INDEXTOSTATEIMAGEMASK(g_app.roots[i].checked ? 2 : 1);
        SendMessageW(g_app.tree, TVM_SETITEMW, 0, (LPARAM)&tvi);
    }
}
void OnBrowse() {
    static const GUID kClsidFileOpenDialog = { 0xDC1C5A9C, 0xE88A, 0x4DDE, { 0xA5, 0xA1, 0x60, 0xF8, 0x2A, 0x20, 0xAE, 0xF7 } };
    static const GUID kIidFileOpenDialog = { 0xD57C7288, 0xD4AD, 0x4768, { 0xBE, 0x02, 0x9D, 0x96, 0x95, 0x32, 0xD9, 0x60 } };
    IFileDialog* dlg = NULL;
    HRESULT hr = CoCreateInstance(kClsidFileOpenDialog, NULL, CLSCTX_INPROC_SERVER, kIidFileOpenDialog, (void**)&dlg);
    if (FAILED(hr) || !dlg) return;
    DWORD opts = 0;
    dlg->GetOptions(&opts);
    dlg->SetOptions(opts | FOS_PICKFOLDERS | FOS_FORCEFILESYSTEM | FOS_PATHMUSTEXIST);
    if (SUCCEEDED(dlg->Show(g_app.hwnd))) {
        IShellItem* item = NULL;
        if (SUCCEEDED(dlg->GetResult(&item)) && item) {
            PWSTR path = NULL;
            if (SUCCEEDED(item->GetDisplayName(SIGDN_FILESYSPATH, &path)) && path) {
                g_app.destination = NormalizePath(path);
                CoTaskMemFree(path);
                SetWindowTextW(g_app.destEdit, g_app.destination.c_str());
                SaveConfig();
                UpdateFreeSpaceLabel();
            }
            item->Release();
        }
    }
    dlg->Release();
}
void OnStart() {
    if (g_app.busy) return;
    for (int i = 0; i < (int)g_app.roots.size() && i < 5; i++) {
        if (g_app.rootNodes[i]) g_app.roots[i].checked = TreeView_GetCheckState(g_app.tree, g_app.rootNodes[i]) != 0;
    }
    if (g_app.rootNodes[0] && g_app.roots[0].checked && !TreeView_GetChild(g_app.tree, g_app.rootNodes[0])) {
        LoadChildren(g_app.rootNodes[0]);
    }
    wchar_t destBuf[32768];
    GetWindowTextW(g_app.destEdit, destBuf, 32768);
    std::wstring dest = NormalizePath(destBuf);
    if (dest.empty()) {
        MessageBoxW(g_app.hwnd, L"请先选择备份目标目录。", L"提示", MB_ICONWARNING | MB_OK);
        return;
    }
    std::vector<ItemInfo> items;
    for (int i = 0; i < (int)g_app.roots.size() && i < 5; i++) {
        if (g_app.rootNodes[i]) WalkTree(g_app.rootNodes[i], -1, items);
    }
    std::vector<BackupJob> jobs;
    for (size_t i = 0; i < items.size(); i++) {
        if (!items[i].checked) continue;
        int p = items[i].parent;
        bool ancestorChecked = false;
        while (p >= 0) {
            NodeData* pnd = items[p].nd;
            bool container = pnd && pnd->rootIndex == 0 && pnd->rel.empty();
            if (items[p].checked && !container) {
                ancestorChecked = true;
                break;
            }
            p = items[p].parent;
        }
        if (ancestorChecked) continue;
        NodeData* nd = items[i].nd;
        if (!nd || nd->rootIndex < 0 || nd->rootIndex >= 5) continue;
        if (nd->rootIndex == 0) {
            if (nd->rel.empty() || nd->path.empty()) continue;
            BackupJob job;
            job.source = nd->path;
            job.target = JoinPath(JoinPath(dest, L"Applications"), nd->rel);
            job.id = L"Applications/" + nd->rel;
            job.name = L"应用列表\\" + nd->label;
            jobs.push_back(job);
            continue;
        }
        RootItem& root = g_app.roots[nd->rootIndex];
        if (!root.exists || root.path.empty()) continue;
        BackupJob job;
        job.source = nd->path;
        job.target = JoinPath(JoinPath(dest, root.id), nd->rel);
        job.id = root.id + (nd->rel.empty() ? L"" : (L"/" + nd->rel));
        job.name = root.name + (nd->rel.empty() ? L"" : (L"\\" + nd->rel));
        job.estimate = nd->rel.empty() ? root.bytes : 0;
        AddExclusions(items[i].item, job.excludes);
        jobs.push_back(job);
    }
    if (jobs.empty()) {
        MessageBoxW(g_app.hwnd, L"请至少勾选一个需要备份的目录。", L"提示", MB_ICONWARNING | MB_OK);
        return;
    }
    if (!EnsureDirectory(dest)) {
        MessageBoxW(g_app.hwnd, L"无法创建或访问目标目录，请检查权限和磁盘。", L"错误", MB_ICONERROR | MB_OK);
        return;
    }
    for (size_t i = 0; i < jobs.size(); i++) {
        if (IsPathInside(dest, jobs[i].source) || IsPathInside(jobs[i].source, dest)) {
            MessageBoxW(g_app.hwnd, L"目标目录不能位于备份源目录内部，也不能是源目录的上级目录。", L"错误", MB_ICONERROR | MB_OK);
            return;
        }
    }
    unsigned long long est = 0;
    for (size_t i = 0; i < jobs.size(); i++) est += jobs[i].estimate;
    unsigned long long freeB = GetDiskFree(dest);
    if (est > 0 && freeB > 0 && freeB < est + est / 10ULL) {
        std::wstring msg = L"目标盘空间不足。\n需要约：" + FormatBytes(est) + L"\n可用：" + FormatBytes(freeB);
        MessageBoxW(g_app.hwnd, msg.c_str(), L"空间不足", MB_ICONERROR | MB_OK);
        return;
    }
    bool sameDrive = false;
    for (size_t i = 0; i < jobs.size(); i++) {
        if (!jobs[i].source.empty() && towupper(jobs[i].source[0]) == towupper(dest[0])) sameDrive = true;
    }
    if (sameDrive) {
        int r = MessageBoxW(g_app.hwnd, L"目标目录与部分源目录在同一磁盘，磁盘损坏时备份会一并丢失。是否继续？", L"提示", MB_ICONWARNING | MB_OKCANCEL);
        if (r != IDOK) return;
    }
    wchar_t retryBuf[16];
    GetWindowTextW(g_app.retryEdit, retryBuf, 16);
    int retry = _wtoi(retryBuf);
    if (retry < 0) retry = 0;
    if (retry > 10) retry = 10;
    g_app.retry = retry;
    g_app.useBackupMode = SendMessageW(g_app.backupChk, BM_GETCHECK, 0, 0) == BST_CHECKED;
    g_app.destination = dest;
    SaveConfig();
    SendMessageW(g_app.progress, PBM_SETPOS, 0, 0);
    SetWindowTextW(g_app.status, L"正在准备备份...");
    AppendLog(L"开始备份：" + dest);
    SetBusy(true);
    BackupStart(jobs);
}
void OnCancel() {
    if (!g_app.busy) return;
    g_app.cancel.store(true);
    HANDLE job = g_jobObject.load();
    if (job) TerminateJobObject(job, 1);
    SetWindowTextW(g_app.status, L"正在取消备份...");
    AppendLog(L"用户请求取消备份。");
}
void OnOpen() {
    if (g_app.destination.empty()) return;
    ShellExecuteW(g_app.hwnd, L"open", g_app.destination.c_str(), NULL, NULL, SW_SHOWNORMAL);
}
void HandleCommand(int id) {
    switch (id) {
        case IDC_BROWSE: OnBrowse(); break;
        case IDC_START: OnStart(); break;
        case IDC_CANCEL: OnCancel(); break;
        case IDC_OPEN: OnOpen(); break;
        default: break;
    }
}
void HandleUiEvent(UiEvent* e) {
    if (!e) return;
    switch (e->code) {
        case EV_SCAN_ROOT: {
            int idx = e->value;
            if (idx >= 0 && idx < (int)g_app.roots.size()) {
                g_app.roots[idx].bytes = e->bytes;
                g_app.roots[idx].scanned = true;
                RefreshRootRow(idx);
            }
            break;
        }
        case EV_SCAN_DONE: {
            SetWindowTextW(g_app.status, L"就绪");
            UpdateFreeSpaceLabel();
            break;
        }
        case EV_JOB_STATUS: {
            SetWindowTextW(g_app.status, e->text.c_str());
            AppendLog(e->text);
            break;
        }
        case EV_JOB_PROGRESS: {
            SendMessageW(g_app.progress, PBM_SETPOS, (WPARAM)e->value, 0);
            SetWindowTextW(g_app.status, e->text.c_str());
            break;
        }
        case EV_JOB_DONE: {
            SetBusy(false);
            SetWindowTextW(g_app.status, L"备份结束");
            if (!e->text.empty()) {
                AppendLog(e->text);
                MessageBoxW(g_app.hwnd, e->text.c_str(), L"备份结果", MB_ICONINFORMATION | MB_OK);
            }
            break;
        }
        default: break;
    }
    delete e;
}
