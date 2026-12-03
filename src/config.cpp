#include "app.h"
#include <cwctype>
#include <cstdlib>
static bool JsonFind(const std::wstring& s, const wchar_t* key, size_t& pos) {
    std::wstring needle = L"\"";
    needle += key;
    needle += L"\"";
    size_t k = s.find(needle);
    if (k == std::wstring::npos) return false;
    size_t colon = s.find(L':', k + needle.size());
    if (colon == std::wstring::npos) return false;
    size_t i = colon + 1;
    while (i < s.size() && iswspace(s[i])) i++;
    pos = i;
    return i < s.size();
}
static std::wstring JsonGetString(const std::wstring& s, const wchar_t* key) {
    size_t pos = 0;
    if (!JsonFind(s, key, pos)) return std::wstring();
    if (s[pos] != L'"') return std::wstring();
    std::wstring out;
    for (size_t i = pos + 1; i < s.size(); i++) {
        wchar_t c = s[i];
        if (c == L'"') break;
        if (c == L'\\' && i + 1 < s.size()) {
            i++;
            wchar_t n = s[i];
            if (n == L'n') out += L'\n';
            else if (n == L'r') out += L'\r';
            else if (n == L't') out += L'\t';
            else if (n == L'u' && i + 4 < s.size()) {
                wchar_t hex[5] = { s[i + 1], s[i + 2], s[i + 3], s[i + 4], 0 };
                out += (wchar_t)wcstoul(hex, NULL, 16);
                i += 4;
            } else out += n;
        } else out += c;
    }
    return out;
}
static bool JsonGetBool(const std::wstring& s, const wchar_t* key, bool def) {
    size_t pos = 0;
    if (!JsonFind(s, key, pos)) return def;
    if (s.compare(pos, 4, L"true") == 0) return true;
    if (s.compare(pos, 5, L"false") == 0) return false;
    return def;
}
static int JsonGetInt(const std::wstring& s, const wchar_t* key, int def) {
    size_t pos = 0;
    if (!JsonFind(s, key, pos)) return def;
    return _wtoi(s.c_str() + pos);
}
static const wchar_t* RootKey(const std::wstring& id) {
    if (id == L"Applications") return L"rootApplications";
    if (id == L"UserProfile") return L"rootUserProfile";
    if (id == L"ProgramFiles") return L"rootProgramFiles";
    if (id == L"ProgramFilesX86") return L"rootProgramFilesX86";
    if (id == L"ProgramData") return L"rootProgramData";
    return L"rootUnknown";
}
static std::wstring DefaultDestination() {
    if (GetDriveTypeW(L"D:\\") == DRIVE_FIXED) return L"D:\\SystemBackup";
    return JoinPath(g_app.exeDir, L"Backup");
}
void BuildRoots() {
    g_app.roots.clear();
    RootItem apps;
    apps.id = L"Applications";
    apps.name = L"应用列表";
    apps.exists = true;
    apps.checked = false;
    apps.scanned = true;
    g_app.roots.push_back(apps);
    const wchar_t* ids[4] = { L"UserProfile", L"ProgramFiles", L"ProgramFilesX86", L"ProgramData" };
    const wchar_t* names[4] = { L"用户文件夹", L"Program Files", L"Program Files (x86)", L"ProgramData" };
    const wchar_t* envs[4] = { L"USERPROFILE", L"ProgramFiles", L"ProgramFiles(x86)", L"ProgramData" };
    for (int i = 0; i < 4; i++) {
        RootItem r;
        r.id = ids[i];
        r.name = names[i];
        wchar_t buf[32768];
        DWORD n = GetEnvironmentVariableW(envs[i], buf, 32768);
        if (n > 0 && n < 32768) {
            r.path = NormalizePath(buf);
            r.exists = true;
        }
        g_app.roots.push_back(r);
    }
}
void LoadConfig() {
    g_app.destination = DefaultDestination();
    std::string data;
    if (!ReadFileBytes(JoinPath(g_app.exeDir, L"config.json"), data)) return;
    std::wstring s = Utf8ToWide(data);
    std::wstring d = JsonGetString(s, L"destination");
    if (!d.empty()) g_app.destination = d;
    int retry = JsonGetInt(s, L"retry", 1);
    if (retry < 0) retry = 0;
    if (retry > 10) retry = 10;
    g_app.retry = retry;
    g_app.useBackupMode = JsonGetBool(s, L"useBackupMode", true);
    for (size_t i = 0; i < g_app.roots.size(); i++) {
        bool def = g_app.roots[i].id != L"Applications";
        g_app.roots[i].checked = JsonGetBool(s, RootKey(g_app.roots[i].id), def);
    }
}
void SaveConfig() {
    if (g_app.tree) {
        for (int i = 0; i < (int)g_app.roots.size() && i < 5; i++) {
            if (g_app.rootNodes[i]) g_app.roots[i].checked = TreeView_GetCheckState(g_app.tree, g_app.rootNodes[i]) != 0;
        }
    }
    std::string j = "{";
    j += "\"destination\":\"" + JsonEscape(g_app.destination) + "\",";
    j += "\"retry\":" + std::to_string(g_app.retry) + ",";
    j += "\"useBackupMode\":" + std::string(g_app.useBackupMode ? "true" : "false");
    for (size_t i = 0; i < g_app.roots.size(); i++) {
        j += ",\"";
        j += WideToUtf8(RootKey(g_app.roots[i].id));
        j += "\":";
        j += g_app.roots[i].checked ? "true" : "false";
    }
    j += "}";
    WriteFileBytes(JoinPath(g_app.exeDir, L"config.json"), j);
}
