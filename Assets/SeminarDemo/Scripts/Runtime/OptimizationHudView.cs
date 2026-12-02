using System;
using System.Text;
#if SEMINAR_DOTWEEN_READY
using DG.Tweening;
#endif
using UnityEngine;
using UnityEngine.UI;

namespace SeminarDemo.Optimization
{
    /// <summary>
    /// Giao diện hiển thị thông số Benchmark sử dụng StringBuilder tái sử dụng
    /// và cập nhật hoàn toàn qua Observer Pattern (không chạy vòng lặp poll dữ liệu).
    /// </summary>
    public sealed class OptimizationHudView : MonoBehaviour
    {
        [Header("UI Elements")]
        [SerializeField] private Text _statsText;
        [SerializeField] private RectTransform _hudCardTransform;
        [SerializeField] private Button _mode1Button;
        [SerializeField] private Button _mode2Button;
        [SerializeField] private Button _mode3Button;
        [SerializeField] private Image _mode1ButtonBg;
        [SerializeField] private Image _mode2ButtonBg;
        [SerializeField] private Image _mode3ButtonBg;

        private static readonly Color ActiveRedColor = new Color(0.86f, 0.24f, 0.24f, 0.95f);
        private static readonly Color ActiveBlueColor = new Color(0.18f, 0.46f, 0.88f, 0.95f);
        private static readonly Color ActiveGreenColor = new Color(0.10f, 0.68f, 0.44f, 0.95f);
        private static readonly Color InactiveButtonColor = new Color(0.16f, 0.20f, 0.28f, 0.88f);

        private readonly StringBuilder _stringBuilder = new StringBuilder(512);

#if SEMINAR_DOTWEEN_READY
        private Tween _cardPunchTween;
#else
        private float _cardFeedbackTimer;
        private bool _isCardAnimating;
#endif

        public event Action<BenchmarkMode> OnModeButtonClicked;

        private void Awake()
        {
            if (_mode1Button != null)
            {
                _mode1Button.onClick.AddListener(() => OnModeButtonClicked?.Invoke(BenchmarkMode.NaiveUnoptimized));
            }

            if (_mode2Button != null)
            {
                _mode2Button.onClick.AddListener(() => OnModeButtonClicked?.Invoke(BenchmarkMode.Step1_PoolAndZeroGc));
            }

            if (_mode3Button != null)
            {
                _mode3Button.onClick.AddListener(() => OnModeButtonClicked?.Invoke(BenchmarkMode.Step2_FullyOptimized));
            }
        }

        private void Update()
        {
#if !SEMINAR_DOTWEEN_READY
            if (!_isCardAnimating || _hudCardTransform == null)
            {
                return;
            }

            _cardFeedbackTimer += Time.unscaledDeltaTime;
            const float duration = 0.20f;
            if (_cardFeedbackTimer >= duration)
            {
                _isCardAnimating = false;
                _hudCardTransform.localScale = Vector3.one;
                return;
            }

            float t = _cardFeedbackTimer / duration;
            float offset = Mathf.Sin(t * Mathf.PI * 2f) * (1f - t) * 0.045f;
            _hudCardTransform.localScale = new Vector3(1f + offset, 1f + offset, 1f);
#endif
        }

        public void WireReferences(
            Text statsText,
            RectTransform hudCardTransform,
            Button mode1Btn,
            Button mode2Btn,
            Button mode3Btn,
            Image mode1Bg,
            Image mode2Bg,
            Image mode3Bg)
        {
            _statsText = statsText;
            _hudCardTransform = hudCardTransform;
            _mode1Button = mode1Btn;
            _mode2Button = mode2Btn;
            _mode3Button = mode3Btn;
            _mode1ButtonBg = mode1Bg;
            _mode2ButtonBg = mode2Bg;
            _mode3ButtonBg = mode3Bg;
        }

