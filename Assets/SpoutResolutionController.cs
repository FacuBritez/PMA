using Klak.Spout;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

/// <summary>
/// Controla la resolución de salida de Spout renderizando la cámara a un RenderTexture
/// con dimensiones fijas configurables (por defecto 3840x1080), manteniendo opcionalmente
/// un preview escalado en la ventana/GameView sin renderizar la escena dos veces.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(Camera))]
[RequireComponent(typeof(SpoutSender))]
public class SpoutResolutionController : MonoBehaviour
{
    [Header("Resolución de salida Spout")]
    [Min(16)]
    [SerializeField] private int width = 3840;

    [Min(16)]
    [SerializeField] private int height = 1080;

    [Tooltip("Nivel de Anti-Aliasing del RenderTexture de salida (1, 2, 4 u 8).")]
    [SerializeField] private int antiAliasing = 1;

    [Header("Cámara y Preview")]
    [Tooltip("Mantiene AspectRatioController sincronizado con width/height y desactiva letterbox en el RenderTexture.")]
    [SerializeField] private bool sincronizarAspectoCamara = true;

    [Tooltip("Muestra el resultado de Spout ajustado a la ventana/GameView sin renderizar la escena dos veces.")]
    [SerializeField] private bool mostrarPreviewEnPantalla = true;

    [SerializeField, HideInInspector]
    private Shader previewOpaqueShader;

    private Camera _cam;
    private SpoutSender _spoutSender;
    private AspectRatioController _aspectController;

    private RenderTexture _renderTexture;
    private Material _previewMaterial;

    private GameObject _previewRoot;
    private Camera _previewCamera;
    private RawImage _previewRawImage;
    private AspectRatioFitter _previewAspectFitter;

    private bool _needsApply;

    public int Width => width;
    public int Height => height;
    public int AntiAliasing => SanitizeAA(antiAliasing);
    public bool SincronizarAspectoCamara
    {
        get => sincronizarAspectoCamara;
        set { sincronizarAspectoCamara = value; ApplySettings(); }
    }
    public bool MostrarPreviewEnPantalla
    {
        get => mostrarPreviewEnPantalla;
        set { mostrarPreviewEnPantalla = value; ApplySettings(); }
    }
    public RenderTexture OutputTexture => _renderTexture;
    public SpoutSender Sender => _spoutSender;

    void OnEnable()
    {
        CacheComponents();
        EnsureShaderReference();
        ApplySettings();
    }

    void OnValidate()
    {
        width = Mathf.Max(16, width);
        height = Mathf.Max(16, height);
        antiAliasing = SanitizeAA(antiAliasing);
        _needsApply = true;
    }

    void Update()
    {
        if (_needsApply || NeedsSync())
            ApplySettings();
    }

    void OnDisable()
    {
        Cleanup();
    }

    /// <summary>
    /// Cambia la resolución de salida Spout y la aplica de inmediato.
    /// </summary>
    public void SetResolution(int newWidth, int newHeight)
    {
        width = Mathf.Max(16, newWidth);
        height = Mathf.Max(16, newHeight);
        ApplySettings();
    }

    /// <summary>
    /// Cambia la resolución y el nivel de Anti-Aliasing de salida Spout.
    /// </summary>
    public void SetResolution(int newWidth, int newHeight, int newAntiAliasing)
    {
        width = Mathf.Max(16, newWidth);
        height = Mathf.Max(16, newHeight);
        antiAliasing = SanitizeAA(newAntiAliasing);
        ApplySettings();
    }

    public void ApplySettings()
    {
        if (!isActiveAndEnabled) return;

        CacheComponents();
        EnsureShaderReference();

        width = Mathf.Max(16, width);
        height = Mathf.Max(16, height);
        int targetAA = SanitizeAA(antiAliasing);
        antiAliasing = targetAA;

        EnsureRenderTexture(width, height, targetAA);

        if (_cam != null)
        {
            _cam.targetTexture = _renderTexture;
            _cam.rect = new Rect(0f, 0f, 1f, 1f);
            _cam.ResetAspect();
        }

        if (sincronizarAspectoCamara && _aspectController != null)
        {
            _aspectController.targetAspect = (float)width / height;
            _aspectController.ApplyAspect();
        }

        if (_spoutSender != null)
        {
            _spoutSender.captureMethod = CaptureMethod.Texture;
            _spoutSender.sourceTexture = _renderTexture;
        }

        UpdatePreview();
        _needsApply = false;
    }

