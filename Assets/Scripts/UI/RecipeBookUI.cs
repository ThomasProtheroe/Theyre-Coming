using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// In-game recipe book: a list of every item the player has crafted, with its sprite, description
// and all the combinations that make it.
//
// Opened from the pause menu ("Recipe Book" button, added at runtime between Resume and Return to
// Main Menu). W/S or Up/Down browse; Esc / controller B / the Back button return to the pause menu.
// The game is already paused while it's open.
//
// Built entirely at runtime (GameController adds it) and styled like the game's blue UI panels:
// the pause menu's frame sprite, the description panel's sprite/fonts/tier colours/status icons,
// white text and yellow highlights. Discoveries live in RecipeBook (PlayerPrefs).
public class RecipeBookUI : MonoBehaviour {

	class Entry {
		public GameObject prefab;
		public Item item;
		public string name;
		public List<Recipe> recipes = new List<Recipe> ();
	}

	static RecipeBookUI instance;
	static bool open;
	static int closedFrame = -1;

	// GameController checks this so Escape only closes the book (back to the pause menu) and
	// doesn't also unpause the game on the same key press
	public static bool isOpenOrJustClosed() {
		return open || Time.frameCount == closedFrame;
	}

	public static void notifyDiscovered(Item product) {
		if (instance != null && product != null) {
			instance.showToast ("New recipe: " + instance.displayName (product));
		}
	}

	const float RowHeight = 40f, RowSpacing = 4f;
	static readonly string[] IngredientFolders = { "Items", "Weapons", "RangedWeapons", "Throwables", "Traps", "Keys", "Projectiles" };

	GameController gameCon;
	PlayerController playerCon;
	GameObject pauseMenuButton;

	Font titleFont, bodyFont;
	Sprite frameSprite, panelSprite;   // pause menu frame (DialogBlueMinimal), description panel (DialogBlue1)
	Color[] tierColors = new Color[0];
	Sprite[] tierSprites = new Sprite[0];
	Color defaultNameColor = Color.white;
	readonly Dictionary<string, Sprite> statusSprites = new Dictionary<string, Sprite> ();

	readonly List<Entry> allEntries = new List<Entry> ();
	readonly List<Entry> shown = new List<Entry> ();
	readonly List<Image> rowBackgrounds = new List<Image> ();
	readonly List<Text> rowLabels = new List<Text> ();
	readonly Dictionary<string, Item> typeLookup = new Dictionary<string, Item> ();
	Entry selectedEntry;
	int selected;

	GameObject root;
	RectTransform listContent, combosContent;
	ScrollRect listScroll;
	Text countText, emptyText, detailName, detailDesc, combosLabel, toastText;
	CanvasGroup toastGroup;
	Image detailIcon, detailTier;
	RectTransform statusRow;
	GameObject detailPanel;
	float toastTimer;

	// Blue-panel palette: white text, yellow for the highlighted entry (as the pause menu's hover)
	static readonly Color RowColor = new Color (0f, 0f, 0f, 0.12f);
	static readonly Color RowSelectedColor = new Color (1f, 1f, 1f, 0.12f);
	static readonly Color HighlightText = Color.yellow;
	static readonly Color MutedText = new Color (0.78f, 0.82f, 1f, 1f);
	static readonly Color InsetColor = new Color (0f, 0f, 0f, 0.18f);

	// ------------------------------------------------------------------ lifecycle

	void Start () {
		instance = this;
		gameCon = GetComponent<GameController> ();
		GameObject player = GameObject.FindGameObjectWithTag ("Player");
		playerCon = player != null ? player.GetComponent<PlayerController> () : null;

		readStyle ();
		buildEntries ();
		buildUI ();
		root.SetActive (false);
		addPauseMenuButton ();
	}

