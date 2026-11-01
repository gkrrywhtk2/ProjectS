using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;

[DefaultExecutionOrder(10000)]
public class MonsterSortingOrderManager : MonoBehaviour
{
    private static readonly List<MonsterSortingOrder> activeSorters = new();
    private static MonsterSortingOrderManager instance;
    private static int nextStableSortIndex;
    private static readonly ProfilerMarker SortMarker = new("ProjectS.MonsterSorting.SortAndApply");
    private static readonly System.Comparison<MonsterSortingOrder> SortComparison = CompareSorters;

    public static void Register(MonsterSortingOrder sorter)
    {
        if (sorter == null || activeSorters.Contains(sorter))
        {
            return;
        }

        EnsureInstance();
        sorter.StableSortIndex = nextStableSortIndex++;
        activeSorters.Add(sorter);
    }

    public static void Unregister(MonsterSortingOrder sorter)
    {
        if (sorter == null)
        {
            return;
        }

        activeSorters.Remove(sorter);
        sorter.StableSortIndex = -1;
    }

    public static void ApplyNow()
    {
        if (activeSorters.Count <= 0)
        {
            return;
        }

        SortAndApply(force: true);
    }

    private static void EnsureInstance()
    {
        if (instance != null)
        {
            return;
        }

        GameObject managerObject = new(nameof(MonsterSortingOrderManager));
        instance = managerObject.AddComponent<MonsterSortingOrderManager>();
    }

    private void LateUpdate()
    {
        SortAndApply(force: false);
    }

    private static void SortAndApply(bool force)
    {
        using var scope = SortMarker.Auto();
        for (int index = activeSorters.Count - 1; index >= 0; index--)
        {
            if (activeSorters[index] == null || !activeSorters[index].isActiveAndEnabled)
            {
                activeSorters.RemoveAt(index);
            }
        }

        if (activeSorters.Count <= 0)
        {
            return;
        }

        // Sample native bounds/camera data once per monster, rather than once per comparison.
        for (int index = 0; index < activeSorters.Count; index++)
        {
            activeSorters[index].SampleSortDepth();
        }

        activeSorters.Sort(SortComparison);

        int nextSortingOrder = activeSorters[0].BaseSortingOrder;
        for (int index = 0; index < activeSorters.Count; index++)
        {
            MonsterSortingOrder sorter = activeSorters[index];
            nextSortingOrder = Mathf.Max(nextSortingOrder, sorter.BaseSortingOrder);
            sorter.ApplySortingOrder(nextSortingOrder, force);
            nextSortingOrder += sorter.OrderStep;
        }
    }

    private static int CompareSorters(MonsterSortingOrder left, MonsterSortingOrder right)
    {
        int baseOrderCompare = left.BaseSortingOrder.CompareTo(right.BaseSortingOrder);
        if (baseOrderCompare != 0)
        {
            return baseOrderCompare;
        }

        int depthCompare = left.SortDepth.CompareTo(right.SortDepth);
        if (depthCompare != 0)
        {
            return depthCompare;
        }

        return left.StableSortIndex.CompareTo(right.StableSortIndex);
    }

    private void OnDestroy()
    {
        if (instance == this)
        {
            instance = null;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        activeSorters.Clear();
        instance = null;
        nextStableSortIndex = 0;
    }
}
