using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace SeminarDemo.Optimization
{
    /// <summary>
    /// Bộ điều phối trung tâm cho bài thực hành Live Demo Seminar Tối Ưu Game 3D:
    /// - Chuyển đổi tức thì 3 bước tối ưu qua Phím 1 / 2 / 3 hoặc nút UI
    /// - Quản lý Object Pool tập trung với giải thuật xóa Swap-Back O(1)
    /// - Hỗ trợ tương tác vật lý bằng cả Chuột (PC) và Cảm ứng (Mobile) không sinh rác GC
    /// </summary>
    public sealed class SeminarArenaBenchmarkController : MonoBehaviour
    {
        [Header("Benchmark Spawn Settings")]
        [SerializeField] private BenchmarkMode _currentMode = BenchmarkMode.NaiveUnoptimized;
        [SerializeField] private int _spawnsPerSecond = 135;
        [SerializeField] private float _propLifeDuration = 4.2f;
        [SerializeField] private int _initialPoolCapacity = 650;
        [SerializeField] private Vector3 _spawnOrigin = new Vector3(0f, 6.5f, 0f);
        [SerializeField] private float _horizontalSpread = 5.8f;

        [Header("Prefabs & Shared Assets")]
        [SerializeField] private NaiveProp3D _naivePropPrefab;
        [SerializeField] private OptimizedProp3D _optimizedPropPrefab;
        [SerializeField] private Mesh _heavyUnoptimizedMesh;
        [SerializeField] private Mesh _cleanOptimizedMesh;
        [SerializeField] private Material[] _sharedMaterials;
        [SerializeField] private OptimizationHudView _hudView;

        [Header("Interactive Shockwave (Mouse & Touch)")]
        [SerializeField] private LayerMask _blastLayerMask = ~0;
        [SerializeField] private float _blastRadius = 6.5f;
        [SerializeField] private float _blastForce = 16.0f;

        private Queue<OptimizedProp3D> _inactivePool;
        private List<OptimizedProp3D> _activeOptimizedProps;
        private readonly List<GameObject> _activeNaiveObjects = new List<GameObject>(700);
        private readonly Collider[] _nonAllocHitBuffer = new Collider[96];

        private Camera _cachedCamera;
        private float _spawnAccumulator;
        private float _statsRefreshTimer;
        private int _sampledFrames;
        private float _sampledUnscaledTime;
        private int _lastFps = 60;
        private float _lastFrameMs = 16.6f;
        private int _interactionScore;

        public BenchmarkMode CurrentMode => _currentMode;
        public int LastFps => _lastFps;
        public int ActiveEntityCount => _currentMode == BenchmarkMode.NaiveUnoptimized
            ? _activeNaiveObjects.Count
            : (_activeOptimizedProps != null ? _activeOptimizedProps.Count : 0);

        public event Action<BenchmarkSnapshot> OnStatsUpdated;

        private void Awake()
        {
            _cachedCamera = Camera.main;
            Application.targetFrameRate = 120;
            QualitySettings.vSyncCount = 0;

            WarmUpObjectPool();
        }

        private void OnEnable()
        {
            if (_hudView != null)
            {
                OnStatsUpdated += _hudView.HandleStatsUpdated;
                _hudView.OnModeButtonClicked += SwitchMode;
            }
        }

        private void OnDisable()
        {
            if (_hudView != null)
            {
                OnStatsUpdated -= _hudView.HandleStatsUpdated;
                _hudView.OnModeButtonClicked -= SwitchMode;
            }
        }

        private void Start()
        {
            PublishSnapshot();
        }

        public void WireSceneReferences(
            NaiveProp3D naivePrefab,
            OptimizedProp3D optimizedPrefab,
            Mesh heavyMesh,
            Mesh cleanMesh,
            Material[] sharedMats,
            OptimizationHudView hudView)
        {
            _naivePropPrefab = naivePrefab;
            _optimizedPropPrefab = optimizedPrefab;
            _heavyUnoptimizedMesh = heavyMesh;
            _cleanOptimizedMesh = cleanMesh;
            _sharedMaterials = sharedMats;
            _hudView = hudView;
        }

        public void SwitchMode(BenchmarkMode newMode)
        {
            if (_currentMode == newMode)
            {
                return;
            }

            ClearActiveArena();
            _currentMode = newMode;
            _hudView?.PlayModeSwitchFeedback();
            PublishSnapshot();
        }

        private void WarmUpObjectPool()
        {
            _inactivePool = new Queue<OptimizedProp3D>(_initialPoolCapacity);
            _activeOptimizedProps = new List<OptimizedProp3D>(_initialPoolCapacity);

            if (_optimizedPropPrefab == null)
            {
                return;
            }

            for (int i = 0; i < _initialPoolCapacity; i++)
            {
                OptimizedProp3D item = CreatePooledProp();
                item.OnReturnedToPool();
                _inactivePool.Enqueue(item);
            }
        }

        private OptimizedProp3D CreatePooledProp()
        {
            return Instantiate(_optimizedPropPrefab, transform);
        }

        private void Update()
        {
            HandleKeyboardShortcuts();
            HandlePointerShockwave();

            float dt = Time.deltaTime;
            SpawnBatchForFrame(dt);

            if (_currentMode == BenchmarkMode.NaiveUnoptimized)
            {
                SimulatePerFrameGarbageAllocation();
            }
            else
            {
                TickPooledProps(Time.time, dt);
            }

            SampleFrameRateAndPublish(Time.unscaledDeltaTime);
        }

        private void SpawnBatchForFrame(float deltaTime)
        {
            _spawnAccumulator += deltaTime * _spawnsPerSecond;
            int toSpawn = Mathf.FloorToInt(_spawnAccumulator);
            if (toSpawn <= 0)
            {
                return;
            }

            _spawnAccumulator -= toSpawn;

            for (int i = 0; i < toSpawn; i++)
            {
                Vector3 jitter = new Vector3(
                    UnityEngine.Random.Range(-1.8f, 1.8f),
                    UnityEngine.Random.Range(-0.3f, 0.5f),
                    UnityEngine.Random.Range(-1.8f, 1.8f));

                Vector3 launchVel = new Vector3(
                    UnityEngine.Random.Range(-_horizontalSpread, _horizontalSpread),
                    UnityEngine.Random.Range(1.5f, 4.8f),
                    UnityEngine.Random.Range(-_horizontalSpread, _horizontalSpread));

                if (_currentMode == BenchmarkMode.NaiveUnoptimized)
                {
                    SpawnNaiveInstance(_spawnOrigin + jitter, launchVel);
                }
                else
                {
                    SpawnPooledInstance(_spawnOrigin + jitter, launchVel);
                }
            }
        }

        private void SpawnNaiveInstance(Vector3 pos, Vector3 velocity)
        {
            if (_naivePropPrefab == null)
            {
                return;
            }

            NaiveProp3D instance = Instantiate(_naivePropPrefab, pos, UnityEngine.Random.rotation);
            if (instance.TryGetComponent(out Rigidbody rb))
            {
                rb.linearVelocity = velocity;
            }

            _activeNaiveObjects.Add(instance.gameObject);
        }

        private void SpawnPooledInstance(Vector3 pos, Vector3 velocity)
        {
            if (_optimizedPropPrefab == null || _sharedMaterials == null || _sharedMaterials.Length == 0)
            {
                return;
            }

            OptimizedProp3D prop = _inactivePool.Count > 0
                ? _inactivePool.Dequeue()
                : CreatePooledProp();

            bool isGpuOptimized = _currentMode == BenchmarkMode.Step2_FullyOptimized;
            Mesh chosenMesh = isGpuOptimized ? _cleanOptimizedMesh : _heavyUnoptimizedMesh;
            Material sharedMat = _sharedMaterials[UnityEngine.Random.Range(0, _sharedMaterials.Length)];
            Color step1RandomColor = UnityEngine.Random.ColorHSV(0f, 1f, 0.7f, 0.95f, 0.85f, 1f);

            prop.ConfigureSpawn(
                pos,
                velocity,
                chosenMesh,
                sharedMat,
                step1RandomColor,
                isGpuOptimized,
                _propLifeDuration);

            prop.OnSpawnedFromPool();
            _activeOptimizedProps.Add(prop);
        }

        private void TickPooledProps(float now, float deltaTime)
        {
            for (int i = _activeOptimizedProps.Count - 1; i >= 0; i--)
            {
                OptimizedProp3D prop = _activeOptimizedProps[i];
                if (now >= prop.DespawnTimestamp)
                {
                    prop.OnReturnedToPool();
                    _inactivePool.Enqueue(prop);

                    int lastIdx = _activeOptimizedProps.Count - 1;
                    _activeOptimizedProps[i] = _activeOptimizedProps[lastIdx];
                    _activeOptimizedProps.RemoveAt(lastIdx);
                }
                else
                {
                    prop.TickProceduralFeel(deltaTime);
                }
            }
        }

        private void SimulatePerFrameGarbageAllocation()
        {
            // [MÔ PHỎNG LỖI BƯỚC 1]: Dọn danh sách bằng biểu thức Lambda + Cộng chuỗi mỗi frame sinh rác Managed Heap
            _activeNaiveObjects.RemoveAll(obj => obj == null);

            string frameGarbage = string.Empty;
            for (int i = 0; i < 8; i++)
            {
                frameGarbage += "Frame:" + Time.frameCount + "|Entity:" + _activeNaiveObjects.Count + ";";
            }

            if (frameGarbage.Length == 0)
            {
                Debug.Log(frameGarbage);
            }
        }

        private void HandlePointerShockwave()
        {
            if (!TryReadPointerDown(out Vector2 screenPosition) || _cachedCamera == null)
            {
                return;
            }

            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
            {
                return;
            }

            Ray ray = _cachedCamera.ScreenPointToRay(screenPosition);
            if (!Physics.Raycast(ray, out RaycastHit hit, 120f))
            {
                return;
            }

            int hitCount = Physics.OverlapSphereNonAlloc(
                hit.point,
                _blastRadius,
                _nonAllocHitBuffer,
                _blastLayerMask);

            int affected = 0;
            for (int i = 0; i < hitCount; i++)
            {
                Collider col = _nonAllocHitBuffer[i];
                if (col.TryGetComponent(out OptimizedProp3D optProp))
                {
                    optProp.ApplyShockwaveBlast(hit.point, _blastForce, _blastRadius);
                    affected++;
                }
                else if (col.attachedRigidbody != null)
                {
                    col.attachedRigidbody.WakeUp();
                    col.attachedRigidbody.AddExplosionForce(_blastForce, hit.point, _blastRadius, 1.35f, ForceMode.Impulse);
                    affected++;
                }
            }

            if (affected > 0)
            {
                _interactionScore += affected * 10;
                PublishSnapshot();
            }
        }

        private static bool TryReadPointerDown(out Vector2 position)
        {
#if ENABLE_INPUT_SYSTEM
            if (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasPressedThisFrame)
            {
                position = Touchscreen.current.primaryTouch.position.ReadValue();
                return true;
            }

            if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
            {
                position = Mouse.current.position.ReadValue();
                return true;
            }
#else
            if (Input.touchCount > 0 && Input.GetTouch(0).phase == TouchPhase.Began)
            {
                position = Input.GetTouch(0).position;
                return true;
            }

            if (Input.GetMouseButtonDown(0))
            {
                position = Input.mousePosition;
                return true;
            }
#endif
            position = default;
            return false;
        }

        private void HandleKeyboardShortcuts()
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard kb = Keyboard.current;
            if (kb == null)
            {
                return;
            }

            if (kb.digit1Key.wasPressedThisFrame || kb.numpad1Key.wasPressedThisFrame)
            {
                SwitchMode(BenchmarkMode.NaiveUnoptimized);
            }
            else if (kb.digit2Key.wasPressedThisFrame || kb.numpad2Key.wasPressedThisFrame)
            {
                SwitchMode(BenchmarkMode.Step1_PoolAndZeroGc);
            }
            else if (kb.digit3Key.wasPressedThisFrame || kb.numpad3Key.wasPressedThisFrame)
            {
                SwitchMode(BenchmarkMode.Step2_FullyOptimized);
            }
#else
            if (Input.GetKeyDown(KeyCode.Alpha1))
            {
                SwitchMode(BenchmarkMode.NaiveUnoptimized);
            }
            else if (Input.GetKeyDown(KeyCode.Alpha2))
            {
                SwitchMode(BenchmarkMode.Step1_PoolAndZeroGc);
            }
            else if (Input.GetKeyDown(KeyCode.Alpha3))
            {
                SwitchMode(BenchmarkMode.Step2_FullyOptimized);
            }
#endif
        }

        private void SampleFrameRateAndPublish(float unscaledDt)
        {
            _sampledFrames++;
            _sampledUnscaledTime += unscaledDt;
            _statsRefreshTimer += unscaledDt;

            if (_statsRefreshTimer >= 0.25f)
            {
                float avgDt = _sampledUnscaledTime / Mathf.Max(1, _sampledFrames);
                _lastFps = Mathf.RoundToInt(1f / Mathf.Max(0.0001f, avgDt));
                _lastFrameMs = avgDt * 1000f;

                _sampledFrames = 0;
                _sampledUnscaledTime = 0f;
                _statsRefreshTimer = 0f;

                PublishSnapshot();
            }
        }

        private void PublishSnapshot()
        {
            int activeCount = ActiveEntityCount;
            int idleCount = _inactivePool != null ? _inactivePool.Count : 0;

            BenchmarkSnapshot snapshot = new BenchmarkSnapshot(
                _currentMode,
                _lastFps,
                _lastFrameMs,
                activeCount,
                idleCount,
                _interactionScore);

            OnStatsUpdated?.Invoke(snapshot);
        }

        private void ClearActiveArena()
        {
            for (int i = 0; i < _activeNaiveObjects.Count; i++)
            {
                if (_activeNaiveObjects[i] != null)
                {
                    Destroy(_activeNaiveObjects[i]);
                }
            }
            _activeNaiveObjects.Clear();

            if (_activeOptimizedProps == null)
            {
                return;
            }

            for (int i = _activeOptimizedProps.Count - 1; i >= 0; i--)
            {
                OptimizedProp3D prop = _activeOptimizedProps[i];
                prop.OnReturnedToPool();
                _inactivePool.Enqueue(prop);
            }
            _activeOptimizedProps.Clear();
        }
    }
}