    private void CacheComponents()
    {
        if (_cam == null) _cam = GetComponent<Camera>();
        if (_spoutSender == null) _spoutSender = GetComponent<SpoutSender>();
        if (_aspectController == null) _aspectController = GetComponent<AspectRatioController>();
    }

    private void EnsureShaderReference()
    {
        if (previewOpaqueShader == null)
            previewOpaqueShader = Shader.Find("Hidden/Spout/PreviewOpaque");
    }

    private bool NeedsSync()
    {
        if (_renderTexture == null || !_renderTexture.IsCreated())
            return true;

        if (_renderTexture.width != width ||
            _renderTexture.height != height ||
            _renderTexture.antiAliasing != SanitizeAA(antiAliasing))
            return true;

        if (_cam != null && _cam.targetTexture != _renderTexture)
            return true;

        if (_spoutSender != null &&
            (_spoutSender.captureMethod != CaptureMethod.Texture || _spoutSender.sourceTexture != _renderTexture))
            return true;

        if (mostrarPreviewEnPantalla && (_previewRoot == null || _previewRawImage == null))
            return true;

        if (!mostrarPreviewEnPantalla && _previewRoot != null)
            return true;

        return false;
    }

    private void EnsureRenderTexture(int w, int h, int aa)
    {
        if (_renderTexture != null &&
            _renderTexture.width == w &&
            _renderTexture.height == h &&
            _renderTexture.antiAliasing == aa &&
            _renderTexture.IsCreated())
        {
            return;
        }

        ReleaseRenderTexture();

        _renderTexture = new RenderTexture(w, h, 24, RenderTextureFormat.Default, RenderTextureReadWrite.Default)
        {
            name = $"SpoutOutput_{w}x{h}",
            antiAliasing = aa,
            useMipMap = false,
            autoGenerateMips = false,
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.DontSave
        };
        _renderTexture.Create();
    }

    private void ReleaseRenderTexture()
    {
        if (_previewRawImage != null)
            _previewRawImage.texture = null;

        if (_cam != null && _cam.targetTexture == _renderTexture)
            _cam.targetTexture = null;

        if (_spoutSender != null && _spoutSender.sourceTexture == _renderTexture)
            _spoutSender.sourceTexture = null;

        if (_renderTexture != null)
        {
            if (RenderTexture.active == _renderTexture)
                RenderTexture.active = null;

            _renderTexture.Release();
            SafeDestroy(_renderTexture);
            _renderTexture = null;
        }
    }

    private void UpdatePreview()
    {
        if (!mostrarPreviewEnPantalla)
        {
            DestroyPreview();
            return;
        }

        EnsurePreviewObjects();

        if (_previewRawImage != null)
        {
            _previewRawImage.texture = _renderTexture;
            bool keepAlpha = _spoutSender != null && _spoutSender.keepAlpha;
            _previewRawImage.material = keepAlpha ? null : GetPreviewOpaqueMaterial();
        }

        if (_previewAspectFitter != null)
            _previewAspectFitter.aspectRatio = (float)width / height;
    }

