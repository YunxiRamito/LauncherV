using System.Runtime.InteropServices;
using System.Security.Principal;

namespace LauncherVI.Engine;

/// <summary>
/// Windows 进程完整性级别。低完整性进程（从带 Low 标签的目录启动的启动器）无法写常规
/// 用户数据目录；这不是网络或杀毒软件问题，必须在启动前识别出来并给出可执行的提示。
/// </summary>
internal enum WindowsIntegrityLevel
{
    Unknown = 0,
    Untrusted = 1,
    Low = 2,
    Medium = 3,
    High = 4,
    System = 5,
}

internal static class LauncherIntegrity
{
    private const int TokenIntegrityLevel = 25;
    private const int ErrorInsufficientBuffer = 122;

    [StructLayout(LayoutKind.Sequential)]
    private struct SidAndAttributes
    {
        internal IntPtr Sid;
        internal uint Attributes;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TokenMandatoryLabel
    {
        internal SidAndAttributes Label;
    }

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool GetTokenInformation(IntPtr tokenHandle, int tokenInformationClass,
        IntPtr tokenInformation, int tokenInformationLength, out int returnLength);

    [DllImport("advapi32.dll")]
    private static extern IntPtr GetSidSubAuthority(IntPtr sid, uint subAuthorityIndex);

    [DllImport("advapi32.dll")]
    private static extern IntPtr GetSidSubAuthorityCount(IntPtr sid);

    /// <summary>读取当前进程的完整性级别；任何失败都返回 Unknown，绝不阻断启动。</summary>
    internal static WindowsIntegrityLevel Current()
    {
        IntPtr token = IntPtr.Zero;
        try
        {
            token = WindowsIdentity.GetCurrent(TokenAccessLevels.Query).Token;
            if (token == IntPtr.Zero)
                return WindowsIntegrityLevel.Unknown;

            _ = GetTokenInformation(token, TokenIntegrityLevel, IntPtr.Zero, 0, out int needed);
            if (needed <= 0)
                return WindowsIntegrityLevel.Unknown;

            IntPtr buffer = Marshal.AllocHGlobal(needed);
            try
            {
                if (!GetTokenInformation(token, TokenIntegrityLevel, buffer, needed, out _))
                    return WindowsIntegrityLevel.Unknown;

                var label = Marshal.PtrToStructure<TokenMandatoryLabel>(buffer);
                if (label.Label.Sid == IntPtr.Zero)
                    return WindowsIntegrityLevel.Unknown;

                byte count = Marshal.ReadByte(GetSidSubAuthorityCount(label.Label.Sid));
                if (count == 0)
                    return WindowsIntegrityLevel.Unknown;

                uint rid = unchecked((uint)Marshal.ReadInt32(
                    GetSidSubAuthority(label.Label.Sid, (uint)(count - 1))));
                return LevelFromRid(rid);
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        catch
        {
            return WindowsIntegrityLevel.Unknown;
        }
    }

    internal static WindowsIntegrityLevel LevelFromRid(uint rid) => rid switch
    {
        >= 0x4000 => WindowsIntegrityLevel.System,
        >= 0x3000 => WindowsIntegrityLevel.High,
        >= 0x2000 => WindowsIntegrityLevel.Medium,
        >= 0x1000 => WindowsIntegrityLevel.Low,
        _ => WindowsIntegrityLevel.Untrusted,
    };

    internal static bool IsLow(WindowsIntegrityLevel level) =>
        level is WindowsIntegrityLevel.Untrusted or WindowsIntegrityLevel.Low;

    internal static string Describe(WindowsIntegrityLevel level) => level switch
    {
        WindowsIntegrityLevel.Untrusted => "Untrusted（不受信任）",
        WindowsIntegrityLevel.Low => "Low（低完整性）",
        WindowsIntegrityLevel.Medium => "Medium（普通权限）",
        WindowsIntegrityLevel.High => "High（管理员）",
        WindowsIntegrityLevel.System => "System（系统）",
        _ => "Unknown（未知）",
    };
}
