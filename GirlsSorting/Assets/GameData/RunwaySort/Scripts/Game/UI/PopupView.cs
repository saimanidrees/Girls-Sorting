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

        public PopupButton(string label, Action action, bool primary = false, Sprite icon = null)
        {
            this.label = label;
            this.action = action;
            this.primary = primary;
            this.icon = icon;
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

        readonly Action[] _actions = new Action[3];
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
            for (int i = 0; i < buttons.Length; i++)
            {
                bool on = i < used;
                buttons[i].gameObject.SetActive(on);
                _actions[i] = on ? spec.buttons[i].action : null;
                if (!on) continue;
                PopupButton b = spec.buttons[i];
                buttonLabels[i].text = b.label;
                var image = buttons[i].GetComponent<Image>();
                if (image != null) image.sprite = b.primary ? primarySprite : secondarySprite;
                if (buttonIcons[i] != null)
                {
                    buttonIcons[i].gameObject.SetActive(b.icon != null);
                    if (b.icon != null) buttonIcons[i].sprite = b.icon;
                }
                var element = buttons[i].GetComponent<LayoutElement>();
                if (element != null) element.preferredWidth = used >= 3 ? 236f : used == 2 ? 352f : 420f;
                buttonLabels[i].enableAutoSizing = false;
                buttonLabels[i].fontSize = used >= 3 ? 42f : b.label.Length > 6 ? 54f : 64f;
            }

            _open = true;
            gameObject.SetActive(true);
            group.alpha = 0f;
            group.blocksRaycasts = true;
            card.localScale = new Vector3(0.8f, 0.8f, 1f);
            Tween.Fade(group, 1f, 0.18f);
            Tween.Scale(card, 1f, 0.3f, Ease.OutBack);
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
