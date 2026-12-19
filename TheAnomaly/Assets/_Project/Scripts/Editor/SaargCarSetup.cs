using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using VehicleBehaviour;
using VehicleBehaviour.Trails;

namespace TheAnomaly.Editor
{
    /// <summary>
    /// One-click installer replacing Sedan_1999's custom raycast driving with the open-source
    /// Saarg/Arcade_Car_Physics (MIT) WheelVehicle using real Unity WheelColliders,
    /// GTA IV-tuned soft suspension, Suspension.cs bound to Kenney wheels, and TrailEmitter skid marks.
    /// </summary>
    public static class SaargCarSetup
    {
        private const string MaterialsFolder = "Assets/_Project/Art/Materials";

        [MenuItem("The Anomaly/Archive (Legacy)/Setup/Install Saarg Open-Source Car Physics")]
        public static void InstallOnSedan()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[SaargCarSetup] Stop Play Mode first.");
                return;
            }

            GameObject car = GameObject.Find("Sedan_1999");
            if (car == null)
            {
                Debug.LogError("[SaargCarSetup] Sedan_1999 not found in open scene.");
                return;
            }

            if (!Directory.Exists(MaterialsFolder)) Directory.CreateDirectory(MaterialsFolder);

            Rigidbody rb = car.GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.mass = 1280f;
                rb.useGravity = true;
                rb.linearDamping = 0.05f;
                rb.angularDamping = 0.45f;
                rb.interpolation = RigidbodyInterpolation.Interpolate;
            }

            // CenterOfMass slightly high & forward for GTA IV corner roll & brake dive
            Transform oldCom = car.transform.Find("CenterOfMass");
            if (oldCom != null) Object.DestroyImmediate(oldCom.gameObject);
            GameObject comObj = new GameObject("CenterOfMass");
            comObj.transform.SetParent(car.transform, false);
            comObj.transform.localPosition = new Vector3(0f, -0.05f, 0.14f);

            // Remove old WheelColliders group if re-running
            Transform oldWc = car.transform.Find("WheelColliders");
            if (oldWc != null) Object.DestroyImmediate(oldWc.gameObject);
            GameObject wcRoot = new GameObject("WheelColliders");
            wcRoot.transform.SetParent(car.transform, false);

            // Shared skidmark material
            string skidMatPath = $"{MaterialsFolder}/MAT_SaargSkidMark.mat";
            Material skidMat = AssetDatabase.LoadAssetAtPath<Material>(skidMatPath);
            if (skidMat == null)
            {
                skidMat = new Material(Shader.Find("Sprites/Default"));
                skidMat.color = new Color(0.03f, 0.04f, 0.035f, 0.72f);
                AssetDatabase.CreateAsset(skidMat, skidMatPath);
            }

            // Create 4 real tuned WheelColliders matching the 4.05m Kenney sedan
            Vector3[] positions =
            {
                new Vector3(-0.76f, 0.32f, 1.22f),  // FL
                new Vector3(0.76f, 0.32f, 1.22f),   // FR
                new Vector3(-0.76f, 0.32f, -1.22f), // RL
                new Vector3(0.76f, 0.32f, -1.22f)   // RR
            };
            string[] names = { "WC_FL", "WC_FR", "WC_RL", "WC_RR" };
            string[] kenneyWheelTokens = { "wheel-front-left", "wheel-front-right", "wheel-back-left", "wheel-back-right" };

            Transform sedanVis = car.transform.Find("Sedan_Visual");
            Transform[] visChildren = sedanVis != null ? sedanVis.GetComponentsInChildren<Transform>(true) : new Transform[0];

            WheelCollider[] wcs = new WheelCollider[4];
            for (int i = 0; i < 4; i++)
            {
                bool isFront = i < 2;
                GameObject wObj = new GameObject(names[i]);
                wObj.transform.SetParent(wcRoot.transform, false);
                wObj.transform.localPosition = positions[i];

                WheelCollider wc = wObj.AddComponent<WheelCollider>();
                wc.mass = 22f;
                wc.radius = 0.34f;
                wc.wheelDampingRate = 0.25f;
                wc.suspensionDistance = 0.26f; // Classic GTA IV soft travel
                wc.forceAppPointDistance = 0.12f;

                JointSpring spring = wc.suspensionSpring;
                spring.spring = 28000f;
                spring.damper = 3400f;
                spring.targetPosition = 0.5f;
                wc.suspensionSpring = spring;

                WheelFrictionCurve fwd = wc.forwardFriction;
                fwd.stiffness = 1.85f;
                wc.forwardFriction = fwd;

                WheelFrictionCurve side = wc.sidewaysFriction;
                side.stiffness = isFront ? 1.40f : 1.05f; // Crisp front bite, smooth rear drift
                wc.sidewaysFriction = side;

                // Bind Kenney wheel mesh via Saarg's Suspension.cs
                Suspension susp = wObj.AddComponent<Suspension>();
                foreach (Transform t in visChildren)
                {
                    if (t.name.ToLowerInvariant().Contains(kenneyWheelTokens[i]))
                    {
                        susp.wheelModel = t.gameObject;
                        susp.cancelSteerAngle = !isFront;
                        break;
                    }
                }

                // Add Saarg's TrailEmitter for real skid marks
                TrailEmitter emitter = wObj.AddComponent<TrailEmitter>();
                emitter.width = 0.24f;
                emitter.decayTime = 10f;
                emitter.material = skidMat;
                emitter.parent = wObj.transform;
                emitter.offset = new Vector3(0f, -0.31f, 0f);

                wcs[i] = wc;
            }

            // Attach & configure Saarg WheelVehicle (RWD + drift)
            WheelVehicle wv = car.GetComponent<WheelVehicle>();
            if (wv == null) wv = Undo.AddComponent<WheelVehicle>(car);

            SerializedObject so = new SerializedObject(wv);
            so.FindProperty("isPlayer").boolValue = false;
            so.FindProperty("centerOfMass").objectReferenceValue = comObj.transform;

            SetWheelArray(so, "driveWheel", new[] { wcs[2], wcs[3] }); // RWD drifting
            SetWheelArray(so, "turnWheel", new[] { wcs[0], wcs[1] });  // Front steering

            AnimationCurve torque = new AnimationCurve(
                new Keyframe(0f, 360f),
                new Keyframe(55f, 480f),
                new Keyframe(140f, 220f),
                new Keyframe(180f, 0f)
            );
            so.FindProperty("motorTorque").animationCurveValue = torque;
            so.FindProperty("diffGearing").floatValue = 12.1f;
            so.FindProperty("brakeForce").floatValue = 3200f;
            so.FindProperty("steerAngle").floatValue = 36f;
            so.FindProperty("steerSpeed").floatValue = 0.22f;
            so.FindProperty("driftIntensity").floatValue = 1.45f;
            so.FindProperty("downforce").floatValue = 1.0f;
            so.FindProperty("allowBoost").boolValue = false;
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            Debug.Log("[SaargCarSetup] Installed Saarg/Arcade_Car_Physics (MIT) WheelVehicle with 4 real WheelColliders, GTA IV suspension, and TrailEmitter skid marks! Press Ctrl+S!");
        }

        private static void SetWheelArray(SerializedObject so, string propName, WheelCollider[] items)
        {
            SerializedProperty prop = so.FindProperty(propName);
            prop.arraySize = items.Length;
            for (int i = 0; i < items.Length; i++)
            {
                prop.GetArrayElementAtIndex(i).objectReferenceValue = items[i];
            }
        }
    }
}