	// Clone the pause menu's Resume button into a "Recipe Book" button just below it.
	void addPauseMenuButton () {
		if (gameCon == null || gameCon.pauseMenu == null) return;
		Button resume = null;
		foreach (Button b in gameCon.pauseMenu.GetComponentsInChildren<Button> (true)) {
			if (b.gameObject.name == "Resume Button") { resume = b; break; }
		}
		if (resume == null) {
			Debug.LogWarning ("RecipeBookUI: no 'Resume Button' in the pause menu; recipe book button not added");
			return;
		}
		Button button = Instantiate (resume, resume.transform.parent);
		button.name = "Recipe Book Button";
		button.transform.SetSiblingIndex (resume.transform.GetSiblingIndex () + 1);
		button.onClick = new Button.ButtonClickedEvent ();   // drop the cloned unpauseGame call
		button.onClick.AddListener (openFromPause);
		Text label = button.GetComponentInChildren<Text> (true);
		if (label != null) label.text = "Recipe Book";
		pauseMenuButton = button.gameObject;

		// the panel spreads its buttons evenly over a fixed height; make room for the third one
		RectTransform panel = resume.transform.parent as RectTransform;
		if (panel != null) panel.sizeDelta += new Vector2 (0f, 100f);
	}

	void OnDestroy () {
		if (instance == this) {
			instance = null;
			open = false;
		}
	}

	void Update () {
		if (open) {
			if (Input.GetKeyDown (KeyCode.Escape) || Input.GetKeyDown (KeyCode.JoystickButton1)) {
				close ();
			} else if (Input.GetKeyDown (KeyCode.W) || Input.GetKeyDown (KeyCode.UpArrow)) {
				select (selected - 1);
			} else if (Input.GetKeyDown (KeyCode.S) || Input.GetKeyDown (KeyCode.DownArrow)) {
				select (selected + 1);
			}
		}

		if (toastTimer > 0f) {
			toastTimer -= Time.unscaledDeltaTime;
			toastGroup.alpha = Mathf.Clamp01 (toastTimer / 0.8f);
			if (toastTimer <= 0f) {
				toastGroup.gameObject.SetActive (false);
			}
		}
	}

	// Pause menu button: swap the pause menu for the book (the game stays paused throughout)
	void openFromPause () {
		if (open) return;
		open = true;
		gameCon.pauseMenu.SetActive (false);
		if (playerCon != null) playerCon.inputBlocked = true;
		if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject (null);

		refreshList ();
		root.SetActive (true);
		int index = selectedEntry != null ? shown.IndexOf (selectedEntry) : 0;
		select (Mathf.Max (index, 0));
	}

	// Back to the pause menu
	void close () {
		open = false;
		closedFrame = Time.frameCount;
		root.SetActive (false);
		if (playerCon != null) playerCon.inputBlocked = false;
		gameCon.pauseMenu.SetActive (true);
		if (EventSystem.current != null && pauseMenuButton != null) {
			EventSystem.current.SetSelectedGameObject (pauseMenuButton);
		}
	}

	// ------------------------------------------------------------------ data

	void readStyle () {
		DescriptionPanel desc = Object.FindFirstObjectByType<DescriptionPanel> (FindObjectsInactive.Include);
		Font fallback = Resources.GetBuiltinResource<Font> ("LegacyRuntime.ttf");
		titleFont = desc != null && desc.itemName != null && desc.itemName.font != null ? desc.itemName.font : fallback;
		bodyFont = desc != null && desc.descriptionText != null && desc.descriptionText.font != null ? desc.descriptionText.font : titleFont;
		if (gameCon != null && gameCon.pauseMenu != null) {
			foreach (Image img in gameCon.pauseMenu.GetComponentsInChildren<Image> (true)) {
				if (img.sprite != null && img.type == Image.Type.Sliced) { frameSprite = img.sprite; break; }
			}
		}
		if (desc != null) {
			Image descImage = desc.GetComponent<Image> ();
			if (descImage != null && descImage.sprite != null) panelSprite = descImage.sprite;
		}
		if (frameSprite == null) frameSprite = panelSprite;
		if (panelSprite == null) panelSprite = frameSprite;
		if (desc == null) return;
		if (desc.tierColors != null) tierColors = desc.tierColors;
		if (desc.tierSprites != null) tierSprites = desc.tierSprites;
		defaultNameColor = desc.defaultNameColor.a > 0f ? desc.defaultNameColor : Color.white;
		if (desc.bleedIcon != null) statusSprites["bleed"] = desc.bleedIcon.sprite;
		if (desc.burnIcon != null) statusSprites["burn"] = desc.burnIcon.sprite;
		if (desc.blindIcon != null) statusSprites["blind"] = desc.blindIcon.sprite;
		if (desc.shoddyIcon != null) statusSprites["shoddy"] = desc.shoddyIcon.sprite;
	}

