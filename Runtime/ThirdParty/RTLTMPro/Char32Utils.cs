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
            if (!IsUnicode16Char(ch)) return false;
            return TextUtils.IsRTLCharacter((char)ch);
        }

        internal static bool IsEnglishLetter(int ch) {
            if (!IsUnicode16Char(ch)) return false;
            return TextUtils.IsEnglishLetter((char)ch);
        }

        internal static bool IsNumber(int ch, bool preserveNumbers, bool farsi) {
            if (!IsUnicode16Char(ch)) return false;
            return TextUtils.IsNumber((char)ch, preserveNumbers, farsi);
        }

        // Wrappers for System.Char (char) methods
        internal static bool IsSymbol(int ch) {
            if (!IsUnicode16Char(ch)) return false;
            return char.IsSymbol((char)ch);
        }

        internal static bool IsLetter(int ch) {
            if (!IsUnicode16Char(ch)) return false;
            return char.IsLetter((char)ch);
        }

        internal static bool IsPunctuation(int ch) {
            if (!IsUnicode16Char(ch)) return false;
            return char.IsPunctuation((char)ch);
        }

        internal static bool IsWhiteSpace(int ch) {
            if (!IsUnicode16Char(ch)) return false;
            return char.IsWhiteSpace((char)ch);
        }

        
    }
}