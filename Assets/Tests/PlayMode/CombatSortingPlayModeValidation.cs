#if UNITY_EDITOR && UNITY_INCLUDE_TESTS
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class CombatSortingPlayModeValidation
{
    public static IEnumerator Run()
    {
        Assert.That(Application.isPlaying, Is.True);
        var scene = SceneManager.CreateScene("Combat sorting lifecycle fixture");
        var host = new GameObject("Combat sorting test host"); SceneManager.MoveGameObjectToScene(host, scene);
        try
        {
            var upper = Monster(host.transform, 2); var lower = Monster(host.transform, -2);
            var effectRoot = new GameObject("Pooled impact", typeof(ParticleSystem)); effectRoot.transform.SetParent(host.transform);
            effectRoot.GetComponent<ParticleSystem>().Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = effectRoot.GetComponent<ParticleSystem>().main; main.startLifetime = 60; main.duration = 60;
            var effect = effectRoot.AddComponent<PooledParticleEffect>();
            effect.Play(Vector3.zero, Quaternion.identity, host.transform); effect.FollowSortingTarget(upper.transform);
            // Resume after LateUpdate; this catches a one-frame lag if execution order is wrong.
            yield return new WaitForEndOfFrame();
            Assert.That(upper.GetComponent<Renderer>().sortingOrder, Is.LessThan(lower.GetComponent<Renderer>().sortingOrder));
            AssertAbove(effect, upper);
            upper.transform.position = Vector3.down * 4;
            yield return new WaitForEndOfFrame();
            Assert.That(upper.GetComponent<Renderer>().sortingOrder, Is.GreaterThan(lower.GetComponent<Renderer>().sortingOrder));
            AssertAbove(effect, upper);

            effectRoot.SetActive(false); upper.gameObject.SetActive(false);
            yield return null;
            upper.gameObject.SetActive(true); effectRoot.SetActive(true);
            effect.Play(Vector3.zero, Quaternion.identity, host.transform); effect.FollowSortingTarget(lower.transform);
            yield return new WaitForEndOfFrame(); AssertAbove(effect, lower);
            Object.Destroy(lower.gameObject); yield return null;
            yield return new WaitForEndOfFrame();

            // Exercise the real particle owner queue with a reused instance.
            var poolHost = new GameObject("Impact pool"); poolHost.transform.SetParent(host.transform);
            var pool = poolHost.AddComponent<BulletEffectPooling>();
            effectRoot.SetActive(false);
            var first = pool.Spawn(effectRoot, Vector3.zero, Quaternion.identity); first.FollowSortingTarget(upper.transform);
            yield return new WaitForEndOfFrame(); AssertAbove(first, upper);
            pool.Release(first);
            var reused = pool.Spawn(effectRoot, Vector3.zero, Quaternion.identity);
            Assert.That(reused, Is.SameAs(first)); reused.FollowSortingTarget(upper.transform, 4);
            yield return new WaitForEndOfFrame();
            Assert.That(reused.GetComponent<Renderer>().sortingOrder, Is.EqualTo(upper.GetComponent<Renderer>().sortingOrder + 4));
        }
        finally { if (host != null) Object.Destroy(host); }
        yield return SceneManager.UnloadSceneAsync(scene);
    }
    static MonsterSortingOrder Monster(Transform parent, float y)
    {
        var go = new GameObject("Test monster", typeof(SpriteRenderer)); go.transform.SetParent(parent); go.transform.position = Vector3.up * y;
        var sorter = go.AddComponent<MonsterSortingOrder>();
        typeof(MonsterSortingOrder).GetField("sortPivot", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(sorter, go.transform);
        return sorter;
    }
    static void AssertAbove(PooledParticleEffect effect, MonsterSortingOrder target) =>
        Assert.That(effect.GetComponent<Renderer>().sortingOrder, Is.EqualTo(target.GetComponent<Renderer>().sortingOrder + 1));
}
#endif
