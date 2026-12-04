using System.IO;

namespace LauncherVI.Engine;

/// <summary>
/// 启动前的环境检查：游戏路径、缓存目录可写性，以及低完整性进程的识别。
/// 这些检查都在拉起端口进程之前完成，错误信息带上具体路径，避免用户只看到
/// “Access denied” 或端口一闪而过。
/// </summary>
internal static class LauncherPreflight
{
    private const string GameDirToken = "{gameDir}";
    private const string GameExeToken = "{gameExe}";

    internal static GamePathRequirement Analyze(RepositoryVersion? version, IEnumerable<string>? extraArgs = null) =>
        LauncherLaunchRequirements.Analyze(version, extraArgs);

    internal static GamePathRequirement Analyze(AdapterLaunch? launch, IEnumerable<string>? extraArgs = null)
    {
        if (launch is null)
            return LauncherPreflight.Analyze((RepositoryVersion?)null, extraArgs);

        bool needsDirectory = false;
        bool needsExecutable = false;

        void Scan(string? text)
        {
            if (string.IsNullOrEmpty(text))
                return;
            if (text.Contains(GameExeToken, StringComparison.OrdinalIgnoreCase))
                needsExecutable = true;
            if (text.Contains(GameDirToken, StringComparison.OrdinalIgnoreCase))
                needsDirectory = true;
        }

        void ScanItems(IEnumerable<LaunchTemplateItem>? items)
        {
            if (items is null)
                return;
            foreach (LaunchTemplateItem item in items)
            {
                Scan(item.Literal);
                Scan(item.Value);
                Scan(item.Arg);
                ScanItems(item.Args);
            }
        }

        ScanItems(launch.ArgsTemplate);
        ScanItems(launch.AlwaysArgs);
        foreach (string value in launch.Env.Values)
            Scan(value);
        foreach (string value in launch.EnvParams.Values)
            Scan(value);
        foreach (string argument in extraArgs ?? [])
            Scan(argument);

        return needsExecutable
            ? GamePathRequirement.Executable
            : needsDirectory
                ? GamePathRequirement.Directory
                : GamePathRequirement.None;
    }

    internal static bool CheckGamePath(LauncherSettings settings, GamePathRequirement requirement,
        string gameExe, out string error)
    {
        error = string.Empty;
        if (requirement == GamePathRequirement.None)
            return true;

        string gameDir = (settings.GameDir ?? string.Empty).Trim();
        if (gameDir.Length == 0)
        {
            error = "未设置游戏路径。这个版本启动时必须用到游戏目录，否则端口会把空路径当成参数。\n"
                    + "请到「设置 → 游戏目录」选择包含游戏可执行文件的文件夹。";
            return false;
        }

        if (!Directory.Exists(gameDir))
        {
            error = $"游戏目录不存在或已被移动：{gameDir}\n请到「设置 → 游戏目录」重新选择。";
            return false;
        }

        if (requirement == GamePathRequirement.Executable)
        {
            if (gameExe.Length == 0 || !File.Exists(gameExe))
            {
                error = gameExe.Length == 0
                    ? $"游戏目录已设置，但没有找到游戏可执行文件：\n{gameDir}\n请在「设置 → 游戏目录」重新检查。"
                    : $"游戏目录已设置，但游戏可执行文件不存在：\n{gameExe}\n请在「设置 → 游戏目录」重新检查。";
                return false;
            }
        }

        return true;
    }

    /// <summary>创建缓存目录并做一次真实写入/删除；返回的错误包含路径和异常原因。</summary>
    internal static bool EnsureCacheWritable(string cacheDir, out string error)
    {
        error = string.Empty;
        if (string.IsNullOrWhiteSpace(cacheDir))
        {
            error = "没有解析出着色器缓存目录。";
            return false;
        }

        try
        {
            Directory.CreateDirectory(cacheDir);
            string probe = Path.Combine(cacheDir, $".launcher-write-test-{Guid.NewGuid():N}.tmp");
            File.WriteAllText(probe, "launcher cache preflight");
            File.Delete(probe);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                                   or NotSupportedException or System.Security.SecurityException)
        {
            error = $"无法写入着色器缓存目录：\n{cacheDir}\n{ex.Message}";
            if (LauncherIntegrity.IsLow(LauncherIntegrity.Current()))
            {
                error += "\n\n当前启动器运行在低完整性级别（Low Integrity）。这通常是因为启动器位于带 Low 标签的目录下；"
                         + "请把启动器复制到普通目录（例如 %LOCALAPPDATA%\\LauncherVI-app）后重新运行，而不是继续重试。";
            }
            return false;
        }
    }

    internal static string DescribeEnvironment()
    {
        WindowsIntegrityLevel level = LauncherIntegrity.Current();
        return $"启动诊断：数据目录={LauncherPaths.DataDir}；安装目录={AppContext.BaseDirectory}；"
               + $"完整性级别={LauncherIntegrity.Describe(level)}";
    }

    internal static string? StartupWarning()
    {
        WindowsIntegrityLevel level = LauncherIntegrity.Current();
        if (!LauncherIntegrity.IsLow(level))
            return null;

        return $"当前启动器以 {LauncherIntegrity.Describe(level)} 运行，可能无法写入用户数据目录。"
               + "如果启动或着色器缓存失败，请把启动器移到普通目录后再试。";
    }

    internal static string CacheFailureHint(string message)
    {
        WindowsIntegrityLevel level = LauncherIntegrity.Current();
        if (LauncherIntegrity.IsLow(level))
            return message + "\n\n低完整性（Low Integrity）进程无法写入常规用户数据目录；请把启动器移到普通目录。";
        return message;
    }
}
