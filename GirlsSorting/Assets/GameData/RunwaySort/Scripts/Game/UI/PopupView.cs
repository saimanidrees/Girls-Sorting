using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RunwaySort
{
    /// <summary>One button on a <see cref="PopupCard"/>. The primary button is green and sits on the right.</summary>
    public struct PopupButton
    {
        public string label;
        public Action action;
        public bool primary;
        public Sprite icon;
        /// <summary>Pressing it plays a rewarded video: a video badge sits on the button's corner (no "(Ad)" text).</summary>
        public bool ad;

        public PopupButton(string label, Action action, bool primary = false, Sprite icon = null, bool ad = false)
        {
            this.label = label;
            this.action = action;
            this.primary = primary;
            this.icon = icon;
            this.ad = ad;
        }
    }

    /// <summary>What a popup card shows. Unset parts are hidden.</summary>
    public sealed class PopupCard
    {
        public string title;
        public string subtitle;
        public Sprite icon;
        public Color iconColor = Color.white;
        public float iconHeight = 220f;
        public Sprite badge;
        public string body;
        public int progress = -1;
        public int progressTotal;
        public bool showClose;
        public Action onClose;
        public PopupButton[] buttons = new PopupButton[0];
    }

    /// <summary>
    /// The one modal card the game needs (UI 2.0 "07_Failed", "08_level goal", "popup"): a crown and a violet ribbon
    /// with the title, a close button, an optional big icon (with a small badge on its corner), a subtitle, a
    /// paragraph, a progress bar and up to three buttons side by side. Level goal, level failed, "Are you sure?",
    /// mechanic intros and Rewind are all this card with different contents.
    /// </summary>
    public sealed class PopupView : MonoBehaviour
    {
        public CanvasGroup group;
        public RectTransform card;
        public TMP_Text title;
        public Button closeButton;
        public TMP_Text subtitle;
        public Image icon;
        public Image badge;
        public TMP_Text body;
        public GameObject progressRoot;
        public BarFill progressFill;
        public TMP_Text progressLabel;
        public Button[] buttons = new Button[3];
        public TMP_Text[] buttonLabels = new TMP_Text[3];
        public Image[] buttonIcons = new Image[3];
        public Sprite primarySprite;
        public Sprite secondarySprite;
        [Tooltip("Badge on the corner of a button that plays a rewarded video (icon_video).")]
        public Sprite videoIcon;

        // Button sizes by how many share the row, and the largest label size for each.
        static readonly float[] ButtonWidth = { 420f, 352f, 236f };
        static readonly float[] MaxLabelSize = { 64f, 64f, 46f };
        const float MinLabelSize = 28f;

        readonly Action[] _actions = new Action[3];
        readonly Image[] _adBadges = new Image[3];
        Action _onClose;
        bool _open;

        public bool IsOpen { get { return _open; } }

        void Awake()
        {
            for (int i = 0; i < buttons.Length; i++)
            {
                int index = i;
                buttons[i].onClick.AddListener(() => Press(index));
            }
            if (closeButton != null) closeButton.onClick.AddListener(PressClose);
            gameObject.SetActive(false);
        }

        /// <summary>The older call shape: icon, title, paragraph and up to three buttons (the first one primary).</summary>
        public void Show(Sprite iconSprite, Color iconColor, string titleText, string bodyText,
            string label0, Action action0, string label1 = null, Action action1 = null, string label2 = null, Action action2 = null)
        {
            var spec = new PopupCard
            {
                title = titleText,
                icon = iconSprite,
                iconColor = iconColor,
                iconHeight = 150f,
                body = bodyText
            };
            int count = (label0 != null ? 1 : 0) + (label1 != null ? 1 : 0) + (label2 != null ? 1 : 0);
            spec.buttons = new PopupButton[count];
            int n = 0;
            if (label1 != null) spec.buttons[n++] = new PopupButton(label1, action1);
            if (label2 != null) spec.buttons[n++] = new PopupButton(label2, action2);
            if (label0 != null) spec.buttons[n] = new PopupButton(label0, action0, true);
            Show(spec);
        }

        public void Show(PopupCard spec)
        {
            title.text = spec.title ?? string.Empty;
            SetText(subtitle, spec.subtitle);
            SetText(body, spec.body);

            icon.gameObject.SetActive(spec.icon != null);
            if (spec.icon != null)
            {
                icon.sprite = spec.icon;
                icon.color = spec.iconColor;
                var element = icon.GetComponent<LayoutElement>();
                float aspect = spec.icon.rect.width / Mathf.Max(1f, spec.icon.rect.height);
                if (element != null)
                {
                    element.preferredHeight = spec.iconHeight;
                    element.preferredWidth = spec.iconHeight * aspect;
                }
            }
            if (badge != null)
            {
                badge.gameObject.SetActive(spec.icon != null && spec.badge != null);
                if (spec.badge != null) badge.sprite = spec.badge;
            }

            bool progress = spec.progress >= 0 && spec.progressTotal > 0;
            if (progressRoot != null)
            {
                progressRoot.SetActive(progress);
                if (progress)
                {
                    progressFill.Set(spec.progress / (float)spec.progressTotal);
                    progressLabel.text = spec.progress + " / " + spec.progressTotal;
                }
            }

            _onClose = spec.onClose;
            if (closeButton != null) closeButton.gameObject.SetActive(spec.showClose);

            // Secondary (violet) buttons first, the primary (green) one last: it lands on the right of the row.
            int used = Mathf.Min(spec.buttons.Length, buttons.Length);
            LayoutButtons(spec.buttons, used);

            _open = true;
            gameObject.SetActive(true);
            group.alpha = 0f;
            group.blocksRaycasts = true;
            card.localScale = new Vector3(0.8f, 0.8f, 1f);
            Tween.Fade(group, 1f, 0.18f);
            Tween.Scale(card, 1f, 0.3f, Ease.OutBack);
        }

        /// <summary>
        /// Fills the button row. Every label in the row gets the same size: the largest at which each one fits inside
        /// its button next to its icon (never past the button's edge, whatever the text). Rewarded-video buttons get
        /// a video badge on the corner instead of "(Ad)" in the text.
        /// </summary>
        void LayoutButtons(PopupButton[] specs, int used)
        {
            int sizeIndex = Mathf.Clamp(used, 1, 3) - 1;
            float width = ButtonWidth[sizeIndex];
            float size = MaxLabelSize[sizeIndex];
            bool tight = used >= 3;
            var room = new float[buttons.Length];

            for (int i = 0; i < buttons.Length; i++)
            {
                bool on = i < used;
                buttons[i].gameObject.SetActive(on);
                _actions[i] = on ? specs[i].action : null;
                if (!on) continue;
                PopupButton b = specs[i];
                TMP_Text label = buttonLabels[i];
                label.text = b.label ?? string.Empty;
                label.enableAutoSizing = false;
                label.textWrappingMode = TextWrappingModes.NoWrap;

                var image = buttons[i].GetComponent<Image>();
                if (image != null) image.sprite = b.primary ? primarySprite : secondarySprite;
                var element = buttons[i].GetComponent<LayoutElement>();
                if (element != null) element.preferredWidth = width;

                // space for the label: the button less its side padding and the icon (smaller in a row of three)
                float free = width;
                var inner = buttons[i].GetComponent<HorizontalLayoutGroup>();
                if (inner != null)
                {
                    int side = tight ? 18 : 30;
                    inner.padding.left = side;
                    inner.padding.right = side;
                    inner.spacing = tight ? 8f : 12f;
                    free -= side * 2;
                }
                Image glyph = buttonIcons[i];
                if (glyph != null)
                {
                    glyph.gameObject.SetActive(b.icon != null);
                    if (b.icon != null)
                    {
                        glyph.sprite = b.icon;
                        float h = tight ? 56f : 72f;
                        float w = h * b.icon.rect.width / Mathf.Max(1f, b.icon.rect.height);
                        var glyphLayout = glyph.GetComponent<LayoutElement>();
                        if (glyphLayout != null)
                        {
                            glyphLayout.preferredWidth = w;
                            glyphLayout.preferredHeight = h;
                        }
                        free -= w + (inner != null ? inner.spacing : 0f);
                    }
                }
                room[i] = Mathf.Max(1f, free);

                // the size at which this label just fits (text width grows in step with the font size)
                const float probe = 50f;
                label.fontSize = probe;
                float needed = label.GetPreferredValues(label.text, 9999f, 9999f).x;
                if (needed > 0f) size = Mathf.Min(size, probe * room[i] / needed * 0.97f);

                SetAdBadge(i, b.ad);
            }

            size = Mathf.Max(MinLabelSize, Mathf.Floor(size));
            for (int i = 0; i < used; i++)
            {
                TMP_Text label = buttonLabels[i];
                label.fontSize = size;
                // never wider than its room: a label that still would not fit at the smallest size shrinks further
                bool fits = label.GetPreferredValues(label.text, 9999f, 9999f).x <= room[i];
                label.enableAutoSizing = !fits;
                if (!fits)
                {
                    label.fontSizeMin = 18f;
                    label.fontSizeMax = size;
                }
                var labelLayout = label.GetComponent<LayoutElement>();
                if (labelLayout != null) labelLayout.preferredWidth = fits ? -1f : room[i];
            }
        }

        void SetAdBadge(int i, bool show)
        {
            if (_adBadges[i] == null)
            {
                if (!show || videoIcon == null) return;
                var go = new GameObject("AdBadge", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
                go.transform.SetParent(buttons[i].transform, false);
                go.GetComponent<LayoutElement>().ignoreLayout = true;
                var rect = (RectTransform)go.transform;
                rect.anchorMin = rect.anchorMax = new Vector2(1f, 1f);
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.anchoredPosition = new Vector2(-14f, -6f);
                rect.localEulerAngles = new Vector3(0f, 0f, -10f);
                var badgeImage = go.GetComponent<Image>();
                badgeImage.sprite = videoIcon;
                badgeImage.preserveAspect = true;
                badgeImage.raycastTarget = false;
                float h = 50f;
                rect.sizeDelta = new Vector2(h * videoIcon.rect.width / Mathf.Max(1f, videoIcon.rect.height), h);
                _adBadges[i] = badgeImage;
            }
            _adBadges[i].gameObject.SetActive(show);
        }

        static void SetText(TMP_Text label, string text)
        {
            if (label == null) return;
            label.gameObject.SetActive(!string.IsNullOrEmpty(text));
            label.text = text ?? string.Empty;
        }

        void Press(int i)
        {
            if (!_open) return;
            Action action = _actions[i];
            Close();
            if (action != null) action();
        }

        void PressClose()
        {
            if (!_open) return;
            AudioService.PlaySfx(Sfx.Button);
            Action action = _onClose;
            Close();
            if (action != null) action();
        }

        public void Close()
        {
            if (!_open) return;
            _open = false;
            group.blocksRaycasts = false;
            Tween.Fade(group, 0f, 0.15f, Ease.OutQuad, 0f, Deactivate);
        }

        void Deactivate()
        {
            if (!_open) gameObject.SetActive(false);
        }
    }
}
