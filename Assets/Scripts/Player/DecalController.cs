using System.Collections;
using UnityEngine;
using UnityEngine.Rendering.Universal;

[RequireComponent(typeof(DecalProjector))]
public class DecalController : MonoBehaviour
{
    private DecalProjector projector;

    [SerializeField] private float fadeDuration = 0.3f;
    [SerializeField] private float maxOpacity = 0.5f;
    private Coroutine fadeCoroutine;

    void Start()
    {
        projector = GetComponent<DecalProjector>();
    }

    public void SetSize(float size)
    {
        projector.size = new Vector3(size, size, 2);
    }

    public void Hide() => Fade(0f);
    public void Display() => Fade(maxOpacity);

    private void Fade(float target)
    {
        if (fadeCoroutine != null) StopCoroutine(fadeCoroutine);
        fadeCoroutine = StartCoroutine(FadeRoutine(target));
    }

    private IEnumerator FadeRoutine(float target)
    {
        float start = projector.fadeFactor;
        float elapsed = 0f;

        while (elapsed < fadeDuration)
        {
            elapsed += Time.deltaTime;
            projector.fadeFactor = Mathf.Lerp(start, target, elapsed / fadeDuration);
            yield return null;
        }

        projector.fadeFactor = target;
        fadeCoroutine = null;
    }
}