namespace LauncherVI.Engine;

/// <summary>启动前真正需要的游戏路径类型；None 表示该版本不读 {gameDir}/{gameExe}。</summary>
internal enum GamePathRequirement
{
    None = 0,
    Directory = 1,
    Executable = 2,
}

/// <summary>
/// 纯字符串判定，便于单元测试：只扫描启动/预编译模板，不接触注册表、进程或文件系统。
/// </summary>
internal static class LauncherLaunchRequirements
{
    private const string GameDirToken = "{gameDir}";
    private const string GameExeToken = "{gameExe}";

    internal static GamePathRequirement FromTemplates(IEnumerable<string?>? templates)
    {
        bool needsDirectory = false;
        bool needsExecutable = false;
        foreach (string? text in templates ?? [])
        {
            if (string.IsNullOrEmpty(text))
                continue;
            if (text.Contains(GameExeToken, StringComparison.OrdinalIgnoreCase))
                needsExecutable = true;
            if (text.Contains(GameDirToken, StringComparison.OrdinalIgnoreCase))
                needsDirectory = true;
        }

        return needsExecutable
            ? GamePathRequirement.Executable
            : needsDirectory
                ? GamePathRequirement.Directory
                : GamePathRequirement.None;
    }

    /// <summary>扫描版本启动与预编译契约，以及设置页追加的参数。</summary>
    internal static GamePathRequirement Analyze(RepositoryVersion? version, IEnumerable<string>? extraArgs = null)
    {
        if (version is null)
            return GamePathRequirement.None;

        var texts = new List<string?>
        {
            version.Launch.Executable,
            version.Launch.WorkingDirectory,
        };
        texts.AddRange(version.Launch.Arguments);
        texts.AddRange(version.Launch.Environment.Values);

        if (version.ShaderCache.Precompile is { } precompile)
        {
            texts.Add(precompile.WorkingDirectory);
            texts.AddRange(precompile.Arguments);
            texts.AddRange(precompile.Environment.Values);
        }

        texts.AddRange(extraArgs ?? []);
        return FromTemplates(texts);
    }
}
