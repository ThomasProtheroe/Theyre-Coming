using UnityEngine;
using UnityEngine.UI;

// Shown over a downed player in co-op: a prompt when their partner is close enough to help, and the
// first aid station's progress bar (a copy of it) while they're being revived.
public class ReviveBar : MonoBehaviour {

	const float Scale = 0.35f;     // the station's own scale, so the bar is the same size
	const float Height = 0.3f;

	PlayerController downed;
	Image outer, inner;
	GameObject label;
	Text labelText;
	string cancelMessage;

	public static ReviveBar create (PlayerController downed) {
		GameObject go = new GameObject ("ReviveBar");
		ReviveBar bar = go.AddComponent<ReviveBar> ();
		bar.downed = downed;
		go.transform.localScale = new Vector3 (Scale, Scale, 1f);
		FirstAidStation station = Object.FindFirstObjectByType<FirstAidStation> ();
		if (station != null) {
			station.copyProgressBar (go.transform, out bar.outer, out bar.inner, out bar.label);
			bar.labelText = bar.label.GetComponentInChildren<Text> (true);
			bar.cancelMessage = bar.labelText != null ? bar.labelText.text : "";
		}
		bar.LateUpdate ();
		return bar;
	}

	void LateUpdate () {
		if (downed == null || !downed.isDowned) {
			Destroy (gameObject);
			return;
		}
		transform.position = downed.transform.position + new Vector3 (0f, Height, 0f);
		if (outer == null) return;

		PlayerController helper = null;
		bool inReach = false;
		foreach (PlayerController p in Players.All) {
			if (p.isReviving (downed)) helper = p;
			if (p.canRevive (downed)) inReach = true;
		}
		outer.enabled = helper != null;
		inner.enabled = helper != null;
		if (helper != null) inner.fillAmount = helper.reviveProgress;
		label.SetActive (helper != null || inReach);
		if (labelText != null) labelText.text = helper != null ? cancelMessage : "Press \"Interact\" to revive";
	}
}
