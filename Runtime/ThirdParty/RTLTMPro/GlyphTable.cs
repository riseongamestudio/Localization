namespace RTLTMPro
{
    internal static class GlyphTable
    {
        // Compile-time mapping keeps shaping deterministic and avoids runtime reflection.
        private static readonly char[] General = { '\u0621','\u0622','\u0623','\u0624','\u0625','\u0626','\u0627','\u0628','\u0629','\u062A','\u062B','\u062C','\u062D','\u062E','\u062F','\u0630','\u0631','\u0632','\u0633','\u0634','\u0635','\u0636','\u0637','\u0638','\u0639','\u063A','\u0641','\u0642','\u0643','\u0644','\u0645','\u0646','\u0647','\u0648','\u0649','\u064A','\u06CC','\u067E','\u0686','\u0698','\u06A9','\u06AF' };
        private static readonly char[] Isolated = { '\uFE80','\uFE81','\uFE83','\uFE85','\uFE87','\uFE89','\uFE8D','\uFE8F','\uFE93','\uFE95','\uFE99','\uFE9D','\uFEA1','\uFEA5','\uFEA9','\uFEAB','\uFEAD','\uFEAF','\uFEB1','\uFEB5','\uFEB9','\uFEBD','\uFEC1','\uFEC5','\uFEC9','\uFECD','\uFED1','\uFED5','\uFED9','\uFEDD','\uFEE1','\uFEE5','\uFEE9','\uFEED','\uFEEF','\uFEF1','\uFBFC','\uFB56','\uFB7A','\uFB8A','\uFB8E','\uFB92' };
        internal static char Convert(char value) { for (var i=0; i<General.Length; i++) if (General[i] == value) return Isolated[i]; return value; }
    }
}