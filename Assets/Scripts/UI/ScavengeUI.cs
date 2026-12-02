using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static BlueUI;

// Front door scavenging (standard game, downtime only): pick a location or cancel; the trip costs
// stamina, fades out and back, and the loot (rolled from ScavengeMaster.csv) is dropped inside the
// front door, followed by a results panel.
//
//   W/S or Up/Down: choose    E / Enter / Space / click: confirm    Esc: cancel
public class ScavengeUI : MonoBehaviour {

	enum State { Closed, Choosing, Travelling, Results }

	static ScavengeUI instance;
	static bool open;
	static int closedFrame = -1;

	// GameController checks this so Escape cancels the dialog instead of opening the pause menu
	public static bool isOpenOrJustClosed () {
		return open || Time.frameCount == closedFrame;
	}

	public static void openFor (FrontDoor door) {
		if (instance != null) {
			instance.show (door);
		} else {
			door.finishUse ();
		}
	}

	const float LootSpacing = 0.55f;    // world units between dropped items
	const float LootOffset = 1.2f;      // first item this far inside the door

	State state = State.Closed;
	GameController gameCon;
	PlayerController playerCon;
	FrontDoor door;
	Style style;
	List<ScavengeLocation> locations;

	GameObject root, menuWindow, resultsWindow;
	Image dim;
	Text menuNote, resultsTitle;
	RectTransform resultsList, resultsWindowRect;
	readonly List<Text> optionLabels = new List<Text> ();
	readonly List<Text> optionDescs = new List<Text> ();
	int selected;
	int openedFrame;
	CursorLockMode savedLock;

	void Start () {
		instance = this;
		gameCon = GetComponent<GameController> ();
		GameObject player = GameObject.FindGameObjectWithTag ("Player");
		playerCon = player != null ? player.GetComponent<PlayerController> () : null;
		ScavengeTable.load (Path.Combine (Application.streamingAssetsPath, "ScavengeMaster.csv"));
		locations = ScavengeTable.getLocations ();
		style = findStyle (gameCon);
		build ();
		root.SetActive (false);
	}

	void OnDestroy () {
		if (instance == this) {
			instance = null;
			open = false;
		}
	}

	int staminaCost () {
		return Constants.STAMINA_COST_SCAVANGE;
	}

	bool canAfford () {
		return !gameCon.usesStamina () || playerCon.stamina >= staminaCost ();
	}

	// ------------------------------------------------------------------ flow

	void show (FrontDoor fromDoor) {
		door = fromDoor;
		open = true;
		state = State.Choosing;
		openedFrame = Time.frameCount;
		savedLock = Cursor.lockState;
		Cursor.lockState = CursorLockMode.None;
		if (playerCon != null) playerCon.inputBlocked = true;

		bool afford = canAfford ();
		menuNote.text = afford
			? "Head out and search for supplies. Costs " + staminaCost () + " stamina."
			: "You're too exhausted to go out. (Needs " + staminaCost () + " stamina.)";
		menuNote.color = afford ? MutedText : HighlightText;

		root.SetActive (true);
		dim.enabled = true;
		menuWindow.SetActive (true);
		resultsWindow.SetActive (false);
		select (afford ? 0 : locations.Count);   // start on Cancel when the trip isn't possible
	}

	void Update () {
		if (state == State.Closed || state == State.Travelling || Time.frameCount == openedFrame) return;

		bool confirm = Input.GetKeyDown (KeyCode.E) || Input.GetKeyDown (KeyCode.Return) || Input.GetKeyDown (KeyCode.KeypadEnter)
			|| Input.GetKeyDown (KeyCode.Space) || Input.GetKeyDown (KeyCode.JoystickButton0);
		bool cancel = Input.GetKeyDown (KeyCode.Escape) || Input.GetKeyDown (KeyCode.JoystickButton1);

		if (state == State.Results) {
			if (confirm || cancel) finish ();
			return;
		}
		if (cancel) {
			finish ();
		} else if (confirm) {
			choose (selected);
		} else if (Input.GetKeyDown (KeyCode.W) || Input.GetKeyDown (KeyCode.UpArrow)) {
			select (selected - 1);
		} else if (Input.GetKeyDown (KeyCode.S) || Input.GetKeyDown (KeyCode.DownArrow)) {
			select (selected + 1);
		}
	}

	void select (int index) {
		int count = locations.Count + 1;   // + Cancel
		selected = (index % count + count) % count;
		bool afford = canAfford ();
		for (int i = 0; i < optionLabels.Count; i++) {
			bool isCancel = i == locations.Count;
			Color normal = isCancel || afford ? Color.white : MutedText;
			optionLabels[i].color = i == selected ? HighlightText : normal;
		}
	}

	void choose (int index) {
		if (state != State.Choosing) return;
		if (index == locations.Count) {
			finish ();
		} else if (canAfford ()) {
			StartCoroutine (trip (locations[index]));
		}
	}

