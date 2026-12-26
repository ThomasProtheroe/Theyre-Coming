using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

public class GameController : MonoBehaviour {

	public GameObject pauseMenu;
	public GameObject blackFade;
	[SerializeField]
	private GameObject mainCamera;
	[SerializeField]
	private Text gameOverText;
	[SerializeField]
	private Text timerText;
	[SerializeField]
	private Text skipText;
	[SerializeField]
	private DialogPanel dialogPanel;
	[SerializeField]
	private DescriptionPanel descriptionPanel;
	[SerializeField]
	private GameObject inventoryPanel;
	[SerializeField]
	private GameObject firstTutorialPanel;
	[SerializeField]
	private GameObject craftingTwinkle;
	[SerializeField]
	private Sprite[] dialogSprites;
	[SerializeField]
	private EnhancedAudioClip[] cinematicSounds;
	public KeySpawn[] keySpawns;

	[SerializeField]
	private MysteryButton mysteryButton;

	[Header("General Settings")]
	public int prepTime;                 // endless mode's opening prep countdown (seconds)
	[SerializeField]
	private int storyPrepTime = 30;      // standard game: countdown after the intro, before night 1
	[SerializeField]
	private float endlessWaveBreak = 30f; // endless: seconds from clearing a wave to the next wave's first enemies
	private int currentPrepTime;
	private float doorPoundingTime;
	private bool doorPoundingPlayed;
	// Front door battering: the sound (cinematicSounds[1], 32s) starts this long before prep ends,
	// and the door shakes this many seconds before the end, in time with the hits in that sound.
	private const float DoorPoundingLeadTime = 30f;
	private static readonly float[] DoorShakeLeadTimes = { 18.67f, 17.08f, 15.75f, 14.31f, 12.65f, 9.85f, 7.62f, 6.20f, 3.85f };
	// Tutorial: the prep countdown holds until its last step ("Now you're armed..."), or until the
	// player has crafted twice (in case they made something other than the spear)
	private const int TutorialFinalStep = 4;
	// Standard game: the victory screen stays off until the story ending exists. Killing Gramps on the
	// boss night then just leads into downtime and the next night, like any other night.
	private const bool StoryVictoryEnabled = false;
	// Standard game: story dialog for the current night's siege, timed from its wave (see scheduleNightCues)
	private List<Cinematic> nightCues = new List<Cinematic> ();
	private DawnSky dawnSky;

	[Header("Audio Control")]
	public MusicController musicPlayer;
	public SoundController soundCon;

	public EnhancedAudioClip[] prowlingSounds;
	public EnhancedAudioClip[] walkSounds;
	private EnhancedAudioClip[][] zombieAttackSoundMaster;
	public EnhancedAudioClip[] zombieAttackSounds1;
	public EnhancedAudioClip[] zombieAttackSounds2;
	public EnhancedAudioClip[] zombieAttackSounds3;
	public EnhancedAudioClip[] zombieAttackSounds4;
	public EnhancedAudioClip[] zombieAttackSounds5;

	public EnhancedAudioClip[] runnerProwlingSounds;
	public EnhancedAudioClip[] runnerWalkSounds;
	private EnhancedAudioClip[][] runnerAttackSoundMaster;
	public EnhancedAudioClip[] runnerAttackSounds1;
	public EnhancedAudioClip[] runnerAttackSounds2;

	public EnhancedAudioClip[] spitterProwlingSounds;
	private EnhancedAudioClip[][] spitterAttackSoundMaster;
	public EnhancedAudioClip[] spitterAttackSounds1;

	//Audio multipliers
	public float masterVolume;
	public float musicVolume;
	public float effectsVolume;

	[Header("Enemies")]
	public Enemy zombie;
	public Enemy runner;
	public Enemy spitter;
	public BossGramps boss;
	public List<EnemySpawn> spawnZones = new List<EnemySpawn> ();
	[HideInInspector]
	public Dictionary<string, List<EnemyCorpse>> corpseDict = new Dictionary<string, List<EnemyCorpse>> ();
	private List<Enemy> enemies;

	private Dictionary<string, Dictionary<string, string>> pathfindingMap;

	private SpawnInstance nextSpawn;
	private Cinematic nextCinematic;

	//Stat tracking
	[HideInInspector]
	public int[] killTotals;
	private int itemsCrafted;
	private List<String> craftedTier1;

	private int tutorialPlay;
	private int tutorialStep;
	private bool isGameOver;
	private bool resultsReady;
	[HideInInspector]
	public bool isPaused;
	private bool timerRunning;
	private bool bossKilled;
	private bool noMoreEnemySpawns;
	private float timer;
	private string phase;
	private string currentCinematic;
	private string gameMode;
	[SerializeField]
	private int maxCorpseCount;
	[SerializeField]
	private int corpseCount;
	private Queue<float> doorShakeMap;

	void Awake() {
		tutorialPlay = PlayerPrefs.GetInt ("tutorialPlay");
		if (tutorialPlay == 1) {
			tutorialStep = 1;
			PlayerPrefs.SetInt("tutorialPlay", 0);
		}

		//Standard game: strip the house down to the items marked keepInStory (runs before any item's Start)
		if (getGameMode () == "story") {
			removeUnkeptItems ();
		}

		//Local co-op is endless only for now
		if (getGameMode () == "endless" && Scenes.getParam ("players") == "2") {
			CoopController.setUp (this, mainCamera, inventoryPanel, (RectTransform)descriptionPanel.transform.parent);
		}
	}

	// Removes every item placed in the scene that isn't marked keepInStory, except ones the game
	// depends on: tutorial items, the garage key and the items that can hide it, anything the player
	// holds, and anything that contains a kept item (destroying it would destroy that item too).
	private void removeUnkeptItems() {
		Item[] items = UnityEngine.Object.FindObjectsByType<Item> (FindObjectsInactive.Include, FindObjectsSortMode.None);
		HashSet<Item> keep = new HashSet<Item> ();
		foreach (Item item in items) {
			if (item.keepInStory || item.tutorialPanel != null || item.GetComponentInParent<PlayerController> (true) != null) {
				keep.Add (item);
			}
		}
		foreach (KeySpawn spawn in UnityEngine.Object.FindObjectsByType<KeySpawn> (FindObjectsInactive.Include, FindObjectsSortMode.None)) {
			Item host = spawn.GetComponentInParent<Item> (true);
			if (host != null) keep.Add (host);
			if (spawn.garageKey != null) {
				Item key = spawn.garageKey.GetComponent<Item> ();
				if (key != null) keep.Add (key);
			}
		}

		int removed = 0;
		foreach (Item item in items) {
			if (item == null || keep.Contains (item) || !item.gameObject.scene.IsValid ()) {
				continue;
			}
			bool holdsKeptItem = false;
			foreach (Item child in item.GetComponentsInChildren<Item> (true)) {
				if (child != item && keep.Contains (child)) {
					holdsKeptItem = true;
					break;
				}
			}
			if (holdsKeptItem) {
				continue;
			}
			item.gameObject.SetActive (false);   //inactive right away, so its Start never runs
			Destroy (item.gameObject);
			removed++;
		}
		Debug.Log ("Story mode: removed " + removed + " of " + items.Length + " placed items (keepInStory)");
	}

