# Third-Party Notices

Maintainers derive the integer cardinal provider from Unicode CLDR 49 supplemental data. All cardinal source rules are preserved in Documentation~/cldr49-cardinals.json. Upstream: https://github.com/unicode-org/cldr-json/tree/49.0.0/cldr-json/cldr-core/supplemental.

Unicode data/software use Unicode License v3; the complete license is in Documentation~/UNICODE-LICENSE.txt.

Unity dependencies retain their package licenses. Noto fonts used for local acceptance retain OFL notices and are not distributed in this package.

## HarfBuzz

OpenType shaping uses HarfBuzz 14.2.1 through its C API. Native libraries are mirrored from the pinned CodeOneLabs/OneText revision recorded, with hashes, in `Runtime/ThirdParty/HarfBuzz/provenance.json`. HarfBuzz and HarfBuzzSharp licenses are retained in that directory. This package uses the official TMP package and its public font/character APIs; it does not replace uGUI.

## ThaiTextCare

`Runtime/ThirdParty/ThaiText` and `Editor/ThaiDictionary.txt` include the MIT-licensed tokenizer data/runtime from [phanphantz/ThaiTextCare-for-Unity](https://github.com/phanphantz/ThaiTextCare-for-Unity), commit `665cd820a39976b964af238cc1e6a780fc10c88a`. The original notice is in `Runtime/ThirdParty/ThaiText-LICENSE.txt`. Maintainers retain that notice with the dictionary source. Developers run Apply after changing enabled catalog languages: it copies the dictionary to `Assets/RiseOn/Localization/Resources/thai-dictionary.txt` only for Thai catalogs and removes that generated resource otherwise; the runtime tokenizer reads the generated resource.

## RichTextKit bidi

Runtime/ThirdParty/RichTextKit includes the Apache-2.0 UAX #9 bidi implementation from [Topten.RichTextKit](https://github.com/toptensoftware/RichTextKit), with the upstream license in Runtime/ThirdParty/RichTextKit/LICENSE.txt. Unicode 17.0.0 directionality and bracket data is generated from the Unicode UCD under the Unicode License.
