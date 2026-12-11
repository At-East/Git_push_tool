using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace GitPushTool.App;

/// <summary>
/// Encrypts the GitHub token with Windows DPAPI, scoped to the current Windows user.
/// The ciphertext can only be decrypted on this machine by this user.
/// </summary>
public static class SecureStore
{
    private const int CryptProtectUiForbidden = 0x1;
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("GitPushTool.v1");

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob
    {
        public int Size;
        public IntPtr Data;
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptProtectData(
        ref DataBlob dataIn,
        string? description,
        ref DataBlob optionalEntropy,
        IntPtr reserved,
        IntPtr promptStruct,
        int flags,
        out DataBlob dataOut);

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptUnprotectData(
        ref DataBlob dataIn,
        out IntPtr description,
        ref DataBlob optionalEntropy,
        IntPtr reserved,
        IntPtr promptStruct,
        int flags,
        out DataBlob dataOut);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr LocalFree(IntPtr memory);

    public static string Protect(string plainText)
    {
        if (string.IsNullOrEmpty(plainText))
        {
            return "";
        }

        var data = Encoding.UTF8.GetBytes(plainText);
        var encrypted = Transform(data, protect: true);
        return Convert.ToBase64String(encrypted);
    }

    public static string Unprotect(string protectedBase64)
    {
        if (string.IsNullOrWhiteSpace(protectedBase64))
        {
            return "";
        }

        var data = Convert.FromBase64String(protectedBase64);
        var decrypted = Transform(data, protect: false);
        return Encoding.UTF8.GetString(decrypted);
    }

    private static byte[] Transform(byte[] input, bool protect)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("Git 推送助手仅支持 Windows。");
        }

        var inputPtr = Marshal.AllocHGlobal(input.Length);
        var entropyPtr = Marshal.AllocHGlobal(Entropy.Length);
        DataBlob output = default;
        try
        {
            Marshal.Copy(input, 0, inputPtr, input.Length);
            Marshal.Copy(Entropy, 0, entropyPtr, Entropy.Length);

            var inputBlob = new DataBlob { Size = input.Length, Data = inputPtr };
            var entropyBlob = new DataBlob { Size = Entropy.Length, Data = entropyPtr };

            bool ok;
            IntPtr description = IntPtr.Zero;
            if (protect)
            {
                ok = CryptProtectData(
                    ref inputBlob,
                    "GitPushTool GitHub Token",
                    ref entropyBlob,
                    IntPtr.Zero,
                    IntPtr.Zero,
                    CryptProtectUiForbidden,
                    out output);
            }
            else
            {
                ok = CryptUnprotectData(
                    ref inputBlob,
                    out description,
                    ref entropyBlob,
                    IntPtr.Zero,
                    IntPtr.Zero,
                    CryptProtectUiForbidden,
                    out output);
                if (description != IntPtr.Zero)
                {
                    LocalFree(description);
                }
            }

            if (!ok)
            {
                throw new CryptographicException(
                    "Windows 数据保护失败：" + new Win32Exception(Marshal.GetLastWin32Error()).Message);
            }

            var result = new byte[output.Size];
            Marshal.Copy(output.Data, result, 0, output.Size);
            return result;
        }
        finally
        {
            if (output.Data != IntPtr.Zero)
            {
                LocalFree(output.Data);
            }
            Marshal.FreeHGlobal(inputPtr);
            Marshal.FreeHGlobal(entropyPtr);
        }
    }
}
