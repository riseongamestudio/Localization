# Locale selection

Developers use the [SDK](../Sdk/README.md), LocaleSelection.Auto, or Explicit(Languages.X). Preferences store the full tag, never a list index. Auto does not write OS settings.

Negotiation tries preferences in order, preserving script/region and distinguishing zh-Hans from zh-Hant. Retired explicit selections retain the requested selection and resolve the source locale with a reason. Malformed preferences/native errors fail; resetting a preference is a separate action.