	IEnumerator trip (ScavengeLocation location) {
		state = State.Travelling;
		root.SetActive (false);
		playerCon.decreaseStamina (staminaCost ());
		playerCon.hidePlayer ();
		gameCon.miscFadeOut (0.02f);
		yield return new WaitForSeconds (1.5f);

		List<ScavengeEntry> loot = ScavengeTable.roll (location);
		float x = door.transform.position.x - LootOffset;
		foreach (ScavengeEntry find in loot) {
			if (find.prefab != null) {
				Item.spawnResting (find.prefab, x);
				x -= LootSpacing;
			} else {
				applySupply (find);
			}
		}

		playerCon.showPlayer ();
		gameCon.miscFadeIn (0.02f);
		yield return new WaitForSeconds (1.0f);
		showResults (location, loot);
	}

	// Supplies take effect immediately instead of being dropped as items
	void applySupply (ScavengeEntry find) {
		if (find.supply == "FirstAid") {
			FirstAidStation station = Object.FindFirstObjectByType<FirstAidStation> ();
			if (station != null) station.restock (find.amount);
		} else {
			Debug.LogWarning ("Scavenging: unknown supply '" + find.supply + "'");
		}
	}

	void supplyDisplay (ScavengeEntry find, out string name, out Sprite icon) {
		icon = null;
		name = find.supply;
		if (find.supply == "FirstAid") {
			name = "First Aid Supplies (restocked)";
			FirstAidStation station = Object.FindFirstObjectByType<FirstAidStation> ();
			if (station != null) icon = station.getStationSprite ();
		}
	}

	void showResults (ScavengeLocation location, List<ScavengeEntry> loot) {
		state = State.Results;
		openedFrame = Time.frameCount;
		resultsTitle.text = location.name;

		foreach (Transform child in resultsList) Destroy (child.gameObject);
		// group identical finds (same item prefab, or same supply)
		var counts = new Dictionary<string, int> ();
		var order = new List<ScavengeEntry> ();
		foreach (ScavengeEntry find in loot) {
			string key = find.prefab != null ? "item:" + find.prefab.GetInstanceID () : "supply:" + find.supply;
			if (!counts.ContainsKey (key)) { counts[key] = 0; order.Add (find); }
			counts[key]++;
		}
		foreach (ScavengeEntry find in order) {
			string key = find.prefab != null ? "item:" + find.prefab.GetInstanceID () : "supply:" + find.supply;
			string name;
			Sprite sprite;
			if (find.prefab != null) {
				Item item = find.prefab.GetComponent<Item> ();
				name = !string.IsNullOrEmpty (item.itemName) ? item.itemName : item.type;
				sprite = item.getDisplaySprite ();
			} else {
				supplyDisplay (find, out name, out sprite);
			}
			GameObject row = ui ("Loot", resultsList);
			LayoutElement le = row.AddComponent<LayoutElement> ();
			le.preferredHeight = 40f;
			le.minHeight = 40f;
			Image icon = ui ("Icon", row.transform).AddComponent<Image> ();
			place (icon.rectTransform, new Vector2 (0f, 0.5f), new Vector2 (12f, 0f), new Vector2 (34f, 34f), new Vector2 (0f, 0.5f));
			setSprite (icon, sprite);
			Text label = text ("Name", row.transform, style.bodyFont, 20, Color.white, TextAnchor.MiddleLeft);
			stretch (label.rectTransform, Vector2.zero, Vector2.one, new Vector2 (58f, 0f), new Vector2 (-12f, 0f));
			label.text = counts[key] > 1 ? name + "  x" + counts[key] : name;
		}
		resultsWindowRect.sizeDelta = new Vector2 (600f, 176f + order.Count * 44f);

		root.SetActive (true);
		dim.enabled = false;   // leave the dropped items visible behind the panel
		menuWindow.SetActive (false);
		resultsWindow.SetActive (true);
	}

	void finish () {
		state = State.Closed;
		open = false;
		closedFrame = Time.frameCount;
		root.SetActive (false);
		Cursor.lockState = savedLock;
		if (playerCon != null) playerCon.inputBlocked = false;
		if (door != null) door.finishUse ();
	}

	// ------------------------------------------------------------------ UI construction

