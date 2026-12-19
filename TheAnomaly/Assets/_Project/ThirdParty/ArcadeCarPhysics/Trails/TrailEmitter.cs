/*
 * This code is part of Arcade Car Physics for Unity by Saarg (2018)
 * 
 * This is distributed under the MIT Licence (see LICENSE.md for details)
 */
using UnityEngine;
using System.Collections.Generic;

namespace VehicleBehaviour.Trails
{
	// Created by Edward Kay-Coles a.k.a Hoeloe
	public class TrailEmitter : MonoBehaviour {

		//Stores all live trails
		private LinkedList<Trail> trails = new LinkedList<Trail>();

		//Parameters
		public float width = 0.1f;
		public float decayTime = 1f;
		public Material material;
		public int roughness = 0;
		public bool softSourceEnd = false;
		public bool trailing = false;

		public Transform parent;

		public Vector3 offset;

		WheelCollider wheel;
		WheelVehicle vehicle;
		ParticleSystem _smoke;

		//Checks if the most recent trail is active or not
		public bool Active => (trails.Count == 0?false:(!trails.Last.Value.Finished));

		void Start () {
			wheel = GetComponent<WheelCollider> ();

			vehicle = GetComponentInParent<WheelVehicle>();

			if (vehicle == null)
				Debug.LogWarning("Tire trail couldn't find parent vehicle");

			BuildSmokeEmitter();
		}

		// Update is called once per frame
		void Update () 
		{
			if (wheel == null) return;
			WheelHit hit;
			wheel.GetGroundHit (out hit);

			bool isDriving = vehicle != null && vehicle.IsPlayer && Mathf.Abs(vehicle.Speed) > 10f;
			bool launchSlip = vehicle != null && vehicle.IsPlayer && vehicle.Speed > 0.5f && vehicle.Speed < 24f && vehicle.Throttle > 0.85f && Mathf.Abs(hit.forwardSlip) > 0.42f;
			bool drifting = (isDriving && (vehicle.Drift || Mathf.Abs(hit.sidewaysSlip) > 0.62f || Mathf.Abs(hit.forwardSlip) > 0.85f)) || launchSlip;
			bool keepDrifting = (isDriving && (vehicle.Drift || Mathf.Abs(hit.sidewaysSlip) > 0.42f || Mathf.Abs(hit.forwardSlip) > 0.65f)) || launchSlip;

			if (!trailing && wheel.isGrounded && drifting) 
			{
				trailing = true;
				NewTrail ();
			} else if (trailing && (!wheel.isGrounded || !keepDrifting)) 
			{
				trailing = false;
				EndTrail ();
			}

			if (_smoke != null)
			{
				_smoke.transform.position = wheel.isGrounded ? hit.point + Vector3.up * 0.08f : transform.position + offset;
				var em = _smoke.emission;
				em.rateOverTime = trailing ? 26f : 0f;
			}

			//Don't update if there are no trails
			if(trails.Count == 0) return;

			//Essentially a foreach loop, allowing trails to be removed from the list if they are finished
			LinkedListNode<Trail> t = trails.First;
			LinkedListNode<Trail> n;
			do
			{
				n = t.Next;
				t.Value.Update();
				if(t.Value.Dead)
					trails.Remove(t);
				t = n;
			}while(n != null);
		}

		/// <summary>
		/// Creates a new trail.
		/// </summary>
		public void NewTrail()
		{
			//Stops emitting the last trail and passes the parameters onto a new one
			EndTrail();
			trails.AddLast(new Trail(parent, material, decayTime, roughness, softSourceEnd, offset, width));
		}

		/// <summary>
		/// Deactivate the last trail if it was already active.
		/// </summary>
		public void EndTrail()
		{
			if(!Active) return;
			trails.Last.Value.Finish();
		}
		private void BuildSmokeEmitter()
		{
			// Soft radial gradient texture so tire smoke looks puffy instead of square pixels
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

			GameObject sObj = new GameObject($"{name}_Smoke");
			sObj.transform.SetParent(transform, false);
			_smoke = sObj.AddComponent<ParticleSystem>();

			var main = _smoke.main;
			main.maxParticles = 32;
			main.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 0.95f);
			main.startSpeed = new ParticleSystem.MinMaxCurve(0.5f, 1.5f);
			main.startSize = new ParticleSystem.MinMaxCurve(0.35f, 0.65f);
			main.startColor = new Color(0.78f, 0.84f, 0.80f, 0.34f);
			main.simulationSpace = ParticleSystemSimulationSpace.World;
			main.gravityModifier = -0.22f;

			var em = _smoke.emission;
			em.rateOverTime = 0f;

			var shape = _smoke.shape;
			shape.shapeType = ParticleSystemShapeType.Sphere;
			shape.radius = 0.14f;

			var sizeOverLife = _smoke.sizeOverLifetime;
			sizeOverLife.enabled = true;
			sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.65f, 1f, 2.8f));

			var colOverLife = _smoke.colorOverLifetime;
			colOverLife.enabled = true;
			Gradient g = new Gradient();
			g.SetKeys(
				new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
				new[] { new GradientAlphaKey(0.45f, 0f), new GradientAlphaKey(0f, 1f) }
			);
			colOverLife.color = g;

			var rend = sObj.GetComponent<ParticleSystemRenderer>();
			rend.material = mat;
		}
	}
}