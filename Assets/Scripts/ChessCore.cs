using System.Collections.Generic;

namespace PocketChess
{
    public enum PType { King, Queen, Rook, Bishop, Knight, Pawn }

    public class Pc
    {
        public PType type;
        public bool white;
        public int x, y;
        public bool alive = true;
        public Pc Clone() { return (Pc)MemberwiseClone(); }
    }

    public struct Move
    {
        public Pc piece;
        public int fx, fy, tx, ty;
        public Pc captured;
        public bool promote; // a pawn reaching the far row becomes a queen
    }

    public class Board
    {
        public int w, h;
        public bool[] cells;
        public List<Pc> pieces = new List<Pc>();
        Pc[] grid;

        static readonly int[][] RookDirs = { new[] { 1, 0 }, new[] { -1, 0 }, new[] { 0, 1 }, new[] { 0, -1 } };
        static readonly int[][] BishopDirs = { new[] { 1, 1 }, new[] { 1, -1 }, new[] { -1, 1 }, new[] { -1, -1 } };
        static readonly int[][] KnightJumps =
        {
            new[] { 1, 2 }, new[] { 2, 1 }, new[] { -1, 2 }, new[] { -2, 1 },
            new[] { 1, -2 }, new[] { 2, -1 }, new[] { -1, -2 }, new[] { -2, -1 }
        };
        static readonly int[][] KingSteps =
        {
            new[] { 1, 0 }, new[] { -1, 0 }, new[] { 0, 1 }, new[] { 0, -1 },
            new[] { 1, 1 }, new[] { 1, -1 }, new[] { -1, 1 }, new[] { -1, -1 }
        };

        public Board(int w, int h)
        {
            this.w = w; this.h = h;
            cells = new bool[w * h];
            grid = new Pc[w * h];
        }

        public bool InBoard(int x, int y) { return x >= 0 && y >= 0 && x < w && y < h && cells[y * w + x]; }
        public Pc At(int x, int y) { return (x < 0 || y < 0 || x >= w || y >= h) ? null : grid[y * w + x]; }

        public void Add(Pc p) { pieces.Add(p); grid[p.y * w + p.x] = p; }

        public Board Clone()
        {
            var b = new Board(w, h);
            System.Array.Copy(cells, b.cells, cells.Length);
            foreach (var p in pieces) if (p.alive) b.Add(p.Clone());
            return b;
        }

        public Pc King(bool white)
        {
            for (int i = 0; i < pieces.Count; i++)
            {
                var p = pieces[i];
                if (p.alive && p.type == PType.King && p.white == white) return p;
            }
            return null;
        }

        void Try(Pc p, int tx, int ty, List<Move> o)
        {
            if (!InBoard(tx, ty)) return;
            var c = At(tx, ty);
            if (c != null && (c.white == p.white || c.type == PType.King)) return;
            o.Add(new Move { piece = p, fx = p.x, fy = p.y, tx = tx, ty = ty, captured = c });
        }

        bool LastRow(Pc p, int y) { return y == (p.white ? h - 1 : 0); }

        void Slide(Pc p, int[][] dirs, List<Move> o)
        {
            foreach (var d in dirs)
            {
                int x = p.x + d[0], y = p.y + d[1];
                while (InBoard(x, y))
                {
                    var c = At(x, y);
                    if (c == null) { o.Add(new Move { piece = p, fx = p.x, fy = p.y, tx = x, ty = y }); }
                    else
                    {
                        if (c.white != p.white && c.type != PType.King)
                            o.Add(new Move { piece = p, fx = p.x, fy = p.y, tx = x, ty = y, captured = c });
                        break;
                    }
                    x += d[0]; y += d[1];
                }
            }
        }

