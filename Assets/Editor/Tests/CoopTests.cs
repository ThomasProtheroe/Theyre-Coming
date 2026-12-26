using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

// Play-mode tests of local co-op (endless mode with two players): separate HUDs, cameras and items,
// enemies hunting the closest player, going down and being revived, and game over only when both are
// down. Players are driven by setting their input fields, not the keyboard.
public class CoopTests {

	const BindingFlags Priv = BindingFlags.NonPublic | BindingFlags.Instance;
	const float RealTimeout = 60f;

	int savedTutorialPlay;
	bool hadTutorialPlay;
	GameController gc;
	PlayerController p1, p2;

	[UnitySetUp]
	public IEnumerator SetUp () {
		hadTutorialPlay = PlayerPrefs.HasKey ("tutorialPlay");
		savedTutorialPlay = PlayerPrefs.GetInt ("tutorialPlay");
		PlayerPrefs.SetInt ("tutorialPlay", 0);
		yield return new EnterPlayMode ();
	}

	[UnityTearDown]
	public IEnumerator TearDown () {
		Time.timeScale = 1f;
		yield return new ExitPlayMode ();
		if (hadTutorialPlay) PlayerPrefs.SetInt ("tutorialPlay", savedTutorialPlay); else PlayerPrefs.DeleteKey ("tutorialPlay");
		PlayerPrefs.Save ();
	}

	IEnumerator StartGame (string mode, string players) {
		GameController previous = Object.FindFirstObjectByType<GameController> ();
		Scenes.setParam ("players", players);
		Scenes.Load ("Main", "gameMode", mode);
		yield return WaitUntil (() => previous == null && SceneManager.GetActiveScene ().name == "Main" && Object.FindFirstObjectByType<GameController> () != null, "Main scene to load");
		yield return null;
		yield return null;
		gc = Object.FindFirstObjectByType<GameController> ();
		// skip the intro
		gc.StopCoroutine ("playIntro");
		gc.StopCoroutine ("introFade");
		gc.hideDialog ();
		typeof (GameController).GetMethod ("stopIntro", Priv).Invoke (gc, null);
		// take over the controls
		foreach (PlayerController p in Players.All) {
			typeof (PlayerController).GetField ("cinematicControl", Priv).SetValue (p, true);
			p.moveInput = 0f;
		}
		yield return WaitReal (0.3f);   // let the intro's walk-in come to a stop
		p1 = Players.All[0];
		p2 = Players.All.Count > 1 ? Players.All[1] : null;
	}

	[UnityTest, Timeout (300000)]
	public IEnumerator OnePlayer_InEveryOtherMode () {
		yield return StartGame ("endless", "1");
		Assert.AreEqual (1, Players.All.Count);
		Assert.IsFalse (CoopController.isCoop);
		Assert.AreEqual (new Rect (0f, 0f, 1f, 1f), p1.view.GetComponent<Camera> ().rect, "One player should get the full screen");
		yield return StartGame ("story", "2");
		Assert.AreEqual (1, Players.All.Count, "Co-op is endless only for now");
	}

