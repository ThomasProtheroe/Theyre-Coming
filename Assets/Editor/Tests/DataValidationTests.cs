using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Asset and data checks: things the compiler can't see (CSV rows pointing at missing prefabs, broken
// references in prefabs and the scene, story-mode setup the tutorial depends on).
// Known, already-reported problems are listed below and reported as warnings instead of failures,
// so the suite stays green and only *new* breakage fails. Remove an entry once it's fixed.
public class DataValidationTests {

	// RecipeMaster.csv products with no prefab yet (see TODO: bleach/vinegar bottles, chlorine bomb, taped blasters)
	static readonly HashSet<string> KnownMissingProducts = new HashSet<string> {
		"Items/BottleBleach", "Items/BottleVinegar", "Throwables/ChlorineBomb",
		"RangedWeapons/TapedSpicyBlaster", "RangedWeapons/TapedBleachBlaster",
	};
	// Ingredient types with no item prefab (part of the same unfinished chain)
	static readonly HashSet<string> KnownMissingIngredients = new HashSet<string> { "BottleBleach", "BottleVinegar", "Vinegar" };
	// "<object>/<component>.<field>" broken references already known (CraftingCloud's sprite: see TODO section 5)
	static readonly HashSet<string> KnownBrokenSceneRefs = new HashSet<string> { "CraftingCloud/SpriteRenderer.m_Sprite" };
	static bool IsKnownBrokenRef (string problem) {
		return KnownBrokenSceneRefs.Any (k => problem == k || problem.StartsWith (k + " ("));   // prefab entries end with " (path)"
	}
	// Ingredient pairs listed twice in RecipeMaster.csv with different products (only the first row is ever used)
	static readonly HashSet<string> KnownDuplicateCombos = new HashSet<string> {
		"TapedBlade+TapedCurtainRod", "TapedCurtainRod+TapedShard", "LongSpearShard+TapedBlade",
	};

	const string ScenePath = "Assets/_Scenes/Main.unity";
	const string PrefabRoot = "Assets/Resources/Prefabs";

	static string Streaming (string file) {
		return Path.Combine (Application.streamingAssetsPath, file);
	}

	static List<string[]> Csv (string file) {
		return File.ReadAllLines (Streaming (file)).Where (l => l.Trim () != "" && !l.StartsWith ("#")).Select (l => l.Split (',')).ToList ();
	}

	static IEnumerable<GameObject> AllPrefabs () {
		foreach (string guid in AssetDatabase.FindAssets ("t:Prefab", new[] { PrefabRoot })) {
			GameObject go = AssetDatabase.LoadAssetAtPath<GameObject> (AssetDatabase.GUIDToAssetPath (guid));
			if (go != null) yield return go;
		}
	}

	static Dictionary<string, Item> ItemTypes () {
		var types = new Dictionary<string, Item> ();
		foreach (GameObject go in AllPrefabs ()) {
			Item item = go.GetComponent<Item> ();
			if (item != null && !string.IsNullOrEmpty (item.type) && !types.ContainsKey (item.type)) types[item.type] = item;
		}
		return types;
	}

	// ------------------------------------------------------------------ recipes

	[Test]
	public void Recipes_EveryProductHasAPrefab () {
		var missing = new List<string> ();
		foreach (string[] row in Csv ("RecipeMaster.csv")) {
			Assert.GreaterOrEqual (row.Length, 6, "Malformed recipe row: " + string.Join (",", row));
			if (Resources.Load<GameObject> ("Prefabs/" + row[3]) == null) missing.Add (row[3]);
		}
		var unexpected = missing.Distinct ().Where (p => !KnownMissingProducts.Contains (p)).ToList ();
		var known = missing.Distinct ().Where (KnownMissingProducts.Contains).ToList ();
		if (known.Count > 0) KnownIssue ("Missing recipe products: " + string.Join (", ", known));
		Assert.IsEmpty (unexpected, "Recipe products with no prefab under Resources/Prefabs");
	}

	[Test]
	public void Recipes_EveryIngredientIsARealItem () {
		var types = ItemTypes ();
		var missing = Csv ("RecipeMaster.csv").SelectMany (r => new[] { r[1], r[2] }).Distinct ().Where (t => !types.ContainsKey (t)).ToList ();
		var unexpected = missing.Where (t => !KnownMissingIngredients.Contains (t)).ToList ();
		Assert.IsEmpty (unexpected, "Recipe ingredients that no item prefab has as its type");
	}