        public void Pseudo(Pc p, List<Move> o)
        {
            switch (p.type)
            {
                case PType.Knight:
                    foreach (var j in KnightJumps) Try(p, p.x + j[0], p.y + j[1], o);
                    break;
                case PType.King:
                    foreach (var j in KingSteps) Try(p, p.x + j[0], p.y + j[1], o);
                    break;
                case PType.Rook: Slide(p, RookDirs, o); break;
                case PType.Bishop: Slide(p, BishopDirs, o); break;
                case PType.Queen: Slide(p, RookDirs, o); Slide(p, BishopDirs, o); break;
                case PType.Pawn:
                    int dir = p.white ? 1 : -1;
                    if (InBoard(p.x, p.y + dir) && At(p.x, p.y + dir) == null)
                        o.Add(new Move { piece = p, fx = p.x, fy = p.y, tx = p.x, ty = p.y + dir, promote = LastRow(p, p.y + dir) });
                    for (int s = -1; s <= 1; s += 2)
                    {
                        int tx = p.x + s, ty = p.y + dir;
                        if (!InBoard(tx, ty)) continue;
                        var c = At(tx, ty);
                        if (c != null && c.white != p.white && c.type != PType.King)
                            o.Add(new Move { piece = p, fx = p.x, fy = p.y, tx = tx, ty = ty, captured = c, promote = LastRow(p, ty) });
                    }
                    break;
            }
        }

        bool Attacks(Pc p, int tx, int ty)
        {
            int dx = tx - p.x, dy = ty - p.y;
            if (dx == 0 && dy == 0) return false;
            int adx = dx < 0 ? -dx : dx, ady = dy < 0 ? -dy : dy;
            switch (p.type)
            {
                case PType.Knight: return (adx == 1 && ady == 2) || (adx == 2 && ady == 1);
                case PType.King: return adx <= 1 && ady <= 1;
                case PType.Pawn: return ady == 1 && dy == (p.white ? 1 : -1) && adx == 1;
            }
            bool rook = dx == 0 || dy == 0;
            bool bishop = adx == ady;
            if (p.type == PType.Rook && !rook) return false;
            if (p.type == PType.Bishop && !bishop) return false;
            if (p.type == PType.Queen && !rook && !bishop) return false;
            int sx = dx == 0 ? 0 : (dx > 0 ? 1 : -1), sy = dy == 0 ? 0 : (dy > 0 ? 1 : -1);
            int x = p.x + sx, y = p.y + sy;
            while (x != tx || y != ty)
            {
                if (!InBoard(x, y) || At(x, y) != null) return false;
                x += sx; y += sy;
            }
            return true;
        }

        public bool IsAttacked(int x, int y, bool byWhite)
        {
            for (int i = 0; i < pieces.Count; i++)
            {
                var p = pieces[i];
                if (p.alive && p.white == byWhite && Attacks(p, x, y)) return true;
            }
            return false;
        }

        public bool InCheck(bool white)
        {
            var k = King(white);
            return k != null && IsAttacked(k.x, k.y, !white);
        }

        public void Do(Move m)
        {
            grid[m.fy * w + m.fx] = null;
            if (m.captured != null) { m.captured.alive = false; grid[m.ty * w + m.tx] = null; }
            m.piece.x = m.tx; m.piece.y = m.ty;
            grid[m.ty * w + m.tx] = m.piece;
            if (m.promote) m.piece.type = PType.Queen;
        }

        public void Undo(Move m)
        {
            grid[m.ty * w + m.tx] = m.captured;
            if (m.captured != null) m.captured.alive = true;
            m.piece.x = m.fx; m.piece.y = m.fy;
            grid[m.fy * w + m.fx] = m.piece;
            if (m.promote) m.piece.type = PType.Pawn;
        }

        public void LegalMoves(bool white, List<Move> result)
        {
            var tmp = new List<Move>(32);
            for (int i = 0; i < pieces.Count; i++)
            {
                var p = pieces[i];
                if (!p.alive || p.white != white) continue;
                tmp.Clear();
                Pseudo(p, tmp);
                for (int k = 0; k < tmp.Count; k++)
                {
                    Do(tmp[k]);
                    bool bad = InCheck(white);
                    Undo(tmp[k]);
                    if (!bad) result.Add(tmp[k]);
                }
            }
        }

        public bool Checkmated(bool white)
        {
            if (!InCheck(white)) return false;
            var l = new List<Move>(16);
            LegalMoves(white, l);
            return l.Count == 0;
        }
    }