        public void HandleStatsUpdated(BenchmarkSnapshot snapshot)
        {
            UpdateButtonHighlights(snapshot.Mode);

            if (_statsText == null)
            {
                return;
            }

            _stringBuilder.Clear();
            _stringBuilder.AppendLine("<size=20><b>SEMINAR LIVE DEMO: TỐI ƯU GAME 3D (UNITY 6 URP)</b></size>");

            switch (snapshot.Mode)
            {
                case BenchmarkMode.NaiveUnoptimized:
                    _stringBuilder.AppendLine("<color=#FF6B6B><b>[PHÍM 1] CHƯA TỐI ƯU:</b> Instantiate + .material + MPB + MeshCollider + Cộng chuỗi</color>");
                    break;
                case BenchmarkMode.Step1_PoolAndZeroGc:
                    _stringBuilder.AppendLine("<color=#60A5FA><b>[PHÍM 2] TỐI ƯU CPU & BỘ NHỚ:</b> Object Pool + Cache Awake + Zero GC (Chưa bật SRP Batcher)</color>");
                    break;
                case BenchmarkMode.Step2_FullyOptimized:
                    _stringBuilder.AppendLine("<color=#34D399><b>[PHÍM 3] TỐI ƯU TOÀN DIỆN:</b> Pool + Shared Material (SRP Batcher) + SphereCollider + Squash & Stretch</color>");
                    break;
            }

            string fpsColor = snapshot.Fps >= 55 ? "#34D399" : (snapshot.Fps >= 30 ? "#FBBF24" : "#FF6B6B");
            _stringBuilder.Append("Tốc độ khung hình: <color=").Append(fpsColor).Append("><b>")
                .Append(snapshot.Fps).Append(" FPS</b></color> (")
                .Append(snapshot.FrameTimeMs.ToString("F1")).AppendLine(" ms)");

            _stringBuilder.Append("Thực thể 3D đang bay: <b>").Append(snapshot.ActiveCount)
                .Append("</b>   |   Dự trữ trong Pool: <b>").Append(snapshot.PooledIdleCount).AppendLine("</b>");

            _stringBuilder.Append("Điểm tương tác (Click chuột / Chạm sàn tạo sóng nổ): <color=#FCD34D><b>")
                .Append(snapshot.Score).Append("</b></color>");

            _statsText.text = _stringBuilder.ToString();
        }

        public void PlayModeSwitchFeedback()
        {
            if (_hudCardTransform == null)
            {
                return;
            }

#if SEMINAR_DOTWEEN_READY
            _cardPunchTween?.Kill();
            _hudCardTransform.localScale = Vector3.one;
            _cardPunchTween = _hudCardTransform
                .DOPunchScale(new Vector3(0.045f, 0.045f, 0f), 0.22f, vibrato: 5, elasticity: 0.5f)
                .SetUpdate(true)
                .SetRecyclable(true);
#else
            _hudCardTransform.localScale = Vector3.one;
            _cardFeedbackTimer = 0f;
            _isCardAnimating = true;
#endif
        }

        private void UpdateButtonHighlights(BenchmarkMode activeMode)
        {
            if (_mode1ButtonBg != null)
            {
                _mode1ButtonBg.color = activeMode == BenchmarkMode.NaiveUnoptimized ? ActiveRedColor : InactiveButtonColor;
            }

            if (_mode2ButtonBg != null)
            {
                _mode2ButtonBg.color = activeMode == BenchmarkMode.Step1_PoolAndZeroGc ? ActiveBlueColor : InactiveButtonColor;
            }

            if (_mode3ButtonBg != null)
            {
                _mode3ButtonBg.color = activeMode == BenchmarkMode.Step2_FullyOptimized ? ActiveGreenColor : InactiveButtonColor;
            }
        }

        private void OnDestroy()
        {
#if SEMINAR_DOTWEEN_READY
            _cardPunchTween?.Kill();
#endif
        }
    }
}
