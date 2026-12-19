using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace JOI.Infrastructure.Security;

/// <summary>
/// Protects the NVIDIA NIM API key at rest.
/// Windows: DPAPI (CurrentUser scope, via crypt32 P/Invoke) — no key material anywhere else.
/// Other OSes (unit tests / CI only): reversible obfuscation, clearly NOT
/// equivalent to DPAPI; the shipped application only runs on Windows.
/// </summary>
public static class ApiKeyProtector
{
    private const string EntropyTag = "J.O.I.ApiKey.v1";

    public static bool IsWindows => RuntimeInformation.IsOSPlatform(OSPlatform.Windows);

    public static string Protect(string plainKey)
    {
        if (string.IsNullOrEmpty(plainKey)) return string.Empty;
        if (IsWindows) return Convert.ToBase64String(ProtectWindows(Encoding.UTF8.GetBytes(plainKey)));
        return "plain:" + Convert.ToBase64String(Encoding.UTF8.GetBytes(plainKey));
    }

    public static string Unprotect(string stored)
    {
        if (string.IsNullOrEmpty(stored)) return string.Empty;
        if (stored.StartsWith("plain:", StringComparison.Ordinal))
            return Encoding.UTF8.GetString(Convert.FromBase64String(stored["plain:".Length..]));
        if (IsWindows)
        {
            var bytes = Convert.FromBase64String(stored);
            return Encoding.UTF8.GetString(UnprotectWindows(bytes));
        }
        throw new InvalidOperationException(
            "Stored API key was protected with Windows DPAPI and cannot be read on this system.");
    }

    // ---- Windows DPAPI (crypt32) -------------------------------------------------

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob
    {
        public int Size;
        public IntPtr Data;
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptProtectData(
        ref DataBlob dataIn, string? description, IntPtr entropy, IntPtr reserved,
        IntPtr promptStruct, int flags, out DataBlob dataOut);

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptUnprotectData(
        ref DataBlob dataIn, IntPtr description, IntPtr entropy, IntPtr reserved,
        IntPtr promptStruct, int flags, out DataBlob dataOut);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr mem);

    private const int CryptprotectUiForbidden = 0x1;

    private static byte[] ProtectWindows(byte[] plain)
    {
        var entropy = Encoding.UTF8.GetBytes(EntropyTag);
        return Transform(plain, entropy, protect: true);
    }

    private static byte[] UnprotectWindows(byte[] cipher)
    {
        var entropy = Encoding.UTF8.GetBytes(EntropyTag);
        return Transform(cipher, entropy, protect: false);
    }

    private static byte[] Transform(byte[] input, byte[] entropy, bool protect)
    {
        var inBlob = default(DataBlob);
        var entropyBlob = default(DataBlob);
        var outBlob = default(DataBlob);
        var hEntropy = GCHandle.Alloc(entropy, GCHandleType.Pinned);
        try
        {
            inBlob.Size = input.Length;
            inBlob.Data = Marshal.AllocHGlobal(input.Length);
            Marshal.Copy(input, 0, inBlob.Data, input.Length);

            entropyBlob.Size = entropy.Length;
            entropyBlob.Data = hEntropy.AddrOfPinnedObject();

            var ok = protect
                ? CryptProtectData(ref inBlob, "J.O.I", entropyBlob.Data, IntPtr.Zero, IntPtr.Zero, CryptprotectUiForbidden, out outBlob)
                : CryptUnprotectData(ref inBlob, IntPtr.Zero, entropyBlob.Data, IntPtr.Zero, IntPtr.Zero, CryptprotectUiForbidden, out outBlob);

            var lastError = Marshal.GetLastWin32Error();
            if (!ok)
                throw new InvalidOperationException($"DPAPI {(protect ? "protect" : "unprotect")} failed (error {lastError}).");

            var result = new byte[outBlob.Size];
            Marshal.Copy(outBlob.Data, result, 0, outBlob.Size);
            return result;
        }
        finally
        {
            if (inBlob.Data != IntPtr.Zero) Marshal.FreeHGlobal(inBlob.Data);
            if (outBlob.Data != IntPtr.Zero) LocalFree(outBlob.Data);
            hEntropy.Free();
        }
    }
}
