#include "app.h"
static std::atomic<bool> g_scanCancel(false);
void ScanCancel() {
    g_scanCancel.store(true);
}
static unsigned long long ScanDir(const std::wstring& dir) {
    unsigned long long total = 0;
    if (g_scanCancel.load()) return 0;
    std::wstring pattern = JoinPath(LongPath(dir), L"*");
    WIN32_FIND_DATAW fd;
    HANDLE h = FindFirstFileExW(pattern.c_str(), FindExInfoBasic, &fd, FindExSearchNameMatch, NULL, FIND_FIRST_EX_LARGE_FETCH);
    if (h == INVALID_HANDLE_VALUE) return 0;
    do {
        if (wcscmp(fd.cFileName, L".") == 0 || wcscmp(fd.cFileName, L"..") == 0) continue;
        if (fd.dwFileAttributes & FILE_ATTRIBUTE_REPARSE_POINT) continue;
        if (fd.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) {
            total += ScanDir(JoinPath(dir, fd.cFileName));
            if (g_scanCancel.load()) break;
        } else {
            total += ((unsigned long long)fd.nFileSizeHigh << 32) | fd.nFileSizeLow;
        }
    } while (FindNextFileW(h, &fd));
    FindClose(h);
    return total;
}
static DWORD WINAPI ScanProc(LPVOID) {
    for (size_t i = 0; i < g_app.roots.size(); i++) {
        if (g_scanCancel.load()) break;
        RootItem& r = g_app.roots[i];
        if (!r.exists || r.path.empty()) continue;
        PostUiEvent(EV_JOB_STATUS, 0, 0, L"正在计算目录大小：" + r.name);
        unsigned long long b = ScanDir(r.path);
        if (g_scanCancel.load()) break;
        r.bytes = b;
        r.scanned = true;
        PostUiEvent(EV_SCAN_ROOT, (int)i, b, r.id);
    }
    g_app.scanning = false;
    PostUiEvent(EV_SCAN_DONE, 0, 0, L"");
    return 0;
}
void ScanStart() {
    if (g_app.scanning) return;
    g_app.scanning = true;
    g_scanCancel.store(false);
    HANDLE h = CreateThread(NULL, 0, ScanProc, NULL, 0, NULL);
    if (h) CloseHandle(h);
    else g_app.scanning = false;
}
