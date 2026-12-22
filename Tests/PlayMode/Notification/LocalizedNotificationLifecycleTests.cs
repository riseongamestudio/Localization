#pragma warning disable ROLLOC001 // Tests deliberately mutate Unity data to verify failure boundaries.
using Cysharp.Threading.Tasks;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Backend = UnityEngine.Localization.Settings.LocalizationSettings;
using System.Threading;
using NUnit.Framework;
using RiseOn.Localization.Notification;
using UnityEngine;
using UnityEngine.TestTools;

namespace RiseOn.Localization.Tests {
    [PrebuildSetup("RiseOn.Bootstrap.Testing.BootTestSetup")]
    internal sealed class LocalizedNotificationLifecycleTests {
        [UnityTest] public IEnumerator AllScalarKindsStayLogicalAndRichArgumentsAreRejected() {
            LocalizationSdk.ResetStatics(); PlayerPrefs.DeleteKey(LocalizationSdk.PreferenceKey); LocalizationSdk.readPreferences = () => new[] { "en" };
            var settings = LocalizationSettings.Load(); var key = settings.keys.First(key => key.id is "11111111111111111111111111111111");
            var args = key.args; var smart = key.smart;
            UnityEngine.Localization.Tables.StringTableEntry entry = null; string value = null; var entrySmart = false;
            try {
                var boot = LocalizationSdk.Initialize(CancellationToken.None); while (!boot.IsCompleted) yield return null; if (boot.IsFaulted) throw boot.Exception;
                var table = Backend.StringDatabase.GetTableAsync(new Guid(settings.stringCollection), Backend.SelectedLocale); yield return table;
                entry = table.Result.GetEntry(key.entry); value = entry.Value; entrySmart = entry.IsSmart;
                key.smart = true; key.args = new List<ArgumentDefinition> {
                    new() { name = "player", kind = ArgumentKind.String }, new() { name = "level", kind = ArgumentKind.Integer },
                    new() { name = "price", kind = ArgumentKind.Decimal }, new() { name = "count", kind = ArgumentKind.Count }
                };
                entry.Value = "{player}: {level}, {price}, {count}"; entry.IsSmart = true;
                var source = new LocalizedNotificationContent();
                const string arguments = "[{\"name\":\"player\",\"kind\":0,\"text\":\"Ada & Bob\"},{\"name\":\"level\",\"kind\":1,\"integer\":-2},{\"name\":\"price\",\"kind\":2,\"number\":\"1.25\"},{\"name\":\"count\",\"kind\":3,\"integer\":4}]";
                var json = "{\"title\":{\"id\":\"" + key.id + "\"},\"body\":{\"id\":\"" + key.id + "\"},\"titleArguments\":" + arguments + ",\"bodyArguments\":" + arguments + "}";
                JsonUtility.FromJsonOverwrite(json, source);
                Assert.That(source.Resolve().Title, Is.EqualTo("Ada & Bob: -2, 1.25, 4"));
                JsonUtility.FromJsonOverwrite(json.Replace("Ada & Bob", "<b>Ada</b>"), source);
                Assert.Throws<InvalidOperationException>(() => source.Resolve());
            } finally {
                if (entry != null) { entry.Value = value; entry.IsSmart = entrySmart; }
                key.args = args; key.smart = smart; LocalizationSdk.ResetStatics(); PlayerPrefs.DeleteKey(LocalizationSdk.PreferenceKey);
            }
        }
        [UnityTest] public IEnumerator ScalarContentUsesCommittedLocaleAndVersionAndRejectsInvalidArguments() {
            LocalizationSdk.ResetStatics(); PlayerPrefs.DeleteKey(LocalizationSdk.PreferenceKey);
            LocalizationSdk.readPreferences = () => new[] { "en" };
            try {
                var boot = LocalizationSdk.Initialize(CancellationToken.None);
                while (!boot.IsCompleted) yield return null;
                if (boot.IsFaulted) throw boot.Exception;
                var source = new LocalizedNotificationContent();
                JsonUtility.FromJsonOverwrite("{\"title\":{\"id\":\"22222222222222222222222222222222\"},\"body\":{\"id\":\"22222222222222222222222222222222\"},\"titleArguments\":[{\"name\":\"count\",\"kind\":3,\"integer\":3}],\"bodyArguments\":[{\"name\":\"count\",\"kind\":3,\"integer\":7}]}", source);
                var before = LocalizationSdk.Snapshot.Version; var content = source.Resolve();
                Assert.That(content.Title, Is.EqualTo("3 items")); Assert.That(content.Body, Is.EqualTo("7 items")); Assert.That(content.Locale, Is.EqualTo("en"));
                Assert.That(LocalizationSdk.Snapshot.Version, Is.EqualTo(before));
                var change = LocalizationSdk.SelectLocaleAsync(LocaleSelection.Explicit(new LocaleKey("44444444444444444444444444444444"))).AsTask();
                while (!change.IsCompleted) yield return null;
                content = source.Resolve(); Assert.That(content.Title, Is.EqualTo("3 vật phẩm")); Assert.That(content.Body, Is.EqualTo("7 vật phẩm")); Assert.That(content.Locale, Is.EqualTo("vi"));
                Assert.That(LocalizationSdk.Snapshot.Version, Is.EqualTo(before + 1));
                JsonUtility.FromJsonOverwrite("{\"titleArguments\":[]}", source);
                Assert.Throws<InvalidOperationException>(() => source.Resolve());
                LocalizationSdk.ResetStatics(); Assert.Throws<InvalidOperationException>(() => source.Resolve());
            } finally { LocalizationSdk.ResetStatics(); PlayerPrefs.DeleteKey(LocalizationSdk.PreferenceKey); }
        }
    }
}