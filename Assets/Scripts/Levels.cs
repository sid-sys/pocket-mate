using System.Collections.Generic;
using UnityEngine;

namespace PocketChess
{
    public class LevelData
    {
        public int number;
        public Board board;
        public int moves;
    }

    // Levels are made on the PC (Tools/LevelGen) and stored in Resources/Levels.txt.
    // Every level is a real chess puzzle: "Mate in N" = white can force checkmate in N moves
    // against every black answer.
    // One line per level: number moves WxH pieces...   (K Q R B N P, capital = white, then x,y from bottom left)
    public static class Levels
    {
        public const int AdminBase = 1000;
        public static bool IsAdmin(int n) { return n > AdminBase; }
        public static readonly string[] AdminNames =
        {
            "6x6  Mate in 1  (6 white pieces)",
            "6x6  Mate in 2  (5 white pieces)",
            "7x7  Mate in 2  (5 white pieces)",
            "6x6  Mate in 3  (4 white pieces)",
            "8x8  Mate in 1  (8 white, 8 black)",
            "8x8  Mate in 2  (5 white pieces)",
            "8x8  Mate in 2  (4 white pieces)",
            "8x10 Mate in 2  (5 white pieces)",
            "5x5  Mate in 3  (small board)",
            "4x8  Mate in 2  (tall board)",
        };

        const int LoopFrom = 21; // after the last level, the bigger boards repeat
        static Dictionary<int, string> lines;
        static int last;

        static void Load()
        {
            if (lines != null) return;
            lines = new Dictionary<int, string>();
            foreach (var row in Resources.Load<TextAsset>("Levels").text.Split('\n'))
            {
                var t = row.Trim();
                if (t.Length == 0) continue;
                int n = int.Parse(t.Substring(0, t.IndexOf(' ')));
                lines[n] = t;
                if (!IsAdmin(n) && n > last) last = n;
            }
        }

        public static LevelData Get(int n)
        {
            Load();
            int key = n;
            if (!lines.ContainsKey(key))
                key = IsAdmin(n) ? AdminBase + 1 : LoopFrom + (n - LoopFrom) % (last - LoopFrom + 1);
            var ld = Parse(lines[key]);
            ld.number = n;
            return ld;
        }

        static LevelData Parse(string line)
        {
            var p = line.Split(' ');
            var size = p[2].Split('x');
            var b = new Board(int.Parse(size[0]), int.Parse(size[1]));
            for (int i = 0; i < b.cells.Length; i++) b.cells[i] = true; // always a full rectangle
            for (int i = 3; i < p.Length; i++)
            {
                var at = p[i].Substring(1).Split(',');
                b.Add(new Pc
                {
                    type = (PType)"KQRBNP".IndexOf(char.ToUpperInvariant(p[i][0])),
                    white = char.IsUpper(p[i][0]),
                    x = int.Parse(at[0]),
                    y = int.Parse(at[1])
                });
            }
            return new LevelData { board = b, moves = int.Parse(p[1]) };
        }
    }
}
