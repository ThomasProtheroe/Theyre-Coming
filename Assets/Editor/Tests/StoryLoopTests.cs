using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

// Play-mode smoke test of the standard game's day/night loop, run from the editor test runner:
// intro -> prep -> night 1 siege -> clear it -> "Night 1 Survived" + dawn -> sleep -> night 2.
// It drives the game through its own methods (no keyboard input) at a raised time scale, and fails
// on any error logged along the way.
public class StoryLoopTests {

	const BindingFlags Priv = BindingFlags.NonPublic | BindingFlags.Instance;
	const float TimeScale = 8f;
	const float RealTimeout = 60f;   // seconds of real time per stage before giving up

	int savedTutorialPlay;
	bool hadTutorialPlay;

	[UnitySetUp]
	public IEnumerator SetUp () {
		// GameController.Awake consumes PlayerPrefs "tutorialPlay"; keep the player's value intact
		hadTutorialPlay = PlayerPrefs.HasKey ("tutorialPlay");
		savedTutorialPlay = PlayerPrefs.GetInt ("tutorialPlay");
		PlayerPrefs.SetInt ("tutorialPlay", 0);   // no tutorial hold on the prep countdown
		yield return new EnterPlayMode ();
	}

	[UnityTearDown]
	public IEnumerator TearDown () {
		Time.timeScale = 1f;
		yield return new ExitPlayMode ();
		if (hadTutorialPlay) PlayerPrefs.SetInt ("tutorialPlay", savedTutorialPlay); else PlayerPrefs.DeleteKey ("tutorialPlay");
		PlayerPrefs.Save ();
	}

	[UnityTest, Timeout (900000)]
	public IEnumerator StoryMode_NightDowntimeSleepCycle () {
		// --- start a standard game, as the main menu's New Game does
		Scenes.Load ("Main", "gameMode", "story");
		yield return WaitUntil (() => Object.FindFirstObjectByType<GameController> () != null && SceneManager.GetActiveScene ().name == "Main", "Main scene to load");
		yield return null;   // let Start run
		GameController gc = Object.FindFirstObjectByType<GameController> ();
		Assert.AreEqual ("story", gc.getGameMode ());

		// --- skip the intro the way the skip button does
		gc.StopCoroutine ("playIntro");
		gc.StopCoroutine ("introFade");
		gc.hideDialog ();
		typeof (GameController).GetMethod ("stopIntro", Priv).Invoke (gc, null);
		Assert.AreEqual ("prep", gc.getPhase (), "Intro should lead into the prep countdown");

		// --- end the prep countdown
		int prep = (int)typeof (GameController).GetField ("currentPrepTime", Priv).GetValue (gc);
		typeof (GameController).GetField ("timer", Priv).SetValue (gc, (float)prep);
		yield return WaitUntil (() => gc.getPhase () == "siege", "night 1 to start after prep");
		Assert.AreEqual (2, SpawnMap.getNight (), "Night 1's wave should have been built");

		// --- fight night 1: keep killing whatever spawns until the night ends
		Players.First.isInvulnerable = true;   // stands idle; a few zombies always get a hit in at this speed
		Time.timeScale = TimeScale;
		yield return KillEnemiesUntil (gc, () => gc.getPhase () == "downtime", "night 1 to end");
		Time.timeScale = 1f;

		// --- morning: title card and dawn sky
		Assert.IsNotNull (GameObject.Find ("TitleCardText"), "No \"Night N Survived\" card at the end of the night");
		yield return WaitReal (1.5f);   // WaitForSeconds isn't honoured by the edit-mode runner's coroutines
		SpriteRenderer dawn = GameObject.Find ("DawnSky")?.GetComponent<SpriteRenderer> ();
		Assert.IsNotNull (dawn, "No dawn sky layer");
		Assert.Greater (dawn.color.a, 0.05f, "Dawn sky isn't fading in");

		// --- sleep -> night 2
		Bed bed = Object.FindFirstObjectByType<Bed> ();
		Assert.IsNotNull (bed, "No bed in the scene");
		Time.timeScale = TimeScale;
		bed.interact (Players.First);
		yield return WaitUntil (() => gc.getPhase () == "siege", "sleeping to start night 2");
		Time.timeScale = 1f;
		Assert.AreEqual (3, SpawnMap.getNight (), "Night 2's wave should have been built");
		Assert.AreEqual (0f, dawn.color.a, 0.001f, "Should wake up to the night sky");
		PlayerController player = Object.FindFirstObjectByType<PlayerController> ();
		Assert.IsFalse (player.isBusy, "Player still busy after waking up");
	}

	// ------------------------------------------------------------------ helpers

	static void Progress (string stage) {
		Debug.Log (string.Format ("[StoryLoop] {0}: frame {1}, real {2:0.0}s, game time {3:0.0}s, timeScale {4}", stage, Time.frameCount, Time.realtimeSinceStartup, Time.time, Time.timeScale));
	}

	static IEnumerator WaitUntil (System.Func<bool> condition, string what) {
		Progress ("waiting for " + what);
		float start = Time.realtimeSinceStartup;
		while (!condition ()) {
			if (Time.realtimeSinceStartup - start > RealTimeout) Assert.Fail ("Timed out waiting for " + what);
			yield return null;
		}
	}

	static IEnumerator WaitReal (float seconds) {
		float end = Time.realtimeSinceStartup + seconds;
		while (Time.realtimeSinceStartup < end) yield return null;
	}

	static IEnumerator KillEnemiesUntil (GameController gc, System.Func<bool> done, string what) {
		FieldInfo enemiesField = typeof (GameController).GetField ("enemies", Priv);
		FieldInfo isDeadField = typeof (Enemy).GetField ("isDead", Priv);
		float start = Time.realtimeSinceStartup;
		int ticks = 0;
		while (!done ()) {
			if (Time.realtimeSinceStartup - start > RealTimeout) Assert.Fail ("Timed out waiting for " + what);
			if (++ticks % 20 == 0) Progress ("fighting, " + ((List<Enemy>)enemiesField.GetValue (gc)).Count + " enemies alive, players: " + string.Join (", ", Players.All.Select (p => p.name + " health " + p.health + (p.isDead ? " DEAD" : ""))));
			var enemies = ((List<Enemy>)enemiesField.GetValue (gc)).ToList ();
			foreach (Enemy e in enemies) {
				if (e != null && !(bool)isDeadField.GetValue (e)) e.killEnemy ();
			}
			yield return WaitReal (0.25f);
		}
	}
}