	[UnityTest, Timeout (300000)]
	public IEnumerator Coop_PlayersAreIndependent () {
		yield return StartGame ("endless", "2");
		Assert.AreEqual (2, Players.All.Count);
		Assert.IsTrue ((bool)typeof (SpawnMap).GetField ("coop", BindingFlags.NonPublic | BindingFlags.Static).GetValue (null), "Not using the co-op waves");
		Assert.AreNotEqual (p1.itemSlot1, p2.itemSlot1, "Players share an inventory slot");
		Assert.AreEqual (new Rect (0f, 0f, 0.5f, 1f), p1.view.GetComponent<Camera> ().rect);
		Assert.AreEqual (new Rect (0.5f, 0f, 0.5f, 1f), p2.view.GetComponent<Camera> ().rect);
		Assert.AreEqual (1, Object.FindObjectsByType<AudioListener> (FindObjectsSortMode.None).Length);

		// --- each walks on their own
		float x1 = p1.transform.position.x, x2 = p2.transform.position.x;
		p2.moveInput = -1f;
		yield return WaitUntil (() => p2.transform.position.x < x2 - 1f, "player 2 to walk");
		p2.moveInput = 0f;
		Assert.AreEqual (x1, p1.transform.position.x, 0.05f, "Player 1 moved with player 2");

		// --- player 2 picks something up: it's theirs, in their hands and their slot
		Item item = PlaceItem ("Prefabs/Items/DuctTape", p2);
		yield return WaitUntil (() => p2.getClosestInteractive () == item.gameObject, "player 2 to be next to the item");
		yield return Press (p2);
		Assert.AreEqual (item.gameObject, p2.heldItem);
		Assert.AreEqual (p2, item.playerCon);
		Assert.IsTrue (p2.itemSlot1.image.enabled);
		Assert.IsFalse (p1.itemSlot1.image.enabled, "Player 2's item shows in player 1's slot");
		Assert.IsNull (p1.heldItem);

		// --- crafting: the product belongs to the crafter, even after its own Start has run
		GameObject tape = item.gameObject;
		Item knife = PlaceItem ("Prefabs/Weapons/KitchenKnife", p2);
		yield return WaitUntil (() => p2.getClosestInteractive () == knife.gameObject, "player 2 to be next to the knife");
		p2.verticalInput = -1f;
		yield return Press (p2);
		p2.verticalInput = 0f;
		yield return WaitUntil (() => p2.heldItem != null && p2.heldItem != tape, "player 2 to craft");
		yield return null;
		yield return null;
		Item product = p2.heldItem.GetComponent<Item> ();
		Assert.AreEqual (p2, product.playerCon, "Crafted item belongs to the wrong player");

		// --- doors: only the traveller changes rooms, and only their camera follows
		Transition door = p2.currentArea.transitions.First (t => !t.isLocked);
		Area home = p1.currentArea;
		float camera1 = p1.view.transform.position.x;
		p2.isBusy = true;
		door.playerTravel (p2);
		yield return WaitUntil (() => p2.currentArea != home, "player 2 to go through the door");
		yield return null;
		Assert.AreEqual (home, p1.currentArea);
		Assert.AreEqual (camera1, p1.view.transform.position.x, 1f, "Player 1's camera moved");
		Assert.AreEqual (p2.transform.position.x, p2.view.transform.position.x, 1f, "Player 2's camera didn't follow");
		Assert.IsFalse (door.inUseByPlayer);
	}

	[UnityTest, Timeout (300000)]
	public IEnumerator Coop_EnemiesHuntTheClosestPlayer () {
		yield return StartGame ("endless", "2");
		p1.isInvulnerable = p2.isInvulnerable = true;
		float middle = p1.transform.position.x - 5f;
		Place (p1, middle + 4f);
		Place (p2, middle - 4f);

		Enemy enemy = SpawnZombie (middle + 1f, p1.currentArea);
		yield return WaitReal (0.6f);
		Assert.AreEqual (p1, enemy.getTarget (), "Should hunt player 1, who is closer");
		enemy.transform.position = new Vector3 (middle - 1.5f, enemy.transform.position.y, 0f);
		yield return WaitReal (0.6f);
		Assert.AreEqual (p2, enemy.getTarget (), "Should switch to player 2, now closer");

		// a player in the same room beats one through a door, wherever the rooms are on the map
		Area home = p1.currentArea;
		p2.setCurrentArea (home.transitions[0].sibling.transform.parent.GetComponent<Area> ());
		yield return WaitReal (0.6f);
		Assert.AreEqual (p1, enemy.getTarget (), "Should hunt the player in the same room");
		p2.setCurrentArea (home);
	}

