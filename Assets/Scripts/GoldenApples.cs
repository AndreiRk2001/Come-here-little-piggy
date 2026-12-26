using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// The schedule of the golden apples. A golden apple GROWS ON A TREE (AppleTrees keeps extra branch spots for them, so the normal apples are never
/// reduced) and is shown gold with a glow. It can fall by itself after a while, or be knocked down with a stone like any apple; once it is on the
/// ground a Pig eats it with E and gets the augment cards (PigPerks). Max maxPerDay a day, only by day: at night every golden apple is gone.
/// Server only; lives on the DayNightCycle scene object.
/// </summary>
public class GoldenApples : NetworkBehaviour
{
    [SerializeField] private int maxPerDay = 2;
    [Tooltip("The apples of a day appear at random moments between these two points of the day (0 = start, 1 = end).")]
    [SerializeField] private Vector2 appearBetween = new Vector2(0.10f, 0.70f);
    [Tooltip("How many apples a day brings: the chances of 0, 1 and 2 (they are normalised).")]
    [SerializeField] private Vector3 countChances = new Vector3(0.2f, 0.4f, 0.4f);
    [Tooltip("If nobody knocks it down, a golden apple falls by itself after this share of the day (min, max).")]
    [SerializeField] private Vector2 naturalFallAfter = new Vector2(0.12f, 0.30f);

    private DayNightCycle cycle; private AppleTrees trees;
    private int plannedDay = -1;
    private readonly List<float> plan = new List<float>();   // when (0..1 of the day) the rest of today's apples start to hang
    private readonly List<(int spot, float at)> hanging = new List<(int spot, float at)>();   // each hanging apple and when it falls by itself

    private void Update()
    {
        if (!IsServer || !IsSpawned) return;
        if (cycle == null) cycle = GetComponent<DayNightCycle>();
        if (trees == null) trees = FindAnyObjectByType<AppleTrees>();
        if (cycle == null || trees == null || !cycle.IsReady) return;
        if (cycle.Phase != CyclePhase.Day) { if (hanging.Count > 0 || plannedDay >= 0) { trees.ServerClearGolden(); hanging.Clear(); plan.Clear(); plannedDay = -1; } return; }
        if (plannedDay != cycle.PhaseIndex)   // a new day: decide how many apples it brings and when
        {
            plannedDay = cycle.PhaseIndex; plan.Clear(); hanging.Clear();
            float sum = countChances.x + countChances.y + countChances.z, r = Random.value * Mathf.Max(0.001f, sum);
            int count = r < countChances.x ? 0 : r < countChances.x + countChances.y ? 1 : 2; count = Mathf.Min(count, maxPerDay);
            for (int i = 0; i < count; i++) plan.Add(Random.Range(appearBetween.x, appearBetween.y));
            plan.Sort();
        }
        float into = 1f - cycle.Remaining / Mathf.Max(1f, cycle.PhaseDuration);   // how far into the day we are
        while (plan.Count > 0 && into >= plan[0])
        {
            plan.RemoveAt(0);
            int spot = trees.ServerActivateGolden();
            if (spot >= 0) hanging.Add((spot, Mathf.Min(0.97f, into + Random.Range(naturalFallAfter.x, naturalFallAfter.y))));
        }
        for (int i = hanging.Count - 1; i >= 0; i--)
        {
            if (!trees.GoldenHanging(hanging[i].spot)) { hanging.RemoveAt(i); continue; }   // a stone got it first
            if (into >= hanging[i].at) { trees.ServerDropGolden(hanging[i].spot); hanging.RemoveAt(i); }
        }
    }
}
