using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace SteamLuaManager.Services;

// 内置内核离线安装：OpenSteamTool 目录下的 DLL 在编译时作为嵌入式资源打进主程序，
// 安装时直接按已探测到的 Steam 根目录落盘，全程不访问网络。
// 以 partial 形式挂在 OpenSteamToolService 上，复用其 Steam 路径探测、文件清单与入口归一逻辑。
public partial class OpenSteamToolService
{
    // 默认嵌入式资源名 = RootNamespace + 相对路径（点分隔），如 SteamLuaManager.OpenSteamTool.dwmapi.dll
    private const string EmbeddedResourcePrefix = "SteamLuaManager.OpenSteamTool.";
    private static readonly object BundledLock = new();
    private static Dictionary<string, byte[]>? _bundledDlls;
    private static readonly Regex VersionPattern = new(@"^v?\d+\.\d+\.\d+", RegexOptions.Compiled);

    // 读取程序集内嵌的内核 DLL（文件名 -> 字节），首次读取后常驻；只收安装白名单内的文件
    private static IReadOnlyDictionary<string, byte[]> LoadBundledDlls()
    {
        lock (BundledLock)
        {
            if (_bundledDlls != null) return _bundledDlls;
            var map = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            var assembly = Assembly.GetExecutingAssembly();
            foreach (var name in assembly.GetManifestResourceNames())
            {
                if (!name.StartsWith(EmbeddedResourcePrefix, StringComparison.Ordinal)) continue;
                var fileName = name.Substring(EmbeddedResourcePrefix.Length);
                if (!InstallWhitelist.Contains(fileName)) continue;
                using var stream = assembly.GetManifestResourceStream(name);
                if (stream == null) continue;
                using var ms = new MemoryStream();
                stream.CopyTo(ms);
                map[fileName] = ms.ToArray();
            }
            _bundledDlls = map;
            return map;
        }
    }

    /// <summary>主程序是否内嵌了完整的内置内核（核心 + 副加载器 + 注入入口）。</summary>
    public static bool HasBundledKernel
    {
        get
        {
            var dlls = LoadBundledDlls();
            return dlls.ContainsKey("OpenSteamTool.dll") &&
                   dlls.ContainsKey("xinput1_4.dll") &&
                   dlls.ContainsKey(DefaultInjectionEntry);
        }
    }

    /// <summary>读取内置内核 DLL 的版本号（与 GetLocalVersionAsync 同一套二进制标记位规则）。</summary>
    public static string? GetBundledVersion()
    {
        var dlls = LoadBundledDlls();
        return dlls.TryGetValue("OpenSteamTool.dll", out var bytes) ? ParseVersionFromBytes(bytes) : null;
    }

    // 从 DLL 字节流中找版本标记位后面的版本字符串；找不到返回 null
    internal static string? ParseVersionFromBytes(byte[] bytes)
    {
        for (var i = 0; i <= bytes.Length - 12; i++)
        {
            var found = true;
            for (var j = 0; j < VersionMarker.Length; j++)
            {
                if (bytes[i + j] != VersionMarker[j]) { found = false; break; }
            }
            if (!found) continue;

            var start = i + VersionMarker.Length;
            var end = start;
            while (end < bytes.Length && bytes[end] != 0) end++;
            if (end <= start) continue;
            var ver = Encoding.ASCII.GetString(bytes, start, end - start);
            if (VersionPattern.IsMatch(ver)) return ver;
        }
        return null;
    }

    /// <summary>离线安装内置内核：把内嵌 DLL 复制到 Steam 根目录，并做与在线安装一致的收尾整理。</summary>
    public async Task InstallBundledAsync(IProgress<string>? status = null, IProgress<int>? downloadProgress = null, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var steamPath = GetSteamPath() ?? throw new InvalidOperationException(L.Get("Svc_CantDetectSteamPath"));
        var dlls = LoadBundledDlls();
        if (!HasBundledKernel)
            throw new InvalidOperationException(L.Get("Kernel_BundledMissing"));

        // 目标文件被 Steam 占用时覆盖必失败，先探后写，免得改坏一半才报错
        foreach (var dll in KernelBodyDlls.Concat(InjectionEntryDlls))
        {
            var targetPath = Path.Combine(steamPath, dll);
            if (!File.Exists(targetPath)) continue;
            try
            {
                using var probe = new FileStream(targetPath, FileMode.Open, FileAccess.Write, FileShare.None);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                throw new InvalidOperationException(L.Get("Kernel_FileLocked", dll), ex);
            }
        }

        status?.Report(L.Get("Kernel_InstallingBundled"));
        var files = dlls.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToArray();
        for (var i = 0; i < files.Length; i++)
        {
            ct.ThrowIfCancellationRequested();
            var fileName = files[i];
            var targetPath = Path.Combine(steamPath, fileName);
            // 先写临时文件再原子替换，写入中断也不会留下半截 DLL 祸害 Steam
            var tmpPath = targetPath + ".bundled.tmp";
            try
            {
                await File.WriteAllBytesAsync(tmpPath, dlls[fileName], ct);
                File.Move(tmpPath, targetPath, overwrite: true);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                try { File.Delete(tmpPath); } catch { }
                throw;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                try { File.Delete(tmpPath); } catch { }
                throw new InvalidOperationException(L.Get("Kernel_FileLocked", fileName), ex);
            }
            downloadProgress?.Report((i + 1) * 100 / files.Length);
        }

        // 新文件已落盘，此时清掉旧的停用副本：原名与 .off 同时存在会让启用流程全走跳过分支
        foreach (var name in KernelBodyDlls.Concat(InjectionEntryDlls))
        {
            var stale = Path.Combine(steamPath, name + KernelDisabledSuffix);
            if (!File.Exists(stale)) continue;
            try
            {
                File.Delete(stale);
                LogService.Info(L.Get("LogCat_Kernel"), L.Get("Kernel_LogCleanStaleDisabled", name + KernelDisabledSuffix));
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException || ex is IOException)
            {
                LogService.Warn(L.Get("LogCat_Kernel"), L.Get("Kernel_LogStaleDeleteFailed", name + KernelDisabledSuffix, ex.Message));
            }
        }

        // 新版内核只用 dwmapi 入口：清掉旧版遗留的 version 入口与入口停用副本
        try
        {
            NormalizeInjectionEntry(steamPath);
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
        {
            throw new InvalidOperationException(L.Get("Kernel_EntryNormalizeFailed", ex.Message), ex);
        }

        if (!File.Exists(Path.Combine(steamPath, DefaultInjectionEntry)))
            throw new InvalidOperationException(L.Get("Kernel_ZipNoEntryDll"));

        status?.Report(L.Get("Kernel_Installed"));
        LogService.Info(L.Get("LogCat_Kernel"), L.Get("Kernel_LogBundledInstalled", steamPath, string.Join(", ", files)));
    }
}