	public string getGameMode() {
		if (string.IsNullOrEmpty (gameMode)) {
			gameMode = Scenes.getParam ("gameMode");
			if (gameMode != "story" && gameMode != "endless") {
				gameMode = "dev";
			}
		}
		return gameMode;
	}

	// No stamina in endless: crafting and first aid are free and the stamina bar is hidden
	public bool usesStamina() {
		return getGameMode () != "endless";
	}

	// Use this for initialization
	void Start () {
		getGameMode ();

                            
		SpawnMap.setMode(gameMode);
		if (gameMode == "story") {
			SpawnMap.startStoryMode ();
			CinematicMap.rebuildMap ();
		} else if (gameMode == "endless") {
			SpawnMap.startEndlessMode (CoopController.isCoop);
		}

		enemies = new List<Enemy> ();
		nextCinematic = CinematicMap.getNextCinematic ();

		zombieAttackSoundMaster = new EnhancedAudioClip[5][];
		zombieAttackSoundMaster [0] = zombieAttackSounds1;
		zombieAttackSoundMaster [1] = zombieAttackSounds2;
		zombieAttackSoundMaster [2] = zombieAttackSounds3;
		zombieAttackSoundMaster [3] = zombieAttackSounds4;
		zombieAttackSoundMaster [4] = zombieAttackSounds5;

		runnerAttackSoundMaster = new EnhancedAudioClip[2][];
		runnerAttackSoundMaster [0] = runnerAttackSounds1;
		runnerAttackSoundMaster [1] = runnerAttackSounds2;

		spitterAttackSoundMaster = new EnhancedAudioClip[2][];
		spitterAttackSoundMaster [0] = spitterAttackSounds1;

		doorShakeMap = new Queue<float>();

		buildPathingMap ();

		//Load settings
		updateVolume();

		//Load external data files
		RecipeBook.loadRecipes (System.IO.Path.Combine(Application.streamingAssetsPath, "RecipeMaster.csv"));
		DialogList.loadDialogs (System.IO.Path.Combine(Application.streamingAssetsPath, "DialogMaster.csv"));

		spawnGarageKey ();

		//In-game recipe book, opened from the pause menu (built at runtime)
		gameObject.AddComponent<RecipeBookUI> ();
		//Front door scavenging menu (standard game, downtime)
		gameObject.AddComponent<ScavengeUI> ();
		//Dawn sky that fades in when a night is survived (standard game)
		dawnSky = gameObject.AddComponent<DawnSky> ();

		timer = 0.0f;
		timerRunning = true;
		Time.timeScale = 1.0f;

		killTotals = new int[6];
		craftedTier1 = new List<string> ();

		//Set up the scene based on the game mode
		if (gameMode != "dev") {
			//Hide the cursor in non-dev modes (leave in dev mode for debugging)
			Cursor.lockState = CursorLockMode.Locked;
		}

		if (gameMode != "dev") {
			startIntro ();
		} else {
			if (tutorialPlay == 1) {
				firstTutorialPanel.GetComponent<TutorialPanel> ().showTutorialPanel();
			}
		}

		if (gameMode == "dev") {
			changePhase("siege");
		}

		if (gameMode != "story" || StoryVictoryEnabled) {
			StartCoroutine ("CheckVictory");
		}
	}
	
	// Update is called once per frame
	void Update () {
		if (isGameOver && resultsReady) {
			checkGameOverSkip();
		}

		if (timerRunning && !(phase == "prep" && tutorialHoldsPrep ())) {
			timer += Time.deltaTime;
		}

		if (phase == "prep") {
			TimeSpan timeSpan = TimeSpan.FromSeconds ((currentPrepTime - Mathf.Floor (timer)));
			timerText.text = string.Format ("{0:D2}:{1:d2}", timeSpan.Minutes, timeSpan.Seconds);

			//Zombies start battering the front door near the end of the countdown
			if (!doorPoundingPlayed && timer >= doorPoundingTime) {
				doorPoundingPlayed = true;
				if (cinematicSounds != null && cinematicSounds.Length > 1) {
					soundCon.playEnvironmentalSound (cinematicSounds[1], false);
				}
			}

			//Shake the front door in time with the pounding noises
			if (doorShakeMap.Count > 0 && doorShakeMap.Peek() < timer) {
				doorShakeMap.Dequeue ();
				GameObject.FindGameObjectWithTag("FrontDoor").GetComponent<FrontDoor> ().shakeDoor();
			}

			if (Mathf.Floor (timer) >= currentPrepTime) {
				timerText.enabled = false;
				if (gameMode == "story") {
					showNightTitle (SpawnMap.getNight ());
				}
				changePhase ("siege");
			}
		} else if (phase == "siege") {
			if ((gameMode == "story" || gameMode == "endless") && !noMoreEnemySpawns) {
				checkForEnemySpawns ();
			}
			if (gameMode == "story") {
				checkNightCues ();
			}
		} else if (phase == "downtime") {

		}

		if (gameMode == "story") {
			checkForCinematics ();
		}
		

		//Skip cinematics when button is pressed
		if (currentCinematic != null && PlayerControls.anyInteract ()) {
			switch (currentCinematic) {
			case "playIntro":
				StopCoroutine ("playIntro");
				StopCoroutine ("introFade");
				hideDialog ();
				stopIntro ();
				break;
			}
		}

		//Pause Menu (if the recipe book is open, Escape just returns from it to the pause menu)
		if (Input.GetKeyDown ("escape") && !RecipeBookUI.isOpenOrJustClosed () && !ScavengeUI.isOpenOrJustClosed ()) {
			if (isPaused) {
				unpauseGame ();
			} else {
				pauseGame ();
			}
		}

		//Dev mode specific functionality
		if (gameMode == "dev") {
			if (Input.GetKeyDown ("t")) {
				spawnEnemyRand (Constants.ENEMY_TYPE_NORMAL);
			} else if (Input.GetKeyDown ("p")) {
				spawnEnemyRand (Constants.ENEMY_TYPE_RUNNER);
			} else if (Input.GetKeyDown ("l")) {
				spawnEnemyRand (Constants.ENEMY_TYPE_SPITTER);
			} else if (Input.GetKeyDown ("u")) {
				//Unlock all doors in dev mode
				GameObject[] transitions = GameObject.FindGameObjectsWithTag("Transition");
				foreach (GameObject temp in transitions) {
					Transition transition = temp.GetComponent<Transition> ();
					if (transition.isLocked) {
						transition.isLocked = false;
					}
				}
			} else if (Input.GetKeyDown ("y")) {
				spawnBoss (spawnZones[0]);
			} else if (Input.GetKeyDown ("i")) {
				MysteryButton newMysteryButton = Instantiate (mysteryButton, Players.First.transform.position, Quaternion.identity);
				newMysteryButton.drop ();
			}
		}
	}

