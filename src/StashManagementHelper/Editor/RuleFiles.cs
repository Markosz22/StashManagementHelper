#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using StashManagementHelper.SortingStrategy;

namespace StashManagementHelper.Editor;

// Created from a read-only JSON snapshot and the corresponding BepInEx file.
internal sealed class RuleFiles(SortConfiguration snapshot, string configPath)
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };
    internal readonly byte[]? ConfigBytes = Read(configPath);
    internal static byte[]? Read(string path)
    {
        try { return File.ReadAllBytes(path); }
        catch (FileNotFoundException) { return null; }
    }

    private byte[] Serialize(Rules rules)
    {
        var root = snapshot.Original == null ? new JsonObject() :
            JsonNode.Parse(Encoding.UTF8.GetString(snapshot.Original).TrimStart('\uFEFF'))!.AsObject();
        // Keep unknown names at their original indices for forward compatibility.
        void Put(string field, string[] names)
        {
            var ordered = names.ToList();
            var old = root[field]?.Deserialize<string[]>() ?? [];
            for (int i = 0; i < old.Length; i++)
                if (!names.Contains(old[i])) ordered.Insert(Math.Min(i, ordered.Count), old[i]);
            root[field] = JsonSerializer.SerializeToNode(ordered);
        }
        Put("sortOrder", rules.Priority.Select(r => r.Id).ToArray());
        Put("itemTypeOrder", rules.StoredCategories.Select(t => t.ToString()).ToArray());
        return JsonSerializer.SerializeToUtf8Bytes(root, Indented);
    }

    private static void Check(string path, byte[]? expected, bool writing = true)
    {
        var current = Read(path);
        if ((current == null) != (expected == null) || !current.AsSpan().SequenceEqual(expected))
            throw new IOException("Settings changed outside this editor. Reopen to load the latest settings.");
        if (writing && current != null && File.GetAttributes(path).HasFlag(FileAttributes.ReadOnly))
            throw new IOException(Path.GetFileName(path) + " is read-only.");
    }

    // The journal contains the old and staged generations, including both backups.
    // Paths always come from the plugin, never from recovery data.
    internal sealed record Generation(byte[]? Before, byte[]? After);
    internal static string Journal(string json) => json + ".editor.pending";
    private static string[] Paths(string json, string cfg) => [json + ".editor.bak", cfg + ".editor.bak", cfg, json];
    private static bool Same(byte[]? a, byte[]? b) =>
        (a == null) == (b == null) && a.AsSpan().SequenceEqual(b);

    private static void Publish(string path, byte[]? before, byte[]? after)
    {
        if (Same(before, after)) return;
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        var displaced = temp + ".displaced";
        try
        {
            if (after != null)
            {
                using var stream = File.Open(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                stream.Write(after);
                stream.Flush(true);
            }
            Check(path, before);
            if (before == null) { File.Move(temp, path); return; }
            if (after == null) File.Move(path, displaced);
            else File.Replace(temp, path, displaced);
            // Capture even a writer racing the last check and the atomic replacement.
            if (!Same(Read(displaced), before))
                throw new IOException("Concurrent edit preserved in " + displaced);
            File.Delete(displaced);
        }
        finally { File.Delete(temp); }
    }

    private static void Rollback(string[] paths, Generation[] changes, string journal)
    {
        Exception? failure = null;
        for (int i = paths.Length - 1; i >= 0; --i)
        {
            try
            {
                var (before, after) = changes[i];
                var current = Read(paths[i]);
                if (Same(current, before)) continue;
                if (!Same(current, after)) throw new IOException("External change to " + paths[i]);
                Publish(paths[i], after, before);
            }
            catch (Exception e) { failure ??= e; }
        }
        if (failure != null)
            throw new IOException($"Recovery required. Check {journal}. {failure.Message}", failure);
        File.Delete(journal);
    }

    internal static bool Recover(string json, string cfg)
    {
        var journal = Journal(json);
        if (Read(journal) is not { } bytes) return false;
        var paths = Paths(json, cfg);
        var changes = JsonSerializer.Deserialize<Generation[]>(bytes);
        if (changes == null || changes.Length != paths.Length || changes.Any(c => c == null) ||
            changes[2].After == null || changes[3].After == null ||
            !Same(changes[0].After, changes[3].Before) || !Same(changes[1].After, changes[2].Before))
            throw new IOException("Invalid recovery data in " + journal);
        if (paths.Select(Read).Zip(changes).All(p => Same(p.First, p.Second.After)))
            File.Delete(journal);
        else Rollback(paths, changes, journal);
        return true;
    }

    internal void ValidateSnapshot()
    {
        Check(Journal(snapshot.FilePath), null);
        Check(configPath, ConfigBytes, false);
        Check(snapshot.FilePath, snapshot.Original, false);
    }

    public byte[] Commit(Rules rules, Func<byte[]> stageConfig, Action restoreMemory)
    {
        var path = snapshot.FilePath;
        var paths = Paths(path, configPath);
        var journal = Journal(path);
        var json = Serialize(rules);
        var old = new[] { Read(paths[0]), Read(paths[1]), ConfigBytes, snapshot.Original };
        void Validate()
        {
            for (int i = 0; i < paths.Length; ++i) Check(paths[i], old[i]);
            Check(journal, null);
        }
        Validate();
        try
        {
            var cfg = stageConfig();
            Validate();
            Generation[] changes = [new(old[0], old[3]), new(old[1], old[2]), new(old[2], cfg), new(old[3], json)];
            Publish(journal, null, JsonSerializer.SerializeToUtf8Bytes(changes));
            try
            {
                for (int i = 0; i < paths.Length; i++)
                    Publish(paths[i], old[i], changes[i].After);
                for (int i = 0; i < paths.Length; i++) Check(paths[i], changes[i].After);
                File.Delete(journal);
                return cfg;
            }
            catch (Exception save)
            {
                try { Rollback(paths, changes, journal); }
                catch (Exception rollback)
                {
                    throw new IOException(rollback.Message, new AggregateException(save, rollback));
                }
                throw;
            }
        }
        catch { restoreMemory(); throw; }
    }
}
