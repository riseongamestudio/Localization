using System.Collections.Generic;
// ReSharper disable IdentifierTypo

namespace RTLTMPro
{
    internal static class TashkeelFixer
    {
        private static readonly List<TashkeelLocation> tashkeelLocations = new List<TashkeelLocation>(100);

        private static readonly string shaddaDammatan = new string(
            new[] { (char)TashkeelCharacters.Shadda, (char)TashkeelCharacters.Dammatan });

        private static readonly string shaddaKasratan = new string(
            new[] { (char)TashkeelCharacters.Shadda, (char)TashkeelCharacters.Kasratan });

        private static readonly string shaddaSuperscriptAlef = new string(
            new[] { (char)TashkeelCharacters.Shadda, (char)TashkeelCharacters.SuperscriptAlef });

        private static readonly string shaddaFatha = new string(
            new[] { (char)TashkeelCharacters.Shadda, (char)TashkeelCharacters.Fatha });

        private static readonly string shaddaDamma = new string(
            new[] { (char)TashkeelCharacters.Shadda, (char)TashkeelCharacters.Damma });

        private static readonly string shaddaKasra = new string(
            new[] { (char)TashkeelCharacters.Shadda, (char)TashkeelCharacters.Kasra });

        private static readonly string shaddaWithFathaIsolatedForm =
            ((char)TashkeelCharacters.ShaddaWithFathaIsolatedForm).ToString();

        private static readonly string shaddaWithDammaIsolatedForm =
            ((char)TashkeelCharacters.ShaddaWithDammaIsolatedForm).ToString();

        private static readonly string shaddaWithKasraIsolatedForm =
            ((char)TashkeelCharacters.ShaddaWithKasraIsolatedForm).ToString();

        private static readonly string shaddaWithDammatanIsolatedForm =
            ((char)TashkeelCharacters.ShaddaWithDammatanIsolatedForm).ToString();

        private static readonly string shaddaWithKasratanIsolatedForm =
            ((char)TashkeelCharacters.ShaddaWithKasratanIsolatedForm).ToString();

        private static readonly string shaddaWithSuperscriptAlefIsolatedForm =
            ((char)TashkeelCharacters.ShaddaWithSuperscriptAlefIsolatedForm).ToString();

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

        private static readonly Dictionary<char, char> shaddaCombinationMap = new Dictionary<char, char>()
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

        /// <summary>
        /// Replace Shadda + Another Tashkeel with combined form 
        /// </summary>
        internal static void FixShaddaCombinations(FastStringBuilder input)
        {
            /*
             * Fix of https://github.com/mnarimani/RTLTMPro/issues/13
             */
            int j = 0; // write index
            int i = 0; // read index
            while (i < input.Length)
            {
                int curChar = input.Get(i);
                int nextChar = i < input.Length - 1 ? input.Get(i + 1) : (char)0;
                if ((TashkeelCharacters)curChar is TashkeelCharacters.Shadda
                    && shaddaCombinationMap.ContainsKey((char)nextChar))
                {
                    input.Set(j, shaddaCombinationMap[(char)nextChar]);
                    j++;
                    i += 2;
                }
                else
                {
                    input.Set(j, curChar);
                    j++;
                    i++;
                }
            }
            input.Length = j;
        }
    }
}