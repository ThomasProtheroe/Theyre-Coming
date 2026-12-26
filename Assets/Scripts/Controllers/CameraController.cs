using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class CameraController : MonoBehaviour {

	public float moveThreshold;
	public float cameraSpeed;
	public float backgroundSpeedDivisor = 10.0f;
	private float xDiff;
	[System.NonSerialized]
	public PlayerController follow;   // player 1 unless set (co-op gives each camera its own)
	private Transform player;
	private Vector3 targetPos;

	// Use this for initialization
	void Start () {
		if (follow == null) {
			follow = Players.First;
		}
		follow.view = this;
		player = follow.transform;
		transform.position = new Vector3 (player.position.x, transform.position.y, transform.position.z);
	}

	// Jump straight to the player, with the background centred again (they've changed rooms)
	public void snap() {
		transform.position = new Vector3 (follow.transform.position.x, transform.position.y, transform.position.z);
		transform.GetChild (0).localPosition = new Vector3 (0.0f, -1.5f, 10.0f);
	}
	
	// Update is called once per frame
	void FixedUpdate () {
		float backgroundSpeed = (cameraSpeed * Time.deltaTime) / backgroundSpeedDivisor;

		if (player.transform.position.x > gameObject.transform.position.x) {
			xDiff = player.transform.position.x - gameObject.transform.position.x;
			backgroundSpeed *= -1;
		} else {
			xDiff = gameObject.transform.position.x - player.transform.position.x;
		}

		if (xDiff >= moveThreshold) {
			targetPos = player.transform.position;
			targetPos.y = gameObject.transform.position.y;
			targetPos.z = gameObject.transform.position.z;
			gameObject.transform.position = Vector3.MoveTowards (gameObject.transform.position, targetPos, cameraSpeed * Time.deltaTime);

			//Move parallax background
			SpriteRenderer backgroundSprite = gameObject.GetComponentInChildren<SpriteRenderer> ();
			backgroundSprite.transform.localPosition = new Vector3 (backgroundSprite.transform.localPosition.x + backgroundSpeed, backgroundSprite.transform.localPosition.y, backgroundSprite.transform.localPosition.z);
		}
	}
}
