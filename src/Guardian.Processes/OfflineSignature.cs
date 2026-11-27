using System.Runtime.InteropServices;

namespace Guardian.Processes;

public static class OfflineSignature
{
    private static readonly Guid GenericVerifyV2 = new("00AAC56B-CD44-11D0-8CC2-00C04FC295EE");

    public static string Describe(FileStream file)
    {
        var fileInfo = new WinTrustFileInfo
        {
            Size = (uint)Marshal.SizeOf<WinTrustFileInfo>(),
            FilePath = file.Name,
            FileHandle = file.SafeFileHandle.DangerousGetHandle()
        };

        IntPtr info = Marshal.AllocHGlobal(Marshal.SizeOf<WinTrustFileInfo>());
        try
        {
            Marshal.StructureToPtr(fileInfo, info, false);
            try
            {
                var data = new WinTrustData
                {
                    Size = (uint)Marshal.SizeOf<WinTrustData>(),
                    UiChoice = 2, // WTD_UI_NONE
                    UnionChoice = 1, // WTD_CHOICE_FILE
                    FileInfo = info,
                    ProviderFlags = 0x1000 | 0x10 // Cache-only retrieval, no revocation lookup.
                };
                var action = GenericVerifyV2;
                int result = WinVerifyTrust(new IntPtr(-1), ref action, ref data);
                GC.KeepAlive(file);
                return result switch
                {
                    0 => "Firma Authenticode válida según la confianza local. Revocación en línea no comprobada.",
                    unchecked((int)0x800B0100) => "Sin firma integrada verificable mediante este método.",
                    _ => $"Firma no validada con la confianza local (0x{result:X8})."
                };
            }
            finally { Marshal.DestroyStructure<WinTrustFileInfo>(info); }
        }
        finally { Marshal.FreeHGlobal(info); }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WinTrustFileInfo
    {
        public uint Size;
        [MarshalAs(UnmanagedType.LPWStr)] public string FilePath;
        public IntPtr FileHandle, KnownSubject;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WinTrustData
    {
        public uint Size;
        public IntPtr PolicyCallbackData, SipClientData;
        public uint UiChoice, RevocationChecks, UnionChoice;
        public IntPtr FileInfo;
        public uint StateAction;
        public IntPtr StateData, UrlReference;
        public uint ProviderFlags, UiContext;
        public IntPtr SignatureSettings;
    }

    [DllImport("wintrust.dll", ExactSpelling = true)]
    private static extern int WinVerifyTrust(IntPtr window, ref Guid action, ref WinTrustData data);
}
