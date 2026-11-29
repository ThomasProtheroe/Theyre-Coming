using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Builds the retro (8/16-bit style, lightly modernised) flamethrower effect.
//
//   Tools > Retro Flame > Apply To Flamethrowers   rebuilds the effect on both flamethrower prefabs
//   Tools > Retro Flame > Render Previews          writes preview PNGs next to the project folder
//
// The look is three layers on each weapon's FlamePS:
//   FlamePS      chunky pixel-art flame puffs: point-filtered sprite sheet + stepped palette
//   FlameGlow    a few big soft additive blobs underneath (the "modern" glow)
//   FlameEmbers  single-pixel sparks that flutter up and burn out
//
// Re-running Apply regenerates the placeholder textures/materials and overwrites the particle
// settings below, so tweak the constants here (or stop using the tool and edit in the Inspector).
public static class RetroFlameSetup {

	const string Dir = "Assets/Effects/RetroFlame";
	const string FlameSheetPath = Dir + "/RetroFlameSheet.png";
	const string GlowTexPath = Dir + "/RetroFlameGlow.png";
	const string EmberTexPath = Dir + "/RetroFlameEmber.png";
	const string FlameMatPath = Dir + "/RetroFlame.mat";
	const string GlowMatPath = Dir + "/RetroFlameGlow.mat";
	const string EmberMatPath = Dir + "/RetroFlameEmber.mat";

	const int Frames = 6;     // flame sheet frames (laid out horizontally)
	const int Cell = 16;      // pixels per frame

	class Weapon {
		public string prefab;
		public float hitboxLifetime;   // FlameProjectile lifetime set in the weapon script
		public float sizeMin, sizeMax; // flame puff size (world units)
		public float rate;             // flame puffs per second
	}

	static readonly Weapon[] Weapons = {
		new Weapon { prefab = "Assets/Resources/Prefabs/RangedWeapons/SuperSoakerFlamethrower.prefab",
			hitboxLifetime = 0.7f, sizeMin = 0.34f, sizeMax = 0.52f, rate = 170f },
		new Weapon { prefab = "Assets/Resources/Prefabs/RangedWeapons/AerosolFlamethrower.prefab",
			hitboxLifetime = 0.32f, sizeMin = 0.24f, sizeMax = 0.38f, rate = 200f },
	};

	// Stepped palette: in Fixed mode each key colours the stretch of lifetime that ends at its time.
	static readonly Color[] Palette = {
		new Color(1.00f, 0.98f, 0.82f),   // white-hot core
		new Color(1.00f, 0.86f, 0.22f),   // yellow
		new Color(1.00f, 0.52f, 0.10f),   // orange
		new Color(0.86f, 0.20f, 0.10f),   // red
		new Color(0.28f, 0.20f, 0.20f),   // smoke
	};
	static readonly float[] PaletteEnds = { 0.08f, 0.32f, 0.58f, 0.82f, 1.00f };

	// ------------------------------------------------------------------ menu / batch entry points

	[MenuItem("Tools/Retro Flame/Apply To Flamethrowers")]
	public static void Apply() {
		EnsureAssets();
		Material flameMat = AssetDatabase.LoadAssetAtPath<Material>(FlameMatPath);
		Material glowMat = AssetDatabase.LoadAssetAtPath<Material>(GlowMatPath);
		Material emberMat = AssetDatabase.LoadAssetAtPath<Material>(EmberMatPath);

		foreach (Weapon w in Weapons) {
			GameObject root = PrefabUtility.LoadPrefabContents(w.prefab);
			try {
				ParticleSystem flame = FindFlame(root);
				SerializedObject so = new SerializedObject(root.GetComponent<RangedWeapon>());
				SerializedProperty sp = so.FindProperty("projectileSpeed");
				float hitboxReach = (sp != null ? sp.floatValue : 0f) * w.hitboxLifetime;
				ConfigureFlame(flame, w, flameMat, hitboxReach);
				ConfigureGlow(Child(flame, "FlameGlow"), flame, glowMat);
				ConfigureEmbers(Child(flame, "FlameEmbers"), flame, emberMat);
				PrefabUtility.SaveAsPrefabAsset(root, w.prefab);
			} finally {
				PrefabUtility.UnloadPrefabContents(root);
			}
		}
		AssetDatabase.SaveAssets();
		Debug.Log("[RetroFlame] Applied to " + Weapons.Length + " flamethrowers.");
	}

