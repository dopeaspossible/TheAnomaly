/*
 * This code is part of Arcade Car Physics for Unity by Saarg (2018)
 * This is distributed under the MIT Licence (see LICENSE.md for details)
 * Optimized for Unity 6 / WebGL: zero per-frame GC array allocations (List<T> + SetVertices/SetColors),
 * sharedMaterial (no per-skid material clone), MarkDynamic, shadowCastingMode.Off, and proper Mesh disposal.
 */
using UnityEngine;
using UnityEngine.Rendering;
using System.Collections.Generic;

namespace VehicleBehaviour.Trails
{
	public class Trail
	{
		private readonly float width;
		private readonly float decay;
		private readonly int maxRough;
		private readonly bool softSource;
		private readonly Transform par;

		private readonly GameObject trail;
		private readonly Mesh mesh;

		private readonly List<Vector3> verts = new List<Vector3>(128);
		private readonly List<Vector2> uvs = new List<Vector2>(128);
		private readonly List<int> tris = new List<int>(192);
		private readonly List<Color> cols = new List<Color>(128);

		private int rough;
		private bool finished;
		private bool dead;
		private Vector3 previousPosition;

		public float minimumSegmentLength = 0.18f;
		public Vector3 positionOffset;

		public bool Dead
		{
			get => dead;
			private set
			{
				if (dead) return;
				dead = true;
				if (mesh != null) Object.Destroy(mesh);
				if (trail != null) Object.Destroy(trail);
			}
		}

		public bool Finished => finished;

		public Trail(Transform parent, Material material, float decayTime, int roughness, bool softSourceEdges, Vector3 off, float wid = 0.1f)
		{
			softSource = softSourceEdges;
			maxRough = roughness;
			decay = Mathf.Max(0.05f, decayTime);
			par = parent;
			width = wid;
			positionOffset = off;

			trail = new GameObject("Trail");
			MeshFilter filter = trail.AddComponent<MeshFilter>();
			MeshRenderer render = trail.AddComponent<MeshRenderer>();
			render.sharedMaterial = material;
			render.shadowCastingMode = ShadowCastingMode.Off;
			render.receiveShadows = false;

			mesh = new Mesh();
			mesh.MarkDynamic();
			filter.sharedMesh = mesh;
		}

		public void Finish() => finished = true;

		public void Update()
		{
			if (dead) return;

			bool geomDirty = false;
			if (!finished && par != null)
			{
				if (rough > 0)
				{
					rough--;
				}
				else
				{
					rough = maxRough;
					Vector3 currentPosition = par.position + positionOffset;
					float minSq = minimumSegmentLength * minimumSegmentLength;
					if (verts.Count == 0 || (previousPosition - currentPosition).sqrMagnitude > minSq)
					{
						previousPosition = currentPosition;
						Vector3 offset = par.right * (width * 0.5f);
						verts.Add(currentPosition - offset);
						verts.Add(currentPosition + offset);

						if (softSource)
						{
							int n = cols.Count;
							if (n >= 4)
							{
								cols[n - 1] = Color.white;
								cols[n - 2] = Color.white;
							}
							cols.Add(Color.clear);
							cols.Add(Color.clear);
						}
						else
						{
							Color cAdd = cols.Count >= 2 ? Color.white : Color.clear;
							cols.Add(cAdd);
							cols.Add(cAdd);
						}

						uvs.Add(new Vector2(0f, 1f));
						uvs.Add(new Vector2(1f, 1f));

						int c = verts.Count;
						if (c >= 4)
						{
							tris.Add(c - 1);
							tris.Add(c - 2);
							tris.Add(c - 3);
							tris.Add(c - 3);
							tris.Add(c - 2);
							tris.Add(c - 4);
							geomDirty = true;
						}
					}
				}
			}

			int count = cols.Count;
			if (count == 0) return;

			bool alive = false;
			float fadeStep = Time.deltaTime / decay;
			for (int i = 0; i < count; i++)
			{
				Color col = cols[i];
				if (col.a > 0f)
				{
					alive = true;
					col.a = Mathf.Max(0f, col.a - fadeStep);
					cols[i] = col;
				}
			}

			if (!alive && finished)
			{
				Dead = true;
				return;
			}

			if (geomDirty)
			{
				mesh.SetVertices(verts);
				mesh.SetUVs(0, uvs);
				mesh.SetTriangles(tris, 0, calculateBounds: true);
			}

			if (count == mesh.vertexCount)
			{
				mesh.SetColors(cols);
			}
		}
	}
}
