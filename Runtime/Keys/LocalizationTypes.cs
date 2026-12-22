using System;
using System.Collections.Generic;
using RiseOn.Core;
using UnityEngine;

namespace RiseOn.Localization {
    [Serializable]
    public struct TextKey {
        [SerializeField] internal string id;
        public TextKey(string identity) { id = identity; }
        public override string ToString() { return id ?? ""; }
    }
    public readonly struct TextKey<TArgs> where TArgs : struct, ILocalizationArgs {
        public TextKey(string identity) { Key = new TextKey(identity); }
        internal TextKey Key { get; }
    }
    [Serializable]
    public struct AssetKey<T> where T : UnityEngine.Object {
        [SerializeField] internal string id;
        public AssetKey(string identity) { id = identity; }
        public override string ToString() { return id ?? ""; }
    }
    [Serializable]
    public struct LocaleKey {
        [SerializeField] internal string id;
        public LocaleKey(string identity) { id = identity; }
        public override string ToString() { return id ?? ""; }
    }
    public interface ILocalizationArgs {
        void Write(IDictionary<string, object> values);
    }
    public readonly struct LocaleSelection {
        internal LocaleSelection(bool auto, string identity, string tag = null) { IsAuto = auto; this.identity = identity; this.tag = tag; }
        internal readonly string identity;
        internal readonly string tag;
        public bool IsAuto { get; }
        public static LocaleSelection Auto => new(true, null);
        public static LocaleSelection Explicit(LocaleKey locale) { return new(false, locale.id); }
        public override string ToString() { return IsAuto ? "Auto" : tag ?? identity ?? "Invalid"; }
    }
    public enum LocalizationStatus { Uninitialized, Initializing, Ready, Failed, InvalidState }
    public enum LocaleSelectionReason { Explicit, Exact, Parent, SourceDefault, SelectionUnavailable }
    /// <summary>Changed, Unchanged and Resolved are successes; the rest are failures.</summary>
    public enum LocaleCode { NotReady, Changed, Unchanged, Resolved, Busy, UnsupportedLocale, UnknownKey, MissingTranslation, InvalidArguments, FormatFailed, LoadFailed, StorageFailed, NativeReadFailed, InvalidState, NotConfigured }
    // A struct: a lookup that succeeds allocates nothing.
    public readonly struct LocalizedTextResult {
        internal LocalizedTextResult(string value, TextKey key, string locale, long version, Result<LocaleCode> failure) { this.value = value; this.failure = failure; Key = key; Locale = locale; Version = version; }
        private readonly string value;
        private readonly Result<LocaleCode> failure;
        public bool IsSuccess => failure == null && value != null;
        public LocaleCode Code => failure?.Code ?? (value != null ? LocaleCode.Resolved : LocaleCode.NotReady);
        public string Value => IsSuccess ? value : throw new InvalidOperationException("A failed localization result has no value. " + failure, failure?.Error.Exception);
        internal TextKey Key { get; }
        public string Locale { get; }
        public long Version { get; }
        /// <summary>Null on success.</summary>
        public ResultError Error => failure?.Error;
        internal Result<LocaleCode> Failure => failure;
        public override string ToString() { return failure?.ToString() ?? Code.ToString(); }
    }
    public sealed class SupportedLocale {
        internal SupportedLocale(LanguageDefinition language) { Key = new(language.id); Tag = language.tag; NativeName = language.nativeName; IsRightToLeft = LocaleDirection.IsRightToLeft(language.tag); }
        public LocaleKey Key { get; }
        public string Tag { get; }
        public string NativeName { get; }
        public bool IsRightToLeft { get; }
    }
    public sealed class LocalizationSnapshot {
        internal LocalizationSnapshot(LocalizationStatus status, long version, LocaleSelection selection, string locale, LocaleSelectionReason reason, bool switching, Result<LocaleCode> error) {
            Status = status; Version = version; Selection = selection; Locale = locale; Reason = reason; IsSwitching = switching; LastFailure = error;
        }
        public LocalizationStatus Status { get; }
        public long Version { get; }
        public LocaleSelection Selection { get; }
        public string Locale { get; }
        public LocaleSelectionReason Reason { get; }
        public bool IsSwitching { get; }
        /// <summary>The latest failure, or null.</summary>
        public Result<LocaleCode> LastFailure { get; }
    }
}