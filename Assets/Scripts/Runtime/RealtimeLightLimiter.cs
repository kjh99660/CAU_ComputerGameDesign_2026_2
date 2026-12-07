using UnityEngine;

// Which local lights stay realtime. Pure arithmetic so the choice can be tested without a scene.
public static class RealtimeLightBudget
{
    // A light outside the view is only chosen when fewer than the budget are in view.
    public const float OutOfViewPenalty = 10000f;
    // A light that is already on keeps its place against a slightly nearer one, so the set does not flip back and
    // forth while the camera stands between two lights.
    public const float KeptAdvantage = 1.5f;

    // Lower is better: metres from the camera to the edge of the light's reach.
    public static float Score(Vector3 lightPosition, float range, Vector3 cameraPosition, bool inView, bool kept)
    {
        float score = Mathf.Max(0f, Vector3.Distance(lightPosition, cameraPosition) - range);
        if (!inView) score += OutOfViewPenalty;
        if (kept) score -= KeptAdvantage;
        return score;
    }

    // A light can show in the picture when the sphere it reaches touches the camera's view volume.
    public static bool InView(Plane[] frustum, Vector3 lightPosition, float range)
    {
        for (int i = 0; i < frustum.Length; i++)
            if (frustum[i].GetDistanceToPoint(lightPosition) < -range)
                return false;
        return true;
    }

    // Marks the `budget` lowest scores. `keep` is overwritten for the first `count` entries.
    public static void Select(float[] scores, int count, int budget, bool[] keep)
    {
        for (int i = 0; i < count; i++) keep[i] = false;
        for (int picked = 0; picked < budget && picked < count; picked++)
        {
            int best = -1;
            for (int i = 0; i < count; i++)
                if (!keep[i] && (best < 0 || scores[i] < scores[best]))
                    best = i;
            keep[best] = true;
        }
    }
}

// Keeps only the few local lights that matter to the camera switched on and fades the rest out. Directional lights
// (the moonlight) are never touched. Shadows stay only on the lights that are kept. Everything is put back by
// Restore(). Lights are collected once (no scene search per frame) and nothing is allocated per frame.
public sealed class RealtimeLightLimiter
{
    private readonly Plane[] _frustum = new Plane[6];
    private Light[] _lights;
    private float[] _intensity;
    private LightShadows[] _shadows;
    private float[] _weight;
    private float[] _scores;
    private bool[] _keep;
    private bool _settled;

    public int ManagedCount => _lights?.Length ?? 0;
    public bool IsLimiting => _lights != null;

    public void Tick(Camera camera, int budget, float fadeSeconds, float deltaTime)
    {
        if (camera == null) return;
        if (_lights == null) Collect();

        GeometryUtility.CalculateFrustumPlanes(camera, _frustum);
        Vector3 cameraPosition = camera.transform.position;
        for (int i = 0; i < _lights.Length; i++)
        {
            Light light = _lights[i];
            if (light == null)
            {
                _scores[i] = float.MaxValue;
                continue;
            }
            Vector3 position = light.transform.position;
            _scores[i] = RealtimeLightBudget.Score(position, light.range, cameraPosition,
                RealtimeLightBudget.InView(_frustum, position, light.range), _keep[i]);
        }
        RealtimeLightBudget.Select(_scores, _lights.Length, Mathf.Max(0, budget), _keep);

        // The first frame starts in the settled state instead of fading the whole city out.
        float step = !_settled || fadeSeconds <= 0f ? 1f : deltaTime / fadeSeconds;
        _settled = true;
        for (int i = 0; i < _lights.Length; i++)
        {
            Light light = _lights[i];
            if (light == null) continue;
            float weight = Mathf.MoveTowards(_weight[i], _keep[i] ? 1f : 0f, step);
            _weight[i] = weight;
            bool on = weight > 0f;
            if (light.enabled != on) light.enabled = on;
            if (on) light.intensity = _intensity[i] * weight;
            LightShadows shadows = _keep[i] ? _shadows[i] : LightShadows.None;
            if (light.shadows != shadows) light.shadows = shadows;
        }
    }

    public void Restore()
    {
        if (_lights == null) return;
        for (int i = 0; i < _lights.Length; i++)
        {
            Light light = _lights[i];
            if (light == null) continue;
            light.intensity = _intensity[i];
            light.shadows = _shadows[i];
            light.enabled = true;
        }
        _lights = null;
        _settled = false;
    }

    private void Collect()
    {
        Light[] all = Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        int count = 0;
        for (int i = 0; i < all.Length; i++)
            if (IsManaged(all[i])) count++;
        _lights = new Light[count];
        _intensity = new float[count];
        _shadows = new LightShadows[count];
        _weight = new float[count];
        _scores = new float[count];
        _keep = new bool[count];
        int next = 0;
        for (int i = 0; i < all.Length; i++)
        {
            if (!IsManaged(all[i])) continue;
            _lights[next] = all[i];
            _intensity[next] = all[i].intensity;
            _shadows[next] = all[i].shadows;
            _weight[next] = 1f;
            next++;
        }
    }

    // Lights that were off when the limiter started belong to whoever switched them off.
    private static bool IsManaged(Light light) =>
        light.enabled && (light.type == LightType.Point || light.type == LightType.Spot);
}
