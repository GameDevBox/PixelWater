using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

public static class PixelWaterDemo
{
    private const string Root = "Assets/PixelWater";
    private const string ScenePath = Root + "/Scenes/DuskLake.unity";
    private const int Width = 256;
    private const int Height = 144;
    private const int PixelsPerUnit = 32;
    private const int WaterLayerId = 199887766;
    private const float Waterline = 0f;
    private const float WaterHeight = 72f / PixelsPerUnit;

    public static void BuildAndCapture()
    {
        ConfigureRenderer();

        Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(Root + "/PixelWater.shader");
        if (!shader.isSupported || ShaderUtil.ShaderHasError(shader))
        {
            foreach (var message in ShaderUtil.GetShaderMessages(shader))
                Debug.LogError(message.message);

            throw new InvalidOperationException("The pixel water shader failed to compile.");
        }

        string materialPath = Root + "/LakeWater.mat";
        Material lake = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
        if (lake == null)
        {
            lake = new Material(shader);
            AssetDatabase.CreateAsset(lake, materialPath);
        }

        lake.SetTexture("_NoiseTex", ImportArt("noise128", false));
        lake.SetFloat("_PixelsPerUnit", PixelsPerUnit);
        lake.SetFloat("_ReflectionStrength", 0.86f);
        lake.SetFloat("_DistortionPixels", 3);
        lake.SetColor("_WaterColor", new Color32(33, 100, 122, 255));
        lake.SetColor("_DeepColor", new Color32(19, 38, 67, 255));
        lake.SetColor("_FoamColor", new Color32(117, 184, 183, 255));
        EditorUtility.SetDirty(lake);

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var camera = new GameObject("Main Camera").AddComponent<Camera>();
        camera.tag = "MainCamera";
        camera.orthographic = true;
        camera.orthographicSize = Height / (2f * PixelsPerUnit);
        camera.allowHDR = false;
        camera.allowMSAA = false;
        camera.allowDynamicResolution = false;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color32(23, 19, 42, 255);
        camera.transform.position = new Vector3(0, 0, -10);

        var pixelCamera = camera.gameObject.AddComponent<PixelPerfectCamera>();
        pixelCamera.assetsPPU = PixelsPerUnit;
        pixelCamera.refResolutionX = Width;
        pixelCamera.refResolutionY = Height;
        pixelCamera.gridSnapping = PixelPerfectCamera.GridSnapping.UpscaleRenderTexture;
        pixelCamera.cropFrame = PixelPerfectCamera.CropFrame.Windowbox;

        var spriteShader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
        if (spriteShader == null)
            throw new InvalidOperationException("URP Sprite Unlit shader is missing.");

        var artMaterial = AssetDatabase.LoadAssetAtPath<Material>(Root + "/LakesideArt.mat");
        if (artMaterial == null)
        {
            artMaterial = new Material(spriteShader);
            AssetDatabase.CreateAsset(artMaterial, Root + "/LakesideArt.mat");
        }

        var scenery = new GameObject("Reflected Scenery").transform;
        PlaceSprite("Dusk Sky", "sky_dusk", 0, 32, -20, artMaterial, scenery);
        var distantTree = PlaceSprite("Small Pine", "pine_tree", -88, 34, -4, artMaterial, scenery);
        distantTree.transform.localScale = new Vector3(0.75f, 0.75f, 1);
        distantTree.color = new Color32(149, 143, 169, 255);
        PlaceSprite("Left Pine", "pine_tree", -109, 38, -3, artMaterial, scenery);
        PlaceSprite("Middle Pine", "pine_tree", -68, 38, -3, artMaterial, scenery);
        PlaceSprite("Right Pine", "pine_tree", 101, 38, -3, artMaterial, scenery);
        PlaceSprite("Shore", "shore_bank", 0, 8, 0, artMaterial, scenery);
        PlaceSprite("Lantern", "lantern_post", 36, 38, 1, artMaterial, scenery);
        var slime = PlaceSprite("Slime", "slime", -19, 26, 2, artMaterial, scenery)
            .gameObject.AddComponent<LakesideSlime>();

        var water = PlaceSprite("Water", "water_quad", 0, -36, 0, lake);
        water.sortingLayerID = WaterLayerId;
        water.transform.localScale = new Vector3(Width / (float)PixelsPerUnit, WaterHeight, 1);
        if (water.sortingLayerName != "Water" ||
            Mathf.Abs(water.bounds.max.y - Waterline) > 0.001f)
            throw new InvalidOperationException("Water sorting or its shoreline position is invalid.");

        if (!EditorSceneManager.SaveScene(scene, ScenePath))
            throw new IOException("Could not save the Dusk Lake scene.");

        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        AssetDatabase.SaveAssets();
        Capture(camera, water, slime, lake);
    }