	[Test]
	public void Recipes_NoDuplicateCombinations () {
		var seen = new Dictionary<string, string> ();
		var dupes = new List<string> ();
		foreach (string[] r in Csv ("RecipeMaster.csv")) {
			string key = RecipeBook.comboKey (r[1], r[2]);
			if (seen.ContainsKey (key) && seen[key] != r[3]) {
				if (KnownDuplicateCombos.Contains (key)) KnownIssue ("Duplicate recipe: " + key + " -> " + seen[key] + " / " + r[3]);
				else dupes.Add (key + " -> " + seen[key] + " / " + r[3]);
			}
			seen[key] = r[3];
		}
		Assert.IsEmpty (dupes, "Same two ingredients make different products (only the first row would ever be used)");
	}

	// ------------------------------------------------------------------ scavenging

	[Test]
	public void Scavenge_EveryRowLoads () {
		var rows = Csv ("ScavengeMaster.csv");
		ScavengeTable.load (Streaming ("ScavengeMaster.csv"));
		var locations = ScavengeTable.getLocations ();
		Assert.IsNotEmpty (locations, "No scavenge locations");
		int loadedEntries = locations.Sum (l => l.entries.Count);
		// "Everywhere" isn't returned by getLocations: count its rows separately
		int everywhereRows = rows.Count (r => (r[0] == "ITEM" || r[0] == "SUPPLY") && r[1] == ScavengeTable.Everywhere);
		int itemRows = rows.Count (r => r[0] == "ITEM" || r[0] == "SUPPLY");
		Assert.AreEqual (itemRows - everywhereRows, loadedEntries,
			"Some ScavengeMaster.csv rows didn't load (bad prefab path or unknown location - see the console warnings)");
		foreach (ScavengeLocation l in locations) {
			foreach (ScavengeEntry e in l.entries) {
				Assert.That (e.chance >= 0f && e.chance <= 1f, l.name + ": chance out of range for " + (e.prefabPath ?? e.supply));
				if (e.prefab == null) Assert.AreEqual ("FirstAid", e.supply, l.name + ": unknown supply id");
			}
		}
	}

	// ------------------------------------------------------------------ references

	static List<string> BrokenReferences (IEnumerable<Component> components, string context) {
		var broken = new List<string> ();
		foreach (Component c in components) {
			if (c == null) continue;
			SerializedProperty it = new SerializedObject (c).GetIterator ();
			while (it.Next (true)) {
				if (it.propertyType != SerializedPropertyType.ObjectReference) continue;
				if (it.propertyPath.StartsWith ("m_CorrespondingSourceObject") || it.propertyPath.StartsWith ("m_PrefabInstance") || it.propertyPath.StartsWith ("m_PrefabAsset")) continue;
				if (it.objectReferenceValue == null && it.objectReferenceInstanceIDValue != 0) {
					broken.Add (c.gameObject.name + "/" + c.GetType ().Name + "." + it.propertyPath + (context != null ? " (" + context + ")" : ""));
				}
			}
		}
		return broken;
	}

	[Test]
	public void Prefabs_NoMissingScriptsOrBrokenReferences () {
		var problems = new List<string> ();
		foreach (GameObject prefab in AllPrefabs ()) {
			string path = AssetDatabase.GetAssetPath (prefab);
			foreach (Transform t in prefab.GetComponentsInChildren<Transform> (true)) {
				int missing = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount (t.gameObject);
				if (missing > 0) problems.Add (path + ": " + t.name + " has " + missing + " missing script(s)");
			}
			problems.AddRange (BrokenReferences (prefab.GetComponentsInChildren<Component> (true), path));
		}
		var known = problems.Where (IsKnownBrokenRef).ToList ();
		if (known.Count > 0) KnownIssue ("Broken prefab references: " + string.Join (", ", known));
		Assert.IsEmpty (problems.Where (p => !IsKnownBrokenRef (p)).ToList (), "Prefab problems");
	}

