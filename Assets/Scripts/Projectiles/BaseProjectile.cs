using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class BaseProjectile : MonoBehaviour {

	public int knockback;
	public bool isActive;
	protected PlayerController player;
	[SerializeField]
	private EnhancedAudioClip impactSound;
	[SerializeField]
	protected SoundController soundController;

	public virtual void Start() {
		if (player == null) {
			player = Players.nearest (transform.position);
		}
		soundController = GameObject.FindGameObjectWithTag ("SoundController").GetComponent<SoundController> ();
	}

	public virtual void fire() {
		isActive = true;
		//Fired by whoever is holding the weapon it was loaded in
		PlayerController shooter = GetComponentInParent<PlayerController> ();
		player = shooter != null ? shooter : Players.nearest (transform.position);
		transform.parent = null;
		onFire ();
	}

	public void breakProjectile() {
		Rigidbody2D body = GetComponent<Rigidbody2D>();
		body.linearVelocity = Vector2.zero;

		gameObject.layer = 11;

		//int xBreakForce = Random.Range(-100, 100);
		//int yBreakForce = Random.Range(60, 100);

		body.bodyType = RigidbodyType2D.Dynamic;
		//body.AddForce (new Vector2 (xBreakForce, yBreakForce));
		body.AddTorque (25.0f);

		StartCoroutine ("beginSpriteFlash");
		StartCoroutine ("destroyAfterTime", 1.0f);
	}

	protected void onFire() {
		Collider2D[] colliders = new Collider2D[50];
		GetComponent<Collider2D> ().Overlap(new ContactFilter2D(), colliders);
		foreach (Collider2D collider in colliders) {
			if (collider && collider.gameObject.tag == "Enemy") {
				bool cont = hitTarget (collider.gameObject.GetComponent<Enemy> ());
				if (!cont) {
					break;
				}
			}
		}
	}

	protected virtual bool hitTarget(Enemy target) {
		return true;
	}

	protected void playImpactSound() {
		soundController.playPriorityOneShot (impactSound);
	}

	/**** Coroutines ****/ 
	IEnumerator destroyAfterTime(float time) {
		yield return new WaitForSeconds(time);

		Destroy (gameObject);
	}

	IEnumerator beginSpriteFlash() {
		while (true) {
			SpriteRenderer sprite = gameObject.GetComponent<SpriteRenderer> ();
			if (sprite.enabled) {
				sprite.enabled = false;
			} else {
				sprite.enabled = true;
			}

			yield return new WaitForSeconds (0.05f);
		}
	}
}
