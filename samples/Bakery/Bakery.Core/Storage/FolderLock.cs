using System.Diagnostics;
using System.Text.Json;

namespace Bakery;

/// <summary>Who holds the lock of a data folder.</summary>
public sealed record LockHolder(string Machine, string User, int ProcessId, DateTime ProcessStart, DateTime Since)
{
    public override string ToString() => User + " an " + Machine + ", seit " + Since.ToString("dd.MM.yyyy HH:mm", Texts.German);
}

/// <summary>
/// One writer at a time (BK-R35): the file <c>.lock</c> in the data folder names machine, user and start time of the
/// instance that may write. The lock of a process that no longer runs on this machine is taken over; a lock of another machine
/// is always respected, because it cannot be checked from here.
/// </summary>
public sealed class FolderLock : IDisposable
{
    public const string File = ".lock";

    private readonly FileStream _stream;

    private FolderLock(FileStream stream, LockHolder holder)
    {
        _stream = stream;
        Holder = holder;
    }

    public LockHolder Holder { get; }

    /// <summary>The lock, or null and its <paramref name="holder"/> when another instance holds it (null when it cannot be read).</summary>
    public static FolderLock? TryAcquire(string folder, IClock clock, out LockHolder? holder)
    {
        using Process current = Process.GetCurrentProcess();
        var self = new LockHolder(Environment.MachineName, Environment.UserName, current.Id, current.StartTime, clock.Timestamp());
        return TryAcquire(folder, self, IsRunning, out holder);
    }

    internal static FolderLock? TryAcquire(string folder, LockHolder self, Func<LockHolder, bool> isRunning, out LockHolder? holder)
    {
        string path = Path.Combine(folder, File);
        holder = null;
        FileStream stream;
        try
        {
            Directory.CreateDirectory(folder);
            // The running instance keeps the file open, so a second writer cannot open it.
            stream = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read | FileShare.Delete);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            holder = ReadHolder(path);
            return null;
        }

        LockHolder? old = Parse(stream);
        if (old != null && (old.Machine != self.Machine || isRunning(old)))
        {
            stream.Dispose();
            holder = old;
            return null;
        }
        stream.SetLength(0);
        JsonSerializer.Serialize(stream, self);
        stream.Flush(true);
        return new FolderLock(stream, self);
    }

    private static LockHolder? ReadHolder(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return Parse(stream);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static LockHolder? Parse(Stream stream)
    {
        try
        {
            return stream.Length == 0 ? null : JsonSerializer.Deserialize<LockHolder>(stream);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool IsRunning(LockHolder holder)
    {
        try
        {
            using Process process = Process.GetProcessById(holder.ProcessId);
            // Windows reuses process numbers: another start time is another process.
            return Math.Abs((process.StartTime - holder.ProcessStart).TotalSeconds) < 2;
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return true;   // a process of another user: it runs, but says nothing about itself
        }
    }

    public void Dispose()
    {
        try
        {
            System.IO.File.Delete(_stream.Name);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The next instance takes the lock over, because this process is gone.
        }
        _stream.Dispose();
    }
}
