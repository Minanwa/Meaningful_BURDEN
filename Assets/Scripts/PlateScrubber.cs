using System;
using UnityEngine;
using UnityEngine.InputSystem;

public class PlateScrubber : MonoBehaviour
{
    [Header("Layer Settings")]
    [SerializeField] private int textureResolution = 256;
    [SerializeField] private SpriteRenderer[] bubbleViews;
    [SerializeField] private Color dirtColor = new Color(0.92f, 0.96f, 1f, 0.95f);
    [SerializeField, Range(0.1f, 0.5f)] private float plateRadiusUV = 0.48f;

    [Header("Brush Settings")]
    [SerializeField, Range(0.03f, 0.8f)] private float brushRadius = 0.12f;
    [SerializeField, Range(0.01f, 5f)] private float eraseStrength = 0.25f;
    [SerializeField, Range(0.005f, 0.08f)] private float stampSpacing = 0.015f;

    [Header("Completion")]
    [SerializeField, Range(0.5f, 0.99f)] private float cleanThreshold = 0.85f;
    [SerializeField] private bool logProgress = true;

    public float CleanProgress { get; private set; }
    public bool IsClean { get; private set; }

    public event Action<float> OnProgressChanged;
    public event Action OnPlateCleaned;

    private Texture2D _dirtTexture;
    private Material _runtimeMaterial;
    private Color32[] _pixels;
    private float[] _alpha;
    private Color32[][] _bubbleLayers;
    private float _initialAlphaSum;
    private float _currentAlphaSum;

    private Camera _mainCamera;
    private Collider _collider3D;
    private Collider2D _collider2D;
    private Renderer _targetRenderer;

    private bool _hasLastUV;
    private Vector2 _lastUV;
    private bool _isDirty;

    private void Awake()
    {
        _mainCamera = Camera.main;
        _collider3D = GetComponent<Collider>();
        _collider2D = GetComponent<Collider2D>();
        _targetRenderer = GetComponent<Renderer>();

        CreateRuntimeMaterial();
        CreateDirtTexture();
        _bubbleLayers = new Color32[bubbleViews.Length][];
        for (int i = 0; i < bubbleViews.Length; i++)
        {
            bubbleViews[i].enabled = false;
            _bubbleLayers[i] = CreateLayer(bubbleViews[i].sprite);
        }
        ResetPlate();
    }

    private void OnDestroy()
    {
        if (_dirtTexture != null)
        {
            Destroy(_dirtTexture);
        }

        if (_runtimeMaterial != null)
        {
            Destroy(_runtimeMaterial);
        }
    }

    private void Update()
    {
        if (IsClean)
        {
            return;
        }

        Pointer pointer = Pointer.current;
        if (pointer == null || !pointer.press.isPressed)
        {
            _hasLastUV = false;
            return;
        }

        if (_mainCamera == null)
        {
            _mainCamera = Camera.main;
            if (_mainCamera == null)
            {
                return;
            }
        }

        Vector2 screenPos = pointer.position.ReadValue();
        if (!TryGetUV(screenPos, out Vector2 currentUV))
        {
            _hasLastUV = false;
            return;
        }

        if (!_hasLastUV)
        {
            EraseAtUV(currentUV);
            _lastUV = currentUV;
            _hasLastUV = true;
        }
        else
        {
            float distance = Vector2.Distance(_lastUV, currentUV);
            if (distance >= stampSpacing)
            {
                int steps = Mathf.CeilToInt(distance / stampSpacing);
                for (int i = 1; i <= steps; i++)
                {
                    Vector2 uv = Vector2.Lerp(_lastUV, currentUV, (float)i / steps);
                    EraseAtUV(uv);
                }
                _lastUV = currentUV;
            }
        }

        if (_isDirty)
        {
            _dirtTexture.SetPixels32(_pixels);
            _dirtTexture.Apply(false);
            _isDirty = false;
            UpdateProgress();
        }
    }

