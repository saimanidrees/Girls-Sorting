using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RunwaySort
{
    /// <summary>
    /// The pause / settings card: music, sound and haptics switches, and Restart.
    /// It only shows values and reports presses; <see cref="GameManager"/> owns what each one does.
    /// </summary>
    public sealed class SettingsView : MonoBehaviour
    {
        public CanvasGroup group;
        public RectTransform card;
        public Button closeButton;
        public ToggleSwitch music;
        public ToggleSwitch sound;
        [Tooltip("Shown as 'Haptics'.")]
        public ToggleSwitch vibration;
        public Button restartButton;
        [Tooltip("Small message under the buttons, e.g. 'coming soon'.")]
        public TMP_Text noteLabel;

        public event Action Closed;

        bool _open;

        public bool IsOpen { get { return _open; } }

        void Awake()
        {
            closeButton.onClick.AddListener(Close);
            gameObject.SetActive(false);
        }

        public void ShowNote(string text)
        {
            if (noteLabel == null) return;
            int version = ++_noteVersion;
            noteLabel.text = text;
            noteLabel.alpha = 1f;
            Tween.After(1.8f, () => { if (version == _noteVersion) Tween.Alpha(noteLabel, 0f, 0.3f); });
        }

        int _noteVersion;

        public void Show(PlayerProgress progress)
        {
            if (noteLabel != null) noteLabel.alpha = 0f;
            music.SetWithoutNotify(progress.music);
            sound.SetWithoutNotify(progress.sound);
            vibration.SetWithoutNotify(progress.vibration);

            _open = true;
            gameObject.SetActive(true);
            group.alpha = 0f;
            group.blocksRaycasts = true;
            card.localScale = new Vector3(0.85f, 0.85f, 1f);
            Tween.Fade(group, 1f, 0.18f);
            Tween.Scale(card, 1f, 0.3f, Ease.OutBack);
        }

        public void Close()
        {
            if (!_open) return;
            _open = false;
            group.blocksRaycasts = false;
            AudioService.PlaySfx(Sfx.Button);
            Tween.Fade(group, 0f, 0.15f, Ease.OutQuad, 0f, () => { if (!_open) gameObject.SetActive(false); });
            if (Closed != null) Closed();
        }
    }
}