	// One entry per craftable item, holding every recipe that produces it.
	void buildEntries () {
		var byPrefab = new Dictionary<GameObject, Entry> ();
		foreach (Recipe r in RecipeBook.getRecipes ()) {
			GameObject prefab = r.getProduct ();
			if (prefab == null) continue;
			Entry e;
			if (!byPrefab.TryGetValue (prefab, out e)) {
				Item item = prefab.GetComponent<Item> ();
				if (item == null) continue;
				e = new Entry { prefab = prefab, item = item, name = displayName (item) };
				byPrefab[prefab] = e;
				allEntries.Add (e);
				if (!string.IsNullOrEmpty (item.type) && !typeLookup.ContainsKey (item.type)) {
					typeLookup[item.type] = item;
				}
			}
			e.recipes.Add (r);
		}
		allEntries.Sort ((a, b) => string.Compare (a.name, b.name, System.StringComparison.OrdinalIgnoreCase));
	}

	bool isDiscovered (Entry e) {
		foreach (Recipe r in e.recipes) {
			if (RecipeBook.isDiscovered (r)) return true;
		}
		return false;
	}

	// Item for an ingredient type: crafted items first, then Resources/Prefabs/<folder>/<type>
	Item lookupType (string type) {
		Item found;
		if (typeLookup.TryGetValue (type, out found)) return found;
		found = null;
		foreach (string folder in IngredientFolders) {
			GameObject go = Resources.Load<GameObject> ("Prefabs/" + folder + "/" + type);
			if (go != null && go.GetComponent<Item> () != null) {
				found = go.GetComponent<Item> ();
				break;
			}
		}
		typeLookup[type] = found;
		return found;
	}

	string displayName (Item item) {
		return !string.IsNullOrEmpty (item.itemName) ? item.itemName : prettify (item.type);
	}

	string ingredientName (string type) {
		Item item = lookupType (type);
		return item != null ? displayName (item) : prettify (type);
	}

	// "DuctTape" -> "Duct Tape"
	static string prettify (string s) {
		if (string.IsNullOrEmpty (s)) return "?";
		var sb = new System.Text.StringBuilder ();
		for (int i = 0; i < s.Length; i++) {
			if (i > 0 && char.IsUpper (s[i]) && !char.IsUpper (s[i - 1])) sb.Append (' ');
			sb.Append (s[i]);
		}
		return sb.ToString ();
	}

	Color tierColor (int tier) {
		return tier >= 0 && tier < tierColors.Length ? tierColors[tier] : defaultNameColor;
	}

	// ------------------------------------------------------------------ list + detail

	void refreshList () {
		shown.Clear ();
		foreach (Entry e in allEntries) {
			if (isDiscovered (e)) shown.Add (e);
		}
		countText.text = shown.Count + " / " + allEntries.Count + " discovered";

		foreach (Transform child in listContent) {
			Destroy (child.gameObject);
		}
		rowBackgrounds.Clear ();
		rowLabels.Clear ();
		for (int i = 0; i < shown.Count; i++) {
			int index = i;
			Entry e = shown[i];
			GameObject row = ui ("Row " + e.name, listContent);
			LayoutElement le = row.AddComponent<LayoutElement> ();
			le.preferredHeight = RowHeight;
			le.minHeight = RowHeight;
			Image bg = row.AddComponent<Image> ();
			bg.color = RowColor;
			rowBackgrounds.Add (bg);
			Button button = row.AddComponent<Button> ();
			button.transition = Selectable.Transition.None;
			button.navigation = new Navigation { mode = Navigation.Mode.None };
			button.onClick.AddListener (() => select (index));

			Image icon = ui ("Icon", row.transform).AddComponent<Image> ();
			place (icon.rectTransform, new Vector2 (0f, 0.5f), new Vector2 (8f, 0f), new Vector2 (32f, 32f), new Vector2 (0f, 0.5f));
			setSprite (icon, e.item.getDisplaySprite ());

			Text label = text ("Name", row.transform, bodyFont, 17, Color.white, TextAnchor.MiddleLeft);
			stretch (label.rectTransform, Vector2.zero, Vector2.one, new Vector2 (48f, 0f), new Vector2 (-6f, 0f));
			label.text = e.name;
			rowLabels.Add (label);
		}

		bool any = shown.Count > 0;
		emptyText.gameObject.SetActive (!any);
		detailPanel.SetActive (any);
		listScroll.gameObject.SetActive (any);
	}

