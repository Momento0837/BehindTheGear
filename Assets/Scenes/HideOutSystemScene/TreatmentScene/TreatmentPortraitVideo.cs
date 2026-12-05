using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

namespace BehindTheGear.HideOut
{
    /// <summary>Alpha video portrait with an owned render target; never captures UI input.</summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RawImage), typeof(AspectRatioFitter))]
    public sealed class TreatmentPortraitVideo : MonoBehaviour
    {
        public VideoClip clip;
        [SerializeField] private Texture2D poster;
        [Tooltip("Settings are copied at runtime; the TestScene texture itself is never written to.")]
        public RenderTexture renderTextureTemplate;

        private VideoPlayer player;
        private RawImage image;
        private RenderTexture target;

        private void OnEnable()
        {
            if (!Application.isPlaying) return;
            image = GetComponent<RawImage>();
            image.raycastTarget = false;
            ShowPoster();
            if (clip == null) return;

            var aspect = GetComponent<AspectRatioFitter>();
            aspect.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            aspect.aspectRatio = clip.height > 0 ? (float)clip.width / clip.height : 9f / 16f;
            target = renderTextureTemplate != null ? new RenderTexture(renderTextureTemplate)
                : new RenderTexture((int)clip.width, (int)clip.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            target.name = "Selena Live2D (runtime)";
            target.hideFlags = HideFlags.DontSave;
            target.Create();
            var previous = RenderTexture.active;
            try { RenderTexture.active = target; GL.Clear(true, true, Color.clear); }
            finally { RenderTexture.active = previous; }

            if (player == null) player = gameObject.AddComponent<VideoPlayer>();
            player.playOnAwake = false;
            player.source = VideoSource.VideoClip;
            player.clip = clip;
            player.renderMode = VideoRenderMode.RenderTexture;
            player.targetTexture = target;
            player.aspectRatio = VideoAspectRatio.FitInside;
            player.timeUpdateMode = VideoTimeUpdateMode.UnscaledGameTime;
            player.playbackSpeed = 1f;
            player.isLooping = true;
            player.audioOutputMode = VideoAudioOutputMode.None;
            player.skipOnDrop = false;
            player.waitForFirstFrame = true;
            player.sendFrameReadyEvents = true;
            player.prepareCompleted += OnPrepared;
            player.frameReady += OnFirstFrame;
            player.errorReceived += OnError;
            player.Prepare();
        }

        private void OnPrepared(VideoPlayer video)
        {
            if (isActiveAndEnabled && target != null) video.Play();
        }

        private void OnFirstFrame(VideoPlayer video, long frame)
        {
            if (!isActiveAndEnabled || target == null || frame < 0) return;
            image.texture = target;
            image.enabled = true;
            video.sendFrameReadyEvents = false;
        }

        private void ShowPoster()
        {
            image.texture = poster;
            image.enabled = poster != null;
        }

        private void OnError(VideoPlayer video, string message)
        {
            ShowPoster();
            Debug.LogWarning("[Treatment portrait] " + message, this);
        }

        private void OnDisable() => ReleaseVideo();
        private void OnDestroy() => ReleaseVideo();

        private void ReleaseVideo()
        {
            if (player != null)
            {
                player.prepareCompleted -= OnPrepared;
                player.frameReady -= OnFirstFrame;
                player.errorReceived -= OnError;
                player.sendFrameReadyEvents = false;
                player.Stop();
                player.targetTexture = null;
            }
            if (image != null) { image.texture = null; image.enabled = false; }
            if (target == null) return;
            target.Release();
            Destroy(target);
            target = null;
        }
    }
}
