using System;
using System.Collections.Generic;

namespace RTLTMPro
{
    internal static class GlyphFixer
    {
        private static readonly Dictionary<char, char> englishToFarsiNumberMap = new Dictionary<char, char>()
        {
            [(char)EnglishNumbers.Zero] = (char)FarsiNumbers.Zero,
            [(char)EnglishNumbers.One] = (char)FarsiNumbers.One,
            [(char)EnglishNumbers.Two] = (char)FarsiNumbers.Two,
            [(char)EnglishNumbers.Three] = (char)FarsiNumbers.Three,
            [(char)EnglishNumbers.Four] = (char)FarsiNumbers.Four,
            [(char)EnglishNumbers.Five] = (char)FarsiNumbers.Five,
            [(char)EnglishNumbers.Six] = (char)FarsiNumbers.Six,
            [(char)EnglishNumbers.Seven] = (char)FarsiNumbers.Seven,
            [(char)EnglishNumbers.Eight] = (char)FarsiNumbers.Eight,
            [(char)EnglishNumbers.Nine] = (char)FarsiNumbers.Nine,
        };

        private static readonly Dictionary<char, char> englishToHinduNumberMap = new Dictionary<char, char>()
        {
            [(char)EnglishNumbers.Zero] = (char)HinduNumbers.Zero,
            [(char)EnglishNumbers.One] = (char)HinduNumbers.One,
            [(char)EnglishNumbers.Two] = (char)HinduNumbers.Two,
            [(char)EnglishNumbers.Three] = (char)HinduNumbers.Three,
            [(char)EnglishNumbers.Four] = (char)HinduNumbers.Four,
            [(char)EnglishNumbers.Five] = (char)HinduNumbers.Five,
            [(char)EnglishNumbers.Six] = (char)HinduNumbers.Six,
            [(char)EnglishNumbers.Seven] = (char)HinduNumbers.Seven,
            [(char)EnglishNumbers.Eight] = (char)HinduNumbers.Eight,
            [(char)EnglishNumbers.Nine] = (char)HinduNumbers.Nine,
        };


        /// <summary>
        ///     Fixes the shape of letters based on their position.
        /// </summary>
        /// <param name="input"></param>
        /// <param name="output"></param>
        /// <param name="preserveNumbers"></param>
        /// <param name="farsi"></param>
        /// <returns></returns>
        internal static void Fix(FastStringBuilder input, FastStringBuilder output, bool preserveNumbers, bool farsi, bool fixTextTags)
        {
            FixYah(input, farsi);

            output.SetValue(input);

            for (int i = 0; i < input.Length; i++)
            {
                int iChar = input.Get(i);

                // For special Lam Letter connections.
                if ((ArabicGeneralLetters)iChar is ArabicGeneralLetters.Lam && i < input.Length - 1 && HandleSpecialLam(input, output, i))
                {
                    if (i > 0) {
                        char converted = (char)output.Get(i);
                        int previousIndexLetter = input.Get(i - 1);

                        if (CanCharacterBeConnectedToNext(previousIndexLetter))
                        {
                            output.Set(i, (char)(converted + 1));
                        }
                    }
                    // Skip over the 0xFFFF character HandleSpecialLam injects.
                    i++;
                }  else if (TextUtils.IsGlyphFixedArabicCharacter((char)iChar))
                {
                    char converted = GlyphTable.Convert((char)iChar);

                    if (IsMiddleLetter(input, i))
                    {
                        output.Set(i, (char)(converted + 3));
                    }
                    else if (IsFinishingLetter(input, i))
                    {
                        output.Set(i, (char)(converted + 1));
                    }
                    else if (IsLeadingLetter(input, i))
                    {
                        output.Set(i, (char)(converted + 2));
                    }
                    else
                    {
                        output.Set(i, (char)converted);
                    }
                }
            }

            if (!preserveNumbers)
            {
                if (fixTextTags)
                {
                    FixNumbersOutsideOfTags(output, farsi);
                } else
                {
                    FixNumbers(output, farsi);
                }
            }
        }

