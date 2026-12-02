using System;
using System.Collections.Generic;
using UnityEngine;

namespace EconomyMod.UI
{
    /// <summary>A button which opens a module-owned Kingdom panel.</summary>
    public sealed class KingdomPanelAction
    {
        public string OwnerId { get; private set; }
        public string Id { get; private set; }
        public string Label { get; private set; }
        public string IconPath { get; private set; }
        public int Order { get; private set; }
        internal Func<Kingdom, bool> CanOpen { get; private set; }
        internal Action<Kingdom> Open { get; private set; }

        internal KingdomPanelAction(string owner, string id, string label, string icon, int order,
            Func<Kingdom, bool> canOpen, Action<Kingdom> open)
        {
            OwnerId = owner; Id = id; Label = label; IconPath = icon; Order = order;
            CanOpen = canOpen; Open = open;
        }
    }

    /// <summary>
    /// Stable seam for modules that want a button in the in-place Kingdom panel.
    /// The host owns rendering; the registered module keeps ownership of its own window.
    /// </summary>
    public static class KingdomPanelActionRegistry
    {
        private static readonly object Sync = new object();
        private static readonly List<KingdomPanelAction> Actions = new List<KingdomPanelAction>();
        public static event Action Changed;

        public static bool Register(string ownerId, string id, string label, string iconPath, int order,
            Func<Kingdom, bool> canOpen, Action<Kingdom> open)
        {
            if (string.IsNullOrWhiteSpace(ownerId) || string.IsNullOrWhiteSpace(id)
                || string.IsNullOrWhiteSpace(label) || open == null) return false;
            string owner = ownerId.Trim();
            string key = id.Trim();
            lock (Sync)
            {
                for (int i = 0; i < Actions.Count; i++)
                    if (string.Equals(Actions[i].OwnerId, owner, StringComparison.Ordinal)
                        && string.Equals(Actions[i].Id, key, StringComparison.Ordinal)) return false;
                Actions.Add(new KingdomPanelAction(owner, key, label.Trim(), iconPath, order, canOpen, open));
                Actions.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order)
                    : string.Compare(a.OwnerId + ":" + a.Id, b.OwnerId + ":" + b.Id, StringComparison.Ordinal));
            }
            RaiseChanged();
            return true;
        }

        public static int UnregisterOwner(string ownerId)
        {
            if (string.IsNullOrWhiteSpace(ownerId)) return 0;
            int removed;
            lock (Sync) removed = Actions.RemoveAll(x => string.Equals(x.OwnerId, ownerId.Trim(), StringComparison.Ordinal));
            if (removed > 0) RaiseChanged();
            return removed;
        }

        public static KingdomPanelAction[] GetAvailable(Kingdom kingdom)
        {
            var snapshot = new List<KingdomPanelAction>();
            lock (Sync) snapshot.AddRange(Actions);
            snapshot.RemoveAll(x =>
            {
                try { return x.CanOpen != null && !x.CanOpen(kingdom); }
                catch (Exception e)
                {
                    Debug.LogWarning("[ClassicalEconomics][KingdomPanel] CanOpen failed: " + x.OwnerId + ":" + x.Id + " / " + e.Message);
                    return true;
                }
            });
            return snapshot.ToArray();
        }

        public static bool HasOwner(string ownerId)
        {
            if (string.IsNullOrWhiteSpace(ownerId)) return false;
            lock (Sync) return Actions.Exists(x => string.Equals(x.OwnerId, ownerId.Trim(), StringComparison.Ordinal));
        }

        public static bool TryOpen(string ownerId, string id, Kingdom kingdom)
        {
            if (kingdom == null || kingdom.isRekt()) return false;
            KingdomPanelAction action;
            lock (Sync) action = Actions.Find(x => string.Equals(x.OwnerId, ownerId, StringComparison.Ordinal)
                && string.Equals(x.Id, id, StringComparison.Ordinal));
            if (action == null) return false;
            try
            {
                if (action.CanOpen != null && !action.CanOpen(kingdom)) return false;
                action.Open(kingdom);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[ClassicalEconomics][KingdomPanel] Open failed: " + ownerId + ":" + id + " / " + e.Message);
                return false;
            }
        }

        private static void RaiseChanged()
        {
            try { Changed?.Invoke(); }
            catch (Exception e) { Debug.LogWarning("[ClassicalEconomics][KingdomPanel] Changed callback failed: " + e.Message); }
        }
    }
}
