using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public static class CinematicMap {
	private static Queue<Cinematic> map;

	static CinematicMap() {
		map = new Queue<Cinematic> ();

		buildMap ();
	}

	public static void rebuildMap() {
		buildMap();
	}

	public static Cinematic getNextCinematic() {
		Cinematic nextCinematic;
		if (map.Count > 0) {
			nextCinematic = map.Dequeue ();
		} else {
			nextCinematic = null;
		}
		return nextCinematic;
	}


	private static void buildMap() {
		map = new Queue<Cinematic> ();

		map.Enqueue (new Cinematic("prep", 25.0f, new Dialog[] { new Dialog("\nDoesn't look like Grandpa is home. I hope he's OK...", null, 6.0f) }));
		// (the front door battering sound is played by GameController relative to the end of prep)
		// Siege dialog is scheduled per night by GameController.scheduleNightCues, timed from that
		// night's generated wave (the old fixed siege times assumed one long ~11 minute siege)
	}
}

public class Cinematic {
	public float playTime { get; set; }
	public Dialog[] dialog { get; set; }
	public int clipIndex { get; set; }
	public string phase { get; set;}
	string cinematicCoroutine { get; set;}

	public Cinematic(string startPhase, float time, Dialog[] dialogArray, int clip=-1, string functionName=null) {
		phase = startPhase;
		playTime = time;
		dialog = dialogArray;
		clipIndex = clip;
		cinematicCoroutine = functionName;
	}
}