        /// <summary>
        ///     Removes tashkeel. Converts general RTL letters to isolated form. Also fixes Farsi and Arabic ی letter.
        /// </summary>
        /// <param name="text">Input to prepare</param>
        /// <param name="farsi"></param>
        /// <returns>Prepared input in char array</returns>
        internal static void FixYah(FastStringBuilder text, bool farsi)
        {
            for (int i = 0; i < text.Length; i++)
            {
                if (farsi && (ArabicGeneralLetters)text.Get(i) is ArabicGeneralLetters.Yeh)
                {
                    text.Set(i, (char)ArabicGeneralLetters.FarsiYeh);
                } else if (farsi is false && (ArabicGeneralLetters)text.Get(i) is ArabicGeneralLetters.FarsiYeh)
                {
                    text.Set(i, (char)ArabicGeneralLetters.Yeh);
                }
            }
        }

        /// <summary>
        ///     Handles the special Lam-Alef connection in the text.
        ///     0x0625 0xFEF9
        ///     0x0627 0xFEFB
        ///     0x0623 0xFEF7
        ///     0x0622 0xFEF5
        /// </summary>
        /// <param name="input"></param>
        /// <param name="output"></param>
        /// <param name="i">Index of Lam letter</param>
        /// <returns><see langword="true" /> if special connection has been made.</returns>
        private static bool HandleSpecialLam(FastStringBuilder input, FastStringBuilder output, int i)
        {
            bool isFixed;
            switch (input.Get(i + 1))
            {
                case (char)ArabicGeneralLetters.AlefHamzaBelow:
                    output.Set(i, (char)0xFEF9);
                    isFixed = true;
                    break;
                case (char)ArabicGeneralLetters.Alef:
                    output.Set(i, (char)0xFEFB);
                    isFixed = true;
                    break;
                case (char)ArabicGeneralLetters.AlefHamzaAbove:
                    output.Set(i, (char)0xFEF7);
                    isFixed = true;
                    break;
                case (char)ArabicGeneralLetters.AlefMaddaAbove:
                    output.Set(i, (char)0xFEF5);
                    isFixed = true;
                    break;
                default:
                    isFixed = false;
                    break;
            }

            if (isFixed)
            {
                output.Set(i + 1, (char)0xFFFF);
            }

            return isFixed;
        }

        /// <summary>
        ///     Converts English numbers to Persian or Arabic numbers.
        /// </summary>
        /// <param name="text"></param>
        /// <param name="farsi"></param>
        /// <returns>Converted number</returns>
        internal static void FixNumbers(FastStringBuilder text, bool farsi)
        {
            text.Replace((char)EnglishNumbers.Zero, farsi ? (char)FarsiNumbers.Zero : (char)HinduNumbers.Zero);
            text.Replace((char)EnglishNumbers.One, farsi ? (char)FarsiNumbers.One : (char)HinduNumbers.One);
            text.Replace((char)EnglishNumbers.Two, farsi ? (char)FarsiNumbers.Two : (char)HinduNumbers.Two);
            text.Replace((char)EnglishNumbers.Three, farsi ? (char)FarsiNumbers.Three : (char)HinduNumbers.Three);
            text.Replace((char)EnglishNumbers.Four, farsi ? (char)FarsiNumbers.Four : (char)HinduNumbers.Four);
            text.Replace((char)EnglishNumbers.Five, farsi ? (char)FarsiNumbers.Five : (char)HinduNumbers.Five);
            text.Replace((char)EnglishNumbers.Six, farsi ? (char)FarsiNumbers.Six : (char)HinduNumbers.Six);
            text.Replace((char)EnglishNumbers.Seven, farsi ? (char)FarsiNumbers.Seven : (char)HinduNumbers.Seven);
            text.Replace((char)EnglishNumbers.Eight, farsi ? (char)FarsiNumbers.Eight : (char)HinduNumbers.Eight);
            text.Replace((char)EnglishNumbers.Nine, farsi ? (char)FarsiNumbers.Nine : (char)HinduNumbers.Nine);
        }

        /// <summary>
        ///     Converts English numbers that are outside tags to Persian or Arabic numbers.
        /// </summary>
        /// <param name="text"></param>
        /// <param name="farsi"></param>
        /// <returns>Text with converted numbers</returns>
        internal static void FixNumbersOutsideOfTags(FastStringBuilder text, bool farsi)
        {
            var englishDigits = new HashSet<char>(englishToFarsiNumberMap.Keys);
            for (int i = 0; i < text.Length; i++)
            {
                var iChar = text.Get(i);
                // skip valid tags
                if (iChar == '<')
                {
                    bool sawValidTag = false;
                    for (int j = i + 1; j < text.Length; j++)
                    {
                        int jChar = text.Get(j);
                        if ((j == i + 1 && jChar == ' ') || jChar == '<')
                        {
                            break;
                        } else if (jChar == '>')
                        {
                            i = j;
                            sawValidTag = true;
                            break;
                        }
                    }

                    if (sawValidTag) continue;
                }

                if (englishDigits.Contains((char)iChar))
                {
                    text.Set(i, farsi ? englishToFarsiNumberMap[(char)iChar] : englishToHinduNumberMap[(char)iChar]);
                }
            }
        }

