// ReSharper disable IdentifierTypo
// ReSharper disable CommentTypo

namespace RTLTMPro
{
    internal static class RTLSupport
    {
        internal const int DefaultBufferSize = 2048;

        private static FastStringBuilder inputBuilder;
        private static FastStringBuilder glyphFixerOutput;

        static RTLSupport()
        {
            inputBuilder = new FastStringBuilder(DefaultBufferSize);
            glyphFixerOutput = new FastStringBuilder(DefaultBufferSize);
        }

        /// <summary>
        ///     Fixes the provided string
        /// </summary>
        /// <param name="input">Text to fix</param>
        /// <param name="output">Fixed text</param>
        /// <param name="fixTextTags"></param>
        /// <param name="preserveNumbers"></param>
        /// <param name="farsi"></param>
        /// <returns>Fixed text</returns>
        internal static void FixRTL(
            string input,
            FastStringBuilder output,
            bool farsi = true,
            bool fixTextTags = true,
            bool preserveNumbers = false)
        {
            inputBuilder.SetValue(input);
            // Restore every mark ligature before removing tashkeel.  These
            // presentation-form letters are not combining marks, so leaving
            // them in the input would make TMP allocate a separate pen slot.
            // The reverse table is the single source of truth for all forms
            // the shaper can otherwise emit.
            ExpandShaddaCombinations(inputBuilder);
            TashkeelFixer.RemoveTashkeel(inputBuilder);
            // The shape of the letters in shapeFixedLetters is fixed according to their position in word. But the flow of the text is not fixed.
            GlyphFixer.Fix(inputBuilder, glyphFixerOutput, preserveNumbers, farsi, fixTextTags);
            //Restore tashkeel to their places.
            TashkeelFixer.RestoreTashkeel(glyphFixerOutput);
            
            // Fix flow of the text and put the result in FinalLetters field
            output.Clear();
            for (var index = 0; index < glyphFixerOutput.Length; index++) output.Append(glyphFixerOutput.Get(index));
            output.RemoveAll(0xFFFF);
            inputBuilder.Clear();

            static void ExpandShaddaCombinations(FastStringBuilder input) {
                var expanded = new FastStringBuilder(input.Length + TashkeelFixer.ShaddaCombinationMap.Count);
                for (var index = 0; index < input.Length; index++) {
                    var character = (char)input.Get(index);
                    var mark = '\0';
                    foreach (var pair in TashkeelFixer.ShaddaCombinationMap) {
                        if (pair.Value != character) continue;
                        mark = pair.Key;
                        break;
                    }
                    if (mark is not '\0') { expanded.Append((char)TashkeelCharacters.Shadda); expanded.Append(mark); }
                    else expanded.Append(character);
                }
                input.SetValue(expanded);
            }
        }

    }
}