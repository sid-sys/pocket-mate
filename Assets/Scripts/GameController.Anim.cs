using System.Collections;
using DG.Tweening;
using UnityEngine;

namespace PocketChess
{
    // DOTween animations: piece moves, captures, the falling king and screen changes.
    public partial class GameController
    {
        Sprite sDust;

        // ---------- pieces ----------

        // crouch, lean into an arc towards the target square, land with a squash and a dust ring
        IEnumerator MovePiece(Pc p, int tx, int ty)
        {
            var tr = views[p].transform;
            tr.DOKill(true);
            float s = PScale(p);
            Vector3 to = PiecePos(p, tx, ty);
            float dist = Vector2.Distance(new Vector2(p.x, p.y), new Vector2(tx, ty));
            float time = Mathf.Min(0.48f, 0.26f + 0.04f * dist);
            float lean = Mathf.Clamp((p.x - tx) * 9f, -16f, 16f);
            tr.GetComponent<SpriteRenderer>().sortingOrder = 400;

            var seq = DOTween.Sequence().SetTarget(tr);
            seq.Append(tr.DOScale(new Vector3(s * 1.15f, s * 0.82f, 1f), 0.08f).SetEase(Ease.OutQuad));
            seq.Append(tr.DOLocalJump(to, p.type == PType.Knight ? 0.9f : 0.45f, 1, time).SetEase(Ease.InOutSine));
            seq.Join(tr.DOScale(new Vector3(s * 0.94f, s * 1.14f, 1f), time * 0.5f).SetLoops(2, LoopType.Yoyo));
            seq.Join(tr.DOLocalRotate(new Vector3(0, 0, lean), time * 0.5f).SetLoops(2, LoopType.Yoyo));
            yield return seq.WaitForCompletion();

            tr.localRotation = Quaternion.identity;
            tr.localScale = Vector3.one * s;
            tr.DOPunchScale(new Vector3(0.09f, -0.12f, 0f) * s, 0.28f, 8, 0.5f);
            DustRing(CellPos(tx, ty) + new Vector3(0, PieceBase + 0.1f, 0));
        }

        void DustRing(Vector3 at)
        {
            var go = new GameObject("Dust");
            go.transform.SetParent(boardRoot, false);
            go.transform.localPosition = at;
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sharedMaterial = spriteMat;
            if (sDust == null) sDust = MakeDisc(64, 0.68f, Color.white);
            sr.sprite = sDust;
            sr.color = new Color(1f, 0.97f, 0.85f, 0.85f);
            sr.sortingOrder = 90;
            go.transform.localScale = new Vector3(0.3f, 0.12f, 1f);
            go.transform.DOScale(new Vector3(1.35f, 0.55f, 1f), 0.35f).SetEase(Ease.OutCubic);
            DOTween.To(() => sr.color.a, a => { var c = sr.color; c.a = a; sr.color = c; }, 0f, 0.35f)
                .SetTarget(go.transform).OnComplete(() => Destroy(go));
        }

        // the captured piece is knocked up, spins and shrinks away
        IEnumerator KnockOut(Pc p)
        {
            var cv = views[p];
            var tr = cv.transform;
            tr.DOKill();
            cv.GetComponent<SpriteRenderer>().sortingOrder = 390;
            float side = p.x < board.w * 0.5f ? -1f : 1f;
            var seq = DOTween.Sequence().SetTarget(tr);
            seq.Append(tr.DOLocalJump(tr.localPosition + new Vector3(side * 0.7f, 0.2f, 0), 0.7f, 1, 0.32f));
            seq.Join(tr.DOLocalRotate(new Vector3(0, 0, -side * 300f), 0.32f, RotateMode.FastBeyond360));
            seq.Join(tr.DOScale(0f, 0.32f).SetEase(Ease.InCubic));
            yield return seq.WaitForCompletion();
            cv.SetActive(false);
        }

