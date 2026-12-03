#pragma once
#ifndef UNICODE
#define UNICODE
#endif
#ifndef _UNICODE
#define _UNICODE
#endif
#ifndef _WIN32_WINNT
#define _WIN32_WINNT 0x0601
#endif
#include <windows.h>
#include <commctrl.h>
#include <string>
#include <vector>
#include <atomic>
struct RootItem {
    std::wstring id;
    std::wstring name;
    std::wstring path;
    bool exists;
    bool checked;
    unsigned long long bytes;
    bool scanned;
    RootItem() : exists(false), checked(true), bytes(0), scanned(false) {}
};
struct JobResult {
    std::wstring id;
    std::wstring source;
    std::wstring target;
    std::wstring status;
    int exitCode;
    unsigned long long estimated;
    unsigned long long copied;
    unsigned long long durationMs;
    std::vector<std::wstring> errors;
    JobResult() : exitCode(0), estimated(0), copied(0), durationMs(0) {}
};
struct BackupJob {
    std::wstring id;
    std::wstring name;
    std::wstring source;
    std::wstring target;
    std::vector<std::wstring> excludes;
    unsigned long long estimate;
    BackupJob() : estimate(0) {}
};
struct AppState {
    HWND hwnd;
    HWND tree;
    HWND destEdit;
    HWND browseBtn;
    HWND freeLabel;
    HWND retryEdit;
    HWND backupChk;
    HWND startBtn;
    HWND cancelBtn;
    HWND openBtn;
    HWND progress;
    HWND status;
    HWND logEdit;
    HFONT uiFont;
    HFONT monoFont;
    int dpi;
    std::wstring exeDir;
    std::wstring destination;
    int retry;
    bool useBackupMode;
    bool busy;
    bool scanning;
    std::atomic<bool> cancel;
    HANDLE workerThread;
    HTREEITEM rootNodes[5] = { 0, 0, 0, 0, 0 };
    std::vector<RootItem> roots;
    AppState() : hwnd(0), tree(0), destEdit(0), browseBtn(0), freeLabel(0), retryEdit(0), backupChk(0), startBtn(0), cancelBtn(0), openBtn(0), progress(0), status(0), logEdit(0), uiFont(0), monoFont(0), dpi(96), retry(1), useBackupMode(true), busy(false), scanning(false), cancel(false), workerThread(0) {}
};
extern AppState g_app;
extern std::atomic<HANDLE> g_jobObject;
enum UiEventCode {
    EV_SCAN_ROOT = 1,
    EV_SCAN_DONE,
    EV_JOB_STATUS,
    EV_JOB_PROGRESS,
    EV_JOB_DONE
};
struct UiEvent {
    int code;
    int value;
    unsigned long long bytes;
    std::wstring text;
    UiEvent() : code(0), value(0), bytes(0) {}
};
const UINT WM_APP_EVENT = WM_APP + 1;
const UINT WM_APP_INIT = WM_APP + 2;
std::wstring GetExeDir();
std::wstring JoinPath(const std::wstring& a, const std::wstring& b);
std::wstring NormalizePath(const std::wstring& p);
std::wstring LongPath(const std::wstring& p);
bool IsPathInside(const std::wstring& child, const std::wstring& parent);
std::wstring FormatBytes(unsigned long long b);
std::wstring Utf8ToWide(const std::string& s);
std::string WideToUtf8(const std::wstring& s);
std::wstring AnsiToWide(const std::string& s, UINT cp);
bool IsElevated();
void RelaunchElevated();
void EnableBackupPrivilege();
void SetDpiAware();
int GetWindowDpi(HWND hwnd);
void ApplyFont(HWND h, HFONT f);
unsigned long long GetDiskFree(const std::wstring& path);
std::wstring QuoteArg(const std::wstring& a);
std::wstring NowStamp();
std::wstring NowIso();
bool EnsureDirectory(const std::wstring& path);
std::string JsonEscape(const std::wstring& s);
bool ReadFileBytes(const std::wstring& path, std::string& out);
bool WriteFileBytes(const std::wstring& path, const std::string& data);
void PostUiEvent(int code, int value, unsigned long long bytes, const std::wstring& text);
void AppendLogFile(HANDLE h, const std::wstring& line);
void BuildRoots();
void LoadConfig();
void SaveConfig();
void ScanStart();
void ScanCancel();
void BackupStart(const std::vector<BackupJob>& jobs);
void CreateUi(HWND hwnd);
void LayoutUi();
void SetBusy(bool busy);
void AppendLog(const std::wstring& text);
void UpdateFreeSpaceLabel();
void RefreshRootRow(int index);
void HandleUiEvent(UiEvent* e);
void HandleTreeNotify(LPNMHDR hdr);
void ApplyRootChecks();
void HandleCommand(int id);
void UpdateDpi(HWND hwnd);
void OnBrowse();
void OnStart();
void OnCancel();
void OnOpen();
