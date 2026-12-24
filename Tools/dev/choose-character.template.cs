// Server side: sets the character of client __CID__ to option __VAL__ (0 Wolf, 1 Nif-Nif, 2 Nuf-Nuf, 3 Naf-Naf). Bypasses the one-Wolf rule.
using UnityEngine;
var bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
foreach (var p in Object.FindObjectsByType<PlayerCharacter>())
  if (p.OwnerClientId == __CID__) { var nv = (Unity.Netcode.NetworkVariable<int>)typeof(PlayerCharacter).GetField("selected", bf).GetValue(p); nv.Value = __VAL__; return "client__CID__ selected=__VAL__"; }
return "client__CID__ not found";