        // checkmate: the king trembles, tips over its foot, hits the board and bounces
        IEnumerator KingFall(Pc k)
        {
            var tr = views[k].transform;
            tr.DOKill(true);
            var sr = tr.GetComponent<SpriteRenderer>();
            sr.sortingOrder = 380;
            float s = PScale(k);
            float halfH = sr.sprite.bounds.size.y * s * 0.5f, halfW = sr.sprite.bounds.size.x * s * 0.3f;
            float side = k.x > (board.w - 1) * 0.5f ? -1f : 1f; // falls towards the middle, so it stays on screen
            Vector3 start = tr.localPosition;
            Vector3 foot = start + new Vector3(side * halfW, -halfH, 0);

            float angle = 0f;
            System.Action<float> tip = a =>
            {
                angle = a;
                var q = Quaternion.Euler(0, 0, a);
                tr.localRotation = q;
                tr.localPosition = foot + q * (start - foot);
            };

            var seq = DOTween.Sequence().SetTarget(tr);
            seq.Append(tr.DOShakeRotation(0.45f, new Vector3(0, 0, 16f), 22, 0f, false));
            seq.Append(DOTween.To(() => angle, v => tip(v), -side * 86f, 0.38f).SetEase(Ease.InCubic));
            seq.AppendCallback(() =>
            {
                Shake(0.2f, 0.3f);
                Fx.Haptic(Buzz.Medium);
                DustRing(foot + new Vector3(side * halfH, 0, 0));
            });
            seq.Append(DOTween.To(() => angle, v => tip(v), -side * 68f, 0.14f).SetEase(Ease.OutQuad));
            seq.Append(DOTween.To(() => angle, v => tip(v), -side * 86f, 0.32f).SetEase(Ease.OutBounce));
            yield return seq.WaitForCompletion();
        }

        // ---------- screen changes ----------

        static CanvasGroup Group(GameObject go)
        {
            var g = go.GetComponent<CanvasGroup>();
            return g != null ? g : go.AddComponent<CanvasGroup>();
        }

        static void StopScreenTween(GameObject panel)
        {
            panel.transform.DOKill();
            var g = Group(panel);
            g.DOKill();
            g.alpha = 1f; g.interactable = true;
            ((RectTransform)panel.transform).anchoredPosition = Vector2.zero;
            panel.transform.localScale = Vector3.one;
        }

        // a full screen slides in from the right
        void ShowScreen(GameObject panel)
        {
            StopScreenTween(panel);
            panel.SetActive(true);
            var rt = (RectTransform)panel.transform;
            var g = Group(panel);
            float x = 420f;
            rt.anchoredPosition = new Vector2(x, 0);
            g.alpha = 0f;
            DOTween.To(() => x, v => { x = v; rt.anchoredPosition = new Vector2(v, 0); }, 0f, 0.32f).SetEase(Ease.OutCubic).SetTarget(rt);
            DOTween.To(() => g.alpha, v => g.alpha = v, 1f, 0.22f).SetTarget(g);
        }

        // ...and slides back out
        void HideScreen(GameObject panel)
        {
            if (!panel.activeSelf) return;
            StopScreenTween(panel);
            var rt = (RectTransform)panel.transform;
            var g = Group(panel);
            g.interactable = false;
            float x = 0f;
            DOTween.To(() => x, v => { x = v; rt.anchoredPosition = new Vector2(v, 0); }, 420f, 0.25f).SetEase(Ease.InCubic).SetTarget(rt);
            DOTween.To(() => g.alpha, v => g.alpha = v, 0f, 0.25f).SetEase(Ease.InQuad).SetTarget(g)
                .OnComplete(() => { panel.SetActive(false); StopScreenTween(panel); });
        }

        // popups shrink and fade away
        void HidePopup(GameObject panel)
        {
            if (!panel.activeSelf) return;
            StopScreenTween(panel);
            var g = Group(panel);
            g.interactable = false;
            panel.transform.DOScale(0.92f, 0.18f).SetEase(Ease.InQuad);
            DOTween.To(() => g.alpha, v => g.alpha = v, 0f, 0.18f).SetTarget(g)
                .OnComplete(() => { panel.SetActive(false); StopScreenTween(panel); });
        }

        // next level / retry: the old board slides out to the left, the new one comes in from the right
        void ChangeLevel(int n)
        {
            busy = true;
            winGroup.SetActive(false); // no second tap on Collect / Retry while the board leaves
            retryObj.SetActive(false);
            float away = cam.orthographicSize * cam.aspect * 2f + 1f;
            boardRoot.DOKill();
            var seq = DOTween.Sequence().SetTarget(boardRoot);
            seq.Append(boardRoot.DOMoveX(-away, 0.25f).SetEase(Ease.InCubic));
            seq.AppendCallback(() =>
            {
                boardRoot.position = new Vector3(away, boardRoot.position.y, 0);
                LoadLevel(n);
            });
            seq.Append(boardRoot.DOMoveX(0f, 0.35f).SetEase(Ease.OutCubic));
        }
    }
}
