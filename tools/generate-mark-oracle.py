"""Regenerate the independent logical-text oracle with uharfbuzz and fontTools."""

import argparse
import hashlib
import json
from pathlib import Path
import unicodedata

import uharfbuzz as hb
from fontTools.pens.boundsPen import BoundsPen
from fontTools.ttLib import TTFont


def shape(source, family, locale, fonts):
    path = fonts / (family + '.ttf')
    data = path.read_bytes()
    face = hb.Face(data)
    font = hb.Font(face)
    font.scale = (face.upem, face.upem)
    buffer = hb.Buffer()
    buffer.add_str(source)
    buffer.guess_segment_properties()
    buffer.cluster_level = hb.BufferClusterLevel.CHARACTERS
    hb.shape(font, buffer)
    with TTFont(path) as tt:
        names = tt.getGlyphOrder()
        glyphset = tt.getGlyphSet()
        pen = 0
        glyphs = []
        for info, pos in zip(buffer.glyph_infos, buffer.glyph_positions):
            bounds = BoundsPen(glyphset)
            glyphset[names[info.codepoint]].draw(bounds)
            glyphs.append(dict(gid=info.codepoint, name=names[info.codepoint],
                cluster=info.cluster, x=(pen + pos.x_offset)*32/face.upem,
                y=pos.y_offset*32/face.upem, advance=pos.x_advance*32/face.upem,
                bounds=[value*32/face.upem for value in bounds.bounds] if bounds.bounds else None))
            pen += pos.x_advance
    marks = []
    for index, character in enumerate(source):
        if not unicodedata.category(character).startswith('M'):
            continue
        base = index - 1
        while base >= 0 and unicodedata.category(source[base]).startswith('M'):
            base -= 1
        candidates = [glyph for glyph in glyphs if glyph['cluster'] == index]
        bases = [glyph for glyph in glyphs if glyph['cluster'] == base and glyph['advance'] > 0]
        if len(candidates) != 1 or len(bases) != 1:
            raise ValueError('The oracle corpus requires one identifiable mark and base glyph per source index')
        glyph, owner = candidates[0], bases[0]
        x0, y0, x1, y1 = glyph['bounds']
        marks.append(dict(index=len(source[:index].encode('utf-16-le'))//2,
            baseIndex=len(source[:base].encode('utf-16-le'))//2, gid=glyph['gid'],
            x=glyph['x']-owner['x']+x0, y=glyph['y']-owner['y']+y0,
            width=x1-x0, height=y1-y0))
    return dict(source=source, locale=locale, family=family,
                sha256=hashlib.sha256(data).hexdigest(), glyphs=glyphs, marks=marks)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--fonts', required=True, type=Path)
    parser.add_argument('--output', type=Path,
                        default=Path(__file__).resolve().parents[1]/'Tests/Editor/MarkOracle.json')
    args = parser.parse_args()
    corpora = [('notosansarabic', 'ar', ['بِسْمِ', 'السَّلَامُ عَلَيْكُمْ', 'مُحَمَّد', 'ب\u0651\u064e', 'ب\u064e\u0651']),
               ('notosansthai', 'th', ['ที่', 'อี้', 'น้ำ', 'เก้าอี้'])]
    rows = [shape(source, family, locale, args.fonts)
            for family, locale, samples in corpora for source in samples]
    args.output.write_text(json.dumps(dict(harfbuzz=hb.version_string(), rows=rows),
                                     ensure_ascii=False, indent=2)+'\n', encoding='utf-8')
    print('Wrote', len(rows), 'independent logical-text samples to', args.output)


if __name__ == '__main__':
    main()
