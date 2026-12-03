#include "app.h"
#include <shlobj.h>
#include <shlwapi.h>
#include <cstdio>
#include <cwchar>
std::atomic<HANDLE> g_jobObject{nullptr};
std::wstring GetExeDir() {
    wchar_t buf[32768];
    DWORD n = GetModuleFileNameW(NULL, buf, (DWORD)(sizeof(buf) / sizeof(buf[0])));
    if (n == 0) return L".\\";
    std::wstring p(buf, n);
    size_t pos = p.find_last_of(L"\\/");
    if (pos == std::wstring::npos) return L".\\";
    return p.substr(0, pos + 1);
}
std::wstring JoinPath(const std::wstring& a, const std::wstring& b) {
    if (a.empty()) return b;
    if (!a.empty() && (a.back() == L'\\' || a.back() == L'/')) return a + b;
    return a + L"\\" + b;
}
std::wstring NormalizePath(const std::wstring& p) {
    if (p.empty()) return std::wstring();
    wchar_t buf[32768];
    DWORD n = GetFullPathNameW(p.c_str(), 32768, buf, NULL);
    std::wstring r = (n > 0 && n < 32768) ? std::wstring(buf, n) : p;
    while (r.size() > 3 && (r.back() == L'\\' || r.back() == L'/')) r.pop_back();
    return r;
}
std::wstring LongPath(const std::wstring& p) {
    if (p.rfind(L"\\\\?\\", 0) == 0) return p;
    if (p.rfind(L"\\\\", 0) == 0) return L"\\\\?\\UNC\\" + p.substr(2);
    return L"\\\\?\\" + p;
}
bool IsPathInside(const std::wstring& child, const std::wstring& parent) {
    std::wstring c = NormalizePath(child);
    std::wstring p = NormalizePath(parent);
    if (c.empty() || p.empty()) return false;
    CharLowerBuffW(&c[0], (DWORD)c.size());
    CharLowerBuffW(&p[0], (DWORD)p.size());
    if (c == p) return true;
    if (!p.empty() && p.back() == L'\\') return c.rfind(p, 0) == 0;
    if (c.size() <= p.size()) return false;
    return c.compare(0, p.size(), p) == 0 && c[p.size()] == L'\\';
}
std::wstring FormatBytes(unsigned long long b) {
    if (b < 1024) return std::to_wstring(b) + L"B";
    double v = (double)b;
    int i = -1;
    const wchar_t* units[] = { L"KB", L"MB", L"GB", L"TB" };
    while (v >= 1024.0 && i < 3) {
        v /= 1024.0;
        i++;
    }
    wchar_t buf[64];
    swprintf(buf, 64, L"%.1f%s", v, units[i]);
    return buf;
}
std::wstring Utf8ToWide(const std::string& s) {
    if (s.empty()) return std::wstring();
    int n = MultiByteToWideChar(CP_UTF8, 0, s.data(), (int)s.size(), NULL, 0);
    if (n <= 0) return std::wstring();
    std::wstring r((size_t)n, L'\0');
    MultiByteToWideChar(CP_UTF8, 0, s.data(), (int)s.size(), &r[0], n);
    return r;
}
std::string WideToUtf8(const std::wstring& s) {
    if (s.empty()) return std::string();
    int n = WideCharToMultiByte(CP_UTF8, 0, s.data(), (int)s.size(), NULL, 0, NULL, NULL);
    if (n <= 0) return std::string();
    std::string r((size_t)n, '\0');
    WideCharToMultiByte(CP_UTF8, 0, s.data(), (int)s.size(), &r[0], n, NULL, NULL);
    return r;
}
std::wstring AnsiToWide(const std::string& s, UINT cp) {
    if (s.empty()) return std::wstring();
    int n = MultiByteToWideChar(cp, 0, s.data(), (int)s.size(), NULL, 0);
    if (n <= 0) return std::wstring();
    std::wstring r((size_t)n, L'\0');
    MultiByteToWideChar(cp, 0, s.data(), (int)s.size(), &r[0], n);
    return r;
}
bool IsElevated() {
    HANDLE token = NULL;
    if (!OpenProcessToken(GetCurrentProcess(), TOKEN_QUERY, &token)) return false;
    TOKEN_ELEVATION e = {};
    DWORD size = 0;
    BOOL ok = GetTokenInformation(token, TokenElevation, &e, sizeof(e), &size);
    CloseHandle(token);
    return ok && e.TokenIsElevated != 0;
}
void RelaunchElevated() {
    wchar_t path[32768];
    DWORD n = GetModuleFileNameW(NULL, path, 32768);
    if (n == 0) return;
    std::wstring dir = GetExeDir();
    HINSTANCE r = ShellExecuteW(NULL, L"runas", path, NULL, dir.c_str(), SW_SHOWNORMAL);
    if ((INT_PTR)r <= 32) {
        MessageBoxW(NULL, L"需要管理员权限才能备份系统目录�?, L"WinRemain", MB_ICONERROR | MB_OK);
    }
}
static void EnablePrivilege(const wchar_t* name) {
    HANDLE token = NULL;
    if (!OpenProcessToken(GetCurrentProcess(), TOKEN_ADJUST_PRIVILEGES | TOKEN_QUERY, &token)) return;
    LUID luid = {};
    if (LookupPrivilegeValueW(NULL, name, &luid)) {
        TOKEN_PRIVILEGES tp = {};
        tp.PrivilegeCount = 1;
        tp.Privileges[0].Luid = luid;
        tp.Privileges[0].Attributes = SE_PRIVILEGE_ENABLED;
        AdjustTokenPrivileges(token, FALSE, &tp, sizeof(tp), NULL, NULL);
    }
    CloseHandle(token);
}
void EnableBackupPrivilege() {
    EnablePrivilege(SE_BACKUP_NAME);
    EnablePrivilege(SE_RESTORE_NAME);
}
void SetDpiAware() {
    typedef BOOL(WINAPI* SetDpiCtx)(HANDLE);
    HMODULE u = GetModuleHandleW(L"user32.dll");
    if (u) {
        SetDpiCtx f = (SetDpiCtx)GetProcAddress(u, "SetProcessDpiAwarenessContext");
        if (f) {
            if (f((HANDLE)(LONG_PTR)-4)) return;
        }
    }
    SetProcessDPIAware();
}
int GetWindowDpi(HWND hwnd) {
    typedef UINT(WINAPI* GetDpiFn)(HWND);
    HMODULE u = GetModuleHandleW(L"user32.dll");
    if (u) {
        GetDpiFn f = (GetDpiFn)GetProcAddress(u, "GetDpiForWindow");
        if (f) {
            UINT d = f(hwnd);
            if (d >= 72) return (int)d;
        }
    }
    return 96;
}
void ApplyFont(HWND h, HFONT f) {
    if (h && f) SendMessageW(h, WM_SETFONT, (WPARAM)f, TRUE);
}
unsigned long long GetDiskFree(const std::wstring& path) {
    wchar_t volume[32768];
    if (!GetVolumePathNameW(path.c_str(), volume, 32768)) return 0;
    ULARGE_INTEGER avail = {};
    if (!GetDiskFreeSpaceExW(volume, &avail, NULL, NULL)) return 0;
    return avail.QuadPart;
}
std::wstring QuoteArg(const std::wstring& a) {
    size_t trailing = 0;
    for (size_t i = 0; i < a.size(); i++) {
        if (a[i] == L'\\') trailing++;
        else trailing = 0;
    }
    std::wstring q = L"\"";
    q += a;
    q.append(trailing, L'\\');
    q += L"\"";
    return q;
}
std::wstring NowStamp() {
    SYSTEMTIME st;
    GetLocalTime(&st);
    wchar_t buf[32];
    swprintf(buf, 32, L"%04d%02d%02d-%02d%02d%02d", st.wYear, st.wMonth, st.wDay, st.wHour, st.wMinute, st.wSecond);
    return buf;
}
std::wstring NowIso() {
    SYSTEMTIME st;
    GetLocalTime(&st);
    wchar_t buf[64];
    swprintf(buf, 64, L"%04d-%02d-%02dT%02d:%02d:%02d", st.wYear, st.wMonth, st.wDay, st.wHour, st.wMinute, st.wSecond);
    return buf;
}
bool EnsureDirectory(const std::wstring& path) {
    int r = SHCreateDirectoryExW(NULL, path.c_str(), NULL);
    return r == ERROR_SUCCESS || r == ERROR_ALREADY_EXISTS || r == ERROR_FILE_EXISTS;
}
std::string JsonEscape(const std::wstring& s) {
    std::wstring out;
    for (size_t i = 0; i < s.size(); i++) {
        wchar_t c = s[i];
        if (c == L'"') out += L"\\\"";
        else if (c == L'\\') out += L"\\\\";
        else if (c == L'\n') out += L"\\n";
        else if (c == L'\r') out += L"\\r";
        else if (c == L'\t') out += L"\\t";
        else if (c < 32) {
            wchar_t buf[8];
            swprintf(buf, 8, L"\\u%04x", (unsigned int)c);
            out += buf;
        } else out += c;
    }
    return WideToUtf8(out);
}
bool ReadFileBytes(const std::wstring& path, std::string& out) {
    HANDLE h = CreateFileW(path.c_str(), GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE, NULL, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, NULL);
    if (h == INVALID_HANDLE_VALUE) return false;
    LARGE_INTEGER size = {};
    if (!GetFileSizeEx(h, &size) || size.QuadPart < 0 || size.QuadPart > 64 * 1024 * 1024) {
        CloseHandle(h);
        return false;
    }
    out.assign((size_t)size.QuadPart, '\0');
    DWORD total = 0;
    while (total < (DWORD)size.QuadPart) {
        DWORD got = 0;
        DWORD want = (DWORD)size.QuadPart - total;
        if (!ReadFile(h, &out[total], want, &got, NULL) || got == 0) break;
        total += got;
    }
    out.resize(total);
    CloseHandle(h);
    return true;
}
bool WriteFileBytes(const std::wstring& path, const std::string& data) {
    std::wstring tmp = path + L".tmp";
    HANDLE h = CreateFileW(tmp.c_str(), GENERIC_WRITE, 0, NULL, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, NULL);
    if (h == INVALID_HANDLE_VALUE) return false;
    DWORD written = 0;
    BOOL ok = WriteFile(h, data.data(), (DWORD)data.size(), &written, NULL);
    CloseHandle(h);
    if (!ok || written != (DWORD)data.size()) {
        DeleteFileW(tmp.c_str());
        return false;
    }
    if (!MoveFileExW(tmp.c_str(), path.c_str(), MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH)) {
        DeleteFileW(tmp.c_str());
        return false;
    }
    return true;
}
void PostUiEvent(int code, int value, unsigned long long bytes, const std::wstring& text) {
    if (!g_app.hwnd || !IsWindow(g_app.hwnd)) return;
    UiEvent* e = new UiEvent();
    e->code = code;
    e->value = value;
    e->bytes = bytes;
    e->text = text;
    if (!PostMessageW(g_app.hwnd, WM_APP_EVENT, 0, (LPARAM)e)) delete e;
}
void AppendLogFile(HANDLE h, const std::wstring& line) {
    if (h == INVALID_HANDLE_VALUE || h == NULL) return;
    std::string s = WideToUtf8(line);
    s += "\r\n";
    DWORD written = 0;
    WriteFile(h, s.data(), (DWORD)s.size(), &written, NULL);
}