    private Color32[] CreateLayer(Sprite sprite)
    {
        var layer = new Color32[_pixels.Length];
        Texture2D texture = sprite != null ? sprite.texture : null;
        Rect rect = sprite != null ? sprite.rect : default;
        float diameter = 2f * plateRadiusUV;
        float scale = Mathf.Max(rect.width, rect.height) / diameter;
        for (int i = 0; i < layer.Length; i++)
        {
            float x = (i % textureResolution + 0.5f) / textureResolution - 0.5f;
            float y = (i / textureResolution + 0.5f) / textureResolution - 0.5f;
            if (texture == null || !texture.isReadable)
            {
                if (x * x + y * y <= plateRadiusUV * plateRadiusUV)
                    layer[i] = dirtColor;
                continue;
            }

            // Fit the sliced artwork without stretching it or sampling the transparent canvas.
            Vector2 point = rect.center + new Vector2(x, y) * scale;
            if (rect.Contains(point))
                layer[i] = texture.GetPixelBilinear(point.x / texture.width, point.y / texture.height);
        }
        return layer;
    }

    public void SetAutoProgress(float progress)
    {
        CleanProgress = progress;
        if (_runtimeMaterial != null && _runtimeMaterial.HasProperty("_Color"))
            _runtimeMaterial.color = new Color(1f, 1f, 1f, 1f - progress);
        OnProgressChanged?.Invoke(progress);
    }

    public void ResetPlate()
    {
        if (_runtimeMaterial != null && _runtimeMaterial.HasProperty("_Color"))
            _runtimeMaterial.color = Color.white;
        IsClean = false;
        CleanProgress = 0f;
        _hasLastUV = false;
        _currentAlphaSum = 0f;
        _initialAlphaSum = 0f;

        int index = UnityEngine.Random.Range(0, _bubbleLayers.Length);
        SpriteRenderer view = bubbleViews[index];
        // The square washing mesh includes the transparent margin around the sprite.
        Vector3 size = view.sprite.bounds.size;
        float side = Mathf.Max(size.x, size.y) / (2f * plateRadiusUV);
        transform.SetPositionAndRotation(view.transform.TransformPoint(view.sprite.bounds.center), view.transform.rotation);
        transform.localScale = Vector3.Scale(view.transform.lossyScale, new Vector3(side, side, 1f));
        Color32[] layer = _bubbleLayers[index];
        Array.Copy(layer, _pixels, _pixels.Length);
        for (int i = 0; i < _pixels.Length; i++)
        {
            _alpha[i] = _pixels[i].a / 255f;
            _initialAlphaSum += _alpha[i];
        }

        _currentAlphaSum = _initialAlphaSum;
        _dirtTexture.SetPixels32(_pixels);
        _dirtTexture.Apply(false);
        _isDirty = false;

        OnProgressChanged?.Invoke(0f);
    }

    public void SetBrushStats(float newRadius, float newStrength)
    {
        brushRadius = Mathf.Clamp(newRadius, 0.03f, 0.8f);
        eraseStrength = Mathf.Clamp(newStrength, 0.01f, 5f);
    }

    private void CreateRuntimeMaterial()
    {
        if (_targetRenderer == null)
        {
            return;
        }

        Shader shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
        if (shader == null)
        {
            shader = Shader.Find("Sprites/Default");
        }
        if (shader == null)
        {
            shader = Shader.Find("Unlit/Transparent");
        }

        if (shader == null)
        {
            Debug.LogError("PlateScrubber: No transparent shader found.");
            return;
        }

        _runtimeMaterial = new Material(shader);
        _targetRenderer.material = _runtimeMaterial;
    }

