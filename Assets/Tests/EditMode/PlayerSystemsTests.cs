using NUnit.Framework;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;

public sealed class PlayerSystemsTests
{
    [Test]
    public void StateBeforeAwakePreservesAnimatorResumeSpeed()
    {
        GameObject root = PrefabUtility.LoadPrefabContents("Assets/Prefabs/Character/Player.prefab");
        try
        {
            PlayerRuntime runtime = root.GetComponent<PlayerRuntime>();
            Animator animator = root.GetComponent<Animator>();
            float speed = animator.speed;
            runtime.ApplyState(GameState.Initializing, 1);
            Assert.AreEqual(0f, animator.speed);
            runtime.ApplyState(GameState.Battle, 1);
            Assert.AreEqual(speed, animator.speed);
            runtime.ApplyState(GameState.Paused, 1);
            Assert.AreEqual(0f, animator.speed);
            runtime.ApplyState(GameState.Finishing, 1);
            Assert.AreEqual(speed, animator.speed);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    [Test]
    public void PlayerPrefabKeepsAnimationRigAndUsesRuntimeControls()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Character/Player.prefab");
        Assert.IsNotNull(prefab);
        PlayerRuntime runtime = prefab.GetComponent<PlayerRuntime>();
        Assert.IsNotNull(runtime);
        Assert.IsTrue(runtime.enabled);
        var serialized = new SerializedObject(runtime);
        Assert.AreSame(prefab.GetComponent<Animator>(), serialized.FindProperty("animator").objectReferenceValue);
        Assert.AreSame(prefab.GetComponent<CharacterController>(), serialized.FindProperty("characterController").objectReferenceValue);
        Assert.IsNotNull(serialized.FindProperty("inputActions").objectReferenceValue);
        Assert.AreEqual(2, prefab.GetComponentsInChildren<Animator>(true).Length);

        foreach (MonoBehaviour component in prefab.GetComponents<MonoBehaviour>())
        {
            Assert.IsNotNull(component, "Player must not contain missing scripts.");
            string type = component.GetType().Name;
            if (type == "PlayerController" || type == "PlayerComboAttack")
                Assert.IsFalse(component.enabled, "Legacy input must not run alongside PlayerRuntime.");
            if (type == "ReferenceAnimatorSync")
            {
                var sync = new SerializedObject(component);
                Assert.AreSame(prefab.GetComponent<Animator>(), sync.FindProperty("mine").objectReferenceValue);
                Assert.IsNotNull(sync.FindProperty("reference").objectReferenceValue);
            }
        }

        MonoBehaviour relay = System.Array.Find(prefab.GetComponents<MonoBehaviour>(), c => c is IPlayerPresentation);
        Assert.IsNotNull(relay, "Sword events must receive the round lifecycle.");
        var sword = new SerializedObject(relay).FindProperty("sword").objectReferenceValue;
        Assert.IsNotNull(sword);
        var swordData = new SerializedObject(sword);
        foreach (string reference in new[] { "refWeapon", "refRightHand", "myRightHand", "mySheath" })
            Assert.IsNotNull(swordData.FindProperty(reference).objectReferenceValue, reference);
    }

    // Attack1 keeps the sword out for about 0.095 s (Draw 0.167 s, Sheathe 0.233 s, state speed 0.7) while the blend to
    // the hand takes 1 / blendSpeed = 0.083 s. At a low frame rate Sheathe used to arrive before the sword reached the
    // hand (or in the frame of Draw), so the sword was never seen in the hand and went back at a half-blended angle.
    [TestCase(1f / 144f)]
    [TestCase(1f / 60f)]
    [TestCase(1f / 30f)]
    [TestCase(1f / 20f)]
    [TestCase(1f / 8f)]
    public void SwordReachesTheHandBeforeItIsSheathedAtAnyFrameRate(float frame)
    {
        GameObject root = PrefabUtility.LoadPrefabContents("Assets/Prefabs/Character/Player.prefab");
        try
        {
            MonoBehaviour relay = System.Array.Find(root.GetComponents<MonoBehaviour>(), c => c is IPlayerPresentation && c.GetType().Name == "SwordEventRelay");
            var sword = (MonoBehaviour)relay.GetType().GetField("sword").GetValue(relay);
            System.Type type = sword.GetType();
            System.Func<float> weight = () => (float)type.GetField("handWeight").GetValue(sword);
            System.Func<bool> drawn = () => (bool)type.GetField("drawn").GetValue(sword);
            System.Action<string> call = name => type.GetMethod(name, System.Type.EmptyTypes).Invoke(sword, null);
            System.Action step = () => type.GetMethod("Step").Invoke(sword, new object[] { frame });

            const float drawAt = 0.16666667f / 0.7f;
            const float sheatheAt = 0.23333333f / 0.7f;
            float peak = 0f;
            float previous = 0f;
            int frames = Mathf.CeilToInt(1.5f / frame);
            for (int i = 1; i <= frames; i++)
            {
                // Animation events fire before LateUpdate, in clip order, in the frame their time is crossed.
                float before = (i - 1) * frame;
                float now = i * frame;
                if (before < drawAt && now >= drawAt) call("Draw");
                if (before < sheatheAt && now >= sheatheAt) call("Sheathe");
                step();
                peak = Mathf.Max(peak, weight());
                previous = weight();
            }

            Assert.AreEqual(1f, peak, 0.0001f, "The sword must be shown fully in the hand for at least one frame.");
            Assert.IsFalse(drawn());
            Assert.AreEqual(0f, previous, 0.0001f, "The sword must end up back in the sheath.");

            // A reset during the draw puts the sword away at once and leaves nothing pending.
            call("Draw");
            step();
            call("Sheathe");
            ((IPlayerPresentation)relay).ResetPresentation();
            step();
            Assert.IsFalse(drawn());
            Assert.AreEqual(0f, weight());
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    [Test]
    public void CharacterTestKeepsStandaloneAnimationControls()
    {
        var setup = EditorSceneManager.GetSceneManagerSetup();
        try
        {
            var scene = EditorSceneManager.OpenScene("Assets/Scenes/CharacterTest.unity");
            PlayerRuntime runtime = null;
            foreach (GameObject root in scene.GetRootGameObjects())
                if (root.TryGetComponent(out PlayerRuntime candidate)) runtime = candidate;
            Assert.IsNotNull(runtime);
            Assert.IsFalse(runtime.enabled);
            foreach (MonoBehaviour component in runtime.GetComponents<MonoBehaviour>())
            {
                string type = component.GetType().Name;
                if (type == "PlayerController" || type == "PlayerComboAttack")
                    Assert.IsTrue(component.enabled, "Animation sandbox must retain its standalone input.");
            }
        }
        finally
        {
            if (System.Array.Exists(setup, scene => scene.isLoaded && scene.isActive))
                EditorSceneManager.RestoreSceneManagerSetup(setup);
            else
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }
    }

    [Test]
    public void PlayerInputIsCapturedOnlyDuringBattle()
    {
        var runtime = new FakePlayerRuntime();
        var system = new PlayerInputSystem(runtime);

        system.OnGameStateChanged(new GameStateChangedEvent(GameState.Initializing, GameState.Ready, 1));
        system.Update(0.02f, 0.02f);
        Assert.AreEqual(0, runtime.CaptureCount);

        system.OnGameStateChanged(new GameStateChangedEvent(GameState.Ready, GameState.Battle, 1));
        system.Update(0.02f, 0.02f);
        Assert.AreEqual(1, runtime.CaptureCount);
        Assert.AreEqual(GameState.Battle, runtime.State);
    }

    [Test]
    public void PlayerActionContinuesInFinishingWithoutCapturingNewInput()
    {
        var runtime = new FakePlayerRuntime();
        var input = new PlayerInputSystem(runtime);
        var action = new PlayerActionSystem(runtime);
        var notification = new GameStateChangedEvent(GameState.Battle, GameState.Finishing, 3);

        input.OnGameStateChanged(notification);
        action.OnGameStateChanged(notification);
        input.Update(0.02f, 0.02f);
        action.Update(0.02f, 0.02f);

        Assert.AreEqual(0, runtime.CaptureCount);
        Assert.AreEqual(1, runtime.ActionCount);
    }

    [Test]
    public void EnemyTargetUsesRegisteredPlayerTransform()
    {
        GameObject enemyObject = new("EnemyRuntime");
        GameObject playerObject = new("Player");
        try
        {
            EnemyRuntime runtime = enemyObject.AddComponent<EnemyRuntime>();
            runtime.SetTarget(playerObject.transform);
            Assert.AreSame(playerObject.transform, runtime.TargetTransform);
        }
        finally
        {
            Object.DestroyImmediate(enemyObject);
            Object.DestroyImmediate(playerObject);
        }
    }

    private sealed class FakePlayerRuntime : IPlayerRuntime
    {
        public Transform TargetTransform => null;
        public GameState State { get; private set; }
        public int CaptureCount { get; private set; }
        public int ActionCount { get; private set; }

        public void ApplyState(GameState state, int tick) => State = state;
        public void CaptureInput() => CaptureCount++;
        public void UpdateAction(float deltaTime) => ActionCount++;
    }
}