	public void pauseGame() {
		pauseMenu.SetActive (true);
		Time.timeScale = 0.0f;
		isPaused = true;
		Cursor.lockState = CursorLockMode.None;

		soundCon.pauseAll ();
	}

	public void unpauseGame() {
		pauseMenu.SetActive (false);
		Time.timeScale = 1.0f;
		isPaused = false;
		Cursor.lockState = CursorLockMode.Locked;

		soundCon.playAll ();
	}

	void changePhase(string newPhase) {
		Debug.Log("Change phase: " + newPhase);
		phase = newPhase;
		musicPlayer.changeMusic (phase);
		timer = 0.0f;

		if (newPhase == "prep") {
			currentPrepTime = gameMode == "story" ? storyPrepTime : prepTime;
			doorPoundingTime = Mathf.Max (0f, currentPrepTime - DoorPoundingLeadTime);
			doorPoundingPlayed = false;
			doorShakeMap = new Queue<float> ();
			foreach (float lead in DoorShakeLeadTimes) {
				if (currentPrepTime - lead >= 0f) {
					doorShakeMap.Enqueue (currentPrepTime - lead);
				}
			}
			timerText.enabled = true;
		} else if (newPhase == "downtime") {

		} else if (newPhase == "siege") {
			SpawnMap.buildWave(timer);
			if (gameMode == "story") {
				scheduleNightCues (SpawnMap.getNight () - 1);   // buildWave has already advanced the night
			}
			noMoreEnemySpawns = false;
			nextSpawn = SpawnMap.getNextSpawn ();
			//Change front door to broken version
			GameObject.FindGameObjectWithTag("FrontDoor").GetComponent<FrontDoor> ().setSiegeMode();

			StartCoroutine ("CheckNightEnd");
		}
	}

	public void startNewNight() {
		changePhase("siege");
	}

	private void checkForEnemySpawns() {
		if (timer >= nextSpawn.spawnTime) {
			if (nextSpawn.enemyType != Constants.ENEMY_TYPE_BOSS) {
				for (int i = 0; i < nextSpawn.spawnCount; i++) {
					spawnEnemyRand (nextSpawn.enemyType);
				}
				nextSpawn = SpawnMap.getNextSpawn ();
			} else {
				spawnBoss (spawnZones[0]);
				nextSpawn = SpawnMap.getNextSpawn ();
			}
			if (nextSpawn == null) {
				noMoreEnemySpawns = true;
			}
		}
	}

	private void checkForCinematics() {
		if (nextCinematic != null && phase == nextCinematic.phase && timer >= nextCinematic.playTime) {
			if (nextCinematic.dialog != null) {
				if (nextCinematic.dialog.Length == 1) {
					showDialog (nextCinematic.dialog[0]);
				} else if (nextCinematic.dialog.Length > 1) {
					StartCoroutine ("playConversation", nextCinematic.dialog);
				}
			}
			if (nextCinematic.clipIndex != -1) {
				soundCon.playEnvironmentalSound (cinematicSounds[nextCinematic.clipIndex], false);
			}

			nextCinematic = CinematicMap.getNextCinematic ();
		}
	}

	private void checkGameOverSkip() {
		if (Input.anyKeyDown) {
			SceneManager.LoadScene("ResultsScreen");
		}
	}

	void spawnEnemyRand(int enemyType=Constants.ENEMY_TYPE_NORMAL) {
		//Wrapper for co-routine
		StartCoroutine ("SpawnEnemyRand", enemyType);
	}

	void spawnEnemy(EnemySpawn spawnZone, int enemyType) {
		float spawnLocX = spawnZone.transform.position.x;
		spawnLocX += UnityEngine.Random.Range (spawnZone.maxOffset * -1, spawnZone.maxOffset + 1);

		//Create and position the enemy
		Enemy newEnemy;
		if (enemyType == Constants.ENEMY_TYPE_RUNNER) {
			newEnemy = Instantiate (runner, new Vector3(spawnLocX, runner.transform.position.y, 0), Quaternion.identity);

			//Select a random walk, prowl and attack sound and assign them to the new enemy
			int vocalType = UnityEngine.Random.Range(0,4);
			newEnemy.setWalkSound(runnerWalkSounds[UnityEngine.Random.Range(0,4)]);
			newEnemy.setProwlSound(runnerProwlingSounds[vocalType]);
			//We have shared attack sounds between certain vocal types
			if (vocalType == 0 || vocalType == 1) {
				newEnemy.addAttackSound (runnerAttackSoundMaster [0]);
			} else {
				newEnemy.addAttackSound (runnerAttackSoundMaster [1]);
			}
		} else if (enemyType == Constants.ENEMY_TYPE_SPITTER) {
			newEnemy = Instantiate (spitter, new Vector3(spawnLocX, spitter.transform.position.y, 0), Quaternion.identity);

			//Select a random walk, prowl and attack sound and assign them to the new enemy
			newEnemy.setWalkSound(walkSounds[UnityEngine.Random.Range(0,4)]);
			newEnemy.setProwlSound(spitterProwlingSounds[UnityEngine.Random.Range(0,3)]);
			newEnemy.addAttackSound (spitterAttackSoundMaster [0]);
		} else {
			newEnemy = Instantiate (zombie, new Vector3(spawnLocX, zombie.transform.position.y, 0), Quaternion.identity);

			//Select a random walk, prowl and attack sound and assign them to the new enemy
			int vocalType = UnityEngine.Random.Range(0,5);
			newEnemy.setProwlSound(prowlingSounds[vocalType]);
			newEnemy.addAttackSound (zombieAttackSoundMaster[vocalType]);
			newEnemy.setWalkSound(walkSounds[UnityEngine.Random.Range(0,5)]);
		}

		if (gameMode == "endless") {
			newEnemy.enableItemDrops(10);
		}

		enemies.Add (newEnemy);
		//Invulnerable while they are spawning in
		newEnemy.isInvulnerable = true;

		Area spawnArea = spawnZone.GetComponentInParent<Area>();
		newEnemy.setCurrentArea (spawnArea);

		//Fade the enemy sprite in from black
		StartCoroutine("spawnFade", newEnemy);
	}