    private static void ConfigureRenderer()
    {
        var tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        var layers = tagManager.FindProperty("m_SortingLayers");
        bool waterExists = false;
        for (int i = 0; i < layers.arraySize; i++)
            waterExists |= layers.GetArrayElementAtIndex(i).FindPropertyRelative("name").stringValue == "Water";

        if (!waterExists)
        {
            int index = layers.arraySize;
            layers.InsertArrayElementAtIndex(index);
            var layer = layers.GetArrayElementAtIndex(index);
            layer.FindPropertyRelative("name").stringValue = "Water";
            layer.FindPropertyRelative("uniqueID").intValue = WaterLayerId;
            layer.FindPropertyRelative("locked").boolValue = false;
            tagManager.ApplyModifiedPropertiesWithoutUndo();
        }

        var renderer = AssetDatabase.LoadAssetAtPath<Renderer2DData>("Assets/Settings/Renderer2D.asset");
        var settings = new SerializedObject(renderer);
        settings.FindProperty("m_UseCameraSortingLayersTexture").boolValue = true;
        settings.FindProperty("m_CameraSortingLayersTextureBound").intValue = 0;
        settings.FindProperty("m_CameraSortingLayerDownsamplingMethod").intValue = 0;
        settings.ApplyModifiedPropertiesWithoutUndo();
        QualitySettings.antiAliasing = 0;
    }

    private static Texture2D ImportArt(string name, bool sprite)
    {
        string path = $"{Root}/Art/{name}.png";
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = sprite ? TextureImporterType.Sprite : TextureImporterType.Default;
        importer.filterMode = FilterMode.Point;
        importer.wrapMode = sprite ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.mipmapEnabled = false;
        importer.sRGBTexture = sprite;

        if (sprite)
        {
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteMode = (int)SpriteImportMode.Single;
            settings.spriteMeshType = SpriteMeshType.FullRect;
            settings.spritePixelsPerUnit = PixelsPerUnit;
            importer.SetTextureSettings(settings);
        }

        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    private static SpriteRenderer PlaceSprite(
        string title, string art, int x, int y, int order, Material material, Transform parent = null)
    {
        ImportArt(art, true);
        var sprite = new GameObject(title).AddComponent<SpriteRenderer>();
        sprite.transform.SetParent(parent, false);
        sprite.transform.localPosition = new Vector3(x / (float)PixelsPerUnit, y / (float)PixelsPerUnit);
        sprite.sprite = AssetDatabase.LoadAssetAtPath<Sprite>($"{Root}/Art/{art}.png");
        sprite.sharedMaterial = material;
        sprite.sortingOrder = order;
        return sprite;
    }

    private static void Capture(Camera camera, SpriteRenderer water, LakesideSlime slime, Material lake)
    {
        string path = Path.GetFullPath("../footage/frames");
        var temporary = new Material(lake);
        var target = new RenderTexture(Width, Height, 24) { filterMode = FilterMode.Point };
        var pixels = new Texture2D(Width, Height, TextureFormat.RGB24, false);
        var originalPosition = slime.transform.localPosition;
        var previousTarget = RenderTexture.active;
        camera.targetTexture = target;
        water.sharedMaterial = temporary;

        try
        {
            foreach (string stage in new[] { "flat", "mirror", "wobble", "finished" })
            {
                string folder = Path.Combine(path, stage);
                Directory.CreateDirectory(folder);
                temporary.CopyPropertiesFromMaterial(lake);
                if (stage == "flat")
                {
                    temporary.SetFloat("_ReflectionStrength", 0);
                    temporary.SetColor("_DeepColor", temporary.GetColor("_WaterColor"));
                }
                if (stage == "mirror")
                    temporary.SetFloat("_DistortionPixels", 0);
                if (stage != "finished")
                    temporary.SetFloat("_FoamPixels", -2);

                for (int frame = 0; frame < 120; frame++)
                {
                    float time = frame / 30f;
                    slime.Pose(originalPosition, time);
                    temporary.SetFloat("_CaptureTime", time);
                    camera.Render();
                    RenderTexture.active = target;
                    pixels.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                    pixels.Apply();
                    File.WriteAllBytes(Path.Combine(folder, $"{frame:D4}.png"), pixels.EncodeToPNG());
                }
            }

            Debug.Log("PIXEL_WATER_CAPTURE_COMPLETE: 480 frames in four stages.");
        }
        finally
        {
            RenderTexture.active = previousTarget;
            camera.targetTexture = null;
            water.sharedMaterial = lake;
            slime.transform.localPosition = originalPosition;
            Object.DestroyImmediate(temporary);
            Object.DestroyImmediate(pixels);
            Object.DestroyImmediate(target);
        }
    }
}
