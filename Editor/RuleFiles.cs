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
    internal readonly byte[]? ConfigBytes = Read(configPath);
    internal static byte[]? Read(string path) => File.Exists(path) ? File.ReadAllBytes(path) : null;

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
        return JsonSerializer.SerializeToUtf8Bytes(root, new JsonSerializerOptions { WriteIndented = true });
    }

    private static void Check(string path, byte[]? expected)
    {
        var current = Read(path);
        if ((current == null) != (expected == null) || !current.AsSpan().SequenceEqual(expected))
            throw new IOException("Settings changed outside this editor. Reopen to load the latest settings.");
        if (current != null && File.GetAttributes(path).HasFlag(FileAttributes.ReadOnly))
            throw new IOException(Path.GetFileName(path) + " is read-only.");
    }

    private static void Replace(string path, byte[]? bytes)
    {
        if (bytes == null) { File.Delete(path); return; }
        var tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(tmp, bytes);
            File.Move(tmp, path, true);
        }
        finally { File.Delete(tmp); }
    }

    // Keep each previous generation until the entire nested write succeeds.
    private static void WithBackup(string path, byte[]? original, Action write)
    {
        var backup = path + ".editor.bak";
        var previous = Read(backup);
        if (original == null && previous == null) { write(); return; }
        Replace(backup, original);
        try { write(); }
        catch
        {
            Replace(backup, previous);
            throw;
        }
    }

    public void Commit(Rules rules, Action saveConfig, Action restoreMemory)
    {
        var path = snapshot.FilePath;
        var json = Serialize(rules);
        Check(path, snapshot.Original);
        Check(configPath, ConfigBytes);
        WithBackup(path, snapshot.Original, () => WithBackup(configPath, ConfigBytes, Save));

        void Save()
        {
            Check(path, snapshot.Original);
            Check(configPath, ConfigBytes);
            try
            {
                saveConfig();
                Check(path, snapshot.Original);
                Replace(path, json);
            }
            catch
            {
                try { restoreMemory(); }
                finally
                {
                    var current = Read(configPath);
                    if ((current == null) != (ConfigBytes == null) || !current.AsSpan().SequenceEqual(ConfigBytes))
                        Replace(configPath, ConfigBytes);
                }
                throw;
            }
        }
    }
}
