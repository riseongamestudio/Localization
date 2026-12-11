using System;
using System.Collections.Generic;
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
    public enum LocalizationErrorCode { NotReady, UnknownKey, MissingTranslation, InvalidArguments, FormatFailed, InvalidState, LoadFailed, StorageFailed, NativeReadFailed }
    public enum LocaleSelectionReason { Explicit, Exact, Parent, SourceDefault, SelectionUnavailable }
    public enum LocaleSelectionOutcome { Changed, Unchanged, NotReady, Busy, UnsupportedLocale, LoadFailed, StorageFailed, InvalidState }
    public sealed class LocalizationError {
        internal LocalizationError(LocalizationErrorCode code, string operation, string key, string locale, Exception cause) {
            Code = code; Operation = operation; Key = key; Locale = locale; Cause = cause;
        }
        public LocalizationErrorCode Code { get; }
        public string Operation { get; }
        public string Key { get; }
        public string Locale { get; }
        public Exception Cause { get; }
        public override string ToString() { return $"{Code}: {Operation}, key={Key}, locale={Locale}: {Cause}"; }
    }
    public readonly struct LocalizedTextResult {
        internal LocalizedTextResult(string value, TextKey key, string locale, long version, LocalizationError error) { this.value = value; Key = key; Locale = locale; Version = version; Error = error; }
        private readonly string value;
        public bool Success => Error == null && value != null;
        public string Value => Success ? value : throw new InvalidOperationException("A failed localization result has no value.", Error?.Cause);
        internal TextKey Key { get; }
        public string Locale { get; }
        public long Version { get; }
        public LocalizationError Error { get; }
    }
    public readonly struct LocaleSelectionResult {
        internal LocaleSelectionResult(LocaleSelectionOutcome outcome, LocalizationError error = null) { Outcome = outcome; Error = error; }
        public LocaleSelectionOutcome Outcome { get; }
        public LocalizationError Error { get; }
    }
    public sealed class SupportedLocale {
        internal SupportedLocale(LanguageDefinition language) { Key = new(language.id); Tag = language.tag; NativeName = language.nativeName; IsRightToLeft = LocaleDirection.IsRightToLeft(language.tag); }
        public LocaleKey Key { get; }
        public string Tag { get; }
        public string NativeName { get; }
        public bool IsRightToLeft { get; }
    }
    public sealed class LocalizationSnapshot {
        internal LocalizationSnapshot(LocalizationStatus status, long version, LocaleSelection selection, string locale, LocaleSelectionReason reason, bool switching, LocalizationError error) {
            Status = status; Version = version; Selection = selection; Locale = locale; Reason = reason; IsSwitching = switching; LastError = error;
        }
        public LocalizationStatus Status { get; }
        public long Version { get; }
        public LocaleSelection Selection { get; }
        public string Locale { get; }
        public LocaleSelectionReason Reason { get; }
        public bool IsSwitching { get; }
        public LocalizationError LastError { get; }
    }
}