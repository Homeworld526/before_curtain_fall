using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;

/// <summary>
/// 配置 CSV 的统一字节解码：先严格按 UTF-8，失败后按 GBK（代码页 936）解码。
/// 打包后的 Mono Player 不包含 I18N.CJK，不能使用 Encoding.GetEncoding(936)；
/// Windows 独立包改用 kernel32 解码，与编辑器预览的处理保持一致。
/// </summary>
public static class CsvTextDecoder
{
    private const uint GbkCodePage = 936;
    private const uint MbErrInvalidChars = 0x00000008;
    private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);

    [DllImport("kernel32.dll", EntryPoint = "MultiByteToWideChar", SetLastError = true)]
    private static extern int MultiByteToWideChar(
        uint codePage,
        uint flags,
        byte[] lpMultiByteStr,
        int cbMultiByte,
        IntPtr lpWideCharStr,
        int cchWideChar);

    public static string Decode(TextAsset text)
    {
        if (text == null)
            throw new ArgumentNullException(nameof(text));

        return Decode(text.bytes, text.name);
    }

    public static string Decode(byte[] bytes, string sourceName)
    {
        if (bytes == null)
            throw new ArgumentNullException(nameof(bytes));

        try
        {
            return StrictUtf8.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            // 旧配置表使用 GBK，需要走下面的回退解码。
        }

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        int length = MultiByteToWideChar(GbkCodePage, MbErrInvalidChars, bytes, bytes.Length, IntPtr.Zero, 0);
        if (length <= 0)
        {
            throw new InvalidDataException(
                $"[CsvTextDecoder] {sourceName} 既不是有效的 UTF-8，也不是有效的 GBK(936)。Win32 error: {Marshal.GetLastWin32Error()}。");
        }

        IntPtr buffer = Marshal.AllocHGlobal(checked(length * sizeof(char)));
        try
        {
            int written = MultiByteToWideChar(GbkCodePage, MbErrInvalidChars, bytes, bytes.Length, buffer, length);
            if (written <= 0)
            {
                throw new InvalidDataException(
                    $"[CsvTextDecoder] {sourceName} 的 GBK(936) 解码失败。Win32 error: {Marshal.GetLastWin32Error()}。");
            }

            return Marshal.PtrToStringUni(buffer, written);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
#else
        throw new PlatformNotSupportedException(
            $"[CsvTextDecoder] {sourceName} 不是有效的 UTF-8；当前非 Windows 平台没有可用的 GBK(936) 解码器。");
#endif
    }
}
