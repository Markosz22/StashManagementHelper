#nullable enable
using System;
using System.IO;
using System.Linq;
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

    public void Refresh(byte[]? disk)
    {
        var memoryChanged = !values.SequenceEqual(Values(config));
        var auto = config.SaveOnConfigSet;
        // An external writer can also restore the original bytes after an F12 autosave.
        if ((!auto || !memoryChanged) && (disk == null) == (baseline == null) && disk.AsSpan().SequenceEqual(baseline)) return;
        if (disk != null)
        {
            if (!auto && memoryChanged)
                throw new IOException("Both the settings file and unsaved manager values changed. Resolve them before editing.");
            try
            {
                config.SaveOnConfigSet = false;
                config.Reload();
                if (!disk.AsSpan().SequenceEqual(File.ReadAllBytes(config.ConfigFilePath)))
                    throw new IOException("Settings changed while loading. Reopen the editor.");
            }
            finally { config.SaveOnConfigSet = auto; }
        }
        baseline = disk;
        values = Values(config);
    }
}
