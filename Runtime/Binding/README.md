# Text and asset bindings

Developers attach [components](../../README.md#components), select text/font keys with the picker, and supply matching arguments. Call Bind when gameplay arguments change; scenes wait for Boot.

Each binding owns its subscription and asset lease. Disable/destroy restores the original references before releasing them; enabling receives the current state. Do not attach a raw Unity localizer to the same property.

When a `LocalizedTmpText` subclass presents an already formatted value, call `base.Present(value)` only while `LocalizationSdk.Snapshot.Status` is `Ready`. The binding uses the active locale even if it has never resolved a text key. Refresh the value when the locale changes. For untrusted user input, use the literal user-text presentation API so markup stays disabled.

Failures clear text and retain LastFailure without echoing a key or English fallback. The binding does not mirror layout. SDK/Notifications values remain logical Unicode; pseudo localization affects only tools presentation. TMP presentation enables mark and mkmk without removing game features, and restores the original feature list on release.