	void spawnBoss(EnemySpawn spawnZone) {
		float spawnLocX = spawnZone.transform.position.x;
		spawnLocX += UnityEngine.Random.Range (spawnZone.maxOffset * -1, spawnZone.maxOffset + 1);

		//Create and position the boss
		BossGramps newBoss = Instantiate (boss, new Vector3(spawnLocX, zombie.transform.position.y, 0), Quaternion.identity);
		enemies.Add (newBoss);
		//Invulnerable while they are spawning in
		newBoss.isInvulnerable = true;

		Area spawnArea = spawnZone.GetComponentInParent<Area>();
		newBoss.setCurrentArea (spawnArea);

		//Set unique boss sounds
		int vocalType = UnityEngine.Random.Range(0,5);
		newBoss.setProwlSound(prowlingSounds[vocalType]);
		newBoss.addAttackSound (zombieAttackSoundMaster[vocalType]);
		newBoss.setWalkSound(walkSounds[UnityEngine.Random.Range(0,5)]);

		//Fade the enemy sprite in from black
		StartCoroutine("spawnFade", newBoss);

		//TODO Play boss arrival dialog

	}

	public void removeEnemy(Enemy enemy) {
		if (enemy is BossGramps) {
			bossKilled = true;
		}
		enemies.Remove (enemy);
	}

	public void addEnemyCorpse(EnemyCorpse corpse, string areaName) {
		List<EnemyCorpse> corpseList;
		if (corpseDict.ContainsKey (areaName)) {
			corpseList = corpseDict [areaName];
		} else {
			corpseList = new List<EnemyCorpse> ();
		}

		corpseList.Add (corpse);
		corpseDict[areaName] = corpseList;
		corpseCount++;
	}

   
        public void clearCorpses() {
		while (corpseCount > maxCorpseCount) {
			//Pick a random area, excluding any a player is in so they don't see the despawns
			List<string> keyList = new List<string> (corpseDict.Keys);
			foreach (PlayerController p in Players.All) {
				keyList.Remove(p.currentArea.name);
			}
			if (keyList.Count == 0) {
				return;
			}
			string areaName = keyList [UnityEngine.Random.Range (0, keyList.Count)];
			List<EnemyCorpse> corpseList = corpseDict [areaName];
			GameObject targetCorpse = corpseList [0].gameObject;
			corpseList.RemoveAt(0);
			Destroy(targetCorpse);
			corpseCount--;

			if (corpseList.Count == 0) {
				corpseDict.Remove (areaName);
			}
		}
	}

	private void spawnGarageKey() {
		//Pick a random spawn location for the garage key
		keySpawns [UnityEngine.Random.Range (0, keySpawns.Length)].spawnKey();
	}

	private void buildPathingMap() {
		pathfindingMap = new Dictionary<string, Dictionary<string, string>>();
		Dictionary<string, string> livingroomMap = new Dictionary<string, string> ();
		livingroomMap.Add ("Bathroom", "TrLivingroomBathroom");
		livingroomMap.Add ("Hallway", "TrLivingroomHallway");
		livingroomMap.Add ("Kitchen", "TrLivingroomKitchen");
		livingroomMap.Add ("Bedroom", "TrLivingroomHallway");
		livingroomMap.Add ("Yard", "TrLivingroomKitchen");
		livingroomMap.Add ("Garage", "TrLivingroomKitchen");
		pathfindingMap.Add ("Livingroom", livingroomMap);

		Dictionary<string, string> bathroomMap = new Dictionary<string, string> ();
		bathroomMap.Add ("Livingroom", "TrBathroomLivingroom");
		bathroomMap.Add ("Hallway", "TrBathroomLivingroom");
		bathroomMap.Add ("Kitchen", "TrBathroomLivingroom");
		bathroomMap.Add ("Bedroom", "TrBathroomLivingroom");
		bathroomMap.Add ("Yard", "TrBathroomLivingroom");
		bathroomMap.Add ("Garage", "TrBathroomLivingroom");
		pathfindingMap.Add ("Bathroom", bathroomMap);

		Dictionary<string, string> hallwayMap = new Dictionary<string, string> ();
		hallwayMap.Add ("Livingroom", "TrHallwayLivingroom");
		hallwayMap.Add ("Bathroom", "TrHallwayLivingroom");
		hallwayMap.Add ("Kitchen", "TrHallwayKitchen");
		hallwayMap.Add ("Bedroom", "TrHallwayBedroom");
		hallwayMap.Add ("Yard", "TrHallwayKitchen");
		hallwayMap.Add ("Garage", "TrHallwayKitchen");
		pathfindingMap.Add ("Hallway", hallwayMap);

		Dictionary<string, string> bedroomMap = new Dictionary<string, string> ();
		bedroomMap.Add ("Livingroom", "TrBedroomHallway");
		bedroomMap.Add ("Bathroom", "TrBedroomHallway");
		bedroomMap.Add ("Kitchen", "TrBedroomHallway");
		bedroomMap.Add ("Hallway", "TrBedroomHallway");
		bedroomMap.Add ("Yard", "TrBedroomHallway");
		bedroomMap.Add ("Garage", "TrBedroomHallway");
		pathfindingMap.Add ("Bedroom", bedroomMap);

		Dictionary<string, string> kitchenMap = new Dictionary<string, string> ();
		kitchenMap.Add ("Livingroom", "TrKitchenLivingroom");
		kitchenMap.Add ("Bathroom", "TrKitchenLivingroom");
		kitchenMap.Add ("Bedroom", "TrKitchenHallway");
		kitchenMap.Add ("Hallway", "TrKitchenHallway");
		kitchenMap.Add ("Yard", "TrKitchenYard");
		kitchenMap.Add ("Garage","TrKitchenYard");
		pathfindingMap.Add ("Kitchen", kitchenMap);

		Dictionary<string, string> yardMap = new Dictionary<string, string> ();
		yardMap.Add ("Livingroom", "TrYardKitchen");
		yardMap.Add ("Bathroom", "TrYardKitchen");
		yardMap.Add ("Bedroom","TrYardKitchen");
		yardMap.Add ("Hallway", "TrYardKitchen");
		yardMap.Add ("Kitchen", "TrYardKitchen");
		yardMap.Add ("Garage","TrYardGarage");
		pathfindingMap.Add ("Yard", yardMap);

		Dictionary<string, string> garageMap = new Dictionary<string, string> ();
		garageMap.Add ("Livingroom", "TrGarageYard");
		garageMap.Add ("Bathroom", "TrGarageYard");
		garageMap.Add ("Bedroom","TrGarageYard");
		garageMap.Add ("Hallway", "TrGarageYard");
		garageMap.Add ("Yard", "TrGarageYard");
		garageMap.Add ("Kitchen","TrGarageYard");
		pathfindingMap.Add ("Garage", garageMap);
	}

