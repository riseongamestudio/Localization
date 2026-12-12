# Smart strings and CLDR

Content authors read the [quick start](../../README.md#quick-start). The grammar is Unity Smart, not ICU. The provider uses CustomPluralRuleProvider, pinned integer cardinal CLDR 49 rules, and the full culture tag. Unsupported rules fail explicitly.

Rules cover en/de/nl/sv/da/no/fi, vi/hi, fr/pt/pt-PT/es/it, ru/pl/ar/he/tr, and only-other ja/ko/zh/th/id/ms. Plural rules do not certify rendering. Decimal, ordinal, and range plurals are not supported.

Branches follow the locale's CLDR categories. Automatic translation maps categories and validates the Unity parser. IAP prices remain strings and are not parsed again. Format display numbers and dates with LocalizationSdk.FormatNumber and FormatDate.

Maintainers regenerate integer rules with `python tools/generate-cldr.py`. Runtime code uses generated C# only. The full CLDR 49 cardinal section is retained in `Documentation~/cldr49-cardinals.json`; the Editor oracle checks its category lists and integer samples for every locale. Number/date formats use the platform CultureInfo data on demand; a missing platform culture produces its explicit error and never changes the plural rule to English.