	[UnityTest, Timeout (300000)]
	public IEnumerator Coop_DownReviveAndGameOver () {
		yield return StartGame ("endless", "2");
		FieldInfo gameOver = typeof (GameController).GetField ("isGameOver", Priv);
		Place (p2, p1.transform.position.x - 0.5f);
		Vector3 scale = p2.transform.localScale;

		// --- player 2 goes down with an item in hand: they drop it, and the game goes on
		Item item = PlaceItem ("Prefabs/Items/DuctTape", p2);
		yield return WaitUntil (() => p2.getClosestInteractive () == item.gameObject, "player 2 to be next to the item");
		yield return Press (p2);
		p2.takeHit (100);
		yield return null;
		Assert.IsTrue (p2.isDowned && p2.isDead);
		Assert.IsFalse ((bool)gameOver.GetValue (gc), "Game over with a player still standing");
		Assert.IsNull (p2.heldItem);
		Assert.IsFalse (item.isHeld);
		ReviveBar bar = Object.FindFirstObjectByType<ReviveBar> ();
		Assert.IsNotNull (bar, "No revive bar over the downed player");
		Enemy enemy = SpawnZombie (p2.transform.position.x - 3f, p2.currentArea);
		p1.isInvulnerable = true;
		yield return WaitReal (0.6f);
		Assert.AreEqual (p1, enemy.getTarget (), "Enemies should ignore a downed player");
		enemy.killEnemy ();

		// --- a hit interrupts the revive
		yield return Press (p1);
		Assert.IsTrue (p1.isReviving (p2), "Revive didn't start");
		Assert.IsTrue (p1.isBusy);
		p1.takeHit (1);
		Assert.IsFalse (p1.isReviving (p2), "A hit should interrupt the revive");
		Assert.IsFalse (p1.isBusy);

		// --- all the way through this time
		yield return Press (p1);
		float started = Time.time;
		yield return WaitUntil (() => !p2.isDowned, "player 2 to be revived");
		Assert.Greater (Time.time - started, 7.5f, "Revive should take a while");
		yield return null;
		Assert.IsFalse (p2.isDead || p2.isBusy || p1.isBusy);
		Assert.AreEqual (4, p2.health, "Should get up with half health");
		Assert.AreEqual (scale, p2.transform.localScale);
		Assert.IsTrue (p2.frontHand.activeSelf);
		float x = p2.transform.position.x;
		p2.moveInput = -1f;
		yield return WaitUntil (() => p2.transform.position.x < x - 0.5f, "player 2 to walk after being revived");
		p2.moveInput = 0f;

		// --- both down: game over
		yield return WaitUntil (() => { p2.takeHit (100); return p2.isDowned; }, "player 2's grace period to end");
		Assert.IsFalse ((bool)gameOver.GetValue (gc));
		p1.takeHit (100);
		Assert.IsTrue ((bool)gameOver.GetValue (gc), "Both down should end the game");
	}

	// ------------------------------------------------------------------ helpers

	static void Place (PlayerController p, float x) {
		p.transform.position = new Vector3 (x, p.transform.position.y, p.transform.position.z);
	}

	static Item PlaceItem (string prefab, PlayerController nextTo) {
		GameObject source = Resources.Load<GameObject> (prefab);
		Assert.IsNotNull (source, prefab);
		return Item.spawnResting (source, nextTo.transform.position.x).GetComponent<Item> ();
	}

	Enemy SpawnZombie (float x, Area area) {
		var enemies = (List<Enemy>)typeof (GameController).GetField ("enemies", Priv).GetValue (gc);
		typeof (GameController).GetMethod ("spawnEnemy", Priv).Invoke (gc, new object[] { gc.spawnZones[0], Constants.ENEMY_TYPE_NORMAL });
		Enemy enemy = enemies[enemies.Count - 1];
		enemy.transform.position = new Vector3 (x, enemy.transform.position.y, 0f);
		enemy.setCurrentArea (area);
		return enemy;
	}

	// One frame of the interact button
	static IEnumerator Press (PlayerController p) {
		p.interactInput = true;
		yield return null;
		p.interactInput = false;
	}

	static IEnumerator WaitUntil (System.Func<bool> condition, string what) {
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
}
