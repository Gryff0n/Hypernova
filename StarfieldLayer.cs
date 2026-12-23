using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(RawImage))]
public class StarfieldLayer : MonoBehaviour
{
    [Header("Camera")]
    [SerializeField] private Camera cam;
    [SerializeField] private float referenceSize = 5f;               // set to your CameraSpeedZoom "Min Size"

    [Header("Parallax & Zoom")]
    [SerializeField, Range(0f, 1f)] private float parallax = 0.1f;   // 0 = fixed to screen, 1 = moves with the world
    [SerializeField, Range(0f, 1f)] private float zoomInfluence = 1f; // 0 = ignores zoom (far), 1 = zooms like the world (near)
    [SerializeField] private float tileWorldSize = 5f;               // world units covered by one texture tile (bigger = bigger stars)

    [Header("Stars")]
    [SerializeField] private int textureSize = 512;
    [SerializeField] private int starCount = 120;
    [SerializeField, Range(1, 4)] private int starSize = 1;          // in texture pixels
    [SerializeField] private Color starColor = Color.white;
    [SerializeField, Range(0f, 1f)] private float minBrightness = 0.3f;
    [SerializeField, Range(0f, 1f)] private float maxBrightness = 1f;
    [SerializeField] private int seed = 1;
    [SerializeField] private FilterMode filterMode = FilterMode.Bilinear; // Point = crisp but can shimmer while zooming

    private RawImage image;
    private Texture2D texture;

    private void Awake()
    {
        image = GetComponent<RawImage>();
        image.color = new Color(image.color.r, image.color.g, image.color.b, 1f);
        if (cam == null) cam = Camera.main;

        GenerateTexture();
    }

    private void OnDestroy()
    {
        if (texture != null) Destroy(texture);
    }

    private void GenerateTexture()
    {
        // Mipmaps keep stars from flickering when the camera zooms out
        texture = new Texture2D(textureSize, textureSize, TextureFormat.RGBA32, true)
        {
            wrapMode = TextureWrapMode.Repeat,
            filterMode = filterMode
        };

        var pixels = new Color32[textureSize * textureSize];
        texture.SetPixels32(pixels);

        var rng = new System.Random(seed);

        for (int i = 0; i < starCount; i++)
        {
            int x = rng.Next(textureSize);
            int y = rng.Next(textureSize);
            float b = Mathf.Lerp(minBrightness, maxBrightness, (float)rng.NextDouble());
            Color c = new Color(starColor.r, starColor.g, starColor.b, b);

            for (int dx = 0; dx < starSize; dx++)
                for (int dy = 0; dy < starSize; dy++)
                    texture.SetPixel((x + dx) % textureSize, (y + dy) % textureSize, c);
        }

        texture.Apply(true);
        image.texture = texture;
    }

    private void LateUpdate()
    {
        if (cam == null) return;

        // Blend between "ignore zoom" (reference size) and "full zoom" (actual size)
        float effectiveSize = Mathf.Lerp(referenceSize, cam.orthographicSize, zoomInfluence);

        // Visible area in world units, converted to tiles
        float tilesY = (effectiveSize * 2f) / tileWorldSize;
        float tilesX = tilesY * cam.aspect;

        // Scroll with the camera, then offset so zoom happens around the screen center
        Vector2 camPos = cam.transform.position;
        float x = camPos.x * parallax / tileWorldSize - tilesX * 0.5f;
        float y = camPos.y * parallax / tileWorldSize - tilesY * 0.5f;

        image.uvRect = new Rect(x, y, tilesX, tilesY);
    }
}