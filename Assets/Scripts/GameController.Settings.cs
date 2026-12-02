using System.Linq;
using UnityEngine.Purchasing;
using System;
using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PocketChess
{
    // Settings screen, How to Play, hidden Sound Lab (7 taps on "Settings" + code), Remove Ads popup.
    public partial class GameController
    {
        const string LabCode = "1996";

        static bool labUnlocked; // lives only while the game runs; hidden again on exit

        GameObject settingsPanel, howPanel, keypadPanel, labPanel, pickPanel, adsPanel, hintPanel;
        Text hintAsk, hintInfo;
        Text soundRowText, hapticRowText, keypadDisplay, keypadMsg, pickTitle;
        GameObject howRow, privacyRow, labRow, testRow, testPanel;
        RectTransform labContent, pickContent;
        string keypadCode = "";
        int titleTaps;
        float lastTitleTap;
        string pickAction;
        AudioClip[] labClips;

        // ---------- small helpers ----------

        Image MakePanel(Transform root, string name, Color c)
        {
            var im = MakeImage(root, name, null, c);
            Stretch(im.rectTransform);
            im.raycastTarget = true;
            return im;
        }

        // full screen with the grass picture behind it
        Image MakePanel(Transform root, string name)
        {
            var im = MakePanel(root, name, GrassColor);
            var s = Spr("background");
            var pic = MakeImage(im.transform, "Grass", s, Color.white);
            pic.raycastTarget = false;
            Stretch(pic.rectTransform);
            var fit = pic.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectRatio = s.rect.width / s.rect.height;
            fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            return im;
        }

        // cream box with a wooden border
        Image MakeBox(Transform parent, string name)
        {
            var im = MakeImage(parent, name, Spr("panel_box"), Color.white);
            im.type = Image.Type.Sliced;
            im.pixelsPerUnitMultiplier = 1.2f;
            return im;
        }

        Button MakeBackButton(Transform parent, UnityAction act)
        {
            var back = MakeImage(parent, "Back", Spr("icon_back"), Color.white);
            back.preserveAspect = true;
            Place(back.rectTransform, 0f, 1f, 110, -120, 130, 145);
            var b = back.gameObject.AddComponent<Button>();
            b.targetGraphic = back; b.transition = Selectable.Transition.None;
            b.onClick.AddListener(() => { Fx.Play("undo", 0.8f); act(); });
            return b;
        }

        Text MakeTitle(Transform parent, string text)
        {
            var t = MakeText(parent, "Title", 72, TextAnchor.MiddleCenter, Color.white);
            OnGrass(t, 4f);
            t.text = text;
            Place(t.rectTransform, 0.5f, 1f, 0, -120, 600, 100);
            return t;
        }

        Button MakeRow(Transform parent, string label, float y, bool dark, UnityAction act, out Text txt, float w = 820, float h = 140)
        {
            var im = MakeImage(parent, label, Spr(dark ? "pill_dark" : "pill_light"), Color.white);
            im.type = Image.Type.Sliced;
            Place(im.rectTransform, 0.5f, 1f, 0, y, w, h);
            var b = im.gameObject.AddComponent<Button>();
            b.targetGraphic = im; b.transition = Selectable.Transition.None;
            b.onClick.AddListener(act);
            Juicy(b, "click");
            txt = MakeText(im.transform, "L", 52, TextAnchor.MiddleCenter, dark ? Color.white : InkColor);
            txt.text = label;
            Stretch(txt.rectTransform);
            return b;
        }

        Button MakeSmallButton(Transform parent, string label, float x, float w, bool dark, UnityAction act)
        {
            var im = MakeImage(parent, label, Spr(dark ? "pill_dark" : "pill_light"), Color.white);
            im.type = Image.Type.Sliced;
            Place(im.rectTransform, 1f, 0.5f, x, 0, w, 90);
            var b = im.gameObject.AddComponent<Button>();
            b.targetGraphic = im; b.transition = Selectable.Transition.None;
            b.onClick.AddListener(act);
            var t = MakeText(im.transform, "L", 34, TextAnchor.MiddleCenter, dark ? Color.white : InkColor);
            t.text = label;
            Stretch(t.rectTransform);
            return b;
        }

        RectTransform MakeScroll(Transform parent, float topOffset)
        {
            var sv = new GameObject("Scroll", typeof(RectTransform), typeof(ScrollRect));
            sv.transform.SetParent(parent, false);
            var srt = sv.GetComponent<RectTransform>();
            srt.anchorMin = Vector2.zero; srt.anchorMax = Vector2.one;
            srt.offsetMin = new Vector2(40, 40); srt.offsetMax = new Vector2(-40, -topOffset);

            var vp = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D), typeof(CanvasRenderer), typeof(Image));
            vp.transform.SetParent(sv.transform, false);
            Stretch(vp.GetComponent<RectTransform>());
            vp.GetComponent<Image>().color = new Color(0, 0, 0, 0);

            var content = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            content.transform.SetParent(vp.transform, false);
            var crt = content.GetComponent<RectTransform>();
            crt.anchorMin = new Vector2(0, 1); crt.anchorMax = new Vector2(1, 1);
            crt.pivot = new Vector2(0.5f, 1);
            crt.offsetMin = Vector2.zero; crt.offsetMax = Vector2.zero;
            var vlg = content.GetComponent<VerticalLayoutGroup>();
            vlg.childControlWidth = true; vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true; vlg.childForceExpandHeight = false;
            vlg.spacing = 16;
            vlg.padding = new RectOffset(20, 20, 10, 60);
            content.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var sr = sv.GetComponent<ScrollRect>();
            sr.content = crt; sr.viewport = vp.GetComponent<RectTransform>();
            sr.horizontal = false; sr.vertical = true;
            sr.movementType = ScrollRect.MovementType.Elastic;
            sr.scrollSensitivity = 40f;
            return crt;
        }

        Text AddBodyText(RectTransform content, string text, int size, bool bold)
        {
            var t = MakeText(content, "Text", size, TextAnchor.UpperLeft, InkColor);
            if (!bold) t.color = new Color(InkColor.r, InkColor.g, InkColor.b, 0.9f);
            t.lineSpacing = 1.2f;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.text = text;
            return t;
        }

        // ---------- build ----------

        void BuildSettingsPanels(Transform root)
        {
            // Settings
            var sp = MakePanel(root, "SettingsPanel");
            settingsPanel = sp.gameObject;
            var st = MakeTitle(sp.transform, "Settings");
            st.raycastTarget = true; // 7 taps on this title open the secret code box
            var stb = st.gameObject.AddComponent<Button>();
            stb.targetGraphic = st; stb.transition = Selectable.Transition.None;
            stb.onClick.AddListener(OnSettingsTitleTap);
            MakeBackButton(sp.transform, () => HideScreen(settingsPanel));

            MakeRow(sp.transform, "Sound", -330, true, () =>
            {
                bool on = Fx.ToggleSound();
                if (on) Fx.Play("click");
                RefreshSettingsTexts();
            }, out soundRowText);
            MakeRow(sp.transform, "Vibration", -490, true, () =>
            {
                bool on = Fx.ToggleHaptic();
                if (on) Fx.Haptic(Buzz.Medium);
                Fx.Play("click");
                RefreshSettingsTexts();
            }, out hapticRowText);
            Text tmp;
            howRow = MakeRow(sp.transform, "How to Play", -650, false, () => { ShowScreen(howPanel); }, out tmp).gameObject;
            privacyRow = MakeRow(sp.transform, "Privacy Choices", -810, false,
                () => Ads.ShowPrivacyChoices(() => { Fx.Play("error"); Toast("Could not open. Try later"); }), out tmp).gameObject;
            var labBtn = MakeRow(sp.transform, "Sound Lab", -810, false, OpenLab, out tmp);
            labRow = labBtn.gameObject;
            testRow = MakeRow(sp.transform, "Test Levels", -970, false, OpenTestLevels, out tmp).gameObject;
            settingsPanel.SetActive(false);

            BuildHowToPlay(root);
            BuildKeypad(root);
            BuildLab(root);
            BuildTestLevels(root);
            BuildAdsPopup(root);
            BuildHintConfirm(root);
        }

        void OpenSettings()
        {
            RefreshSettingsTexts();
            labRow.SetActive(labUnlocked);
            testRow.SetActive(labUnlocked);
            privacyRow.SetActive(Ads.PrivacyButtonNeeded);
            titleTaps = 0;
            CenterSettingsRows();
            ShowScreen(settingsPanel);
        }

        // the visible rows sit as one group in the middle of the screen
        void CenterSettingsRows()
        {
            var rows = new[] { soundRowText.transform.parent.gameObject, hapticRowText.transform.parent.gameObject, howRow, privacyRow, labRow, testRow };
            int count = rows.Count(r => r.activeSelf), i = 0;
            foreach (var r in rows)
            {
                if (!r.activeSelf) continue;
                Place((RectTransform)r.transform, 0.5f, 0.5f, 0, ((count - 1) * 0.5f - i++) * 170f, 820, 140);
            }
        }

        void CloseSettingsPanels()
        {
            if (settingsPanel != null) settingsPanel.SetActive(false);
            if (howPanel != null) howPanel.SetActive(false);
            if (keypadPanel != null) keypadPanel.SetActive(false);
            if (labPanel != null) labPanel.SetActive(false);
            if (pickPanel != null) pickPanel.SetActive(false);
            if (testPanel != null) testPanel.SetActive(false);
            if (hintPanel != null && hintPanel.activeSelf) CloseHintConfirm();
        }

        void RefreshSettingsTexts()
        {
            soundRowText.text = "Sound: " + (Fx.SoundOn ? "ON" : "OFF");
            hapticRowText.text = "Vibration: " + (Fx.HapticOn ? "ON" : "OFF");
        }

        void OnSettingsTitleTap()
        {
            float now = Time.unscaledTime;
            if (now - lastTitleTap > 1.5f) titleTaps = 0;
            lastTitleTap = now;
            titleTaps++;
            if (titleTaps >= 7) { titleTaps = 0; OpenKeypad(); }
        }

        // ---------- how to play ----------

        const string HowGoal = "Checkmate the black king in the number of moves shown at the top of the screen.\nYou play white. Black answers each of your moves, like real chess.";
        const string HowSteps = "1. Tap a white piece.\n2. Blue squares show where it can go. A red ring shows a piece it can capture.\n3. Tap a blue square or a ring to move there.\n4. Finish before the moves run out. If you run out, tap Retry, or use Undo.\n5. The bulb gives a hint. It costs 100 coins, or you can watch a short ad.";
        const string HowCheck = "A king is in check when an enemy piece could capture it on the next move.\nCheckmate means the king is in check and has no way out: it cannot move to a safe square, and nothing can block or capture the attacker.";
        const string HowPieces = "King: moves 1 square in any direction.\n\nQueen: moves any distance in a straight line or a diagonal line.\n\nRook: moves any distance up, down, left or right.\n\nBishop: moves any distance on diagonals.\n\nKnight: moves in an L shape: 2 squares one way and 1 square to the side. It can jump over other pieces.\n\nPawn: moves 1 square forward (up). It captures 1 square diagonally forward. It never moves backward. At the far row it becomes a queen.";
        const string HowOther = "You capture an enemy piece by moving onto its square.\nPieces cannot jump over other pieces. Only the knight can jump.\nYou cannot move your own king into danger.\nBlack pieces also block your way, so plan around them.";

        void BuildHowToPlay(Transform root)
        {
            var hp = MakePanel(root, "HowPanel");
            howPanel = hp.gameObject;
            MakeTitle(hp.transform, "How to Play");
            MakeBackButton(hp.transform, () => HideScreen(howPanel));
            var paper = MakeBox(hp.transform, "Paper");
            Stretch(paper.rectTransform);
            paper.rectTransform.offsetMin = new Vector2(30, 30); paper.rectTransform.offsetMax = new Vector2(-30, -230);
            var content = MakeScroll(hp.transform, 270);
            content.GetComponent<VerticalLayoutGroup>().padding = new RectOffset(30, 30, 10, 60);
            var hs = (RectTransform)content.parent.parent;
            hs.offsetMin = new Vector2(55, 65); hs.offsetMax = new Vector2(-55, -260); // stay inside the wooden border
            AddBodyText(content, "THE GOAL", 52, true);
            AddBodyText(content, HowGoal, 42, false);
            AddBodyText(content, "HOW TO PLAY", 52, true);
            AddBodyText(content, HowSteps, 42, false);
            AddBodyText(content, "WHAT IS CHECKMATE?", 52, true);
            AddBodyText(content, HowCheck, 42, false);
            AddBodyText(content, "HOW PIECES MOVE", 52, true);
            AddBodyText(content, HowPieces, 42, false);
            AddBodyText(content, "OTHER RULES", 52, true);
            AddBodyText(content, HowOther, 42, false);
            howPanel.SetActive(false);
        }

        // ---------- secret code box ----------

        void BuildKeypad(Transform root)
        {
            var kp = MakePanel(root, "KeypadPanel", new Color(0, 0, 0, 0.6f));
            keypadPanel = kp.gameObject;
            var box = MakeBox(kp.transform, "Box");
            Place(box.rectTransform, 0.5f, 0.5f, 0, 0, 820, 1180);

            var title = MakeText(box.transform, "T", 52, TextAnchor.MiddleCenter, InkColor);
            title.text = "Enter code";
            Place(title.rectTransform, 0.5f, 1f, 0, -80, 700, 80);

            var dispBg = MakeImage(box.transform, "Disp", Spr("pill_dark"), Color.white);
            dispBg.type = Image.Type.Sliced;
            Place(dispBg.rectTransform, 0.5f, 1f, 0, -210, 640, 130);
            keypadDisplay = MakeText(dispBg.transform, "D", 72, TextAnchor.MiddleCenter, Color.white);
            Stretch(keypadDisplay.rectTransform);

            keypadMsg = MakeText(box.transform, "Msg", 38, TextAnchor.MiddleCenter, new Color(0.75f, 0.1f, 0.1f));
            Place(keypadMsg.rectTransform, 0.5f, 1f, 0, -320, 700, 50);

            string[] keys = { "1", "2", "3", "4", "5", "6", "7", "8", "9", "C", "0", "OK" };
            for (int i = 0; i < keys.Length; i++)
            {
                string k = keys[i];
                int col = i % 3, row = i / 3;
                var im = MakeImage(box.transform, "Key" + k, Spr(k == "OK" ? "pill_dark" : "pill_light"), Color.white);
                im.type = Image.Type.Sliced;
                Place(im.rectTransform, 0.5f, 1f, (col - 1) * 240, -430 - row * 150, 210, 125);
                var b = im.gameObject.AddComponent<Button>();
                b.targetGraphic = im; b.transition = Selectable.Transition.None;
                b.onClick.AddListener(() => OnKey(k));
                Juicy(b, "click");
                var t = MakeText(im.transform, "L", 56, TextAnchor.MiddleCenter, k == "OK" ? Color.white : InkColor);
                t.text = k;
                Stretch(t.rectTransform);
            }
            Text tmp;
            MakeRow(box.transform, "Cancel", -1060, false, () => { keypadPanel.SetActive(false); }, out tmp, 400, 100);
            keypadPanel.SetActive(false);
        }

        void OpenKeypad()
        {
            keypadCode = "";
            keypadMsg.text = "";
            RefreshKeypadDisplay();
            keypadPanel.SetActive(true);
            keypadPanel.transform.SetAsLastSibling();
        }

        void RefreshKeypadDisplay()
        {
            string s = "";
            for (int i = 0; i < keypadCode.Length; i++) s += "*";
            keypadDisplay.text = s;
        }

        void OnKey(string k)
        {
            keypadMsg.text = "";
            if (k == "C") keypadCode = "";
            else if (k == "OK")
            {
                if (keypadCode == LabCode)
                {
                    labUnlocked = true;
                    keypadPanel.SetActive(false);
                    labRow.SetActive(true);
                    testRow.SetActive(true);
                    CenterSettingsRows();
                    Fx.Play("click");
                    return;
                }
                keypadMsg.text = "Wrong code";
                keypadCode = "";
                Fx.Play("error");
                keypadDisplay.transform.parent.DOKill(true);
                keypadDisplay.transform.parent.DOShakePosition(0.3f, new Vector3(30, 0, 0), 20, 90f, false, true);
            }
            else if (keypadCode.Length < 6) keypadCode += k;
            RefreshKeypadDisplay();
        }

        // ---------- sound lab (admin only) ----------

        void BuildLab(Transform root)
        {
            var lp = MakePanel(root, "LabPanel");
            labPanel = lp.gameObject;
            MakeTitle(lp.transform, "Sound Lab");
            MakeBackButton(lp.transform, () => HideScreen(labPanel));
            var note = MakeText(lp.transform, "Note", 34, TextAnchor.MiddleCenter, Color.white); OnGrass(note, 2f);
            note.text = "Pick which sound each action plays";
            Place(note.rectTransform, 0.5f, 1f, 0, -230, 900, 50);
            Text tmp;
            MakeRow(lp.transform, "Reset all to default", -330, true, () => { Fx.ResetClips(); RefreshLab(); }, out tmp, 700, 110);
            Text tmp2;
            MakeRow(lp.transform, "Browse and test all sounds", -450, false, () => OpenPick(null), out tmp2, 820, 110);
            tmp2.fontSize = 40;
            labContent = MakeScroll(lp.transform, 540);

            var pp = MakePanel(root, "PickPanel");
            pickPanel = pp.gameObject;
            pickTitle = MakeTitle(pp.transform, "Pick sound");
            MakeBackButton(pp.transform, () => HideScreen(pickPanel));
            pickContent = MakeScroll(pp.transform, 330);
            Text catTxt;
            MakeRow(pp.transform, "Category", -250, true, NextCategory, out catTxt, 820, 90);
            catTxt.fontSize = 40;
            pickCatText = catTxt;
            // pages instead of scrolling: Prev / page number / Next at the bottom
            var pscroll = pickContent.GetComponentInParent<ScrollRect>();
            pscroll.enabled = false;
            ((RectTransform)pscroll.transform).offsetMin = new Vector2(40, 190);
            Action<string, float, int> nav = (label, x, dir) =>
            {
                var im = MakeImage(pp.transform, "Nav" + label, Spr("pill_dark"), Color.white);
                im.type = Image.Type.Sliced;
                Place(im.rectTransform, 0.5f, 0f, x, 95, 250, 110);
                var b = im.gameObject.AddComponent<Button>();
                b.targetGraphic = im; b.transition = Selectable.Transition.None;
                b.onClick.AddListener(() => PickPage(dir));
                var t = MakeText(im.transform, "L", 46, TextAnchor.MiddleCenter, Color.white);
                t.text = label; Stretch(t.rectTransform);
            };
            nav("< Prev", -300, -1);
            nav("Next >", 300, 1);
            pickPageText = MakeText(pp.transform, "PageNo", 44, TextAnchor.MiddleCenter, Color.white); OnGrass(pickPageText, 2.5f);
            Place(pickPageText.rectTransform, 0.5f, 0f, 0, 95, 340, 90);
            labPanel.SetActive(false);
            pickPanel.SetActive(false);
        }

        void OpenLab()
        {
            if (!labUnlocked) return;
            RefreshLab();
            ShowScreen(labPanel);
        }

        void RefreshLab()
        {
            foreach (Transform c in labContent) Destroy(c.gameObject);
            foreach (var a in Fx.Actions)
            {
                string action = a;
                string cur = Fx.ClipNameFor(action);
                if (string.IsNullOrEmpty(cur) || cur == "(default)") cur = "(default)";
                var row = MakeImage(labContent, "Row " + action, Spr("pill_light"), Color.white);
                row.type = Image.Type.Sliced;
                var le = row.gameObject.AddComponent<LayoutElement>();
                le.preferredHeight = 150; le.minHeight = 150;
                var t = MakeText(row.transform, "L", 44, TextAnchor.MiddleLeft, InkColor);
                t.supportRichText = true;
                t.horizontalOverflow = HorizontalWrapMode.Wrap;
                t.text = action.ToUpper() + "\n<size=26><color=#555555>" + cur + "</color></size>";
                Place(t.rectTransform, 0f, 0.5f, 360, 0, 560, 140);
                MakeSmallButton(row.transform, "Play", -330, 150, true, () => Fx.Play(action));
                MakeSmallButton(row.transform, "Change", -130, 190, true, () => OpenPick(action));
            }
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(labContent);
        }

        const int PickPerPage = 8;
        int pickPage;
        Text pickPageText;

        // action == null: browse mode, only listen (no Use button)
        void OpenPick(string action)
        {
            pickAction = action;
            pickTitle.text = action == null ? "ALL SOUNDS" : action.ToUpper();
            if (labClips == null)
            {
                labClips = Resources.LoadAll<AudioClip>("AudioLab");
                Array.Sort(labClips, (x, y) => string.CompareOrdinal(x.name, y.name));
            }
            pickCat = 0;
            RebuildPickList();
            pickPage = 0;
            ShowPickPage();
            pickPanel.transform.SetAsLastSibling();
            ShowScreen(pickPanel);
        }

        static readonly string[] SoundCats = { "All", "Click", "Menu", "Swoosh", "Pop", "Cute", "Coin / Point", "Win", "Fail / No", "Jump" };
        int pickCat;
        Text pickCatText;
        readonly List<AudioClip> pickList = new List<AudioClip>();

        static int SoundCategory(string n)
        {
            string s = n.ToLower();
            if (s.Contains("click")) return 1;
            if (s.Contains("menue")) return 2;
            if (s.Contains("swoosh")) return 3;
            if (s.Contains("blup") || s.Contains("wup") || s.Contains("pops") || s.Contains("bubbles")) return 4;
            if (s.Contains("cute") || s.Contains("peep")) return 5;
            if (s.Contains("coin") || s.Contains("point") || s.Contains("bing") || s.Contains("bling")) return 6;
            if (s.Contains("win")) return 7;
            if (s.Contains("fail") || s.Contains("loose") || s.Contains("_no")) return 8;
            if (s.Contains("jump")) return 9;
            return 5;
        }

        void RebuildPickList()
        {
            pickList.Clear();
            foreach (var c in labClips) if (pickCat == 0 || SoundCategory(c.name) == pickCat) pickList.Add(c);
            pickCatText.text = "Category: " + SoundCats[pickCat] + " (" + pickList.Count + ")";
        }

        void NextCategory()
        {
            pickCat = (pickCat + 1) % SoundCats.Length;
            RebuildPickList();
            pickPage = 0;
            ShowPickPage();
        }

        void PickPage(int dir)
        {
            int pages = Mathf.Max(1, Mathf.CeilToInt(PickTotal() / (float)PickPerPage));
            pickPage = (pickPage + dir + pages) % pages; // wraps around
            ShowPickPage();
        }

        // item 0 is "(default sound)" when choosing, otherwise only clips
        int PickTotal() { return pickList.Count + (pickAction != null && pickCat == 0 ? 1 : 0); }

        void ShowPickPage()
        {
            int pages = Mathf.Max(1, Mathf.CeilToInt(PickTotal() / (float)PickPerPage));
            foreach (Transform c in pickContent) Destroy(c.gameObject);
            int off = pickAction != null && pickCat == 0 ? 1 : 0;
            for (int i = pickPage * PickPerPage; i < Mathf.Min(PickTotal(), (pickPage + 1) * PickPerPage); i++)
            {
                if (i < off) AddPickRow("(default sound)", null);
                else AddPickRow(pickList[i - off].name, pickList[i - off]);
            }
            pickPageText.text = (pickPage + 1) + " / " + pages;
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(pickContent);
        }

        void AddPickRow(string label, AudioClip clip)
        {
            var row = MakeImage(pickContent, "Row " + label, Spr("pill_light"), Color.white);
            row.type = Image.Type.Sliced;
            var le = row.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = 120; le.minHeight = 120;
            var t = MakeText(row.transform, "L", 30, TextAnchor.MiddleLeft, InkColor);
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.text = label;
            Place(t.rectTransform, 0f, 0.5f, 360, 0, 600, 110);
            if (clip != null) MakeSmallButton(row.transform, "Play", -290, 140, true, () => Fx.PreviewClip(clip));
            if (pickAction != null) MakeSmallButton(row.transform, "Use", -120, 140, true, () =>
            {
                Fx.SetClipFor(pickAction, clip == null ? "" : clip.name);
                if (clip != null) Fx.PreviewClip(clip); else Fx.Play(pickAction);
                HideScreen(pickPanel);
                RefreshLab();
            });
        }

        // ---------- test levels (admin only): big boards, many pieces ----------

        void BuildTestLevels(Transform root)
        {
            var tp = MakePanel(root, "TestPanel");
            testPanel = tp.gameObject;
            MakeTitle(tp.transform, "Test Levels");
            MakeBackButton(tp.transform, () => HideScreen(testPanel));
            var note = MakeText(tp.transform, "Note", 34, TextAnchor.MiddleCenter, Color.white); OnGrass(note, 2f);
            note.text = "Admin only. Does not change your saved progress.";
            Place(note.rectTransform, 0.5f, 1f, 0, -230, 940, 50);
            var content = MakeScroll(tp.transform, 300);
            for (int i = 0; i < Levels.AdminNames.Length; i++)
            {
                int num = Levels.AdminBase + 1 + i;
                var row = MakeImage(content, "Row " + num, Spr("pill_light"), Color.white);
                row.type = Image.Type.Sliced;
                var le = row.gameObject.AddComponent<LayoutElement>();
                le.preferredHeight = 140; le.minHeight = 140;
                var t = MakeText(row.transform, "L", 36, TextAnchor.MiddleLeft, InkColor);
                t.horizontalOverflow = HorizontalWrapMode.Wrap;
                t.text = Levels.AdminNames[i];
                Place(t.rectTransform, 0f, 0.5f, 400, 0, 640, 130);
                MakeSmallButton(row.transform, "Play", -150, 190, true, () =>
                {
                    testPanel.SetActive(false);
                    CloseMenu();
                    LoadLevel(num);
                });
            }
            testPanel.SetActive(false);
        }

        void OpenTestLevels()
        {
            if (!labUnlocked) return;
            testPanel.transform.SetAsLastSibling();
            ShowScreen(testPanel);
        }

        // ---------- remove ads popup ----------

        Text adsPriceText;
        GameObject bannerPlaceholder;

        void BuildAdsPopup(Transform root)
        {
            var ap = MakePanel(root, "AdsPopup", new Color(0, 0, 0, 0.55f));
            adsPanel = ap.gameObject;
            var close = adsPanel.AddComponent<Button>();
            close.targetGraphic = ap; close.transition = Selectable.Transition.None;
            close.onClick.AddListener(() => { Fx.Play("undo", 0.7f); CloseRemoveAds(); });
            var box = MakeBox(ap.transform, "Box"); // taps on the box do not close the popup
            Place(box.rectTransform, 0.5f, 0.5f, 0, 0, 760, 730);
            var ico = MakeImage(box.transform, "Ico", Spr("icon_noads"), Color.white);
            ico.preserveAspect = true; ico.raycastTarget = false;
            Place(ico.rectTransform, 0.5f, 1f, 0, -170, 220, 220);
            var t1 = MakeText(box.transform, "T1", 64, TextAnchor.MiddleCenter, InkColor);
            t1.text = "Remove Ads";
            Place(t1.rectTransform, 0.5f, 1f, 0, -345, 700, 90);

            // the price is the buy button
            var buy = MakeImage(box.transform, "Buy", Spr("pill_green"), Color.white);
            Place(buy.rectTransform, 0.5f, 1f, 0, -480, 460, 140);
            var bb = buy.gameObject.AddComponent<Button>();
            bb.targetGraphic = buy; bb.transition = Selectable.Transition.None;
            bb.onClick.AddListener(Iap.Buy);
            Juicy(bb, "click");
            adsPriceText = MakeText(buy.transform, "Price", 76, TextAnchor.MiddleCenter, Color.white);
            Stretch(adsPriceText.rectTransform);

            // restore link
            var linkColor = new Color(0.05f, 0.4f, 0.85f);
            var hit = MakeImage(box.transform, "Restore", null, new Color(0, 0, 0, 0));
            Place(hit.rectTransform, 0.5f, 1f, 0, -615, 520, 90);
            var rb = hit.gameObject.AddComponent<Button>();
            rb.targetGraphic = hit; rb.transition = Selectable.Transition.None;
            rb.onClick.AddListener(Iap.Restore);
            Juicy(rb, "click");
            var rt = MakeText(hit.transform, "L", 46, TextAnchor.MiddleCenter, linkColor);
            rt.text = "Restore Purchase";
            Stretch(rt.rectTransform);
            var line = MakeImage(hit.transform, "Line", null, linkColor);
            line.raycastTarget = false;
            Place(line.rectTransform, 0.5f, 0.5f, 0, -30, rt.preferredWidth, 4);

            Iap.OnMessage = ShowStoreMessage;
            Iap.OnOwned = ApplyNoAds;
            Iap.Init();
            adsPanel.SetActive(false);
        }

        void ShowStoreMessage(string message, bool bad)
        {
            if (bad) Fx.Play("error");
            Toast(message); // every store answer is a message on screen
            if (!bad && Iap.Owned) CloseRemoveAdsSoon();
        }

        // called once the player owns "Remove Ads"
        void ApplyNoAds()
        {
            Ads.RemoveAds();
            noAdsBtn.gameObject.SetActive(false);
            if (bannerPlaceholder != null) bannerPlaceholder.SetActive(false);
            ((RectTransform)uiRoot).offsetMin = Vector2.zero; // the banner strip is free again
            lastW = 0; // refit the board
        }

        Tween adsCloseTween;

        // after a purchase or restore: leave the thank-you message up for a moment, then close
        void CloseRemoveAdsSoon()
        {
            if (!adsPanel.activeSelf) return;
            adsCloseTween?.Kill();
            adsCloseTween = DOVirtual.DelayedCall(1.2f, CloseRemoveAds);
        }

        void CloseRemoveAds()
        {
            adsCloseTween?.Kill();
            HidePopup(adsPanel);
            popupOpen = false;
        }

        // ---------- hint confirm popup ----------

        void BuildHintConfirm(Transform root)
        {
            var hp = MakePanel(root, "HintConfirm", new Color(0, 0, 0, 0.55f));
            hintPanel = hp.gameObject;
            var box = MakeBox(hp.transform, "Box");
            Place(box.rectTransform, 0.5f, 0.5f, 0, 0, 780, 720);
            var ico = MakeImage(box.transform, "Ico", Spr("icon_hint"), Color.white);
            ico.preserveAspect = true; ico.raycastTarget = false;
            Place(ico.rectTransform, 0.5f, 1f, 0, -150, 200, 200);
            hintAsk = MakeText(box.transform, "Ask", 62, TextAnchor.MiddleCenter, InkColor);
            Place(hintAsk.rectTransform, 0.5f, 0.5f, 0, -20, 720, 90);
            hintInfo = MakeText(box.transform, "Info", 42, TextAnchor.MiddleCenter, InkColor);
            Place(hintInfo.rectTransform, 0.5f, 0.5f, 0, -95, 720, 80);
            var yes = MakeImage(box.transform, "Yes", Spr("pill_green"), Color.white);
            yes.type = Image.Type.Sliced;
            Place(yes.rectTransform, 0.5f, 0f, 180, 135, 310, 130);
            var yb = yes.gameObject.AddComponent<Button>();
            yb.targetGraphic = yes; yb.transition = Selectable.Transition.None;
            yb.onClick.AddListener(() => { Fx.Play("click"); CloseHintConfirm(); DoHint(); });
            var yt = MakeText(yes.transform, "L", 56, TextAnchor.MiddleCenter, Color.white); yt.text = "Yes"; Stretch(yt.rectTransform);
            var no = MakeImage(box.transform, "No", Spr("pill_red"), Color.white);
            no.type = Image.Type.Sliced;
            Place(no.rectTransform, 0.5f, 0f, -180, 135, 310, 130);
            var nb = no.gameObject.AddComponent<Button>();
            nb.targetGraphic = no; nb.transition = Selectable.Transition.None;
            nb.onClick.AddListener(() => { Fx.Play("undo", 0.7f); CloseHintConfirm(); });
            var nt = MakeText(no.transform, "L", 56, TextAnchor.MiddleCenter, Color.white); nt.text = "No"; Stretch(nt.rectTransform);
            hintPanel.SetActive(false);
        }

        void ShowHintConfirm()
        {
            bool free = coins < HintCost;
            hintAsk.text = "Use a hint?";
            hintInfo.text = free ? "Watch a short ad to get it free" : "It costs " + HintCost + " coins";
            popupOpen = true;
            StopScreenTween(hintPanel);
            hintPanel.SetActive(true);
            hintPanel.transform.SetAsLastSibling();
            hintPanel.transform.DOKill();
            hintPanel.transform.localScale = Vector3.one * 0.9f;
            hintPanel.transform.DOScale(1f, 0.2f).SetEase(Ease.OutBack);
        }

        void CloseHintConfirm()
        {
            HidePopup(hintPanel);
            popupOpen = false;
        }

        void ShowRemoveAds()
        {
            Iap.Init();
            adsCloseTween?.Kill();
            adsPriceText.text = Iap.Price();
            popupOpen = true;
            StopScreenTween(adsPanel);
            adsPanel.SetActive(true);
            adsPanel.transform.SetAsLastSibling();
            adsPanel.transform.localScale = Vector3.one * 0.9f;
            adsPanel.transform.DOKill();
            adsPanel.transform.DOScale(1f, 0.2f).SetEase(Ease.OutBack);
        }
    }

    // Keeps the pill ends perfectly round whatever the height of the button.
    public class PillFix : UIBehaviour
    {
        Image im;
        protected override void Start() { Apply(); }
        protected override void OnRectTransformDimensionsChange() { Apply(); }
        void Apply()
        {
            if (im == null) im = GetComponent<Image>();
            if (im == null) return;
            float h = ((RectTransform)transform).rect.height;
            if (h > 1f) im.pixelsPerUnitMultiplier = 128f / h; // border of 64 px is drawn h/2 tall
        }
    }

    // "Remove Ads" in-app purchase (Unity In-App Purchasing 5).
    // Create the product "remove_ads" as NON-CONSUMABLE in Google Play Console / App Store Connect.
    public static class Iap
    {
#if UNITY_IOS
        public const string ProductId = "pocketmate_remove_ads"; // Apple refused plain "remove_ads" (another app uses it)
#else
        public const string ProductId = "remove_ads"; // already live on Google Play
#endif
        const string FallbackPrice = "$2.99";
        const float RestoreWait = 8f; // seconds before we say the store did not answer

        public static Action<string, bool> OnMessage; // text, is it a problem
        public static Action OnOwned;

        static PurchasingController ctl;
        static string store;
        static bool connecting, ready, restoring;
        static float restoreDeadline;

        public static bool Owned { get { return PlayerPrefs.GetInt("noAds", 0) == 1; } }

        public static async void Init()
        {
            if (ready || connecting) return;
            connecting = true;
            try
            {
                store = UnityIAPServices.GetDefaultStore();
                ctl = new PurchasingController(store);
                ctl.OnStoreConnected += s => { };
                ctl.OnStoreDisconnected += (s, f) => { ready = false; };
                ctl.OnProductsFetched += (s, list) => ctl.FetchPurchases(store); // finds an earlier purchase
                ctl.OnProductsFetchFailed += (s, f) => Debug.LogWarning("IAP: products not fetched");
                ctl.OnPurchasesFetched += OnFetched;
                ctl.OnPurchasesFetchFailed += (s, f) => { if (restoring) EndRestore("Restore failed. Try again later", true); };
                ctl.OnPurchasePending += OnPending;
                ctl.OnPurchaseConfirmed += (s, o) => { if (o is FailedOrder) Say("Purchase failed", true); };
                ctl.OnPurchaseFailed += (s, o) => Say("Purchase not completed", true);
                ctl.OnPurchaseDeferred += (s, o) => Say("Purchase is waiting for approval", false);
                await ctl.Connect();
                ready = true;
                ctl.FetchProducts(new List<ProductDefinition> { new ProductDefinition(ProductId, ProductType.NonConsumable) }, store);
            }
            catch (Exception e)
            {
                Debug.LogWarning("IAP init failed: " + e.Message);
            }
            connecting = false;
        }

        static void Say(string message, bool bad) { if (OnMessage != null) OnMessage(message, bad); }

        static Product Find()
        {
            if (!ready) return null;
            return ctl.GetProducts(store).FirstOrDefault(p => p.definition.id == ProductId);
        }

        // store price (local currency) on a phone; the editor's fake store only knows $0.01
        public static string Price()
        {
            var p = Application.isEditor ? null : Find();
            if (p != null && p.metadata != null && !string.IsNullOrEmpty(p.metadata.localizedPriceString))
                return p.metadata.localizedPriceString;
            return FallbackPrice;
        }

        public static void Buy()
        {
            if (Owned) { Say("Ads are already removed", false); return; }
            var p = Find();
            if (p == null) { Init(); Say("Store not ready. Try again in a moment", true); return; }
            Say("Opening the store...", false);
            ctl.PurchaseProduct(p);
        }

        public static void Restore()
        {
            if (restoring) { Say("Restoring purchase...", false); return; }
            restoring = true;
            restoreDeadline = Time.unscaledTime + RestoreWait;
            Say("Restoring purchase...", false);
            if (!ready) { Init(); return; } // answer comes after the purchases are fetched, or the time runs out
            ctl.RestoreTransactions((s, ok, err) =>
            {
                if (!restoring) return;
                if (ok || Application.isEditor) ctl.FetchPurchases(store); // the editor test store has no restore call
                else EndRestore("Restore failed. Try again later", true);
            }, store);
        }

        // called every frame: never leave the player without an answer
        public static void Tick()
        {
            if (restoring && Time.unscaledTime > restoreDeadline)
                EndRestore(Owned ? "Purchase restored. Ads removed" : "No answer from the store. Try again later", !Owned);
        }

        static void EndRestore(string message, bool bad)
        {
            restoring = false;
            Say(message, bad);
        }

        static bool Has(Order order)
        {
            return order.CartOrdered.Items().Any(i => i.Product.definition.id == ProductId);
        }

        static void Grant()
        {
            PlayerPrefs.SetInt("noAds", 1);
            PlayerPrefs.Save();
            if (OnOwned != null) OnOwned();
        }

        static void OnFetched(string storeName, Orders orders)
        {
            foreach (var o in orders.PendingOrders) if (Has(o)) { Grant(); ctl.ConfirmPurchase(o); }
            if (orders.ConfirmedOrders.Any(o => Has(o))) Grant();
            if (restoring) EndRestore(Owned ? "Purchase restored. Ads removed" : "No earlier purchase found", false);
        }

        static void OnPending(string storeName, PendingOrder order)
        {
            // give the item first, then confirm so the store does not refund or send it again
            if (Has(order)) { Grant(); Say("Thank you! Ads removed", false); }
            ctl.ConfirmPurchase(order);
        }
    }
}
