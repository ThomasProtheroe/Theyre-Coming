using UnityEngine;
using UnityEngine.UI;
using static BlueUI;

// Local co-op (endless mode): adds a second player with their own inventory panel and camera.
//
// The screen is always split: player 1 left, player 2 right.
//
// GameController.Awake calls setUp before anything's Start runs, so everything else simply finds
// two players in Players.All.
public class CoopController : MonoBehaviour {

	static CoopController instance;

	public static bool isCoop { get { return instance != null; } }

	// Placeholder look until player 2 has their own sprites
	static readonly Color Player2Tint = new Color (0.62f, 0.8f, 1f);

	// Camera-attached visuals (sky, fade) go on their own layers so the other camera doesn't draw them
	const int View1Layer = 29, View2Layer = 30;
	const float InventoryScale = 0.7f;
	const float ControlsHintTime = 25f;

	GameController gameCon;
	PlayerController player1, player2;
	CameraController view1, view2;
	Camera camera1, camera2;
	GameObject fade1, fade2;
	SpriteRenderer fadeSprite1, fadeSprite2;
	GameObject controlsHint;

	public static void setUp (GameController gameCon, GameObject mainCamera, GameObject inventoryPanel, RectTransform descriptionBox) {
		instance = gameCon.gameObject.AddComponent<CoopController> ();
		instance.build (gameCon, mainCamera, inventoryPanel, descriptionBox);
	}

	void OnDestroy () {
		if (instance == this) instance = null;
	}

	void build (GameController controller, GameObject mainCamera, GameObject inventoryPanel, RectTransform descriptionBox) {
		gameCon = controller;
		player1 = Players.First;

		// --- second player, a step further into the room
		Vector3 position = player1.transform.position + new Vector3 (-0.7f, 0f, 0f);
		player2 = Instantiate (player1, position, player1.transform.rotation);
		player2.name = "Player 2";
		player2.playerIndex = 1;
		Players.sort ();
		foreach (TutorialPanel panel in player2.GetComponentsInChildren<TutorialPanel> (true)) {
			Destroy (panel.gameObject);
		}
		player2.GetComponent<SpriteRenderer> ().color = Player2Tint;
		player2.frontHand.GetComponent<SpriteRenderer> ().color = Player2Tint;
		player2.backHand.GetComponent<SpriteRenderer> ().color = Player2Tint;
		Physics2D.IgnoreCollision (player1.GetComponent<CapsuleCollider2D> (), player2.GetComponent<CapsuleCollider2D> ());

		// --- inventories: player 1 top left, player 2 top right, item descriptions between them
		GameObject inventory2 = Instantiate (inventoryPanel, inventoryPanel.transform.parent);
		inventory2.name = "Inventory Player 2";
		inventory2.transform.SetSiblingIndex (inventoryPanel.transform.GetSiblingIndex () + 1);
		giveInventory (player1, inventoryPanel, false);
		giveInventory (player2, inventory2, true);
		float side = inventoryPanel.GetComponent<RectTransform> ().sizeDelta.x * InventoryScale;
		descriptionBox.anchoredPosition = new Vector2 (0f, descriptionBox.anchoredPosition.y);
		descriptionBox.sizeDelta = new Vector2 (-2f * side, descriptionBox.sizeDelta.y);

		// --- second camera
		view1 = mainCamera.GetComponent<CameraController> ();
		GameObject cameraObject2 = Instantiate (mainCamera, mainCamera.transform.parent);
		cameraObject2.name = "Player 2 Camera";
		cameraObject2.tag = "Untagged";
		Destroy (cameraObject2.GetComponent<AudioListener> ());
		view2 = cameraObject2.GetComponent<CameraController> ();
		view1.follow = player1;
		view2.follow = player2;
		player1.view = view1;
		player2.view = view2;
		camera1 = mainCamera.GetComponent<Camera> ();
		camera2 = cameraObject2.GetComponent<Camera> ();
		setChildLayers (mainCamera.transform, View1Layer);
		setChildLayers (cameraObject2.transform, View2Layer);
		camera1.cullingMask &= ~(1 << View2Layer);
		camera2.cullingMask &= ~(1 << View1Layer);

		// fades are driven on camera 1's black sprite; camera 2 copies it
		fade1 = gameCon.blackFade;
		fadeSprite1 = fade1.GetComponent<SpriteRenderer> ();
		foreach (SpriteRenderer sprite in cameraObject2.GetComponentsInChildren<SpriteRenderer> (true)) {
			if (sprite.name == fade1.name) {
				fadeSprite2 = sprite;
				fade2 = sprite.gameObject;
			}
		}

		camera1.rect = new Rect (0f, 0f, 0.5f, 1f);
		camera2.rect = new Rect (0.5f, 0f, 0.5f, 1f);

		buildOverlay ();
	}

	void giveInventory (PlayerController player, GameObject panel, bool rightSide) {
		RectTransform rect = panel.GetComponent<RectTransform> ();
		rect.localScale = Vector3.one * InventoryScale;
		Vector2 position = rect.anchoredPosition * InventoryScale;
		if (rightSide) {
			rect.anchorMin = rect.anchorMax = new Vector2 (1f, 1f);
			position.x = -position.x + 40f * InventoryScale;   // the slots sit 20 left of the panel's centre
		}
		rect.anchoredPosition = position;

		ItemSlot[] slots = panel.GetComponentsInChildren<ItemSlot> (true);
		player.inventoryPanel = panel;
		player.itemSlot1 = slots[0];
		player.itemSlot2 = slots[1];
	}

	static void setChildLayers (Transform parent, int layer) {
		foreach (Transform child in parent) {
			child.gameObject.layer = layer;
			setChildLayers (child, layer);
		}
	}

	void buildOverlay () {
		Style style = findStyle (gameCon);
		Canvas canvas = overlayCanvas ("CoopCanvas", transform, -1);   // behind the HUD

		GameObject divider = ui ("Divider", canvas.transform);
		divider.AddComponent<Image> ().color = Color.black;
		stretch ((RectTransform)divider.transform, new Vector2 (0.5f, 0f), new Vector2 (0.5f, 1f), new Vector2 (-2f, 0f), new Vector2 (2f, 0f));

		controlsHint = ui ("Controls", canvas.transform);
		stretch ((RectTransform)controlsHint.transform, Vector2.zero, new Vector2 (1f, 0f), new Vector2 (0f, 84f), new Vector2 (0f, 140f));
		Text line1 = text ("Player 1", controlsHint.transform, style.bodyFont, 18, Color.white, TextAnchor.MiddleCenter);
		stretch (line1.rectTransform, new Vector2 (0f, 0.5f), Vector2.one, Vector2.zero, Vector2.zero);
		line1.text = PlayerControls.Player1Help;
		Text line2 = text ("Player 2", controlsHint.transform, style.bodyFont, 18, Player2Tint, TextAnchor.MiddleCenter);
		stretch (line2.rectTransform, Vector2.zero, new Vector2 (1f, 0.5f), Vector2.zero, Vector2.zero);
		line2.text = PlayerControls.Player2Help;
		Destroy (controlsHint, ControlsHintTime);
	}

	void LateUpdate () {
		if (fade2 != null) {
			if (fade2.activeSelf != fade1.activeSelf) fade2.SetActive (fade1.activeSelf);
			fadeSprite2.color = fadeSprite1.color;
		}
	}
}