    // Real chess search: white moves, black answers with every legal move.
    // "Mate in N" means white can force checkmate in N moves whatever black does.
    public static class Solver
    {
        public const int NodeLimit = 3000000;

        class Search
        {
            public int nodes, limit;
            public bool aborted;
            readonly Move[] killer = new Move[16]; // the black answer that last refuted a line, tried first

            // can white (to move) force mate in at most d moves?
            public bool Mate(Board b, int d, out Move key)
            {
                key = default(Move);
                var list = new List<Move>(48);
                b.LegalMoves(true, list);
                // checks first, then captures
                var score = new int[list.Count];
                for (int i = 0; i < list.Count; i++)
                {
                    b.Do(list[i]);
                    bool check = b.InCheck(false);
                    b.Undo(list[i]);
                    score[i] = check ? 0 : (d == 1 ? 9 : list[i].captured != null ? 1 : 2);
                }
                for (int pass = 0; pass <= 2; pass++)
                    for (int i = 0; i < list.Count; i++)
                    {
                        if (score[i] != pass) continue;
                        if (Forces(b, list[i], d)) { key = list[i]; return true; }
                        if (aborted) return false;
                    }
                return false;
            }

            // does this white move force mate (this move counts as one of the d moves)?
            public bool Forces(Board b, Move m, int d)
            {
                if (++nodes > limit) { aborted = true; return false; }
                b.Do(m);
                bool ok;
                if (d <= 1) ok = b.Checkmated(false);
                else
                {
                    var replies = new List<Move>(32);
                    b.LegalMoves(false, replies);
                    if (replies.Count == 0) ok = b.InCheck(false); // no answer: mate, or stalemate (a draw)
                    else
                    {
                        ok = true;
                        var k = killer[d];
                        int first = replies.FindIndex(r => r.fx == k.fx && r.fy == k.fy && r.tx == k.tx && r.ty == k.ty);
                        if (first < 0) first = replies.FindIndex(r => r.captured != null);
                        if (first > 0) { var t = replies[0]; replies[0] = replies[first]; replies[first] = t; }
                        for (int i = 0; i < replies.Count && ok; i++)
                        {
                            b.Do(replies[i]);
                            Move unused;
                            if (!Mate(b, d - 1, out unused)) { ok = false; killer[d] = replies[i]; }
                            b.Undo(replies[i]);
                        }
                    }
                }
                b.Undo(m);
                return ok;
            }
        }

        // Shortest forced mate up to maxDepth, and the first white move of it.
        public static bool Solve(Board b, int maxDepth, out int depth, out Move first, int limit = NodeLimit)
        {
            first = default(Move);
            depth = 0;
            var s = new Search { limit = limit };
            for (int d = 1; d <= maxDepth; d++)
            {
                if (s.Mate(b, d, out first)) { depth = d; return true; }
                if (s.aborted) return false;
            }
            return false;
        }

        // How many different white first moves force the mate (fewer = harder puzzle).
        public static int CountKeys(Board b, int d, out int total)
        {
            var mv = new List<Move>(); b.LegalMoves(true, mv);
            total = mv.Count; int keys = 0;
            var s = new Search { limit = NodeLimit * 4 };
            foreach (var m in mv) if (s.Forces(b, m, d)) keys++;
            return keys;
        }

        // Black's best answer (black to move). White has movesLeft moves after it.
        // Escape the mate if possible; if not, hold out as long as possible. Prefers taking white's strongest piece.
        public static bool BestDefence(Board b, int movesLeft, out Move pick)
        {
            pick = default(Move);
            var replies = new List<Move>(); b.LegalMoves(false, replies);
            int best = -1;
            foreach (var r in replies)
            {
                b.Do(r);
                int d; Move unused;
                bool mated = Solve(b, movesLeft, out d, out unused);
                b.Undo(r);
                int score = (mated ? d * 100 : 10000) + (r.captured != null ? Value(r.captured.type) : 0);
                if (score > best) { best = score; pick = r; }
            }
            return best >= 0;
        }

        static int Value(PType t)
        {
            switch (t) { case PType.Queen: return 9; case PType.Rook: return 5; case PType.Bishop: case PType.Knight: return 3; default: return 1; }
        }
    }
}
