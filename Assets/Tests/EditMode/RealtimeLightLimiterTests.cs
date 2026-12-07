using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public sealed class RealtimeLightLimiterTests
{
    private readonly List<GameObject> _objects = new List<GameObject>();

    [TearDown]
    public void DestroyObjects()
    {
        foreach (GameObject item in _objects) Object.DestroyImmediate(item);
        _objects.Clear();
    }

    [Test]
    public void LightsInViewWinOverNearerOnesBehindAndKeptLightsHoldTheirPlace()
    {
        Vector3 camera = Vector3.zero;
        float ahead = RealtimeLightBudget.Score(new Vector3(0f, 0f, 30f), 5f, camera, true, false);
        float behind = RealtimeLightBudget.Score(new Vector3(0f, 0f, -8f), 5f, camera, false, false);
        Assert.Less(ahead, behind);

        float nearer = RealtimeLightBudget.Score(new Vector3(0f, 0f, 14f), 5f, camera, true, false);
        float keptFarther = RealtimeLightBudget.Score(new Vector3(0f, 0f, 15f), 5f, camera, true, true);
        Assert.Less(keptFarther, nearer);

        var keep = new bool[4];
        RealtimeLightBudget.Select(new[] { 9f, 1f, 5f, 3f }, 4, 2, keep);
        Assert.AreEqual(new[] { false, true, false, true }, keep);
        RealtimeLightBudget.Select(new[] { 9f, 1f, 5f, 3f }, 4, 10, keep);
        Assert.AreEqual(new[] { true, true, true, true }, keep);
    }

    [Test]
    public void OnlyTheBudgetStaysLitShadowsFollowAndRestorePutsEverythingBack()
    {
        Camera camera = Create("Camera").AddComponent<Camera>();
        camera.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        camera.fieldOfView = 60f;
        camera.farClipPlane = 500f;

        Light moon = AddLight("Moon", LightType.Directional, new Vector3(0f, 50f, 0f), LightShadows.Soft);
        Light off = AddLight("Off", LightType.Point, new Vector3(0f, 0f, 3f), LightShadows.None);
        off.enabled = false;
        // Ahead of the camera, 10 m apart; the first casts shadows, and so does the farthest.
        var lamps = new Light[8];
        for (int i = 0; i < lamps.Length; i++)
            lamps[i] = AddLight("Lamp" + i, i % 2 == 0 ? LightType.Spot : LightType.Point, new Vector3(0f, 0f, 10f + 10f * i),
                i == 0 || i == 7 ? LightShadows.Soft : LightShadows.None);
        Light behind = AddLight("Behind", LightType.Point, new Vector3(0f, 0f, -40f), LightShadows.None);

        var limiter = new RealtimeLightLimiter();
        limiter.Tick(camera, 3, 0.25f, 0.016f);

        Assert.AreEqual(9, limiter.ManagedCount);
        for (int i = 0; i < lamps.Length; i++)
            Assert.AreEqual(i < 3, lamps[i].enabled, "Lamp" + i);
        Assert.IsFalse(behind.enabled);
        Assert.IsFalse(off.enabled, "A light that was off is left alone.");
        Assert.IsTrue(moon.enabled);
        Assert.AreEqual(LightShadows.Soft, moon.shadows);
        Assert.AreEqual(LightShadows.Soft, lamps[0].shadows);
        Assert.AreEqual(LightShadows.None, lamps[7].shadows, "A light outside the budget casts no shadow.");

        // Turning around: the light behind fades in and the old ones fade out over fadeSeconds, not in one frame.
        camera.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
        limiter.Tick(camera, 3, 0.25f, 0.05f);
        Assert.IsTrue(behind.enabled);
        Assert.AreEqual(2f * 0.2f, behind.intensity, 0.001f);
        Assert.IsTrue(lamps[2].enabled);
        Assert.AreEqual(2f * 0.8f, lamps[2].intensity, 0.001f);
        for (int i = 0; i < 10; i++) limiter.Tick(camera, 3, 0.25f, 0.05f);
        Assert.AreEqual(2f, behind.intensity, 0.001f);
        // With only one light in view the nearest of the others fill the budget.
        Assert.IsTrue(lamps[0].enabled);
        Assert.IsTrue(lamps[1].enabled);
        Assert.IsFalse(lamps[2].enabled);

        limiter.Restore();
        foreach (Light lamp in lamps)
        {
            Assert.IsTrue(lamp.enabled);
            Assert.AreEqual(2f, lamp.intensity, 0.0001f);
        }
        Assert.AreEqual(LightShadows.Soft, lamps[7].shadows);
        Assert.IsTrue(behind.enabled);
        Assert.IsFalse(off.enabled);
    }

    private Light AddLight(string name, LightType type, Vector3 position, LightShadows shadows)
    {
        Light light = Create(name).AddComponent<Light>();
        light.type = type;
        light.transform.position = position;
        light.range = 6f;
        light.intensity = 2f;
        light.shadows = shadows;
        return light;
    }

    private GameObject Create(string name)
    {
        var item = new GameObject(name);
        _objects.Add(item);
        return item;
    }
}
