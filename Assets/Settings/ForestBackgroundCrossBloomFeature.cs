using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>Cross-shaped bloom from the lit BackGround sorting layer, only in Forest.</summary>
public sealed class ForestBackgroundCrossBloomFeature : ScriptableRendererFeature
{
    [Tooltip("Build reference for the three-pass cross bloom shader.")]
    public Shader bloomShader;
    [Tooltip("앞쪽 레이어의 실제 스프라이트 알파를 읽는 가림 마스크입니다.")]
    public Shader occlusionShader;
    [Header("Forest / BackGround only")]
    [Tooltip("밝기 기준(Linear). 낮출수록 더 많은 배경이 빛납니다. 1은 흰색 밝기입니다.")]
    [Range(0f, 2f)] public float threshold = .35f;
    [Tooltip("Threshold 주변의 부드러운 전환 폭입니다.")]
    [Range(0f, .5f)] public float softKnee = .08f;
    [Tooltip("십자 빛줄기의 밝기입니다. 0이면 효과를 끕니다.")]
    [Range(0f, 3f)] public float intensity = 1f;
    [Tooltip("중심에서 각 방향으로 뻗는 길이(출력 화면 픽셀)입니다.")]
    [Range(2f, 120f)] public float rayLengthPixels = 64f;
    [Tooltip("앞 레이어의 불투명한 부분 위로 통과하는 빛의 비율입니다. 0.2 = 20%.")]
    [Range(0f, 1f)] public float foregroundOpacity = .2f;
    [Tooltip("Forest Scene 뷰에서도 효과를 미리 봅니다.")]
    public bool showInSceneView = true;

    private Material material;
    private Material occlusionMaterial;
    private CrossBloomPass pass;

    public override void Create()
    {
        CoreUtils.Destroy(material);
        CoreUtils.Destroy(occlusionMaterial);
        material = bloomShader != null ? CoreUtils.CreateEngineMaterial(bloomShader) : null;
        occlusionMaterial = occlusionShader != null ? CoreUtils.CreateEngineMaterial(occlusionShader) : null;
        pass = new CrossBloomPass();
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        if (material == null || occlusionMaterial == null || intensity <= 0f || renderingData.cameraData.renderType != CameraRenderType.Base) return;
        var camera = renderingData.cameraData.camera;
        bool sceneView = camera.cameraType == CameraType.SceneView;
        if (camera.cameraType != CameraType.Game && !(showInSceneView && sceneView)) return;
        // The gameplay camera can survive a scene change in DontDestroyOnLoad.
        string sceneName = camera.gameObject.scene.name;
        bool forest = sceneName == "Forest" ||
            ((sceneView || sceneName == "DontDestroyOnLoad") && SceneManager.GetActiveScene().name == "Forest");
        if (!forest) return;
        pass.material = material;
        pass.occlusionMaterial = occlusionMaterial;
        pass.foregroundOpacity = Mathf.Clamp01(foregroundOpacity);
        pass.parameters = new Vector4(Mathf.Max(0f, threshold), Mathf.Max(0f, softKnee),
            Mathf.Max(0f, intensity), Mathf.Max(2f, rayLengthPixels));
        renderer.EnqueuePass(pass);
    }

    protected override void Dispose(bool disposing)
    {
        CoreUtils.Destroy(material);
        CoreUtils.Destroy(occlusionMaterial);
    }

    private sealed class CrossBloomPass : ScriptableRenderPass
    {
        private static readonly int SortingTexture = Shader.PropertyToID("_CameraSortingLayerTexture");
        public Material material;
        public Material occlusionMaterial;
        public float foregroundOpacity;
        public Vector4 parameters;
        private sealed class ExtractData { public Material material; public MaterialPropertyBlock properties; }
        private sealed class MaskData { public RendererListHandle renderers; }
        private sealed class CompositeData
        {
            public Material material;
            public TextureHandle glow, coverage;
            public MaterialPropertyBlock properties;
        }