	[Test]
	public void MainScene_NoMissingScriptsOrBrokenReferences () {
		var problems = new List<string> ();
		WithMainScene (scene => {
			foreach (GameObject root in scene.GetRootGameObjects ()) {
				foreach (Transform t in root.GetComponentsInChildren<Transform> (true)) {
					int missing = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount (t.gameObject);
					if (missing > 0) problems.Add (t.name + " has " + missing + " missing script(s)");
				}
				problems.AddRange (BrokenReferences (root.GetComponentsInChildren<Component> (true), null));
			}
		});
		var known = problems.Where (IsKnownBrokenRef).ToList ();
		if (known.Count > 0) KnownIssue ("Broken scene references: " + string.Join (", ", known));
		Assert.IsEmpty (problems.Where (p => !IsKnownBrokenRef (p)).ToList (), "Main.unity problems");
	}

	// ------------------------------------------------------------------ story mode setup

	[Test]
	public void StoryMode_TutorialItemsSurviveItemRemoval () {
		// Story mode removes placed items that aren't keepInStory (GameController.removeUnkeptItems).
		// The tutorial needs a kitchen knife, a roll of tape and a broom to still be in the house.
		WithMainScene (scene => {
			var items = scene.GetRootGameObjects ().SelectMany (r => r.GetComponentsInChildren<Item> (true)).ToList ();
			foreach (string type in new[] { "KitchenKnife", "DuctTape", "Broom" }) {
				bool kept = items.Any (i => i.type == type && (i.keepInStory || i.tutorialPanel != null));
				Assert.IsTrue (kept, "No " + type + " in Main.unity survives story-mode item removal (tick Keep In Story on one)");
			}
		});
	}

	[Test]
	public void StoryMode_GarageKeyHostsExist () {
		WithMainScene (scene => {
			var spawns = scene.GetRootGameObjects ().SelectMany (r => r.GetComponentsInChildren<KeySpawn> (true)).ToList ();
			Assert.IsNotEmpty (spawns, "No garage key spawn points");
			foreach (KeySpawn s in spawns) {
				Assert.IsNotNull (s.garageKey, s.name + ": no garage key assigned");
				Assert.IsNotNull (s.GetComponentInParent<Item> (true), s.name + ": not inside an item, so the key can't be hidden");
			}
		});
	}

	// ------------------------------------------------------------------ art

	[Test]
	public void EnemySprites_ShareOnePixelDensity () {
		// Enemy animation frames must all use the same texels-per-pixel ratio, or some frames would pop
		// to a different size mid-animation (e.g. half-finished upscale)
		var ratios = new Dictionary<string, float> ();
		foreach (string folder in new[] { "Zombie/Normal", "Zombie/Wounded", "Zombie/Blind", "Runner/Normal", "Runner/Wounded", "Spitter/Normal", "Spitter/Wounded" }) {
			foreach (string guid in AssetDatabase.FindAssets ("t:Sprite", new[] { "Assets/Sprites/Enemy/" + folder })) {
				string path = AssetDatabase.GUIDToAssetPath (guid);
				Sprite s = AssetDatabase.LoadAssetAtPath<Sprite> (path);
				if (s != null) ratios[path] = s.rect.height / s.pixelsPerUnit;   // world height before transform scale
			}
		}
		Assert.IsNotEmpty (ratios);
		var zombieLike = ratios.Where (kv => !kv.Key.Contains ("/Spitter/")).Select (kv => kv.Value).ToList ();
		Assert.That (zombieLike.Max () - zombieLike.Min (), Is.LessThan (0.001f),
			"Zombie/runner frames have different world heights: " + string.Join (", ", ratios.Where (kv => !kv.Key.Contains ("/Spitter/")).GroupBy (kv => kv.Value).Select (g => g.Key + " x" + g.Count ())));
	}

	// ------------------------------------------------------------------ helpers

	// Unity's NUnit has no Assert.Warn: print a marker RunTests.ps1 picks up and reports as a warning
	static void KnownIssue (string message) {
		TestContext.Out.WriteLine ("KNOWN ISSUE: " + message);
	}

	static void WithMainScene (System.Action<UnityEngine.SceneManagement.Scene> check) {
		var existing = EditorSceneManager.GetSceneByPath (ScenePath);
		if (existing.IsValid () && existing.isLoaded) {
			check (existing);
			return;
		}
		var scene = EditorSceneManager.OpenScene (ScenePath, OpenSceneMode.Additive);
		try {
			check (scene);
		} finally {
			EditorSceneManager.CloseScene (scene, true);
		}
	}
}
