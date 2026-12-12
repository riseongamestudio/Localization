// Generated from CLDR 49 cardinal rules by tools/generate-cldr.py. Do not edit.
using System;

namespace RiseOn.Localization {
    internal static class CldrRules {
        internal static int Rule(string tag) {
            var full = LocalePolicy.Normalize(tag);
            if (full == "pt-PT") return 8;
            return full.Split('-')[0] switch {
                "af" or "an" or "asa" or "ast" or "az" or "bal" or "bem" or "bez" or "bg" or "brx" or "ce" or "cgg" or "chr" or "ckb" or "da" or "de" or "dv" or "ee" or "el" or "en" or "eo" or "et" or "eu" or "fi" or "fo" or "fur" or "fy" or "gsw" or "ha" or "haw" or "hu" or "ia" or "ie" or "io" or "jgo" or "jmc" or "ka" or "kaj" or "kcg" or "kk" or "kkj" or "kl" or "ks" or "ksb" or "ku" or "ky" or "lb" or "lg" or "lij" or "mas" or "mgo" or "ml" or "mn" or "mr" or "nah" or "nb" or "nd" or "ne" or "nl" or "nn" or "nnh" or "no" or "nr" or "ny" or "nyn" or "om" or "or" or "os" or "pap" or "ps" or "rm" or "rof" or "rwk" or "saq" or "sc" or "sd" or "sdh" or "seh" or "sn" or "so" or "sq" or "ss" or "ssy" or "st" or "sv" or "sw" or "syr" or "ta" or "te" or "teo" or "tig" or "tk" or "tn" or "tr" or "ts" or "ug" or "ur" or "uz" or "ve" or "vo" or "vun" or "wae" or "xh" or "xog" or "yi" => 0,
                "ak" or "bho" or "csw" or "guw" or "ln" or "mg" or "nso" or "pa" or "ti" or "wa" or "am" or "as" or "bn" or "doi" or "fa" or "gu" or "hi" or "kn" or "kok" or "kok-Latn" or "pcm" or "tg" or "vi" or "zu" or "ff" or "hy" or "kab" or "si" => 1,
                "ar" or "ars" => 2,
                "be" or "ru" or "uk" => 3,
                "blo" or "cv" or "ksh" or "lag" => 4,
                "bm" or "bo" or "dz" or "hnj" or "id" or "ig" or "ii" or "ja" or "jbo" or "jv" or "jw" or "kde" or "kea" or "km" or "ko" or "lkt" or "lo" or "ms" or "my" or "nqo" or "osa" or "sah" or "ses" or "sg" or "su" or "th" or "to" or "tpi" or "und" or "wo" or "yo" or "yue" or "zh" => 5,
                "br" => 6,
                "bs" or "hr" or "sh" or "sr" => 7,
                "ca" or "es" or "gl" or "it" or "lld" or "scn" or "vec" => 8,
                "ceb" or "fil" or "tl" => 9,
                "cs" or "sk" => 10,
                "cy" => 11,
                "dsb" or "hsb" or "sl" => 12,
                "fr" or "pt" => 13,
                "ga" => 14,
                "gd" => 15,
                "gv" => 16,
                "he" or "iu" or "naq" or "sat" or "se" or "sma" or "smi" or "smj" or "smn" or "sms" => 17,
                "is" or "mk" => 18,
                "kw" => 19,
                "lt" => 20,
                "lv" or "prg" => 21,
                "mo" or "ro" => 22,
                "mt" => 23,
                "pl" => 24,
                "sgs" => 25,
                "shi" => 26,
                "tzm" => 27,
                _ => throw new NotSupportedException("Unsupported CLDR 49 cardinal rule: " + tag + ". Add its CLDR rule before declaring this language." )
            };
        }
        internal static string[] Categories(int rule) => rule switch {
            0 => new[] { "one", "other" },
            1 => new[] { "one", "other" },
            2 => new[] { "zero", "one", "two", "few", "many", "other" },
            3 => new[] { "one", "few", "many", "other" },
            4 => new[] { "zero", "one", "other" },
            5 => new[] { "other" },
            6 => new[] { "one", "two", "few", "many", "other" },
            7 => new[] { "one", "few", "other" },
            8 => new[] { "one", "many", "other" },
            9 => new[] { "one", "other" },
            10 => new[] { "one", "few", "many", "other" },
            11 => new[] { "zero", "one", "two", "few", "many", "other" },
            12 => new[] { "one", "two", "few", "other" },
            13 => new[] { "one", "many", "other" },
            14 => new[] { "one", "two", "few", "many", "other" },
            15 => new[] { "one", "two", "few", "other" },
            16 => new[] { "one", "two", "few", "many", "other" },
            17 => new[] { "one", "two", "other" },
            18 => new[] { "one", "other" },
            19 => new[] { "zero", "one", "two", "few", "many", "other" },
            20 => new[] { "one", "few", "many", "other" },
            21 => new[] { "zero", "one", "other" },
            22 => new[] { "one", "few", "other" },
            23 => new[] { "one", "two", "few", "many", "other" },
            24 => new[] { "one", "few", "many", "other" },
            25 => new[] { "one", "two", "few", "many", "other" },
            26 => new[] { "one", "few", "other" },
            27 => new[] { "one", "other" },
            _ => throw new ArgumentOutOfRangeException(nameof(rule))
        };
        internal static string Category(int rule, decimal n) => rule switch {
            0 => ((n == 1)) ? "one" : "other",
            1 => (((n >= 0 && n <= 1))) ? "one" : "other",
            2 => ((n == 0)) ? "zero" : ((n == 1)) ? "one" : ((n == 2)) ? "two" : ((((n % 100) >= 3 && (n % 100) <= 10))) ? "few" : ((((n % 100) >= 11 && (n % 100) <= 99))) ? "many" : "other",
            3 => (((n % 10) == 1) && (!((n % 100) == 11))) ? "one" : ((((n % 10) >= 2 && (n % 10) <= 4)) && (!(((n % 100) >= 12 && (n % 100) <= 14)))) ? "few" : (((n % 10) == 0)) || ((((n % 10) >= 5 && (n % 10) <= 9))) || ((((n % 100) >= 11 && (n % 100) <= 14))) ? "many" : "other",
            4 => ((n == 0)) ? "zero" : ((n == 1)) ? "one" : "other",
            5 => "other",
            6 => (((n % 10) == 1) && (!((n % 100) == 11 || (n % 100) == 71 || (n % 100) == 91))) ? "one" : (((n % 10) == 2) && (!((n % 100) == 12 || (n % 100) == 72 || (n % 100) == 92))) ? "two" : ((((n % 10) >= 3 && (n % 10) <= 4) || (n % 10) == 9) && (!(((n % 100) >= 10 && (n % 100) <= 19) || ((n % 100) >= 70 && (n % 100) <= 79) || ((n % 100) >= 90 && (n % 100) <= 99)))) ? "few" : ((!(n == 0)) && ((n % 1000000) == 0)) ? "many" : "other",
            7 => (((n % 10) == 1) && (!((n % 100) == 11))) ? "one" : ((((n % 10) >= 2 && (n % 10) <= 4)) && (!(((n % 100) >= 12 && (n % 100) <= 14)))) ? "few" : "other",
            8 => ((n == 1)) ? "one" : ((!(n == 0)) && ((n % 1000000) == 0)) ? "many" : "other",
            9 => ((n == 1 || n == 2 || n == 3)) || ((!((n % 10) == 4 || (n % 10) == 6 || (n % 10) == 9))) ? "one" : "other",
            10 => ((n == 1)) ? "one" : (((n >= 2 && n <= 4))) ? "few" : "other",
            11 => ((n == 0)) ? "zero" : ((n == 1)) ? "one" : ((n == 2)) ? "two" : ((n == 3)) ? "few" : ((n == 6)) ? "many" : "other",
            12 => (((n % 100) == 1)) ? "one" : (((n % 100) == 2)) ? "two" : ((((n % 100) >= 3 && (n % 100) <= 4))) ? "few" : "other",
            13 => (((n >= 0 && n <= 1))) ? "one" : ((!(n == 0)) && ((n % 1000000) == 0)) ? "many" : "other",
            14 => ((n == 1)) ? "one" : ((n == 2)) ? "two" : (((n >= 3 && n <= 6))) ? "few" : (((n >= 7 && n <= 10))) ? "many" : "other",
            15 => ((n == 1 || n == 11)) ? "one" : ((n == 2 || n == 12)) ? "two" : (((n >= 3 && n <= 10) || (n >= 13 && n <= 19))) ? "few" : "other",
            16 => (((n % 10) == 1)) ? "one" : (((n % 10) == 2)) ? "two" : (((n % 100) == 0 || (n % 100) == 20 || (n % 100) == 40 || (n % 100) == 60 || (n % 100) == 80)) ? "few" : "other",
            17 => ((n == 1)) ? "one" : ((n == 2)) ? "two" : "other",
            18 => (((n % 10) == 1) && (!((n % 100) == 11))) ? "one" : "other",
            19 => ((n == 0)) ? "zero" : ((n == 1)) ? "one" : (((n % 100) == 2 || (n % 100) == 22 || (n % 100) == 42 || (n % 100) == 62 || (n % 100) == 82)) || (((n % 1000) == 0) && (((n % 100000) >= 1000 && (n % 100000) <= 20000) || (n % 100000) == 40000 || (n % 100000) == 60000 || (n % 100000) == 80000)) || ((!(n == 0)) && ((n % 1000000) == 100000)) ? "two" : (((n % 100) == 3 || (n % 100) == 23 || (n % 100) == 43 || (n % 100) == 63 || (n % 100) == 83)) ? "few" : ((!(n == 1)) && ((n % 100) == 1 || (n % 100) == 21 || (n % 100) == 41 || (n % 100) == 61 || (n % 100) == 81)) ? "many" : "other",
            20 => (((n % 10) == 1) && (!(((n % 100) >= 11 && (n % 100) <= 19)))) ? "one" : ((((n % 10) >= 2 && (n % 10) <= 9)) && (!(((n % 100) >= 11 && (n % 100) <= 19)))) ? "few" : "other",
            21 => (((n % 10) == 0)) || ((((n % 100) >= 11 && (n % 100) <= 19))) ? "zero" : (((n % 10) == 1) && (!((n % 100) == 11))) || (((n % 10) == 1)) ? "one" : "other",
            22 => ((n == 1)) ? "one" : ((n == 0)) || ((!(n == 1)) && (((n % 100) >= 1 && (n % 100) <= 19))) ? "few" : "other",
            23 => ((n == 1)) ? "one" : ((n == 2)) ? "two" : ((n == 0)) || ((((n % 100) >= 3 && (n % 100) <= 10))) ? "few" : ((((n % 100) >= 11 && (n % 100) <= 19))) ? "many" : "other",
            24 => ((n == 1)) ? "one" : ((((n % 10) >= 2 && (n % 10) <= 4)) && (!(((n % 100) >= 12 && (n % 100) <= 14)))) ? "few" : ((!(n == 1)) && (((n % 10) >= 0 && (n % 10) <= 1))) || ((((n % 10) >= 5 && (n % 10) <= 9))) || ((((n % 100) >= 12 && (n % 100) <= 14))) ? "many" : "other",
            25 => (((n % 10) == 1) && (!((n % 100) == 11))) ? "one" : ((n == 2)) ? "two" : ((!(n == 2)) && (((n % 10) >= 2 && (n % 10) <= 9)) && (!(((n % 100) >= 11 && (n % 100) <= 19)))) ? "few" : "other",
            26 => ((n == 0)) || ((n == 1)) ? "one" : (((n >= 2 && n <= 10))) ? "few" : "other",
            27 => (((n >= 0 && n <= 1))) || (((n >= 11 && n <= 99))) ? "one" : "other",
            _ => throw new ArgumentOutOfRangeException(nameof(rule))
        };
    }
}