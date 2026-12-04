namespace LauncherVI.Engine;

/// <summary>一次启动要跑的东西：exe、argv、环境、工作目录。全部是已展开的真实值。</summary>
internal sealed class LaunchPlan
{
    internal string Exe { get; init; } = string.Empty;
    internal List<string> Args { get; init; } = [];
    internal Dictionary<string, string> Env { get; init; } = new(StringComparer.Ordinal);
    internal Dictionary<string, string> Context { get; init; } = new(StringComparer.Ordinal);
    internal List<string> Notes { get; init; } = [];
    internal string Workdir { get; init; } = string.Empty;
    /// <summary>该启动契约是否读取 {gameDir}/{gameExe}；用于启动前的路径预检。</summary>
    internal bool RequiresGamePath { get; init; }
    /// <summary>是否具体需要游戏可执行文件（只引用 {gameDir} 时为 false）。</summary>
    internal bool RequiresGameExe { get; init; }
}

/// <summary>一次预编译要跑的东西：入口、参数、环境、工作目录与缓存目录。</summary>
internal sealed class PrecompilePlan
{
    internal string Exe { get; init; } = string.Empty;
    internal List<string> Args { get; init; } = [];
    internal Dictionary<string, string> Env { get; init; } = new(StringComparer.Ordinal);
    internal string Workdir { get; init; } = string.Empty;
    internal string CacheDir { get; init; } = string.Empty;
    internal string Notes { get; init; } = string.Empty;
}
