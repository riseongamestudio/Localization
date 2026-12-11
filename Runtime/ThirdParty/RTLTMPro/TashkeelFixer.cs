using System.Collections.Generic;
// ReSharper disable IdentifierTypo

namespace RTLTMPro
{
    internal static class TashkeelFixer
    {
        private static readonly List<TashkeelLocation> tashkeelLocations = new List<TashkeelLocation>(100);

        private static readonly HashSet<char> tashkeelCharactersSet = new HashSet<char>() {
            (char)TashkeelCharacters.Fathan,
            (char)TashkeelCharacters.Dammatan,
            (char)TashkeelCharacters.Kasratan,
            (char)TashkeelCharacters.Fatha,
            (char)TashkeelCharacters.Damma,
            (char)TashkeelCharacters.Kasra,
            (char)TashkeelCharacters.Shadda,
            (char)TashkeelCharacters.Sukun,
            (char)TashkeelCharacters.MaddahAbove,
            (char)TashkeelCharacters.SuperscriptAlef,
            (char)TashkeelCharacters.ShaddaWithDammatanIsolatedForm,
            (char)TashkeelCharacters.ShaddaWithKasratanIsolatedForm,
            (char)TashkeelCharacters.ShaddaWithFathaIsolatedForm,
            (char)TashkeelCharacters.ShaddaWithDammaIsolatedForm,
            (char)TashkeelCharacters.ShaddaWithKasraIsolatedForm,
            (char)TashkeelCharacters.ShaddaWithSuperscriptAlefIsolatedForm
        };

        // This is the complete substitution table from the upstream shaper.  The
        // table is retained as an oracle for regression tests, but is deliberately
        // not applied: TMP must receive the original combining sequence so GPOS
        // keeps every mark attached to its base.
        internal static readonly IReadOnlyDictionary<char, char> ShaddaCombinationMap = new Dictionary<char, char>()
        {
            [(char)TashkeelCharacters.Dammatan] = (char)TashkeelCharacters.ShaddaWithDammatanIsolatedForm,
            [(char)TashkeelCharacters.Kasratan] = (char)TashkeelCharacters.ShaddaWithKasratanIsolatedForm,
            [(char)TashkeelCharacters.Fatha] = (char)TashkeelCharacters.ShaddaWithFathaIsolatedForm,
            [(char)TashkeelCharacters.Damma] = (char)TashkeelCharacters.ShaddaWithDammaIsolatedForm,
            [(char)TashkeelCharacters.Kasra] = (char)TashkeelCharacters.ShaddaWithKasraIsolatedForm,
            [(char)TashkeelCharacters.SuperscriptAlef] = (char)TashkeelCharacters.ShaddaWithSuperscriptAlefIsolatedForm,
        };


        /// <summary>
        ///     Removes tashkeel from text.
        /// </summary>
        internal static void RemoveTashkeel(FastStringBuilder input)
        {
            tashkeelLocations.Clear();
            int j = 0; // write index
            for (int i = 0; i < input.Length; i++)
            {
                int curChar = input.Get(i);
                if (Char32Utils.IsUnicode16Char(curChar) && tashkeelCharactersSet.Contains((char)curChar))
                {
                    tashkeelLocations.Add(new TashkeelLocation((TashkeelCharacters)curChar, i));
                }
                else
                {
                    input.Set(j, curChar);
                    j++;
                }
            }
            input.Length = j;
        }

        /// <summary>
        ///     Restores removed tashkeel.
        /// </summary>
        internal static void RestoreTashkeel(FastStringBuilder letters)
        {
            foreach (TashkeelLocation location in tashkeelLocations)
            {
                letters.Insert(location.Position, location.Tashkeel);
            }
        }

    }
}