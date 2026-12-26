using System.Collections.Generic;
using UnityEngine;

// Everyone playing: one entry in a normal game, two in co-op. Player 1 always comes first.
// Use this instead of looking up the "Player" tag, which only ever finds one of them.
public static class Players {

	static readonly List<PlayerController> all = new List<PlayerController> ();

	public static void add (PlayerController player) {
		if (!all.Contains (player)) all.Add (player);
		sort ();
	}

	// Call after changing a player's playerIndex
	public static void sort () {
		all.Sort ((a, b) => a.playerIndex.CompareTo (b.playerIndex));
	}

	public static void remove (PlayerController player) {
		all.Remove (player);
	}

	// Safe to read inside another loop over it: players add and remove themselves (Awake / OnDestroy),
	// so this never changes the list.
	public static IReadOnlyList<PlayerController> All { get { return all; } }

	// Player 1
	public static PlayerController First {
		get {
			IReadOnlyList<PlayerController> players = All;
			if (players.Count > 0) return players[0];
			// a player whose Awake hasn't run yet
			GameObject tagged = GameObject.FindGameObjectWithTag ("Player");
			return tagged != null ? tagged.GetComponent<PlayerController> () : null;
		}
	}

	// Is anyone still on their feet?
	public static bool anyStanding () {
		foreach (PlayerController p in All) {
			if (!p.isDead) return true;
		}
		return false;
	}

	public static bool anyIn (Area area) {
		foreach (PlayerController p in All) {
			if (p.currentArea == area) return true;
		}
		return false;
	}

	public static bool anyIn (string areaName) {
		foreach (PlayerController p in All) {
			if (p.currentArea != null && p.currentArea.name == areaName) return true;
		}
		return false;
	}

	// Closest player by position alone, for things that don't belong to a room
	public static PlayerController nearest (Vector3 position) {
		PlayerController best = null;
		float bestDistance = float.MaxValue;
		foreach (PlayerController p in All) {
			float distance = Mathf.Abs (p.transform.position.x - position.x);
			if (distance < bestDistance) {
				best = p;
				bestDistance = distance;
			}
		}
		return best;
	}

	public static void blockInput (bool blocked) {
		foreach (PlayerController p in All) p.inputBlocked = blocked;
	}
}
