using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

public class MainMenuController : MonoBehaviour {

	// Use this for initialization
	void Start () {
		Cursor.lockState = CursorLockMode.None;

		if (!PlayerPrefs.HasKey ("tutorialPlay")) {
			PlayerPrefs.SetInt ("tutorialPlay", 1);
		}

		addCoopButton ();
	}

	// "Endless Co-op", copied from the Endless Mode button so it looks and sounds the same
	void addCoopButton() {
		GameObject endless = GameObject.Find ("EndlessButton");
		if (endless == null) {
			return;
		}
		GameObject coop = Instantiate (endless, endless.transform.parent);
		coop.name = "EndlessCoopButton";
		coop.transform.SetSiblingIndex (endless.transform.GetSiblingIndex () + 1);
		coop.GetComponentInChildren<Text> ().text = "Endless Co-op";

		//Swap the "start endless" action; keep the click sound and the rest
		Button button = coop.GetComponent<Button> ();
		for (int i = 0; i < button.onClick.GetPersistentEventCount (); i++) {
			if (button.onClick.GetPersistentMethodName (i) == "startEndlessGame") {
				LoadSceneOnClick loader = (LoadSceneOnClick)button.onClick.GetPersistentTarget (i);
				button.onClick.SetPersistentListenerState (i, UnityEventCallState.Off);
				button.onClick.AddListener (loader.startEndlessCoopGame);
			}
		}

		//The panel shares out a fixed height; make room for one more button
		RectTransform panel = (RectTransform)endless.transform.parent;
		panel.sizeDelta += new Vector2 (0f, 50f);
	}

//TODO - Remove from final build
	void Update () {
		if (Input.GetKeyDown ("t")) {
				PlayerPrefs.SetInt("tutorialPlay", 1);
			}
	}
}
