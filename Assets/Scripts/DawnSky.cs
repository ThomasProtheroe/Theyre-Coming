using System.Collections;
using UnityEngine;

// Fades the night sky background into a dawn version when a night is survived (standard game),
// and back to night while the player sleeps.
//
// The dawn painting (Resources/Backgrounds/Dawn - background.png, a colour-graded copy of the
// night sky) is laid exactly over the night background as a child sprite, so it scrolls with
// the camera's parallax and only its alpha changes.
public class DawnSky : MonoBehaviour {

	public const float DefaultFadeTime = 5f;

	SpriteRenderer dawn;

	void Start () {
		CameraController cam = Object.FindFirstObjectByType<CameraController> ();
		// CameraController scrolls the first SpriteRenderer under the camera: that's the night sky
		SpriteRenderer night = cam != null ? cam.GetComponentInChildren<SpriteRenderer> () : null;
		Sprite dawnSprite = Resources.Load<Sprite> ("Backgrounds/Dawn - background");
		if (night == null || dawnSprite == null) {
			Debug.LogWarning ("DawnSky: night background or dawn sprite not found; dawn disabled");
			return;
		}
		GameObject go = new GameObject ("DawnSky");
		go.layer = night.gameObject.layer;
		go.transform.SetParent (night.transform, false);
		dawn = go.AddComponent<SpriteRenderer> ();
		dawn.sprite = dawnSprite;
		dawn.sortingLayerID = night.sortingLayerID;
		dawn.sortingOrder = night.sortingOrder + 1;
		dawn.drawMode = night.drawMode;
		dawn.size = night.size;
		dawn.flipX = night.flipX;
		dawn.flipY = night.flipY;
		setAlpha (0f);
	}

	public void fadeToDawn (float seconds = DefaultFadeTime) {
		fadeTo (1f, seconds);
	}

	public void fadeToNight (float seconds = DefaultFadeTime) {
		fadeTo (0f, seconds);
	}

	// Instantly back to night (e.g. while the screen is black during sleep)
	public void setNight () {
		StopAllCoroutines ();
		setAlpha (0f);
	}

	void fadeTo (float target, float seconds) {
		if (dawn == null) return;
		StopAllCoroutines ();
		StartCoroutine (Fade (target, seconds));
	}

	IEnumerator Fade (float target, float seconds) {
		float start = dawn.color.a;
		for (float t = 0f; t < seconds; t += Time.deltaTime) {
			float k = Mathf.SmoothStep (0f, 1f, t / seconds);
			setAlpha (Mathf.Lerp (start, target, k));
			yield return null;
		}
		setAlpha (target);
	}

	void setAlpha (float a) {
		if (dawn == null) return;
		Color c = dawn.color;
		c.a = a;
		dawn.color = c;
	}
}
