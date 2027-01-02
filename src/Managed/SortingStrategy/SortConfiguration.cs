#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using ItemType = StashManagementHelper.SortingStrategy.ItemTypes.ItemType;

namespace StashManagementHelper.SortingStrategy;

internal sealed class SortConfiguration(string path)
{
    internal static readonly string[] DefaultCriteria = ["ContainerSize", "CellSize", "ItemType", "Weight", "Value"];
    private static readonly JsonSerializerOptions Formatting = new() { WriteIndented = true };

    private byte[]? lastRead;
    private string? lastFailure;
    internal byte[]? Original => lastRead;
    internal string FilePath => path;
    public string[] Criteria { get; private set; } = DefaultCriteria;
    public List<ItemType> Types { get; private set; } = [.. ItemTypes.DefaultOrder];

    // Reload replaces these collections. An in-flight command keeps the prior generation.
    internal SortConfiguration Snapshot() => (SortConfiguration)MemberwiseClone();

    internal int[] Ranks()
    {
        var ranks = new int[ItemTypes.DefaultOrder.Length];
        Array.Fill(ranks, -1);
        for (int i = Types.Count - 1; i >= 0; i--) ranks[(int)Types[i]] = i;
        return ranks;
    }

    public SortConfiguration ReadSnapshot(Action<string> warn)
    {
        var snapshot = new SortConfiguration(path);
        snapshot.Read(_ => { }, warn, false);
        return snapshot;
    }

    public void Load(Action<string> info, Action<string> warn) => Read(info, warn, true);

    private void Read(Action<string> info, Action<string> warn, bool persist)
    {
        try
        {
            if (!File.Exists(path))
            {
                if (!persist) return;
                var defaults = JsonSerializer.SerializeToUtf8Bytes(new
                {
                    sortOrder = DefaultCriteria,
                    itemTypeOrder = ItemTypes.DefaultOrder.Select(t => t.ToString())
                }, Formatting);
                Save(defaults, null);
                lastRead = defaults;
                Criteria = DefaultCriteria;
                Types = [.. ItemTypes.DefaultOrder];
                return;
            }

            // A small file. Compare the actual snapshot so quick edits with the same timestamp are seen.
            var original = File.ReadAllBytes(path);
            if (lastRead != null && original.AsSpan().SequenceEqual(lastRead))
                return;
            lastRead = null;
            var content = original.AsSpan();
            if (content.StartsWith(System.Text.Encoding.UTF8.Preamble))
                content = content[System.Text.Encoding.UTF8.Preamble.Length..];

            var root = JsonNode.Parse(content, documentOptions: new JsonDocumentOptions { AllowDuplicateProperties = false })
                as JsonObject ?? throw new JsonException("Expected a JSON object.");
            var criteria = ReadNames(root, "sortOrder");
            var names = ReadNames(root, "itemTypeOrder").ToList();
            var previousCount = names.Count;
            CompleteOrder(names);

            // Unknown names stay in the document so upgrading does not erase another version's settings.
            var types = new List<ItemType>();
            foreach (var name in names)
            {
                if (Enum.TryParse<ItemType>(name, out var type) && type.ToString() == name && Enum.IsDefined(type))
                    types.Add(type);
                else
                    warn($"Unrecognized category '{name}' in {path}. Ignoring it for this sort.");
            }

            Criteria = criteria;
            Types = types;
            info($"Loaded sorting configuration from {path}.");
            if (!persist || names.Count == previousCount)
            {
                lastRead = original;
                lastFailure = null;
                return;
            }

            root["itemTypeOrder"] = JsonSerializer.SerializeToNode(names);
            var upgraded = JsonSerializer.SerializeToUtf8Bytes(root, Formatting);
            var backup = Save(upgraded, original);
            lastRead = upgraded;
            lastFailure = null;
            info($"Added {names.Count - previousCount} categories to {path}. Original saved to {backup}.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or ArgumentException)
        {
            if (!persist) throw;
            if (lastFailure == ex.Message) return;
            lastFailure = ex.Message;
            warn($"Could not load or upgrade {path}. Using the in-memory sort order. {ex.Message}");
        }
    }

    private static string[] ReadNames(JsonObject root, string key)
    {
        var names = root[key]?.Deserialize<string[]>() ?? throw new JsonException($"Missing or invalid {key}.");
        if (names.Any(string.IsNullOrWhiteSpace) || names.Distinct(StringComparer.Ordinal).Count() != names.Length)
            throw new JsonException($"Empty or duplicate entry in {key}.");
        return names;
    }

    private static void CompleteOrder(List<string> names)
    {
        // Insert each missing name beside its default neighbor, never moving a player's existing entry.
        string? previous = null;
        foreach (var type in ItemTypes.DefaultOrder)
        {
            var name = type.ToString();
            if (!names.Contains(name))
                names.Insert(previous == null ? 0 : names.IndexOf(previous) + 1, name);
            previous = name;
        }
    }

    internal string? Save(byte[] updated, byte[]? original)
    {
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temp, updated);
            if (original == null)
            {
                File.Move(temp, path); // Never replace a file created since the existence check.
                return null;
            }

            if (File.GetAttributes(path).HasFlag(FileAttributes.ReadOnly))
                throw new IOException("The file is read-only.");

            var backup = path + ".bak";
            for (int i = 1; File.Exists(backup); i++)
                backup = path + ".bak." + i;

            // Block writers during the backup. Windows needs the read handle closed for replacement.
            using (var current = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                var bytes = new byte[original.Length];
                if (current.Length != bytes.Length || current.ReadAtLeast(bytes, bytes.Length, false) != bytes.Length ||
                    !bytes.AsSpan().SequenceEqual(original))
                    throw new IOException("The file changed during the upgrade.");

                using var stream = File.Open(backup, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                stream.Write(original);
                stream.Flush(flushToDisk: true);
            }
            if (!File.ReadAllBytes(path).AsSpan().SequenceEqual(original))
                throw new IOException("The file changed during the backup.");
            var displaced = temp + ".displaced";
            File.Replace(temp, path, displaced);
            if (!File.ReadAllBytes(displaced).AsSpan().SequenceEqual(original))
                throw new IOException("Concurrent migration edit preserved in " + displaced);
            File.Delete(displaced);
            return backup;
        }
        finally
        {
            File.Delete(temp);
        }
    }
}
