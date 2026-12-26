using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class PlayerController : MonoBehaviour {

	[System.NonSerialized]
	public int playerIndex;              // 0 = player 1, 1 = player 2 (co-op)
	[System.NonSerialized]
	public CameraController view;        // the camera following this player
	[System.NonSerialized]
	public GameObject inventoryPanel;    // co-op: this player's own inventory panel

	public float playerSpeed;
	public float slowReduction;
	private float currentSpeed;
	public int xThrowStrength;
	public int yThrowStrength;
	public int punchDamage;
	public int maxHealth;
	[HideInInspector]
	public int health;
	private int woundState;
	public float maxStamina;
	[HideInInspector]
	public float stamina;


	[HideInInspector]
	public List<GameObject> nearInteractives = new List<GameObject>();
	[HideInInspector]
	public GameObject heldItem;
	[HideInInspector]
	public GameObject heldItemParent;
	[HideInInspector]
	public GameObject handsParent;
	[HideInInspector]
	public GameObject stashedItem;
	[HideInInspector]
	public GameObject frontHand;
	[HideInInspector]
	public GameObject backHand;
	public GameObject craftingCloud;
	public ParticleSystem dripPS;
	public Sprite deathSprite;
	public Area currentArea;
	[HideInInspector]
	public GameController gameCon;
	public SoundController soundCon;

	public EnhancedAudioClip[] hitSounds;
	public EnhancedAudioClip acidHitSound;
	public EnhancedAudioClip[] walkingSounds;
	public EnhancedAudioClip deathSound;

	[HideInInspector]
	public ItemSlot itemSlot1;
	[HideInInspector]
	public ItemSlot itemSlot2;
	[HideInInspector]
	public ItemSlot activeSlot;
	[HideInInspector]
	public SpriteRenderer playerSprite;

	private Animator anim;
	private Animator handsAnim;
	private AudioSource source;
	private Rigidbody2D rigidBody;
	private GameObject closestInteractive;
	private GameObject beingCrafted;
	private Item craftingWith;   //the item on the floor being used up
	private GameObject staminaBar;
	private float burnImmunityTimer;
	private float bileImmunityTimer;
	private float slowedTimer;
	private float moveX;
	[HideInInspector]
	public bool isBusy;
	[HideInInspector]
	public bool isTargetable;
	public bool isInvulnerable;
	[HideInInspector]
	public bool isAttacking;
	public bool isDead;
	public bool isWalking;
	private bool isCrafting;
	public bool isHealing;
	private bool handsFlipped;
	[SerializeField]
	private bool startLeft;

	//Co-op: at zero health a player goes down until their partner revives them. The game only ends
	//when nobody is left standing.
	private const float ReviveTime = 8f;           // seconds, uninterrupted
	private const float ReviveReach = 1f;
	private const float ReviveHealth = 0.5f;       // fraction of max health
	private const float ReviveGraceTime = 2f;      // can't be hurt right after getting up
	[System.NonSerialized]
	public bool isDowned;
	private PlayerController reviveTarget;
	private float reviveTimer;
	private float graceTimer;
	private Vector3 standingScale;
	private FirstAidStation healingStation;
	public float reviveProgress { get { return reviveTimer / ReviveTime; } }

	//Player input storage
	private bool cinematicControl;
	// Set while a full-screen menu (e.g. the recipe book) is open: all player input reads as nothing
	public bool inputBlocked;
	[HideInInspector]
	public float moveInput;
	[HideInInspector]
	public float verticalInput;
	[HideInInspector]
	public bool useInput;
	[HideInInspector]
	public bool interactInput;
	[HideInInspector]
	public bool swapInput;
	[HideInInspector]
	public bool dropInput;

	void Awake() {
		Players.add (this);
	}

	void OnDestroy() {
		Players.remove (this);
	}

	void Start() {
		anim = gameObject.GetComponent<Animator> ();
		source = gameObject.GetComponent<AudioSource> ();
		handsAnim = handsParent.GetComponent<Animator> ();
		rigidBody = gameObject.GetComponent<Rigidbody2D> ();
		playerSprite = gameObject.GetComponent<SpriteRenderer> ();

		gameCon = GameObject.FindGameObjectWithTag ("GameController").GetComponent<GameController> ();
		soundCon = GameObject.FindGameObjectWithTag ("SoundController").GetComponent<SoundController> ();
		//(In co-op the slots are already set: each player has their own inventory panel)
		if (itemSlot1 == null) {
			itemSlot1 = GameObject.FindGameObjectWithTag ("ItemSlot1").GetComponent<ItemSlot> ();
			itemSlot2 = GameObject.FindGameObjectWithTag ("ItemSlot2").GetComponent<ItemSlot> ();
		}
		if (playerIndex == 0) {
			staminaBar = GameObject.FindGameObjectWithTag ("StaminaBar");
		}
		standingScale = transform.localScale;
		activeSlot = itemSlot1;
		activeSlot.setActive (true);

		health = maxHealth;
		woundState = 0;
		stamina = maxStamina / 2;
		if (!gameCon.usesStamina ()) {
			//Endless: no stamina system. Full stamina (no slowdown), nothing costs any, bar hidden.
			stamina = maxStamina;
			showStaminaBar (false);
		}
		updateStaminaBar ();
		currentSpeed = playerSpeed;
		isTargetable = true;
		burnImmunityTimer = 0.0f;
		bileImmunityTimer = 0.0f;
		slowedTimer = 0.0f;

		if (startLeft) {
			flipPlayer ();
		}
	}

	// Update is called once per frame
	void Update () {
		if (inputBlocked) {
			clearPlayerInput ();
		} else if (!cinematicControl) {
			PlayerControls.read (this);
		}

		if (heldItem) {
			isAttacking = heldItem.GetComponent<Item> ().isAttacking;
		} else {
			isAttacking = false;
		}

		if (isWalking && (isAttacking || isBusy)) {
			stopWalking();
		}

		if (isBusy) {
			checkInterrupt ();
		} else if (!isAttacking && !isDead) {
			playerMove ();
			checkPlayerInput ();
		}
			
		updateRevive ();
		updateClosestInteractive ();

		if (graceTimer > 0.0f) {
			graceTimer -= Time.deltaTime;
		}
		if (burnImmunityTimer > 0.0f) {
			burnImmunityTimer -= Time.deltaTime;
		}
		if (bileImmunityTimer > 0.0f) {
			bileImmunityTimer -= Time.deltaTime;
		}
		if (slowedTimer > 0.0f) {
			slowedTimer -= Time.deltaTime;
			if (slowedTimer <= 0.0f) {
				//slow condition has ended
				endSlowed();
			}
		}
	}

	void OnTriggerEnter2D (Collider2D other) {
		if ((other.gameObject.tag == "Item" && (other.GetComponent<Item> ().pickupCollider == other)) || other.gameObject.tag == "Transition" || other.gameObject.tag == "Interactive") {
			nearInteractives.Add (other.gameObject);
		} else if (other.gameObject.tag == "Enemy") {
			Enemy enemy = other.gameObject.GetComponent<Enemy> ();
			if (other == enemy.attackHitbox && !isInvulnerable && !enemy.hitPlayer) {
				enemy.hitPlayer = true;
				takeHit (enemy.attackDamage);
			}
		}
	}

	void OnTriggerExit2D (Collider2D other) {
		if ((other.gameObject.tag == "Item" && (other.GetComponent<Item> ().pickupCollider == other)) || other.gameObject.tag == "Transition" || other.gameObject.tag == "Interactive") {
			other.GetComponent<Interactive> ().disableHighlight (this);
			nearInteractives.Remove(other.gameObject);
		}
	}

	void OnTriggerStay2D(Collider2D other) {
		if (other.gameObject.tag == "Enemy") {
			Enemy enemy = other.gameObject.GetComponent<Enemy> ();
			if (enemy.getIsBurning() && other == enemy.proximityHitbox && burnImmunityTimer <= 0.0f && !isInvulnerable) {
				takeFireHit ();
			}
		}
	}

	void clearPlayerInput() {
		moveInput = 0f;
		verticalInput = 0f;
		useInput = false;
		interactInput = false;
		swapInput = false;
		dropInput = false;
	}

	void checkPlayerInput() {
		//Helping a downed partner comes before anything else nearby
		if (checkRevive ()) {
			return;
		}

		if (nearInteractives.Count != 0) {
			checkTravel ();
			checkInteract ();

			if (!heldItem) {
				checkPickup ();
			} else {
				checkCraft ();
			}
		}

		//Since we are sharing a key for both, only check for item use if not throwing item
		if (!checkThrow ()) {
			checkUse ();
		}

		if (heldItem) {
			checkDrop ();
		}
		checkSwapItem ();
	}

	void checkInterrupt() {
		if (!interactInput) {
			return;
		}

		cancelHealing ();
		cancelRevive ();
	}

	//Close enough to a downed partner, and free to help them?
	public bool canRevive(PlayerController other) {
		return other != this && other.isDowned && !isDead && !isBusy && !isAttacking
			&& currentArea == other.currentArea
			&& Mathf.Abs (transform.position.x - other.transform.position.x) <= ReviveReach;
	}

	public bool isReviving(PlayerController other) {
		return reviveTarget != null && reviveTarget == other;
	}

	bool checkRevive() {
		if (!interactInput || verticalInput != 0) {
			return false;
		}
		foreach (PlayerController other in Players.All) {
			if (canRevive (other)) {
				rigidBody.linearVelocity = Vector2.zero;
				anim.SetInteger ("State", 0);
				handsAnim.SetBool ("Walking", false);
				handsAnim.SetBool ("Ready", false);
				isBusy = true;
				reviveTarget = other;
				reviveTimer = 0.0f;
				return true;
			}
		}
		return false;
	}

	void updateRevive() {
		if (reviveTarget == null) {
			return;
		}
		reviveTimer += Time.deltaTime;
		if (reviveTimer >= ReviveTime) {
			PlayerController revived = reviveTarget;
			cancelRevive ();
			revived.getUp ();
		}
	}

	void cancelRevive() {
		if (reviveTarget == null) {
			return;
		}
		reviveTarget = null;
		reviveTimer = 0.0f;
		isBusy = false;
	}

	void goDown() {
		isDowned = true;
		isBusy = false;
		rigidBody.linearVelocity = Vector2.zero;
		stopWalking ();
		heldItem = null;
		activeSlot.setEmpty ();
		ReviveBar.create (this);
	}

	void getUp() {
		isDead = false;
		isDowned = false;
		isBusy = false;
		transform.localScale = standingScale;
		frontHand.GetComponent<CircleCollider2D> ().enabled = false;
		anim.Rebind ();   //out of the death animation
		alignHands ();
		showPlayerHands ();
		graceTimer = ReviveGraceTime;
		heal (Mathf.CeilToInt (maxHealth * ReviveHealth) - health);
	}

	void updateClosestInteractive() {
		//The other player may have used up or taken something we were next to
		nearInteractives.RemoveAll (i => i == null || (i.GetComponent<Item> () != null && i.GetComponent<Item> ().isHeld));
		if (isDead) {
			if (closestInteractive) {
				closestInteractive.GetComponent<Interactive> ().disableHighlight (this);
			}
			closestInteractive = null;
			return;
		}

		if (nearInteractives.Count == 0) {
			if (closestInteractive) {
				closestInteractive.GetComponent<Interactive> ().disableHighlight (this);
			}
			closestInteractive = null;
			return;
		}
		GameObject closest = nearInteractives [0];
		foreach (GameObject interactive in nearInteractives) {
			float dist = Vector3.Distance (transform.position, interactive.transform.position);
			float closestDist = Vector3.Distance (transform.position, closest.transform.position);
			if (dist < closestDist) {
				closest = interactive;
			}
		}

		Interactive interCon = closest.GetComponent<Interactive> ();
		interCon.updateHighlightColor (this);

		if (closest == closestInteractive) {
			return;
		}

		if (closestInteractive) {
			closestInteractive.GetComponent<Interactive> ().disableHighlight (this);
		}

		closestInteractive = closest;

		interCon.enableHighlight (this);
	}


	void playerMove () {
		if (moveInput > 0.0f) {
			moveX = 1.0f;
			handsAnim.SetBool ("Walking", true);
		} else if (moveInput < 0.0f) {
			moveX = -1.0f;
			handsAnim.SetBool ("Walking", true);
		} else {
			moveX = 0.0f;
			handsAnim.SetBool ("Walking", false);
		}

		if (playerSprite.flipX == true && moveX > 0.0f) {
			flipPlayer ();
		} else if (playerSprite.flipX == false && moveX < 0.0f) {
			flipPlayer ();
		}

		rigidBody.linearVelocity = new Vector2 (moveX * currentSpeed, rigidBody.linearVelocity.y);

		if (moveX != 0.0f) {
			if (isWalking) {
				return;
			}
			isWalking = true;
			anim.SetInteger("State", 1);
			soundCon.playPlayerWalkSound(walkingSounds[Random.Range(0,2)], playerIndex);
		}
		else if (moveX == 0.0f) {
			if (!isWalking) {
				return;
			}
			isWalking = false;
			anim.SetInteger("State", 0);
			soundCon.stopPlayerWalkSound(playerIndex);
		}
	}

	private void stopWalking() {
		isWalking = false;
		soundCon.stopPlayerWalkSound(playerIndex);
	}

	public void flipPlayer() {
		playerSprite.flipX = !playerSprite.flipX;

		Vector3 scale = heldItemParent.transform.localScale;
		scale.x *= -1;
		heldItemParent.transform.localScale = scale;

		float newX = craftingCloud.transform.localPosition.x * -1;
		craftingCloud.transform.localPosition = new Vector2 (newX, craftingCloud.transform.localPosition.y);

		if (heldItem) {
			heldItem.GetComponent<Item> ().flipped = !heldItem.GetComponent<Item> ().flipped;
			positionHeldItem ();
		} else {
			flipHands ();
		}
	}

	void flipHands() {
		handsFlipped = !handsFlipped;
		Vector3 scale = handsParent.transform.localScale;
		scale.x *= -1;
		handsParent.transform.localScale = scale;
	}

	public void alignHands() {
		if (handsFlipped != playerSprite.flipX) {
			flipHands ();
		}
	}

	void takeDamage(int damage) {
		cancelCrafting ();
		cancelHealing ();
		cancelRevive ();

		if (health > 0) {
			health -= damage;
			updateWoundState ();
			if (health <= 0) {
				soundCon.playPriorityOneShot(deathSound);
				gameOver ();
			} else {
				playHitSound ();
			}
		}
	}

	public void goToSleep() {
		increaseStamina(maxStamina * 0.75f);
	}

	public void increaseStamina(float exhaustion) {
		stamina = stamina + exhaustion;
		if (stamina >= maxStamina) {
			stamina = maxStamina;
		}
		updateStaminaBar ();
		updatePlayerSpeed ();
	}

	public void decreaseStamina(float exhaustion) {
		if (!gameCon.usesStamina ()) {
			return;
		}
		stamina = stamina - exhaustion;
		if (stamina < 0) {
			stamina = 0;
		}
		updateStaminaBar ();
		updatePlayerSpeed ();
	}

	void updateStaminaBar(){
		if (staminaBar == null) {
			return;
		}
		float amount = stamina / maxStamina;
		staminaBar.GetComponent<StaminaBar> ().updateStaminaBar(amount);
	}
	  
	void showStaminaBar(bool show) {
		if (staminaBar != null) {
			staminaBar.SetActive (show);
		}
	}

	void updatePlayerSpeed() {
		if (stamina > maxStamina * 0.75f) {
			currentSpeed = playerSpeed;
		} else if (stamina > maxStamina * 0.50f) {
			currentSpeed = playerSpeed * (float)0.90;
		} else if (stamina > maxStamina * 0.25f) {
			currentSpeed = playerSpeed * (float)0.80;
		} else {
			currentSpeed = playerSpeed * (float)0.70;
		}
	}

	void updateWoundState() {
		if (health == maxHealth) {
			woundState = 0;
		} else if (health > 5) {
			woundState = 1;
		} else if (health > 2) {
			woundState = 2;
		} else {
			woundState = 3;
		}

		int animLayer = woundState;
		float weight = 0.0f;

		for(int i = 0; i < anim.layerCount; i++) {
			if (i == animLayer) {
				weight = 1.0f;
			} else {
				weight = 0.0f;
			}

			anim.SetLayerWeight (i, weight);
		}
	}

	void gameOver() {
		isDead = true;
		transform.localScale = new Vector3 (1.2f, 1.2f, 1.0f);
		anim.SetTrigger ("Death");
		hidePlayerHands ();
		if (heldItem) {
			Weapon weapon = heldItem.GetComponent<Weapon> ();
			if (weapon != null) {
				weapon.cancelAttack ();
			}
			heldItem.GetComponent<Item> ().dropItem ();
		}

		if (Players.anyStanding ()) {
			goDown ();
			return;
		}

		gameCon.pauseTimer ();
		gameCon.gameOver ();
	}


	void checkUse() {
		if (useInput && verticalInput == 0) {
			if (!heldItem) {
				rigidBody.linearVelocity = new Vector2 (0, 0);
				anim.SetInteger("State", 0);
				punch();
			} else if (heldItem.GetComponent<Item> ().usable) {
				rigidBody.linearVelocity = new Vector2 (0, 0);
				stopWalking();
				anim.SetInteger("State", 0);
				heldItem.GetComponent<Item>().use ();
			}
		}
	}

	bool checkThrow() {
		if (heldItem) {
			if (verticalInput > 0 && useInput) {
				Item item = heldItem.GetComponent<Item> ();
				item.disableAnimator ();
				item.playThrowSound ();

				heldItem.transform.parent = null;
				item.frontHand.SetActive (false);
				item.backHand.SetActive (false);

				Rigidbody2D body = heldItem.GetComponent<Rigidbody2D>();

				heldItem.layer = 12;

				//Position item to be thrown and Set throw direction
				int tempThrowStrength;
				float tempThrowRotation;
				if (playerSprite.flipX) {
					item.throwDirection = -1;
				} else {
					item.throwDirection = 1;
				}
				tempThrowStrength = xThrowStrength * item.throwDirection;
				tempThrowRotation = item.throwRotation * item.throwDirection;

				if (item.initialThrowRotation != 0) {
					float initialRotation;
					if (playerSprite.flipX) {
						initialRotation = item.initialThrowRotation - 180;
					} else {
						initialRotation = item.initialThrowRotation;
					}
					Quaternion rotation = Quaternion.Euler(0, 0, initialRotation);
					heldItem.transform.rotation = rotation;
				} 
				if (item.initialThrowHeight != 0) {
					Vector3 position = new Vector3(heldItem.transform.position.x, heldItem.transform.position.y + item.initialThrowHeight, heldItem.transform.position.z);
					heldItem.transform.position = position;
				}
					
				alignHands ();
				showPlayerHands ();

				item.isHeld = false;
				item.isThrown = true;
				item.onThrow ();

				body.bodyType = RigidbodyType2D.Dynamic;
				body.AddForce (new Vector2 (tempThrowStrength, yThrowStrength));
				body.AddTorque (tempThrowRotation);

				heldItem = null;

				//Update UI box
				activeSlot.setEmpty();

				return true;
			}
		}
		return false;
	}

	void checkPickup() {
		if (interactInput && closestInteractive && closestInteractive.tag == "Item" && closestInteractive.GetComponent<Item> ().isAvailableTo (this)) {
			nearInteractives.Remove (closestInteractive);
			heldItem = closestInteractive;
			heldItem.transform.parent = heldItemParent.transform;
			Item itemController = heldItem.GetComponent<Item> ();

			//Update UI
			updateItemSlot(itemController.getDisplaySprite());
			List<string> statusEffects = itemController.getStatusEffects();

			if (itemController.description != "" || itemController.itemName != "") {
				gameCon.showDescription (itemController.itemName, itemController.description, statusEffects, itemController.tier);
			}
				
			itemController.pickupItem(this);
			hidePlayerHands ();

			//Set the items position and rotation
			positionHeldItem ();
		}
	}
		
	void checkCraft() {
		if (verticalInput < 0 && (interactInput || useInput)) {
			StartCoroutine ("craftItem");
		}
	}

	void checkSwapItem () {
		if (swapInput) {
			if (heldItem) {
				heldItem.GetComponent<Item> ().playSwappingSound ();
			}

			switchActiveItemSlot ();

			if (stashedItem && heldItem) {
				swapStashedEquipped ();
			} else if (stashedItem) {
				equipStashedItem ();
			} else if (heldItem) {
				stashEquippedItem ();
			}
		}
	}

	void swapStashedEquipped () {
		GameObject tempItem = heldItem;
		equipStashedItem ();
		stashedItem = tempItem;
		stashedItem.SetActive (false);
		stashedItem.GetComponent<Item>().onStash ();
	}

	void equipStashedItem() {
		stashedItem.SetActive (true);
		Item itemController = stashedItem.GetComponent<Item> ();
		heldItem = stashedItem;
		stashedItem = null;
		itemController.flipped = playerSprite.flipX;
		itemController.pickupItem(this);

		positionHeldItem ();

		hidePlayerHands ();
	}

	void stashEquippedItem() {
		stashedItem = heldItem;
		stashedItem.SetActive (false);
		stashedItem.GetComponent<Item>().onStash ();
		heldItem = null;

		alignHands ();
		showPlayerHands ();
	}

	void checkDrop() {
		if (dropInput) {
			heldItem.GetComponent<Item> ().dropItem ();

			emptyPlayerHands ();
		}
	}

	public void emptyPlayerHands() {
		alignHands ();
		showPlayerHands ();

		heldItem = null;

		//Update UI box
		activeSlot.setEmpty();
		gameCon.hideDescription ();
	}

	private void punch() {
		isBusy = true;

		handsAnim.SetBool ("Walking", false);
		handsAnim.SetTrigger("Punch");
	}

	public void endPunch() {
		frontHand.GetComponent<CircleCollider2D> ().enabled = false;
		isBusy = false;
	}

	void checkInteract() {
		if (interactInput && closestInteractive) {
			if (closestInteractive.name == "FirstAidStation") {
				FirstAidStation station = closestInteractive.GetComponent<FirstAidStation> ();

				if (!station.canUse(this)) {
					return;
				}

				rigidBody.linearVelocity = new Vector2 (0, 0);
				anim.SetInteger("State", 0);
				handsAnim.SetBool ("Walking", false);
				handsAnim.SetBool ("Ready", false);
				isBusy = true;
				isHealing = true;
				healingStation = station;
				station.interact (this);
			} else if (closestInteractive.name == "Bed") {
				Bed bed = closestInteractive.GetComponent<Bed> ();

				rigidBody.linearVelocity = new Vector2 (0, 0);
				anim.SetInteger("State", 0);
				handsAnim.SetBool ("Walking", false);
				handsAnim.SetBool ("Ready", false);
				isBusy = true;
				bed.interact (this);
			} else if (closestInteractive.name == "FrontDoor") {
				FrontDoor door = closestInteractive.GetComponent<FrontDoor> ();

				rigidBody.linearVelocity = new Vector2 (0, 0);
				anim.SetInteger("State", 0);
				handsAnim.SetBool ("Walking", false);
				handsAnim.SetBool ("Ready", false);
				isBusy = true;
				door.interact (this);
			} else if (closestInteractive.name == "Computer") {
				Computer computer = closestInteractive.GetComponent<Computer> ();

				rigidBody.linearVelocity = new Vector2 (0, 0);
				anim.SetInteger("State", 0);
				handsAnim.SetBool ("Walking", false);
				handsAnim.SetBool ("Ready", false);
				isBusy = true;
				computer.interact (this);
			}
		}
	}

	void checkTravel() {
		if (interactInput && closestInteractive && closestInteractive.tag == "Transition") {
			Transition transController = closestInteractive.GetComponent<Transition> ();
			if (transController.inUse) {
				return;
			}

			if (transController.isLocked) {
				transController.failOpen();
				return;
			}

			rigidBody.linearVelocity = new Vector2 (0f, 0f);
			anim.SetInteger("State", 0);
			handsAnim.SetBool ("Walking", false);
			handsAnim.SetBool ("Ready", false);
			isBusy = true;
			isInvulnerable = true;

			transController.playerTravel (this);
		}
	}

	public void hidePlayerHands() {
		frontHand.SetActive (false);
		backHand.SetActive (false);
	}

	public void showPlayerHands() {
		frontHand.SetActive (true);
		backHand.SetActive (true);
	}

	public void hidePlayer() {
		GetComponent<SpriteRenderer> ().enabled = false;
		if (heldItem == null) {
			hidePlayerHands();
		} else {
			heldItem.GetComponent<Item> ().hideItem();
		}
	}

	public void showPlayer() {
		GetComponent<SpriteRenderer> ().enabled = true;
		if (heldItem == null) {
			showPlayerHands();
		} else {
			heldItem.GetComponent<Item> ().showItem();
		}
	}

	public void positionHeldItem() {
		if (heldItem) {
			Item itemCon = heldItem.GetComponent<Item> ();
			float currentXOffset = itemCon.xOffset;
			float currentYOffset = itemCon.yOffset;
			float currentZRotation = itemCon.zRotation;

			if (playerSprite.flipX) {
				currentXOffset *= -1;
				currentZRotation *= -1;
			}

			heldItemParent.transform.localPosition = new Vector2 (currentXOffset, currentYOffset);
			heldItemParent.transform.localEulerAngles = new Vector3 (0, 0, currentZRotation);
			heldItem.transform.localPosition = Vector2.zero;
			heldItem.transform.localEulerAngles = Vector3.zero;
		}
	}	

	private void switchActiveItemSlot() {
		activeSlot.setActive (false);

		if (activeSlot == itemSlot1) {
			activeSlot = itemSlot2;
		} else {
			activeSlot = itemSlot1;
		}

		activeSlot.setActive (true);
	}

	private void updateItemSlot(Sprite sprite) {
		if (sprite) {
			activeSlot.setImage (sprite);
		} else {
			activeSlot.setEmpty ();
		}
	}

	public void takeHit(int damage) {
		if (isDead || graceTimer > 0.0f) {
			return;
		}
		takeDamage (damage);
		StartCoroutine ("damageFlash");
	}

	public void takeBileHit(int damage) {
		if (isDead || graceTimer > 0.0f) {
			return;
		}
		setSlowed (0.25f);
		if (bileImmunityTimer > 0.0f) {
			return;
		}

		dripPS.Play ();
		CancelInvoke ("stopDrip");
		Invoke ("stopDrip", 3.0f);
		
		playAcidHitSound();
			
		bileImmunityTimer = 0.6f;

		takeHit (damage);
	}

	public void takeFireHit() {
		if (burnImmunityTimer > 0.0f || isDead || graceTimer > 0.0f) {
			return;
		}

		burnImmunityTimer = 1.0f;
		takeDamage (1);
		StartCoroutine ("damageFlash");
	}

	public void setSlowed(float duration) {
		currentSpeed = playerSpeed * (1.0f - slowReduction);
		slowedTimer = duration;
	}

	public void endSlowed() {
		currentSpeed = playerSpeed;
		slowedTimer = 0.0f;
	}

	private void stopDrip() {
		if (dripPS.isPlaying) {
			dripPS.Stop ();
		}
	}

	public void heal(int healAmount) {
		health += healAmount;
		if (health > maxHealth) {
			health = maxHealth;
		}

		updateWoundState ();

		StartCoroutine ("healFlash");
	}

	private void cancelHealing() {
		if (isHealing) {
			isBusy = false;
			isHealing = false;

			healingStation.cancelUse ();
		}
	}

	private void cancelCrafting() {
		if (isCrafting) {
			StopCoroutine ("craftItem");
			releaseIngredient ();
			Destroy (beingCrafted);
			craftingCloud.SetActive (false);
			isCrafting = false;
			isBusy = false;
		}
	}

	//Let the other player use the item we were crafting with again
	private void releaseIngredient() {
		if (craftingWith != null && craftingWith.claimedBy == this) {
			craftingWith.claimedBy = null;
		}
		craftingWith = null;
	}

	public GameObject getClosestInteractive() {
		return closestInteractive;
	}

	public Area getCurrentArea() {
		return currentArea;
	}

	public int getHealthMissing() {
		return maxHealth - health;
	}

	public void setCurrentArea(Area area) {
		currentArea = area;
	}

	private void playHitSound() {
		soundCon.playPriorityOneShot (hitSounds [Random.Range (0, hitSounds.Length - 1)]);
	}

	private void playAcidHitSound() {
		soundCon.playPriorityOneShot (acidHitSound);
	}

	public void enableCinematicControl(bool flag) {
		cinematicControl = flag;

		if (flag == true) {
			itemSlot1.gameObject.SetActive(false);
			itemSlot2.gameObject.SetActive(false);
			showStaminaBar (false);
		} else {
			itemSlot1.gameObject.SetActive(true);
			itemSlot2.gameObject.SetActive(true);
			showStaminaBar (gameCon.usesStamina ());
		}
	}

	public void updateVolume(float volume) {
		//GameController may set this before our Start has run
		GetComponent<AudioSource> ().volume = volume;
	}

	IEnumerator damageFlash() {
		//Turn red over time
		for (float f = 1f; f >= 0; f -= 0.2f) {
			Color c = playerSprite.material.color;
			c.g = f;
			c.b = f;
			playerSprite.material.color = c;

			yield return null;
		}

		//Turn back to original color
		for (float f = 0f; f <= 1; f += 0.2f) {
			Color c = playerSprite.material.color;
			c.g = f;
			c.b = f;
			playerSprite.material.color = c;

			yield return null;
		}
	}

	IEnumerator healFlash() {
		//Turn red over time
		for (float f = 1f; f >= 0; f -= 0.2f) {
			Color c = playerSprite.material.color;
			c.r = f;
			c.b = f;
			playerSprite.material.color = c;

			yield return null;
		}

		//Turn back to original color
		for (float f = 0f; f <= 1; f += 0.2f) {
			Color c = playerSprite.material.color;
			c.r = f;
			c.b = f;
			playerSprite.material.color = c;

			yield return null;
		}
	}

	IEnumerator craftItem() {
		rigidBody.linearVelocity = Vector2.zero;
		if (anim.GetInteger ("State") == 1) {
			anim.SetInteger ("State", 0);
		}
		GameObject closest = nearInteractives [0];
		foreach (GameObject item in nearInteractives) {
			float dist = Vector3.Distance (transform.position, item.transform.position);
			float closestDist = Vector3.Distance (transform.position, closest.transform.position);
			if (dist < closestDist) {
				closest = item;
			}
		}

		//Try to combine the items
		Item closestItem = closest.GetComponent<Item> ();
		Item equippedItem = heldItem.GetComponent<Item> ();
		if (closestItem == null || !closestItem.isAvailableTo (this)) {
			//Nearest thing is a door or the like, or the other player is using it
			yield break;
		}

		//Check if the player has enough stamina
		int staminaCost = RecipeBook.getCraftingCost(closestItem.type, equippedItem.type, gameCon.getPhase());
		if ((int)stamina < staminaCost) {
			yield break;
		}

		Result craftingResult = RecipeBook.tryCraft (closestItem.type, equippedItem.type);
		EnhancedAudioClip overrideSound = null;
		if (craftingResult != null) {
			beingCrafted = craftingResult.product;

			//Check for crafting sound overrides
			if (equippedItem.craftOverrideSound) {
				overrideSound = equippedItem.craftOverrideSound;
			} else if (closestItem.craftOverrideSound) {
				overrideSound = closestItem.craftOverrideSound;
			}
		} else {
			beingCrafted = null;
		}

		//If crafting is successful
		if (beingCrafted) {
			Item prodItem = beingCrafted.GetComponent<Item> ();

			//Record the combination for the recipe book
			if (RecipeBook.markDiscovered (closestItem.type, equippedItem.type)) {
				RecipeBookUI.notifyDiscovered (prodItem);
			}

			isBusy = true;
			isCrafting = true;
			craftingWith = closestItem;
			closestItem.claimedBy = this;

			prodItem.playCraftingSound (overrideSound);
			beingCrafted.transform.position = new Vector2 (0.0f, -50.0f);
			craftingCloud.SetActive (true);

			yield return new WaitForSeconds(0.6f);

			releaseIngredient ();

			//Save any ingredients that shouldn't be consumed, destroy the rest
			if (closest.GetComponent<Item> ().type == craftingResult.byProduct) {
				Destroy (heldItem);
			} else if (heldItem.GetComponent<Item> ().type == craftingResult.byProduct) {
				//Place helditem at the players feet
				heldItem.GetComponent<Item> ().dropItem ();
				
				nearInteractives.Remove (closest);
				Destroy (closest);
			} else {
				nearInteractives.Remove (closest);
				Destroy (closest);
				Destroy (heldItem);
			}
				
			//create new item and place in hands
			heldItem = beingCrafted;
			Item itemCon = heldItem.GetComponent<Item> ();
			itemCon.pickupItem (this);
			heldItem.transform.parent = heldItemParent.transform;

			//Set the items position and rotation
			positionHeldItem ();
			craftingCloud.SetActive (false);
			isCrafting = false;
			isBusy = false;
			beingCrafted = null;
			gameCon.countItemCraft ();

			//Make the item "shoddy" if crafted during the siege phase (not in endless, which is always a siege)
			if (gameCon.getPhase() == "siege" && gameCon.getGameMode () != "endless") {
				itemCon.makeShoddy();
			}

			itemCon.onCraft();

			//Update UI box
			updateItemSlot(itemCon.getDisplaySprite());
			if (itemCon.description != "" || itemCon.itemName != "") {
				//Create status effects list if a Weapon, pass to showDescription
				List<string> statusEffects = itemCon.getStatusEffects();

				gameCon.showDescription (itemCon.itemName, itemCon.description, statusEffects, itemCon.tier);
			}

			//Deduct stamina costs from player
			decreaseStamina(staminaCost);

			//Play fanfare for high-tier items
			gameCon.startCraftingFanfare (itemCon);
		}
	}
}