	void build () {
		Canvas canvas = overlayCanvas ("ScavengeCanvas", transform, 45);

		root = ui ("Scavenge", canvas.transform);
		stretch ((RectTransform)root.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
		dim = root.AddComponent<Image> ();
		dim.color = new Color (0f, 0f, 0f, 0.55f);

		// --- location menu
		int options = locations.Count + 1;
		menuWindow = ui ("Menu", root.transform);
		place ((RectTransform)menuWindow.transform, new Vector2 (0.5f, 0.5f), Vector2.zero, new Vector2 (560f, 122f + options * 64f), new Vector2 (0.5f, 0.5f));
		bluePanel (menuWindow.AddComponent<Image> (), style.frameSprite);

		Text title = text ("Title", menuWindow.transform, style.titleFont, 30, Color.white, TextAnchor.MiddleCenter);
		stretch (title.rectTransform, new Vector2 (0f, 1f), new Vector2 (1f, 1f), new Vector2 (20f, -64f), new Vector2 (-20f, -16f));
		title.text = "Scavenge";

		menuNote = text ("Note", menuWindow.transform, style.bodyFont, 16, MutedText, TextAnchor.MiddleCenter);
		stretch (menuNote.rectTransform, new Vector2 (0f, 1f), new Vector2 (1f, 1f), new Vector2 (20f, -96f), new Vector2 (-20f, -64f));

		for (int i = 0; i < options; i++) {
			int index = i;
			bool isCancel = i == locations.Count;
			GameObject row = ui (isCancel ? "Cancel" : locations[i].name, menuWindow.transform);
			place ((RectTransform)row.transform, new Vector2 (0.5f, 1f), new Vector2 (0f, -110f - i * 64f), new Vector2 (480f, 58f), new Vector2 (0.5f, 1f));
			row.AddComponent<Image> ().color = new Color (1f, 1f, 1f, 0f);   // invisible hit area, like the pause menu buttons
			Button button = row.AddComponent<Button> ();
			button.transition = Selectable.Transition.None;
			button.navigation = new Navigation { mode = Navigation.Mode.None };
			button.onClick.AddListener (() => choose (index));
			EventTrigger trigger = row.AddComponent<EventTrigger> ();
			var hover = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
			hover.callback.AddListener (_ => { if (state == State.Choosing) select (index); });
			trigger.triggers.Add (hover);

			Text label = text ("Label", row.transform, style.bodyFont, 24, Color.white, TextAnchor.MiddleCenter);
			optionLabels.Add (label);
			if (isCancel) {
				stretch (label.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
				label.text = "Cancel";
			} else {
				stretch (label.rectTransform, new Vector2 (0f, 0.42f), Vector2.one, Vector2.zero, Vector2.zero);
				label.text = locations[i].name;
				Text desc = text ("Description", row.transform, style.bodyFont, 14, MutedText, TextAnchor.MiddleCenter);
				stretch (desc.rectTransform, Vector2.zero, new Vector2 (1f, 0.42f), Vector2.zero, Vector2.zero);
				desc.text = locations[i].description;
				optionDescs.Add (desc);
			}
		}

		// --- results
		resultsWindow = ui ("Results", root.transform);
		resultsWindowRect = (RectTransform)resultsWindow.transform;
		place (resultsWindowRect, new Vector2 (0.5f, 0.5f), Vector2.zero, new Vector2 (600f, 220f), new Vector2 (0.5f, 0.5f));
		bluePanel (resultsWindow.AddComponent<Image> (), style.frameSprite);

		resultsTitle = text ("Title", resultsWindow.transform, style.titleFont, 28, Color.white, TextAnchor.MiddleCenter);
		stretch (resultsTitle.rectTransform, new Vector2 (0f, 1f), new Vector2 (1f, 1f), new Vector2 (20f, -60f), new Vector2 (-20f, -14f));

		Text found = text ("Found", resultsWindow.transform, style.bodyFont, 16, MutedText, TextAnchor.MiddleCenter);
		stretch (found.rectTransform, new Vector2 (0f, 1f), new Vector2 (1f, 1f), new Vector2 (20f, -88f), new Vector2 (-20f, -60f));
		found.text = "You brought back:";

		GameObject list = ui ("List", resultsWindow.transform);
		resultsList = (RectTransform)list.transform;
		stretch (resultsList, Vector2.zero, Vector2.one, new Vector2 (60f, 70f), new Vector2 (-60f, -96f));
		VerticalLayoutGroup v = list.AddComponent<VerticalLayoutGroup> ();
		v.spacing = 4f;
		v.childControlWidth = true;
		v.childControlHeight = true;
		v.childForceExpandWidth = true;
		v.childForceExpandHeight = false;
		v.childAlignment = TextAnchor.UpperLeft;

		GameObject ok = ui ("OK", resultsWindow.transform);
		place ((RectTransform)ok.transform, new Vector2 (0.5f, 0f), new Vector2 (0f, 16f), new Vector2 (140f, 44f), new Vector2 (0.5f, 0f));
		ok.AddComponent<Image> ().color = new Color (1f, 1f, 1f, 0f);
		Button okButton = ok.AddComponent<Button> ();
		okButton.transition = Selectable.Transition.None;
		okButton.navigation = new Navigation { mode = Navigation.Mode.None };
		okButton.onClick.AddListener (() => { if (state == State.Results) finish (); });
		Text okLabel = text ("Label", ok.transform, style.bodyFont, 24, Color.white, TextAnchor.MiddleCenter);
		stretch (okLabel.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
		okLabel.text = "OK";
		ok.AddComponent<PauseButton> ().buttonText = okLabel;   // yellow on hover, as in the pause menu
	}
}
