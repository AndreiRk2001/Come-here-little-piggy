// Host window: selects hotbar slot __SLOT__ (0-based). Pig: 0 build, 1 demolish, 2 stones. Wolf: 0 slash, 1 blow.
using UnityEngine;
foreach (var pc in Object.FindObjectsByType<PlayerCharacter>()) if (pc.IsOwner) { var hb = pc.GetComponent<Hotbar>(); hb.Select(__SLOT__); return "slot " + hb.Selected; }
return "no local player";
