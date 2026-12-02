using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class FrontDoor : Interactive {

	public Sprite siegeSprite;
	[SerializeField]
	private Text textBox;
	[SerializeField]
	public BoxCollider2D warningTrigger;
	private string warningString;
	[SerializeField]
	private Sprite playerPortrait;
	private GameController gameCon;
	private PlayerController playerCon;

	private bool warningPlayed;

	[Header("Door Shake Parameters")]
	[SerializeField]
	private float shakeDuration;
	[SerializeField]
	private float shakeAmount;
	private Vector3 originalPosition;
	private float shakeTimer;

	void Start() {
		originalPosition = transform.localPosition;
		gameCon = GameObject.FindGameObjectWithTag ("GameController").GetComponent<GameController> ();
		playerCon = GameObject.FindGameObjectWithTag ("Player").GetComponent<PlayerController> ();
		warningString = "The streets outside are crawling with those things. I won't last 2 minutes out there...";
		Invoke ("enableWarning", 5.0f);
	}

	// (The "streets are crawling" warning used to play when walking near the door; it now plays
	// only when the door is used during a siege, see OpenScavenge.)

	public void interact() {
		OpenScavenge ();
	}

	//Scavenging: standard game, downtime only
	private bool canScavenge() {
		return gameCon.getGameMode () == "story" && gameCon.getPhase () == "downtime";
	}

	private void OpenScavenge() {
		if (canScavenge ()) {
			ScavengeUI.openFor (this);
		} else {
			if (gameCon.getPhase () == "siege") {
				gameCon.showDialog (new Dialog (warningString, null, 5.0f));
			}
			finishUse ();
		}
	}

	//PlayerController marks the player busy before interact(); release them when done
	public void finishUse() {
		playerCon.isBusy = false;
	}

	override public void updateHighlightColor() {
		if (canScavenge ()) {
			GetComponent<SpriteOutline> ().color = positiveColor;
		} else {
			GetComponent<SpriteOutline> ().color = negativeColor;
		}
	}

	public void shakeDoor() {
		StartCoroutine ("ShakeDoor");
	}

	public void setSiegeMode() {
		GetComponent<SpriteRenderer> ().sprite = siegeSprite;
		transform.position = new Vector3 (94.586f, -2.16f);
	}

	private void enableWarning() {
		warningTrigger.enabled = true;
	}

	IEnumerator ShakeDoor() {
		shakeTimer = shakeDuration;
		while (shakeTimer > 0f)
		{
			transform.localPosition = originalPosition + Random.insideUnitSphere * shakeAmount;

			shakeTimer -= Time.deltaTime;

			if (shakeTimer <= 0f) {
				shakeTimer = 0f;
				transform.localPosition = originalPosition;
			}
			yield return null;
		}
	}
}
