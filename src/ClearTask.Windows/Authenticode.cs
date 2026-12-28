using ClearTask.Core;
using Microsoft.Win32.SafeHandles;
using System.Runtime.InteropServices;

namespace ClearTask.Windows;

internal static class Authenticode
{
    private const uint WtdCacheOnlyUrlRetrieval = 0x1000;
    private const uint WtdRevocationCheckNone = 0x10;
    private const int NoSignature = unchecked((int)0x800B0100);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct FileInfo
    {
        public uint Size;
        public string Path;
        public nint Handle, Subject;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct CatalogInfo
    {
        public uint Size, Version;
        public string CatalogPath, MemberTag, MemberPath;
        public nint FileHandle, Hash;
        public uint HashLength;
        public nint Context, Admin;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct CatalogPath
    {
        public uint Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Path;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TrustData
    {
        public uint Size;
        public nint Policy, Sip;
        public uint Ui, Revocation, Choice;
        public nint Info;
        public uint Action;
        public nint State, Url;
        public uint Flags, Context;
        public nint Settings;
    }

    [DllImport("wintrust.dll")]
    private static extern int WinVerifyTrust(nint window, ref Guid action, ref TrustData data);
    [DllImport("wintrust.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern bool CryptCATAdminAcquireContext2(out nint admin, nint subsystem,
        string algorithm, nint policy, uint flags);
    [DllImport("wintrust.dll")]
    private static extern bool CryptCATAdminCalcHashFromFileHandle2(nint admin, SafeFileHandle file,
        ref uint length, [Out] byte[]? hash, uint flags);
    [DllImport("wintrust.dll", SetLastError = true)]
    private static extern nint CryptCATAdminEnumCatalogFromHash(nint admin, byte[] hash,
        uint size, uint flags, nint previous);
    [DllImport("wintrust.dll")]
    private static extern bool CryptCATCatalogInfoFromContext(nint catalog, ref CatalogPath path, uint flags);
    [DllImport("wintrust.dll")]
    private static extern bool CryptCATAdminReleaseCatalogContext(nint admin, nint catalog, uint flags);
    [DllImport("wintrust.dll")]
    private static extern bool CryptCATAdminReleaseContext(nint admin, uint flags);

    private static int Verify<T>(T info, uint choice) where T : struct
    {
        Guid action = new("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
        var data = new TrustData
        {
            Size = (uint)Marshal.SizeOf<TrustData>(), Ui = 2, Revocation = 0,
            Choice = choice, Flags = WtdCacheOnlyUrlRetrieval | WtdRevocationCheckNone,
            Info = Marshal.AllocHGlobal(Marshal.SizeOf<T>())
        };
        try
        {
            Marshal.StructureToPtr(info, data.Info, false);
            try { return WinVerifyTrust(-1, ref action, ref data); }
            finally { Marshal.DestroyStructure<T>(data.Info); }
        }
        finally { Marshal.FreeHGlobal(data.Info); }
    }

    internal static SignatureState Classify(int code) => code switch
    {
        0 => SignatureState.ValidOfflineRevocationUnchecked,
        NoSignature => SignatureState.Unsigned,
        unchecked((int)0x80096010) => SignatureState.Invalid, // TRUST_E_BAD_DIGEST
        unchecked((int)0x800B0109) or unchecked((int)0x800B010A) or
        unchecked((int)0x800B0101) or unchecked((int)0x800B0111) or
        unchecked((int)0x800B010C) or unchecked((int)0x800B0004) => SignatureState.Untrusted,
        _ => SignatureState.Unknown
    };

    internal static SignatureState Check(string? path)
    {
        if (path is null || path.StartsWith(@"\\", StringComparison.Ordinal))
            return SignatureState.Unknown;
        try
        {
            if (new DriveInfo(path).DriveType != DriveType.Fixed) return SignatureState.Unknown;
            using var file = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            int result = Verify(new FileInfo
            {
                Size = (uint)Marshal.SizeOf<FileInfo>(), Path = path, Handle = file.DangerousGetHandle()
            }, 1);
            if (result != NoSignature) return Classify(result);
            var sha256 = Catalog(path, file, "SHA256");
            return sha256 == SignatureState.Unsigned ? Catalog(path, file, "SHA1") : sha256;
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException or ArgumentException)
        {
            return SignatureState.Unknown;
        }
    }

    private static SignatureState Catalog(string path, SafeFileHandle file, string algorithm)
    {
        if (!CryptCATAdminAcquireContext2(out var admin, 0, algorithm, 0, 0))
            return SignatureState.Unknown;
        try
        {
            uint length = 0;
            if (!CryptCATAdminCalcHashFromFileHandle2(admin, file, ref length, null, 0)
                || length is 0 or > 128) return SignatureState.Unknown;
            var hash = new byte[length];
            if (!CryptCATAdminCalcHashFromFileHandle2(admin, file, ref length, hash, 0))
                return SignatureState.Unknown;
            var catalog = CryptCATAdminEnumCatalogFromHash(admin, hash, length, 0, 0);
            if (catalog == 0)
                return Marshal.GetLastWin32Error() is 0 or 1168
                    ? SignatureState.Unsigned : SignatureState.Unknown;
            try
            {
                var cat = new CatalogPath { Size = (uint)Marshal.SizeOf<CatalogPath>() };
                if (!CryptCATCatalogInfoFromContext(catalog, ref cat, 0)) return SignatureState.Unknown;
                return Classify(Verify(new CatalogInfo
                {
                    Size = (uint)Marshal.SizeOf<CatalogInfo>(), CatalogPath = cat.Path,
                    MemberTag = Convert.ToHexString(hash), MemberPath = path,
                    FileHandle = file.DangerousGetHandle(), Admin = admin
                }, 2));
            }
            finally { CryptCATAdminReleaseCatalogContext(admin, catalog, 0); }
        }
        finally { CryptCATAdminReleaseContext(admin, 0); }
    }
}