	//The closest player still standing, for an enemy in the given area: fewest doors away first, then
	//distance. Sticks with the current target when it's a near tie, so enemies don't dither in between.
	public PlayerController findClosestPlayer(Area from, Vector3 position, PlayerController current) {
		const float doorPenalty = 1000f, tie = 0.3f;
		PlayerController best = null;
		float bestDistance = float.MaxValue;
		float currentDistance = float.MaxValue;
		foreach (PlayerController p in Players.All) {
			if (p.isDead) {
				continue;
			}
			float distance = countDoors (from, p.currentArea) * doorPenalty + Mathf.Abs (p.transform.position.x - position.x);
			if (p == current) {
				currentDistance = distance;
			}
			if (distance < bestDistance) {
				best = p;
				bestDistance = distance;
			}
		}
		if (best == null) {
			return current != null ? current : Players.First;
		}
		return currentDistance - bestDistance < tie ? current : best;
	}

	//Doors on the way from one area to another (a large number if there's no way through)
	private int countDoors(Area from, Area to) {
		int doors = 0;
		while (from != to) {
			Transition next = findRoute (from, to);
			if (next == null || ++doors > 10) {
				return 99;
			}
			from = next.sibling.transform.parent.GetComponent<Area> ();
		}
		return doors;
	}

	//The door to take from one area to get to another, null if there's no way
	public Transition findRoute(Area startingArea, Area targetArea) {
		//Before we go mapping out a route, check if it is an adjacent area (saves a lot of time if so)
		foreach (Transition transition in startingArea.transitions) {
			if (targetArea == transition.sibling.transform.parent.GetComponent<Area> ()) {
				//Hooray!
				return transition;
			}
		}

		//Dammit. Ok, let's go find the best route to get to them using our hackish spawn map
		Dictionary<string, string> routes;
		string transitionName;
		if (!pathfindingMap.TryGetValue (startingArea.name, out routes) || !routes.TryGetValue (targetArea.name, out transitionName)) {
			return null;
		}
		Transition target = null;
		foreach(Transition transition in startingArea.transitions) {
			if (transition.name == transitionName) {
				target = transition;
			}
		}

		return target;
	}

	public void shakeCamera(float duration, float intensity) {
		foreach (PlayerController p in Players.All) {
			p.view.GetComponent<CameraShake> ().startShaking(duration, intensity);
		}
	}

	public void showDialog(Dialog dialog) {
		if (descriptionPanel.gameObject.activeSelf) {
			hideDescription ();
		}
		//Use Fiona's sprite if none is provided
		if (dialog.character == "boss") {
			dialog.sprites = new Sprite[] { dialogSprites [2], dialogSprites [3] };
		} else {
			dialog.sprites = new Sprite[] { dialogSprites [0], dialogSprites [1] };
		}

		dialogPanel.showDialog (dialog);
	}

	public void hideDialog() {
		dialogPanel.hideDialog ();
	}

	public void showDescription(string itemName, string description, List<string> statusEffects, int tier=-1) {
		if (dialogPanel.gameObject.activeSelf) {
			return;
		}
		string[] text = new string[2];
		text [0] = itemName;
		text [1] = description;
		descriptionPanel.showDescription (text);

		if (tier == -1) {
			descriptionPanel.hideTierImage();
		} else {
			descriptionPanel.showTierImage (tier);
		}

		descriptionPanel.updateStatusIcons (statusEffects);
	}

	public void hideDescription() {
		descriptionPanel.hideDescription ();
	}

	private void createTwinkle(Item item) {
		Vector3 position = RandomPointInBounds (item.hitCollider.bounds);
		GameObject twinkle = Instantiate (craftingTwinkle, position, Quaternion.identity);
		twinkle.GetComponent<DestroyAfterTime> ().StartCoroutine ("destroyAfterTime", 1.0f);
	}

	public static Vector3 RandomPointInBounds(Bounds bounds) {
		return new Vector3(
			UnityEngine.Random.Range(bounds.min.x, bounds.max.x),
			UnityEngine.Random.Range(bounds.min.y, bounds.max.y),
			UnityEngine.Random.Range(bounds.min.z, bounds.max.z)
		);
	}

	private void setCinematicControl(bool flag) {
		foreach (PlayerController p in Players.All) {
			p.enableCinematicControl (flag);
		}
	}

	//Cinematics move both players together
	private void setPlayersMoving(float direction) {
		foreach (PlayerController p in Players.All) {
			p.moveInput = direction;
		}
	}

	private void flipPlayers() {
		foreach (PlayerController p in Players.All) {
			p.flipPlayer ();
		}
	}

	private void startIntro() {
		skipText.gameObject.SetActive (true);

		setCinematicControl (true);

		StartCoroutine ("introFade");
		StartCoroutine ("playIntro");
	}

	private void stopIntro() {
		blackFade.SetActive (false);
		//Both modes go from the intro into a prep countdown, then the first siege
		changePhase("prep");

		skipText.gameObject.SetActive (false);

		//Start the tutorial if using
		if (tutorialPlay == 1) {
			firstTutorialPanel.GetComponent<TutorialPanel> ().showTutorialPanel();
		}
			
		setCinematicControl (false);
		currentCinematic = null;
	}

	public void startElevatorCinematic() {
		setCinematicControl (true);

		StartCoroutine ("playElevatorDialog");
	}

	public void startTimer() {
		timerRunning = true;
	}

	public void pauseTimer() {
		timerRunning = false;
	}

	public void stopTimer() {
		timer = 0.0f;
		timerRunning = false;
	}


	/*** Stat tracking ***/
	public void countEnemyKill(int attackType) {
		killTotals [attackType]++;
	}

	public void countItemCraft() {
		itemsCrafted++;
	}


	public void updateVolume() {
		float masterVolume = PlayerPrefs.GetFloat ("masterVolume");
		float musicVolume = PlayerPrefs.GetFloat ("musicVolume");
		float effectsVolume = PlayerPrefs.GetFloat ("effectsVolume");

		musicPlayer.updateVolume(masterVolume * musicVolume);

		soundCon.updateVolume(masterVolume * effectsVolume);
		foreach (PlayerController p in Players.All) {
			p.updateVolume (masterVolume * effectsVolume);
		}
	}

