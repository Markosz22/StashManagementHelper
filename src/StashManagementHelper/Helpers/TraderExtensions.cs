#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Comfort.Common;
using EFT;
using EFT.Trading;
using Il2CppSystem.Threading.Tasks;
using SPTushonka.Reflection.Utils;

namespace StashManagementHelper.Helpers;

public static class TraderExtensions
{
    private static readonly Dictionary<string, Task<Result<SupplyData>>> Pending = new();
    private static IEftSession? _session;
    private static DateTime _nextRequest;

    public static IEnumerable<Trader> Traders =>
        _session?.Traders?.Where(t => !t.Settings.AvailableInRaid) ?? [];

    public static SupplyData? GetSupplyData(this Trader trader) => trader._supplyData;

    // Start requests when the panel opens. Collect completed results on the game
    // thread before sorting, without waiting for network or Unity continuations.
    public static void RefreshSupplyData()
    {
        try
        {
            var session = ClientAppUtils.GetMainApp()?.GetClientBackEndSession();
            if (_session?.Pointer != session?.Pointer)
            {
                Pending.Clear();
                _session = session;
                _nextRequest = DateTime.MinValue;
            }

            if (session == null) return;

            var now = DateTime.UtcNow;
            var canRequest = now >= _nextRequest;
            foreach (var trader in Traders)
            {
                var id = trader.Id;
                if (trader.GetSupplyData() != null)
                {
                    Pending.Remove(id);
                    continue;
                }

                if (!Pending.TryGetValue(id, out var task))
                {
                    if (!canRequest) continue;
                    _nextRequest = now.AddSeconds(10);
                    task = session.GetSupplyData(id);
                    if (task == null) continue;
                    Pending.Add(id, task);
                }

                if (!task.IsCompleted) continue;
                Pending.Remove(id);
                if (task.IsFaulted || task.IsCanceled) continue;

                var result = task.Result;
                if (result.Succeed && result.Value != null)
                {
                    trader._supplyData = result.Value;
                }
            }
        }
        catch (Exception ex)
        {
            ItemManager.Logger.LogError($"Failed to update trader supply data: {ex}");
        }
    }
}
