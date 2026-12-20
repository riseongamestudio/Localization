using System;
using System.Globalization;
using System.Linq;
using UnityEngine;
namespace RiseOn.Localization.LocalOwnership {
    // Primitive string catalog data keeps exact owner identity independent from the
    // stock sorting/routing id. Length framing supports arbitrary original paths.
    internal static class LocalOwnerRoute {
        private const string Prefix = "RiseOn.LocalOwner.v1|";
        internal static string Encode(string identity, string route) {
            if (string.IsNullOrEmpty(identity) || string.IsNullOrEmpty(route))
                throw new ArgumentException("Require exact owner identity and catalog route.");
            return Prefix + identity.Length.ToString(CultureInfo.InvariantCulture) + ":" + identity + route;
        }
        [Serializable]
        internal sealed class Choice {
            public string identity, runtimeType, subKey; public bool named;
        }
        [Serializable]
        private sealed class Selection {
            public string identity, route; public Choice[] choices;
        }
        private const string SelectionPrefix = "RiseOn.LocalOwner.selection1|";
        internal static string EncodeSelection(string identity, string route, Choice[] choices) {
            if (string.IsNullOrEmpty(identity) || string.IsNullOrEmpty(route) || choices == null || choices.Length == 0 || choices.Any(x => x == null || string.IsNullOrEmpty(x.identity) || Type.GetType(x.runtimeType, false) == null))
                throw new ArgumentException("Require exact ordered player selection metadata.");
            if (choices.Any(x => x.named && x.subKey == null) || choices.Where(x => x.named).GroupBy(x => x.subKey, StringComparer.Ordinal).Any(g => g.Count() > 1))
                throw new ArgumentException("Require unique exact subobject names.");
            return SelectionPrefix + JsonUtility.ToJson(new Selection { identity = identity, route = route, choices = choices });
        }
        private static bool SelectionData(string data, out Selection selection) {
            selection = null;
            if (data == null || !data.StartsWith(SelectionPrefix, StringComparison.Ordinal))
                return false;
            try {
                selection = JsonUtility.FromJson<Selection>(data.Substring(SelectionPrefix.Length));
                return selection != null && !string.IsNullOrEmpty(selection.identity) && !string.IsNullOrEmpty(selection.route) && selection.choices != null && selection.choices.Length > 0 && selection.choices.All(x => x != null && !string.IsNullOrEmpty(x.identity) && Type.GetType(x.runtimeType, false) != null) && selection.choices.Select(x => x.identity).Distinct(StringComparer.Ordinal).Count() == selection.choices.Length && !selection.choices.Any(x => x.named && x.subKey == null) && !selection.choices.Where(x => x.named).GroupBy(x => x.subKey, StringComparer.Ordinal).Any(g => g.Count() > 1);
            } catch (ArgumentException) { selection = null; return false; }
        }
        internal static bool TryResolve(string data, string route, Type requested, out string identity) {
            identity = null;
            if (requested == null)
                return false;
            if (data != null && data.StartsWith(SelectionPrefix, StringComparison.Ordinal)) {
                if (!SelectionData(data, out var selection))
                    return false;
                // Accept only a stock synthesized suffix naming one prepared object.
                // Keep arbitrary/stale rewrites rejected, including exact-only v1 data.
                var named = selection.route != route;
                var first = selection.choices.FirstOrDefault(x => (!named || x.named && route == selection.route + "[" + x.subKey + "]") && requested.IsAssignableFrom(Type.GetType(x.runtimeType, true)));
                if (first == null)
                    return false;
                identity = first.identity;
                return true;
            }
            return TryMatch(data, route, out identity);
        }
        internal static bool TryRead(string data, out string identity, out string route) {
            identity = null;
            route = null;
            if (data != null && data.StartsWith(SelectionPrefix, StringComparison.Ordinal)) {
                if (!SelectionData(data, out var selection))
                    return false;
                identity = selection.identity;
                route = selection.route;
                return true;
            }
            if (data == null || !data.StartsWith(Prefix, StringComparison.Ordinal))
                return false;
            var separator = data.IndexOf(':', Prefix.Length);
            if (separator < 0 || !int.TryParse(data.Substring(Prefix.Length, separator - Prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var length) || length <= 0)
                return false;
            var start = separator + 1;
            if (length >= data.Length - start)
                return false;
            identity = data.Substring(start, length);
            route = data.Substring(start + length);
            return true;
        }
        internal static bool TryMatch(string data, string route, out string identity) {
            if (TryRead(data, out identity, out var stored) && string.Equals(stored, route, StringComparison.Ordinal))
                return true;
            identity = null;
            return false;
        }
    }
}