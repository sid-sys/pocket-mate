using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace PocketChess
{
    public partial class GameController : MonoBehaviour
    {
        enum State { Playing, Won, Failed }

        const int HintCost = 100;
        const int ReplayReward = 1;
        const int MilestoneBonus = 20;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (FindAnyObjectByType<GameController>() != null) return;
            new GameObject("PocketChess").AddComponent<GameController>();
        }

        Camera cam;
        Material spriteMat;
        SpriteRenderer bg;
        Transform boardRoot;
        Sprite sTileLight, sTileDark, sTileSel, sTileTarget, sRing;
        readonly Dictionary<string, Sprite> pieceSprites = new Dictionary<string, Sprite>();

        LevelData ld;
        Board board;
        int level, movesLeft, coins;
        State state;
        bool busy;
        int lastW, lastH;

        readonly Dictionary<Pc, GameObject> views = new Dictionary<Pc, GameObject>();
        readonly Dictionary<int, SpriteRenderer> tiles = new Dictionary<int, SpriteRenderer>();
        readonly List<GameObject> markers = new List<GameObject>();
        readonly Stack<Move> history = new Stack<Move>();
        Pc selected;
        List<Move> targets = new List<Move>();

        // UI
        Image toastBg;
        Text levelText, titleText, coinText, hintCostText, rewardText, toastText;
        Button hintBtn, undoBtn, redoBtn, restartBtn, collectBtn, noAdsBtn;
        Image hintImg, undoImg, dim;
        GameObject winGroup;
        float toastUntil;

        // Height of the banner ad strip, in canvas units (1080x1920 reference). ~90dp adaptive banner.
        public const float BannerHeight = 200f;
        static readonly Color GrassColor = new Color(0.508f, 0.747f, 0.172f); // bottom of the background picture, fills the banner strip
        static readonly Color InkColor = new Color(0.27f, 0.13f, 0.05f); // dark brown, used on cream panels
        static readonly Color OutlineColor = new Color(0.12f, 0.2f, 0.04f); // outline of white text on grass
        static readonly Color TileMate = new Color(1f, 0.5f, 0.42f);
        const float TileWidth = 1.02f, TileHeight = 1.1f, TileDrop = 0.05f; // the extra height is the 3D lip under the tile
        int shownCoins;
        const float PieceHeight = 1.06f; // king height in cells; other pieces keep their own proportions
        float PScale(Pc p) { Sprite k; return pieceSprites.TryGetValue((p.white ? "white_" : "black_") + "king", out k) && k != null ? PieceHeight / k.bounds.size.y : 0.16f; }
        const float PieceBase = -0.35f; // bottom of the piece, relative to the tile centre, so pieces sit in the middle of the tile
        // Same base position for every piece, whatever its height.
        Vector3 PiecePos(Pc p, int x, int y)
        {
            Sprite k; float h = 0.95f;
            if (pieceSprites.TryGetValue((p.white ? "white_" : "black_") + p.type.ToString().ToLower(), out k) && k != null) h = k.bounds.size.y * PScale(p);
            return CellPos(x, y) + new Vector3(0, h * 0.5f + PieceBase, 0);
        }

        void OnDestroy() { labUnlocked = false; }

        void Awake()
        {
            labUnlocked = false;
            coins = PlayerPrefs.GetInt("coins", 300);
            shownCoins = coins;
            level = Mathf.Max(1, PlayerPrefs.GetInt("level", 1));
            DOTween.SetTweensCapacity(500, 50);
            Fx.Init();
            Fx.StartMusic();
            Ads.Init();
            LoadSprites();
            SetupCamera();
            SetupBackground();
            SetupUI();
            LoadLevel(level);
        }

        // ---------- setup ----------

        Sprite Spr(string n) { return Resources.Load<Sprite>("Sprites/" + n); }

        void LoadSprites()
        {
            sTileLight = Spr("tile_light"); sTileDark = Spr("tile_dark");
            sTileSel = Spr("tile_selected"); sTileTarget = Spr("tile_target");
            string[] names = { "king", "queen", "rook", "bishop", "knight", "pawn" };
            foreach (var n in names)
            {
                pieceSprites["white_" + n] = Spr("white_" + n);
                pieceSprites["black_" + n] = Spr("black_" + n);
            }
            sRing = MakeDisc(64, 0.68f, new Color(1f, 0.3f, 0.22f, 0.95f));
            var sh = Shader.Find("Sprites/Default");
            spriteMat = new Material(sh);
        }

        void SetupCamera()
        {
            cam = Camera.main;
            if (cam == null)
            {
                var go = new GameObject("Main Camera");
                go.tag = "MainCamera";
                cam = go.AddComponent<Camera>();
            }
            cam.orthographic = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = GrassColor;
            cam.transform.position = new Vector3(0, 0, -10);
            cam.transform.rotation = Quaternion.identity;

            // fills the screen behind the game camera (the banner strip is outside the game camera's area)
            var bgGo = new GameObject("BgCamera");
            var bgCam = bgGo.AddComponent<Camera>();
            bgCam.clearFlags = CameraClearFlags.SolidColor;
            bgCam.backgroundColor = GrassColor;
            bgCam.cullingMask = 0;
            bgCam.depth = cam.depth - 1;
            var al = bgGo.GetComponent<AudioListener>();
            if (al != null) Destroy(al);
        }

        void SetupBackground()
        {
            var go = new GameObject("Background");
            bg = go.AddComponent<SpriteRenderer>();
            bg.sprite = Spr("background");
            bg.sharedMaterial = spriteMat;
            bg.sortingOrder = -100;
            boardRoot = new GameObject("Board").transform;
        }

        void Fit()
        {
            lastW = Screen.width; lastH = Screen.height;
            // keep the bottom strip free for the banner: camera draws only above it
            float scale = Mathf.Sqrt((Screen.width / 1080f) * (Screen.height / 1920f));
            float by = Iap.Owned ? 0f : Mathf.Clamp01(BannerHeight * scale / Screen.height);
            cam.rect = new Rect(0, by, 1, 1f - by);
            titleY = TitleHome;
            if (board == null) return;
            float aspect = (float)Screen.width / (Screen.height * (1f - by));
            // Reference game: one cell is about 17% of the screen width. Bigger boards shrink to fit.
            float availW = Screen.width;
            float availH = Screen.height * (1f - by);
            float pxPerUnit = Mathf.Min(0.17f * Screen.width,
                                        availW * 0.92f / board.w,
                                        availH * 0.60f / (board.h + 0.5f));
            float size = availH * 0.5f / pxPerUnit;
            cam.orthographicSize = size;
            float camH = size * 2f, camW = camH * aspect;
            if (bg.sprite != null)
            {
                var bs = bg.sprite.bounds.size;
                float s = Mathf.Max(camW / bs.x, camH / bs.y) * 1.05f; // cover the screen, small margin for camera shake
                bg.transform.localScale = new Vector3(s, s, 1);
            }
            // title sits just above the board (never higher than its home place under "Level n")
            float boardTop = (board.h - 1) * 0.5f + 0.75f; // 0.75 = top row pieces stand tall
            float origin = by * Screen.height + availH * 0.5f; // screen height of the board centre
            float wanted = -(Screen.height - (origin + boardTop * pxPerUnit)) / scale + 115f;
            // big boards: slide the board down so the title clears the top buttons, but keep room for the win / fail buttons
            float bottom = origin - ((board.h - 1) * 0.5f + 0.65f) * pxPerUnit;
            float room = Mathf.Max(0f, (bottom - (by * Screen.height + 470f * scale)) / scale);
            float shift = Mathf.Clamp(wanted - TitleClear, 0f, room);
            boardRoot.position = new Vector3(boardRoot.position.x, -shift * scale / pxPerUnit, 0f);
            titleY = Mathf.Min(TitleHome, wanted - shift);
            if (titleText != null) PlaceTitle();
        }

        const float TitleHome = -300f;
        const float TitleClear = -480f; // below this height the title does not touch the Remove Ads button
        float titleY = TitleHome;

        void PlaceTitle()
        {
            titleText.rectTransform.anchoredPosition = new Vector2(0, titleY);
            if (strokeL != null)
                foreach (var r in new[] { strokeL, strokeR })
                    r.anchoredPosition = new Vector2(r.anchoredPosition.x, titleY);
            if (badge != null && badge.gameObject.activeSelf)
            {
                badge.rectTransform.anchoredPosition = new Vector2(0, BadgeY());
                badge.rectTransform.sizeDelta = Vector2.one * BadgeSize();
            }
        }

        // trophy / cross: between "Level n" and the title (smaller on big boards), else under the title
        float BadgeRoom() { return -225f - (titleY + 70f); }
        float BadgeSize() { return BadgeRoom() >= 80f ? Mathf.Min(180f, BadgeRoom()) : 180f; }
        float BadgeY() { return BadgeRoom() >= 80f ? (-225f + titleY + 70f) * 0.5f : titleY - 170f; }

        // ---------- level ----------

        void LoadLevel(int n)
        {
            StopAllCoroutines();
            busy = false;
            cam.DOKill();
            cam.transform.DOKill();
            titleText.transform.DOKill();
            winGroup.transform.DOKill();
            foreach (var kv0 in views) kv0.Value.transform.DOKill();
            foreach (var kv0 in tiles) kv0.Value.transform.DOKill();
            foreach (var mk in markers) mk.transform.DOKill();
            cam.transform.position = new Vector3(0, 0, -10);
            titleText.transform.localScale = Vector3.one;
            foreach (var kv in views) Destroy(kv.Value);
            views.Clear();
            foreach (var kv in tiles) Destroy(kv.Value.gameObject);
            tiles.Clear();
            ClearMarkers();
            history.Clear();
            stalemate = false;
            selected = null; targets.Clear();

            level = n;
            if (!Levels.IsAdmin(n)) PlayerPrefs.SetInt("level", n); // admin test levels never change saved progress
            ld = Levels.Get(n);
            board = ld.board.Clone();
            movesLeft = ld.moves;
            state = State.Playing;

            for (int y = 0; y < board.h; y++)
                for (int x = 0; x < board.w; x++)
                {
                    if (!board.cells[y * board.w + x]) continue;
                    var go = new GameObject("Tile " + x + "," + y);
                    go.transform.SetParent(boardRoot, false);
                    go.transform.localPosition = CellPos(x, y) + new Vector3(0, -TileDrop, 0);
                    var sr = go.AddComponent<SpriteRenderer>();
                    sr.sharedMaterial = spriteMat;
                    sr.sprite = (x + y) % 2 == 0 ? sTileDark : sTileLight;
                    sr.sortingOrder = 1 + (board.h - y); // lower rows cover the lip of the row above
                    var ts = sr.sprite.bounds.size;
                    var full = new Vector3(TileWidth / ts.x, TileHeight / ts.y, 1f);
                    go.transform.localScale = Vector3.zero;
                    go.transform.DOScale(full, 0.35f).SetDelay((x + y) * 0.05f).SetEase(Ease.OutBack);
                    tiles[y * board.w + x] = sr;
                }
            int pi = 0;
            foreach (var p in board.pieces)
            {
                var go = new GameObject((p.white ? "W " : "B ") + p.type);
                go.transform.SetParent(boardRoot, false);
                go.transform.localScale = Vector3.zero;
                go.transform.DOScale(PScale(p), 0.4f).SetDelay(0.3f + 0.08f * pi++).SetEase(Ease.OutBack);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sharedMaterial = spriteMat;
                views[p] = go;
                SetPieceSprite(p);
                PlacePiece(p);
            }
            RefreshTiles();
            Fit();
            RefreshUI();
        }

        Vector3 CellPos(int x, int y)
        {
            return new Vector3(x - (board.w - 1) * 0.5f, y - (board.h - 1) * 0.5f, 0);
        }

        void SetPieceSprite(Pc p)
        {
            views[p].GetComponent<SpriteRenderer>().sprite = pieceSprites[(p.white ? "white_" : "black_") + p.type.ToString().ToLower()];
        }

        void PlacePiece(Pc p)
        {
            var go = views[p];
            go.transform.localPosition = PiecePos(p, p.x, p.y);
            SetSort(go, p.y);
        }

        void SetSort(GameObject go, int y)
        {
            go.GetComponent<SpriteRenderer>().sortingOrder = 100 + (board.h - y) * 2;
        }

        void RefreshTiles()
        {
            var bk = board.King(false);
            bool mate = state == State.Won;
            foreach (var kv in tiles)
            {
                int x = kv.Key % board.w, y = kv.Key / board.w;
                Sprite s = (x + y) % 2 == 0 ? sTileDark : sTileLight;
                Color c = Color.white;
                if (targets.Exists(m => m.tx == x && m.ty == y)) s = sTileTarget;
                if (selected != null && selected.x == x && selected.y == y) s = sTileSel;
                if (mate && bk != null && bk.x == x && bk.y == y) { s = sTileLight; c = TileMate; }
                kv.Value.sprite = s;
                kv.Value.color = c;
            }
        }

        void ClearMarkers()
        {
            foreach (var m in markers) Destroy(m);
            markers.Clear();
        }

        void ShowTargets()
        {
            ClearMarkers();
            foreach (var m in targets)
            {
                if (m.captured == null) continue;
                var go = new GameObject("Marker");
                go.transform.SetParent(boardRoot, false);
                go.transform.localPosition = CellPos(m.tx, m.ty);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sharedMaterial = spriteMat;
                sr.sprite = sRing;
                go.transform.localScale = Vector3.zero;
                go.transform.DOScale(0.9f, 0.22f).SetEase(Ease.OutBack).SetDelay(markers.Count * 0.03f);
                sr.sortingOrder = 300;
                markers.Add(go);
            }
        }

        // ---------- input ----------

        void Update()
        {
            if (Screen.width != lastW || Screen.height != lastH) Fit();
            Iap.Tick();
            if (toastText != null && toastText.gameObject.activeSelf && Time.unscaledTime > toastUntil)
            {
                toastText.gameObject.SetActive(false);
                toastBg.gameObject.SetActive(false);
                RefreshUI();
            }
            if (busy || menuOpen || popupOpen || state != State.Playing || board == null) return;
            var ptr = Pointer.current;
            if (ptr == null || !ptr.press.wasPressedThisFrame) return;
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return;
            Vector2 sp = ptr.position.ReadValue();
            Vector3 wp = cam.ScreenToWorldPoint(new Vector3(sp.x, sp.y, -cam.transform.position.z));
            Vector3 local = boardRoot.InverseTransformPoint(wp);
            OnTap(local);
        }

        void OnTap(Vector3 local)
        {
            // pieces first (they stand tall above their tile)
            Pc hit = null; float best = 0.6f;
            foreach (var p in board.pieces)
            {
                if (!p.alive || !p.white) continue;
                Vector3 c = CellPos(p.x, p.y) + new Vector3(0, 0.15f, 0);
                float d = Vector2.Distance(local, c);
                if (d < best) { best = d; hit = p; }
            }
            int cx = Mathf.RoundToInt(local.x + (board.w - 1) * 0.5f);
            int cy = Mathf.RoundToInt(local.y + (board.h - 1) * 0.5f);

            if (selected != null)
            {
                foreach (var m in targets)
                    if (m.tx == cx && m.ty == cy) { StartCoroutine(DoMove(m)); return; }
            }
            if (hit != null) Select(hit);
            else
            {
                Deselect();
                // a black piece cannot move, but tapping it still answers with a lower tap sound
                var other = board.pieces.Find(p => p.alive && !p.white && Vector2.Distance(local, CellPos(p.x, p.y) + new Vector3(0, 0.15f, 0)) < 0.6f);
                if (other == null) return;
                Fx.Play("select", 0.8f, 0.8f);
                Fx.Haptic(Buzz.Selection);
                var tr = views[other].transform;
                tr.DOKill(true);
                tr.localScale = Vector3.one * PScale(other);
                tr.DOPunchScale(new Vector3(0.04f, -0.05f, 0f), 0.2f, 8, 0.6f);
            }
        }

        void Select(Pc p)
        {
            selected = p;
           
            var all = new List<Move>();
            board.LegalMoves(true, all);
            targets = all.FindAll(m => m.piece == p);
            RefreshTiles();
            ShowTargets();
            Fx.Play("select", 0.8f, 1f + 0.05f * Random.Range(-1, 2));
            Fx.Haptic(Buzz.Selection);
            var tr = views[p].transform;
            tr.DOKill(true);
            tr.localScale = Vector3.one * PScale(p);
            tr.DOPunchScale(new Vector3(0.05f, -0.06f, 0f), 0.25f, 8, 0.6f);
        }

        void Deselect()
        {
            selected = null; targets.Clear();
            RefreshTiles();
            ClearMarkers();
        }

        IEnumerator DoMove(Move m)
        {
            busy = true;
            Deselect();
            Fx.Play("move", 0.9f, Random.Range(0.95f, 1.1f));
            Fx.Haptic(Buzz.Light);
            yield return MovePiece(m.piece, m.tx, m.ty);
            board.Do(m);
            if (m.promote) SetPieceSprite(m.piece);
            SetSort(views[m.piece], m.piece.y);
            if (m.captured != null)
            {
                Fx.Play("capture", 0.9f);
                Fx.Haptic(Buzz.Medium);
                Shake(0.12f, 0.2f);
                yield return KnockOut(m.captured);
            }
            history.Push(m);
            movesLeft--;

            if (board.Checkmated(false)) yield return Win();
            else
            {
                var bm = new List<Move>(); board.LegalMoves(false, bm);
                bool chk = board.InCheck(false);
                if (bm.Count == 0)
                {
                    // king not attacked but black cannot move = stalemate (a draw, not a win)
                    stalemate = true;
                    failReason = WhyFailed(chk, bm);
                    Fail();
                }
                else if (movesLeft <= 0)
                {
                    // out of moves: black still answers, as in real chess
                    failReason = WhyFailed(chk, bm);
                    yield return BlackReply(0);
                    Fail();
                }
                else
                {
                    yield return BlackReply(movesLeft); // black answers every white move
                    var wm = new List<Move>(); board.LegalMoves(true, wm);
                    if (wm.Count == 0)
                    {
                        bool mated = board.InCheck(true);
                        stalemate = !mated;
                        failReason = mated ? "Black checkmated your king. Try again." : "You have no legal move. That is a draw.";
                        Fail();
                    }
                }
            }
            busy = false;
            RefreshUI();
        }

        void Shake(float strength, float time)
        {
            cam.DOKill();
            cam.transform.position = new Vector3(0, 0, -10);
            cam.transform.DOShakePosition(time, new Vector3(strength, strength, 0), 24, 90f, false, true);
        }

        IEnumerator Win()
        {
            state = State.Won;
            RefreshTiles();
            Fx.Haptic(Buzz.Success);
            Shake(0.25f, 0.4f);
            var k = board.King(false);
            if (k != null) yield return KingFall(k);
            // reward pop-in
            winGroup.SetActive(true);
            winGroup.transform.localScale = Vector3.zero;
            winGroup.transform.DOScale(1f, 0.4f).SetEase(Ease.OutBack);
        }

        void Fail()
        {
            state = State.Failed;
            Fx.Play("fail", 0.7f);
            Fx.Haptic(Buzz.Failure);
            Shake(0.1f, 0.3f);
        }

        void Undo()
        {
            if (busy || history.Count == 0 || state != State.Playing) return;
            Move m;
            do
            {
                m = history.Pop();
                TakeBack(m);
            }
            while (!m.piece.white && history.Count > 0);
            Fx.Play("undo", 0.8f);
            Fx.Haptic(Buzz.Light);
            movesLeft++;
            stalemate = false;
            Deselect();
            RefreshUI();
        }

        void TakeBack(Move m)
        {
            board.Undo(m);
            if (m.captured != null)
            {
                var cv = views[m.captured];
                cv.transform.DOKill();
                cv.SetActive(true);
                cv.transform.localRotation = Quaternion.identity;
                PlacePiece(m.captured);
                cv.transform.localScale = Vector3.zero;
                cv.transform.DOScale(PScale(m.captured), 0.25f).SetEase(Ease.OutBack);
            }
            if (m.promote) SetPieceSprite(m.piece);
            var back = views[m.piece].transform;
            back.DOKill(true);
            back.localScale = Vector3.one * PScale(m.piece);
            SetSort(back.gameObject, m.piece.y);
            back.DOLocalJump(PiecePos(m.piece, m.piece.x, m.piece.y), 0.35f, 1, 0.28f).SetEase(Ease.InOutSine);
        }

        void Hint()
        {
            if (busy || state != State.Playing) return;
            ShowHintConfirm(); // ask first; DoHint runs only after Yes
        }

        void DoHint()
        {
            if (busy || state != State.Playing) return;
            if (coins < HintCost)
            {
                busy = true;
                Ads.ShowRewarded(
                    () => { busy = false; GiveHint(false); },
                    () => { busy = false; Fx.Play("error"); Toast("No ad ready. Try later"); });
                return;
            }
            GiveHint(true);
        }

        void GiveHint(bool pay)
        {
            if (state != State.Playing) return;
            int d; Move first;
            if (!Solver.Solve(board, movesLeft, out d, out first)) { Fx.Play("error"); Toast("No hint. Try Undo"); return; }
            Fx.Play("hint");
            if (pay) SetCoins(coins - HintCost);
            Pc p = board.At(first.fx, first.fy);
            first.piece = p;
            first.captured = board.At(first.tx, first.ty);
            selected = p;
            targets = new List<Move> { first };
            RefreshTiles();
            ShowTargets();
            RefreshUI();
        }

        Transform uiRoot;
        bool stalemate;
        Transform rewardCoinTr;

        // Black's best answer: escape the mate (taking your biggest piece when it can), else hold out longest.
        IEnumerator BlackReply(int whiteMovesLeft)
        {
            yield return new WaitForSeconds(0.2f);
            Move pick;
            if (!Solver.BestDefence(board, whiteMovesLeft, out pick)) yield break;
            Fx.Play("move", 0.9f, 0.85f);
            yield return MovePiece(pick.piece, pick.tx, pick.ty);
            board.Do(pick);
            history.Push(pick);
            if (pick.promote) SetPieceSprite(pick.piece);
            SetSort(views[pick.piece], pick.piece.y);
            if (pick.captured != null)
            {
                Fx.Play("capture", 0.9f);
                Shake(0.12f, 0.2f);
                yield return KnockOut(pick.captured);
            }
            yield return new WaitForSeconds(0.15f);
        }
        string failReason = "";
        Text failText;

        // Plain words: why the last move was not checkmate.
        string WhyFailed(bool inCheck, List<Move> blackMoves)
        {
            if (blackMoves.Count == 0 && !inCheck)
                return "Stalemate: the black king is not in check, but it has no move. That is a draw. Attack the king.";
            if (!inCheck)
                return "The black king is not in check. Attack it so it cannot escape.";
            // in check, but black still has a legal reply
            foreach (var m in blackMoves) if (m.piece != null && m.piece.type == PType.King && m.captured != null)
                return "Check, but the black king can capture a white piece. Protect that piece.";
            foreach (var m in blackMoves) if (m.piece != null && m.piece.type == PType.King)
                return "Check, but the black king can run to a safe square.";
            return "Check, but a black piece can block or capture the attacker.";
        }
        bool collecting;
        int flyReward;

        // Economy: coins come from finishing levels. Harder level = more coins.
        //  first win : 4 + 3 per extra move of the mate + 1 per 25 levels (max +4)   -> 4 to 14 coins
        //  every 10th level (first win): +20 bonus
        //  replay of an already finished level: only 1 coin, so levels cannot be farmed
        // Over the 200 levels this gives about 2300 coins (about 12 per level). A hint costs 100 coins
        // (about 8 levels of play, about 4 if the player watches the double-coins ad); coins < 100 -> hint is free for a rewarded ad.
        int RewardFor(int lvl, LevelData d)
        {
            if (Levels.IsAdmin(lvl)) return 0;
            bool first = lvl >= MaxLevel();
            if (!first) return ReplayReward;
            int moves = d != null ? d.moves : 1;
            int r = 4 + 3 * (moves - 1) + Mathf.Min(4, lvl / 25);
            if (lvl % 10 == 0) r += MilestoneBonus;
            return r;
        }

        Button doubleBtn; Text doubleText;

        void WatchForDouble()
        {
            if (collecting || state != State.Won) return;
            collecting = true; // block Collect while the ad runs
            Ads.ShowRewarded(
                () => { collecting = false; Collect(2); },
                () => { collecting = false; Fx.Play("error"); Toast("No ad ready. Try later"); });
        }

        void Collect(int mult)
        {
            if (collecting) return;
            collecting = true;
            bool admin = Levels.IsAdmin(level);
            int reward = RewardFor(level, ld) * mult;
            if (!admin) PlayerPrefs.SetInt("maxLevel", Mathf.Max(MaxLevel(), level + 1));
            // save the coins now; the counter on screen counts up as each coin lands
            if (admin) { collecting = false; Ads.LevelFinished(() => ChangeLevel(level - Levels.AdminBase < Levels.AdminNames.Length ? level + 1 : Levels.AdminBase + 1)); return; }
            coins += reward;
            flyReward = reward;
            PlayerPrefs.SetInt("coins", coins);
            StartCoroutine(FlyCoins());
        }

        // Coins fly from the Collect button to the coin counter, one by one (DOTween).
        IEnumerator FlyCoins()
        {
            var sprite = Spr("icon_coin");
            Transform from = rewardCoinTr != null ? rewardCoinTr : collectBtn.transform; // coins start at the coin icon next to +8
            Transform target = coinText.transform.parent.Find("Ico");
            Vector3 start = from.position, end = target.position;
            float scale = Screen.width / 1080f;
            int total = flyReward;
            int n = Mathf.Clamp(total, 1, 12); // at most 12 coins fly; each carries a share
            int landed = 0;
            for (int i = 0; i < n; i++)
            {
                var c = MakeImage(uiRoot, "FlyCoin", sprite, Color.white);
                c.preserveAspect = true; c.raycastTarget = false;
                var rt = c.rectTransform;
                rt.sizeDelta = new Vector2(90, 90);
                rt.position = start;
                rt.localScale = Vector3.zero;
                // small random burst first, then fly to the counter
                Vector3 burst = start + new Vector3(Random.Range(-160f, 160f), Random.Range(40f, 200f), 0f) * scale;
                var seq = DOTween.Sequence().SetUpdate(true);
                seq.AppendInterval(i * 0.07f);
                seq.Append(rt.DOScale(1f, 0.18f).SetEase(Ease.OutBack));
                seq.Join(rt.DOMove(burst, 0.22f).SetEase(Ease.OutQuad));
                seq.Append(rt.DOMove(end, 0.5f).SetEase(Ease.InCubic));
                seq.Join(rt.DOScale(0.55f, 0.5f).SetEase(Ease.InQuad));
                seq.OnComplete(() =>
                {
                    Destroy(c.gameObject);
                    landed++;
                    shownCoins = coins - total + Mathf.RoundToInt(total * landed / (float)n);
                    coinText.text = shownCoins.ToString();
                    Fx.Play("coin", 0.6f);
                    var box = coinText.transform.parent;
                    box.DOKill(true);
                    box.localScale = Vector3.one;
                    box.DOPunchScale(Vector3.one * 0.12f, 0.18f, 5, 0.5f);
                });
            }
            yield return new WaitUntil(() => landed >= n);
            yield return new WaitForSecondsRealtime(0.2f);
            collecting = false;
            Ads.LevelFinished(() => ChangeLevel(level + 1));
        }

        Tween coinTween;

        void SetCoins(int target)
        {
            coins = target;
            PlayerPrefs.SetInt("coins", coins);
            if (coinTween != null && coinTween.IsActive()) coinTween.Kill();
            coinText.transform.parent.DOKill(true);
            coinText.transform.parent.localScale = Vector3.one;
            coinText.transform.parent.DOPunchScale(Vector3.one * 0.18f, 0.35f, 6, 0.5f);
            coinTween = DOTween.To(() => shownCoins, v => { shownCoins = v; coinText.text = v.ToString(); }, coins, 0.6f)
                .SetEase(Ease.OutQuad).SetUpdate(true);
        }

        void Juicy(Button b, string sound)
        {
            b.onClick.AddListener(() =>
            {
                Fx.Play(sound, 0.9f);
                Fx.Haptic(Buzz.Light);
                var t = b.transform;
                t.DOKill(true);
                t.localScale = Vector3.one;
                t.DOPunchScale(Vector3.one * 0.15f, 0.25f, 7, 0.6f);
            });
        }

        void Toast(string s)
        {
            toastText.text = s;
            float y = adsPanel != null && adsPanel.activeSelf ? 400f : 620f; // below the Remove Ads box
            toastBg.rectTransform.anchoredPosition = toastText.rectTransform.anchoredPosition = new Vector2(0, y);
            toastBg.gameObject.SetActive(true);
            toastBg.transform.SetAsLastSibling();
            toastText.gameObject.SetActive(true);
            toastText.transform.SetAsLastSibling(); // above the Levels menu too
            toastUntil = Time.unscaledTime + 2f;
        }

        // ---------- UI ----------

        void SetupUI()
        {
            if (FindAnyObjectByType<EventSystem>() == null)
            {
                var es = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
                es.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();
            }
            var cg = new GameObject("UI", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = cg.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            var sc = cg.GetComponent<CanvasScaler>();
            sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            sc.referenceResolution = new Vector2(1080, 1920);
            sc.matchWidthOrHeight = 0.5f;
            // Bottom strip kept free for a banner ad. Everything else lives above it.
            var safeGo = new GameObject("SafeArea", typeof(RectTransform));
            safeGo.transform.SetParent(cg.transform, false);
            var safeRt = safeGo.GetComponent<RectTransform>();
            safeRt.anchorMin = Vector2.zero; safeRt.anchorMax = Vector2.one;
            safeRt.offsetMin = new Vector2(0, BannerHeight); safeRt.offsetMax = Vector2.zero;
#if UNITY_EDITOR
            var ph = MakeImage(cg.transform, "BannerPlaceholder", null, new Color(0, 0, 0, 0.55f));
            bannerPlaceholder = ph.gameObject;
            ph.raycastTarget = false;
            ph.rectTransform.anchorMin = Vector2.zero; ph.rectTransform.anchorMax = new Vector2(1, 0);
            ph.rectTransform.pivot = new Vector2(0.5f, 0);
            ph.rectTransform.offsetMin = Vector2.zero; ph.rectTransform.offsetMax = new Vector2(0, BannerHeight);
            var pht = MakeText(ph.transform, "T", 36, TextAnchor.MiddleCenter, new Color(1, 1, 1, 0.5f));
            pht.text = "BANNER AD SPACE";
            Stretch(pht.rectTransform);
#endif
            var root = safeGo.transform;
            uiRoot = root;

            dim = MakeImage(root, "Dim", null, new Color(0, 0, 0, 0.45f));
            Stretch(dim.rectTransform);
            dim.raycastTarget = false;

            levelText = MakeText(root, "Level", 62, TextAnchor.MiddleCenter, Color.white);
            OnGrass(levelText, 2.5f);
            Place(levelText.rectTransform, 0.5f, 1f, 0, -175, 440, 84);
            titleText = MakeText(root, "Title", 96, TextAnchor.MiddleCenter, Color.white);
            OnGrass(titleText, 5f);
            Place(titleText.rectTransform, 0.5f, 1f, 0, TitleHome, 640, 130);

            var coinBox = MakeImage(root, "CoinBox", Spr("pill_coin"), Color.white);
            Place(coinBox.rectTransform, 1f, 1f, -190, -175, 250, 100);
            coinBox.type = Image.Type.Sliced;
            coinBox.raycastTarget = false;
            var coinIco = MakeImage(coinBox.transform, "Ico", Spr("icon_coin"), Color.white);
            coinIco.preserveAspect = true; coinIco.raycastTarget = false;
            PlaceAbs(coinIco.rectTransform, 0f, 0.5f, 55, 0, 84, 90);
            coinText = MakeText(coinBox.transform, "Coins", 46, TextAnchor.MiddleLeft, Color.white);
            PlaceAbs(coinText.rectTransform, 0f, 0.5f, 175, 0, 130, 70);

            restartBtn = MakeButton(root, "Menu", Spr("icon_menu"), 130, OpenMenu);
            Place(restartBtn.GetComponent<RectTransform>(), 0f, 1f, 135, -175, 130, 145);
            noAdsBtn = MakeButton(root, "NoAds", Spr("icon_noads"), 130, ShowRemoveAds);
            Place(noAdsBtn.GetComponent<RectTransform>(), 0f, 1f, 135, -340, 130, 145);

            hintBtn = MakeButton(root, "Hint", Spr("icon_hint"), 170, Hint);
            Place(hintBtn.GetComponent<RectTransform>(), 0.5f, 0f, -140, 200, 170, 215);
            hintImg = hintBtn.GetComponent<Image>();
            hintCostText = MakeText(root, "HintCost", 40, TextAnchor.MiddleCenter, Color.white);
            OnGrass(hintCostText, 2.5f);
            Place(hintCostText.rectTransform, 0.5f, 0f, -140, 95, 220, 50);

            undoBtn = MakeButton(root, "Undo", Spr("icon_undo"), 170, Undo);
            Place(undoBtn.GetComponent<RectTransform>(), 0.5f, 0f, 140, 200, 170, 215);
            undoImg = undoBtn.GetComponent<Image>();
            redoBtn = MakeButton(root, "Restart", Spr("icon_restart"), 170, Restart);
            Place(redoBtn.GetComponent<RectTransform>(), 0.5f, 0f, 140, 200, 170, 215);

            winGroup = new GameObject("Win", typeof(RectTransform));
            winGroup.transform.SetParent(root, false);
            Place(winGroup.GetComponent<RectTransform>(), 0.5f, 0f, 0, 0, 10, 10);
            var pill = MakeImage(winGroup.transform, "Pill", Spr("pill_light"), Color.white);
            pill.type = Image.Type.Sliced; pill.raycastTarget = false;
            PlaceAbs(pill.rectTransform, 0.5f, 0f, 0, 405, 260, 80);
            var rcoin = MakeImage(pill.transform, "Coin", Spr("icon_coin"), Color.white);
            rcoin.preserveAspect = true; rcoin.raycastTarget = false;
            PlaceAbs(rcoin.rectTransform, 0f, 0.5f, 62, 4, 64, 64);
            rewardCoinTr = rcoin.transform;
            rewardText = MakeText(pill.transform, "Reward", 48, TextAnchor.MiddleCenter, InkColor);
            Stretch(rewardText.rectTransform);
            rewardText.rectTransform.offsetMin = new Vector2(96, 0);
            var cb = MakeImage(winGroup.transform, "CollectBtn", Spr("pill_green"), Color.white);
            cb.type = Image.Type.Sliced;
            PlaceAbs(cb.rectTransform, 0.5f, 0f, 0, 150, 520, 120);
            collectBtn = cb.gameObject.AddComponent<Button>();
            collectBtn.targetGraphic = cb;
            collectBtn.onClick.AddListener(() => Collect(1));
            Juicy(collectBtn, "click");
            var ct = MakeText(cb.transform, "Label", 64, TextAnchor.MiddleCenter, Color.white);
            ct.text = "Collect";
            Stretch(ct.rectTransform);

            // watch a rewarded ad -> double coins
            var db = MakeImage(winGroup.transform, "DoubleBtn", Spr("pill_orange"), Color.white);
            db.type = Image.Type.Sliced;
            PlaceAbs(db.rectTransform, 0.5f, 0f, 0, 285, 640, 110);
            doubleBtn = db.gameObject.AddComponent<Button>();
            doubleBtn.targetGraphic = db;
            doubleBtn.onClick.AddListener(WatchForDouble);
            Juicy(doubleBtn, "click");
            doubleText = MakeText(db.transform, "Label", 50, TextAnchor.MiddleCenter, Color.white);
            Stretch(doubleText.rectTransform);

            var rb = MakeImage(root, "RetryBtn", Spr("pill_dark"), Color.white);
            rb.type = Image.Type.Sliced;
            Place(rb.rectTransform, 0.5f, 0f, 0, 250, 460, 130); // below the board, where the hint buttons are (they hide on a fail)
            var rbb = rb.gameObject.AddComponent<Button>();
            rbb.targetGraphic = rb;
            rbb.onClick.AddListener(Restart);
            Juicy(rbb, "click");
            var rt2 = MakeText(rb.transform, "Label", 56, TextAnchor.MiddleCenter, Color.white);
            rt2.text = "Retry";
            Stretch(rt2.rectTransform);
            retryObj = rb.gameObject;
            failText = MakeText(root, "FailReason", 42, TextAnchor.MiddleCenter, Color.white);
            failText.horizontalOverflow = HorizontalWrapMode.Wrap;
            failText.verticalOverflow = VerticalWrapMode.Overflow;
            Place(failText.rectTransform, 0.5f, 0f, 0, 470, 860, 200);
            OnGrass(failText, 2f);

            BuildTitleFx(root);

            toastBg = MakeImage(root, "ToastBg", Spr("pill_dark"), new Color(1, 1, 1, 0.95f));
            toastBg.type = Image.Type.Sliced; toastBg.raycastTarget = false;
            Place(toastBg.rectTransform, 0.5f, 0f, 0, 620, 940, 110);
            toastBg.gameObject.SetActive(false);
            toastText = MakeText(root, "Toast", 46, TextAnchor.MiddleCenter, Color.white);
            { var ol = toastText.gameObject.AddComponent<Outline>(); ol.effectColor = new Color(0.05f, 0.05f, 0.12f, 0.95f); ol.effectDistance = new Vector2(3, -3); }
            Place(toastText.rectTransform, 0.5f, 0f, 0, 620, 900, 100);
            toastText.gameObject.SetActive(false);

            BuildMenu(root);
            if (Iap.Owned) ApplyNoAds();
        }

        // ---------- title strokes and win / fail badge ----------

        RectTransform strokeL, strokeR;
        Image badge;
        readonly List<Image> burst = new List<Image>();
        State badgeState = State.Playing;
        string strokeTitle;

        void BuildTitleFx(Transform root)
        {
            var s = Spr("fx_strokes");
            System.Func<string, float, RectTransform> stroke = (name, flip) =>
            {
                var im = MakeImage(root, name, s, Color.white);
                im.raycastTarget = false; im.preserveAspect = true;
                Place(im.rectTransform, 0.5f, 1f, 0, TitleHome, 80, 110);
                im.rectTransform.localScale = new Vector3(flip, 1, 1);
                return im.rectTransform;
            };
            strokeL = stroke("StrokeL", 1f);
            strokeR = stroke("StrokeR", -1f);
            for (int i = 0; i < 8; i++)
            {
                var sp = MakeImage(root, "Burst", Spr("icon_star"), Color.white);
                sp.raycastTarget = false; sp.preserveAspect = true;
                burst.Add(sp);
            }
            badge = MakeImage(root, "Badge", Spr("icon_trophy"), Color.white);
            badge.raycastTarget = false; badge.preserveAspect = true;
            badge.gameObject.SetActive(false); // shown only after a win or a fail
            foreach (var sp in burst) sp.gameObject.SetActive(false);
        }

        void UpdateTitleFx()
        {
            string key = titleText.text + titleText.fontSize;
            bool newTitle = strokeTitle != key, newState = badgeState != state;
            strokeTitle = key; badgeState = state;
            if (!newTitle && !newState) return;

            // yellow strokes on both sides of the title (not on a fail)
            float x = Mathf.Min(titleText.preferredWidth * 0.5f + 48f, 330f);
            foreach (var r in new[] { strokeL, strokeR })
            {
                float side = r == strokeL ? -1f : 1f, flip = -side;
                r.DOKill();
                r.gameObject.SetActive(state != State.Failed);
                r.anchoredPosition = new Vector2(side * x, titleY);
                r.localScale = Vector3.zero; r.localRotation = Quaternion.identity;
                float size = state == State.Won ? 1.1f : 1f;
                var seq = DOTween.Sequence().SetTarget(r);
                seq.Append(r.DOScale(new Vector3(flip * size, size, 1f), 0.4f).SetEase(Ease.OutBack, 3f));
                if (state == State.Won) // keep flashing while the player has won
                    seq.OnComplete(() => r.DOScale(new Vector3(flip * 1.25f, 1.25f, 1f), 0.35f).SetLoops(-1, LoopType.Yoyo).SetEase(Ease.InOutSine));
            }

            if (!newState) return;
            var b = badge.rectTransform;
            b.DOKill();
            foreach (var sp in burst) { sp.rectTransform.DOKill(); sp.DOKill(); sp.gameObject.SetActive(false); }
            badge.gameObject.SetActive(state != State.Playing);
            if (state == State.Playing) return;
            badge.sprite = Spr(state == State.Won ? "icon_trophy" : "icon_fail");
            float badgeY = BadgeY();
            Place(b, 0.5f, 1f, 0, badgeY, BadgeSize(), BadgeSize());
            b.localScale = Vector3.zero; b.localRotation = Quaternion.identity;
            var pop = DOTween.Sequence().SetTarget(b);
            pop.Append(b.DOScale(1f, 0.45f).SetEase(Ease.OutBack, 2.5f));
            if (state == State.Failed)
            {
                pop.Append(b.DOShakeRotation(0.5f, new Vector3(0, 0, 28f), 18, 90f));
                return;
            }
            pop.OnComplete(() => b.DOScale(1.08f, 0.6f).SetLoops(-1, LoopType.Yoyo).SetEase(Ease.InOutSine));
            for (int i = 0; i < burst.Count; i++)
            {
                var sp = burst[i]; var r = sp.rectTransform;
                float a = (i + 0.5f) / burst.Count * Mathf.PI * 2f;
                sp.gameObject.SetActive(true);
                sp.color = Color.white;
                Place(r, 0.5f, 1f, 0, badgeY, 60, 60);
                r.localScale = Vector3.zero;
                var to = new Vector2(Mathf.Cos(a) * 300f, badgeY + Mathf.Sin(a) * 120f);
                var seq = DOTween.Sequence().SetTarget(r).SetLoops(-1);
                seq.AppendInterval(0.2f + (i % 3) * 0.15f);
                seq.Append(DOTween.To(() => r.anchoredPosition, v => r.anchoredPosition = v, to, 0.7f).From(new Vector2(0, badgeY)).SetEase(Ease.OutCubic));
                seq.Join(r.DOScale(1f, 0.3f));
                seq.Append(r.DOScale(0f, 0.35f));
            }
        }

        // ---------- level menu ----------

        GameObject menuPanel, retryObj;
        bool popupOpen;
        RectTransform menuContent;
        ScrollRect menuScroll;
        bool menuOpen;
        Image soundIcon;
        Text toggleLabel;

        const int MenuColumns = 4;

        int MaxLevel() { return Mathf.Max(1, PlayerPrefs.GetInt("maxLevel", 1)); }

        void BuildMenu(Transform root)
        {
            var panel = MakePanel(root, "Menu");
            menuPanel = panel.gameObject;

            var title = MakeText(panel.transform, "Title", 72, TextAnchor.MiddleCenter, InkColor);
            title.text = "Levels";
            title.color = Color.white; OnGrass(title, 4f);
            Place(title.rectTransform, 0.5f, 1f, 0, -120, 600, 100);

            var back = MakeImage(panel.transform, "Back", Spr("icon_back"), Color.white);
            back.preserveAspect = true;
            Place(back.rectTransform, 0f, 1f, 110, -120, 130, 145);
            var bb = back.gameObject.AddComponent<Button>();
            bb.targetGraphic = back; bb.transition = Selectable.Transition.None;
            bb.onClick.AddListener(() => { Fx.Play("undo", 0.8f); CloseMenu(); });

            var gear = MakeImage(panel.transform, "Settings", Spr("icon_settings"), Color.white);
            gear.preserveAspect = true;
            Place(gear.rectTransform, 1f, 1f, -110, -120, 130, 145);
            var sb = gear.gameObject.AddComponent<Button>();
            sb.targetGraphic = gear; sb.transition = Selectable.Transition.None;
            sb.onClick.AddListener(() => { Fx.Play("click"); OpenSettings(); });

            var sv = new GameObject("Scroll", typeof(RectTransform), typeof(ScrollRect));
            sv.transform.SetParent(panel.transform, false);
            var srt = sv.GetComponent<RectTransform>();
            srt.anchorMin = Vector2.zero; srt.anchorMax = Vector2.one;
            srt.offsetMin = new Vector2(40, 40); srt.offsetMax = new Vector2(-40, -250);

            var vp = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D), typeof(CanvasRenderer), typeof(Image));
            vp.transform.SetParent(sv.transform, false);
            Stretch(vp.GetComponent<RectTransform>());
            vp.GetComponent<Image>().color = new Color(0, 0, 0, 0);

            var content = new GameObject("Content", typeof(RectTransform), typeof(GridLayoutGroup), typeof(ContentSizeFitter));
            content.transform.SetParent(vp.transform, false);
            menuContent = content.GetComponent<RectTransform>();
            menuContent.anchorMin = new Vector2(0, 1); menuContent.anchorMax = new Vector2(1, 1);
            menuContent.pivot = new Vector2(0.5f, 1);
            menuContent.offsetMin = Vector2.zero; menuContent.offsetMax = Vector2.zero;
            var grid = content.GetComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(220, 220);
            grid.spacing = new Vector2(24, 24);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = MenuColumns;
            grid.childAlignment = TextAnchor.UpperCenter;
            grid.padding = new RectOffset(0, 0, 10, 40);
            content.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            menuScroll = sv.GetComponent<ScrollRect>();
            menuScroll.content = menuContent;
            menuScroll.viewport = vp.GetComponent<RectTransform>();
            menuScroll.horizontal = false;
            menuScroll.vertical = true;
            menuScroll.movementType = ScrollRect.MovementType.Elastic;
            menuScroll.scrollSensitivity = 40f;

            BuildSettingsPanels(root);
            menuPanel.SetActive(false);
        }

        void OpenMenu()
        {
            if (busy) return;
            menuOpen = true;
            Ads.SetBannerVisible(false);
            foreach (Transform c in menuContent) Destroy(c.gameObject);
            int max = MaxLevel();
            int count = Mathf.Max(7 * MenuColumns, ((max + 11) / MenuColumns + 1) * MenuColumns); // at least a full screen
            for (int n = 1; n <= count; n++)
            {
                int num = n;
                bool locked = n > max, done = n < max;
                bool current = n == level;
                Sprite cs = locked ? Spr("cell_locked") : current ? Spr("cell_current") : Spr("cell_open");
                var cell = MakeImage(menuContent, "Level " + n, cs, Color.white);
                cell.preserveAspect = true;
                if (locked)
                {
                    // tap on a locked level: shake + error sound + vibration
                    var lb = cell.gameObject.AddComponent<Button>();
                    lb.targetGraphic = cell; lb.transition = Selectable.Transition.None;
                    var lt = cell.transform;
                    lb.onClick.AddListener(() =>
                    {
                        Fx.Play("error", 0.9f);
                        Fx.Haptic(Buzz.Failure);
                        Toast("Unlock the previous levels first");
                        lt.DOKill(true);
                        lt.localRotation = Quaternion.identity; lt.localScale = Vector3.one;
                        lt.DOPunchRotation(new Vector3(0, 0, 14f), 0.4f, 16, 0.6f).SetUpdate(true);
                        lt.DOPunchScale(Vector3.one * -0.08f, 0.3f, 8, 0.5f).SetUpdate(true);
                    });
                }
                if (!locked)
                {
                    var t = MakeText(cell.transform, "Num", 76, TextAnchor.MiddleCenter, Color.white);
                    OnGrass(t, 4f); t.GetComponent<Outline>().effectColor = InkColor;
                    t.text = n.ToString();
                    Stretch(t.rectTransform);
                    t.rectTransform.offsetMin = new Vector2(0, 10); // the face sits above the 3D lip
                    if (done)
                    {
                        var ck = MakeImage(cell.transform, "Check", Spr("icon_check"), Color.white);
                        ck.preserveAspect = true; ck.raycastTarget = false;
                        Place(ck.rectTransform, 1f, 1f, -32, -32, 48, 48);
                    }
                    var b = cell.gameObject.AddComponent<Button>();
                    b.targetGraphic = cell; b.transition = Selectable.Transition.None;
                    b.onClick.AddListener(() => { Fx.Play("click"); CloseMenu(); LoadLevel(num); });
                }
            }
            StopScreenTween(menuPanel);
            menuPanel.SetActive(true);
            Canvas.ForceUpdateCanvases();
            {
                // fit the columns into the real screen width (the canvas can be narrower than 1080)
                float vw = ((RectTransform)menuScroll.viewport).rect.width;
                var grid = menuContent.GetComponent<GridLayoutGroup>();
                float cs = Mathf.Min(220f, (vw - (MenuColumns - 1) * 24f - 10f) / MenuColumns);
                grid.cellSize = new Vector2(cs, cs);
                grid.spacing = new Vector2(24, 24);
            }
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(menuContent);
            // Start at the top. Only scroll down when the current level is below the visible rows,
            // and always by whole rows, so no row is cut at the top.
            {
                var grid2 = menuContent.GetComponent<GridLayoutGroup>();
                float rowH = grid2.cellSize.y + grid2.spacing.y;
                float viewH = ((RectTransform)menuScroll.viewport).rect.height;
                int visibleRows = Mathf.Max(1, Mathf.FloorToInt(viewH / rowH));
                int row = (Mathf.Min(level, count) - 1) / MenuColumns;
                int firstRow = Mathf.Max(0, row - (visibleRows - 2));
                float maxY = Mathf.Floor(Mathf.Max(0f, menuContent.rect.height - viewH) / rowH) * rowH; // whole rows only: no cut row at the top
                menuScroll.StopMovement();
                menuContent.anchoredPosition = new Vector2(0f, Mathf.Min(maxY, firstRow * rowH));
            }
            ShowScreen(menuPanel);
        }

        void CloseMenu()
        {
            menuOpen = false;
            Ads.SetBannerVisible(true);
            CloseSettingsPanels();
            HideScreen(menuPanel);
        }

        void Restart()
        {
            if (busy) return;
            ChangeLevel(level);
        }

        void RefreshUI()
        {
            if (levelText == null || ld == null) return;
            levelText.text = "Level " + level;
            coinText.text = shownCoins.ToString();
            hintCostText.text = coins < HintCost ? "Watch ad" : HintCost.ToString();
            string newTitle;
            if (state == State.Won) newTitle = "Checkmate!";
            else if (state == State.Failed) newTitle = stalemate ? "Stalemate!" : "Not checkmate";
            else if (history.Count == 0) newTitle = "Mate in " + ld.moves;
            else newTitle = movesLeft + (movesLeft == 1 ? " move left" : " moves left");
            // long titles, and titles squeezed up beside the buttons by a big board, are smaller
            bool tight = titleY > -460f;
            titleText.fontSize = newTitle.Length > 9 ? (tight ? 66 : 76) : (tight ? 76 : 96);
            if (titleText.text != newTitle)
            {
                titleText.text = newTitle;
                titleText.transform.DOKill(true);
                titleText.transform.localScale = Vector3.one;
                titleText.transform.DOPunchScale(Vector3.one * 0.18f, 0.35f, 6, 0.6f);
                if (state == State.Won) Fx.Play("win"); // together with the "Checkmate!" text, nowhere else
            }
            dim.gameObject.SetActive(state == State.Failed);
            winGroup.SetActive(state == State.Won);
            if (state == State.Won)
            {
                int rw = RewardFor(level, ld);
                rewardText.text = "+" + rw;
                bool canDouble = rw > ReplayReward && !Levels.IsAdmin(level);
                doubleBtn.gameObject.SetActive(canDouble);
                doubleText.text = "Watch ad: +" + (rw * 2);
            }
            bool canHint = state == State.Playing && !busy;
            bool canUndo = history.Count > 0 && state == State.Playing && !busy;
            hintBtn.interactable = canHint; undoBtn.interactable = canUndo;
            hintImg.color = canHint ? Color.white : new Color(1, 1, 1, 0.4f);
            undoImg.color = canUndo ? Color.white : new Color(1, 1, 1, 0.4f);
            hintCostText.gameObject.SetActive(state == State.Playing);
            retryObj.SetActive(state == State.Failed);
            failText.gameObject.SetActive(state == State.Failed);
            failText.text = failReason;
            UpdateTitleFx();
            // Undo only makes sense when the level has more than 1 move. With 1 move: Hint + Restart. Otherwise: Hint + Undo + Restart.
            bool showUndo = ld != null && ld.moves > 1;
            bool tools = state == State.Playing;
            hintBtn.gameObject.SetActive(tools);
            undoBtn.gameObject.SetActive(tools && showUndo);
            redoBtn.gameObject.SetActive(tools);
            float hx = showUndo ? -260f : -140f, rx = showUndo ? 260f : 140f;
            Place(hintBtn.GetComponent<RectTransform>(), 0.5f, 0f, hx, 200, 170, 215);
            Place(hintCostText.rectTransform, 0.5f, 0f, hx, 95, 220, 50);
            Place(undoBtn.GetComponent<RectTransform>(), 0.5f, 0f, 0, 200, 170, 215);
            Place(redoBtn.GetComponent<RectTransform>(), 0.5f, 0f, rx, 200, 170, 215);
        }

        // ---------- ui helpers ----------

        Image MakeImage(Transform parent, string name, Sprite s, Color c)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(parent, false);
            var im = go.GetComponent<Image>();
            im.sprite = s; im.color = c;
            if (s != null && s.name.StartsWith("pill_")) { im.type = Image.Type.Sliced; go.AddComponent<PillFix>(); }
            return im;
        }

        // thick dark outline so white text reads well on the grass
        void OnGrass(Text t, float d)
        {
            var a = t.gameObject.AddComponent<Outline>();
            a.effectColor = OutlineColor; a.effectDistance = new Vector2(d, -d);
            var b = t.gameObject.AddComponent<Shadow>();
            b.effectColor = OutlineColor; b.effectDistance = new Vector2(0, -d * 1.8f);
        }

        static Font gameFont;
        static Font GameFont { get { if (gameFont == null) gameFont = Resources.Load<Font>("Fonts/FredokaOne-Regular"); return gameFont; } }

        Text MakeText(Transform parent, string name, int size, TextAnchor a, Color c)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<Text>();
            t.font = GameFont;
            t.fontSize = size; t.alignment = a; t.color = c;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            return t;
        }

        Button MakeButton(Transform parent, string name, Sprite s, float size, UnityEngine.Events.UnityAction act)
        {
            var im = MakeImage(parent, name, s, Color.white);
            im.preserveAspect = true;
            var b = im.gameObject.AddComponent<Button>();
            b.targetGraphic = im;
            b.transition = Selectable.Transition.None;
            b.onClick.AddListener(act);
            Juicy(b, name == "Menu" ? "menu" : "click");
            return b;
        }

        static void Stretch(RectTransform r)
        {
            r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
            r.offsetMin = Vector2.zero; r.offsetMax = Vector2.zero;
        }

        static void Place(RectTransform r, float ax, float ay, float x, float y, float w, float h)
        {
            r.anchorMin = r.anchorMax = new Vector2(ax, ay);
            r.pivot = new Vector2(0.5f, 0.5f);
            r.anchoredPosition = new Vector2(x, y);
            r.sizeDelta = new Vector2(w, h);
        }

        static void PlaceAbs(RectTransform r, float ax, float ay, float x, float y, float w, float h)
        {
            Place(r, ax, ay, x, y, w, h);
        }

        // ---------- procedural sprites ----------

        static Sprite MakeDisc(int size, float innerFrac, Color col)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false);
            t.wrapMode = TextureWrapMode.Clamp;
            float r = size * 0.5f - 1f, c = size * 0.5f - 0.5f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                    float a = Mathf.Clamp01(r - d + 0.5f);
                    if (innerFrac > 0f) a *= Mathf.Clamp01(d - r * innerFrac + 0.5f);
                    t.SetPixel(x, y, new Color(col.r, col.g, col.b, col.a * a));
                }
            t.Apply();
            return Sprite.Create(t, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }

    }
}
