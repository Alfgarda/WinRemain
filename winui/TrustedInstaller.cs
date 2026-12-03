using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace WinRemain;

/// <summary>
/// 以 TrustedInstaller 身份运行子进程（与 NSudo 同原理的托管实现，不依赖任何外部 exe）。
/// 两步走：管理员进程用 winlogon 的 SYSTEM 令牌启动自身（--ti-helper 模式），
/// 该 SYSTEM 进程再把令牌的用户替换成 TrustedInstaller 并启动真正的子进程。
/// </summary>
internal static class TrustedInstaller
{
    private const string TiSidString = "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464";

    private const uint PROCESS_QUERY_INFORMATION = 0x0400;
    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
    private const uint TOKEN_ALL_ACCESS = 0xF01FF;
    private const uint TOKEN_DUPLICATE = 0x0002;
    private const uint TOKEN_QUERY = 0x0008;
    private const uint TOKEN_ASSIGN_PRIMARY = 0x0001;
    private const uint MAXIMUM_ALLOWED = 0x02000000;
    private const int SecurityImpersonation = 2;
    private const int TokenPrimary = 1;
    private const int TokenUser = 1;
    private const uint SE_PRIVILEGE_ENABLED = 0x2;
    private const uint CREATE_UNICODE_ENVIRONMENT = 0x00000400;
    private const uint CREATE_NO_WINDOW = 0x08000000;
    private const int STARTF_USESTDHANDLES = 0x100;
    private const uint GENERIC_WRITE = 0x40000000;
    private const uint GENERIC_READ = 0x80000000;
    private const uint FILE_SHARE_READ = 1;
    private const uint FILE_SHARE_WRITE = 2;
    private const uint CREATE_ALWAYS = 2;
    private const uint OPEN_EXISTING = 3;
    private const uint FILE_ATTRIBUTE_NORMAL = 0x80;
    private const int STD_INPUT_HANDLE = -10;
    private const uint WAIT_OBJECT_0 = 0;
    private const uint INFINITE = 0xFFFFFFFF;
    private const uint JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE = 0x2000;
    private const int JobObjectExtendedLimitInformation = 9;

    [StructLayout(LayoutKind.Sequential)]
    private struct TOKEN_USER { public IntPtr Sid; public uint Attributes; }

    [StructLayout(LayoutKind.Sequential)]
    private struct LUID { public uint Low; public int High; }

    [StructLayout(LayoutKind.Sequential)]
    private struct LUID_AND_ATTRIBUTES { public LUID Luid; public uint Attributes; }

    [StructLayout(LayoutKind.Sequential)]
    private struct TOKEN_PRIVILEGES { public uint Count; public LUID_AND_ATTRIBUTES Privilege; }

    [StructLayout(LayoutKind.Sequential)]
    private struct SECURITY_ATTRIBUTES { public int Length; public IntPtr SecurityDescriptor; public int InheritHandle; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct STARTUPINFO
    {
        public int cb;
        public string? lpReserved;
        public string? lpDesktop;
        public string? lpTitle;
        public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
        public short wShowWindow, cbReserved2;
        public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESS_INFORMATION { public IntPtr hProcess, hThread; public int dwProcessId, dwThreadId; }

