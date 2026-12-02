using UnityEngine;
using UnityEngine.Rendering;

namespace SeminarDemo.Optimization
{
    /// <summary>
    /// [CHỈ DÙNG CHO BƯỚC 1 LIVE DEMO - MÔ PHỎNG LỖI PHỔ BIẾN]:
    /// Cố tình tái hiện các thói quen gây tụt FPS và sinh rác GC để đối chứng trên Unity Profiler.
    /// </summary>
    [RequireComponent(typeof(MeshRenderer), typeof(Rigidbody))]
    public sealed class NaiveProp3D : MonoBehaviour
    {
        [SerializeField] private float _lifeDuration = 4.2f;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private float _spawnTime;
        private Material _duplicatedMaterial;
        private MaterialPropertyBlock _srpBreakerBlock;

        private void Start()
        {
            _spawnTime = Time.time;

            // [LỖI DEMO #1 - NHÂN BẢN MATERIAL & PHÁ VỠ SRP BATCHER TRÊN URP]:
            MeshRenderer meshRenderer = GetComponent<MeshRenderer>();
            meshRenderer.shadowCastingMode = ShadowCastingMode.On;

            _duplicatedMaterial = meshRenderer.material;
            Color randomColor = Random.ColorHSV(0f, 1f, 0.72f, 0.95f, 0.85f, 1f);
            _duplicatedMaterial.SetColor(BaseColorId, randomColor);

            // Gắn thêm MaterialPropertyBlock khiến URP tắt hoàn toàn SRP Batcher trên vật thể này!
            _srpBreakerBlock = new MaterialPropertyBlock();
            _srpBreakerBlock.SetColor(BaseColorId, randomColor);
            meshRenderer.SetPropertyBlock(_srpBreakerBlock);
        }

        private void Update()
        {
            // [LỖI DEMO #2 - GỌI GETCOMPONENT & FIND TRONG UPDATE MỖI FRAME]:
            Rigidbody rb = GetComponent<Rigidbody>();
            GameObject[] cameraLookup = GameObject.FindGameObjectsWithTag("MainCamera");

            if (cameraLookup.Length > 0 && rb != null && rb.linearVelocity.sqrMagnitude < 0.02f)
            {
                rb.AddForce(Vector3.up * 0.25f, ForceMode.Force);
            }

            // [LỖI DEMO #3 - HỦY ĐỐI TƯỢNG LIÊN TỤC]:
            if (Time.time - _spawnTime >= _lifeDuration)
            {
                Destroy(gameObject);
            }
        }

        private void OnDestroy()
        {
            if (_duplicatedMaterial != null)
            {
                Destroy(_duplicatedMaterial);
            }
        }
    }
}
