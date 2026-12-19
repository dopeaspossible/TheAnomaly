using System.Collections;
using System.Collections.Generic;
using TheAnomaly.Vehicles;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace TheAnomaly.Simulation
{
    public enum DestructiblePropKind
    {
        RubbishBin,
        Bench,
        Bollard,
        Hydrant,
        NewsBox,
        Streetlamp
    }

    /// <summary>
    /// Lightweight GTA-style destructible street prop (bins, benches, bollards, hydrants,
    /// newspaper boxes, streetlamps). Uses a trigger BoxCollider with NO Rigidbody while intact
    /// (zero idle physics CPU cost), then detaches & launches debris with tumble physics,
    /// procedural smash audio, and water geyser FX (for hydrants) when hit by a vehicle.
    /// Debris automatically freezes after settling so WebGL FPS stays locked.
    /// </summary>
    [NoAutoStaticsCleanup]
    public class DestructibleStreetProp : MonoBehaviour
    {
        private static AudioClip _metalClangClip;
        private static AudioClip _woodCrackClip;

        [SerializeField] private DestructiblePropKind propKind = DestructiblePropKind.RubbishBin;
        [SerializeField] private float pieceMass = 18f;
        [SerializeField] private float minImpactSpeed = 2.2f;
        [SerializeField] private float settleSeconds = 5.5f;

        private bool _smashed;
        private Collider _triggerCol;

        public bool IsSmashed => _smashed;

        public void Configure(DestructiblePropKind kind, float mass)
        {
            propKind = kind;
            pieceMass = mass;
        }

        private void Awake()
        {
            _triggerCol = GetComponent<Collider>();
            EnsureAudioClips();
        }

        private void OnTriggerEnter(Collider other)
        {
            if (_smashed || other == null) return;

            Rigidbody rb = other.attachedRigidbody;
            if (rb == null) return;

            ArcadeCarController car = other.GetComponentInParent<ArcadeCarController>();
            float speed = rb.linearVelocity.magnitude;
            if (car == null && speed < 4.5f) return;
            if (speed < minImpactSpeed) return;

            Vector3 hitVel = rb.linearVelocity;
            Vector3 hitPt = other.ClosestPoint(transform.position);

            // Subtle tactile momentum kiss without stopping the car dead
            if (car != null)
            {
                float drag = propKind == DestructiblePropKind.Streetlamp ? 0.94f :
                             propKind == DestructiblePropKind.Bench ? 0.96f : 0.985f;
                rb.linearVelocity = hitVel * drag;
            }

            Smash(hitVel, hitPt);
        }

        public void Smash(Vector3 impactVelocity, Vector3 hitPoint)
        {
            if (_smashed) return;
            _smashed = true;

            if (_triggerCol != null) _triggerCol.enabled = false;

            float speed = impactVelocity.magnitude;
            Vector3 fwd = speed > 0.2f ? impactVelocity.normalized : (transform.position - hitPoint).normalized;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
            fwd.Normalize();
            Vector3 side = Vector3.Cross(Vector3.up, fwd);

            List<Rigidbody> spawnedBodies = new List<Rigidbody>(6);

            if (propKind == DestructiblePropKind.Bollard || propKind == DestructiblePropKind.Streetlamp || transform.childCount == 0)
            {
                // Launch whole prop spinning as one flying rigid piece
                spawnedBodies.Add(LaunchObject(gameObject, pieceMass, fwd, side, speed, 0f, 1.0f));
            }
            else
            {
                // Detach & scatter child pieces (e.g., bin lid + drum, bench planks, newsboxes)
                List<Transform> children = new List<Transform>();
                foreach (Transform ch in transform)
                {
                    if (ch != null && ch.gameObject.activeSelf) children.Add(ch);
                }

                for (int i = 0; i < children.Count; i++)
                {
                    Transform ch = children[i];
                    string cn = ch.name.ToLowerInvariant();
                    // Leave tiny embedded concrete base plinths anchored on the pavement
                    if (cn == "base") continue;

                    // Keep small detail faces attached to their main piece where sensible
                    ch.SetParent(null, true);
                    float scatter = Random.Range(-0.42f, 0.42f);
                    float popMult = (cn.Contains("hood") || cn.Contains("cap") || cn.Contains("top") || cn.Contains("seat")) ? 1.35f : 0.95f;
                    float m = Mathf.Max(4f, pieceMass / Mathf.Max(1, children.Count));
                    spawnedBodies.Add(LaunchObject(ch.gameObject, m, fwd, side, speed, scatter, popMult));
                }
            }

            if (propKind == DestructiblePropKind.Hydrant)
            {
                SpawnHydrantGeyser(transform.position);
            }

            PlaySmashSound();

            if (spawnedBodies.Count > 0)
            {
                // Run settle coroutine on a lightweight runner (or this GameObject while alive)
                StartCoroutine(FreezeDebrisAfterDelay(spawnedBodies, settleSeconds));
            }
        }

        private Rigidbody LaunchObject(GameObject obj, float mass, Vector3 fwd, Vector3 side, float speed, float sideScatter, float popMult)
        {
            Collider col = obj.GetComponent<Collider>();
            if (col == null)
            {
                BoxCollider bc = obj.AddComponent<BoxCollider>();
                MeshFilter mf = obj.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null)
                {
                    bc.center = mf.sharedMesh.bounds.center;
                    bc.size = mf.sharedMesh.bounds.size;
                }
                else
                {
                    bc.size = new Vector3(0.45f, 1.0f, 0.45f);
                }
                col = bc;
            }
            col.isTrigger = false;
            col.enabled = true;

            Rigidbody rb = obj.GetComponent<Rigidbody>();
            if (rb == null) rb = obj.AddComponent<Rigidbody>();
            rb.mass = mass;
            rb.linearDamping = 0.25f;
            rb.angularDamping = 0.45f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;

            float upPop = Mathf.Clamp(speed * 0.36f * popMult, 2.6f, 8.8f);
            Vector3 launchVel = (fwd + side * sideScatter).normalized * (speed * Random.Range(1.02f, 1.32f)) + Vector3.up * upPop;
            rb.linearVelocity = launchVel;
            rb.angularVelocity = Random.onUnitSphere * Mathf.Clamp(speed * 0.9f, 5f, 16f);
            return rb;
        }

        private IEnumerator FreezeDebrisAfterDelay(List<Rigidbody> bodies, float delay)
        {
            yield return new WaitForSeconds(delay);
            for (int i = 0; i < bodies.Count; i++)
            {
                Rigidbody rb = bodies[i];
                if (rb == null) continue;
                rb.Sleep();
                rb.isKinematic = true;
            }
        }

        private static void SpawnHydrantGeyser(Vector3 pos)
        {
            GameObject go = new GameObject("Hydrant_WaterGeyser");
            go.transform.position = pos + Vector3.up * 0.12f;
            go.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.duration = 7.5f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.85f, 1.35f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(9.5f, 13.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.38f);
            main.startColor = new Color(0.80f, 0.92f, 0.98f, 0.72f);
            main.gravityModifier = 1.65f;
            main.maxParticles = 90;
            main.stopAction = ParticleSystemStopAction.Destroy;

            var em = ps.emission;
            em.rateOverTime = 48f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 7f;
            shape.radius = 0.08f;

            var rend = go.GetComponent<ParticleSystemRenderer>();
            Shader sh = Shader.Find("Sprites/Default");
            if (sh != null)
            {
                Material m = new Material(sh);
                m.color = new Color(0.82f, 0.94f, 1f, 0.65f);
                rend.sharedMaterial = m;
            }
            rend.shadowCastingMode = ShadowCastingMode.Off;
            ps.Play();
        }

        private void PlaySmashSound()
        {
            AudioClip clip = propKind == DestructiblePropKind.Bench ? _woodCrackClip : _metalClangClip;
            if (clip != null)
            {
                AudioSource.PlayClipAtPoint(clip, transform.position, 0.52f);
            }
        }

        private static void EnsureAudioClips()
        {
            if (_metalClangClip != null) return;
            const int sr = 22050;
            int len = Mathf.CeilToInt(sr * 0.24f);
            float[] metal = new float[len];
            float[] wood = new float[len];
            System.Random rng = new System.Random(909);

            for (int i = 0; i < len; i++)
            {
                float t = i / (float)sr;
                float n = i / (float)len;
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                float envM = Mathf.Pow(1f - n, 2.8f);
                metal[i] = (Mathf.Sin(2f * Mathf.PI * 310f * t) * 0.35f +
                            Mathf.Sin(2f * Mathf.PI * 740f * t) * 0.25f +
                            noise * 0.55f) * envM * 0.7f;

                float envW = Mathf.Pow(1f - n, 4.0f);
                wood[i] = (Mathf.Sin(2f * Mathf.PI * 145f * t) * 0.45f + noise * 0.75f) * envW * 0.75f;
            }

            _metalClangClip = AudioClip.Create("PropMetalSmash", len, 1, sr, false);
            _metalClangClip.SetData(metal, 0);
            _woodCrackClip = AudioClip.Create("PropWoodCrack", len, 1, sr, false);
            _woodCrackClip.SetData(wood, 0);
        }
    }
}
