using System.Collections.Generic;
using UnityEngine;

// Reads one player's controls.
//
// Alone, that's the Input Manager's bindings (keyboard or any gamepad), as always. In co-op the
// keyboard is shared and each player reads only their own half:
//   Player 1: WASD, Space use, E interact, F swap, Z drop
//   Player 2: arrows, L use, K interact, J swap, M drop (or numpad 0 / 1 / 2 / 3)
// One gamepad goes to player 2; with two, each player gets one. The keys keep working either way.
public static class PlayerControls {

	const float StickDeadZone = 0.4f;
	const int PadInteract = 0, PadDrop = 1, PadUse = 2, PadSwap = 3;   // same buttons as the Input Manager

	public const string Player1Help = "Player 1:  WASD move   Space use   E interact   F swap   Z drop";
	public const string Player2Help = "Player 2:  Arrows move   L use   K interact   J swap   M drop   (or gamepad)";

	struct Keys {
		public KeyCode left, right, up, down, use, interact, swap, drop;
		public KeyCode altUse, altInteract, altSwap, altDrop;
	}

	static readonly Keys[] keys = {
		new Keys { left = KeyCode.A, right = KeyCode.D, up = KeyCode.W, down = KeyCode.S,
			use = KeyCode.Space, interact = KeyCode.E, swap = KeyCode.F, drop = KeyCode.Z },
		new Keys { left = KeyCode.LeftArrow, right = KeyCode.RightArrow, up = KeyCode.UpArrow, down = KeyCode.DownArrow,
			use = KeyCode.L, interact = KeyCode.K, swap = KeyCode.J, drop = KeyCode.M,
			altUse = KeyCode.Keypad0, altInteract = KeyCode.Keypad1, altSwap = KeyCode.Keypad2, altDrop = KeyCode.Keypad3 }
	};

	public static void read (PlayerController player) {
		if (!CoopController.isCoop) {
			player.moveInput = Input.GetAxis ("Horizontal");
			player.verticalInput = Input.GetAxis ("Vertical");
			player.useInput = Input.GetButtonDown ("use");
			player.interactInput = Input.GetButtonDown ("interact");
			player.swapInput = Input.GetButtonDown ("swap");
			player.dropInput = Input.GetButtonDown ("drop");
			return;
		}

		Keys k = keys[Mathf.Clamp (player.playerIndex, 0, keys.Length - 1)];
		int pad = padFor (player.playerIndex);
		player.moveInput = axis (k.left, k.right, pad, "Horizontal");
		player.verticalInput = axis (k.down, k.up, pad, "Vertical");
		player.useInput = pressed (k.use, k.altUse, pad, PadUse);
		player.interactInput = pressed (k.interact, k.altInteract, pad, PadInteract);
		player.swapInput = pressed (k.swap, k.altSwap, pad, PadSwap);
		player.dropInput = pressed (k.drop, k.altDrop, pad, PadDrop);
	}

	// Anyone pressing interact, e.g. to skip the intro
	public static bool anyInteract () {
		return Input.GetButtonDown ("interact")
			|| (CoopController.isCoop && (Input.GetKeyDown (keys[1].interact) || Input.GetKeyDown (keys[1].altInteract)));
	}

	static float axis (KeyCode negative, KeyCode positive, int pad, string padAxis) {
		float value = (Input.GetKey (positive) ? 1f : 0f) - (Input.GetKey (negative) ? 1f : 0f);
		if (value == 0f && pad > 0) {
			float stick = Input.GetAxisRaw ("Joy" + pad + " " + padAxis);
			if (Mathf.Abs (stick) > StickDeadZone) value = Mathf.Sign (stick);
		}
		return value;
	}

	static bool pressed (KeyCode key, KeyCode alt, int pad, int padButton) {
		if (Input.GetKeyDown (key) || (alt != KeyCode.None && Input.GetKeyDown (alt))) return true;
		return pad > 0 && Input.GetKeyDown (KeyCode.Joystick1Button0 + (pad - 1) * 20 + padButton);
	}

	const int MaxPads = 4;   // the Input Manager has "Joy1".."Joy4" axes
	static readonly List<int> pads = new List<int> ();
	static float nextPadCheck;

	// Joystick number (1-based) for a player, 0 for none
	static int padFor (int playerIndex) {
		if (Time.unscaledTime >= nextPadCheck || nextPadCheck - Time.unscaledTime > 1f) {
			nextPadCheck = Time.unscaledTime + 1f;
			pads.Clear ();
			string[] names = Input.GetJoystickNames ();   // unplugged ones stay in the list as ""
			for (int i = 0; i < names.Length && i < MaxPads; i++) {
				if (!string.IsNullOrEmpty (names[i])) pads.Add (i + 1);
			}
		}
		if (pads.Count == 0) return 0;
		if (pads.Count == 1) return playerIndex == 1 ? pads[0] : 0;
		return playerIndex < pads.Count ? pads[playerIndex] : 0;
	}
}
