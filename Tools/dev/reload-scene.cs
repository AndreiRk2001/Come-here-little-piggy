// Run on a Play Mode clone (unity command --instance "Player 2" eval ...): re-opens Main so the clone has the latest saved scene.
var sc = UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Scenes/Main.unity", UnityEditor.SceneManagement.OpenSceneMode.Single);
return "reloaded " + sc.name;