        public CrossBloomPass()
        {
            // After the lit sorting-layer capture, before the existing chromatic/health effects.
            renderPassEvent = (RenderPassEvent)((int)RenderPassEvent.BeforeRenderingPostProcessing - 1);
            requiresIntermediateTexture = true;
            ConfigureInput(ScriptableRenderPassInput.Color);
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
        {
            var resources = frameData.Get<UniversalResourceData>();
            if (resources.isActiveTargetBackBuffer) return;
            var color = resources.activeColorTexture;
            var coverage = RecordForegroundCoverage(graph, frameData, color);
            var descriptor = graph.GetTextureDesc(color);
            var texelSize = new Vector4(1f / descriptor.width, 1f / descriptor.height, descriptor.width, descriptor.height);
            descriptor.width = Mathf.Max(1, (descriptor.width + 1) / 2);
            descriptor.height = Mathf.Max(1, (descriptor.height + 1) / 2);
            descriptor.msaaSamples = MSAASamples.None;
            descriptor.depthBufferBits = DepthBits.None;
            descriptor.filterMode = FilterMode.Bilinear;
            descriptor.clearBuffer = false;
            descriptor.name = "Forest BackGround Highlights";
            var highlights = graph.CreateTexture(descriptor);
            descriptor.name = "Forest BackGround Cross Rays";
            var rays = graph.CreateTexture(descriptor);
            var properties = new MaterialPropertyBlock();
            properties.SetVector("_BlitScaleBias", new Vector4(1, 1, 0, 0));
            properties.SetVector("_CrossParameters", parameters);
            properties.SetVector("_SourceTexelSize", texelSize);

            using (var builder = graph.AddRasterRenderPass<ExtractData>("Forest BackGround Brightness", out var data))
            {
                data.material = material;
                data.properties = properties;
                // Public RG API: samples the current frame's lit BackGround capture, never the full camera.
                builder.UseGlobalTexture(SortingTexture, AccessFlags.Read);
                builder.SetRenderAttachment(highlights, 0, AccessFlags.Write);
                builder.SetRenderFunc(static (ExtractData value, RasterGraphContext context) =>
                    context.cmd.DrawProcedural(Matrix4x4.identity, value.material, 0, MeshTopology.Triangles, 3, 1, value.properties));
            }

            graph.AddBlitPass(new RenderGraphUtils.BlitMaterialParameters(highlights, rays, material, 1)
            { propertyBlock = properties }, passName: "Forest BackGround Cross Blur");

            using (var builder = graph.AddRasterRenderPass<CompositeData>("Forest BackGround Cross Composite", out var data))
            {
                data.material = material;
                data.glow = rays;
                data.coverage = coverage;
                data.properties = new MaterialPropertyBlock();
                data.properties.SetVector("_BlitScaleBias", new Vector4(1, 1, 0, 0));
                data.properties.SetFloat("_ForegroundOpacity", foregroundOpacity);
                builder.UseTexture(rays, AccessFlags.Read);
                builder.UseTexture(coverage, AccessFlags.Read);
                // Load and add to camera color; the shader samples only rays, so no framebuffer feedback.
                builder.SetRenderAttachment(color, 0, AccessFlags.ReadWrite);
                builder.SetRenderFunc(static (CompositeData value, RasterGraphContext context) =>
                {
                    RTHandle glow = value.glow, mask = value.coverage;
                    value.properties.SetTexture("_BlitTexture", glow.rt);
                    value.properties.SetTexture("_ForegroundCoverage", mask.rt);
                    context.cmd.DrawProcedural(Matrix4x4.identity, value.material, 2, MeshTopology.Triangles, 3, 1, value.properties);
                });
            }
        }

        private TextureHandle RecordForegroundCoverage(RenderGraph graph, ContextContainer frameData, TextureHandle color)
        {
            var descriptor = graph.GetTextureDesc(color);
            descriptor.name = "Forest Foreground Coverage";
            descriptor.colorFormat = GraphicsFormat.R8_UNorm;
            descriptor.msaaSamples = MSAASamples.None;
            descriptor.depthBufferBits = DepthBits.None;
            descriptor.filterMode = FilterMode.Point;
            descriptor.clearBuffer = true;
            descriptor.clearColor = Color.clear;
            var mask = graph.CreateTexture(descriptor);
            var camera = frameData.Get<UniversalCameraData>();
            var rendering = frameData.Get<UniversalRenderingData>();
            var lights = frameData.Get<UniversalLightData>();
            var drawing = RenderingUtils.CreateDrawingSettings(new ShaderTagId("Universal2D"),
                rendering, camera, lights, SortingCriteria.CommonTransparent);
            drawing.SetShaderPassName(1, new ShaderTagId("SRPDefaultUnlit"));
            drawing.SetShaderPassName(2, new ShaderTagId("UniversalForward"));
            drawing.SetShaderPassName(3, new ShaderTagId("UniversalForwardOnly"));
            drawing.overrideMaterial = occlusionMaterial;
            drawing.overrideMaterialPassIndex = 0;
            int backgroundValue = SortingLayer.GetLayerValueFromID(SortingLayer.NameToID("BackGround"));
            var filtering = new FilteringSettings(RenderQueueRange.all, camera.camera.cullingMask)
            {
                // Sorting layer values, not IDs: exclude the bloom source itself.
                sortingLayerRange = new SortingLayerRange((short)(backgroundValue + 1), short.MaxValue)
            };
            using (var builder = graph.AddRasterRenderPass<MaskData>("Forest Foreground Alpha Coverage", out var data))
            {
                data.renderers = graph.CreateRendererList(new RendererListParams(rendering.cullResults, drawing, filtering));
                builder.UseRendererList(data.renderers);
                builder.SetRenderAttachment(mask, 0, AccessFlags.Write);
                builder.SetRenderFunc(static (MaskData value, RasterGraphContext context) => context.cmd.DrawRendererList(value.renderers));
            }
            return mask;
        }
    }
}
