using System.Diagnostics;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
namespace WinRemain;
public sealed class RegValueEntry
{
    public string Key { get; init; } = "";
    public string Name { get; init; } = "";
    public string Type { get; init; } = "String";
    public object? Data { get; init; }
}
public sealed class BackupJob
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Source { get; init; } = "";
    public string Target { get; init; } = "";
    public List<string> RegistryKeys { get; init; } = new();
    public List<string> Excludes { get; init; } = new();
    public List<string> ExcludeFiles { get; init; } = new();
    public List<string> Files { get; init; } = new();
    public List<string> Drivers { get; init; } = new();
    public List<RegValueEntry> RegValues { get; init; } = new();
    public List<string> NetworkProfiles { get; init; } = new();
}
public sealed class JobRecord
{
    public string Name { get; set; } = "";
    public string Source { get; set; } = "";
    public string Target { get; set; } = "";
    public int ExitCode { get; set; }
    public bool Success { get; set; }
    public int Attempts { get; set; }
}
public sealed class ManifestRecord
{
    public DateTime Started { get; set; }
    public DateTime Finished { get; set; }
    public string Destination { get; set; } = "";
    public int Failed { get; set; }
    public List<JobRecord> Jobs { get; set; } = new();
}
public sealed class BackupRunner
{
    private readonly Action<string> _log;
    private readonly Action<string> _status;
    private readonly Action<double> _progress;
    private readonly Func<BackupJob, string, Task<bool>> _askRetry;
    private readonly bool _useTrustedInstaller;
    private bool _elevationWarned;
    private static readonly Regex PercentRx = new(@"(\d{1,3})%", RegexOptions.Compiled);
    public BackupRunner(Action<string> log, Action<string> status, Action<double> progress, bool useTrustedInstaller,
        Func<BackupJob, string, Task<bool>> askRetry)
    {
        _log = log;
        _status = status;
        _progress = progress;
        _useTrustedInstaller = useTrustedInstaller && TrustedInstaller.IsElevated();
        _askRetry = askRetry;
    }
    public bool TrustedInstallerAvailable => _useTrustedInstaller;
    public async Task<int> RunAsync(IReadOnlyList<BackupJob> jobs, string destination, int retry, bool backupMode, CancellationToken token)
    {
        int failed = 0, index = 0;
        var records = new List<JobRecord>();
        var started = DateTime.Now;
        try
        {
            foreach (var job in jobs)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    if (job.RegistryKeys.Count > 0 || job.RegValues.Count > 0) Directory.CreateDirectory(Path.GetDirectoryName(job.Target)!);
                    else Directory.CreateDirectory(job.Target);
                }
                catch { }
                int code = -1, attempts = 0;
                while (true)
                {
                    token.ThrowIfCancellationRequested();
                    attempts++;
                    _status(Loc.T("正在备份：") + job.Name);
                    _log(attempts == 1 ? $"开始备份：{job.Name}" : $"重试备份：{job.Name}（第 {attempts} 次）");
                    code = await RunJobAsync(job, retry, backupMode, index, jobs.Count, token);
                    if (token.IsCancellationRequested) throw new OperationCanceledException(token);
                    if (code >= 0 && code < 8) break;
                    _log($"失败：{job.Name}，代码 {code}");
                    bool again = await _askRetry(job, DescribeCode(code));
                    if (!again) break;
                }
                bool ok = code >= 0 && code < 8;
                if (!ok) failed++;
                records.Add(new JobRecord { Name = job.Name, Source = job.Source, Target = job.Target, ExitCode = code, Success = ok, Attempts = attempts });
                _log(ok ? $"完成：{job.Name}" : $"跳过：{job.Name}");
                index++;
                _progress((double)index / jobs.Count);
            }
        }
        finally
        {
            WriteManifest(destination, started, records, failed);
        }
        return failed;
    }
    private static string DescribeCode(int code)
    {
        return code switch
        {
            8 => Loc.T("部分文件或文件夹无法复制（可能是权限不足）"),
            9 => Loc.T("源目录不存在或参数错误"),
            16 => Loc.T("无法访问源目录或目标目录"),
            -1 => Loc.T("执行失败，未获得返回结果"),
            _ => Loc.T("退出代码：") + code
        };
    }
    private Task<int> RunJobAsync(BackupJob job, int retry, bool backupMode, int index, int total, CancellationToken token)
    {
        Action<double> report = p => _progress((index + p) / total);
        if (job.RegValues.Count > 0) return Task.FromResult(WriteRegValues(job));
        if (job.Drivers.Count > 0) return ExportDriversAsync(job, report, token);
        if (job.NetworkProfiles.Count > 0) return ExportNetworkAsync(job, report, token);
        if (job.Files.Count > 0) return CopyFilesAsync(job, report, token);
        if (job.RegistryKeys.Count > 0) return ExportRegistrySetAsync(job.RegistryKeys, job.Target, report, token);
        return RunOneAsync(BuildArgs(job, retry, backupMode), report, token);
    }
    private int WriteRegValues(BackupJob job)
    {
        try
        {
            var sb = new StringBuilder();
            sb.Append("Windows Registry Editor Version 5.00\r\n\r\n");
            foreach (var group in job.RegValues.GroupBy(v => v.Key, StringComparer.OrdinalIgnoreCase))
            {
                sb.Append('[').Append(group.Key).Append("]\r\n");
                foreach (var value in group) sb.Append(FormatRegValue(value)).Append("\r\n");
                sb.Append("\r\n");
            }
            var dir = Path.GetDirectoryName(job.Target);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            if (Directory.Exists(job.Target)) Directory.Delete(job.Target, true);
            File.WriteAllText(job.Target, sb.ToString(), new UnicodeEncoding(false, true));
            return 0;
        }
        catch { return 1; }
    }
    private static string FormatRegValue(RegValueEntry value)
    {
        var name = "\"" + value.Name.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"=";
        switch (value.Type)
        {
            case "DWord":
                return name + "dword:" + ((uint)Convert.ToInt32(value.Data ?? 0)).ToString("X8");
            case "QWord":
                return name + "hex(b):" + BitConverter.ToString(BitConverter.GetBytes(Convert.ToInt64(value.Data ?? 0L))).Replace("-", "");
            case "Binary":
                return name + "hex:" + BitConverter.ToString(value.Data as byte[] ?? Array.Empty<byte>()).Replace("-", "");
            case "ExpandString":
            {
                var bytes = Encoding.Unicode.GetBytes((value.Data?.ToString() ?? "") + "\0");
                return name + "hex(2):" + BitConverter.ToString(bytes).Replace("-", "");
            }
            case "MultiString":
            {
                var text = value.Data as string[] ?? Array.Empty<string>();
                var bytes = Encoding.Unicode.GetBytes(string.Join("\0", text) + "\0\0");
                return name + "hex(7):" + BitConverter.ToString(bytes).Replace("-", "");
            }
            default:
                return name + "\"" + (value.Data?.ToString() ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
        }
    }
    private async Task<int> ExportDriversAsync(BackupJob job, Action<double> report, CancellationToken token)
    {
        int failed = 0;
        try { Directory.CreateDirectory(job.Target); } catch { }
        for (int i = 0; i < job.Drivers.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var inf = job.Drivers[i];
            var outDir = Path.Combine(job.Target, Path.GetFileNameWithoutExtension(inf));
            try { Directory.CreateDirectory(outDir); } catch { }
            int code = await RunExeAsync("pnputil.exe", $"/export-driver \"{inf}\" \"{outDir}\"", null, token);
            if (code != 0)
            {
                failed++;
                _log($"失败：导出驱动 {inf}，代码 {code}");
            }
            report((i + 1.0) / job.Drivers.Count);
        }
        return failed == 0 ? 0 : 1;
    }
    private async Task<int> ExportNetworkAsync(BackupJob job, Action<double> report, CancellationToken token)
    {
        int failed = 0;
        try { Directory.CreateDirectory(job.Target); } catch { }
        for (int i = 0; i < job.NetworkProfiles.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var name = job.NetworkProfiles[i];
            int code = await RunExeAsync("netsh.exe", $"wlan export profile name=\"{name}\" folder=\"{job.Target}\" key=clear", null, token);
            if (code != 0)
            {
                failed++;
                _log($"失败：导出网络 {name}，代码 {code}");
            }
            report((i + 1.0) / job.NetworkProfiles.Count);
        }
        return failed == 0 ? 0 : 1;
    }
    private async Task<int> CopyFilesAsync(BackupJob job, Action<double> report, CancellationToken token)
    {
        int failed = 0;
        for (int i = 0; i < job.Files.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var file = job.Files[i];
            try
            {
                var target = Path.Combine(job.Target, Path.GetFileName(file));
                await Task.Run(() => File.Copy(file, target, true), token);
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                failed++;
                _log($"失败：{file}，{ex.Message}");
            }
            report((i + 1.0) / job.Files.Count);
        }
        return failed == 0 ? 0 : 1;
    }
    private static string BuildArgs(BackupJob job, int retry, bool backupMode)
    {
        var sb = new StringBuilder();
        sb.Append(Quote(job.Source)).Append(' ').Append(Quote(job.Target));
        sb.Append(" /E /COPY:DAT /DCOPY:DAT /XJ /NP /NDL /NJH /R:").Append(Math.Max(0, retry)).Append(" /W:1 /MT:8");
        if (backupMode) sb.Append(" /B");
        foreach (var ex in job.Excludes) sb.Append(" /XD ").Append(Quote(ex));
        foreach (var fx in job.ExcludeFiles) sb.Append(" /XF ").Append(Quote(fx));
        return sb.ToString();
    }
    private static string Quote(string path) => "\"" + path + "\"";
    private async Task<int> ExportRegistrySetAsync(List<string> keys, string target, Action<double> report, CancellationToken token)
    {
        var parts = new List<string>();
        for (int i = 0; i < keys.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var temp = Path.Combine(Path.GetTempPath(), "wr_" + Guid.NewGuid().ToString("N") + ".reg");
            int code = await RunRegExportAsync(keys[i], temp, token);
            if (code == 0 && File.Exists(temp))
            {
                var text = File.ReadAllText(temp);
                var lines = text.Replace("\r\n", "\n").Split('\n');
                int start = lines.Length > 0 && lines[0].Contains("Windows Registry Editor", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
                parts.Add(string.Join("\n", lines.Skip(start)).Trim());
            }
            try { File.Delete(temp); } catch { }
            report((i + 1.0) / keys.Count);
        }
        var sb = new StringBuilder();
        sb.Append("Windows Registry Editor Version 5.00\r\n\r\n");
        foreach (var part in parts)
        {
            if (part.Length == 0) continue;
            sb.Append(part).Append("\r\n\r\n");
        }
        try { File.WriteAllText(target, sb.ToString(), new UnicodeEncoding(false, true)); } catch { }
        return parts.Count > 0 ? 0 : 1;
    }
    private Task<int> RunRegExportAsync(string key, string target, CancellationToken token)
        => RunExeAsync("reg.exe", $"export \"{key}\" \"{target}\" /y", null, token);
    private Task<int> RunOneAsync(string args, Action<double> report, CancellationToken token)
        => RunExeAsync("robocopy.exe", args, report, token);
    private async Task<int> RunExeAsync(string file, string args, Action<double>? report, CancellationToken token)
    {
        if (_useTrustedInstaller)
        {
            int elevated = await RunTrustedInstallerAsync(file, args, report, token);
            if (elevated != int.MinValue) return elevated;
            if (!_elevationWarned)
            {
                _elevationWarned = true;
                _log("提示：以 TrustedInstaller 权限执行未成功，已改用当前权限重试。");
            }
        }
        return await RunDirectAsync(file, args, report, token);
    }
    private async Task<int> RunDirectAsync(string file, string args, Action<double>? report, CancellationToken token)
    {
        var psi = new ProcessStartInfo(file, args)
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        using var p = new Process { StartInfo = psi };
        p.Start();
        using var reg = token.Register(() => { try { p.Kill(true); } catch { } });
        var readErr = p.StandardError.ReadToEndAsync();
        var pending = new StringBuilder();
        var buffer = new char[8192];
        int n;
        while ((n = await p.StandardOutput.ReadAsync(buffer.AsMemory())) > 0)
        {
            pending.Append(buffer, 0, n);
            int cut = LastBreak(pending);
            if (cut >= 0)
            {
                ScanBlock(pending.ToString(0, cut), report);
                pending.Remove(0, cut + 1);
            }
        }
        if (pending.Length > 0) ScanBlock(pending.ToString(), report);
        await p.WaitForExitAsync(CancellationToken.None);
        await readErr;
        return p.ExitCode;
    }
    private const int ElevationUnavailable = int.MinValue;
    private async Task<int> RunTrustedInstallerAsync(string file, string args, Action<double>? report, CancellationToken token)
    {
        var dir = Path.Combine(Path.GetTempPath(), "WinRemain", "job_" + Guid.NewGuid().ToString("N"));
        var logFile = Path.Combine(dir, "out.log");
        var codeFile = Path.Combine(dir, "out.code");
        try { Directory.CreateDirectory(dir); } catch { return ElevationUnavailable; }
        var proc = TrustedInstaller.Start(file, args, logFile, codeFile, null);
        if (proc == null)
        {
            CleanupDir(dir);
            return ElevationUnavailable;
        }
        using (proc)
        {
            long position = 0;
            try
            {
                while (!proc.HasExited)
                {
                    PumpLog(logFile, ref position, report);
                    await Task.Delay(250, token);
                }
                PumpLog(logFile, ref position, report);
            }
            catch (OperationCanceledException)
            {
                try { proc.Kill(); } catch { }
                CleanupDir(dir);
                throw;
            }
            proc.WaitForExit();
            int code = TrustedInstaller.ReadCode(codeFile);
            CleanupDir(dir);
            return code == int.MinValue ? ElevationUnavailable : code;
        }
    }
    private void PumpLog(string logFile, ref long position, Action<double>? report)
    {
        try
        {
            if (!File.Exists(logFile)) return;
            using var fs = new FileStream(logFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (fs.Length <= position) return;
            fs.Seek(position, SeekOrigin.Begin);
            var buffer = new byte[fs.Length - position];
            int read = fs.Read(buffer, 0, buffer.Length);
            if (read <= 0) return;
            position += read;
            var text = Encoding.UTF8.GetString(buffer, 0, read);
            ScanBlock(text, report);
        }
        catch { }
    }
    private static void CleanupDir(string dir)
    {
        try { Directory.Delete(dir, true); } catch { }
    }
    private static int LastBreak(StringBuilder sb)
    {
        for (int i = sb.Length - 1; i >= 0; i--)
        {
            if (sb[i] == '\r' || sb[i] == '\n') return i;
        }
        return -1;
    }
    private void ScanBlock(string block, Action<double>? report)
    {
        foreach (var raw in block.Split('\r', '\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            if (report != null)
            {
                var m = PercentRx.Match(line);
                if (m.Success && int.TryParse(m.Groups[1].Value, out int pct)) report(Math.Clamp(pct, 0, 100) / 100.0);
            }
            if (line.Contains("错误", StringComparison.Ordinal) || line.Contains("ERROR", StringComparison.Ordinal)) _log(line);
        }
    }
    private static void WriteManifest(string destination, DateTime started, List<JobRecord> records, int failed)
    {
        var manifest = new ManifestRecord { Started = started, Finished = DateTime.Now, Destination = destination, Failed = failed, Jobs = records };
        var json = JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        try { File.WriteAllText(Path.Combine(destination, "manifest.json"), json); } catch { }
    }
}
