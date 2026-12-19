using System;
using System.Collections.Generic;
using System.IO;

namespace ArenaKR
{
    /// <summary>Korean bitmap glyphs baked by tools/bake_hangul.py (KRFN v1).</summary>
    internal sealed class HangulFont
    {
        internal sealed class Glyph
        {
            public byte Width;
            public ushort[] Rows;
        }

        internal sealed class Tier
        {
            public int CellHeight;
            public int MinFontHeight;
            public Dictionary<char, Glyph> Glyphs;
        }

        private readonly List<Tier> tiers = new List<Tier>();

        public HangulFont(byte[] data)
        {
            using var r = new BinaryReader(new MemoryStream(data));
            if (new string(r.ReadChars(4)) != "KRFN" || r.ReadByte() != 1)
            {
                throw new InvalidDataException("bad KRFN header");
            }
            int tierCount = r.ReadByte();
            for (int t = 0; t < tierCount; t++)
            {
                var tier = new Tier { CellHeight = r.ReadByte(), MinFontHeight = r.ReadByte() };
                int count = r.ReadInt32();
                tier.Glyphs = new Dictionary<char, Glyph>(count);
                for (int i = 0; i < count; i++)
                {
                    char cp = (char)r.ReadUInt16();
                    var g = new Glyph { Width = r.ReadByte(), Rows = new ushort[tier.CellHeight] };
                    for (int y = 0; y < tier.CellHeight; y++)
                    {
                        g.Rows[y] = r.ReadUInt16();
                    }
                    tier.Glyphs[cp] = g;
                }
                tiers.Add(tier);
            }
            tiers.Sort((a, b) => b.MinFontHeight.CompareTo(a.MinFontHeight));
        }

        public static bool IsKorean(char c) => c >= 0x0080;

        /// <summary>Largest tier whose MinFontHeight fits the Arena font, falling back to any tier with the glyph.</summary>
        public bool TryGet(int fontHeight, char c, out Tier tier, out Glyph glyph)
        {
            foreach (Tier t in tiers)
            {
                if (t.MinFontHeight <= fontHeight && t.Glyphs.TryGetValue(c, out glyph))
                {
                    tier = t;
                    return true;
                }
            }
            foreach (Tier t in tiers)
            {
                if (t.Glyphs.TryGetValue(c, out glyph))
                {
                    tier = t;
                    return true;
                }
            }
            tier = null;
            glyph = null;
            return false;
        }
    }
}
