using UnityEngine;

[DisallowMultipleComponent]
public sealed class PlazaTreeWind : MonoBehaviour
{
    [SerializeField] Transform lowerBranches;
    [SerializeField] Transform upperBranches;
    [SerializeField, Range(0f, 2f)] float strength = 1f;

    Vector3 bendAxis, crossAxis;
    float phase, detailPhase, started;

    void OnEnable()
    {
        var position = transform.localPosition;
        phase = Mathf.Repeat(position.x * 0.24f + position.z * 0.17f, 2f * Mathf.PI);
        detailPhase = Mathf.Repeat(position.x * 1.13f - position.z * 0.79f, 2f * Mathf.PI);
        var intoTree = Quaternion.Inverse(transform.localRotation);
        bendAxis = intoTree * new Vector3(0.33f, 0f, -0.944f).normalized;
        crossAxis = intoTree * new Vector3(0.944f, 0f, 0.33f).normalized;
        started = Time.time;
    }

    void LateUpdate()
    {
        var t = Time.time;
        var weight = strength * Mathf.SmoothStep(0f, 1f, t - started);
        var gust = 0.76f + 0.24f * Mathf.Sin(t * 0.59f + phase * 0.35f);
        var breeze = Mathf.Sin(t * 1.38f + phase);
        var ripple = Mathf.Sin(t * 2.83f + detailPhase);
        if (lowerBranches)
            lowerBranches.localRotation = Bend(weight * gust * (0.80f * breeze + 0.16f * ripple),
                weight * 0.15f * Mathf.Sin(t * 1.12f + detailPhase));
        if (upperBranches)
            upperBranches.localRotation = Bend(weight * gust * (1.63f * Mathf.Sin(t * 1.38f + phase - 0.21f) + 0.32f * ripple),
                weight * 0.28f * Mathf.Sin(t * 1.76f + detailPhase));
    }

    Quaternion Bend(float along, float across)
    {
        return Quaternion.AngleAxis(along, bendAxis) * Quaternion.AngleAxis(across, crossAxis);
    }

    void OnDisable()
    {
        if (lowerBranches) lowerBranches.localRotation = Quaternion.identity;
        if (upperBranches) upperBranches.localRotation = Quaternion.identity;
    }
}
