using System.Diagnostics;
using System.Security.Cryptography;

namespace Sensei.Backup;

public sealed record ProcessSpec(string File, string[] Arguments, string Code,
    IReadOnlyDictionary<string, string>? Environment = null, string? WorkingDirectory = null);

/// <summary>Binary pipes only. Child stderr is drained, never exposed (it can contain SQL or secrets).</summary>
public static class Processes
{
    public static Process Start(ProcessSpec spec)
    {
        var info = new ProcessStartInfo(spec.File) { UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in spec.Arguments) info.ArgumentList.Add(argument);
        if (spec.Environment is not null) foreach (var (key, value) in spec.Environment) info.Environment[key] = value;
        if (spec.WorkingDirectory is not null) info.WorkingDirectory = spec.WorkingDirectory;
        try { return Process.Start(info) ?? throw new BackupException(spec.Code); }
        catch (System.ComponentModel.Win32Exception) { throw new BackupException(spec.Code); }
    }

    private static async Task Drain(Stream stream, CancellationToken ct) => await stream.CopyToAsync(Stream.Null, ct);
    private static void Stop(Process process) { try { if (!process.HasExited) process.Kill(true); } catch (InvalidOperationException) { } }

    public static async Task<byte[]> Run(ProcessSpec spec, byte[]? input, CancellationToken ct, int maxOutput = 1024 * 1024)
    {
        using var process = Start(spec);
        using var stop = ct.Register(() => Stop(process));
        var stderr = Drain(process.StandardError.BaseStream, ct);
        var writer = Task.Run(async () =>
        {
            try { if (input is not null) await process.StandardInput.BaseStream.WriteAsync(input, ct); }
            finally { process.StandardInput.Close(); }
        }, CancellationToken.None);
        try
        {
            using var result = new MemoryStream();
            var buffer = new byte[8192];
            int count;
            while ((count = await process.StandardOutput.BaseStream.ReadAsync(buffer, ct)) > 0)
            {
                if (result.Length + count > maxOutput) throw new BackupException("process_output_limit");
                await result.WriteAsync(buffer.AsMemory(0, count), ct);
            }
            await Task.WhenAll(writer, stderr, process.WaitForExitAsync(ct));
            if (process.ExitCode != 0) throw new BackupException(spec.Code);
            return result.ToArray();
        }
        catch { Stop(process); try { await Task.WhenAll(writer, stderr); } catch { } throw; }
    }

    public static async Task<string> Pipe(ProcessSpec producerSpec, ProcessSpec consumerSpec, Stream output, CancellationToken ct)
    {
        using var producer = Start(producerSpec);
        Process consumer;
        try { consumer = Start(consumerSpec); }
        catch { Stop(producer); throw; }
        using var consumerLifetime = consumer;
        using var stop = ct.Register(() => { Stop(producer); Stop(consumer); });
        producer.StandardInput.Close();
        var stderr1 = Drain(producer.StandardError.BaseStream, ct);
        var stderr2 = Drain(consumer.StandardError.BaseStream, ct);
        var outputTask = consumer.StandardOutput.BaseStream.CopyToAsync(output, ct);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        try
        {
            var buffer = new byte[65536];
            int count;
            try
            {
                while ((count = await producer.StandardOutput.BaseStream.ReadAsync(buffer, ct)) > 0)
                {
                    hash.AppendData(buffer, 0, count);
                    await consumer.StandardInput.BaseStream.WriteAsync(buffer.AsMemory(0, count), ct);
                }
            }
            finally { consumer.StandardInput.Close(); }
            await Task.WhenAll(outputTask, stderr1, stderr2, producer.WaitForExitAsync(ct), consumer.WaitForExitAsync(ct));
            if (producer.ExitCode != 0) throw new BackupException(producerSpec.Code);
            if (consumer.ExitCode != 0) throw new BackupException(consumerSpec.Code);
            return Convert.ToHexString(hash.GetHashAndReset());
        }
        catch
        {
            Stop(producer); Stop(consumer);
            try { await Task.WhenAll(outputTask, stderr1, stderr2); } catch { }
            throw;
        }
    }
}