	private void endGameCalculations() {
		isGameOver = true;
		pauseTimer ();

		int killTotal = 0;
		int favoredType = 0;
		int mostTypeKills = 0;
		for(int i = 0; i < killTotals.Length; i++) {
			killTotal += killTotals[i];
			if (killTotals[i] > mostTypeKills) {
				favoredType = i;
				mostTypeKills = killTotals [i];
			}
		}

		//Convert favored weapon type into a useful string
		string typeName = "";
		switch(favoredType) {
		case Constants.ATTACK_TYPE_BLUNT:
			typeName = "blunt weapons.";
			break;
		case Constants.ATTACK_TYPE_PIERCE:
			typeName = "sharp weapons.";
			break;
		case Constants.ATTACK_TYPE_PROJECTILE:
			typeName = "ranged weapons.";
			break;
		case Constants.ATTACK_TYPE_TRAP:
			typeName = "devious traps.";
			break;
		case Constants.ATTACK_TYPE_FIRE:
			typeName = "BURNING THEM ALL!";
			break;
		default:
			typeName = "pure ingenuity.";
			break;
		}

		Scenes.setParam ("resultsTime", timer.ToString());
		Scenes.setParam ("resultsKills", killTotal.ToString());
		Scenes.setParam ("resultsType", typeName);
	}

	public bool isTutorialActive() {
		if (tutorialPlay == 0) {
			return false;
		} else {
			return true;
		}
	}

	public int getTutorialStep() {
		return tutorialStep;
	}

	public string getPhase() {
		return phase;
	}

	public void setTutorialStep(int step) {
		tutorialStep = step;
	}

	public void gameOver() {
		isGameOver = true;
		pauseTimer ();
		endGameCalculations ();
		Scenes.setParam ("result", "death");
		deactivateAllEnemies ();
		StartCoroutine ("DeathFade");
	}

	private void victoryFade() {
		//Should we make player invulnerable?
		isGameOver = true;
		pauseTimer ();
		endGameCalculations ();

		StopCoroutine ("CheckVictory");
		StartCoroutine ("VictoryFade");
	}

	public void startCraftingFanfare(Item item) {
		if (item.tier == 1 && item.craftingFanfare != null && !craftedTier1.Contains(item.itemName)) {
			craftedTier1.Add (item.itemName);
			StartCoroutine ("CraftingFanfare", item);
		}
	}

	public void deactivateAllEnemies() {
		//Set any existing enemies to idle
		GameObject[] enemies = GameObject.FindGameObjectsWithTag ("Enemy");
		foreach (GameObject enemy in enemies) {
			enemy.GetComponent<Enemy> ().deactivate ();
		}
	}

	public void activateAllEnemies() {
		//Set any existing enemies to idle
		GameObject[] enemies = GameObject.FindGameObjectsWithTag ("Enemy");
		foreach (GameObject enemy in enemies) {
			enemy.GetComponent<Enemy> ().activate ();
		}
	}

	public void returnToMenu() {
		Scenes.clearParams ();
		SceneManager.LoadScene ("MainMenu");
	}

	public void miscFadeOut(float interval=0.01f) {
		StartCoroutine ("MiscBlackFadeOut", interval);
	}

	public void miscFadeIn(float interval=0.01f) {
		StartCoroutine ("MiscBlackFadeIn", interval);
	}

	// "Night N" title card, shown when the player wakes up. Cloned from the death text so it uses
	// the same font, canvas and colour.
	// Back to the night sky at once (Bed calls this while the screen is black)
	public void setNightSky() {
		if (dawnSky != null) dawnSky.setNight ();
	}

	public void showNightTitle(int night) {
		showTitleCard ("Night " + night.ToString ());
	}

	// Large centred card in the death-text style ("Night N", "Night N Survived")
	public void showTitleCard(string title) {
		if (gameOverText == null) {
			return;
		}
		StartCoroutine (TitleCard (title));
	}

	IEnumerator TitleCard(string title) {
		Text card = Instantiate (gameOverText, gameOverText.transform.parent);
		card.name = "TitleCardText";
		card.text = title;
		card.fontSize = 72;
		card.alignment = TextAnchor.MiddleCenter;
		card.horizontalOverflow = HorizontalWrapMode.Overflow;
		card.verticalOverflow = VerticalWrapMode.Overflow;
		RectTransform rect = card.rectTransform;
		rect.anchorMin = new Vector2 (0.5f, 0.5f);
		rect.anchorMax = new Vector2 (0.5f, 0.5f);
		rect.pivot = new Vector2 (0.5f, 0.5f);
		rect.anchoredPosition = new Vector2 (0f, 60f);
		rect.sizeDelta = new Vector2 (800f, 120f);
		card.transform.SetAsLastSibling ();
		card.gameObject.SetActive (true);

		Color color = card.color;
		const float fadeIn = 0.6f, hold = 2.2f, fadeOut = 0.9f;
		for (float t = 0f; t < fadeIn; t += Time.deltaTime) {
			color.a = t / fadeIn;
			card.color = color;
			yield return null;
		}
		color.a = 1f;
		card.color = color;
		yield return new WaitForSeconds (hold);
		for (float t = 0f; t < fadeOut; t += Time.deltaTime) {
			color.a = 1f - t / fadeOut;
			card.color = color;
			yield return null;
		}
		Destroy (card.gameObject);
	}

	IEnumerator playConversation(Dialog[] conversation) {
		foreach(Dialog dialog in conversation) {
			yield return new WaitForSeconds (dialog.delay);
			showDialog(dialog);
		}
	}

	IEnumerator playIntro() {
		currentCinematic = "playIntro";

		soundCon.playEnvironmentalSound(cinematicSounds[0], false);
		setPlayersMoving (-1.0f);

		yield return new WaitForSeconds (0.7f);

		setPlayersMoving (0.0f);

		yield return new WaitForSeconds (1.0f);

		showDialog (new Dialog("Fiona:\nThat was way too close...", null, 4.0f));

		yield return new WaitForSeconds (5.0f);

		flipPlayers ();

		yield return new WaitForSeconds (1.0f);

		showDialog (new Dialog("\nWhat the hell were those things?", null, 4.0f));

		yield return new WaitForSeconds (5.0f);

		flipPlayers ();

		yield return new WaitForSeconds (1.0f);

		showDialog (new Dialog("\nThey were right behind me, they'll be here any minute. I need to get ready for them.", null, 5.0f));

		yield return new WaitForSeconds (3.0f);

		stopIntro ();
	}

