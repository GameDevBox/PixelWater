using UnityEngine;

public sealed class LakesideSlime : MonoBehaviour
{
    private const float PixelsPerUnit = 32f;

    private Vector3 restPosition;

    private void Awake()
    {
        restPosition = transform.localPosition;
    }

    private void Update()
    {
        Pose(restPosition, Time.time);
    }

    public void Pose(Vector3 origin, float time)
    {
        float bounce = Mathf.Max(0f, Mathf.Sin(time * 2.8f));
        float height = Mathf.Round(8f * bounce * bounce) / PixelsPerUnit;
        transform.localPosition = origin + Vector3.up * height;
    }
}
