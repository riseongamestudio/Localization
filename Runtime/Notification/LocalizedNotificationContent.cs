using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using RiseOn.Localization;
using RiseOn.Notification;
using RiseOn.Core;
using Sirenix.OdinInspector;
using UnityEngine;

namespace RiseOn.Localization.Notification {
    [Serializable, TypeRegistryItem("Localized")]
    public class LocalizedNotificationContent : NotificationContentSource {
        [SerializeField] private TextKey title;
        [SerializeField] private List<InspectorArgument> titleArguments = new();
        [SerializeField] private TextKey body;
        [SerializeField] private List<InspectorArgument> bodyArguments = new();
        public override NotificationContent Resolve() {
            try {
                var snapshot = LocalizationSdk.Snapshot;
                var titleText = LocalizationSdk.Resolve(title, InspectorArgument.Values(titleArguments));
                var bodyText = LocalizationSdk.Resolve(body, InspectorArgument.Values(bodyArguments));
                if (!titleText.IsSuccess || !bodyText.IsSuccess) throw new InvalidOperationException((titleText.Error ?? bodyText.Error).ToString(), titleText.Error?.Exception ?? bodyText.Error?.Exception);
                if (snapshot.Version != titleText.Version || titleText.Version != bodyText.Version || string.IsNullOrWhiteSpace(titleText.Value) || string.IsNullOrWhiteSpace(bodyText.Value) || Regex.IsMatch(titleText.Value + bodyText.Value, "<[^>]+>")) throw new InvalidOperationException("Notification text must be nonempty, plain, and from one committed version.");
                return new NotificationContent(titleText.Value, bodyText.Value, titleText.Locale);
            } catch (Exception cause) { throw new InvalidOperationException("InvalidContent: " + cause.Message, cause); }
        }
    }
}