        /// <summary>
        ///     Is the letter at provided index a leading letter?
        /// </summary>
        /// <returns><see langword="true" /> if the letter is a leading letter</returns>
        private static bool IsLeadingLetter(FastStringBuilder letters, int index)
        {
            if (index == letters.Length - 1)
                return false;

            int currentIndexLetter = letters.Get(index);
            int previousIndexLetter = index is not 0 ? letters.Get(index - 1) : default;
            int nextIndexLetter = letters.Get(index + 1);

            return (index is 0 ||
                   !CanCharacterBeConnectedToNext(previousIndexLetter) || 
                   !CanCharacterBeConnectedToPrevious(currentIndexLetter)) &&
                   CanCharacterBeConnectedToNext(currentIndexLetter) &&
                   CanCharacterBeConnectedToPrevious(nextIndexLetter);
        }

        /// <summary>
        ///     Is the letter at provided index a finishing letter?
        /// </summary>
        /// <returns><see langword="true" /> if the letter is a finishing letter</returns>
        private static bool IsFinishingLetter(FastStringBuilder letters, int index)
        {
            if (index is 0)
                return false;

            int currentIndexLetter = letters.Get(index);
            int previousIndexLetter = letters.Get(index - 1);
            int nextIndexLetter = index < letters.Length - 1 ? letters.Get(index + 1) : default;

            return
                CanCharacterBeConnectedToNext(previousIndexLetter) &&
                CanCharacterBeConnectedToPrevious(currentIndexLetter) &&
                (index == letters.Length - 1 ||
                !CanCharacterBeConnectedToPrevious(nextIndexLetter) ||
                !CanCharacterBeConnectedToNext(currentIndexLetter)
                );
        }

        /// <summary>
        ///     Is the letter at provided index a middle letter?
        /// </summary>
        /// <returns><see langword="true" /> if the letter is a middle letter</returns>
        private static bool IsMiddleLetter(FastStringBuilder letters, int index)
        {
            if (index is 0 || index == letters.Length - 1)
                return false;

            int currentIndexLetter = letters.Get(index);
            int previousIndexLetter = letters.Get(index - 1);
            int nextIndexLetter = letters.Get(index + 1);

            return 
                CanCharacterBeConnectedToNext(previousIndexLetter) && 
                CanCharacterBeConnectedToPrevious(currentIndexLetter) &&
                CanCharacterBeConnectedToNext(currentIndexLetter) &&
                CanCharacterBeConnectedToPrevious(nextIndexLetter);
        }

        private static bool CanCharacterBeConnectedToNext(int character)
        {
            return 
                (ArabicGeneralLetters)character is not ArabicGeneralLetters.Hamza &&
                (ArabicGeneralLetters)character is not ArabicGeneralLetters.AlefMaddaAbove &&
                (ArabicGeneralLetters)character is not ArabicGeneralLetters.AlefHamzaAbove &&
                (ArabicGeneralLetters)character is not ArabicGeneralLetters.AlefHamzaBelow &&
                (ArabicGeneralLetters)character is not ArabicGeneralLetters.WawHamzaAbove &&
                (ArabicGeneralLetters)character is not ArabicGeneralLetters.Alef &&
                (ArabicGeneralLetters)character is not ArabicGeneralLetters.Dal &&
                (ArabicGeneralLetters)character is not ArabicGeneralLetters.Thal &&
                (ArabicGeneralLetters)character is not ArabicGeneralLetters.Reh &&
                (ArabicGeneralLetters)character is not ArabicGeneralLetters.Zain &&
                (ArabicGeneralLetters)character is not ArabicGeneralLetters.Jeh &&
                (ArabicGeneralLetters)character is not ArabicGeneralLetters.Waw &&
                TextUtils.IsGlyphFixedArabicCharacter((char)character);
        }

        private static bool CanCharacterBeConnectedToPrevious(int character)
        {
            return
                (ArabicGeneralLetters)character is not ArabicGeneralLetters.Hamza &&
                TextUtils.IsGlyphFixedArabicCharacter((char)character);
        }
    }

}