	void select (int index) {
		if (shown.Count == 0) return;
		selected = Mathf.Clamp (index, 0, shown.Count - 1);
		selectedEntry = shown[selected];
		for (int i = 0; i < rowBackgrounds.Count; i++) {
			rowBackgrounds[i].color = i == selected ? RowSelectedColor : RowColor;
			rowLabels[i].color = i == selected ? HighlightText : Color.white;
		}
		showDetail (selectedEntry);
		scrollToSelected ();
	}

	void scrollToSelected () {
		Canvas.ForceUpdateCanvases ();
		float contentH = listContent.rect.height;
		float viewH = ((RectTransform)listScroll.viewport).rect.height;
		if (contentH <= viewH) {
			listScroll.verticalNormalizedPosition = 1f;
			return;
		}
		float rowTop = selected * (RowHeight + RowSpacing);
		float rowBottom = rowTop + RowHeight;
		float viewTop = (1f - listScroll.verticalNormalizedPosition) * (contentH - viewH);
		if (rowTop < viewTop) viewTop = rowTop;
		else if (rowBottom > viewTop + viewH) viewTop = rowBottom - viewH;
		listScroll.verticalNormalizedPosition = 1f - Mathf.Clamp01 (viewTop / (contentH - viewH));
	}

	void showDetail (Entry e) {
		Item item = e.item;
		setSprite (detailIcon, item.getDisplaySprite ());
		detailName.text = e.name;
		detailName.color = tierColor (item.tier);

		bool hasTier = item.tier >= 0 && item.tier < tierSprites.Length && tierSprites[item.tier] != null;
		detailTier.gameObject.SetActive (hasTier);
		if (hasTier) detailTier.sprite = tierSprites[item.tier];
		statusRow.offsetMin = new Vector2 (hasTier ? 312f : 172f, statusRow.offsetMin.y);

		foreach (Transform child in statusRow) Destroy (child.gameObject);
		foreach (string status in item.getStatusEffects ()) {
			Sprite s;
			if (!statusSprites.TryGetValue (status, out s) || s == null) continue;
			Image img = ui (status, statusRow).AddComponent<Image> ();
			img.sprite = s;
			img.preserveAspect = true;
			LayoutElement le = img.gameObject.AddComponent<LayoutElement> ();
			le.preferredWidth = 24f;
			le.preferredHeight = 24f;
		}

		string description = string.IsNullOrEmpty (item.description) ? "" : item.description.Replace ("\\n", "\n");
		detailDesc.text = description;

		combosLabel.text = "Ingredients";
		foreach (Transform child in combosContent) Destroy (child.gameObject);
		foreach (Recipe r in e.recipes) {
			comboRow (r);
		}
	}

	void comboRow (Recipe r) {
		bool crafted = RecipeBook.isDiscovered (r);
		GameObject row = ui ("Combo", combosContent);
		LayoutElement le = row.AddComponent<LayoutElement> ();
		le.preferredHeight = 34f;
		le.minHeight = 34f;
		Image bg = row.AddComponent<Image> ();
		bg.color = crafted ? new Color (0f, 0f, 0f, 0.22f) : new Color (0f, 0f, 0f, 0.12f);
		HorizontalLayoutGroup h = row.AddComponent<HorizontalLayoutGroup> ();
		h.padding = new RectOffset (8, 10, 3, 3);
		h.spacing = 6f;
		h.childAlignment = TextAnchor.MiddleLeft;
		h.childControlWidth = true;
		h.childControlHeight = true;
		h.childForceExpandWidth = false;
		h.childForceExpandHeight = false;

		Color nameColor = crafted ? Color.white : new Color (0.88f, 0.9f, 1f, 1f);
		ingredient (row.transform, r.getIngredient1 (), nameColor);
		Text plus = text ("+", row.transform, bodyFont, 16, MutedText, TextAnchor.MiddleCenter);
		plus.text = "+";
		ingredient (row.transform, r.getIngredient2 (), nameColor);

		GameObject spacer = ui ("Spacer", row.transform);
		spacer.AddComponent<LayoutElement> ().flexibleWidth = 1f;

		string extra = r.getCraftingCost ("downtime") + " stamina";
		if (!string.IsNullOrEmpty (r.getByProduct ())) {
			extra = "keeps " + ingredientName (r.getByProduct ()) + "   " + extra;
		}
		Text cost = text ("Cost", row.transform, bodyFont, 13, MutedText, TextAnchor.MiddleRight);
		cost.text = extra;
		if (crafted) {
			Text tick = text ("Crafted", row.transform, bodyFont, 13, HighlightText, TextAnchor.MiddleRight);
			tick.text = "crafted";
		}
	}

