using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

// Game rules that don't need a scene: wave generation, scavenging rolls, recipe matching.
// Randomised systems are checked over many runs, so a rare bad roll still gets caught.
public class RulesTests {

	const int Runs = 300;

	// SpawnMap.buildWave logs several lines per wave; thousands of simulated waves would flood the log
	[SetUp] public void MuteLog () { Debug.unityLogger.logEnabled = false; }
	[TearDown] public void UnmuteLog () { Debug.unityLogger.logEnabled = true; }

	static List<SpawnInstance> DrainWave () {
		var spawns = new List<SpawnInstance> ();
		SpawnInstance s;
		while ((s = SpawnMap.getNextSpawn ()) != null) spawns.Add (s);
		return spawns;
	}

	// ------------------------------------------------------------------ waves

	[Test]
	public void Waves_StoryNights_FollowTheRules () {
		for (int run = 0; run < Runs; run++) {
			SpawnMap.setMode ("story");
			SpawnMap.startStoryMode ();
			for (int night = 1; night <= SpawnMap.StoryBossNight + 2; night++) {
				SpawnMap.buildWave (0f);
				List<SpawnInstance> wave = DrainWave ();
				string at = "night " + night + " (run " + run + ")";

				Assert.IsNotEmpty (wave, "Empty wave on " + at);
				for (int i = 1; i < wave.Count; i++) {
					Assert.GreaterOrEqual (wave[i].spawnTime, wave[i - 1].spawnTime, "Spawns out of time order on " + at);
				}
				Assert.IsTrue (wave.All (s => s.spawnCount >= 0), "Negative spawn count on " + at);
				Assert.GreaterOrEqual (wave.Min (s => s.spawnTime), SpawnMap.WaveLeadTime - 0.01f, "Enemies before the lead time on " + at);

				if (night <= 2) Assert.IsFalse (wave.Any (s => s.enemyType == Constants.ENEMY_TYPE_RUNNER && s.spawnCount > 0), "Runner on " + at);
				if (night <= 3) Assert.IsFalse (wave.Any (s => s.enemyType == Constants.ENEMY_TYPE_SPITTER && s.spawnCount > 0), "Spitter on " + at);

				int bosses = wave.Count (s => s.enemyType == Constants.ENEMY_TYPE_BOSS);
				if (night == SpawnMap.StoryBossNight) {
					Assert.AreEqual (1, bosses, "Gramps should appear exactly once on " + at);
					float bossTime = wave.First (s => s.enemyType == Constants.ENEMY_TYPE_BOSS).spawnTime;
					Assert.GreaterOrEqual (bossTime, 90f, "Gramps too early for his build-up dialog on " + at);
					Assert.AreEqual (bossTime, SpawnMap.getBossSpawnTime (), 0.01f, "Reported boss time doesn't match the spawn");
				} else {
					Assert.AreEqual (0, bosses, "Unexpected boss on " + at);
					Assert.Less (SpawnMap.getBossSpawnTime (), 0f, "Boss time reported on a non-boss " + at);
				}
			}
		}
	}

	[Test]
	public void Waves_Endless_NeverHasABoss () {
		SpawnMap.setMode ("endless");
		SpawnMap.startEndlessMode ();
		for (int wave = 1; wave <= 15; wave++) {
			SpawnMap.buildWave (0f);
			Assert.IsFalse (DrainWave ().Any (s => s.enemyType == Constants.ENEMY_TYPE_BOSS), "Boss in endless wave " + wave);
		}
	}

	[Test]
	public void Waves_GetBiggerOverTime () {
		// average enemy count per night should rise night over night
		var totals = new double[11];
		for (int run = 0; run < Runs; run++) {
			SpawnMap.setMode ("story");
			SpawnMap.startStoryMode ();
			for (int night = 1; night <= 10; night++) {
				SpawnMap.buildWave (0f);
				totals[night] += DrainWave ().Where (s => s.enemyType != Constants.ENEMY_TYPE_BOSS).Sum (s => s.spawnCount);
			}
		}
		for (int night = 2; night <= 10; night++) {
			Assert.Greater (totals[night], totals[night - 1], "Night " + night + " isn't bigger than night " + (night - 1) + " on average");
		}
	}

	// ------------------------------------------------------------------ scavenging

