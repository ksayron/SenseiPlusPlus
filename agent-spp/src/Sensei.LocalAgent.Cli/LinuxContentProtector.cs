using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using Sensei.LocalAgent.Core;

namespace Sensei.LocalAgent.Cli;

/// <summary>Single-user Linux desktop storage. The key stays outside the state directory.</summary>
[SupportedOSPlatform("linux")]
internal sealed class LinuxContentProtector : IContentProtector, IDisposable
{
    private const int NonceSize = 12, TagSize = 16, KeySize = 32;
    private const UnixFileMode PrivateFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private const UnixFileMode PrivateDirectory = PrivateFile | UnixFileMode.UserExecute;
    private static ReadOnlySpan<byte> Version => "SPP-L1"u8;
    private static ReadOnlySpan<byte> Check => "Sensei++ Linux local store"u8;
    private readonly byte[] key;

    private LinuxContentProtector(byte[] secret) => key = secret;

    public static LinuxContentProtector Open(string root, bool initialize)
    {
        if (RuntimeInformation.ProcessArchitecture != Architecture.X64 || !AesGcm.IsSupported)
            throw new AgentException("linux_x64_required");
        if (geteuid() == 0) throw new AgentException("linux_non_root_required");
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!Path.IsPathFullyQualified(home)) throw new AgentException("linux_home_required");
        var config = Path.Combine(home, ".config", "sensei-agent");
        if (root == config || root.StartsWith(config + "/", StringComparison.Ordinal) ||
            config.StartsWith(root + "/", StringComparison.Ordinal)) throw new AgentException("linux_separate_storage_required");
        var keyPath = Path.Combine(config, "storage.key");
        var marker = Path.Combine(root, ".linux-store");
        VerifyDirectory(config, initialize);
        VerifyDirectory(root, initialize);
        if (initialize)
        {
            if (Directory.EnumerateFileSystemEntries(root).Any() || File.Exists(keyPath))
                throw new AgentException("linux_storage_already_exists");
            var generated = RandomNumberGenerator.GetBytes(KeySize);
            try { WriteNew(keyPath, generated); }
            finally { CryptographicOperations.ZeroMemory(generated); }
        }
        VerifyFile(keyPath);
        var bytes = File.ReadAllBytes(keyPath);
        var result = new LinuxContentProtector(bytes);
        try
        {
            if (bytes.Length != KeySize) throw new AgentException("linux_key_invalid");
            if (initialize) WriteNew(marker, result.Protect(Check.ToArray()));
            VerifyFile(marker);
            if (!result.Unprotect(File.ReadAllBytes(marker)).AsSpan().SequenceEqual(Check))
                throw new AgentException("linux_storage_unreadable");
            return result;
        }
        catch (CryptographicException) { result.Dispose(); throw new AgentException("linux_storage_unreadable"); }
        catch { result.Dispose(); throw; }
    }

    private static void WriteNew(string path, byte[] bytes)
    {
        using var file = new FileStream(path, new FileStreamOptions
        {
            Access = FileAccess.Write, Mode = FileMode.CreateNew, Share = FileShare.None, UnixCreateMode = PrivateFile
        });
        file.Write(bytes);
        file.Flush(true);
    }

    // Linux statx has a stable 256-byte ABI. Check ancestors before creating
    // children, never follow links, and reject directories writable by others.
    [StructLayout(LayoutKind.Explicit, Size = 256)]
    private struct Status
    {
        [FieldOffset(0)] public uint Mask;
        [FieldOffset(16)] public uint Links;
        [FieldOffset(20)] public uint Owner;
        [FieldOffset(28)] public ushort Mode;
        [FieldOffset(40)] public ulong Size;
    }
    [DllImport("libc")] private static extern uint geteuid();
    [DllImport("libc", SetLastError = true)]
    private static extern int statx(int dirfd, [MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags, uint mask, out Status status);

    private static Status Inspect(string path)
    {
        const uint required = 0x20f; // type, mode, link count, uid, size
        if (statx(-100, path, 0x100, required, out var value) != 0 || (value.Mask & required) != required)
            throw new AgentException("linux_storage_not_initialized");
        return value;
    }

    private static void VerifyDirectory(string path, bool initialize)
    {
        var current = "/";
        foreach (var part in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, part);
            if (initialize && !Directory.Exists(current)) Directory.CreateDirectory(current, PrivateDirectory);
            var info = Inspect(current);
            if ((info.Mode & 0xf000) != 0x4000 || (info.Owner != 0 && info.Owner != geteuid()) ||
                (info.Mode & 0x12) != 0 || (current == path && (info.Owner != geteuid() || (info.Mode & 0xfff) != (int)PrivateDirectory)))
                throw new AgentException("linux_storage_directory_unsafe");
            var git = Path.Combine(current, ".git");
            if (Directory.Exists(git) || File.Exists(git)) throw new AgentException("state_directory_inside_repository");
        }
    }

    private static void VerifyFile(string path)
    {
        var info = Inspect(path);
        if (info.Owner != geteuid() || info.Links != 1 || info.Mode != (0x8000 | (int)PrivateFile) || info.Size > 128)
            throw new AgentException("linux_storage_file_unsafe");
    }

    public byte[] Protect(byte[] plaintext)
    {
        var record = new byte[Version.Length + NonceSize + TagSize + plaintext.Length];
        Version.CopyTo(record);
        var nonce = record.AsSpan(Version.Length, NonceSize);
        RandomNumberGenerator.Fill(nonce);
        using var cipher = new AesGcm(key, TagSize);
        cipher.Encrypt(nonce, plaintext, record.AsSpan(Version.Length + NonceSize + TagSize),
            record.AsSpan(Version.Length + NonceSize, TagSize), Version);
        return record;
    }

    public byte[] Unprotect(byte[] ciphertext)
    {
        var start = Version.Length + NonceSize + TagSize;
        if (ciphertext.Length < start || !ciphertext.AsSpan().StartsWith(Version)) throw new CryptographicException();
        var plaintext = new byte[ciphertext.Length - start];
        using var cipher = new AesGcm(key, TagSize);
        cipher.Decrypt(ciphertext.AsSpan(Version.Length, NonceSize), ciphertext.AsSpan(start),
            ciphertext.AsSpan(Version.Length + NonceSize, TagSize), plaintext, Version);
        return plaintext;
    }

    public void Dispose() => CryptographicOperations.ZeroMemory(key);
}
