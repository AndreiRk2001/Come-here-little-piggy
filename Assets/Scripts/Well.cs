using UnityEngine;

/// <summary>A well at the edge of the forest: a Pig holds E here and gets a bucket of water (PlayerInteractor, PigBucket). An ordinary scene object: move it freely.</summary>
public class Well : MonoBehaviour
{
    [Tooltip("Every well needs its own number: the server finds it by this.")]
    [SerializeField] private int number;
    public int Number => number;

    public static Well Find(int number) { foreach (var w in FindObjectsByType<Well>()) if (w.number == number) return w; return null; }
}