	[MenuItem("Tools/Retro Flame/Render Previews")]
	public static void RenderPreviewsMenu() {
		RenderPreviews("preview");
	}

	// Batch mode: -executeMethod RetroFlameSetup.BatchPreview -retroFlameLabel before
	public static void BatchPreview() {
		RenderPreviews(Arg("-retroFlameLabel", "preview"));
	}

	// Batch mode: apply, then render "after" previews
	public static void BatchApplyAndPreview() {
		Apply();
		RenderPreviews(Arg("-retroFlameLabel", "after"));
	}

	// ------------------------------------------------------------------ particle setup

	static void ConfigureFlame(ParticleSystem ps, Weapon w, Material mat, float hitboxReach) {
		var main = ps.main;
		// keep the weapon's existing timing and launch speed, so range and feel match gameplay
		float lifetime = Mid(main.startLifetime);
		float speed = Mid(main.startSpeed);
		main.startSize = new ParticleSystem.MinMaxCurve(w.sizeMin, w.sizeMax);
		main.startColor = Color.white;
		main.startRotation = 0f;
		main.maxParticles = 400;
		main.simulationSpace = ParticleSystemSimulationSpace.World;
		main.gravityModifier = -0.12f;   // flames drift upward

		var emission = ps.emission;
		emission.rateOverTime = w.rate;

		// fast out of the nozzle, slowing as it burns out; scaled so the visible reach
		// matches the damage hitbox (projectileSpeed * hitbox lifetime)
		var vel = ps.velocityOverLifetime;
		vel.enabled = true;
		vel.space = ParticleSystemSimulationSpace.Local;
		vel.x = new ParticleSystem.MinMaxCurve(0f);
		vel.y = new ParticleSystem.MinMaxCurve(0f);
		vel.z = new ParticleSystem.MinMaxCurve(0f);
		AnimationCurve slow = new AnimationCurve(new Keyframe(0f, 1.4f), new Keyframe(0.5f, 0.85f), new Keyframe(1f, 0.4f));
		float naturalReach = speed * lifetime * CurveAverage(slow);
		float scale = (hitboxReach > 0f && naturalReach > 0f) ? hitboxReach / naturalReach : 1f;
		vel.speedModifier = new ParticleSystem.MinMaxCurve(scale, slow);
		Debug.Log(string.Format("[RetroFlame] {0}: speed {1:0.##}, lifetime {2:0.##}, hitbox reach {3:0.##}, speed scale {4:0.##}",
			Path.GetFileNameWithoutExtension(w.prefab), speed, lifetime, hitboxReach, scale));

		var limit = ps.limitVelocityOverLifetime;
		limit.enabled = false;

		var size = ps.sizeOverLifetime;
		size.enabled = true;
		size.separateAxes = false;
		size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
			new Keyframe(0f, 0.7f), new Keyframe(0.35f, 1f), new Keyframe(1f, 1.2f)));

		var col = ps.colorOverLifetime;
		col.enabled = true;
		col.color = new ParticleSystem.MinMaxGradient(SteppedPalette());

		var rot = ps.rotationOverLifetime;
		rot.enabled = false;

		var noise = ps.noise;
		noise.enabled = true;
		noise.strength = 0.35f;
		noise.frequency = 1.5f;
		noise.scrollSpeed = 1.2f;
		noise.damping = true;
		noise.quality = ParticleSystemNoiseQuality.Low;

		var tsa = ps.textureSheetAnimation;
		tsa.enabled = true;
		tsa.mode = ParticleSystemAnimationMode.Grid;
		tsa.numTilesX = Frames;
		tsa.numTilesY = 1;
		tsa.animation = ParticleSystemAnimationType.WholeSheet;
		tsa.timeMode = ParticleSystemAnimationTimeMode.Lifetime;
		tsa.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0f, 1f, 0.999f));
		tsa.cycleCount = 1;

		var r = ps.GetComponent<ParticleSystemRenderer>();
		r.renderMode = ParticleSystemRenderMode.Billboard;
		r.alignment = ParticleSystemRenderSpace.View;
		r.sharedMaterial = mat;
		r.flip = new Vector3(0.5f, 0f, 0f);   // half the puffs mirrored, for variety
		r.maxParticleSize = 1f;
	}

	static void ConfigureGlow(ParticleSystem ps, ParticleSystem flame, Material mat) {
		CopyCommon(ps, flame);
		var main = ps.main;
		main.startSize = new ParticleSystem.MinMaxCurve(1.1f, 1.7f);
		main.startColor = Color.white;
		main.maxParticles = 100;
		main.gravityModifier = -0.05f;

		var emission = ps.emission;
		emission.rateOverTime = 28f;

		var col = ps.colorOverLifetime;
		col.enabled = true;
		Gradient g = new Gradient();
		g.SetKeys(
			new[] { new GradientColorKey(new Color(1f, 0.75f, 0.3f), 0f), new GradientColorKey(new Color(1f, 0.45f, 0.1f), 0.5f),
				new GradientColorKey(new Color(0.8f, 0.15f, 0.05f), 1f) },
			new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.45f, 0.12f), new GradientAlphaKey(0.25f, 0.6f),
				new GradientAlphaKey(0f, 1f) });
		col.color = new ParticleSystem.MinMaxGradient(g);

		var size = ps.sizeOverLifetime;
		size.enabled = true;
		size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(1f, 1.15f)));

		var r = ps.GetComponent<ParticleSystemRenderer>();
		r.sharedMaterial = mat;
		r.sortingOrder = flame.GetComponent<ParticleSystemRenderer>().sortingOrder - 1;
	}

	static void ConfigureEmbers(ParticleSystem ps, ParticleSystem flame, Material mat) {
		CopyCommon(ps, flame);
		var main = ps.main;
		float lifetime = Mid(flame.main.startLifetime);
		main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime * 0.9f, lifetime * 1.5f);
		main.startSpeed = new ParticleSystem.MinMaxCurve(Mid(flame.main.startSpeed) * 0.5f, Mid(flame.main.startSpeed) * 0.95f);
		main.startSize = new ParticleSystem.MinMaxCurve(0.035f, 0.055f);
		main.startColor = Color.white;
		main.maxParticles = 120;
		main.gravityModifier = -0.35f;

		var emission = ps.emission;
		emission.rateOverTime = 22f;

		var shape = ps.shape;
		shape.angle = Mathf.Min(flame.shape.angle * 3f, 35f);

		var vel = ps.velocityOverLifetime;
		vel.enabled = true;
		vel.space = ParticleSystemSimulationSpace.Local;
		vel.x = new ParticleSystem.MinMaxCurve(0f);
		vel.y = new ParticleSystem.MinMaxCurve(0f);
		vel.z = new ParticleSystem.MinMaxCurve(0f);
		vel.speedModifier = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.3f)));

		var noise = ps.noise;
		noise.enabled = true;
		noise.strength = 0.9f;
		noise.frequency = 2.5f;
		noise.scrollSpeed = 2f;
		noise.quality = ParticleSystemNoiseQuality.Low;

		var col = ps.colorOverLifetime;
		col.enabled = true;
		Gradient g = new Gradient();
		g.mode = GradientMode.Fixed;
		g.SetKeys(
			new[] { new GradientColorKey(Palette[0], 0.25f), new GradientColorKey(Palette[1], 0.55f),
				new GradientColorKey(Palette[2], 0.8f), new GradientColorKey(Palette[3], 1f) },
			new[] { new GradientAlphaKey(1f, 0.85f), new GradientAlphaKey(0f, 1f) });
		col.color = new ParticleSystem.MinMaxGradient(g);

		var r = ps.GetComponent<ParticleSystemRenderer>();
		r.sharedMaterial = mat;
		r.sortingOrder = flame.GetComponent<ParticleSystemRenderer>().sortingOrder + 1;
	}

	// Child systems share the flame's emitter placement and timing so they play/stop with it
	// (HomemadeFlamethrower/AerosolFlamethrower call stream.Play(), which plays children too).
	static void CopyCommon(ParticleSystem ps, ParticleSystem flame) {
		var src = flame.main;
		var main = ps.main;
		main.duration = src.duration;
		main.loop = src.loop;
		main.playOnAwake = false;
		main.prewarm = false;
		main.startLifetime = src.startLifetime;
		main.startSpeed = src.startSpeed;
		main.startRotation = 0f;
		main.simulationSpace = src.simulationSpace;
		main.scalingMode = src.scalingMode;

		var shape = ps.shape;
		var fs = flame.shape;
		shape.enabled = true;
		shape.shapeType = fs.shapeType;
		shape.angle = fs.angle;
		shape.radius = fs.radius;
		shape.radiusThickness = fs.radiusThickness;
		shape.arc = fs.arc;
		shape.length = fs.length;
		shape.position = fs.position;
		shape.rotation = fs.rotation;
		shape.scale = fs.scale;

		var fv = flame.velocityOverLifetime;
		var vel = ps.velocityOverLifetime;
		vel.enabled = fv.enabled;
		vel.space = fv.space;
		vel.x = new ParticleSystem.MinMaxCurve(0f);
		vel.y = new ParticleSystem.MinMaxCurve(0f);
		vel.z = new ParticleSystem.MinMaxCurve(0f);
		vel.speedModifier = fv.speedModifier;

		var fr = flame.GetComponent<ParticleSystemRenderer>();
		var r = ps.GetComponent<ParticleSystemRenderer>();
		r.renderMode = ParticleSystemRenderMode.Billboard;
		r.alignment = ParticleSystemRenderSpace.View;
		r.sortingLayerID = fr.sortingLayerID;
		r.maxParticleSize = 1f;
	}

	// ------------------------------------------------------------------ helpers

	static ParticleSystem FindFlame(GameObject root) {
		foreach (ParticleSystem ps in root.GetComponentsInChildren<ParticleSystem>(true)) {
			if (ps.gameObject.name == "FlamePS") {
				return ps;
			}
		}
		throw new System.Exception("[RetroFlame] No FlamePS in " + root.name);
	}

	static ParticleSystem Child(ParticleSystem parent, string name) {
		Transform t = parent.transform.Find(name);
		if (t == null) {
			GameObject go = new GameObject(name);
			go.layer = parent.gameObject.layer;
			t = go.transform;
			t.SetParent(parent.transform, false);
		}
		t.localPosition = Vector3.zero;
		t.localRotation = Quaternion.identity;
		t.localScale = Vector3.one;
		ParticleSystem ps = t.GetComponent<ParticleSystem>();
		return ps != null ? ps : t.gameObject.AddComponent<ParticleSystem>();
	}

	static Gradient SteppedPalette() {
		Gradient g = new Gradient();
		g.mode = GradientMode.Fixed;
		var ck = new GradientColorKey[Palette.Length];
		for (int i = 0; i < Palette.Length; i++) {
			ck[i] = new GradientColorKey(Palette[i], PaletteEnds[i]);
		}
		g.SetKeys(ck, new[] { new GradientAlphaKey(1f, 0.82f), new GradientAlphaKey(0.7f, 0.92f), new GradientAlphaKey(0.35f, 1f) });
		return g;
	}

	static float Mid(ParticleSystem.MinMaxCurve c) {
		switch (c.mode) {
			case ParticleSystemCurveMode.TwoConstants: return (c.constantMin + c.constantMax) * 0.5f;
			case ParticleSystemCurveMode.Constant: return c.constant;
			default: return c.curveMultiplier;
		}
	}

	static float CurveAverage(AnimationCurve c) {
		const int n = 100;
		float sum = 0f;
		for (int i = 0; i < n; i++) {
			sum += c.Evaluate((i + 0.5f) / n);
		}
		return sum / n;
	}

	static string Arg(string name, string fallback) {
		string[] args = System.Environment.GetCommandLineArgs();
		for (int i = 0; i < args.Length - 1; i++) {
			if (args[i] == name) {
				return args[i + 1];
			}
		}
		return fallback;
	}

	// ------------------------------------------------------------------ placeholder art + materials

	static void EnsureAssets() {
		Directory.CreateDirectory(Dir);
		WriteTexture(FlameSheetPath, DrawFlameSheet(), FilterMode.Point);
		WriteTexture(GlowTexPath, DrawGlow(32), FilterMode.Bilinear);
		WriteTexture(EmberTexPath, Solid(2), FilterMode.Point);

		MakeMaterial(FlameMatPath, "Sprites/Default", FlameSheetPath, false);
		MakeMaterial(GlowMatPath, null, GlowTexPath, true);
		MakeMaterial(EmberMatPath, "Sprites/Default", EmberTexPath, false);
	}

	// Each frame is a white/grey flame silhouette; the particle colour tints it, so the grey
	// rim ends up a darker shade of whatever palette step the puff is on.
	static Texture2D DrawFlameSheet() {
		Texture2D tex = new Texture2D(Cell * Frames, Cell, TextureFormat.RGBA32, false);
		Color clear = new Color(1f, 1f, 1f, 0f);
		Color core = Color.white;
		Color mid = new Color(0.88f, 0.88f, 0.88f, 1f);
		Color rim = new Color(0.72f, 0.72f, 0.72f, 1f);

		for (int f = 0; f < Frames; f++) {
			float p = f / (float)(Frames - 1);           // 0 = fresh puff, 1 = burnt out
			var blobs = new List<Vector3>();              // x, y, radius (pixels, y up)
			float sway = Mathf.Sin(f * 2.1f) * 1.2f;
			if (p < 0.6f) {
				blobs.Add(new Vector3(8f, 6.5f + p * 1.5f, 5.2f - p * 1.2f));               // body
				blobs.Add(new Vector3(8f + sway, 10.5f + p * 2.5f, 3.0f - p * 1.5f));        // tongue
				blobs.Add(new Vector3(8f - sway * 0.6f, 13f + p * 2f, 1.6f - p * 1.2f));    // tip
			} else {
				float s = (p - 0.6f) / 0.4f;                  // breaking up into wisps
				blobs.Add(new Vector3(6.5f - s, 7.5f + s * 2f, 3.6f - s * 1.4f));
				blobs.Add(new Vector3(10f + s, 9f + s * 3f, 2.8f - s * 1.2f));
				blobs.Add(new Vector3(8f + sway, 12.5f + s * 2f, 1.5f - s * 0.6f));
			}
			for (int y = 0; y < Cell; y++) {
				for (int x = 0; x < Cell; x++) {
					float field = 0f;
					foreach (Vector3 b in blobs) {
						if (b.z <= 0f) continue;
						float dx = x + 0.5f - b.x, dy = y + 0.5f - b.y;
						field += b.z * b.z / Mathf.Max(dx * dx + dy * dy, 0.01f);
					}
					field += (Hash(x, y, f) - 0.5f) * 0.35f;  // chunky, hand-made edges
					Color c = field > 2.4f ? core : field > 1.5f ? mid : field > 1.05f ? rim : clear;
					tex.SetPixel(f * Cell + x, y, c);
				}
			}
		}
		tex.Apply();
		return tex;
	}

	static Texture2D DrawGlow(int size) {
		Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
		for (int y = 0; y < size; y++) {
			for (int x = 0; x < size; x++) {
				float dx = (x + 0.5f) / size * 2f - 1f, dy = (y + 0.5f) / size * 2f - 1f;
				float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
				tex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
			}
		}
		tex.Apply();
		return tex;
	}

	static Texture2D Solid(int size) {
		Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
		for (int y = 0; y < size; y++) for (int x = 0; x < size; x++) tex.SetPixel(x, y, Color.white);
		tex.Apply();
		return tex;
	}

	static float Hash(int x, int y, int f) {
		uint h = (uint)(x * 73856093) ^ (uint)(y * 19349663) ^ (uint)(f * 83492791);
		h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
		return (h & 0xffff) / 65535f;
	}

	static void WriteTexture(string path, Texture2D tex, FilterMode filter) {
		File.WriteAllBytes(path, tex.EncodeToPNG());
		Object.DestroyImmediate(tex);
		AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
		TextureImporter ti = (TextureImporter)AssetImporter.GetAtPath(path);
		ti.textureType = TextureImporterType.Default;
		ti.alphaIsTransparency = true;
		ti.mipmapEnabled = false;
		ti.filterMode = filter;
		ti.wrapMode = TextureWrapMode.Clamp;
		ti.textureCompression = TextureImporterCompression.Uncompressed;
		ti.npotScale = TextureImporterNPOTScale.None;
		ti.SaveAndReimport();
	}

	static void MakeMaterial(string path, string shaderName, string texPath, bool additive) {
		Shader shader = null;
		if (additive) {
			foreach (string n in new[] { "Legacy Shaders/Particles/Additive", "Mobile/Particles/Additive" }) {
				shader = Shader.Find(n);
				if (shader != null) break;
			}
		} else {
			shader = Shader.Find(shaderName);
		}
		if (shader == null) {
			throw new System.Exception("[RetroFlame] Shader not found for " + path);
		}
		Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
		if (m == null) {
			m = new Material(shader);
			AssetDatabase.CreateAsset(m, path);
		}
		m.shader = shader;
		m.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
		if (m.HasProperty("_TintColor")) {
			m.SetColor("_TintColor", new Color(0.5f, 0.5f, 0.5f, 0.5f));   // legacy particle shaders double this
		}
		EditorUtility.SetDirty(m);
		Debug.Log("[RetroFlame] " + Path.GetFileName(path) + " uses " + shader.name);
	}

	// ------------------------------------------------------------------ previews

	static void RenderPreviews(string label) {
		string outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "RetroFlamePreview"));
		Directory.CreateDirectory(outDir);
		EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

		float[] times = { 0.12f, 0.3f, 0.5f, 0.75f };
		const float pxPerUnit = 128f;   // orthographic size 4.2 at 1080p, as in Main.unity

		foreach (Weapon wp in Weapons) {
			GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(wp.prefab);
			GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
			go.transform.position = Vector3.zero;
			ParticleSystem flame = FindFlame(go);
			foreach (ParticleSystem ps in flame.GetComponentsInChildren<ParticleSystem>(true)) {
				ps.useAutoRandomSeed = false;
				ps.randomSeed = 1234;
			}

			GameObject camGo = new GameObject("PreviewCam");
			Camera cam = camGo.AddComponent<Camera>();
			cam.orthographic = true;
			cam.orthographicSize = 1.0f;
			cam.clearFlags = CameraClearFlags.SolidColor;
			cam.backgroundColor = new Color(0.07f, 0.06f, 0.09f);
			float reach = Mid(flame.main.startSpeed) * Mid(flame.main.startLifetime);
			Vector3 dir = flame.transform.TransformDirection(Quaternion.Euler(flame.shape.rotation) * Vector3.forward).normalized;
			Vector3 nozzle = flame.transform.TransformPoint(flame.shape.position);
			Vector3 mid = nozzle + dir * reach * 0.45f;
			int w = Mathf.CeilToInt((Mathf.Abs(dir.x) * reach + 1.6f) * pxPerUnit);
			int h = Mathf.CeilToInt((Mathf.Abs(dir.y) * reach + 1.4f) * pxPerUnit);
			cam.orthographicSize = h / (2f * pxPerUnit);
			camGo.transform.position = new Vector3(mid.x, mid.y + 0.15f, -10f);

			RenderTexture rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
			cam.targetTexture = rt;
			Texture2D strip = new Texture2D(w, h * times.Length, TextureFormat.RGB24, false);
			for (int i = 0; i < times.Length; i++) {
				flame.Simulate(times[i], true, true, true);
				cam.Render();
				RenderTexture.active = rt;
				Texture2D shot = new Texture2D(w, h, TextureFormat.RGB24, false);
				shot.ReadPixels(new Rect(0, 0, w, h), 0, 0);
				shot.Apply();
				strip.SetPixels(0, h * (times.Length - 1 - i), w, h, shot.GetPixels());
				Object.DestroyImmediate(shot);
			}
			strip.Apply();
			RenderTexture.active = null;
			cam.targetTexture = null;
			string file = Path.Combine(outDir, label + "_" + Path.GetFileNameWithoutExtension(wp.prefab) + ".png");
			File.WriteAllBytes(file, strip.EncodeToPNG());
			Debug.Log("[RetroFlame] wrote " + file);
			Object.DestroyImmediate(strip);
			Object.DestroyImmediate(rt);
			Object.DestroyImmediate(camGo);
			Object.DestroyImmediate(go);
		}
	}
}
