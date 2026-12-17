using System;
using System.Collections.Generic;
using System.Globalization;

namespace AutoPromote
{
    internal static class PromotionPolicy
    {
        internal static bool TryParseIds(IEnumerable<string> input, out HashSet<ulong> ids)
        {
            ids = new HashSet<ulong>();
            if (input == null) return true;
            foreach (var raw in input)
            {
                ulong id;
                if (string.IsNullOrWhiteSpace(raw) ||
                    !ulong.TryParse(raw.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out id) || id == 0)
                    return false;
                ids.Add(id);
            }
            return true;
        }

        internal static bool Eligible(ulong id, bool bot, bool enabled, bool all,
            HashSet<ulong> allow, HashSet<ulong> exclude)
            => enabled && id != 0 && !bot && !exclude.Contains(id) && (all || allow.Contains(id));

        internal static bool ShouldPromote(int current, int target)
            => current >= 0 && current < target && target >= 1 && target <= 4;
    }
}
