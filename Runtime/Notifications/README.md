# Notification content

Developers optionally install Notifications and select the Localized content source in notification settings. The adapter assembly is gated by package presence, without a hard dependency. See the [main guide](../../README.md).

Select title/body with the picker and declare Title Arguments and Body Arguments using each key's schema: name, String / Integer / Decimal / Count, and a value available when the plan is built. Decimal uses invariant culture (for example, `1.25`); Count is nonnegative. Validation reads the source in the notification definition and blocks invalid keys/arguments, empty cells, or rich text in any enabled locale before building.

Resolution is synchronous at one committed Version, without I/O. Strings retain logical Unicode for native notifications. Not-ready, missing, formatting/argument errors, or nonplain/empty output produce InvalidContent through an exception that retains the cause. Notifications owns plan timing; the adapter uses declared scalar data without awaiting asynchronous sources.

Notifications owns scheduling, variants, OS permissions, and submitted payloads. Locale changes do not modify previously submitted payloads.