    private void EnsurePreviewObjects()
    {
        if (_previewRoot != null && _previewCamera != null && _previewRawImage != null && _previewAspectFitter != null)
            return;

        DestroyPreview();

        _previewRoot = new GameObject("SpoutScreenPreview")
        {
            hideFlags = HideFlags.HideAndDontSave
        };

        _previewCamera = _previewRoot.AddComponent<Camera>();
        _previewCamera.cullingMask = 0;
        _previewCamera.clearFlags = CameraClearFlags.SolidColor;
        _previewCamera.backgroundColor = Color.black;
        _previewCamera.depth = 100f;
        _previewCamera.useOcclusionCulling = false;
        _previewCamera.allowHDR = false;
        _previewCamera.allowMSAA = false;
        _previewCamera.targetDisplay = 0;

        var urpData = _previewCamera.GetUniversalAdditionalCameraData();
        if (urpData != null)
        {
            urpData.renderPostProcessing = false;
            urpData.renderShadows = false;
            urpData.requiresDepthOption = CameraOverrideOption.Off;
            urpData.requiresColorOption = CameraOverrideOption.Off;
            urpData.antialiasing = AntialiasingMode.None;
        }

        GameObject canvasGo = new GameObject("PreviewCanvas")
        {
            hideFlags = HideFlags.HideAndDontSave
        };
        canvasGo.transform.SetParent(_previewRoot.transform, false);

        Canvas canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = -1000;
        canvas.pixelPerfect = false;

        GameObject bgGo = new GameObject("Background")
        {
            hideFlags = HideFlags.HideAndDontSave
        };
        bgGo.transform.SetParent(canvasGo.transform, false);
        RectTransform bgRect = bgGo.AddComponent<RectTransform>();
        bgRect.anchorMin = Vector2.zero;
        bgRect.anchorMax = Vector2.one;
        bgRect.offsetMin = Vector2.zero;
        bgRect.offsetMax = Vector2.zero;

        Image bgImage = bgGo.AddComponent<Image>();
        bgImage.color = Color.black;
        bgImage.raycastTarget = false;

        GameObject rawGo = new GameObject("SpoutFrame")
        {
            hideFlags = HideFlags.HideAndDontSave
        };
        rawGo.transform.SetParent(canvasGo.transform, false);
        RectTransform rawRect = rawGo.AddComponent<RectTransform>();
        rawRect.anchorMin = Vector2.zero;
        rawRect.anchorMax = Vector2.one;
        rawRect.offsetMin = Vector2.zero;
        rawRect.offsetMax = Vector2.zero;

        _previewRawImage = rawGo.AddComponent<RawImage>();
        _previewRawImage.color = Color.white;
        _previewRawImage.raycastTarget = false;

        _previewAspectFitter = rawGo.AddComponent<AspectRatioFitter>();
        _previewAspectFitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        _previewAspectFitter.aspectRatio = (float)width / height;
    }

    private Material GetPreviewOpaqueMaterial()
    {
        EnsureShaderReference();
        if (previewOpaqueShader == null) return null;

        if (_previewMaterial == null || _previewMaterial.shader != previewOpaqueShader)
        {
            if (_previewMaterial != null)
                SafeDestroy(_previewMaterial);

            _previewMaterial = new Material(previewOpaqueShader)
            {
                hideFlags = HideFlags.HideAndDontSave
            };
        }

        return _previewMaterial;
    }

    private void DestroyPreview()
    {
        if (_previewRawImage != null)
            _previewRawImage.texture = null;

        if (_previewRoot != null)
        {
            SafeDestroy(_previewRoot);
            _previewRoot = null;
        }

        _previewCamera = null;
        _previewRawImage = null;
        _previewAspectFitter = null;
    }

    private void Cleanup()
    {
        DestroyPreview();
        ReleaseRenderTexture();

        if (_previewMaterial != null)
        {
            SafeDestroy(_previewMaterial);
            _previewMaterial = null;
        }

        if (_cam != null)
            _cam.ResetAspect();

        if (_aspectController != null)
            _aspectController.ApplyAspect();
    }

    private static int SanitizeAA(int aa)
    {
        if (aa >= 8) return 8;
        if (aa >= 4) return 4;
        if (aa >= 2) return 2;
        return 1;
    }

    private static void SafeDestroy(Object obj)
    {
        if (obj == null) return;
        if (Application.isPlaying)
            Destroy(obj);
        else
            DestroyImmediate(obj);
    }
}
