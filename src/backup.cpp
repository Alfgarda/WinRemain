#include "app.h"
#include <cstdlib>
#include <cstdio>
struct BackupContext {
    std::vector<BackupJob> jobs;
    std::wstring destination;
    int retry;
    bool useBackupMode;
    unsigned long long totalEstimate;
    BackupContext() : retry(1), useBackupMode(true), totalEstimate(0) {}
};
static std::wstring OsVersion() {
    typedef LONG(WINAPI* RtlGetVersionFn)(OSVERSIONINFOW*);
    OSVERSIONINFOW vi = {};
    vi.dwOSVersionInfoSize = sizeof(vi);
    HMODULE ntdll = GetModuleHandleW(L"ntdll.dll");
    if (ntdll) {
        RtlGetVersionFn f = (RtlGetVersionFn)GetProcAddress(ntdll, "RtlGetVersion");
        if (f && f(&vi) == 0) {
            wchar_t buf[64];
            swprintf(buf, 64, L"%lu.%lu.%lu", vi.dwMajorVersion, vi.dwMinorVersion, vi.dwBuildNumber);
            return buf;
        }
    }
    return L"";
}
static std::wstring ComputerName() {
    wchar_t buf[256];
    DWORD n = 256;
    if (!GetComputerNameW(buf, &n)) return L"";
    return std::wstring(buf, n);
}
static void ParseLine(const std::string& line, unsigned long long& copied, std::vector<std::wstring>& errors, std::wstring& wide) {
    wide = AnsiToWide(line, CP_OEMCP);
    if (wide.find(L"ERROR") != std::wstring::npos || wide.find(L"错误") != std::wstring::npos) {
        if (errors.size() < 20) errors.push_back(wide);
    }
    size_t p = 0;
    int field = 0;
    while (p <= line.size()) {
        size_t q = line.find('\t', p);
        if (q == std::string::npos) q = line.size();
        size_t a = p;
        size_t b = q;
        while (a < b && (line[a] == ' ' || line[a] == '\t' || line[a] == '\r')) a++;
        while (b > a && (line[b - 1] == ' ' || line[b - 1] == '\t' || line[b - 1] == '\r')) b--;
        if (field > 0 && b > a) {
            bool digits = true;
            for (size_t i = a; i < b; i++) {
                if (line[i] < '0' || line[i] > '9') {
                    digits = false;
                    break;
                }
            }
            if (digits) {
                copied += strtoull(line.substr(a, b - a).c_str(), NULL, 10);
                break;
            }
        }
        field++;
        if (q >= line.size()) break;
        p = q + 1;
    }
}
static int RunRobocopy(BackupContext* ctx, const BackupJob& job, unsigned long long baseBytes, size_t jobIndex, unsigned long long& copied, std::vector<std::wstring>& errors, HANDLE log) {
    std::wstring cmd = L"robocopy " + QuoteArg(job.source) + L" " + QuoteArg(job.target) + L" /E /COPY:DAT /DCOPY:DAT /XJ /NP /NDL /NJH /R:" + std::to_wstring(ctx->retry) + L" /W:1 /MT:8";
    if (ctx->useBackupMode) cmd += L" /B";
    if (!job.excludes.empty()) {
        cmd += L" /XD";
        for (size_t i = 0; i < job.excludes.size(); i++) cmd += L" " + QuoteArg(job.excludes[i]);
    }
    std::vector<wchar_t> cmdBuf(cmd.begin(), cmd.end());
    cmdBuf.push_back(0);
    HANDLE readEnd = NULL;
    HANDLE writeEnd = NULL;
    SECURITY_ATTRIBUTES sa = {};
    sa.nLength = sizeof(sa);
    sa.bInheritHandle = TRUE;
    if (!CreatePipe(&readEnd, &writeEnd, &sa, 0)) return 8;
    SetHandleInformation(readEnd, HANDLE_FLAG_INHERIT, 0);
    STARTUPINFOW si = {};
    si.cb = sizeof(si);
    si.dwFlags = STARTF_USESTDHANDLES;
    si.hStdOutput = writeEnd;
    si.hStdError = writeEnd;
    PROCESS_INFORMATION pi = {};
    HANDLE jobObject = CreateJobObjectW(NULL, NULL);
    if (jobObject) {
        JOBOBJECT_EXTENDED_LIMIT_INFORMATION li = {};
        li.BasicLimitInformation.LimitFlags = JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE;
        SetInformationJobObject(jobObject, JobObjectExtendedLimitInformation, &li, sizeof(li));
    }
    BOOL ok = CreateProcessW(NULL, cmdBuf.data(), NULL, NULL, TRUE, CREATE_SUSPENDED | CREATE_NO_WINDOW, NULL, NULL, &si, &pi);
    if (!ok) {
        DWORD err = GetLastError();
        if (jobObject) CloseHandle(jobObject);
        CloseHandle(readEnd);
        CloseHandle(writeEnd);
        errors.push_back(L"无法启动 robocopy，错误码 " + std::to_wstring(err));
        return 8;
    }
    if (jobObject) {
        AssignProcessToJobObject(jobObject, pi.hProcess);
        g_jobObject.store(jobObject);
    }
    ResumeThread(pi.hThread);
    CloseHandle(pi.hThread);
    CloseHandle(writeEnd);
    std::string buffer;
    char chunk[8192];
    DWORD got = 0;
    unsigned long long lastPost = 0;
    unsigned long long lineCount = 0;
    while (ReadFile(readEnd, chunk, sizeof(chunk), &got, NULL) && got > 0) {
        buffer.append(chunk, got);
        size_t pos = 0;
        while ((pos = buffer.find('\n')) != std::string::npos) {
            std::string line = buffer.substr(0, pos);
            buffer.erase(0, pos + 1);
            if (!line.empty() && line.back() == '\r') line.pop_back();
            if (line.empty()) continue;
            std::wstring wide;
            ParseLine(line, copied, errors, wide);
            if (lineCount < 3000) {
                AppendLogFile(log, wide);
                lineCount++;
            }
            unsigned long long now = GetTickCount64();
            if (now - lastPost > 300) {
                lastPost = now;
                int pct = 0;
                if (ctx->totalEstimate > 0) {
                    unsigned long long done = baseBytes + copied;
                    pct = (int)(done * 100ULL / ctx->totalEstimate);
                    if (pct > 99) pct = 99;
                } else if (!ctx->jobs.empty()) {
                    pct = (int)(jobIndex * 100ULL / ctx->jobs.size());
                    if (pct > 99) pct = 99;
                }
                PostUiEvent(EV_JOB_PROGRESS, pct, baseBytes + copied, L"正在备份 " + job.name + L"（已复制 " + FormatBytes(copied) + L"）");
            }
        }
    }
    CloseHandle(readEnd);
    WaitForSingleObject(pi.hProcess, INFINITE);
    DWORD code = 8;
    GetExitCodeProcess(pi.hProcess, &code);
    CloseHandle(pi.hProcess);
    if (jobObject) {
        g_jobObject.store(NULL);
        CloseHandle(jobObject);
    }
    return (int)code;
}
static void WriteManifest(BackupContext* ctx, const std::vector<JobResult>& results, const std::wstring& start, const std::wstring& finish) {
    std::string j = "{";
    j += "\"schemaVersion\":1,";
    j += "\"toolVersion\":\"0.1.0\",";
    j += "\"startedAt\":\"" + JsonEscape(start) + "\",";
    j += "\"finishedAt\":\"" + JsonEscape(finish) + "\",";
    j += "\"computerName\":\"" + JsonEscape(ComputerName()) + "\",";
    j += "\"osVersion\":\"" + JsonEscape(OsVersion()) + "\",";
    j += "\"elevated\":" + std::string(IsElevated() ? "true" : "false") + ",";
    j += "\"destination\":\"" + JsonEscape(ctx->destination) + "\",";
    j += "\"jobs\":[";
    for (size_t i = 0; i < results.size(); i++) {
        const JobResult& r = results[i];
        if (i > 0) j += ",";
        j += "{";
        j += "\"id\":\"" + JsonEscape(r.id) + "\",";
        j += "\"source\":\"" + JsonEscape(r.source) + "\",";
        j += "\"target\":\"" + JsonEscape(r.target) + "\",";
        j += "\"status\":\"" + JsonEscape(r.status) + "\",";
        j += "\"robocopyExitCode\":" + std::to_string(r.exitCode) + ",";
        j += "\"estimatedBytes\":" + std::to_string(r.estimated) + ",";
        j += "\"copiedBytes\":" + std::to_string(r.copied) + ",";
        j += "\"durationMs\":" + std::to_string(r.durationMs) + ",";
        j += "\"errors\":[";
        for (size_t k = 0; k < r.errors.size(); k++) {
            if (k > 0) j += ",";
            j += "\"" + JsonEscape(r.errors[k]) + "\"";
        }
        j += "]}";
    }
    j += "]}";
    WriteFileBytes(JoinPath(ctx->destination, L"manifest.json"), j);
}
static DWORD WINAPI BackupProc(LPVOID param) {
    BackupContext* ctx = (BackupContext*)param;
    std::wstring start = NowIso();
    if (!EnsureDirectory(ctx->destination)) {
        PostUiEvent(EV_JOB_DONE, 0, 0, L"无法创建目标目录：" + ctx->destination);
        delete ctx;
        g_app.busy = false;
        return 1;
    }
    HANDLE log = CreateFileW(JoinPath(ctx->destination, L"backup.log").c_str(), GENERIC_WRITE, FILE_SHARE_READ, NULL, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, NULL);
    if (log != INVALID_HANDLE_VALUE) {
        const char bom[3] = { (char)0xEF, (char)0xBB, (char)0xBF };
        DWORD written = 0;
        WriteFile(log, bom, 3, &written, NULL);
        AppendLogFile(log, L"备份开始：" + start);
        AppendLogFile(log, L"目标目录：" + ctx->destination);
    }
    std::vector<JobResult> results;
    unsigned long long base = 0;
    unsigned long long totalCopied = 0;
    int okCount = 0;
    int failCount = 0;
    for (size_t i = 0; i < ctx->jobs.size(); i++) {
        if (g_app.cancel.load()) break;
        const BackupJob& job = ctx->jobs[i];
        JobResult jr;
        jr.id = job.id;
        jr.source = job.source;
        jr.target = job.target;
        jr.estimated = job.estimate;
        PostUiEvent(EV_JOB_STATUS, 0, 0, L"正在备份 " + job.name);
        AppendLogFile(log, L"[任务开始] " + job.name + L" → " + jr.target);
        unsigned long long t0 = GetTickCount64();
        EnsureDirectory(jr.target);
        unsigned long long copied = 0;
        int code = RunRobocopy(ctx, job, base, i, copied, jr.errors, log);
        jr.durationMs = GetTickCount64() - t0;
        jr.copied = copied;
        jr.exitCode = code;
        base += job.estimate;
        totalCopied += copied;
        if (g_app.cancel.load()) jr.status = L"canceled";
        else if (code >= 8) jr.status = L"failed";
        else if (code >= 4) jr.status = L"warning";
        else jr.status = L"success";
        if (jr.status == L"failed") failCount++;
        else if (jr.status == L"success" || jr.status == L"warning") okCount++;
        AppendLogFile(log, L"[任务结束] " + job.name + L" 状态=" + jr.status + L" 退出码=" + std::to_wstring(code) + L" 复制=" + FormatBytes(copied) + L" 用时=" + std::to_wstring(jr.durationMs) + L"ms");
        results.push_back(jr);
        int donePct = (int)(base * 100ULL / (ctx->totalEstimate ? ctx->totalEstimate : 1));
        if (donePct > 99) donePct = 99;
        PostUiEvent(EV_JOB_PROGRESS, donePct, base, L"已完成 " + job.name);
    }
    std::wstring finish = NowIso();
    WriteManifest(ctx, results, start, finish);
    std::wstring summary;
    if (g_app.cancel.load()) {
        summary = L"备份已取消。\n已复制：" + FormatBytes(totalCopied) + L"\n目标：" + ctx->destination;
    } else {
        summary = L"备份完成。\n成功：" + std::to_wstring(okCount) + L"个  失败：" + std::to_wstring(failCount) + L"个\n已复制：" + FormatBytes(totalCopied) + L"\n目标：" + ctx->destination;
    }
    AppendLogFile(log, summary);
    if (log != INVALID_HANDLE_VALUE) CloseHandle(log);
    PostUiEvent(EV_JOB_DONE, 100, totalCopied, summary);
    delete ctx;
    g_app.busy = false;
    return 0;
}
void BackupStart(const std::vector<BackupJob>& jobs) {
    BackupContext* ctx = new BackupContext();
    ctx->jobs = jobs;
    for (size_t i = 0; i < jobs.size(); i++) ctx->totalEstimate += jobs[i].estimate;
    ctx->destination = g_app.destination;
    ctx->retry = g_app.retry;
    ctx->useBackupMode = g_app.useBackupMode;
    g_app.cancel.store(false);
    g_app.busy = true;
    if (g_app.workerThread) {
        CloseHandle(g_app.workerThread);
        g_app.workerThread = NULL;
    }
    HANDLE h = CreateThread(NULL, 0, BackupProc, ctx, 0, NULL);
    if (h) g_app.workerThread = h;
    else {
        delete ctx;
        g_app.busy = false;
    }
}