	IEnumerator playElevatorDialog() {
		currentCinematic = "playElevatorDialog";

		yield return new WaitForSeconds (3.0f);

		showDialog (new Dialog("\nWhat is this place?", null, 5.0f));

		yield return new WaitForSeconds (6.0f);

		flipPlayers ();

		yield return new WaitForSeconds (2.5f);

		flipPlayers ();

		yield return new WaitForSeconds (2.5f);

		showDialog (new Dialog("\nAt least it seems safe in here. There's no way those things are getting inside.", null, 5.0f));

		yield return new WaitForSeconds (9.0f);
	}

	IEnumerator introFade() {
		SpriteRenderer sprite = blackFade.GetComponent<SpriteRenderer> ();
		Color startColor = sprite.color;
		startColor.a = 1.0f;
		blackFade.SetActive (true);
		for (float f = 1.0f; f > 0.9f; f -= 0.0015f) {
			Color spriteColor = sprite.color;

			spriteColor.a = f;

			sprite.color = spriteColor;

			yield return null;
		}
		for (float f = 0.9f; f > 0.6f; f -= 0.0035f) {
			Color spriteColor = sprite.color;

			spriteColor.a = f;

			sprite.color = spriteColor;

			yield return null;
		}
		for (float f = 0.6f; f > 0.0f; f -= 0.007f) {
			Color spriteColor = sprite.color;

			spriteColor.a = f;

			sprite.color = spriteColor;

			yield return null;
		}
		blackFade.SetActive (false);
	}

	IEnumerator CraftingFanfare(Item item) {
		//Pause game
		Time.timeScale = 0.0f;
		isPaused = true;
		soundCon.pauseAll ();

		//Darken screen except for Item and description boxes
		Vector3 target = GameObject.FindGameObjectWithTag("CanvasCenter").transform.position;
		Vector3 restingPosition = descriptionPanel.transform.position;
		GameObject inventoryPanel = item.playerCon != null && item.playerCon.inventoryPanel != null ? item.playerCon.inventoryPanel : this.inventoryPanel;
		Vector3 inventoryRest = inventoryPanel.transform.position;
		SpriteRenderer sprite = blackFade.GetComponent<SpriteRenderer> ();
		Color startColor = sprite.color;
		startColor.a = 0.0f;
		sprite.color = startColor;
		blackFade.SetActive (true);
		for (float f = 0.0f; f < 0.5f; f += 0.03f) {
			Color spriteColor = sprite.color;
			spriteColor.a = f;
			sprite.color = spriteColor;

			//Move the UI boxes towards the center of the screen
			//Description Box
			descriptionPanel.transform.position = Vector3.MoveTowards(descriptionPanel.transform.position, new Vector3(descriptionPanel.transform.position.x, target.y), 3.0f);
			inventoryPanel.transform.position = Vector3.MoveTowards(inventoryPanel.transform.position, new Vector3(inventoryPanel.transform.position.x, target.y), 3.0f);

			yield return null;
		}

		//Highlight/shine item sprite and play fanfare
		soundCon.playPriorityOneShot(item.craftingFanfare);


		float twinkleInterval = 0.12f;
		float nextTwinkle = 0.0f;
		float itemShineDuration = 0.0f;
		SpriteRenderer itemSprite = item.GetComponent<SpriteRenderer> ();
		//Turn yellow over time
		for (float f = 1f; f >= 0.2f; f -= 0.03f) {
			Color c = itemSprite.material.color;
			c.r = 0.95f;
			c.g = (1.0f - ((1.0f - f) / 3));
			c.b = f;
			itemSprite.material.color = c;

			itemShineDuration += Time.unscaledDeltaTime;
			if (nextTwinkle <= 0.0f) {
				createTwinkle (item);
				nextTwinkle = twinkleInterval;
			} else {
				nextTwinkle -= Time.unscaledDeltaTime;
			}

			yield return null;
		}

		//Turn back to original color
		nextTwinkle = 0.0f;
		for (float f = 0.2f; f <= 1; f += 0.03f) {
			Color c = itemSprite.material.color;
			c.r = 0.95f;
			c.g = (1.0f - ((1.0f - f) / 3));
			c.b = f;
			itemSprite.material.color = c;

			itemShineDuration += Time.unscaledDeltaTime;
			if (nextTwinkle <= 0.0f) {
				createTwinkle (item);
				nextTwinkle = twinkleInterval;
			} else {
				nextTwinkle -= Time.unscaledDeltaTime;
			}
			yield return null;
		}
		Color col = itemSprite.material.color;
		col.r = 1.0f;
		col.g = 1.0f;
		col.b = 1.0f;
		itemSprite.material.color = col;

		float additionalWaitTime = (item.craftingFanfare.clip.length * 0.7f) - itemShineDuration;
		if (additionalWaitTime <= 0.0f) {
			additionalWaitTime = 0.0f;
		}
		yield return new WaitForSecondsRealtime (additionalWaitTime);

		//Unpause game and brighten screen when fanfare is complete
		for (float f = 0.5f; f > 0.0f; f -= 0.03f) {
			Color spriteColor = sprite.color;
			spriteColor.a = f;
			sprite.color = spriteColor;

			//Return UI to original position
			descriptionPanel.transform.position = Vector3.MoveTowards(descriptionPanel.transform.position, new Vector3(descriptionPanel.transform.position.x, restingPosition.y), 3.0f);
			inventoryPanel.transform.position = Vector3.MoveTowards(inventoryPanel.transform.position, new Vector3(inventoryPanel.transform.position.x, inventoryRest.y), 3.0f);

			yield return null;
		}
		descriptionPanel.transform.position = restingPosition;
		inventoryPanel.transform.position = inventoryRest;
		blackFade.SetActive (false);

		Time.timeScale = 1.0f;
		isPaused = false;
		soundCon.playAll ();
	}

	IEnumerator SpawnEnemyRand(int enemyType) {
		yield return new WaitForSeconds (0.3f);

		//Randomly select a spawn location based on spawn weighting
		List<EnemySpawn> randomizer = new List<EnemySpawn>();
		foreach (EnemySpawn spawner in spawnZones) {
			for(int i=0; i < spawner.weight; i++) {
				randomizer.Add (spawner);
			}
		}
		EnemySpawn spawnZone = randomizer[UnityEngine.Random.Range(0, randomizer.Count)];

		spawnEnemy (spawnZone, enemyType);
	}

	IEnumerator spawnFade(Enemy enemy) {
		SpriteRenderer enemySprite = enemy.gameObject.GetComponent<SpriteRenderer> ();
		enemySprite.color = new Color(0.0f, 0.0f, 0.0f);

		for (float f = 0.0f; f < 1.0f; f += 0.015f) {
			Color c = enemySprite.color;
			c.r = f;
			c.g = f;
			c.b = f;
			enemySprite.color = c;

			yield return null;
		}

		enemy.isInvulnerable = false;
		enemy.activate ();
	}

