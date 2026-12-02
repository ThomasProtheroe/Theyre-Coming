using System.Collections.Generic;
using System.IO;
using UnityEngine;

// Scavenging loot tables, loaded from StreamingAssets/ScavengeMaster.csv:
//
//   LOCATION,<name>,<description shown in the menu>
//   ITEM,<location>,<prefab path under Resources/Prefabs>,<chance 0-1>,<guaranteed copies>
//   SUPPLY,<location>,<supply id>,<chance 0-1>,<amount>
//
// SUPPLY rows aren't items: they take effect immediately when found (FirstAid restocks the first
// aid station by <amount> health). They count towards the items found per trip.
//
// A row with guaranteed copies always gives them; otherwise it rolls once at its chance. List an
// item more than once for extra rolls. Rows for the "Everywhere" location are added to every
// location. Each trip yields between MinLoot and MaxLoot items.
public class ScavengeLocation {
	public string name;
	public string description;
	public List<ScavengeEntry> entries = new List<ScavengeEntry> ();
}

public class ScavengeEntry {
	public string prefabPath;
	public GameObject prefab;     // null for supplies
	public string supply;         // e.g. "FirstAid"; null for items
	public int amount;            // supplies: how much they restock
	public float chance;
	public int guaranteed;
}

public static class ScavengeTable {
	public const int MinLoot = 1;
	public const int MaxLoot = 4;
	public const string Everywhere = "Everywhere";

	static readonly List<ScavengeLocation> locations = new List<ScavengeLocation> ();

	public static void load (string path) {
		locations.Clear ();
		var byName = new Dictionary<string, ScavengeLocation> ();
		foreach (string raw in File.ReadAllLines (path)) {
			string line = raw.Trim ();
			if (line == "" || line.StartsWith ("#")) continue;
			string[] c = line.Split (',');
			if (c[0] == "LOCATION" && c.Length >= 2) {
				var loc = new ScavengeLocation { name = c[1].Trim (), description = c.Length > 2 ? string.Join (",", c, 2, c.Length - 2).Trim () : "" };
				byName[loc.name] = loc;
				locations.Add (loc);
			} else if (c[0] == "SUPPLY" && c.Length >= 4) {
				ScavengeLocation loc;
				if (!byName.TryGetValue (c[1].Trim (), out loc)) {
					Debug.LogWarning ("ScavengeMaster.csv: supply for unknown location '" + c[1] + "' (declare the LOCATION first)");
					continue;
				}
				var e = new ScavengeEntry { supply = c[2].Trim (), amount = 1 };
				float.TryParse (c[3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out e.chance);
				if (c.Length > 4) int.TryParse (c[4], out e.amount);
				loc.entries.Add (e);
			} else if (c[0] == "ITEM" && c.Length >= 4) {
				ScavengeLocation loc;
				if (!byName.TryGetValue (c[1].Trim (), out loc)) {
					Debug.LogWarning ("ScavengeMaster.csv: item for unknown location '" + c[1] + "' (declare the LOCATION first)");
					continue;
				}
				var e = new ScavengeEntry { prefabPath = c[2].Trim () };
				e.prefab = Resources.Load<GameObject> ("Prefabs/" + e.prefabPath);
				if (e.prefab == null || e.prefab.GetComponent<Item> () == null) {
					Debug.LogWarning ("ScavengeMaster.csv: no item prefab at Resources/Prefabs/" + e.prefabPath);
					continue;
				}
				float.TryParse (c[3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out e.chance);
				if (c.Length > 4) int.TryParse (c[4], out e.guaranteed);
				loc.entries.Add (e);
			}
		}
	}

	// Locations the player can pick (everything except the shared "Everywhere" table)
	public static List<ScavengeLocation> getLocations () {
		return locations.FindAll (l => l.name != Everywhere);
	}

	// Roll one trip's finds (items and supplies), between MinLoot and MaxLoot of them.
	public static List<ScavengeEntry> roll (ScavengeLocation location) {
		var pool = new List<ScavengeEntry> (location.entries);
		ScavengeLocation shared = locations.Find (l => l.name == Everywhere);
		if (shared != null && shared != location) pool.AddRange (shared.entries);

		var guaranteed = new List<ScavengeEntry> ();
		var rolled = new List<ScavengeEntry> ();
		foreach (ScavengeEntry e in pool) {
			if (e.guaranteed > 0) {
				for (int i = 0; i < e.guaranteed; i++) guaranteed.Add (e);
			} else if (Random.value < e.chance) {
				rolled.Add (e);
			}
		}

		// too much: keep the guaranteed items, drop random rolled ones
		int room = Mathf.Max (0, MaxLoot - guaranteed.Count);
		while (rolled.Count > room) {
			rolled.RemoveAt (Random.Range (0, rolled.Count));
		}
		var loot = new List<ScavengeEntry> (guaranteed);
		loot.AddRange (rolled);
		if (loot.Count > MaxLoot) loot.RemoveRange (MaxLoot, loot.Count - MaxLoot);

		// too little: top up with a pick weighted by each item's chance (rarer stays rarer)
		while (loot.Count < MinLoot && pool.Count > 0) {
			float total = 0f;
			foreach (ScavengeEntry e in pool) total += Mathf.Max (e.chance, 0.001f);
			float r = Random.value * total;
			foreach (ScavengeEntry e in pool) {
				r -= Mathf.Max (e.chance, 0.001f);
				if (r <= 0f) { loot.Add (e); break; }
			}
		}
		return loot;
	}
}
