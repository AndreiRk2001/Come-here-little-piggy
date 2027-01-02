// On a clone (Player 2-4): joins the host if it is not connected yet (its one automatic try can come before the host is ready). Used by start-test.ps1.
var nm = Unity.Netcode.NetworkManager.Singleton;
if (!UnityEditor.EditorApplication.isPlaying || nm == null) return "not playing yet";
if (nm.IsListening) return "already connected or connecting";
RelayConnector.UseLocal(nm); nm.StartClient(); return "joining";
