using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// A sound asset: an AudioClip plus per-sound settings.
// Create one with right-click > Create > Sound, then drag it into any EnhancedAudioClip field.
// Every field that references the same asset shares its settings, so tweaking the volume here
// changes that sound everywhere it is used.
[CreateAssetMenu(fileName = "New Sound", menuName = "Sound", order = 215)]
public class EnhancedAudioClip : ScriptableObject {
	public AudioClip clip;
	[Range(0f, 1f)]
	public float volume = 1f;
	//reverb zone mix
	//Stereo Pan

	// Note: this changes the shared asset, i.e. every user of this sound.
	public void setVolume(float inVolume) {
		volume = inVolume;
	}
}
