using System.Buffers.Binary;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace AlfredConnector;

internal static class Companion
{
    private const string Executable = "OpenClaw.Tray.WinUI.exe";
    private const string StoreFamily = "OpenClawFoundation.OpenClaw_rfcbke2p71se2";
    private static readonly string DirectPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenClawTray", Executable);
    private static readonly string Apps = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WindowsApps");

    [DllImport("iphlpapi.dll")]
    private static extern uint GetExtendedTcpTable(byte[]? buffer, ref int length, bool sort, int family, int table, int reserved);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetPackageFamilyName(IntPtr process, ref uint length, StringBuilder name);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetPackageFullName(IntPtr process, ref uint length, StringBuilder name);

    public static bool IsClient(CompanionMode mode, int sourcePort, int listenPort)
    {
        const int ipv4 = 2, ownerPidAll = 5, insufficientBuffer = 122;
        int length = 0;
        if (GetExtendedTcpTable(null, ref length, false, ipv4, ownerPidAll, 0) != insufficientBuffer)
            return false;
        var table = new byte[length + 4096];
        length = table.Length;
        if (GetExtendedTcpTable(table, ref length, false, ipv4, ownerPidAll, 0) != 0)
            return false;

        // Client side of the exact IPv4 loopback connection in MIB_TCPTABLE_OWNER_PID.
        const int established = 5, rowSize = 24;
        const uint loopback = 0x0100007f;
        int count = BitConverter.ToInt32(table, 0);
        for (int i = 0, pos = 4; i < count; i++, pos += rowSize)
        {
            if (BitConverter.ToInt32(table, pos) != established ||
                BitConverter.ToUInt32(table, pos + 4) != loopback ||
                BitConverter.ToUInt32(table, pos + 12) != loopback ||
                BinaryPrimitives.ReadUInt16BigEndian(table.AsSpan(pos + 8)) != sourcePort ||
                BinaryPrimitives.ReadUInt16BigEndian(table.AsSpan(pos + 16)) != listenPort) continue;

            try
            {
                using var owner = Process.GetProcessById(BitConverter.ToInt32(table, pos + 20));
                using var current = Process.GetCurrentProcess();
                if (owner.SessionId != current.SessionId) return false;
                var path = owner.MainModule?.FileName;
                if (mode != CompanionMode.Store) return Matches(mode, path);

                var name = new StringBuilder(256);
                uint size = (uint)name.Capacity;
                if (GetPackageFamilyName(owner.Handle, ref size, name) != 0) return false;
                string family = name.ToString();
                name.Clear();
                size = (uint)name.Capacity;
                if (GetPackageFullName(owner.Handle, ref size, name) != 0) return false;
                return Matches(mode, path, family, name.ToString());
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or Win32Exception)
            {
                return false;
            }
        }
        return false;
    }

    internal static bool Matches(CompanionMode mode, string? path, string? family = null, string? fullName = null)
    {
        // Windows supplies the versioned package name. Never glob WindowsApps or trust just the filename.
        string? expected = mode switch
        {
            CompanionMode.Direct => DirectPath,
            CompanionMode.Store when family == StoreFamily && !string.IsNullOrEmpty(fullName) =>
                Path.Combine(Apps, fullName, Executable),
            _ => null
        };
        return expected != null && string.Equals(path, expected, StringComparison.OrdinalIgnoreCase);
    }
}