    [StructLayout(LayoutKind.Sequential)]
    private struct JOBOBJECT_BASIC_LIMIT_INFORMATION
    {
        public long PerProcessUserTimeLimit, PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize, MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass, SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IO_COUNTERS
    {
        public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount;
        public ulong ReadTransferCount, WriteTransferCount, OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
    {
        public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;
        public IO_COUNTERS IoInfo;
        public UIntPtr ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed;
    }

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool DuplicateTokenEx(IntPtr existing, uint access, IntPtr attrs, int impLevel, int tokenType, out IntPtr newToken);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool SetTokenInformation(IntPtr token, int infoClass, IntPtr info, int infoLen);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool GetTokenInformation(IntPtr token, int infoClass, IntPtr info, int infoLen, out int retLen);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool ConvertStringSidToSid(string str, out IntPtr sid);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern int GetLengthSid(IntPtr sid);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool LookupPrivilegeValue(string? system, string name, out LUID luid);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool AdjustTokenPrivileges(IntPtr token, bool disableAll, ref TOKEN_PRIVILEGES newState, int bufferLen, IntPtr prevState, IntPtr returnLen);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CreateProcessAsUser(IntPtr token, string? app, string cmdLine, IntPtr processAttrs, IntPtr threadAttrs,
        bool inheritHandles, uint flags, IntPtr env, string? cwd, ref STARTUPINFO startup, out PROCESS_INFORMATION info);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CreateProcessWithTokenW(IntPtr token, uint logonFlags, string? app, string cmdLine, uint flags,
        IntPtr env, string? cwd, ref STARTUPINFO startup, out PROCESS_INFORMATION info);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GetStdHandle(int which);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateFile(string name, uint access, uint share, ref SECURITY_ATTRIBUTES attrs, uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint WaitForSingleObject(IntPtr handle, uint ms);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetExitCodeProcess(IntPtr process, out int code);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool TerminateProcess(IntPtr process, uint code);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateJobObject(IntPtr attrs, string? name);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetInformationJobObject(IntPtr job, int infoClass, IntPtr info, int len);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool TerminateJobObject(IntPtr job, uint code);

    [DllImport("advapi32.dll")]
    private static extern IntPtr FreeSid(IntPtr sid);

    [DllImport("kernel32.dll", EntryPoint = "RtlMoveMemory")]
    private static extern void CopyMemory(IntPtr dest, IntPtr src, IntPtr len);

    public const int Unavailable = int.MinValue;
    /// <summary>最近一次失败的原因（诊断用）。</summary>
    public static string LastError = "";

    /// <summary>把本进程的特权打开（管理员默认是关闭状态）。</summary>
    private static bool EnablePrivilege(string name)
    {
        try
        {
            if (!OpenProcessToken(GetCurrentProcess(), TOKEN_ALL_ACCESS, out var token)) return false;
            try
            {
                if (!LookupPrivilegeValue(null, name, out var luid)) return false;
                var tp = new TOKEN_PRIVILEGES
                {
                    Count = 1,
                    Privilege = new LUID_AND_ATTRIBUTES { Luid = luid, Attributes = SE_PRIVILEGE_ENABLED }
                };
                if (!AdjustTokenPrivileges(token, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero)) return false;
                return Marshal.GetLastWin32Error() == 0;
            }
            finally { CloseHandle(token); }
        }
        catch { return false; }
    }

    /// <summary>当前进程是否已以管理员身份运行（提权通道的前提）。</summary>
    public static bool IsElevated()
    {
        try
        {
            using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
            return new System.Security.Principal.WindowsPrincipal(identity)
                .IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
        }
        catch { return false; }
    }

    /// <summary>取同会话 winlogon.exe 的 SYSTEM 主令牌副本。</summary>
    private static IntPtr SystemToken()
    {
        int current = -1;
        try { current = Process.GetCurrentProcess().SessionId; } catch { }
        var candidates = new List<(int pid, bool same)>();
        try
        {
            foreach (var p in Process.GetProcessesByName("winlogon"))
            {
                try { candidates.Add((p.Id, p.SessionId == current)); } catch { }
                p.Dispose();
            }
        }
        catch { }
        candidates.Sort((a, b) => b.same.CompareTo(a.same));
        var diag = new StringBuilder();
        diag.Append("debug=").Append(EnablePrivilege("SeDebugPrivilege")).Append(';');
        foreach (var (pid, _) in candidates)
        {
            var token = TokenOfProcess(pid, diag);
            if (token != IntPtr.Zero) return token;
        }
        LastError = "no system token " + diag;
        return IntPtr.Zero;
    }

    private static IntPtr TokenOfProcess(int pid, StringBuilder diag)
    {
        var hProc = OpenProcess(PROCESS_QUERY_INFORMATION, false, pid);
        if (hProc == IntPtr.Zero)
        {
            diag.Append("pid").Append(pid).Append(":OP").Append(Marshal.GetLastWin32Error()).Append(';');
            hProc = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        }
        if (hProc == IntPtr.Zero)
        {
            diag.Append("pid").Append(pid).Append(":OPL").Append(Marshal.GetLastWin32Error()).Append(';');
            return IntPtr.Zero;
        }
        try
        {
            foreach (var mask in new uint[] { TOKEN_ALL_ACCESS, TOKEN_DUPLICATE | TOKEN_QUERY | TOKEN_ASSIGN_PRIMARY, TOKEN_DUPLICATE | TOKEN_QUERY, TOKEN_QUERY })
            {
                if (!OpenProcessToken(hProc, mask, out var token))
                {
                    diag.Append("pid").Append(pid).Append(":OPT").Append(mask.ToString("X")).Append('=').Append(Marshal.GetLastWin32Error()).Append(';');
                    continue;
                }
                try
                {
                    if (DuplicateTokenEx(token, TOKEN_ALL_ACCESS, IntPtr.Zero, SecurityImpersonation, TokenPrimary, out var dup)) return dup;
                    diag.Append("pid").Append(pid).Append(":DUP").Append(Marshal.GetLastWin32Error()).Append(';');
                    if (DuplicateTokenEx(token, MAXIMUM_ALLOWED, IntPtr.Zero, SecurityImpersonation, TokenPrimary, out dup)) return dup;
                    diag.Append("pid").Append(pid).Append(":DUPMAX").Append(Marshal.GetLastWin32Error()).Append(';');
                }
                finally { CloseHandle(token); }
            }
            return IntPtr.Zero;
        }
        finally { CloseHandle(hProc); }
    }

    /// <summary>
    /// Get a TrustedInstaller primary token: reuse the running TrustedInstaller.exe service token,
    /// starting the service with sc.exe when it is not running.
    /// </summary>
    private static IntPtr TrustedInstallerToken()
    {
        EnablePrivilege("SeDebugPrivilege");
        var diag = new StringBuilder();
        int pid = FindProcessByName("TrustedInstaller");
        if (pid <= 0)
        {
            try
            {
                using var sc = Process.Start(new ProcessStartInfo("sc.exe", "start TrustedInstaller")
                { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true });
                sc?.WaitForExit(15000);
            }
            catch (Exception ex) { diag.Append("sc:").Append(ex.Message).Append(';'); }
            for (int k = 0; k < 20 && pid <= 0; k++)
            {
                Thread.Sleep(300);
                pid = FindProcessByName("TrustedInstaller");
            }
        }
        if (pid <= 0)
        {
            LastError = "ti: service not running " + diag;
            return IntPtr.Zero;
        }
        var token = TokenOfProcess(pid, diag);
        if (token == IntPtr.Zero) LastError = "ti: token " + diag;
        return token;
    }

    /// <summary>用指定令牌启动进程，可把 stdout/stderr 重定向到文件。</summary>
    private static TokenProcess? StartWithToken(IntPtr token, string exe, string args, string? cwd, string? outFile)
    {
        IntPtr hOut = IntPtr.Zero;
        IntPtr hIn = IntPtr.Zero;
        var sa = new SECURITY_ATTRIBUTES { Length = Marshal.SizeOf<SECURITY_ATTRIBUTES>(), InheritHandle = 1 };
        var si = new STARTUPINFO { cb = Marshal.SizeOf<STARTUPINFO>() };
        if (outFile != null)
        {
            hOut = CreateFile(outFile, GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE, ref sa, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, IntPtr.Zero);
            if (hOut == IntPtr.Zero || hOut == new IntPtr(-1)) return null;
            hIn = CreateFile("NUL", GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE, ref sa, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, IntPtr.Zero);
            if (hIn == IntPtr.Zero || hIn == new IntPtr(-1))
            {
                CloseHandle(hOut);
                return null;
            }
            si.dwFlags = STARTF_USESTDHANDLES;
            si.hStdInput = hIn;
            si.hStdOutput = hOut;
            si.hStdError = hOut;
        }
        else
        {
            si.dwFlags = STARTF_USESTDHANDLES;
            si.hStdInput = GetStdHandle(STD_INPUT_HANDLE);
        }
        string cmdLine = "\"" + exe + "\"" + (args.Length > 0 ? " " + args : "");
        try
        {
            if (!CreateProcessAsUser(token, exe, cmdLine, IntPtr.Zero, IntPtr.Zero, true,
                    CREATE_UNICODE_ENVIRONMENT | CREATE_NO_WINDOW, IntPtr.Zero, cwd, ref si, out var pi))
            {
                int err = Marshal.GetLastWin32Error();
                EnablePrivilege("SeImpersonatePrivilege");
                if (CreateProcessWithTokenW(token, 0, exe, cmdLine, CREATE_UNICODE_ENVIRONMENT | CREATE_NO_WINDOW, IntPtr.Zero, cwd, ref si, out pi))
                {
                    CloseHandle(pi.hThread);
                    return new TokenProcess(pi.hProcess, pi.dwProcessId);
                }
                LastError = "create failed: asUser=" + err + " withToken=" + Marshal.GetLastWin32Error() + " cmd=" + cmdLine;
                return null;
            }
            CloseHandle(pi.hThread);
            return new TokenProcess(pi.hProcess, pi.dwProcessId);
        }
        finally
        {
            if (hOut != IntPtr.Zero) CloseHandle(hOut);
            if (hIn != IntPtr.Zero) CloseHandle(hIn);
        }
    }

    /// <summary>把裸 exe 名（robocopy.exe 等）解析成完整路径，CreateProcessAsUser 不会搜索 PATH。</summary>
    private static string ResolveExe(string exe)
    {
        try
        {
            if (exe.IndexOf('\\') >= 0 || exe.IndexOf('/') >= 0) return exe;
            var sys = Environment.GetFolderPath(Environment.SpecialFolder.System);
            var candidate = Path.Combine(sys, exe);
            if (File.Exists(candidate)) return candidate;
            var sys32 = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Sysnative", exe);
            if (File.Exists(sys32)) return sys32;
        }
        catch { }
        return exe;
    }

    /// <summary>
    /// 管理员进程调用：以 TrustedInstaller 身份运行 exe，stdout/stderr 写入 logFile，退出码写入 codeFile。
    /// 不可用时返回 <see cref="Unavailable"/>。
    /// </summary>
    public static TokenProcess? Start(string exe, string args, string logFile, string codeFile, string? cwd)
    {
        var self = Environment.ProcessPath;
        if (string.IsNullOrEmpty(self) || !IsElevated()) return null;
        exe = ResolveExe(exe);
        // 任务文件：避免多层命令行引号转义丢失（NSudo 时代的教训）。
        var jobFile = Path.Combine(Path.GetDirectoryName(codeFile) ?? Path.GetTempPath(), "job.txt");
        try
        {
            File.WriteAllLines(jobFile, new[]
            {
                exe,
                args,
                logFile,
                codeFile,
                cwd ?? Path.GetDirectoryName(exe) ?? ""
            }, new UTF8Encoding(false));
        }
        catch (Exception ex) { LastError = "jobfile: " + ex.Message; return null; }

        EnablePrivilege("SeDebugPrivilege");
        EnablePrivilege("SeAssignPrimaryTokenPrivilege");
        EnablePrivilege("SeIncreaseQuotaPrivilege");
        EnablePrivilege("SeImpersonatePrivilege");
        var token = SystemToken();
        if (token == IntPtr.Zero) { if (LastError.Length == 0) LastError = "no system token"; return null; }
        try
        {
            var tp = StartWithToken(token, self, "--ti-helper \"" + jobFile + "\"", AppContext.BaseDirectory, null);
            if (tp == null) LastError = "create helper failed: " + Marshal.GetLastWin32Error();
            return tp;
        }
        finally { CloseHandle(token); }
    }

    private static int FindProcessByName(string name)
    {
        try
        {
            foreach (var p in Process.GetProcessesByName(name))
            {
                int id = p.Id;
                p.Dispose();
                return id;
            }
        }
        catch { }
        return 0;
    }

    /// <summary>SYSTEM 辅助进程入口：读任务文件，换成 TrustedInstaller 令牌后启动真正的子进程。</summary>
    public static int RunHelper(string[] argv)
    {
        if (argv.Length < 2) return -1;
        string jobFile = argv[1];
        string logFile = "", codeFile = "";
        try
        {
            var lines = File.ReadAllLines(jobFile);
            if (lines.Length < 4) return -1;
            var exe = lines[0];
            var args = lines[1];
            logFile = lines[2];
            codeFile = lines[3];
            var cwd = lines.Length > 4 && lines[4].Length > 0 ? lines[4] : null;
            var token = TrustedInstallerToken();
            if (token == IntPtr.Zero)
            {
                File.WriteAllText(codeFile, Unavailable.ToString());
                File.AppendAllText(Path.Combine(Path.GetDirectoryName(codeFile) ?? Path.GetTempPath(), "ti.err"), "token fail: " + LastError + "\r\n");
                return -1;
            }
            int code;
            try
            {
                using var tp = StartWithToken(token, exe, args, cwd, logFile);
                if (tp == null)
                {
                    File.WriteAllText(codeFile, Unavailable.ToString());
                    File.AppendAllText(Path.Combine(Path.GetDirectoryName(codeFile) ?? Path.GetTempPath(), "ti.err"), "start fail: " + LastError + "\r\n");
                    return -1;
                }
                tp.WaitForExit();
                code = tp.ExitCode;
            }
            finally { CloseHandle(token); }
            File.WriteAllText(codeFile, code.ToString());
            return 0;
        }
        catch (Exception ex)
        {
            try
            {
                var dir = codeFile.Length > 0 ? Path.GetDirectoryName(codeFile) : null;
                File.WriteAllText(Path.Combine(dir ?? Path.GetTempPath(), "ti.err"), ex.ToString());
            }
            catch { }
            return -1;
        }
    }

    internal static int ReadCode(string codeFile)
    {
        try
        {
            if (!File.Exists(codeFile)) return Unavailable;
            var text = File.ReadAllText(codeFile).Trim();
            return int.TryParse(text, out int code) ? code : Unavailable;
        }
        catch { return Unavailable; }
    }

    /// <summary>句柄包装：可等待、取退出码、连子进程一起杀掉（Job 对象）。</summary>
    internal sealed class TokenProcess : IDisposable
    {
        private readonly IntPtr _handle;
        private readonly IntPtr _job;
        public int Id { get; }

        public TokenProcess(IntPtr handle, int pid)
        {
            _handle = handle;
            Id = pid;
            _job = CreateJobObject(IntPtr.Zero, null);
            if (_job != IntPtr.Zero)
            {
                var info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
                info.BasicLimitInformation.LimitFlags = JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE;
                int size = Marshal.SizeOf<JOBOBJECT_EXTENDED_LIMIT_INFORMATION>();
                var buf = Marshal.AllocHGlobal(size);
                try
                {
                    Marshal.StructureToPtr(info, buf, false);
                    SetInformationJobObject(_job, JobObjectExtendedLimitInformation, buf, size);
                }
                finally { Marshal.FreeHGlobal(buf); }
                AssignProcessToJobObject(_job, _handle);
            }
        }

        public bool HasExited => WaitForSingleObject(_handle, 0) == WAIT_OBJECT_0;

        public void WaitForExit() => WaitForSingleObject(_handle, INFINITE);

        public int ExitCode
        {
            get { GetExitCodeProcess(_handle, out int code); return code; }
        }

        public void Kill()
        {
            if (_job != IntPtr.Zero) TerminateJobObject(_job, 1);
            TerminateProcess(_handle, 1);
        }

        public void Dispose()
        {
            if (_job != IntPtr.Zero) CloseHandle(_job);
            if (_handle != IntPtr.Zero) CloseHandle(_handle);
        }
    }
}