	[Test]
	public void Scavenge_RollsStayWithinLimits () {
		ScavengeTable.load (Path.Combine (Application.streamingAssetsPath, "ScavengeMaster.csv"));
		foreach (ScavengeLocation location in ScavengeTable.getLocations ()) {
			for (int i = 0; i < 2000; i++) {
				List<ScavengeEntry> finds = ScavengeTable.roll (location);
				Assert.That (finds.Count, Is.InRange (ScavengeTable.MinLoot, ScavengeTable.MaxLoot), location.name + " trip size");
				Assert.IsTrue (finds.All (f => f.prefab != null || f.supply != null), location.name + ": a find with neither item nor supply");
			}
		}
	}

	[Test]
	public void Scavenge_HardwareStoreAlwaysHasTape () {
		ScavengeTable.load (Path.Combine (Application.streamingAssetsPath, "ScavengeMaster.csv"));
		ScavengeLocation hardware = ScavengeTable.getLocations ().FirstOrDefault (l => l.name == "Hardware Store");
		Assert.IsNotNull (hardware, "No Hardware Store");
		for (int i = 0; i < 2000; i++) {
			Assert.IsTrue (ScavengeTable.roll (hardware).Any (f => f.prefab != null && f.prefab.GetComponent<Item> ().type == "DuctTape"),
				"Hardware Store trip without its guaranteed tape");
		}
	}

	[Test]
	public void Scavenge_FirstAidSuppliesOnlyFromDepartmentStore () {
		ScavengeTable.load (Path.Combine (Application.streamingAssetsPath, "ScavengeMaster.csv"));
		foreach (ScavengeLocation l in ScavengeTable.getLocations ()) {
			bool has = l.entries.Any (e => e.supply == "FirstAid");
			Assert.AreEqual (l.name == "Department Store", has, l.name + " first aid supplies");
		}
	}

	// ------------------------------------------------------------------ recipes

	[Test]
	public void Recipes_MatchEitherWayRound () {
		RecipeBook.loadRecipes (Path.Combine (Application.streamingAssetsPath, "RecipeMaster.csv"));
		Assert.IsTrue (RecipeBook.canCraft ("DuctTape", "KitchenKnife"));
		Assert.IsTrue (RecipeBook.canCraft ("KitchenKnife", "DuctTape"));
		Assert.AreEqual (RecipeBook.comboKey ("A", "B"), RecipeBook.comboKey ("B", "A"));
		Assert.IsFalse (RecipeBook.canCraft ("DuctTape", "NotAnItem"));
	}

	[Test]
	public void Recipes_TutorialChainWorks () {
		// tutorial: knife + tape -> taped blade, taped blade + broom -> makeshift spear
		RecipeBook.loadRecipes (Path.Combine (Application.streamingAssetsPath, "RecipeMaster.csv"));
		AssertProduces ("KitchenKnife", "DuctTape", "TapedBlade");
		AssertProduces ("TapedBlade", "Broom", "MakeshiftSpearBlade");
	}

	[Test]
	public void Recipes_MissingPrefabsCantBeCrafted () {
		// recipes whose product prefab doesn't exist must be uncraftable rather than throw
		RecipeBook.loadRecipes (Path.Combine (Application.streamingAssetsPath, "RecipeMaster.csv"));
		Assert.IsFalse (RecipeBook.canCraft ("GlassBottle", "Bleach"));
		Assert.IsNull (RecipeBook.tryCraft ("GlassBottle", "Bleach"));
	}

	[Test]
	public void Recipes_LoadingTwiceDoesNotDuplicate () {
		string path = Path.Combine (Application.streamingAssetsPath, "RecipeMaster.csv");
		RecipeBook.loadRecipes (path);
		int once = RecipeBook.getRecipes ().Count;
		RecipeBook.loadRecipes (path);
		Assert.AreEqual (once, RecipeBook.getRecipes ().Count);
	}

	static void AssertProduces (string a, string b, string productType) {
		Result result = RecipeBook.tryCraft (a, b);
		Assert.IsNotNull (result, a + " + " + b + " should craft");
		try {
			Assert.AreEqual (productType, result.product.GetComponent<Item> ().type, a + " + " + b);
		} finally {
			Object.DestroyImmediate (result.product);
		}
	}
}
