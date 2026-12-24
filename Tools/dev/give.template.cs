// Server side, local (host) player: adds resources. Edit the numbers: ServerAdd(wood, stone, hay).
using UnityEngine;
foreach (var pc in Object.FindObjectsByType<PlayerCharacter>()) if (pc.IsOwner) { pc.GetComponent<Inventory>().ServerAdd(50, 50, 50); return "added 50/50/50"; }
return "no local player";
