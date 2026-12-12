using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace RiseOn.Localization {
    // A mechanical binding to the standard HarfBuzz C API; shaping policy stays in HarfBuzz.
    internal sealed class HarfBuzz : IDisposable {
#if UNITY_IOS && !UNITY_EDITOR
        private const string Library = "@rpath/libHarfBuzzSharp.framework/libHarfBuzzSharp";
#else
        private const string Library = "libHarfBuzzSharp";
#endif
        private IntPtr font;
        internal uint UnitsPerEm { get; }
        [StructLayout(LayoutKind.Sequential)] private struct Info { internal uint glyph, mask, cluster, first, second; }
        [StructLayout(LayoutKind.Sequential)] private struct Position { internal int xAdvance, yAdvance, xOffset, yOffset; internal uint reserved; }
        internal readonly struct Glyph {
            internal readonly uint id; internal readonly int cluster, pen, advance, x, y;
            internal Glyph(uint id, int cluster, int pen, int advance, int x, int y) { this.id = id; this.cluster = cluster; this.pen = pen; this.advance = advance; this.x = x; this.y = y; }
        }
        internal HarfBuzz(byte[] data) {
            var blob = hb_blob_create(data, (uint)data.Length, 0, IntPtr.Zero, IntPtr.Zero);
            var face = hb_face_create(blob, 0);
            try {
                UnitsPerEm = hb_face_get_upem(face);
                font = hb_font_create(face); hb_ot_font_set_funcs(font); hb_font_set_scale(font, (int)UnitsPerEm, (int)UnitsPerEm);
                if (font == IntPtr.Zero || UnitsPerEm is 0) throw new InvalidOperationException("HarfBuzz could not load the font face.");
            } finally { hb_face_destroy(face); hb_blob_destroy(blob); }
        }
        internal List<Glyph> Shape(string text, bool rightToLeft) {
            var buffer = hb_buffer_create();
            try {
                hb_buffer_add_utf16(buffer, text, text.Length, 0, text.Length);
                hb_buffer_set_direction(buffer, rightToLeft ? 5 : 4);
                hb_buffer_set_cluster_level(buffer, 2);
                hb_buffer_guess_segment_properties(buffer);
                hb_shape(font, buffer, IntPtr.Zero, 0);
                var infos = hb_buffer_get_glyph_infos(buffer, out var count);
                var positions = hb_buffer_get_glyph_positions(buffer, out var positionCount);
                if (count != positionCount) throw new InvalidOperationException("HarfBuzz returned inconsistent glyph arrays.");
                var result = new List<Glyph>((int)count); var pen = 0;
                for (var index = 0; index < count; index++) {
                    var info = Marshal.PtrToStructure<Info>(IntPtr.Add(infos, index * 20));
                    var position = Marshal.PtrToStructure<Position>(IntPtr.Add(positions, index * 20));
                    result.Add(new Glyph(info.glyph, (int)info.cluster, pen, position.xAdvance, position.xOffset, position.yOffset)); pen += position.xAdvance;
                }
                return result;
            } finally { hb_buffer_destroy(buffer); }
        }
        internal const int GlyphBankSize = 63230;
        internal uint GlyphCount => hb_face_get_glyph_count(hb_font_get_face(font));
        internal byte[] GlyphFont(uint first = 1) {
            // HarfBuzz rebuilds the font container. One format-12 cmap exposes glyph IDs
            // through private Unicode values so TMP can populate its atlas via public APIs.
            var face = hb_font_get_face(font); var count = hb_face_get_glyph_count(face);
            var low = Math.Min(count - first, 0xD700u); var high = Math.Min(count - first - low, 0x1FFEu);
            var groups = high > 0 ? 2u : 1u;
            var values = new List<uint> { 0x00000001, 0x0003000A, 12, 0x000C0000, 16 + 12 * groups, 0, groups, 0x100, 0x100 + low - 1, first };
            if (high > 0) values.AddRange(new[] { 0xE000u, 0xE000u + high - 1, first + low });
            var cmap = new byte[values.Count * 4];
            for (var index = 0; index < values.Count; index++) {
                cmap[index * 4] = (byte)(values[index] >> 24); cmap[index * 4 + 1] = (byte)(values[index] >> 16);
                cmap[index * 4 + 2] = (byte)(values[index] >> 8); cmap[index * 4 + 3] = (byte)values[index];
            }
            var builder = hb_face_builder_create();
            try {
                uint tableCount = 0; tableCount = hb_face_get_table_tags(face, 0, ref tableCount, null);
                var tags = new uint[tableCount]; hb_face_get_table_tags(face, 0, ref tableCount, tags);
                foreach (var tag in tags) {
                    if (tag is 0x44534947) continue;
                    var blob = tag is 0x636D6170 ? hb_blob_create(cmap, (uint)cmap.Length, 0, IntPtr.Zero, IntPtr.Zero) : hb_face_reference_table(face, tag);
                    try { if (hb_face_builder_add_table(builder, tag, blob) is 0) throw new InvalidOperationException("Cannot create the glyph-addressable font."); }
                    finally { hb_blob_destroy(blob); }
                }
                var output = hb_face_reference_blob(builder);
                try { var pointer = hb_blob_get_data(output, out var length); var bytes = new byte[length]; Marshal.Copy(pointer, bytes, 0, bytes.Length); return bytes; }
                finally { hb_blob_destroy(output); }
            } finally { hb_face_destroy(builder); }
        }
        public void Dispose() { if (font != IntPtr.Zero) { hb_font_destroy(font); font = IntPtr.Zero; } }
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr hb_blob_create(byte[] data, uint length, int mode, IntPtr userData, IntPtr destroy);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern void hb_blob_destroy(IntPtr value);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr hb_face_create(IntPtr blob, uint index);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern void hb_face_destroy(IntPtr value);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern uint hb_face_get_upem(IntPtr face);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr hb_font_create(IntPtr face);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern void hb_font_destroy(IntPtr value);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern void hb_ot_font_set_funcs(IntPtr font);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern void hb_font_set_scale(IntPtr font, int x, int y);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr hb_buffer_create();
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern void hb_buffer_destroy(IntPtr buffer);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Unicode)] private static extern void hb_buffer_add_utf16(IntPtr buffer, [MarshalAs(UnmanagedType.LPWStr)] string text, int length, uint offset, int itemLength);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern void hb_buffer_set_direction(IntPtr buffer, int direction);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern void hb_buffer_set_cluster_level(IntPtr buffer, int level);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern void hb_buffer_guess_segment_properties(IntPtr buffer);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern void hb_shape(IntPtr font, IntPtr buffer, IntPtr features, uint count);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr hb_buffer_get_glyph_infos(IntPtr buffer, out uint count);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr hb_buffer_get_glyph_positions(IntPtr buffer, out uint count);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr hb_font_get_face(IntPtr font);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern uint hb_face_get_glyph_count(IntPtr face);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern uint hb_face_get_table_tags(IntPtr face, uint start, ref uint count, [Out] uint[] tags);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr hb_face_reference_table(IntPtr face, uint tag);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr hb_face_builder_create();
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern int hb_face_builder_add_table(IntPtr face, uint tag, IntPtr blob);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr hb_face_reference_blob(IntPtr face);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr hb_blob_get_data(IntPtr blob, out uint length);
    }
}