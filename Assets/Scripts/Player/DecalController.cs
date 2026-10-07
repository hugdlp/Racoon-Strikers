using System.Collections;
using Assets.Scripts.Core;
using UnityEngine;
using UnityEngine.Rendering.Universal;

[RequireComponent(typeof(DecalProjector))]
public class DecalController : MonoBehaviour
{
    private static readonly int BaseMapId = Shader.PropertyToID("Base_Map");

    private DecalProjector projector;
    private Material _sourceMaterial;
    private float _fadeTarget = -1f;

    [SerializeField] private float fadeDuration = 0.3f;
    [SerializeField] private float maxOpacity = 0.5f;
    private Coroutine fadeCoroutine;

    void Awake()
    {
        projector = GetComponent<DecalProjector>();
    }

    public void SetSize(float size)
    {
        projector.size = new Vector3(size, size, 2);
    }

    public void Hide() => Fade(0f);
    public void Display() => Fade(maxOpacity);

    /// <summary>Recolore le cercle (couleur d'équipe) en gardant ses nuances et sa transparence</summary>
    public void SetTint(Color color)
    {
        if (projector == null) return;
        if (_sourceMaterial == null) _sourceMaterial = projector.material;
        if (_sourceMaterial == null || !_sourceMaterial.HasProperty(BaseMapId)) return;
        var source = _sourceMaterial.GetTexture(BaseMapId);
        if (source == null) return;

        var material = new Material(_sourceMaterial) { name = $"{_sourceMaterial.name} ({ColorUtility.ToHtmlStringRGB(color)})" };
        material.SetTexture(BaseMapId, TextureTint.Colorize(source, color));
        projector.material = material;
    }

    private void Fade(float target)
    {
        // Appelé à chaque frame par PlayerVisuals : on ne relance pas un fondu déjà en route vers la même valeur
        if (Mathf.Approximately(target, _fadeTarget) && (fadeCoroutine != null || Mathf.Approximately(projector.fadeFactor, target))) return;
        _fadeTarget = target;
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