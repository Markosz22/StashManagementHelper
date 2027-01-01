#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using BepInEx.Configuration;

namespace StashManagementHelper.Editor;

// ConfigFile.Save writes every entry. Only accept a new disk baseline after
// the corresponding values have been loaded into the bound entries.
internal sealed class ConfigSync(ConfigFile config)
{
    private byte[]? baseline = InitialBytes(config);
    private object[] values = Values(config);
    private static object[] Values(ConfigFile file) => file.Values.Select(e => e.BoxedValue).ToArray();

    private static byte[]? InitialBytes(ConfigFile file)
    {
        // A locked file must not prevent the plugin from installing its patches.
        try { return RuleFiles.Read(file.ConfigFilePath); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    // Preserve unbound entries, headers and comments. Never call Save on the live file.
    internal static byte[] Stage(ConfigFile config, byte[]? disk, bool validateOnly = false)
    {
        if (disk == null) throw new IOException("Settings file missing. Restore it before editing.");
        using var reader = new StreamReader(new MemoryStream(disk), Encoding.UTF8, true);
        var remaining = new HashSet<ConfigDefinition>(config.Keys);
        var section = "";
        var text = new StringBuilder(disk.Length);
        while (reader.ReadLine() is { } line)
        {
            var value = line.Trim();
            if (value.StartsWith('[') && value.EndsWith(']')) section = value[1..^1];
            else if (!value.StartsWith('#') && value.IndexOf('=') is > 0 and var split)
            {
                var definition = new ConfigDefinition(section, value[..split].Trim());
                if (config.ContainsKey(definition))
                {
                    if (!remaining.Remove(definition)) throw new IOException("Duplicate setting " + definition);
                    var entry = config[definition];
                    if (validateOnly)
                        _ = TomlTypeConverter.ConvertToValue(value[(split + 1)..].Trim(), entry.SettingType);
                    else line = definition.Key + " = " + entry.GetSerializedValue();
                }
            }
            text.AppendLine(line);
        }
        if (remaining.Count != 0) throw new IOException("Missing setting " + remaining.First());
        return Encoding.UTF8.GetBytes(text.ToString());
    }

    internal void Accept(byte[] committed)
    {
        baseline = committed;
        values = Values(config);
    }

    public void Refresh(byte[]? disk)
    {
        if (disk == null) throw new IOException("Settings file was removed. Restore it before reopening.");
        var memoryChanged = !values.SequenceEqual(Values(config));
        var auto = config.SaveOnConfigSet;
        // An external writer can also restore the original bytes after an F12 autosave.
        if ((!auto || !memoryChanged) && baseline != null && disk.AsSpan().SequenceEqual(baseline)) return;
        if (!auto && memoryChanged)
            throw new IOException("Both the settings file and unsaved manager values changed. Resolve them before editing.");
        Stage(config, disk, true);
        var prior = config.Values.Select(e => (Entry: e, Value: e.BoxedValue)).ToArray();
        try
        {
            config.SaveOnConfigSet = false;
            config.Reload();
            if (!disk.AsSpan().SequenceEqual(File.ReadAllBytes(config.ConfigFilePath)))
                throw new IOException("Settings changed while loading. Reopen the editor.");
        }
        catch
        {
            foreach (var (entry, value) in prior) entry.BoxedValue = value;
            throw;
        }
        finally { config.SaveOnConfigSet = auto; }
        Accept(disk);
    }
}
