using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RTLTMPro {
    internal static class Char32Utils {

        internal static bool IsUnicode16Char(int ch) {
            return ch < 0xFFFF;
        }

        // Wrappers for TextUtil methods
        internal static bool IsRTLCharacter(int ch) {
            return TextUtils.IsRTLCharacter(ch);
        }

        internal static bool IsEnglishLetter(int ch) {
            return TextUtils.IsEnglishLetter(ch);
        }

        internal static bool IsNumber(int ch, bool preserveNumbers, bool farsi) {
            return TextUtils.IsNumber(ch, preserveNumbers, farsi);
        }

        // Wrappers for System.Char (char) methods
        internal static bool IsSymbol(int ch) {
            return char.IsSymbol(char.ConvertFromUtf32(ch), 0);
        }

        internal static bool IsLetter(int ch) {
            return char.IsLetter(char.ConvertFromUtf32(ch), 0);
        }

        internal static bool IsPunctuation(int ch) {
            return char.IsPunctuation(char.ConvertFromUtf32(ch), 0);
        }

        internal static bool IsWhiteSpace(int ch) {
            return char.IsWhiteSpace(char.ConvertFromUtf32(ch), 0);
        }

        
    }
}