    private void CreateDirtTexture()
    {
        _dirtTexture = new Texture2D(textureResolution, textureResolution, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        int totalPixels = textureResolution * textureResolution;
        _pixels = new Color32[totalPixels];
        _alpha = new float[totalPixels];

        if (_runtimeMaterial != null)
        {
            _runtimeMaterial.mainTexture = _dirtTexture;
        }
    }

    private bool TryGetUV(Vector2 screenPos, out Vector2 uv)
    {
        uv = Vector2.zero;

        if (_collider3D != null)
        {
            Ray ray = _mainCamera.ScreenPointToRay(screenPos);
            if (_collider3D.Raycast(ray, out RaycastHit hit, Mathf.Infinity))
            {
                if (_collider3D is MeshCollider)
                {
                    uv = hit.textureCoord;
                }
                else
                {
                    Bounds bounds = _collider3D.bounds;
                    uv = new Vector2(
                        Mathf.InverseLerp(bounds.min.x, bounds.max.x, hit.point.x),
                        Mathf.InverseLerp(bounds.min.y, bounds.max.y, hit.point.y)
                    );
                }
                return true;
            }
        }

        if (_collider2D != null)
        {
            float depth = Mathf.Abs(transform.position.z - _mainCamera.transform.position.z);
            Vector3 worldPos = _mainCamera.ScreenToWorldPoint(new Vector3(screenPos.x, screenPos.y, depth));
            Vector2 worldPos2D = new Vector2(worldPos.x, worldPos.y);

            if (_collider2D.OverlapPoint(worldPos2D))
            {
                Bounds bounds = _collider2D.bounds;
                uv = new Vector2(
                    Mathf.InverseLerp(bounds.min.x, bounds.max.x, worldPos2D.x),
                    Mathf.InverseLerp(bounds.min.y, bounds.max.y, worldPos2D.y)
                );
                return true;
            }
        }

        return false;
    }

    private void EraseAtUV(Vector2 uv)
    {
        int centerX = Mathf.RoundToInt(uv.x * textureResolution);
        int centerY = Mathf.RoundToInt(uv.y * textureResolution);
        int radiusPx = Mathf.CeilToInt(brushRadius * textureResolution);

        int minX = Mathf.Max(0, centerX - radiusPx);
        int maxX = Mathf.Min(textureResolution - 1, centerX + radiusPx);
        int minY = Mathf.Max(0, centerY - radiusPx);
        int maxY = Mathf.Min(textureResolution - 1, centerY + radiusPx);

        float radiusPxSq = radiusPx * radiusPx;
        float overlapScale = Mathf.Clamp01(stampSpacing / Mathf.Max(brushRadius, stampSpacing));
        float perStampErase = eraseStrength * overlapScale;

        for (int y = minY; y <= maxY; y++)
        {
            int dy = y - centerY;
            for (int x = minX; x <= maxX; x++)
            {
                int dx = x - centerX;
                float distSq = dx * dx + dy * dy;
                if (distSq > radiusPxSq)
                {
                    continue;
                }

                int index = y * textureResolution + x;
                if (_alpha[index] <= 0f)
                {
                    continue;
                }

                float t = 1f - Mathf.Sqrt(distSq) / radiusPx;
                float oldAlpha = _alpha[index];
                float newAlpha = Mathf.Max(0f, oldAlpha - perStampErase * t);

                if (newAlpha < oldAlpha)
                {
                    _alpha[index] = newAlpha;
                    _pixels[index].a = (byte)Mathf.RoundToInt(newAlpha * 255f);
                    _currentAlphaSum -= (oldAlpha - newAlpha);
                    _isDirty = true;
                }
            }
        }
    }

    private void UpdateProgress()
    {
        if (_initialAlphaSum <= 0f)
        {
            return;
        }

        float remaining = Mathf.Clamp01(_currentAlphaSum / _initialAlphaSum);
        CleanProgress = 1f - remaining;
        OnProgressChanged?.Invoke(CleanProgress);

        if (CleanProgress >= cleanThreshold)
        {
            IsClean = true;
            CleanProgress = 1f;

            for (int i = 0; i < _pixels.Length; i++)
            {
                _alpha[i] = 0f;
                _pixels[i].a = 0;
            }

            _currentAlphaSum = 0f;
            _dirtTexture.SetPixels32(_pixels);
            _dirtTexture.Apply(false);

            if (logProgress)
            {
                Debug.Log("Plate cleaned!");
            }

            OnProgressChanged?.Invoke(1f);
            OnPlateCleaned?.Invoke();
        }
    }
}
