#if SEMINAR_DOTWEEN_READY
using DG.Tweening;
#endif
using UnityEngine;
using UnityEngine.Rendering;

namespace SeminarDemo.Optimization
{
    /// <summary>
    /// Thực thể 3D chuẩn kiến trúc tối ưu Unity 6 (URP):
    /// - Cache toàn bộ tham chiếu ở Awake()
    /// - Tương thích tuyệt đối SRP Batcher & GPU Instancing qua sharedMaterial
    /// - Rigidbody có trọng lượng đầm tay (Match-3D feel)
    /// - Hiệu ứng Squash & Stretch bằng DOTween (SetRecyclable) hoặc đàn hồi Zero-GC
    /// </summary>
    [RequireComponent(typeof(MeshRenderer), typeof(MeshFilter), typeof(Rigidbody))]
    public sealed class OptimizedProp3D : MonoBehaviour, IPoolableProp
    {
        [Header("Match-3D Physics Weight")]
        [SerializeField] private float _mass = 1.35f;
        [SerializeField] private float _linearDamping = 0.35f;
        [SerializeField] private float _angularDamping = 0.45f;

        [Header("Squash & Stretch Feel")]
        [SerializeField] private Vector3 _punchScale = new Vector3(0.26f, -0.20f, 0.26f);
        [SerializeField] private float _punchDuration = 0.26f;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private MeshRenderer _cachedRenderer;
        private MeshFilter _cachedMeshFilter;
        private Rigidbody _cachedRigidbody;
        private Transform _cachedTransform;
        private Vector3 _initialScale;
        private float _despawnTimestamp;
        private MaterialPropertyBlock _step1BreakerBlock;

#if SEMINAR_DOTWEEN_READY
        private Tween _activeScaleTween;
#else
        private float _proceduralPunchTimer;
        private bool _isProceduralPunching;
#endif

        public float DespawnTimestamp => _despawnTimestamp;

        private void Awake()
        {
            _cachedRenderer = GetComponent<MeshRenderer>();
            _cachedMeshFilter = GetComponent<MeshFilter>();
            _cachedRigidbody = GetComponent<Rigidbody>();
            _cachedTransform = transform;
            _initialScale = _cachedTransform.localScale;

            _cachedRigidbody.mass = _mass;
            _cachedRigidbody.linearDamping = _linearDamping;
            _cachedRigidbody.angularDamping = _angularDamping;
            _cachedRigidbody.interpolation = RigidbodyInterpolation.None;
            _cachedRigidbody.collisionDetectionMode = CollisionDetectionMode.Discrete;
        }

        public void ConfigureSpawn(
            Vector3 worldPosition,
            Vector3 launchVelocity,
            Mesh targetMesh,
            Material sharedMaterial,
            Color step1FallbackColor,
            bool enableGpuOptimization,
            float lifeDuration)
        {
            _cachedTransform.SetPositionAndRotation(worldPosition, Random.rotation);
            _despawnTimestamp = Time.time + lifeDuration;

            if (targetMesh != null && _cachedMeshFilter.sharedMesh != targetMesh)
            {
                _cachedMeshFilter.sharedMesh = targetMesh;
            }

            _cachedRenderer.sharedMaterial = sharedMaterial;

            if (enableGpuOptimization)
            {
                // [BƯỚC 3 - TỐI ƯU TOÀN DIỆN GPU]:
                // Xóa PropertyBlock để kích hoạt 100% SRP Batcher & tắt bóng đổ thừa của vật nhỏ
                _cachedRenderer.SetPropertyBlock(null);
                _cachedRenderer.shadowCastingMode = ShadowCastingMode.Off;
            }
            else
            {
                // [BƯỚC 2 - MỚI CHỈ TỐI ƯU CPU/GC, CHƯA TỐI ƯU GPU]:
                // Giữ PropertyBlock để khán giả thấy rõ sự khác biệt của SRP Batcher khi sang Bước 3
                _step1BreakerBlock ??= new MaterialPropertyBlock();
                _step1BreakerBlock.SetColor(BaseColorId, step1FallbackColor);
                _cachedRenderer.SetPropertyBlock(_step1BreakerBlock);
                _cachedRenderer.shadowCastingMode = ShadowCastingMode.On;
            }

            _cachedRigidbody.linearVelocity = launchVelocity;
            _cachedRigidbody.angularVelocity = Random.insideUnitSphere * 3.5f;
        }

        public void OnSpawnedFromPool()
        {
            gameObject.SetActive(true);
            TriggerSquashAndStretch();
        }

        public void ApplyShockwaveBlast(Vector3 blastOrigin, float blastForce, float blastRadius)
        {
            _cachedRigidbody.WakeUp();
            _cachedRigidbody.AddExplosionForce(blastForce, blastOrigin, blastRadius, 1.35f, ForceMode.Impulse);
            TriggerSquashAndStretch();
        }

        public void TickProceduralFeel(float deltaTime)
        {
#if !SEMINAR_DOTWEEN_READY
            if (!_isProceduralPunching)
            {
                return;
            }

            _proceduralPunchTimer += deltaTime;
            float normalized = _proceduralPunchTimer / _punchDuration;
            if (normalized >= 1f)
            {
                _isProceduralPunching = false;
                _cachedTransform.localScale = _initialScale;
                return;
            }

            float damper = 1f - normalized;
            float wave = Mathf.Sin(normalized * Mathf.PI * 3.5f) * damper;
            _cachedTransform.localScale = _initialScale + _punchScale * wave;
#endif
        }

        private void TriggerSquashAndStretch()
        {
#if SEMINAR_DOTWEEN_READY
            _activeScaleTween?.Kill();
            _cachedTransform.localScale = _initialScale;
            _activeScaleTween = _cachedTransform
                .DOPunchScale(_punchScale, _punchDuration, vibrato: 6, elasticity: 0.65f)
                .SetRecyclable(true);
#else
            _cachedTransform.localScale = _initialScale;
            _proceduralPunchTimer = 0f;
            _isProceduralPunching = true;
#endif
        }

        public void OnReturnedToPool()
        {
#if SEMINAR_DOTWEEN_READY
            _activeScaleTween?.Kill();
#else
            _isProceduralPunching = false;
#endif
            _cachedTransform.localScale = _initialScale;
            _cachedRigidbody.Sleep();
            gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
#if SEMINAR_DOTWEEN_READY
            _activeScaleTween?.Kill();
#endif
        }
    }
}
