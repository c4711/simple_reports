using System.Text.Json;

namespace Bakery;

/// <summary>
/// Writes several files of a folder as one (BK-R33, §6.3). Each file is first written as <c>name.tmp</c>; then a commit
/// file lists them, and only then they take the place of the old files. A crash before the commit file leaves the old state,
/// a crash after it is completed by <see cref="Recover"/>; a file that cannot be replaced (opened in Excel, say) undoes the
/// replacements made before it. The previous version of each data file is kept as <c>name.bak</c>.
/// </summary>
public sealed class DataFolder(string path)
{
    private const string CommitFile = ".commit";
    private const string Temporary = ".tmp";
    private const string Backup = ".bak";
    private const int Attempts = 5;

    public string FullPath { get; } = Path.GetFullPath(path);

    public string PathOf(string file) => Path.Combine(FullPath, file);

    public byte[] Read(string file)
    {
        using var stream = new FileStream(PathOf(file), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    /// <summary>Writes all files or none.</summary>
    public void Write(IReadOnlyDictionary<string, byte[]> files)
    {
        if (files.Count == 0) return;
        List<string> names = files.Keys.Order(StringComparer.Ordinal).ToList();
        var replaced = new List<(string Name, bool HadOld)>();
        try
        {
            foreach (string name in names)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(PathOf(name))!);
                WriteThrough(PathOf(name) + Temporary, files[name]);
            }
            WriteThrough(PathOf(CommitFile) + Temporary, JsonSerializer.SerializeToUtf8Bytes(names));
            File.Move(PathOf(CommitFile) + Temporary, PathOf(CommitFile), true);
            foreach (string name in names)
            {
                bool hadOld = File.Exists(PathOf(name));
                Replace(name);
                replaced.Add((name, hadOld));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Undo(names, replaced);
            throw;
        }
        File.Delete(PathOf(CommitFile));
    }

    /// <summary>Completes or removes what a crash left behind. Call with the folder's lock held.</summary>
    public void Recover()
    {
        if (!Directory.Exists(FullPath)) return;
        if (File.Exists(PathOf(CommitFile)))
        {
            foreach (string name in JsonSerializer.Deserialize<List<string>>(Read(CommitFile)) ?? [])
                if (File.Exists(PathOf(name) + Temporary)) Replace(name);
            File.Delete(PathOf(CommitFile));
        }
        foreach (string file in DataFiles.Names.Append(CommitFile)) File.Delete(PathOf(file) + Temporary);
        if (Directory.Exists(PathOf(DataFiles.InvoiceFolder)))
            foreach (string file in Directory.GetFiles(PathOf(DataFiles.InvoiceFolder), "*.pdf" + Temporary)) File.Delete(file);
    }

    private static void WriteThrough(string file, byte[] content)
    {
        using var stream = new FileStream(file, FileMode.Create, FileAccess.Write, FileShare.None);
        stream.Write(content);
        stream.Flush(true);
    }

    /// <summary>The temporary file takes the place of the file; retried, because virus scanners and indexers open new files for a moment.</summary>
    private void Replace(string name)
    {
        string target = PathOf(name);
        // Archived PDFs and images are not data files: no backup next to them.
        string? backup = Path.GetExtension(name) is ".csv" or ".json" ? target + Backup : null;
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                if (File.Exists(target)) File.Replace(target + Temporary, target, backup, true);
                else File.Move(target + Temporary, target);
                return;
            }
            catch (Exception ex) when (attempt < Attempts && ex is IOException or UnauthorizedAccessException)
            {
                if (attempt >= Attempts) throw;
                Thread.Sleep(40 * attempt);
            }
        }
    }

    private void Undo(List<string> names, List<(string Name, bool HadOld)> replaced)
    {
        // Without the commit file a crash during the undo cannot be completed into a mixed state by Recover.
        Try(() => File.Delete(PathOf(CommitFile)));
        foreach ((string name, bool hadOld) in replaced)
        {
            string target = PathOf(name);
            if (!hadOld) Try(() => File.Delete(target));
            else if (File.Exists(target + Backup)) Try(() => File.Copy(target + Backup, target, true));
        }
        foreach (string name in names.Append(CommitFile)) Try(() => File.Delete(PathOf(name) + Temporary));
    }

    private static void Try(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The undo does what it can; the error of the write is reported.
        }
    }
}
