using System.Collections.Generic;
using TheAnomaly.Core;
using TheAnomaly.Simulation;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TheAnomaly.Vehicles
{
    /// <summary>
    /// Real-time GTA IV-style car body destruction & mesh deformation.
    /// Clones body MeshFilters at runtime (skipping wheels so tires stay round),
    /// crumples vertices smoothly inward around collision contact points, recalculates
    /// normals so clearcoat reflections glint off dents, plays real metallic crash &
    /// glass-shatter clips, and emits dark engine hood smoke when heavily damaged.
    /// Press [K] while inside the car to repair (or reset on next Play).
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class CarDamageController : MonoBehaviour
    {
        [Header("Deformation Tuning")]
        [SerializeField] private float minImpactSpeed = 4.2f;
        [SerializeField] private float deformRadius = 0.88f;
        [SerializeField] private float deformStrength = 0.022f;
        [SerializeField] private float maxDeformDistance = 0.30f;
        [SerializeField] private float glassBreakSpeed = 16.5f;
        [SerializeField] private float impactCooldown = 0.14f;

        [Header("Real Recorded Crash Audio (RVP MIT)")]
        [SerializeField] private AudioClip[] crashClips;
        [SerializeField] private AudioClip glassBreakClip;

        private sealed class DeformableMesh
        {
            public MeshFilter Filter;
            public Mesh Mesh;
            public Vector3[] OriginalVertices;
            public Vector3[] CurrentVertices;
        }

        private readonly List<DeformableMesh> _meshes = new List<DeformableMesh>();
        private AudioSource _audioSource;
        private ParticleSystem _hoodSmoke;
        private float _integrity = 100f; // 100 = pristine, 0 = wrecked/smoking
        private float _lastImpactTime = -10f;
        private bool _glassBroken;

        public float Integrity => _integrity;

        private void Awake()
        {
            _audioSource = gameObject.AddComponent<AudioSource>();
            _audioSource.playOnAwake = false;
            _audioSource.spatialBlend = 0.7f;
            _audioSource.maxDistance = 45f;
        }

        private void Start()
        {
            CacheDeformableMeshes();
            BuildHoodSmoke();
        }

        private void Update()
        {
            // Optional quick repair key [K] for testing
            if (Keyboard.current != null && Keyboard.current.kKey.wasPressedThisFrame)
            {
                ArcadeCarController car = GetComponent<ArcadeCarController>();
                if (car != null && car.IsDriverActive)
                {
                    RepairAll();
                }
            }
        }

        private void OnCollisionEnter(Collision collision)
        {
            // Ignore NPC pedestrian impacts (handled by ArcadeCarController ragdoll)
            if (collision.collider.GetComponentInParent<NPCStateMachine>() != null) return;
            if (collision.collider.CompareTag("Player")) return;

            float speed = collision.relativeVelocity.magnitude;
            if (speed < minImpactSpeed) return;
            if (Time.unscaledTime - _lastImpactTime < impactCooldown) return;
            _lastImpactTime = Time.unscaledTime;

            // Ignore gentle flat vertical landing on asphalt/speed bumps
            if (collision.contactCount > 0)
            {
                Vector3 n = collision.GetContact(0).normal;
                if (Vector3.Dot(n, Vector3.up) > 0.78f && speed < 14f) return;
            }

            Vector3 hitPoint = collision.contactCount > 0 ? collision.GetContact(0).point : transform.position;
            Vector3 hitNormal = collision.contactCount > 0 ? collision.GetContact(0).normal : -collision.relativeVelocity.normalized;

            float intensity = Mathf.Clamp01((speed - minImpactSpeed) / 24f);
            DeformAtPoint(hitPoint, hitNormal, speed);

            _integrity = Mathf.Max(0f, _integrity - intensity * 26f);
            UpdateHoodSmoke();

            PlayCrashAudio(intensity, speed);
            if (intensity > 0.25f)
            {
                GameEvents.RaiseGlitchBurstRequested(intensity * 0.35f, 0.14f);
            }
        }

        public void RepairAll()
        {
            for (int i = 0; i < _meshes.Count; i++)
            {
                DeformableMesh dm = _meshes[i];
                if (dm.Mesh == null) continue;
                System.Array.Copy(dm.OriginalVertices, dm.CurrentVertices, dm.OriginalVertices.Length);
                dm.Mesh.vertices = dm.CurrentVertices;
                dm.Mesh.RecalculateNormals();
                dm.Mesh.RecalculateBounds();
            }

            _integrity = 100f;
            _glassBroken = false;
            UpdateHoodSmoke();
        }

        private void DeformAtPoint(Vector3 worldHitPoint, Vector3 worldHitNormal, float impactSpeed)
        {
            float radSq = deformRadius * deformRadius;
            float maxDefSq = maxDeformDistance * maxDeformDistance;
            float strength = Mathf.Clamp((impactSpeed - minImpactSpeed) * deformStrength, 0.04f, maxDeformDistance);

            for (int m = 0; m < _meshes.Count; m++)
            {
                DeformableMesh dm = _meshes[m];
                if (dm.Mesh == null || dm.Filter == null) continue;

                Transform t = dm.Filter.transform;
                Vector3 localHit = t.InverseTransformPoint(worldHitPoint);
                Vector3 localDir = t.InverseTransformDirection(worldHitNormal).normalized;
                float scaleFactor = Mathf.Max(0.01f, (t.lossyScale.x + t.lossyScale.y + t.lossyScale.z) / 3f);
                float localRadSq = radSq / (scaleFactor * scaleFactor);
                float localStrength = strength / scaleFactor;
                float localMaxDefSq = maxDefSq / (scaleFactor * scaleFactor);
                float localMaxDef = maxDeformDistance / scaleFactor;

                bool modified = false;
                Vector3[] orig = dm.OriginalVertices;
                Vector3[] curr = dm.CurrentVertices;

                for (int i = 0; i < curr.Length; i++)
                {
                    float dSq = (curr[i] - localHit).sqrMagnitude;
                    if (dSq >= localRadSq) continue;

                    float dist = Mathf.Sqrt(dSq);
                    float localRad = Mathf.Sqrt(localRadSq);
                    float falloff = 1f - (dist / localRad);
                    falloff *= falloff; // Smooth quadratic crumpled-steel dent

                    // Slight organic steel-buckle wobble so dents look realistic
                    float buckle = 0.85f + 0.3f * Mathf.PerlinNoise(orig[i].x * 8f, orig[i].z * 8f);
                    Vector3 candidate = curr[i] + localDir * (localStrength * falloff * buckle);

                    Vector3 totalDisp = candidate - orig[i];
                    if (totalDisp.sqrMagnitude > localMaxDefSq)
                    {
                        candidate = orig[i] + totalDisp.normalized * localMaxDef;
                    }

                    curr[i] = candidate;
                    modified = true;
                }

                if (modified)
                {
                    dm.Mesh.vertices = curr;
                    dm.Mesh.RecalculateNormals();
                    dm.Mesh.RecalculateBounds();
                }
            }
        }

        private void PlayCrashAudio(float intensity, float speed)
        {
            if (_audioSource == null) return;

            if (crashClips != null && crashClips.Length > 0)
            {
                AudioClip clip = crashClips[Random.Range(0, crashClips.Length)];
                if (clip != null)
                {
                    _audioSource.pitch = Random.Range(0.88f, 1.12f);
                    _audioSource.PlayOneShot(clip, Mathf.Lerp(0.35f, 0.95f, intensity));
                }
            }

            if (!_glassBroken && speed >= glassBreakSpeed && glassBreakClip != null)
            {
                _glassBroken = true;
                _audioSource.pitch = 1f;
                _audioSource.PlayOneShot(glassBreakClip, 0.8f);
            }
        }

        private void CacheDeformableMeshes()
        {
            Transform vis = transform.Find("Sedan_Visual");
            if (vis == null) return;

            foreach (MeshFilter mf in vis.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;
                string lower = mf.name.ToLowerInvariant();
                // Skip wheels/tires/rims/hubcaps so they stay perfectly round and keep spinning
                if (lower.Contains("wheel") || lower.Contains("tire") || lower.Contains("rim") || lower.Contains("hubcap")) continue;

                Mesh cloned = Instantiate(mf.sharedMesh);
                cloned.name = $"{mf.sharedMesh.name}_DeformRuntime";
                cloned.MarkDynamic();
                mf.sharedMesh = cloned;

                Vector3[] orig = cloned.vertices;
                Vector3[] curr = new Vector3[orig.Length];
                System.Array.Copy(orig, curr, orig.Length);

                _meshes.Add(new DeformableMesh
                {
                    Filter = mf,
                    Mesh = cloned,
                    OriginalVertices = orig,
                    CurrentVertices = curr
                });
            }
        }

        private void UpdateHoodSmoke()
        {
            if (_hoodSmoke == null) return;
            var em = _hoodSmoke.emission;
            if (_integrity >= 45f) em.rateOverTime = 0f;
            else em.rateOverTime = Mathf.Lerp(22f, 6f, _integrity / 45f);
        }

        private void BuildHoodSmoke()
        {
            const int size = 32;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = (x / (float)(size - 1)) * 2f - 1f;
                    float v = (y / (float)(size - 1)) * 2f - 1f;
                    float a = Mathf.Clamp01(1f - Mathf.Sqrt(u * u + v * v));
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
                }
            }
            tex.Apply();

            Material mat = new Material(Shader.Find("Sprites/Default"));
            mat.mainTexture = tex;

            GameObject sObj = new GameObject("EngineHoodSmoke");
            sObj.transform.SetParent(transform, false);
            sObj.transform.localPosition = new Vector3(0f, 0.85f, 1.45f); // Front engine bay

            _hoodSmoke = sObj.AddComponent<ParticleSystem>();
            var main = _hoodSmoke.main;
            main.maxParticles = 40;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.1f, 1.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 2.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.45f, 0.9f);
            main.startColor = new Color(0.18f, 0.20f, 0.19f, 0.55f); // Dark grey engine smoke
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = -0.35f;

            var em = _hoodSmoke.emission;
            em.rateOverTime = 0f;

            var shape = _hoodSmoke.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.35f;

            var sizeOverLife = _hoodSmoke.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 2.8f));

            var colOverLife = _hoodSmoke.colorOverLifetime;
            colOverLife.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(new Color(0.22f, 0.24f, 0.23f), 0f), new GradientColorKey(new Color(0.4f, 0.42f, 0.41f), 1f) },
                new[] { new GradientAlphaKey(0.6f, 0f), new GradientAlphaKey(0f, 1f) }
            );
            colOverLife.color = g;

            _hoodSmoke.GetComponent<ParticleSystemRenderer>().material = mat;
        }
    }
}