	IEnumerator DeathFade() {
		//musicPlayer.fadeMusicOut(0.03f);
		musicPlayer.changeMusic("death");

		//Start the fade to black
		SpriteRenderer sprite = blackFade.GetComponent<SpriteRenderer> ();
		Color startColor = sprite.color;
		startColor.a = 0.0f;
		sprite.color = startColor;
		blackFade.SetActive (true);
		for (float f = 0.0f; f < 1.0f; f += 0.002f) {
			Color spriteColor = sprite.color;
			Color textColor = gameOverText.color;

			spriteColor.a = f;
			textColor.a = f;

			sprite.color = spriteColor;
			gameOverText.color = textColor;

			yield return null;
		}

		resultsReady = true;
	}

	IEnumerator VictoryFade() {
		StopCoroutine ("CheckVictory");
		SpriteRenderer sprite = blackFade.GetComponent<SpriteRenderer> ();
		Color startColor = sprite.color;
		startColor.a = 0.0f;
		sprite.color = startColor;
		blackFade.SetActive (true);
		gameOverText.text = "You Survived";
		for (float f = 0.0f; f < 1.0f; f += 0.005f) {
			Color spriteColor = sprite.color;
			Color textColor = gameOverText.color;

			spriteColor.a = f;
			textColor.a = f;

			sprite.color = spriteColor;
			gameOverText.color = textColor;

			yield return null;
		}

		yield return new WaitForSeconds (2.0f);

		Scenes.Load ("ResultsScreen", "result", "victory");
	}

	// Story dialog during a night's siege, timed from that night's generated wave so the lines land
	// in order and in context. Night 2 gets the "they just keep coming" line; the boss night gets the
	// build-up to Gramps and, if the wave runs on after him, the last-stand lines.
	private void scheduleNightCues(int night) {
		nightCues.Clear ();
		float first = SpawnMap.getWaveFirstGroupTime ();
		float last = SpawnMap.getWaveLastGroupTime ();
		float boss = SpawnMap.getBossSpawnTime ();

		if (night == 2) {
			addNightCue ((first + last) * 0.5f, "\nThey just keep coming... How am I supposed to get out of this alive?", null, 6.0f);
		}
		if (boss >= 0f) {
			addNightCue (boss - 80f, "\nWhat the hell was that? Sounded like it came from the backyard.", null, 5.0f);
			addNightCue (boss - 15f, "\nThat's weird, I don't hear many more of them outside. Are they finally letting up?", null, 5.0f);
			addNightCue (boss - 5f, "\nFIOOOOONNNNNNAAAAAA!", "boss", 5.0f);
			if (last - boss > 45f) {
				addNightCue (last - 30f, "\nI can hear more of them outside, there must be a hundred of them. Better get ready.", null, 6.0f);
				addNightCue (last - 8f, "\nHere they come. Looks like this is it Fiona, last stand time!", null, 6.0f);
			}
		}
		nightCues.Sort ((a, b) => a.playTime.CompareTo (b.playTime));
	}

	private void addNightCue(float time, string text, string character, float duration) {
		nightCues.Add (new Cinematic ("siege", Mathf.Max (3f, time), new Dialog[] { new Dialog (text, character, duration) }));
	}

	private void checkNightCues() {
		while (nightCues.Count > 0 && timer >= nightCues[0].playTime) {
			Cinematic cue = nightCues[0];
			nightCues.RemoveAt (0);
			if (cue.dialog.Length == 1) {
				showDialog (cue.dialog[0]);
			} else if (cue.dialog.Length > 1) {
				StartCoroutine ("playConversation", cue.dialog);
			}
		}
	}

	// Standard game: holds the prep countdown while the tutorial is still being worked through
	private bool tutorialHoldsPrep() {
		return gameMode == "story" && tutorialPlay == 1 && tutorialStep < TutorialFinalStep && itemsCrafted < 2;
	}

	private void startNextEndlessWave() {
		SpawnMap.buildWave(timer);
		noMoreEnemySpawns = false;
		nextSpawn = SpawnMap.getNextSpawn ();
		if (nextSpawn == null) {
			noMoreEnemySpawns = true;
		}
	}

	IEnumerator CheckNightEnd() {
		if (noMoreEnemySpawns && Players.anyStanding () && enemies.Count == 0) {
			if (gameMode == "endless") {
				//Endless: no downtime. After a short (unannounced) break the next, harder wave starts.
				//buildWave schedules its first group WaveLeadTime after it's built.
				yield return new WaitForSeconds (Mathf.Max (0f, endlessWaveBreak - SpawnMap.WaveLeadTime));
				if (Players.anyStanding () && !isGameOver) {
					startNextEndlessWave ();
				}
				StartCoroutine ("CheckNightEnd");
				yield break;
			}
			if (bossKilled && (gameMode != "story" || StoryVictoryEnabled)) {
				//Boss night cleared: CheckVictory ends the game, no downtime
				yield break;
			}
			yield return new WaitForSeconds (4.0f);
			if (gameMode == "story") {
				showTitleCard ("Night " + (SpawnMap.getNight () - 1).ToString () + " Survived");   // buildWave already advanced the night
				dawnSky.fadeToDawn ();
			}
			changePhase ("downtime");
			yield break;
		}

		yield return new WaitForSeconds (3.0f);

		StartCoroutine ("CheckNightEnd");
	}

	IEnumerator CheckVictory() {
		if (noMoreEnemySpawns && bossKilled && Players.anyStanding () && enemies.Count == 0) {
			victoryFade ();
			yield break;
		}

		yield return new WaitForSeconds (3.0f);

		StartCoroutine ("CheckVictory");
	}

	IEnumerator MiscBlackFadeIn(float interval=0.01f) {
		SpriteRenderer sprite = blackFade.GetComponent<SpriteRenderer> ();
		Color startColor = sprite.color;
		startColor.a = 1.0f;
		blackFade.SetActive (true);
		for (float f = 1.0f; f > 0.0f; f -= interval) {
			Color spriteColor = sprite.color;
			spriteColor.a = f;
			sprite.color = spriteColor;

			yield return null;
		}
		blackFade.SetActive (false);
	}

	IEnumerator MiscBlackFadeOut(float interval=0.01f) {
		SpriteRenderer sprite = blackFade.GetComponent<SpriteRenderer> ();
		Color startColor = sprite.color;
		startColor.a = 0.0f;
		sprite.color = startColor;
		blackFade.SetActive (true);
		for (float f = 0.0f; f < 1.0f; f += interval) {
			Color spriteColor = sprite.color;
			spriteColor.a = f;
			sprite.color = spriteColor;

			yield return null;
		}
	}
}
