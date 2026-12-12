# Smart strings and CLDR

Content authors read the [quick start](../../README.md#quick-start). The grammar is Unity Smart, not ICU. The provider uses CustomPluralRuleProvider, pinned integer cardinal CLDR 49 rules, and the full culture tag. Unsupported rules fail explicitly.

Rules cover en/de/nl/sv/da/no/fi, vi/hi, fr/pt/pt-PT/es/it, ru/pl/ar/he/tr, and only-other ja/ko/zh/th/id/ms. Plural rules do not certify rendering. Decimal, ordinal, and range plurals are not supported.

Branches follow the locale's CLDR categories. Automatic translation maps categories and validates the Unity parser. IAP prices remain strings and are not parsed again. Format display numbers and dates with LocalizationSdk.FormatNumber and FormatDate.
