using System.Runtime.InteropServices;
using Guardian.Core;

namespace Guardian.RemoteAccess;

public sealed record ActiveRemoteSession(int Id, string Station);

public sealed class RemoteSessions
{
    public SensorResult<IReadOnlyList<ActiveRemoteSession>> Read(CancellationToken token)
    {
        const string source = "Windows · WTS";
        token.ThrowIfCancellationRequested();
        if (!WTSEnumerateSessions(IntPtr.Zero, 0, 1, out var buffer, out int count))
        {
            int code = Marshal.GetLastPInvokeError();
            return new([], code == 5 ? SensorState.PermissionDenied : SensorState.Error, source, $"Windows devolvió {code}.");
        }

        var result = new List<ActiveRemoteSession>();
        bool partial = false;
        try
        {
            int size = Marshal.SizeOf<SessionInfo>();
            for (int index = 0; index < count; index++)
            {
                token.ThrowIfCancellationRequested();
                var session = Marshal.PtrToStructure<SessionInfo>(IntPtr.Add(buffer, checked(index * size)));
                if (session.State != 0) continue; // WTSActive
                if (!WTSQuerySessionInformation(IntPtr.Zero, session.Id, 16, out var value, out int bytes))
                {
                    partial = true;
                    continue;
                }

                try
                {
                    if (bytes < sizeof(short)) partial = true;
                    else if (Marshal.ReadInt16(value) == 2) // RDP
                        result.Add(new(session.Id, Marshal.PtrToStringUni(session.Station) ?? "—"));
                }
                finally { WTSFreeMemory(value); }
            }
        }
        finally { WTSFreeMemory(buffer); }

        return new(result, partial ? SensorState.Partial : SensorState.Available, source,
            partial ? "Alguna sesión no permitió consultar su protocolo." : null);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SessionInfo
    {
        public int Id;
        public IntPtr Station;
        public int State;
    }

    [DllImport("wtsapi32", EntryPoint = "WTSEnumerateSessionsW", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool WTSEnumerateSessions(IntPtr server, int reserved, int version, out IntPtr buffer, out int count);

    [DllImport("wtsapi32", EntryPoint = "WTSQuerySessionInformationW", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool WTSQuerySessionInformation(IntPtr server, int id, int infoClass, out IntPtr buffer, out int bytes);

    [DllImport("wtsapi32", ExactSpelling = true)]
    private static extern void WTSFreeMemory(IntPtr buffer);
}
