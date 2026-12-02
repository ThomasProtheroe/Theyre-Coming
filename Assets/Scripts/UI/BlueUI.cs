using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Helpers for building UI in code that matches the game's blue panels (pause menu, description
// box): 9-sliced blue sprites, the LCD font, white text and yellow highlights.
// Used by RecipeBookUI and ScavengeUI via "using static BlueUI;".
public static class BlueUI {

	public static readonly Color HighlightText = Color.yellow;
	public static readonly Color MutedText = new Color (0.78f, 0.82f, 1f, 1f);
	public static readonly Color InsetColor = new Color (0f, 0f, 0f, 0.18f);

	// Fonts and sprites read from the scene's own UI, so code-built panels match it
	public class Style {
		public Font titleFont, bodyFont;
		public Sprite frameSprite;   // pause menu frame (DialogBlueMinimal)
		public Sprite panelSprite;   // description / dialog panel (DialogBlue1)
	}

	public static Style findStyle (GameController gameCon) {
		Style s = new Style ();
		Font fallback = Resources.GetBuiltinResource<Font> ("LegacyRuntime.ttf");
		DescriptionPanel desc = Object.FindFirstObjectByType<DescriptionPanel> (FindObjectsInactive.Include);
		s.titleFont = desc != null && desc.itemName != null && desc.itemName.font != null ? desc.itemName.font : fallback;
		s.bodyFont = desc != null && desc.descriptionText != null && desc.descriptionText.font != null ? desc.descriptionText.font : s.titleFont;
		if (gameCon != null && gameCon.pauseMenu != null) {
			foreach (Image img in gameCon.pauseMenu.GetComponentsInChildren<Image> (true)) {
				if (img.sprite != null && img.type == Image.Type.Sliced) { s.frameSprite = img.sprite; break; }
			}
		}
		if (desc != null) {
			Image descImage = desc.GetComponent<Image> ();
			if (descImage != null && descImage.sprite != null) s.panelSprite = descImage.sprite;
		}
		if (s.frameSprite == null) s.frameSprite = s.panelSprite;
		if (s.panelSprite == null) s.panelSprite = s.frameSprite;
		return s;
	}

	// A screen-space overlay canvas scaled like the game's HUD canvas (1280x720 reference)
	public static Canvas overlayCanvas (string name, Transform parent, int sortingOrder) {
		if (EventSystem.current == null && Object.FindFirstObjectByType<EventSystem> () == null) {
			GameObject es = new GameObject ("EventSystem", typeof (EventSystem), typeof (StandaloneInputModule));
			es.transform.SetParent (parent, false);
		}
		GameObject canvasGo = new GameObject (name, typeof (RectTransform));
		canvasGo.transform.SetParent (parent, false);
		Canvas canvas = canvasGo.AddComponent<Canvas> ();
		canvas.renderMode = RenderMode.ScreenSpaceOverlay;
		canvas.sortingOrder = sortingOrder;
		CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler> ();
		scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
		scaler.referenceResolution = new Vector2 (1280f, 720f);
		scaler.matchWidthOrHeight = 0.5f;
		canvasGo.AddComponent<GraphicRaycaster> ();
		return canvas;
	}

	// The game's blue 9-sliced panel look
	public static void bluePanel (Image image, Sprite sprite) {
		if (sprite != null) {
			image.sprite = sprite;
			image.type = Image.Type.Sliced;
			image.color = Color.white;
		} else {
			image.color = new Color (0.16f, 0.16f, 0.5f, 0.97f);
		}
	}

	public static GameObject ui (string name, Transform parent) {
		GameObject go = new GameObject (name, typeof (RectTransform));
		go.transform.SetParent (parent, false);
		go.layer = 5;   // UI
		return go;
	}

	public static Text text (string name, Transform parent, Font font, int size, Color color, TextAnchor anchor) {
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

	public static void setSprite (Image image, Sprite sprite) {
		image.sprite = sprite;
		image.preserveAspect = true;
		image.enabled = sprite != null;
		image.raycastTarget = false;
	}

	public static void stretch (RectTransform rt, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax) {
		rt.anchorMin = anchorMin;
		rt.anchorMax = anchorMax;
		rt.offsetMin = offsetMin;
		rt.offsetMax = offsetMax;
	}

	public static void place (RectTransform rt, Vector2 anchor, Vector2 position, Vector2 size, Vector2 pivot) {
		rt.anchorMin = anchor;
		rt.anchorMax = anchor;
		rt.pivot = pivot;
		rt.anchoredPosition = position;
		rt.sizeDelta = size;
	}
}
