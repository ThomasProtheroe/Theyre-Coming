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
	public void Waves_Coop_FollowTheFormula () {
		const int waves = 30;
		int normal = Constants.ENEMY_TYPE_NORMAL, runner = Constants.ENEMY_TYPE_RUNNER, spitter = Constants.ENEMY_TYPE_SPITTER;
		double[] solo = new double[waves + 1], soloTime = new double[waves + 1];
		double[] coop = new double[waves + 1], coopTime = new double[waves + 1];
		double[] soloRunners = new double[waves + 1], soloSpitters = new double[waves + 1];
		double[] runners = new double[waves + 1], spitters = new double[waves + 1], biggest = new double[waves + 1];
		SpawnMap.setMode ("endless");
		for (int run = 0; run < Runs; run++) {
			SpawnMap.startEndlessMode ();
			for (int w = 1; w <= waves; w++) {
				SpawnMap.buildWave (0f);
				List<SpawnInstance> wave = DrainWave ();
				solo[w] += wave.Sum (s => s.spawnCount) / (double)Runs;
				soloRunners[w] += wave.Where (s => s.enemyType == runner).Sum (s => s.spawnCount) / (double)Runs;
				soloSpitters[w] += wave.Where (s => s.enemyType == spitter).Sum (s => s.spawnCount) / (double)Runs;
				soloTime[w] += (wave.Max (s => s.spawnTime) - SpawnMap.WaveLeadTime) / Runs;
			}
			SpawnMap.startEndlessMode (true);
			for (int w = 1; w <= waves; w++) {
				SpawnMap.buildWave (100f);
				List<SpawnInstance> wave = DrainWave ();
				string at = "co-op wave " + w + " (run " + run + ")";
				int total = wave.Sum (s => s.spawnCount);

				Assert.IsTrue (wave.All (s => s.spawnCount > 0), "Empty spawn on " + at);
				Assert.IsTrue (wave.All (s => s.enemyType == normal || s.enemyType == runner || s.enemyType == spitter), "Unexpected enemy on " + at);
				Assert.That (total, Is.InRange (SpawnMap.coopEnemyAverage (w) * 0.9f - 1f, SpawnMap.coopEnemyAverage (w) * 1.1f + 1f), "Enemy count on " + at);
				Assert.AreEqual (100f + SpawnMap.WaveLeadTime, wave[0].spawnTime, 0.01f, "First group on " + at);
				for (int i = 1; i < wave.Count; i++) {
					float gap = wave[i].spawnTime - wave[i - 1].spawnTime;
					Assert.IsTrue (gap == 0f || (gap >= 12.7f && gap <= 17.3f), "Gap of " + gap + "s between groups on " + at);
				}
				if (w < 3) Assert.IsFalse (wave.Any (s => s.enemyType == runner), "Runner on " + at);
				if (w < 4) Assert.IsFalse (wave.Any (s => s.enemyType == spitter), "Spitter on " + at);

				coop[w] += total / (double)Runs;
				coopTime[w] += (wave.Max (s => s.spawnTime) - 100f - SpawnMap.WaveLeadTime) / Runs;
				runners[w] += wave.Where (s => s.enemyType == runner).Sum (s => s.spawnCount) / (double)Runs;
				spitters[w] += wave.Where (s => s.enemyType == spitter).Sum (s => s.spawnCount) / (double)Runs;
				biggest[w] += wave.GroupBy (s => s.spawnTime).Max (g => g.Sum (s => s.spawnCount)) / (double)Runs;
			}
		}
		TestContext.Out.WriteLine ("wave | enemies, over (solo) | enemies, over (co-op) | pace vs solo | runners solo/co-op | spitters solo/co-op | biggest group");
		for (int w = 1; w <= waves; w++) {
			double pace = (coop[w] / coopTime[w]) / (solo[w] / soloTime[w]);
			TestContext.Out.WriteLine ("{0,4} | {1,5:0} {2,5:0}s | {3,5:0} {4,5:0}s | {5:0.00}x | {6,5:0.0} {7,5:0.0} | {8,5:0.0} {9,5:0.0} | {10,5:0.0}",
				w, solo[w], soloTime[w], coop[w], coopTime[w], pace, soloRunners[w], runners[w], soloSpitters[w], spitters[w], biggest[w]);
			Assert.Less (pace, 2.0, "Co-op wave " + w + " spawns at double solo's pace");
			if (w > 2) Assert.That (runners[w] / soloRunners[w], Is.InRange (1.3, 1.7), "Runners vs solo in co-op wave " + w);
			Assert.Greater (coop[w], solo[w] * 1.35, "Co-op wave " + w + " should be well above solo");
			if (w > 1) Assert.Greater (coop[w], coop[w - 1], "Co-op wave " + w + " isn't bigger than the one before");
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