	void ingredient (Transform parent, string type, Color color) {
		Item item = lookupType (type);
		Sprite sprite = item != null ? item.getDisplaySprite () : null;
		if (sprite != null) {
			Image icon = ui ("Icon", parent).AddComponent<Image> ();
			setSprite (icon, sprite);
			LayoutElement le = icon.gameObject.AddComponent<LayoutElement> ();
			le.preferredWidth = 28f;
			le.preferredHeight = 28f;
		}
		Text label = text (type, parent, bodyFont, 15, color, TextAnchor.MiddleLeft);
		label.text = ingredientName (type);
	}

	void showToast (string message) {
		toastText.text = message;
		toastGroup.gameObject.SetActive (true);
		toastGroup.alpha = 1f;
		toastTimer = 4f;
	}

	// ------------------------------------------------------------------ UI construction

	void buildUI () {
		if (EventSystem.current == null && Object.FindFirstObjectByType<EventSystem> () == null) {
			GameObject es = new GameObject ("EventSystem", typeof (EventSystem), typeof (StandaloneInputModule));
			es.transform.SetParent (transform, false);
		}

		GameObject canvasGo = new GameObject ("RecipeBookCanvas", typeof (RectTransform));
		canvasGo.transform.SetParent (transform, false);
		Canvas canvas = canvasGo.AddComponent<Canvas> ();
		canvas.renderMode = RenderMode.ScreenSpaceOverlay;
		canvas.sortingOrder = 50;
		CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler> ();
		scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
		scaler.referenceResolution = new Vector2 (1280f, 720f);   // same as the game's HUD canvas
		scaler.matchWidthOrHeight = 0.5f;
		canvasGo.AddComponent<GraphicRaycaster> ();

		// toast: a small blue panel (lives outside the book so it shows during play)
		GameObject toast = ui ("Toast", canvasGo.transform);
		place ((RectTransform)toast.transform, new Vector2 (0.5f, 1f), new Vector2 (0f, -60f), new Vector2 (620f, 56f), new Vector2 (0.5f, 1f));
		Image toastImage = toast.AddComponent<Image> ();
		bluePanel (toastImage, panelSprite);
		toastImage.raycastTarget = false;
		toastGroup = toast.AddComponent<CanvasGroup> ();
		toastGroup.interactable = false;
		toastGroup.blocksRaycasts = false;
		toastText = text ("Text", toast.transform, bodyFont, 18, Color.white, TextAnchor.MiddleCenter);
		stretch (toastText.rectTransform, Vector2.zero, Vector2.one, new Vector2 (18f, 6f), new Vector2 (-18f, -6f));
		toast.SetActive (false);

		root = ui ("RecipeBook", canvasGo.transform);
		stretch ((RectTransform)root.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
		root.AddComponent<Image> ().color = new Color (0f, 0f, 0f, 0.72f);

		GameObject window = ui ("Window", root.transform);
		place ((RectTransform)window.transform, new Vector2 (0.5f, 0.5f), Vector2.zero, new Vector2 (1100f, 600f), new Vector2 (0.5f, 0.5f));
		bluePanel (window.AddComponent<Image> (), frameSprite);

		Text title = text ("Title", window.transform, titleFont, 32, Color.white, TextAnchor.MiddleLeft);
		stretch (title.rectTransform, new Vector2 (0f, 1f), new Vector2 (0.6f, 1f), new Vector2 (24f, -58f), new Vector2 (0f, -8f));
		title.text = "Recipe Book";

		countText = text ("Count", window.transform, bodyFont, 16, MutedText, TextAnchor.MiddleRight);
		stretch (countText.rectTransform, new Vector2 (0.6f, 1f), new Vector2 (1f, 1f), new Vector2 (0f, -58f), new Vector2 (-24f, -8f));

		Text hint = text ("Hint", window.transform, bodyFont, 13, MutedText, TextAnchor.MiddleCenter);
		stretch (hint.rectTransform, new Vector2 (0f, 0f), new Vector2 (1f, 0f), new Vector2 (0f, 6f), new Vector2 (0f, 30f));
		hint.text = "W/S or Up/Down: browse      Esc: back";
		stretch (hint.rectTransform, new Vector2 (0f, 0f), new Vector2 (1f, 0f), new Vector2 (0f, 10f), new Vector2 (0f, 34f));

		GameObject back = ui ("Back", window.transform);
		place ((RectTransform)back.transform, new Vector2 (1f, 0f), new Vector2 (-24f, 8f), new Vector2 (110f, 30f), new Vector2 (1f, 0f));
		back.AddComponent<Image> ().color = new Color (1f, 1f, 1f, 0f);   // invisible hit area, like the pause menu buttons
		Button backButton = back.AddComponent<Button> ();
		backButton.transition = Selectable.Transition.None;
		backButton.navigation = new Navigation { mode = Navigation.Mode.None };
		backButton.onClick.AddListener (close);
		Text backLabel = text ("Label", back.transform, bodyFont, 20, Color.white, TextAnchor.MiddleCenter);
		stretch (backLabel.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
		backLabel.text = "Back";
		back.AddComponent<PauseButton> ().buttonText = backLabel;   // yellow on hover, as in the pause menu

		emptyText = text ("Empty", window.transform, bodyFont, 18, MutedText, TextAnchor.MiddleCenter);
		stretch (emptyText.rectTransform, Vector2.zero, Vector2.one, new Vector2 (40f, 40f), new Vector2 (-40f, -60f));
		emptyText.text = "Nothing discovered yet.\nCombine two items to craft something, and it will be recorded here.";

		// left: scrolling list of discovered items
		listScroll = scrollArea ("List", window.transform, out listContent);
		listScroll.gameObject.AddComponent<Image> ().color = InsetColor;
		stretch ((RectTransform)listScroll.transform, new Vector2 (0f, 0f), new Vector2 (0f, 1f), new Vector2 (20f, 36f), new Vector2 (360f, -66f));

		// right: details
		detailPanel = ui ("Detail", window.transform);
		stretch ((RectTransform)detailPanel.transform, Vector2.zero, Vector2.one, new Vector2 (384f, 36f), new Vector2 (-20f, -66f));
		detailPanel.AddComponent<Image> ().color = InsetColor;

		GameObject iconBox = ui ("IconBox", detailPanel.transform);
		place ((RectTransform)iconBox.transform, new Vector2 (0f, 1f), new Vector2 (16f, -16f), new Vector2 (140f, 140f), new Vector2 (0f, 1f));
		iconBox.AddComponent<Image> ().color = new Color (0f, 0f, 0f, 0.25f);
		detailIcon = ui ("Icon", iconBox.transform).AddComponent<Image> ();
		stretch (detailIcon.rectTransform, Vector2.zero, Vector2.one, new Vector2 (10f, 10f), new Vector2 (-10f, -10f));
		detailIcon.preserveAspect = true;

		detailTier = ui ("Tier", detailPanel.transform).AddComponent<Image> ();
		place (detailTier.rectTransform, new Vector2 (0f, 1f), new Vector2 (172f, -58f), new Vector2 (132f, 18f), new Vector2 (0f, 1f));   // tier banners are 220x30
		detailTier.preserveAspect = true;

		detailName = text ("Name", detailPanel.transform, titleFont, 28, Color.white, TextAnchor.UpperLeft);
		stretch (detailName.rectTransform, new Vector2 (0f, 1f), new Vector2 (1f, 1f), new Vector2 (172f, -54f), new Vector2 (-16f, -16f));

		GameObject status = ui ("Status", detailPanel.transform);
		statusRow = (RectTransform)status.transform;
		stretch (statusRow, new Vector2 (0f, 1f), new Vector2 (1f, 1f), new Vector2 (312f, -80f), new Vector2 (-16f, -56f));
		HorizontalLayoutGroup sh = status.AddComponent<HorizontalLayoutGroup> ();
		sh.spacing = 6f;
		sh.childAlignment = TextAnchor.MiddleLeft;
		sh.childControlWidth = true;
		sh.childControlHeight = true;
		sh.childForceExpandWidth = false;
		sh.childForceExpandHeight = false;

		detailDesc = text ("Description", detailPanel.transform, bodyFont, 16, Color.white, TextAnchor.UpperLeft);
		stretch (detailDesc.rectTransform, new Vector2 (0f, 1f), new Vector2 (1f, 1f), new Vector2 (172f, -204f), new Vector2 (-16f, -90f));
		detailDesc.horizontalOverflow = HorizontalWrapMode.Wrap;
		detailDesc.verticalOverflow = VerticalWrapMode.Truncate;

		combosLabel = text ("Ingredients", detailPanel.transform, titleFont, 18, Color.white, TextAnchor.LowerLeft);
		stretch (combosLabel.rectTransform, new Vector2 (0f, 1f), new Vector2 (1f, 1f), new Vector2 (16f, -236f), new Vector2 (-16f, -208f));

		ScrollRect combos = scrollArea ("Combos", detailPanel.transform, out combosContent);
		stretch ((RectTransform)combos.transform, Vector2.zero, Vector2.one, new Vector2 (16f, 12f), new Vector2 (-16f, -242f));
	}

	ScrollRect scrollArea (string name, Transform parent, out RectTransform content) {
		GameObject go = ui (name, parent);
		ScrollRect scroll = go.AddComponent<ScrollRect> ();
		scroll.horizontal = false;
		scroll.movementType = ScrollRect.MovementType.Clamped;
		scroll.scrollSensitivity = 30f;

		GameObject viewport = ui ("Viewport", go.transform);
		stretch ((RectTransform)viewport.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
		viewport.AddComponent<RectMask2D> ();
		viewport.AddComponent<Image> ().color = new Color (0f, 0f, 0f, 0.01f);   // catches scroll/drag over gaps

		GameObject contentGo = ui ("Content", viewport.transform);
		content = (RectTransform)contentGo.transform;
		content.anchorMin = new Vector2 (0f, 1f);
		content.anchorMax = new Vector2 (1f, 1f);
		content.pivot = new Vector2 (0.5f, 1f);
		content.anchoredPosition = Vector2.zero;
		content.sizeDelta = Vector2.zero;
		VerticalLayoutGroup v = contentGo.AddComponent<VerticalLayoutGroup> ();
		v.spacing = RowSpacing;
		v.childControlWidth = true;
		v.childControlHeight = true;
		v.childForceExpandWidth = true;
		v.childForceExpandHeight = false;
		contentGo.AddComponent<ContentSizeFitter> ().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

		scroll.viewport = (RectTransform)viewport.transform;
		scroll.content = content;
		return scroll;
	}

	// The game's blue 9-sliced panel look
	static void bluePanel (Image image, Sprite sprite) {
		if (sprite != null) {
			image.sprite = sprite;
			image.type = Image.Type.Sliced;
			image.color = Color.white;
		} else {
			image.color = new Color (0.16f, 0.16f, 0.5f, 0.97f);
		}
	}

	static GameObject ui (string name, Transform parent) {
		GameObject go = new GameObject (name, typeof (RectTransform));
		go.transform.SetParent (parent, false);
		go.layer = 5;   // UI
		return go;
	}

	static Text text (string name, Transform parent, Font font, int size, Color color, TextAnchor anchor) {
		Text t = ui (name, parent).AddComponent<Text> ();
		t.font = font;
		t.fontSize = size;
		t.color = color;
		t.alignment = anchor;
		t.horizontalOverflow = HorizontalWrapMode.Overflow;
		t.verticalOverflow = VerticalWrapMode.Overflow;
		t.raycastTarget = false;
		return t;
	}

	static void setSprite (Image image, Sprite sprite) {
		image.sprite = sprite;
		image.preserveAspect = true;
		image.enabled = sprite != null;
		image.raycastTarget = false;
	}

	static void stretch (RectTransform rt, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax) {
		rt.anchorMin = anchorMin;
		rt.anchorMax = anchorMax;
		rt.offsetMin = offsetMin;
		rt.offsetMax = offsetMax;
	}

	static void place (RectTransform rt, Vector2 anchor, Vector2 position, Vector2 size, Vector2 pivot) {
		rt.anchorMin = anchor;
		rt.anchorMax = anchor;
		rt.pivot = pivot;
		rt.anchoredPosition = position;
		rt.sizeDelta = size;
	}
}
