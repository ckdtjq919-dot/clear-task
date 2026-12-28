using ClearTask.Core;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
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
        uint size, uint flags, ref nint previous);
    [DllImport("wintrust.dll")]
    private static extern bool CryptCATCatalogInfoFromContext(nint catalog, ref CatalogPath path, uint flags);
    [DllImport("wintrust.dll")]
    private static extern bool CryptCATAdminReleaseCatalogContext(nint admin, nint catalog, uint flags);
    [DllImport("wintrust.dll")]
    private static extern bool CryptCATAdminReleaseContext(nint admin, uint flags);

    [DllImport("wintrust.dll")]
    private static extern nint WTHelperProvDataFromStateData(nint state);
    [DllImport("wintrust.dll")]
    private static extern nint WTHelperGetProvSignerFromChain(nint provider, uint index, bool counter, uint counterIndex);
    [DllImport("crypt32.dll")]
    private static extern bool CertVerifyCertificateChainPolicy(nint policy, nint chain,
        ref PolicyParameters parameters, ref PolicyStatus status);

    [StructLayout(LayoutKind.Sequential)]
    private struct ProviderSigner
    {
        public uint Size, TimeLow, TimeHigh, Count;
        public nint Certificates;
        public uint Type;
        public nint SignerInfo;
        public uint Error, CounterCount;
        public nint CounterSigners, Chain;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProviderCertificate { public uint Size; public nint Context; }
    [StructLayout(LayoutKind.Sequential)]
    private struct PolicyParameters { public uint Size, Flags; public nint Extra; }
    [StructLayout(LayoutKind.Sequential)]
    private struct PolicyStatus { public uint Size, Error; public int Chain, Element; public nint Extra; }

    private static SignatureInfo Extract(nint state)
    {
        var provider = WTHelperProvDataFromStateData(state);
        var pointer = provider == 0 ? 0 : WTHelperGetProvSignerFromChain(provider, 0, false, 0);
        if (pointer == 0) return new(SignatureState.Unknown);
        var signer = Marshal.PtrToStructure<ProviderSigner>(pointer);
        if (signer.Count == 0 || signer.Certificates == 0) return new(SignatureState.Unknown);
        var leaf = Marshal.PtrToStructure<ProviderCertificate>(signer.Certificates);
        if (leaf.Context == 0) return new(SignatureState.Unknown);
        using var cert = new X509Certificate2(leaf.Context);
        var cn = cert.SubjectName.EnumerateRelativeDistinguishedNames()
            .FirstOrDefault(r => !r.HasMultipleElements && r.GetSingleElementType().Value == "2.5.4.3")
            ?.GetSingleElementValue();
        var parameters = new PolicyParameters { Size = (uint)Marshal.SizeOf<PolicyParameters>() };
        var status = new PolicyStatus { Size = (uint)Marshal.SizeOf<PolicyStatus>() };
        // CERT_CHAIN_POLICY_MICROSOFT_ROOT, production roots only.
        bool microsoft = signer.Chain != 0 &&
            CertVerifyCertificateChainPolicy(7, signer.Chain, ref parameters, ref status) && status.Error == 0;
        return new(SignatureState.ValidOfflineRevocationUnchecked, cn,
            cert.GetCertHashString(HashAlgorithmName.SHA256), microsoft, cert.Thumbprint);
    }

    private static SignatureInfo Verify<T>(T info, uint choice) where T : struct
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
            data.Action = 1; // WTD_STATEACTION_VERIFY
            try
            {
                int code = WinVerifyTrust(-1, ref action, ref data);
                return code == 0 ? Extract(data.State) : new(Classify(code));
            }
            finally
            {
                data.Action = 2; // WTD_STATEACTION_CLOSE
                WinVerifyTrust(-1, ref action, ref data);
                Marshal.DestroyStructure<T>(data.Info);
            }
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

    internal static SignatureInfo Check(string? path)
    {
        if (path is null || path.StartsWith(@"\\", StringComparison.Ordinal))
            return new(SignatureState.Unknown);
        try
        {
            if (new DriveInfo(path).DriveType != DriveType.Fixed) return new(SignatureState.Unknown);
            using var file = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            var result = Verify(new FileInfo
            {
                Size = (uint)Marshal.SizeOf<FileInfo>(), Path = path, Handle = file.DangerousGetHandle()
            }, 1);
            if (result.State != SignatureState.Unsigned) return result;
            var sha256 = Catalog(path, file, "SHA256");
            if (sha256.State == SignatureState.ValidOfflineRevocationUnchecked) return sha256;
            var sha1 = Catalog(path, file, "SHA1");
            return sha1.State == SignatureState.ValidOfflineRevocationUnchecked ||
                sha256.State == SignatureState.Unsigned ? sha1 : sha256;
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException or ArgumentException or CryptographicException)
        {
            return new(SignatureState.Unknown);
        }
    }

    private static SignatureInfo Catalog(string path, SafeFileHandle file, string algorithm)
    {
        if (!CryptCATAdminAcquireContext2(out var admin, 0, algorithm, 0, 0))
            return new(SignatureState.Unknown);
        try
        {
            uint length = 0;
            if (!CryptCATAdminCalcHashFromFileHandle2(admin, file, ref length, null, 0)
                || length is 0 or > 128) return new(SignatureState.Unknown);
            var hash = new byte[length];
            if (!CryptCATAdminCalcHashFromFileHandle2(admin, file, ref length, hash, 0))
                return new(SignatureState.Unknown);
            nint catalog = 0;
            SignatureInfo fallback = new(SignatureState.Unsigned);
            try
            {
                // Enumeration consumes the previous context. Release the active one on early exit.
                while ((catalog = CryptCATAdminEnumCatalogFromHash(admin, hash, length, 0, ref catalog)) != 0)
                {
                    var cat = new CatalogPath { Size = (uint)Marshal.SizeOf<CatalogPath>() };
                    if (!CryptCATCatalogInfoFromContext(catalog, ref cat, 0))
                    {
                        fallback = new(SignatureState.Unknown);
                        continue;
                    }
                    var result = Verify(new CatalogInfo
                    {
                        Size = (uint)Marshal.SizeOf<CatalogInfo>(), CatalogPath = cat.Path,
                        MemberTag = Convert.ToHexString(hash), MemberPath = path,
                        FileHandle = file.DangerousGetHandle(), Admin = admin
                    }, 2);
                    if (result.State == SignatureState.ValidOfflineRevocationUnchecked) return result;
                    fallback = result;
                }
                return Marshal.GetLastWin32Error() is 0 or 1168 ? fallback : new(SignatureState.Unknown);
            }
            finally
            {
                if (catalog != 0) CryptCATAdminReleaseCatalogContext(admin, catalog, 0);
            }
        }
        finally { CryptCATAdminReleaseContext(admin, 0); }
    }
}
